using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using MatDesktop;
using ThixPdf.Controls;
using ThixPdf.Core.Documents;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>
/// The side bar of the pages: Seiten (thumbnails – a click shows the page, Strg/Umschalt choose several for the page tools), Lesezeichen (the
/// outline of the PDF) and Kommentare (every annotation with page, kind, author and text – a click selects it). Shown or hidden with
/// Ansicht › Seitenleiste (remembered).
/// </summary>
public sealed class PdfSidebar : Border
{
    public const double DefaultWidth = 284;

    private readonly PdfEditor _editor;
    private readonly TabControl _tabs = new();
    private readonly ListBox _thumbnails = new() { SelectionMode = SelectionMode.Multiple };
    private readonly TreeView _outline = new();
    private readonly ListBox _comments = new();
    private readonly TextBlock _noOutline = new() { Text = T("Dieses PDF hat keine Lesezeichen.", "This PDF has no bookmarks."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12) };
    private readonly TextBlock _noComments = new() { Text = T("Noch keine Kommentare. Markieren, Notizen, Stempel und Signaturen erscheinen hier.", "No comments yet. Highlights, notes, stamps and signatures appear here."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12) };
    private bool _isUpdating;

    public PdfSidebar(PdfEditor editor)
    {
        _editor = editor;
        Width = DefaultWidth;
        BorderThickness = new Thickness(0);
        this.Use(BackgroundProperty, "Mat.Surface");
        AutomationProperties.SetName(this, T("Seitenleiste", "Sidebar"));

        _thumbnails.ItemTemplate = new FuncDataTemplate<int>((page, _) => new PageThumbnail(editor, page), supportsRecycling: false);
        _thumbnails.SelectionChanged += (_, _) =>
        {
            if (!_isUpdating && _thumbnails.SelectedItems?.Count == 1 && _thumbnails.SelectedItem is int page)
            {
                _editor.GoToPage(page);
            }

            _editor.CommandsChanged();
        };
        AutomationProperties.SetName(_thumbnails, T("Seiten", "Pages"));

        _outline.ItemTemplate = new FuncTreeDataTemplate<PdfOutlineItem>((item, _) => new TextBlock { Text = item.Title, TextTrimming = TextTrimming.CharacterEllipsis }, item => item.Children);
        _outline.SelectionChanged += (_, _) =>
        {
            if (_outline.SelectedItem is PdfOutlineItem { PageIndex: >= 0 } item)
            {
                _editor.GoToPage(item.PageIndex, item.TargetPoint);
            }
        };
        AutomationProperties.SetName(_outline, T("Lesezeichen", "Bookmarks"));

        _comments.ItemTemplate = new FuncDataTemplate<CommentRow>((row, _) => CommentView(row), supportsRecycling: false);
        _comments.SelectionChanged += (_, _) =>
        {
            if (!_isUpdating && _comments.SelectedItem is CommentRow row)
            {
                _editor.GoToPage(row.Page, new PdfPoint(row.Info.Rect.X, row.Info.Rect.Y));
                _editor.SelectAnnotation(new AnnotationRef(row.Page, row.Info.Index));
            }
        };
        AutomationProperties.SetName(_comments, T("Kommentare", "Comments"));

        _tabs.Items.Add(new TabItem { Header = T("Seiten", "Pages"), Content = _thumbnails });
        _tabs.Items.Add(new TabItem { Header = T("Lesezeichen", "Bookmarks"), Content = new Panel { Children = { _outline, _noOutline } } });
        _tabs.Items.Add(new TabItem { Header = T("Kommentare", "Comments"), Content = new Panel { Children = { _comments, _noComments } } });
        _tabs.SelectionChanged += (_, _) => RefreshVisibleTab();
        _tabs.Padding = new Thickness(6, 4, 6, 0);
        _tabs.Loaded += (_, _) => Width = Math.Max(DefaultWidth, Math.Ceiling(_tabs.GetRealizedContainers().Sum(tab => tab.DesiredSize.Width)) + 1); // in one row, in the wide font of Ubuntu, too
        Child = _tabs;
        editor.Renderer.PictureReady += (_, _) =>
        {
            foreach (var thumbnail in _thumbnails.GetRealizedContainers().Select(container => container.FindDescendantOfType<PageThumbnail>()).OfType<PageThumbnail>())
            {
                thumbnail.InvalidateVisual();
            }
        };
        Refresh(PdfChange.All);
    }

    /// <summary>Which tab shows: 0 Seiten, 1 Lesezeichen, 2 Kommentare.</summary>
    public int SelectedTab
    {
        get => _tabs.SelectedIndex;
        set => _tabs.SelectedIndex = value;
    }

    public ListBox Thumbnails => _thumbnails;

    public ListBox Comments => _comments;

    public IReadOnlyList<int> SelectedPages() => _thumbnails.SelectedItems?.OfType<int>().Order().ToList() ?? [];

    public void ClearPageSelection()
    {
        _isUpdating = true;
        _thumbnails.SelectedItems?.Clear();
        _isUpdating = false;
    }

    public void SelectPages(IReadOnlyList<int> pages)
    {
        _isUpdating = true;
        _thumbnails.SelectedItems?.Clear();
        foreach (var page in pages)
        {
            _thumbnails.SelectedItems?.Add(page);
        }

        _isUpdating = false;
    }

