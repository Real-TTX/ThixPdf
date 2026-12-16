using Avalonia.Controls;
using Avalonia.Threading;
using ThixPdf.Controls;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>
/// Suchen (Strg+F) in the PDF: the text of every page searched on a worker while typing (a short pause first), the hits marked on the pages,
/// Eingabe / Umschalt+Eingabe walk them. Groß-/Kleinschreibung and Ganzes Wort as options. A PDF has no replace.
/// </summary>
public sealed class PdfFindBar : FindBarBase
{
    private readonly PdfEditor _editor;
    private readonly CheckBox _matchCase;
    private readonly CheckBox _wholeWord;
    private readonly DispatcherTimer _delay = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private CancellationTokenSource? _search;

    public PdfFindBar(PdfEditor editor)
        : this(editor, new CheckBox { Content = T("Groß-/Kleinschreibung", "Match case") }, new CheckBox { Content = T("Ganzes Wort", "Whole word") })
    {
    }

    private PdfFindBar(PdfEditor editor, CheckBox matchCase, CheckBox wholeWord)
        : base(T("Im Dokument suchen", "Search in the document"), matchCase, wholeWord)
    {
        _editor = editor;
        _matchCase = matchCase;
        _wholeWord = wholeWord;
        _matchCase.IsCheckedChanged += (_, _) => SearchChanged();
        _wholeWord.IsCheckedChanged += (_, _) => SearchChanged();
        _delay.Tick += async (_, _) =>
        {
            _delay.Stop();
            await SearchAsync();
        };
    }

    /// <summary>The running search (tests wait for it).</summary>
    public Task? Running { get; private set; }

    public override bool FindNext(bool forward = true)
    {
        var hits = _editor.SearchHits;
        if (hits.Count == 0)
        {
            return false;
        }

        var next = _editor.CurrentHit < 0 ? 0 : (_editor.CurrentHit + (forward ? 1 : -1) + hits.Count) % hits.Count;
        Show(next);
        return true;
    }

    public override void ReplaceOne()
    {
    }

    protected override int ReplaceEverything() => 0;

    protected override string? SelectedSearchText() => _editor.SelectedText() is { Length: > 0 and < 80 } text ? text : null;

    protected override void SearchChanged()
    {
        _delay.Stop();
        _delay.Start();
    }

    protected override void UpdateCount()
    {
        var hits = _editor.SearchHits.Count;
        SetCount(SearchText is null ? "" : hits == 0 ? T("Keine Treffer", "No results") : CountOf(hits, _editor.CurrentHit + 1));
    }

    protected override void FocusDocument() => _editor.FocusDocument();

    /// <summary>Searches now (the find bar waits a moment while typing; tests call this).</summary>
    public Task SearchAsync()
    {
        _search?.Cancel();
        var query = SearchText;
        if (query is null)
        {
            _editor.SearchHits = [];
            _editor.CurrentHit = -1;
            UpdateCount();
            _editor.Redraw();
            return Task.CompletedTask;
        }

        var cancel = _search = new CancellationTokenSource();
        var matchCase = _matchCase.IsChecked == true;
        var wholeWord = _wholeWord.IsChecked == true;
        var file = _editor.Document.File;
        Running = Task.Run(() => file.Search(query, matchCase, wholeWord, cancel.Token), cancel.Token).ContinueWith(task =>
        {
            if (cancel.IsCancellationRequested || task.Status != TaskStatus.RanToCompletion)
            {
                return;
            }

            _editor.SearchHits = task.Result;
            _editor.CurrentHit = -1;
            if (task.Result.Count > 0)
            {
                var first = task.Result.Select((hit, index) => (hit, index)).FirstOrDefault(entry => entry.hit.PageIndex >= _editor.CurrentPage);
                Show(first.hit is null ? 0 : first.index);
            }
            else
            {
                UpdateCount();
                _editor.Redraw();
            }
        }, TaskScheduler.FromCurrentSynchronizationContext());
        return Running;
    }

    private void Show(int index)
    {
        _editor.CurrentHit = index;
        var hit = _editor.SearchHits[index];
        if (hit.Rects.Count > 0)
        {
            _editor.Reveal(hit.PageIndex, hit.Rects[0]);
        }
        else
        {
            _editor.GoToPage(hit.PageIndex);
        }

        UpdateCount();
        _editor.Redraw();
    }
}
