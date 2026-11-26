using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using ThixPdf.Core.Documents;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>A tile of a page at a scale: <see cref="Column"/>/<see cref="Row"/> count <see cref="PageRenderer.TileSize"/> device pixels.</summary>
public readonly record struct TileKey(int Page, int ScaleKey, int Column, int Row);

/// <summary>
/// Draws the pages of a PDF for the views – on ONE worker, never on the UI thread (the UI thread never waits for PDFium). Two kinds of pictures:
/// the <b>preview</b> of a page (small, for the thumbnails and under the tiles while they come) and the <b>tiles</b> of the page view
/// (<see cref="TileSize"/>² device pixels at the zoom of the view, so a page at 400 % costs only what is visible). Requests replace the
/// pending ones (the latest scroll position wins), results come back on the UI thread with <see cref="PictureReady"/>. An edit drops the
/// pictures of the pages it touched (<see cref="Invalidate"/>); results of an older state are thrown away.
/// </summary>
public sealed class PageRenderer : IDisposable
{
    public const int TileSize = 512;

    /// <summary>The scale of the previews: pixels per point (an A4 page is 214 px wide).</summary>
    public const double PreviewScale = 0.36;

    private const int MaxTiles = 160;

    private readonly PdfDocument _document;
    private readonly Dictionary<TileKey, WriteableBitmap> _tiles = [];
    private readonly LinkedList<TileKey> _tileOrder = new();
    private readonly Dictionary<int, WriteableBitmap> _previews = [];
    private readonly object _gate = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private List<TileKey> _wantedTiles = [];
    private List<int> _wantedPreviews = [];
    private int _generation;
    private bool _busy;
    private PdfRenderOptions _options = new();

    public PageRenderer(PdfDocument document)
    {
        _document = document;
        _ = Task.Run(RunAsync);
    }

    /// <summary>A picture arrived (on the UI thread): the views draw again.</summary>
    public event EventHandler? PictureReady;

    /// <summary>How the pages are drawn (field tint while filling, grey scale); a change draws everything again.</summary>
    public PdfRenderOptions Options
    {
        get => _options;
        set
        {
            _options = value;
            Invalidate(PdfChange.All);
        }
    }

    /// <summary>The scale as the cache knows it: pixels per point × 1000, rounded (the zoom moves in whole percent).</summary>
    public static int KeyOf(double pixelsPerPoint) => (int)Math.Round(pixelsPerPoint * 1000);

    public WriteableBitmap? Tile(TileKey key)
    {
        if (!_tiles.TryGetValue(key, out var bitmap))
        {
            return null;
        }

        _tileOrder.Remove(key);
        _tileOrder.AddLast(key);
        return bitmap;
    }

    public WriteableBitmap? Preview(int page) => _previews.GetValueOrDefault(page);

    /// <summary>True while pictures are asked for or being drawn (the snapshots wait for the last tile).</summary>
    public bool IsBusy
    {
        get
        {
            lock (_gate)
            {
                return _busy || _wantedTiles.Count > 0 || _wantedPreviews.Count > 0;
            }
        }
    }

    /// <summary>The tiles the view needs now (in the order it wants them); replaces what was asked before.</summary>
    public void RequestTiles(IReadOnlyList<TileKey> keys)
    {
        lock (_gate)
        {
            _wantedTiles = [.. keys.Where(key => !_tiles.ContainsKey(key))];
        }

        _signal.Release();
    }

    /// <summary>The previews the thumbnails or the view need.</summary>
    public void RequestPreviews(IEnumerable<int> pages)
    {
        lock (_gate)
        {
            // newest first, the older wishes kept behind them (the thumbnails ask one by one)
            var fresh = pages.Where(page => !_previews.ContainsKey(page)).Distinct().ToList();
            _wantedPreviews = [.. fresh, .. _wantedPreviews.Where(page => !fresh.Contains(page))];
            if (_wantedPreviews.Count > 400)
            {
                _wantedPreviews.RemoveRange(400, _wantedPreviews.Count - 400);
            }
        }

        _signal.Release();
    }

