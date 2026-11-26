using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ThixPdf.Controls;
using ThixPdf.Core.Documents;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>
/// The pages of the PDF one under the other, centred, with a gap – laid out at the zoom of the view, drawn from the renderer's tiles (and the
/// small preview while they come), with what lies on top: search hits, the selected text, the selected annotation with its handles, the
/// tool's rubber band or ink, the tint of form fields. Children (the field being filled, the text of a new text box) are placed on their page
/// with <see cref="PageAnchor"/>. Coordinates of a page are the engine's display space: points, origin top left.
/// </summary>
public sealed partial class PagesPanel : Panel
{
    public const double Gap = 18;
    public const double PageMargin = 28;

    /// <summary>Where a child sits: on a page, a rectangle in points.</summary>
    public static readonly AttachedProperty<PageAnchor?> AnchorProperty = AvaloniaProperty.RegisterAttached<PagesPanel, Control, PageAnchor?>("Anchor");

    private readonly PdfEditor _editor;
    private readonly PagesSurface _surface;
    private readonly List<Rect> _pages = [];
    private Rect _viewport;
    private double _zoom = 100;
    private double _viewportWidth;

    public PagesPanel(PdfEditor editor)
    {
        _editor = editor;
        ClipToBounds = true;
        Focusable = true;
        Background = DocumentPaint.Transparent;
        _surface = new PagesSurface(this);
        Children.Add(_surface);
    }

    /// <summary>Draws the pages again (a picture came, the selection or the tool's feedback changed).</summary>
    public void Redraw() => _surface.InvalidateVisual();

    public static PageAnchor? GetAnchor(Control control) => control.GetValue(AnchorProperty);

    public static void SetAnchor(Control control, PageAnchor? anchor) => control.SetValue(AnchorProperty, anchor);

    /// <summary>Device-independent pixels per point at the zoom (100 % = the paper size on a 96 dpi screen).</summary>
    public double Scale => _zoom / 100 * 96 / 72;

    public double Zoom
    {
        get => _zoom;
        set
        {
            _zoom = value;
            InvalidateMeasure();
            Redraw();
        }
    }

    /// <summary>The page rectangles in the panel (DIPs).</summary>
    public IReadOnlyList<Rect> PageRects => _pages;

    /// <summary>What the scroll viewer shows (panel coordinates); the tiles of it are asked for.</summary>
    public Rect Viewport
    {
        get => _viewport;
        set
        {
            _viewport = value;
            if (Math.Abs(value.Width - _viewportWidth) > 0.5)
            {
                _viewportWidth = value.Width;
                InvalidateMeasure();
            }

            RequestPictures();
            Redraw();
        }
    }

    /// <summary>The page under a point of the panel (the nearest one vertically when between pages), or -1.</summary>
    public int PageAt(Point point)
    {
        for (var index = 0; index < _pages.Count; index++)
        {
            if (point.Y <= _pages[index].Bottom + Gap / 2)
            {
                return index;
            }
        }

        return _pages.Count - 1;
    }

    /// <summary>The page whose area holds the middle of the viewport (the "current" page of the status bar).</summary>
    public int CurrentPage()
    {
        if (_pages.Count == 0)
        {
            return 0;
        }

        var middle = _viewport.Y + Math.Min(_viewport.Height, 400) / 2;
        return Math.Max(0, PageAt(new Point(0, middle)));
    }

    public Point ToPanel(int page, PdfPoint point) => new(_pages[page].X + point.X * Scale, _pages[page].Y + point.Y * Scale);

    public Rect ToPanel(int page, PdfRect rect) => new(ToPanel(page, new PdfPoint(rect.X, rect.Y)), new Size(rect.Width * Scale, rect.Height * Scale));

    public PdfPoint ToPage(int page, Point point) => new((point.X - _pages[page].X) / Scale, (point.Y - _pages[page].Y) / Scale);

    public PdfRect ToPage(int page, Rect rect) => PdfRect.FromEdges(
        (rect.X - _pages[page].X) / Scale, (rect.Y - _pages[page].Y) / Scale, (rect.Right - _pages[page].X) / Scale, (rect.Bottom - _pages[page].Y) / Scale);

    protected override Size MeasureOverride(Size availableSize)
    {
        LayoutPages();
        foreach (var child in Children)
        {
            child.Measure(Size.Infinity);
        }

        var width = Math.Max(_viewportWidth, _pages.Count == 0 ? 0 : _pages.Max(page => page.Width) + 2 * PageMargin);
        var height = _pages.Count == 0 ? 0 : _pages[^1].Bottom + PageMargin;
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        LayoutPages(finalSize.Width);
        _surface.Arrange(new Rect(finalSize));
        foreach (var child in Children)
        {
            if (ReferenceEquals(child, _surface))
            {
                continue;
            }

            if (GetAnchor(child) is { } anchor && anchor.Page < _pages.Count)
            {
                var rect = ToPanel(anchor.Page, anchor.Rect);
                child.Arrange(new Rect(rect.X, rect.Y, Math.Max(rect.Width, 1), Math.Max(rect.Height, 1)));
            }
            else
            {
                child.Arrange(default);
            }
        }

        return finalSize;
    }