    /// <summary>The document changed: the thumbnails follow the pages, the outline and the comments are read again.</summary>
    public void Refresh(PdfChange change)
    {
        if (change.Structure || _thumbnails.ItemCount != _editor.Document.PageCount)
        {
            _isUpdating = true;
            _thumbnails.ItemsSource = Enumerable.Range(0, _editor.Document.PageCount).ToList();
            _isUpdating = false;
        }

        if (change.Structure)
        {
            var outline = SafeOutline();
            _outline.ItemsSource = outline;
            _noOutline.IsVisible = outline.Count == 0;
        }

        RefreshVisibleTab();
    }

    /// <summary>The current page in the thumbnails: framed and scrolled into view.</summary>
    public void ShowCurrentPage(int page)
    {
        foreach (var thumbnail in _thumbnails.GetRealizedContainers().Select(container => container.FindDescendantOfType<PageThumbnail>()).OfType<PageThumbnail>())
        {
            thumbnail.InvalidateVisual();
        }

        if (page < _thumbnails.ItemCount)
        {
            _thumbnails.ScrollIntoView(page);
        }
    }

    public void ShowSelectedAnnotation(AnnotationRef? reference)
    {
        if (_tabs.SelectedIndex != 2)
        {
            return;
        }

        _isUpdating = true;
        _comments.SelectedItem = reference is { } selected
            ? (_comments.ItemsSource as IEnumerable<CommentRow>)?.FirstOrDefault(row => row.Page == selected.Page && row.Info.Index == selected.Index)
            : null;
        _isUpdating = false;
    }

    private void RefreshVisibleTab()
    {
        if (_tabs.SelectedIndex != 2)
        {
            return;
        }

        var rows = new List<CommentRow>();
        for (var page = 0; page < _editor.Document.PageCount; page++)
        {
            rows.AddRange(_editor.Annotations(page).Where(info => !info.IsHidden).Select(info => new CommentRow(page, info)));
        }

        _isUpdating = true;
        _comments.ItemsSource = rows;
        _noComments.IsVisible = rows.Count == 0;
        _isUpdating = false;
    }

    private IReadOnlyList<PdfOutlineItem> SafeOutline()
    {
        try
        {
            return _editor.Document.File.GetOutline();
        }
        catch (PdfException)
        {
            return [];
        }
    }

    private static Control CommentView(CommentRow row)
    {
        var title = F("Seite {0} · {1}", "Page {0} · {1}", row.Page + 1, PdfEditor.KindName(row.Info.Kind));
        var meta = string.Join(" · ", new[] { row.Info.Author, row.Info.Modified is { } modified ? Ui.FormatDateTime(modified) : null }.Where(part => !string.IsNullOrWhiteSpace(part)));
        var panel = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(2, 4),
            Children =
            {
                new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        if (meta.Length > 0)
        {
            panel.Children.Add(new TextBlock { Text = meta, FontSize = MatTokens.Type.FsSm, TextTrimming = TextTrimming.CharacterEllipsis }.Themed("MatText.Muted"));
        }

        if (!string.IsNullOrWhiteSpace(row.Info.Contents ?? row.Info.Name))
        {
            panel.Children.Add(new TextBlock { Text = row.Info.Contents ?? row.Info.Name, TextWrapping = TextWrapping.Wrap, MaxHeight = 60, TextTrimming = TextTrimming.CharacterEllipsis });
        }

        var swatch = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(new Color(row.Info.Color.A == 0 ? (byte)255 : row.Info.Color.A, row.Info.Color.R, row.Info.Color.G, row.Info.Color.B)), Margin = new Thickness(0, 4, 8, 4) };
        return new DockPanel { Children = { Ui.Docked(swatch, Dock.Left), panel } };
    }

    /// <summary>One line of the comments: the page and what the engine says about the annotation.</summary>
    public sealed record CommentRow(int Page, PdfAnnotationInfo Info);
}

/// <summary>A page in the side bar: its preview (drawn by the renderer), framed in the accent while it is the current page, with its number.</summary>
public sealed class PageThumbnail : Control
{
    private const double ThumbWidth = 150;

    private readonly PdfEditor _editor;
    private readonly int _page;

    public PageThumbnail(PdfEditor editor, int page)
    {
        _editor = editor;
        _page = page;
        AutomationProperties.SetName(this, F("Seite {0}", "Page {0}", page + 1));
        HorizontalAlignment = HorizontalAlignment.Center;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_page >= _editor.Document.PageCount)
        {
            return default;
        }

        var info = _editor.Document.PageInfo(_page);
        return new Size(ThumbWidth, ThumbWidth * info.Height / Math.Max(1, info.Width) + 22);
    }

    public override void Render(DrawingContext context)
    {
        if (_page >= _editor.Document.PageCount)
        {
            return;
        }

        var page = new Rect(0, 0, Bounds.Width, Bounds.Height - 22);
        var isCurrent = _page == _editor.CurrentPage;
        context.FillRectangle(DocumentPaint.Theme(this, "Mat.Border"), page.Inflate(isCurrent ? 2.5 : 1), 3);
        if (isCurrent)
        {
            context.FillRectangle(DocumentPaint.Theme(this, "Mat.Accent"), page.Inflate(2.5), 3);
        }

        context.FillRectangle(DocumentPaint.Of(MarkupPalette.Paper), page);
        if (_editor.Renderer.Preview(_page) is { } preview)
        {
            context.DrawImage(preview, new Rect(preview.Size), page);
        }
        else
        {
            _editor.Renderer.RequestPreviews([_page]);
        }

        var label = new FormattedText((_page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, Typeface.Default, 12, DocumentPaint.Theme(this, isCurrent ? "Mat.AccentText" : "Mat.TextMuted"));
        context.DrawText(label, new Point((Bounds.Width - label.Width) / 2, page.Bottom + 4));
    }
}
