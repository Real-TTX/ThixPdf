using MatDesktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Documents;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;
using ThixPdf.Shell;

namespace ThixPdf.Editor;

/// <summary>What a click on the pages does.</summary>
public enum EditorTool
{
    Select,
    Hand,
    Highlight,
    Underline,
    StrikeOut,
    Squiggly,
    Note,
    Ink,
    Rectangle,
    Ellipse,
    Line,
    Arrow,
    TextBox,
    Stamp,
    Signature,
    Initials,
    Check,
    Cross,
    Date,
    AddText,
    Image,
    Redact,
    FieldText,
    FieldMultiline,
    FieldCheckBox,
    FieldRadio,
    FieldCombo,
    FieldList,
    FieldSignature,
    Crop,
}

/// <summary>How the zoom follows the window.</summary>
public enum FitMode
{
    None,
    Width,
    Page,
}

/// <summary>An annotation of a page by its index (indices move when one is deleted: read again after every edit).</summary>
public readonly record struct AnnotationRef(int Page, int Index);

/// <summary>Selected text of one page: characters <see cref="Start"/> … <see cref="End"/> (exclusive).</summary>
public sealed record TextSelection(int Page, int Start, int End)
{
    public int Count => End - Start;
}

/// <summary>
/// ThixPdf's editor in the document window: the side bar (Seiten | Lesezeichen | Kommentare), the find bar and the pages (<see cref="PagesPanel"/>
/// in a scroll viewer). It keeps what the pages hold (annotations, form fields, links, text – read from the engine and kept until the next
/// edit), the tool and its colour, the selection (text or an annotation), the search hits, and runs every change through
/// <see cref="PdfDocument.Edit"/> (one undo step each). Errors of the engine show in the window's message bar.
/// </summary>
public sealed partial class PdfEditor : DocumentEditor
{
    private readonly DocumentWindow _window;
    private readonly Grid _root = new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*") };
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    private readonly Dictionary<int, IReadOnlyList<PdfAnnotationInfo>> _annotations = [];
    private readonly Dictionary<int, IReadOnlyList<PdfFormField>> _fields = [];
    private readonly Dictionary<int, IReadOnlyList<PdfLink>> _links = [];
    private readonly Dictionary<int, PdfPageText> _texts = [];
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private EditorTool _tool = EditorTool.Select;
    private MatRibbon? _ribbon;
    private string? _tabBeforeText;
    private FitMode _fit = FitMode.Width;
    private int _currentPage;
    private bool _isApplyingZoom;