    /// <summary>Places the pages: centred in the width, one under the other.</summary>
    private void LayoutPages(double? width = null)
    {
        _pages.Clear();
        var document = _editor.Document;
        var scale = Scale;
        var available = width ?? _viewportWidth;
        var y = PageMargin;
        for (var index = 0; index < document.PageCount; index++)
        {
            var info = document.PageInfo(index);
            var size = new Size(info.Width * scale, info.Height * scale);
            var x = Math.Max(PageMargin, (available - size.Width) / 2);
            _pages.Add(new Rect(new Point(Math.Round(x), Math.Round(y)), size));
            y += size.Height + Gap;
        }
    }

    /// <summary>The drawing of the pages, by the surface (a Panel cannot draw: its Render is sealed).</summary>
    internal void RenderPages(DrawingContext context)
    {
        var renderer = _editor.Renderer;
        var shadow = DocumentPaint.Theme(this, "Mat.Border");
        var paper = DocumentPaint.Of(MarkupPalette.Paper);
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var pixelsPerPoint = Scale * scaling;
        var scaleKey = PageRenderer.KeyOf(pixelsPerPoint);
        for (var index = 0; index < _pages.Count; index++)
        {
            var page = _pages[index];
            if (!page.Inflate(4).Intersects(_viewport))
            {
                continue;
            }

            context.FillRectangle(shadow, page.Translate(new Vector(0, 2)).Inflate(1.5), 3);
            context.FillRectangle(paper, page);
            if (renderer.Preview(index) is { } preview)
            {
                context.DrawImage(preview, new Rect(preview.Size), page);
            }

            DrawTiles(context, renderer, index, page, scaleKey, scaling);
            _editor.DrawOverlays(context, this, index, page);
        }

        _editor.DrawToolFeedback(context, this);
    }

    private void DrawTiles(DrawingContext context, PageRenderer renderer, int index, Rect page, int scaleKey, double scaling)
    {
        var visible = page.Intersect(_viewport);
        if (visible.Width <= 0 || visible.Height <= 0)
        {
            return;
        }

        foreach (var key in TilesOf(index, page, visible, scaleKey, scaling))
        {
            if (renderer.Tile(key) is not { } tile)
            {
                continue;
            }

            var x = page.X + key.Column * PageRenderer.TileSize / scaling;
            var y = page.Y + key.Row * PageRenderer.TileSize / scaling;
            context.DrawImage(tile, new Rect(tile.Size), new Rect(x, y, tile.PixelSize.Width / scaling, tile.PixelSize.Height / scaling));
        }
    }

    /// <summary>The tiles of a page that cover the visible part (device pixels at the scale of <paramref name="scaleKey"/>).</summary>
    private static IEnumerable<TileKey> TilesOf(int index, Rect page, Rect visible, int scaleKey, double scaling)
    {
        var left = (int)Math.Floor((visible.X - page.X) * scaling / PageRenderer.TileSize);
        var top = (int)Math.Floor((visible.Y - page.Y) * scaling / PageRenderer.TileSize);
        var right = (int)Math.Floor((visible.Right - page.X) * scaling / PageRenderer.TileSize);
        var bottom = (int)Math.Floor((visible.Bottom - page.Y) * scaling / PageRenderer.TileSize);
        var columns = (int)Math.Ceiling(page.Width * scaling / PageRenderer.TileSize);
        var rows = (int)Math.Ceiling(page.Height * scaling / PageRenderer.TileSize);
        for (var row = Math.Max(0, top); row <= Math.Min(bottom, rows - 1); row++)
        {
            for (var column = Math.Max(0, left); column <= Math.Min(right, columns - 1); column++)
            {
                yield return new TileKey(index, scaleKey, column, row);
            }
        }
    }

    /// <summary>Asks the renderer for the tiles and previews of what is visible (and a little around it).</summary>
    public void RequestPictures()
    {
        var renderer = _editor.Renderer;
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var pixelsPerPoint = Scale * scaling;
        var scaleKey = PageRenderer.KeyOf(pixelsPerPoint);
        var area = _viewport.Inflate(new Thickness(0, _viewport.Height * 0.5));
        var tiles = new List<TileKey>();
        var previews = new List<int>();
        for (var index = 0; index < _pages.Count; index++)
        {
            var page = _pages[index];
            var visible = page.Intersect(area);
            if (visible.Width <= 0 || visible.Height <= 0)
            {
                continue;
            }

            previews.Add(index);
            tiles.AddRange(TilesOf(index, page, visible, scaleKey, scaling));
        }

        // the middle of the screen first
        var middle = _viewport.Center;
        tiles.Sort((a, b) => Distance(a).CompareTo(Distance(b)));
        renderer.RequestTiles(tiles);
        renderer.RequestPreviews(previews);

        double Distance(TileKey key)
        {
            var page = _pages[key.Page];
            var x = page.X + (key.Column + 0.5) * PageRenderer.TileSize / scaling;
            var y = page.Y + (key.Row + 0.5) * PageRenderer.TileSize / scaling;
            return Math.Abs(x - middle.X) + Math.Abs(y - middle.Y);
        }
    }
}

/// <summary>The place of a child of <see cref="PagesPanel"/>: a rectangle in points on a page.</summary>
public sealed record PageAnchor(int Page, PdfRect Rect);

/// <summary>The first child of <see cref="PagesPanel"/>, as large as it: draws the pages and what lies on them.</summary>
internal sealed class PagesSurface(PagesPanel panel) : Control
{
    public override void Render(DrawingContext context) => panel.RenderPages(context);
}