    /// <summary>Drops the pictures an edit made stale (all of them for a change of the structure).</summary>
    public void Invalidate(PdfChange change)
    {
        Interlocked.Increment(ref _generation);
        foreach (var key in _tiles.Keys.Where(key => change.Structure || change.Touches(key.Page)).ToList())
        {
            _tiles.Remove(key);
            _tileOrder.Remove(key);
        }

        foreach (var page in _previews.Keys.Where(page => change.Structure || change.Touches(page)).ToList())
        {
            _previews.Remove(page);
        }

        PictureReady?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _signal.Release();
    }

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            await _signal.WaitAsync();
            while (!_stop.IsCancellationRequested && Next() is { } job)
            {
                RenderOne(job);
                lock (_gate)
                {
                    _busy = false;
                }
            }
        }
    }

    private Job? Next()
    {
        lock (_gate)
        {
            if (_wantedTiles.Count > 0)
            {
                var key = _wantedTiles[0];
                _wantedTiles.RemoveAt(0);
                _busy = true;
                return new Job(key, null);
            }

            if (_wantedPreviews.Count > 0)
            {
                var page = _wantedPreviews[0];
                _wantedPreviews.RemoveAt(0);
                _busy = true;
                return new Job(null, page);
            }

            return null;
        }
    }

    private void RenderOne(Job job)
    {
        var generation = Volatile.Read(ref _generation);
        try
        {
            var file = _document.File;
            if (job.Tile is { } key)
            {
                if (key.Page >= file.PageCount)
                {
                    return;
                }

                var scale = key.ScaleKey / 1000.0;
                var info = file.GetPageInfo(key.Page);
                var pageWidth = (int)Math.Ceiling(info.Width * scale);
                var pageHeight = (int)Math.Ceiling(info.Height * scale);
                var x = key.Column * TileSize;
                var y = key.Row * TileSize;
                if (x >= pageWidth || y >= pageHeight)
                {
                    return;
                }

                var clip = new PdfPixelRect(x, y, Math.Min(TileSize, pageWidth - x), Math.Min(TileSize, pageHeight - y));
                var picture = file.Render(key.Page, scale, clip, _options);
                Deliver(generation, () => StoreTile(key, picture));
            }
            else if (job.Preview is { } page)
            {
                if (page >= file.PageCount)
                {
                    return;
                }

                var picture = file.Render(page, PreviewScale, _options);
                Deliver(generation, () => _previews[page] = ToBitmap(picture));
            }
        }
        catch (Exception exception) when (exception is PdfException or ObjectDisposedException or ArgumentOutOfRangeException or InvalidOperationException)
        {
            // the document changed under the worker (undo, a page deleted): the next request draws the new state
            Log.Info($"Render skipped: {exception.GetType().Name}");
        }
    }

    private void Deliver(int generation, Action store) => Dispatcher.UIThread.Post(() =>
    {
        if (generation != Volatile.Read(ref _generation) || _stop.IsCancellationRequested)
        {
            return;
        }

        store();
        PictureReady?.Invoke(this, EventArgs.Empty);
    }, DispatcherPriority.Background);

    private void StoreTile(TileKey key, PdfBitmap picture)
    {
        _tiles[key] = ToBitmap(picture);
        _tileOrder.Remove(key);
        _tileOrder.AddLast(key);
        while (_tileOrder.Count > MaxTiles && _tileOrder.First is { } oldest)
        {
            _tileOrder.RemoveFirst();
            if (_tiles.Remove(oldest.Value, out var bitmap))
            {
                bitmap.Dispose();
            }
        }
    }

    /// <summary>The engine's BGRA (premultiplied) pixels as an Avalonia bitmap.</summary>
    public static WriteableBitmap ToBitmap(PdfBitmap picture)
    {
        var bitmap = new WriteableBitmap(new PixelSize(Math.Max(1, picture.Width), Math.Max(1, picture.Height)), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var buffer = bitmap.Lock();
        var rowBytes = Math.Min(buffer.RowBytes, picture.Width * 4);
        for (var row = 0; row < picture.Height; row++)
        {
            Marshal.Copy(picture.Pixels, row * picture.Stride, buffer.Address + row * buffer.RowBytes, rowBytes);
        }

        return bitmap;
    }

    private sealed record Job(TileKey? Tile, int? Preview);
}