    public PdfEditor(DocumentWindow window, PdfDocument document)
    {
        _window = window;
        Document = document;
        Renderer = new PageRenderer(document) { };
        Panel = new PagesPanel(this);
        _scroll.Content = Panel;
        _scroll.Use(Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty, "Mat.Bg");
        Sidebar = new PdfSidebar(this);
        FindBar = new PdfFindBar(this) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 28, 0) };
        var pagesArea = new Panel { Children = { _scroll, FindBar } };
        var splitter = new GridSplitter { Width = 1, ResizeDirection = GridResizeDirection.Columns }.Use(GridSplitter.BackgroundProperty, "Mat.Border");
        _root.Children.Add(Sidebar);
        _root.Children.Add(Ui.Cell(splitter, 0, 1));
        _root.Children.Add(Ui.Cell(pagesArea, 0, 2));
        _root.Use(Grid.BackgroundProperty, "Mat.Bg");

        Renderer.PictureReady += (_, _) => Panel.Redraw();
        Renderer.Options = RenderOptions();
        document.Edited += OnEdited;
        _scroll.ScrollChanged += (_, _) => OnScrolled();
        _scroll.SizeChanged += (_, _) =>
        {
            OnScrolled();
            ApplyFit();
        };
        _scroll.AddHandler(InputElement.PointerWheelChangedEvent, OnWheel, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Panel.KeyDown += OnPanelKeyDown;
        Panel.TextInput += OnPanelTextInput;
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            UpdateCurrentPage();
        };
        SettingsService.Changed += OnSettingsChanged;
        Dispatcher.UIThread.Post(ApplyFit, DispatcherPriority.Loaded);
    }

    public PdfDocument Document { get; }

    public DocumentWindow Window => _window;

    public PageRenderer Renderer { get; }

    public PagesPanel Panel { get; }

    public PdfSidebar Sidebar { get; }

    public PdfFindBar FindBar { get; }

    public ScrollViewer ScrollViewer => _scroll;

    public override Control View => _root;

    /// <summary>The page in the middle of the view (0-based).</summary>
    public int CurrentPage => _currentPage;

    public FitMode Fit
    {
        get => _fit;
        set
        {
            _fit = value;
            ApplyFit();
            CommandsChanged();
        }
    }

    public EditorTool Tool
    {
        get => _tool;
        set
        {
            if (_tool == value)
            {
                return;
            }

            CommitOpenEditors();
            CancelGesture();
            _tool = value;
            Panel.Cursor = CursorOf(value);
            if (value != EditorTool.Select)
            {
                ClearSelection();
            }

            CommandsChanged();
            ToolChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ToolChanged;

    /// <summary>The colour of the markup tools (Hervorheben …).</summary>
    public string MarkupColor { get; set; } = MarkupPalette.Highlight[0].Color;

    /// <summary>The colour of ink, shapes and text boxes.</summary>
    public string InkColor { get; set; } = MarkupPalette.Ink[0].Color;

    /// <summary>The line width of ink and shapes in points.</summary>
    public double LineWidth { get; set; } = 2;

    /// <summary>The font size of new text boxes and text.</summary>
    public double FontSize { get; set; } = 12;

    /// <summary>The stamp the stamp tool places (null: the first one).</summary>
    public Guid? StampId { get; set; }

    /// <summary>The signature the signature tool places (null: the default one).</summary>
    public Guid? SignatureId { get; set; }

    /// <summary>The text of the page view's status: "Seite 2 von 12".</summary>
    public string PageStatus => Document.PageCount == 0 ? T("Keine Seiten", "No pages") : F("Seite {0} von {1}", "Page {0} of {1}", _currentPage + 1, Document.PageCount);

    // ===== What the pages hold (read once per state) =====

    public IReadOnlyList<PdfAnnotationInfo> Annotations(int page) =>
        _annotations.TryGetValue(page, out var list) ? list : _annotations[page] = Safe(() => Document.File.GetAnnotations(page), []);

    public IReadOnlyList<PdfFormField> FormFields(int page) =>
        _fields.TryGetValue(page, out var list) ? list : _fields[page] = Safe(() => Document.File.GetFormFields(page), []);

    public IReadOnlyList<PdfLink> Links(int page) =>
        _links.TryGetValue(page, out var list) ? list : _links[page] = Safe(() => Document.File.GetLinks(page), []);

    public PdfPageText? Text(int page) =>
        _texts.TryGetValue(page, out var text) ? text : Safe<PdfPageText?>(() => _texts[page] = Document.File.GetText(page), null);

    // ===== Zoom and navigation =====

    protected override void OnZoomChanged(double zoom)
    {
        if (!_isApplyingZoom)
        {
            _fit = FitMode.None;
        }

        // keep the point in the middle of the view where it is
        var viewport = new Rect(_scroll.Offset.X, _scroll.Offset.Y, _scroll.Viewport.Width, _scroll.Viewport.Height);
        var anchorPage = Panel.PageRects.Count > 0 ? Panel.PageAt(viewport.Center) : -1;
        var anchor = anchorPage >= 0 ? Panel.ToPage(anchorPage, viewport.Center) : default;
        Panel.Zoom = zoom;
        if (_frameEditor is { } frameEditor)
        {
            frameEditor.Scale = Panel.Scale;
        }

        Panel.UpdateLayout();
        if (anchorPage >= 0 && anchorPage < Panel.PageRects.Count)
        {
            var point = Panel.ToPanel(anchorPage, anchor);
            _scroll.Offset = new Vector(Math.Max(0, point.X - viewport.Width / 2), Math.Max(0, point.Y - viewport.Height / 2));
        }

        OnScrolled();
        CommandsChanged();
    }

    /// <summary>Seitenbreite / Ganze Seite: the zoom that fits the widest page (or the current page) into the view.</summary>
    public void ApplyFit()
    {
        if (_fit == FitMode.None || Document.PageCount == 0 || _scroll.Viewport.Width <= 0)
        {
            return;
        }

        var page = Document.PageInfo(Math.Min(_currentPage, Document.PageCount - 1));
        var widest = Enumerable.Range(0, Math.Min(Document.PageCount, 50)).Max(index => Document.PageInfo(index).Width);
        var width = (_scroll.Bounds.Width - 2 * PagesPanel.PageMargin - 18) / (widest * 96 / 72) * 100;
        var height = (_scroll.Bounds.Height - 2 * PagesPanel.PageMargin) / (page.Height * 96 / 72) * 100;
        var zoom = _fit == FitMode.Width ? width : Math.Min(width, height);
        _isApplyingZoom = true;
        try
        {
            Zoom = Math.Clamp(Math.Floor(zoom), MinZoom, MaxZoom);
        }
        finally
        {
            _isApplyingZoom = false;
        }
    }

    /// <summary>Shows page <paramref name="page"/> at the top (or <paramref name="point"/> of it, a little below the top).</summary>
    public void GoToPage(int page, PdfPoint? point = null)
    {
        if (Document.PageCount == 0)
        {
            return;
        }

        page = Math.Clamp(page, 0, Document.PageCount - 1);
        Panel.UpdateLayout();
        if (page >= Panel.PageRects.Count)
        {
            return;
        }

        var target = point is { } at ? Panel.ToPanel(page, at) : Panel.PageRects[page].TopLeft;
        var y = point is null ? Panel.PageRects[page].Y - PagesPanel.Gap : target.Y - 60;
        _scroll.Offset = new Vector(_scroll.Offset.X, Math.Max(0, y));
        _currentPage = page;
        StatusChanged();
    }

    /// <summary>Makes <paramref name="rect"/> of a page visible (a search hit) without jumping when it is already in view.</summary>
    public void Reveal(int page, PdfRect rect)
    {
        Panel.UpdateLayout();
        if (page >= Panel.PageRects.Count)
        {
            return;
        }

        var target = Panel.ToPanel(page, rect);
        var viewport = new Rect(_scroll.Offset.X, _scroll.Offset.Y, _scroll.Viewport.Width, _scroll.Viewport.Height);
        if (viewport.Contains(target))
        {
            return;
        }

        _scroll.Offset = new Vector(Math.Max(0, target.X - viewport.Width / 3), Math.Max(0, target.Y - viewport.Height / 3));
    }

    public override void RequestZoomLevel() => Fit = FitMode.Width;

    public override void FocusDocument()
    {
        if (_frameEditor is { } editor)
        {
            editor.Focus();
            return;
        }

        Panel.Focus();
    }

    /// <summary>Saving keeps what an open text frame or field holds first.</summary>
    public override Task<bool> ConfirmSaveAsync(string path)
    {
        CommitNudge();
        CommitOpenEditors();
        return base.ConfirmSaveAsync(path);
    }

    public override void UpdateStatus(DocumentStatusBar statusBar)
    {
        statusBar.SetItem("page", PageStatus);
        var selection = SelectedAnnotation is { } selected && Annotation(selected) is { } info
            ? F("{0} ausgewählt", "{0} selected", KindName(info.Kind))
            : _frameEditor is not null ? T("Text bearbeiten – Esc oder ein Klick daneben schließt den Rahmen", "Editing text – Esc or a click beside it closes the frame")
            : SelectedElement is { } element && Element(element) is { } elementInfo ? ElementHint(elementInfo)
            : SelectedField is { } field && Field(field) is { } formField ? F("Feld „{0}“ ausgewählt – ziehen verschiebt, Doppelklick öffnet die Eigenschaften", "Field “{0}” selected – drag to move, double-click opens the properties", formField.Name)
            : TextSelection is { Count: > 0 } text ? (text.Count == 1 ? T("1 Zeichen markiert", "1 character selected") : F("{0} Zeichen markiert", "{0} characters selected", text.Count)) : ToolHint();
        statusBar.SetItem("selection", selection);
    }

    public override void RibbonBound(DocumentWindow window)
    {
        if (_ribbon is null)
        {
            _ribbon = window.Ribbon;
            _ribbon.SelectedTabChanged += OnRibbonTabChanged;
        }

        CommandsChanged();
    }

    /// <summary>The tab Formular (and Feld) turns the fields into objects to arrange; another tab of its own turns them back into fields to fill.</summary>
    private void OnRibbonTabChanged(object? sender, MatRibbonTab tab)
    {
        if (tab.Id is "form" or "field")
        {
            IsDesigningForm = true;
        }
        else if (tab.Context is null)
        {
            IsDesigningForm = false;
        }
    }

    public override void Detach()
    {
        if (_ribbon is not null)
        {
            _ribbon.SelectedTabChanged -= OnRibbonTabChanged;
        }

        Document.Edited -= OnEdited;
        SettingsService.Changed -= OnSettingsChanged;
        CommitOpenEditors();
        Renderer.Dispose();
        Document.Dispose(); // the window let go of it (closed, or another document came in its place)
    }

    // ===== Edits =====

    /// <summary>
    /// One change of the document (one undo step); false when the engine refused it (the message bar says why). <paramref name="pages"/>:
    /// the pages it touched (null: all).
    /// </summary>
    public bool Edit(string description, Action<PdfFile> change, IReadOnlyList<int>? pages = null, bool structure = false)
    {
        try
        {
            Document.Edit(description, change, pages, structure);
            return true;
        }
        catch (Exception exception) when (exception is PdfException or BusinessException or ArgumentException or InvalidOperationException)
        {
            _window.ShowMessage(exception.Message, InfoSeverity.Error, isClosable: true);
            return false;
        }
    }

    /// <summary>A change of the bytes (form fields, digital signature, password-free copy): one undo step; false on a refusal.</summary>
    public bool Transform(string description, Func<byte[], byte[]> transform)
    {
        try
        {
            Document.Transform(description, transform);
            return true;
        }
        catch (Exception exception) when (exception is PdfException or BusinessException or ArgumentException or InvalidOperationException)
        {
            _window.ShowMessage(exception.Message, InfoSeverity.Error, isClosable: true);
            return false;
        }
    }

    /// <summary>The author written into new annotations (Einstellungen › Benutzername).</summary>
    public static string Author => SettingsService.AuthorName;

    /// <summary>The ribbon and the search follow the state (tool, selection, zoom).</summary>
    public void CommandsChanged()
    {
        _window.Commands.Invalidate();
        StatusChanged();
    }

    public void StatusChanged() => UpdateStatus(_window.StatusBar);

    /// <summary>Draws again (after a change of the selection or the tool's feedback).</summary>
    public void Redraw() => Panel.Redraw();

    private void OnEdited(object? sender, PdfChange change)
    {
        _design = null;
        if (change.Structure)
        {
            _annotations.Clear();
            _fields.Clear();
            _links.Clear();
            _texts.Clear();
            _elements.Clear();
        }
        else
        {
            foreach (var page in change.Pages ?? [.. _annotations.Keys.Concat(_fields.Keys).Concat(_texts.Keys).Concat(_elements.Keys).Distinct()])
            {
                _annotations.Remove(page);
                _fields.Remove(page);
                _links.Remove(page);
                _texts.Remove(page);
                _elements.Remove(page);
            }

            if (change.Pages is null)
            {
                _annotations.Clear();
                _fields.Clear();
                _links.Clear();
                _texts.Clear();
                _elements.Clear();
            }
        }

        if (SelectedAnnotation is { } selected && (selected.Page >= Document.PageCount || selected.Index >= Annotations(selected.Page).Count))
        {
            SelectedAnnotation = null;
        }

        if (TextSelection is { } text && text.Page >= Document.PageCount)
        {
            TextSelection = null;
        }

        if (SelectedElement is { } element && Element(element) is null)
        {
            SelectedElement = null;
        }

        if (SelectedField is { } field && Field(field) is null)
        {
            SelectedField = null;
        }

        UpdateContexts();

        SearchHits = [];
        Renderer.Invalidate(change);
        Panel.InvalidateMeasure();
        Panel.Redraw();
        _currentPage = Math.Clamp(_currentPage, 0, Math.Max(0, Document.PageCount - 1));
        Sidebar.Refresh(change);
        CommandsChanged();
        Dispatcher.UIThread.Post(OnScrolled, DispatcherPriority.Background);
    }

    private void OnScrolled()
    {
        Panel.Viewport = new Rect(_scroll.Offset.X, _scroll.Offset.Y, _scroll.Viewport.Width, _scroll.Viewport.Height);
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void UpdateCurrentPage()
    {
        var page = Panel.CurrentPage();
        if (page == _currentPage)
        {
            return;
        }

        _currentPage = page;
        StatusChanged();
        Sidebar.ShowCurrentPage(page);
        _window.Commands.Invalidate();
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0)
        {
            return;
        }

        Zoom = e.Delta.Y > 0 ? Zoom * 1.1 : Zoom / 1.1;
        e.Handled = true;
    }

    private void OnSettingsChanged(object? sender, AppSettings settings) => Dispatcher.UIThread.Post(() =>
    {
        if (RenderOptions() is var options && options != Renderer.Options)
        {
            Renderer.Options = options; // only a change of the drawing draws again (the settings change for many reasons)
        }
    });

    /// <summary>How the engine draws: form fields tinted while ThixPdf shows them (Ausfüllen › Felder hervorheben).</summary>
    public PdfRenderOptions RenderOptions() => new()
    {
        FormFieldHighlight = HighlightFields ? ToPdfColor(MarkupPalette.FieldHighlight).WithAlpha(110) : null,
    };

    /// <summary>Tint the form fields (on by default; remembered).</summary>
    public bool HighlightFields
    {
        get => SettingsService.AppValue("highlightFields") != "0";
        set
        {
            SettingsService.RememberAppValue("highlightFields", value ? "1" : "0");
            Renderer.Options = RenderOptions();
            CommandsChanged();
        }
    }

    public static PdfColor ToPdfColor(string hex)
    {
        var value = ColorValue.Parse(hex);
        return new PdfColor(value.R, value.G, value.B, value.A);
    }

    private T Safe<T>(Func<T> read, T fallback)
    {
        try
        {
            return read();
        }
        catch (Exception exception) when (exception is PdfException or ObjectDisposedException or ArgumentOutOfRangeException)
        {
            return fallback;
        }
    }

    private static Cursor CursorOf(EditorTool tool) => tool switch
    {
        EditorTool.Select => Cursor.Default,
        EditorTool.Hand => new Cursor(StandardCursorType.Hand),
        EditorTool.Highlight or EditorTool.Underline or EditorTool.StrikeOut or EditorTool.Squiggly => new Cursor(StandardCursorType.Ibeam),
        _ => new Cursor(StandardCursorType.Cross),
    };

    public static string KindName(PdfAnnotationKind kind) => kind switch
    {
        PdfAnnotationKind.Highlight => T("Hervorhebung", "Highlight"),
        PdfAnnotationKind.Underline => T("Unterstreichung", "Underline"),
        PdfAnnotationKind.StrikeOut => T("Durchstreichung", "Strikethrough"),
        PdfAnnotationKind.Squiggly => T("Wellenlinie", "Squiggly"),
        PdfAnnotationKind.Note => T("Notiz", "Note"),
        PdfAnnotationKind.Ink => T("Freihandzeichnung", "Freehand drawing"),
        PdfAnnotationKind.Rectangle => T("Rechteck", "Rectangle"),
        PdfAnnotationKind.Ellipse => T("Ellipse", "Ellipse"),
        PdfAnnotationKind.Line => T("Linie", "Line"),
        PdfAnnotationKind.Arrow => T("Pfeil", "Arrow"),
        PdfAnnotationKind.TextBox => T("Textfeld", "Text box"),
        PdfAnnotationKind.Signature => T("Signatur", "Signature"),
        PdfAnnotationKind.Stamp => T("Stempel", "Stamp"),
        PdfAnnotationKind.Image => T("Bild", "Image"),
        _ => T("Kommentar", "Comment"),
    };

    private static string ElementHint(PdfElementInfo element) => element.Kind == PdfElementKind.Image
        ? T("Bild ausgewählt – ziehen verschiebt, die Griffe ändern die Größe, Strg+Ziehen kopiert", "Image selected – drag to move, the handles resize, Ctrl+drag copies")
        : T("Textrahmen ausgewählt – Klicken oder Eingabe schreibt hinein, ziehen verschiebt", "Text frame selected – click or Enter to type in it, drag to move");

    private string ToolHint() => _tool switch
    {
        EditorTool.Select when _isDesigningForm => T("Felder anklicken und ziehen, die Griffe ändern die Größe, ein Doppelklick öffnet die Eigenschaften", "Click and drag fields, the handles resize, a double-click opens the properties"),
        EditorTool.Select => FormFields(_currentPage).Count > 0 ? T("Klicken Sie in ein Formularfeld, um es auszufüllen", "Click a form field to fill it in") : "",
        EditorTool.Hand => T("Ziehen, um die Seiten zu verschieben", "Drag to move the pages"),
        EditorTool.Highlight or EditorTool.Underline or EditorTool.StrikeOut or EditorTool.Squiggly => T("Text markieren – oder einen Bereich aufziehen", "Select text – or drag out an area"),
        EditorTool.Note => T("Klicken, wo die Notiz stehen soll", "Click where the note should go"),
        EditorTool.Ink => T("Zeichnen Sie mit gedrückter Maustaste", "Draw while holding down the mouse button"),
        EditorTool.Rectangle or EditorTool.Ellipse or EditorTool.Line or EditorTool.Arrow => T("Form aufziehen", "Drag out the shape"),
        EditorTool.TextBox or EditorTool.AddText => T("Klicken oder ein Feld aufziehen, dann schreiben", "Click or drag out a box, then type"),
        EditorTool.Stamp => T("Klicken, wo der Stempel stehen soll", "Click where the stamp should go"),
        EditorTool.Signature or EditorTool.Initials => T("Klicken, wo die Signatur stehen soll", "Click where the signature should go"),
        EditorTool.Check or EditorTool.Cross or EditorTool.Date => T("Klicken, wo es stehen soll", "Click where it should go"),
        EditorTool.Image => T("Klicken, wo das Bild stehen soll", "Click where the image should go"),
        EditorTool.Redact => T("Bereich aufziehen, der geschwärzt wird", "Drag out the area to redact"),
        EditorTool.Crop => T("Bereich aufziehen, der von der Seite bleibt", "Drag out the area of the page to keep"),
        _ => T("Feld aufziehen", "Drag out the field"),
    };
}
