using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>An element of a page by its id (text frame, picture, watermark, header/footer – <see cref="PdfFile.GetElements"/>).</summary>
public readonly record struct ElementRef(int Page, string Id);

/// <summary>
/// The elements of the pages like objects in Word: text frames written in place with paragraphs and looks, pictures, both selected, moved, resized,
/// copied, brought to the front or back and deleted; the watermark and header/footer opened with a double click. Every change is one undo step.
/// </summary>
public sealed partial class PdfEditor
{
    /// <summary>The distance of a new text frame from the right edge of the page (2 cm), like Word's margin.</summary>
    public const double FrameMargin = 56.7;

    private readonly Dictionary<int, IReadOnlyList<PdfElementInfo>> _elements = [];
    private TextFrameEditor? _frameEditor;

    /// <summary>The selected element (a drag moves it, the handles resize it, Entf deletes it).</summary>
    public ElementRef? SelectedElement { get; private set; }

    /// <summary>The text frame being written, or null.</summary>
    public TextFrameEditor? FrameEditor => _frameEditor;

    public IReadOnlyList<PdfElementInfo> Elements(int page) =>
        _elements.TryGetValue(page, out var list) ? list : _elements[page] = Safe(() => Document.File.GetElements(page), []);

    /// <summary>The info of an element (null when it is gone).</summary>
    public PdfElementInfo? Element(ElementRef reference) =>
        reference.Page < Document.PageCount ? Elements(reference.Page).FirstOrDefault(element => element.Id == reference.Id) : null;

    /// <summary>The selected element when it is a text frame.</summary>
    public PdfElementInfo? SelectedTextFrame => SelectedElement is { } selected && Element(selected) is { Kind: PdfElementKind.TextFrame } info ? info : null;

    /// <summary>The selected element when it is a picture.</summary>
    public PdfElementInfo? SelectedImage => SelectedElement is { } selected && Element(selected) is { Kind: PdfElementKind.Image } info ? info : null;

    public void SelectElement(ElementRef? reference)
    {
        SelectedElement = reference;
        if (reference is not null)
        {
            SelectedAnnotation = null;
            SelectedField = null;
            TextSelection = null;
        }

        SelectionChanged();
    }

    /// <summary>Nothing selected any more (annotation, element, field, text).</summary>
    public void ClearSelection()
    {
        SelectedAnnotation = null;
        SelectedElement = null;
        SelectedField = null;
        TextSelection = null;
        SelectionChanged();
    }

    /// <summary>The ribbon's contextual tabs follow the selection (Kommentar, Text, Bild, Feld), the side bar and the pages show it.</summary>
    private void SelectionChanged()
    {
        UpdateContexts();
        Sidebar.ShowSelectedAnnotation(SelectedAnnotation);
        Redraw();
        CommandsChanged();
    }

    /// <summary>The contextual tabs of the ribbon as the selection wants them.</summary>
    private void UpdateContexts()
    {
        if (_window.RibbonDefinition is { } ribbon)
        {
            Toggle(PdfRibbon.AnnotationContext, SelectedAnnotation is not null);
            Toggle(PdfRibbon.TextFrameContext, _frameEditor is not null || SelectedTextFrame is not null);
            Toggle(PdfRibbon.ImageContext, SelectedImage is not null);
            Toggle(PdfRibbon.FieldContext, SelectedField is not null);

            if (_tabBeforeText is { } previous && _frameEditor is null && SelectedTextFrame is null)
            {
                _tabBeforeText = null;
                _ribbon?.SelectTab(previous);
            }

            void Toggle(string context, bool show)
            {
                if (show)
                {
                    ribbon.ShowContext(context);
                }
                else
                {
                    ribbon.HideContext(context);
                }
            }
        }
    }

    /// <summary>The topmost text frame or picture under a point.</summary>
    private ElementRef? HitElement(int page, PdfPoint point)
    {
        var tolerance = HitTolerance / Math.Max(0.2, Panel.Scale);
        foreach (var element in Elements(page).Reverse())
        {
            if (element.Kind is PdfElementKind.TextFrame or PdfElementKind.Image && element.Rect.Inflate(tolerance, tolerance).Contains(point))
            {
                return new ElementRef(page, element.Id);
            }
        }

        return null;
    }

    /// <summary>The watermark or header/footer under a point (a double click opens its dialog).</summary>
    private PdfElementInfo? HitDecoration(int page, PdfPoint point) =>
        Elements(page).LastOrDefault(element => element.Kind is PdfElementKind.Watermark or PdfElementKind.HeaderFooter && element.Rect.Contains(point));

    // ===== Text frames =====

    /// <summary>
    /// Einfügen › Text: a new frame at a click (from the click to the right margin, one line high) or in a dragged rectangle; the caret is in it, typing
    /// writes into it.
    /// </summary>
    public void StartTextFrame(int page, PdfPoint at, PdfRect? dragged = null)
    {
        var info = Document.PageInfo(page);
        var style = TextFrameEditing.NewStyle(FontSize, ToPdfColor(MarkupPalette.Text));
        var rect = dragged ?? NewFrameRect(info, at, style.Size);
        rect = ClampToPage(page, rect with { Width = Math.Max(rect.Width, 24) });
        Tool = EditorTool.Select; // before the frame opens: a change of the tool closes open fields
        ClearSelection();
        OpenFrameEditor(page, rect, null, TextFrameEditing.Empty(style), null);
    }

    private static PdfRect NewFrameRect(PdfPageInfo info, PdfPoint at, double fontSize)
    {
        var left = at.X < FrameMargin ? FrameMargin : at.X;
        var width = Math.Max(120, info.Width - FrameMargin - left);
        if (left + width > info.Width)
        {
            left = Math.Max(0, info.Width - width);
        }

        var height = fontSize * 1.4 + 4;
        return new PdfRect(left, Math.Max(0, at.Y - height / 2), width, height);
    }

    /// <summary>Writes into an existing frame: the caret at <paramref name="at"/> (a point of the page) or at the end.</summary>
    public void EditTextFrame(ElementRef reference, PdfPoint? at = null)
    {
        if (Element(reference) is not { Kind: PdfElementKind.TextFrame } info)
        {
            return;
        }

        PdfTextFrame frame;
        try
        {
            frame = Document.File.GetTextFrame(reference.Page, reference.Id);
        }
        catch (PdfException exception)
        {
            _window.ShowMessage(F("Der Text lässt sich nicht bearbeiten: {0}", "The text cannot be edited: {0}", exception.Message), InfoSeverity.Error, isClosable: true);
            return;
        }

        Tool = EditorTool.Select;
        OpenFrameEditor(reference.Page, info.Rect, reference.Id, frame, at);
    }

    private void OpenFrameEditor(int page, PdfRect rect, string? id, PdfTextFrame frame, PdfPoint? caretAt)
    {
        var editor = new TextFrameEditor(frame, rect.Width, rect.Height)
        {
            Scale = Panel.Scale,
            // an existing frame is covered while it is written (the page still shows its old text); a new one lets the page show through
            Background = id is null ? null : frame.Fill is { } fill ? $"#{fill.R:X2}{fill.G:X2}{fill.B:X2}" : MarkupPalette.Paper,
        };
        Avalonia.Automation.AutomationProperties.SetName(editor, T("Textrahmen", "Text frame"));
        if (caretAt is { } point)
        {
            editor.PlaceCaretAt(point.X - rect.X, point.Y - rect.Y);
        }

        var placed = rect with { Height = editor.HeightInPoints };
        OpenEditor(page, placed, editor, () => CommitFrame(page, id, rect, editor), closeOnFocusLoss: false);
        _frameEditor = editor;
        editor.FrameChanged += (_, _) =>
        {
            if (_openEditor is { } host && ReferenceEquals(_frameEditor, editor))
            {
                PagesPanel.SetAnchor(host, new PageAnchor(page, rect with { Height = editor.HeightInPoints }));
                Panel.InvalidateArrange();
            }
        };
        editor.SelectionChanged += (_, _) => CommandsChanged();
        editor.CloseRequested += (_, _) => CommitOpenEditors();
        SelectedElement = id is null ? null : new ElementRef(page, id);
        SelectionChanged();

        // the looks of the text are at hand while it is written: the tab Text comes forward (and the tab before it comes back afterwards)
        if (_ribbon is { SelectedTab: { Context: null } current } ribbon && current.Id != "text")
        {
            _tabBeforeText = current.Id;
            ribbon.SelectTab("text");
        }
    }

    /// <summary>The frame closes: new text is written, changed text replaces the old, a frame emptied is removed (one undo step).</summary>
    private bool CommitFrame(int page, string? id, PdfRect rect, TextFrameEditor editor)
    {
        _frameEditor = null;
        var frame = editor.Frame;
        try
        {
            if (!editor.IsModified)
            {
                return true;
            }

            if (TextFrameEditing.IsEmpty(frame))
            {
                if (id is not null && Edit("Textrahmen löschen", file => file.RemoveElement(page, id), [page]))
                {
                    SelectedElement = null;
                }

                return true;
            }

            if (id is null)
            {
                string? created = null;
                if (Edit("Text", file => created = file.AddTextFrame(page, rect, frame), [page]) && created is not null)
                {
                    SelectedElement = new ElementRef(page, created);
                }

                return true;
            }

            Edit("Text bearbeiten", file => file.SetTextFrame(page, id, frame), [page]);
            return true;
        }
        finally
        {
            SelectionChanged();
        }
    }

    // ===== Formatting (the ribbon's Text tab) =====

    /// <summary>True when the ribbon's text formatting applies: a frame being written or a selected frame (then to all of its text).</summary>
    public bool CanFormatText => _frameEditor is not null || SelectedTextFrame is not null;

    /// <summary>The looks the ribbon shows (null: nothing to format).</summary>
    public TextFormat? TextFormat
    {
        get
        {
            if (_frameEditor is { } editor)
            {
                return editor.Format;
            }

            if (SelectedTextFrame is { } info && SelectedFrame(info) is { } frame)
            {
                var all = TextFrameEditing.All(frame);
                return TextFrameEditing.FormatOf(frame, all.Start, all.End);
            }

            return null;
        }
    }

    /// <summary>The text frame itself (fill and border of the frame being written or selected), or null.</summary>
    public PdfTextFrame? FormattedFrame => _frameEditor?.Frame ?? (SelectedTextFrame is { } info ? SelectedFrame(info) : null);

    /// <summary>Character formatting: the selection of the frame being written, or all text of the selected frame.</summary>
    public void FormatText(string description, Func<PdfTextStyle, PdfTextStyle> change)
    {
        if (_frameEditor is { } editor)
        {
            editor.ApplyStyle(change);
            RefocusFrame();
            return;
        }

        ChangeSelectedFrame(description, frame =>
        {
            var all = TextFrameEditing.All(frame);
            return TextFrameEditing.ApplyStyle(frame, all.Start, all.End, change);
        });
    }

    /// <summary>Paragraph formatting: the paragraphs of the selection, or all of the selected frame.</summary>
    public void FormatParagraphs(string description, Func<PdfParagraph, PdfParagraph> change)
    {
        if (_frameEditor is { } editor)
        {
            editor.ApplyParagraphs(change);
            RefocusFrame();
            return;
        }

        ChangeSelectedFrame(description, frame =>
        {
            var all = TextFrameEditing.All(frame);
            return TextFrameEditing.ApplyParagraphs(frame, all.Start, all.End, change);
        });
    }

    public void ToggleTextList(PdfListStyle style)
    {
        if (_frameEditor is { } editor)
        {
            editor.ToggleList(style);
            RefocusFrame();
            return;
        }

        ChangeSelectedFrame(style == PdfListStyle.Bullet ? "Aufzählung" : "Nummerierung", frame =>
        {
            var all = TextFrameEditing.All(frame);
            return TextFrameEditing.ToggleList(frame, all.Start, all.End, style);
        });
    }

    public void ChangeTextIndent(int steps)
    {
        if (_frameEditor is { } editor)
        {
            editor.ChangeIndent(steps);
            RefocusFrame();
            return;
        }

        ChangeSelectedFrame("Einzug", frame =>
        {
            var all = TextFrameEditing.All(frame);
            return TextFrameEditing.ChangeIndent(frame, all.Start, all.End, steps);
        });
    }

    /// <summary>Füllung / Rahmenlinie of the frame (null: none).</summary>
    public void SetFrameLook(string description, Func<PdfTextFrame, PdfTextFrame> change)
    {
        if (_frameEditor is not null)
        {
            CommitOpenEditors();
        }

        ChangeSelectedFrame(description, change);
    }

    private void ChangeSelectedFrame(string description, Func<PdfTextFrame, PdfTextFrame> change)
    {
        if (SelectedTextFrame is not { } info || SelectedFrame(info) is not { } frame)
        {
            return;
        }

        var page = info.PageIndex;
        var id = info.Id;
        Edit(description, file => file.SetTextFrame(page, id, change(frame)), [page]);
    }

    private PdfTextFrame? SelectedFrame(PdfElementInfo info) => Safe<PdfTextFrame?>(() => Document.File.GetTextFrame(info.PageIndex, info.Id), null);

    /// <summary>After a click into the ribbon the keyboard goes back into the frame being written.</summary>
    private void RefocusFrame()
    {
        if (_frameEditor is { } editor)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => editor.Focus(), Avalonia.Threading.DispatcherPriority.Input);
        }

        CommandsChanged();
    }

    // ===== Pictures =====

    /// <summary>Einfügen › Bild: chosen in the system's dialog, at its natural size (at most half the page wide), centred on the point.</summary>
    private async Task PlaceImageAsync(int page, PdfPoint point)
    {
        if (await PickImageAsync(T("Bild einfügen", "Insert image")) is not { } picked)
        {
            return;
        }

        var (image, name) = picked;
        var info = Document.PageInfo(page);
        var width = Math.Min(image.Width * 72 / Math.Max(72, image.DpiX), info.Width / 2);
        var height = width * image.Height / Math.Max(1, image.Width);
        var rect = ClampToPage(page, new PdfRect(point.X - width / 2, point.Y - height / 2, width, height));
        string? created = null;
        if (Edit("Bild einfügen", file => created = file.AddImage(page, rect, image, name), [page]))
        {
            Tool = EditorTool.Select;
            SelectElement(created is { Length: > 0 } id ? new ElementRef(page, id) : null);
        }
    }

    /// <summary>Bild › Ersetzen: another picture in the place of the selected one (same rectangle).</summary>
    public async Task ReplaceSelectedImageAsync()
    {
        if (SelectedImage is not { } info || await PickImageAsync(T("Bild ersetzen", "Replace image")) is not { } picked)
        {
            return;
        }

        var page = info.PageIndex;
        var id = info.Id;
        string? created = null;
        if (Edit("Bild ersetzen", file =>
            {
                file.RemoveElement(page, id);
                created = file.AddImage(page, info.Rect, picked.Image, picked.Name);
            }, [page]))
        {
            SelectElement(created is { Length: > 0 } newId ? new ElementRef(page, newId) : null);
        }
    }

    private async Task<(PdfImage Image, string Name)?> PickImageAsync(string title)
    {
        var files = await _window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(T("Bilder", "Images")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp"] }],
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
        {
            return null;
        }

        try
        {
            return (PdfImage.FromEncoded(await File.ReadAllBytesAsync(path)), Path.GetFileName(path));
        }
        catch (Exception exception) when (exception is PdfException or IOException)
        {
            _window.ShowMessage(F("Das Bild lässt sich nicht einfügen: {0}", "The image cannot be inserted: {0}", exception.Message), InfoSeverity.Error, isClosable: true);
            return null;
        }
    }

    // ===== Arranging =====

    private void MoveElement(ElementRef reference, PdfRect rect, string description)
    {
        rect = ClampToPage(reference.Page, rect);
        if (Edit(description, file => file.SetElementRect(reference.Page, reference.Id, rect), [reference.Page]))
        {
            SelectElement(reference);
        }
    }

    /// <summary>A copy of an element at <paramref name="rect"/> (Strg while dragging, Duplizieren); the copy is selected.</summary>
    private void DuplicateElement(ElementRef reference, PdfRect rect)
    {
        rect = ClampToPage(reference.Page, rect);
        string? created = null;
        if (Edit("Duplizieren", file => created = file.DuplicateElement(reference.Page, reference.Id, reference.Page, rect), [reference.Page]) && created is not null)
        {
            SelectElement(new ElementRef(reference.Page, created));
        }
    }

    /// <summary>In den Vordergrund / In den Hintergrund.</summary>
    public void ArrangeSelected(PdfElementOrder order)
    {
        if (SelectedElement is not { } selected)
        {
            return;
        }

        Edit(order == PdfElementOrder.Front ? "In den Vordergrund" : "In den Hintergrund", file => file.SetElementOrder(selected.Page, selected.Id, order), [selected.Page]);
    }

    private void DeleteSelectedElement()
    {
        if (SelectedElement is not { } selected || Element(selected) is not { } info)
        {
            return;
        }

        if (Edit(info.Kind == PdfElementKind.Image ? "Bild löschen" : "Textrahmen löschen", file => file.RemoveElement(selected.Page, selected.Id), [selected.Page]))
        {
            SelectElement(null);
        }
    }

    /// <summary>Duplizieren: the selected element or form field once more, a little below it.</summary>
    public void DuplicateSelected()
    {
        if (SelectedElement is { } element && Element(element) is { } info)
        {
            DuplicateElement(element, info.Rect.Offset(0, info.Rect.Height + 8));
            return;
        }

        if (SelectedField is { } field && Field(field) is { } formField)
        {
            DuplicateField(field, formField.Rect.Offset(0, formField.Rect.Height + 8));
        }
    }

    /// <summary>Entf: whatever is selected goes (comment, element or form field).</summary>
    public void DeleteSelection()
    {
        if (SelectedAnnotation is not null)
        {
            DeleteSelectedAnnotation();
        }
        else if (SelectedElement is not null)
        {
            DeleteSelectedElement();
        }
        else if (SelectedField is not null)
        {
            DeleteSelectedField();
        }
    }

    /// <summary>True when something deletable is selected.</summary>
    public bool HasSelection => SelectedAnnotation is not null || SelectedElement is not null || SelectedField is not null;

    // ===== Nudging with the arrow keys =====

    private PdfPoint _nudge;
    private Avalonia.Threading.DispatcherTimer? _nudgeTimer;

    /// <summary>
    /// Arrow keys move the selection by a point (Umschalt: 10 points). The steps add up while keys are pressed and are written as one change when
    /// they stop (a field is rewritten as a whole each time).
    /// </summary>
    private void Nudge(double dx, double dy)
    {
        _nudge = _nudge.Offset(dx, dy);
        _nudgeTimer ??= new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _nudgeTimer.Stop();
        _nudgeTimer.Tick -= OnNudgeTimer;
        _nudgeTimer.Tick += OnNudgeTimer;
        _nudgeTimer.Start();
        Redraw();
    }

    private void OnNudgeTimer(object? sender, EventArgs e)
    {
        _nudgeTimer?.Stop();
        CommitNudge();
    }

    /// <summary>Writes the steps of the arrow keys (before anything else happens to the selection).</summary>
    private void CommitNudge()
    {
        var offset = _nudge;
        _nudge = default;
        _nudgeTimer?.Stop();
        if (offset == default)
        {
            return;
        }

        if (SelectedElement is { } element && Element(element) is { } info)
        {
            MoveElement(element, info.Rect.Offset(offset.X, offset.Y), "Verschieben");
        }
        else if (SelectedField is { } field && Field(field) is { } formField)
        {
            MoveField(field, formField.Rect.Offset(offset.X, offset.Y), "Feld verschieben");
        }
        else if (SelectedAnnotation is { } annotation && Annotation(annotation) is { } annotationInfo)
        {
            MoveAnnotation(annotation, annotationInfo.Rect.Offset(offset.X, offset.Y));
        }
    }

    /// <summary>The rectangle of the selection as it is shown now (moved by pending arrow keys).</summary>
    private PdfRect Nudged(PdfRect rect) => rect.Offset(_nudge.X, _nudge.Y);
}
