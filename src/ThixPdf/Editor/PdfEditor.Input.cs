using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;
using ThixPdf.Dialogs;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>The pointer and the keys on the pages: what each tool does, the selection, the fields being filled and the texts being written.</summary>
public sealed partial class PdfEditor
{
    private const double HitTolerance = 4;

    private DragMode _drag;
    private int _gesturePage = -1;
    private PdfPoint _gestureStart;
    private PdfPoint _gestureEnd;
    private List<PdfPoint>? _ink;
    private int _resizeHandle;
    private PdfRect _originalRect;
    private Point _panStart;
    private Vector _panOffset;
    private int _textAnchor = -1;
    private Control? _openEditor;
    private Control? _openEditorContent;
    private Func<bool>? _commitEditor;

    private DragTarget _dragTarget;
    private bool _writeOnClick;

    private enum DragMode
    {
        None,
        Text,
        Band,
        Ink,
        Move,
        Resize,
        Pan,
    }

    /// <summary>What a move or resize drags.</summary>
    private enum DragTarget
    {
        Annotation,
        Element,
        Field,
    }

    /// <summary>The selected annotation (Entf deletes it, a drag moves it, the handles resize it).</summary>
    public AnnotationRef? SelectedAnnotation { get; private set; }

    /// <summary>The selected text (Strg+C copies it; the markup tools mark it).</summary>
    public TextSelection? TextSelection { get; private set; }

    /// <summary>The hits of the find bar, in order, and the current one.</summary>
    public IReadOnlyList<PdfSearchHit> SearchHits { get; set; } = [];

    public int CurrentHit { get; set; } = -1;

    /// <summary>The info of an annotation (null when it is gone).</summary>
    public PdfAnnotationInfo? Annotation(AnnotationRef reference) =>
        reference.Page < Document.PageCount ? Annotations(reference.Page).FirstOrDefault(info => info.Index == reference.Index) : null;

    public void SelectAnnotation(AnnotationRef? reference)
    {
        SelectedAnnotation = reference;
        if (reference is not null)
        {
            TextSelection = null;
            SelectedElement = null;
            SelectedField = null;
        }

        SelectionChanged();
    }

    public void SelectText(TextSelection? selection)
    {
        TextSelection = selection is { Count: > 0 } ? selection : null;
        if (TextSelection is not null)
        {
            SelectedAnnotation = null;
            SelectedElement = null;
            SelectedField = null;
        }

        SelectionChanged();
    }

    /// <summary>The selected text as a string (empty when none).</summary>
    public string SelectedText() => TextSelection is { } selection && Text(selection.Page) is { } text ? text.GetString(selection.Start, selection.Count) : "";

    // ===== Pointer =====

    internal void PointerPressed(int page, PdfPoint point, Point panelPoint, int clickCount, KeyModifiers modifiers)
    {
        if (_openEditor is not null && !IsInside(_openEditor, panelPoint))
        {
            CommitOpenEditors();
        }

        _gesturePage = page;
        _gestureStart = _gestureEnd = point;
        switch (_tool)
        {
            case EditorTool.Hand:
                _drag = DragMode.Pan;
                _panStart = panelPoint - new Point(ScrollViewer.Offset.X, ScrollViewer.Offset.Y);
                _panOffset = ScrollViewer.Offset;
                return;
            case EditorTool.Select:
                PressSelect(page, point, clickCount);
                return;
            case EditorTool.Highlight or EditorTool.Underline or EditorTool.StrikeOut or EditorTool.Squiggly:
                if (StartTextSelection(page, point, clickCount))
                {
                    return;
                }

                _drag = DragMode.Band;
                return;
            case EditorTool.Note:
                AddNote(page, point);
                return;
            case EditorTool.Ink:
                _ink = [point];
                _drag = DragMode.Ink;
                return;
            case EditorTool.Stamp or EditorTool.Signature or EditorTool.Initials or EditorTool.Check or EditorTool.Cross or EditorTool.Date or EditorTool.Image:
                _ = PlaceAsync(page, point);
                return;
            default:
                _drag = DragMode.Band;
                return;
        }
    }

    internal void PointerMoved(int page, PdfPoint point, Point panelPoint, bool isPressed, KeyModifiers modifiers)
    {
        if (!isPressed || _drag == DragMode.None)
        {
            UpdateHoverCursor(page, point);
            return;
        }

        var inGesturePage = _gesturePage >= 0 && _gesturePage < Panel.PageRects.Count ? Panel.ToPage(_gesturePage, panelPoint) : point;
        _gestureEnd = inGesturePage;
        switch (_drag)
        {
            case DragMode.Pan:
                var now = panelPoint - new Point(ScrollViewer.Offset.X, ScrollViewer.Offset.Y);
                ScrollViewer.Offset = new Vector(Math.Max(0, _panOffset.X - (now.X - _panStart.X)), Math.Max(0, _panOffset.Y - (now.Y - _panStart.Y)));
                return;
            case DragMode.Text:
                ExtendTextSelection(inGesturePage);
                return;
            case DragMode.Ink:
                if (_ink is { } ink && Distance(ink[^1], inGesturePage) > 0.8 / Math.Max(0.1, Panel.Scale))
                {
                    ink.Add(inGesturePage);
                }

                break;
        }

        Redraw();
    }

    internal void PointerReleased(int page, PdfPoint point, Point panelPoint, KeyModifiers modifiers)
    {
        var drag = _drag;
        _drag = DragMode.None;
        var gesturePage = _gesturePage;
        if (gesturePage < 0 || gesturePage >= Document.PageCount)
        {
            return;
        }

        var end = Panel.ToPage(gesturePage, panelPoint);
        _gestureEnd = end;
        var band = PdfRect.FromEdges(_gestureStart.X, _gestureStart.Y, end.X, end.Y);
        var isClick = band.Width < 3 && band.Height < 3;
        switch (drag)
        {
            case DragMode.Text when IsMarkupTool(_tool):
                MarkSelection(_tool);
                break;
            case DragMode.Band:
                FinishBand(gesturePage, band, isClick, modifiers);
                break;
            case DragMode.Ink when _ink is { Count: > 1 } ink:
                var color = InkColor;
                var width = LineWidth;
                Edit("Freihand", file => file.AddInk(gesturePage, [ink], ToPdfColor(color), width, Author), [gesturePage]);
                break;
            case DragMode.Move when isClick && _writeOnClick && SelectedElement is { } clicked:
                EditTextFrame(clicked, end);
                break;
            case DragMode.Move when !isClick:
                var moved = _originalRect.Offset(end.X - _gestureStart.X, end.Y - _gestureStart.Y);
                var copy = (modifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
                FinishMove(moved, copy, "Verschieben");
                break;
            case DragMode.Resize:
                FinishMove(ResizedRect(end), copy: false, "Größe ändern");
                break;
        }

        _ink = null;
        Redraw();
        StatusChanged();
    }

    /// <summary>The end of a drag of the selection: moved or resized to <paramref name="rect"/>, or a copy there (Strg).</summary>
    private void FinishMove(PdfRect rect, bool copy, string description)
    {
        switch (_dragTarget)
        {
            case DragTarget.Annotation when SelectedAnnotation is { } annotation:
                MoveAnnotation(annotation, rect);
                break;
            case DragTarget.Element when SelectedElement is { } element:
                if (copy)
                {
                    DuplicateElement(element, rect);
                }
                else
                {
                    MoveElement(element, rect, description);
                }

                break;
            case DragTarget.Field when SelectedField is { } field:
                if (copy)
                {
                    DuplicateField(field, rect);
                }
                else
                {
                    MoveField(field, rect, description == "Verschieben" ? "Feld verschieben" : "Feldgröße ändern");
                }

                break;
        }
    }

    internal void CancelGesture()
    {
        _drag = DragMode.None;
        _ink = null;
        Redraw();
    }

    internal void ContextRequested(int page, PdfPoint point, Point panelPoint)
    {
        if (_tool == EditorTool.Select)
        {
            if (HitAnnotation(page, point) is { } hit)
            {
                SelectAnnotation(hit);
            }
            else if (_isDesigningForm && HitDesignField(page, point) is { } field)
            {
                SelectField(field);
            }
            else if (HitElement(page, point) is { } element)
            {
                SelectElement(element);
            }
        }

        var menu = PdfContextMenu.Create(this);
        if (menu.Items.Count > 0)
        {
            menu.Open(Panel);
        }
    }

    private void PressSelect(int page, PdfPoint point, int clickCount)
    {
        CommitNudge();

        // the handles of what is selected
        if (SelectedFrameRect(page) is { } selection && SelectionHandles.At(Panel.ToPanel(page, selection.Rect), Panel.ToPanel(page, point)) is { } handle && selection.CanResize)
        {
            _drag = DragMode.Resize;
            _dragTarget = selection.Target;
            _resizeHandle = handle;
            _originalRect = selection.Rect;
            return;
        }

        if (HitAnnotation(page, point) is { } hit)
        {
            SelectAnnotation(hit);
            var hitInfo = Annotation(hit)!;
            if (clickCount >= 2 && hitInfo.Kind is PdfAnnotationKind.Note or PdfAnnotationKind.TextBox)
            {
                EditAnnotationText(hit);
                return;
            }

            StartMove(DragTarget.Annotation, hitInfo.Rect);
            return;
        }

        if (_isDesigningForm && HitDesignField(page, point) is { } designField)
        {
            SelectField(designField);
            if (clickCount >= 2)
            {
                _ = EditFieldPropertiesAsync();
                return;
            }

            StartMove(DragTarget.Field, Field(designField)!.Rect);
            return;
        }

        if (HitElement(page, point) is { } element)
        {
            var info = Element(element)!;
            // like a text box in Word: the first click selects the frame, the next one (or a double click) puts the caret into its text – a drag moves it
            if (info.Kind == PdfElementKind.TextFrame && clickCount >= 2)
            {
                EditTextFrame(element, point);
                return;
            }

            var wasSelected = SelectedElement == element;

            if (info.Kind == PdfElementKind.Image && clickCount >= 2)
            {
                SelectElement(element);
                _ = ReplaceSelectedImageAsync();
                return;
            }

            SelectElement(element);
            StartMove(DragTarget.Element, info.Rect);
            _writeOnClick = wasSelected && info.Kind == PdfElementKind.TextFrame;
            return;
        }

        if (HitField(page, point) is { } field)
        {
            ClearSelection();
            _ = FillFieldAsync(page, field);
            return;
        }

        if (HitLink(page, point) is { } link)
        {
            _ = FollowLinkAsync(link);
            return;
        }

        if (clickCount >= 2 && HitDecoration(page, point) is { } decoration)
        {
            _ = decoration.Kind == PdfElementKind.Watermark ? EditWatermarkAsync() : EditHeaderFooterAsync();
            return;
        }

        ClearSelection();
        if (StartTextSelection(page, point, clickCount))
        {
            return;
        }

        // click and type: a double click on an empty spot starts a text frame there, like in Word
        if (clickCount >= 2)
        {
            StartTextFrame(page, point);
        }
    }

    private void StartMove(DragTarget target, PdfRect rect)
    {
        _writeOnClick = false;
        _drag = DragMode.Move;
        _dragTarget = target;
        _originalRect = rect;
    }

    /// <summary>What is selected on <paramref name="page"/> with its rectangle and whether it has handles to resize (null: nothing there).</summary>
    private (DragTarget Target, PdfRect Rect, bool CanResize)? SelectedFrameRect(int page)
    {
        if (SelectedAnnotation is { } annotation && annotation.Page == page && Annotation(annotation) is { } info)
        {
            return (DragTarget.Annotation, Nudged(info.Rect), CanResize(info));
        }

        if (SelectedElement is { } element && element.Page == page && _frameEditor is null && Element(element) is { } elementInfo)
        {
            return (DragTarget.Element, Nudged(elementInfo.Rect), true);
        }

        if (SelectedField is { } field && field.Page == page && Field(field) is { } formField)
        {
            return (DragTarget.Field, Nudged(formField.Rect), true);
        }

        return null;
    }

    private bool StartTextSelection(int page, PdfPoint point, int clickCount)
    {
        if (Text(page) is not { CharCount: > 0 } text)
        {
            return false;
        }

        var index = text.HitTest(point, HitTolerance);
        if (index < 0)
        {
            return false;
        }

        if (clickCount >= 2)
        {
            var (start, end) = WordAt(text.Text, index);
            SelectText(new TextSelection(page, start, end));
            _drag = IsMarkupTool(_tool) ? DragMode.Text : DragMode.None;
            _textAnchor = start;
            return true;
        }

        _textAnchor = index;
        _drag = DragMode.Text;
        SelectText(null);
        return true;
    }

    private void ExtendTextSelection(PdfPoint point)
    {
        if (_textAnchor < 0 || Text(_gesturePage) is not { } text)
        {
            return;
        }

        var index = text.HitTest(point, 30);
        if (index < 0)
        {
            return;
        }

        var start = Math.Min(_textAnchor, index);
        var end = Math.Max(_textAnchor, index) + 1;
        SelectText(new TextSelection(_gesturePage, start, Math.Min(end, text.CharCount)));
    }

    private static (int Start, int End) WordAt(string text, int index)
    {
        if (index >= text.Length)
        {
            return (index, index);
        }

        var start = index;
        var end = index;
        while (start > 0 && char.IsLetterOrDigit(text[start - 1]))
        {
            start--;
        }

        while (end < text.Length && char.IsLetterOrDigit(text[end]))
        {
            end++;
        }

        return end > start ? (start, end) : (index, index + 1);
    }

    private void FinishBand(int page, PdfRect band, bool isClick, KeyModifiers modifiers)
    {
        switch (_tool)
        {
            case EditorTool.Highlight or EditorTool.Underline or EditorTool.StrikeOut or EditorTool.Squiggly when !isClick:
                var markupColor = MarkupColor;
                var kind = MarkupKindOf(_tool);
                Edit(ToolLabel(_tool), file => file.AddMarkup(page, kind, [PdfQuad.FromRect(band)], ToPdfColor(markupColor), Author), [page]);
                break;
            case EditorTool.Rectangle or EditorTool.Ellipse when !isClick:
                var shape = _tool == EditorTool.Rectangle ? PdfShapeKind.Rectangle : PdfShapeKind.Ellipse;
                var stroke = InkColor;
                var width = LineWidth;
                Edit(ToolLabel(_tool), file => file.AddShape(page, shape, band, ToPdfColor(stroke), null, width, Author), [page]);
                break;
            case EditorTool.Line or EditorTool.Arrow when !isClick:
                var line = new PdfRect(_gestureStart.X, _gestureStart.Y, _gestureEnd.X - _gestureStart.X, _gestureEnd.Y - _gestureStart.Y);
                var lineKind = _tool == EditorTool.Line ? PdfShapeKind.Line : PdfShapeKind.Arrow;
                var lineColor = InkColor;
                var lineWidth = LineWidth;
                Edit(ToolLabel(_tool), file => file.AddShape(page, lineKind, line, ToPdfColor(lineColor), null, lineWidth, Author), [page]);
                break;
            case EditorTool.AddText:
                StartTextFrame(page, _gestureStart, isClick ? null : band);
                break;
            case EditorTool.TextBox:
                var rect = isClick ? new PdfRect(_gestureStart.X, _gestureStart.Y - FontSize, 220, FontSize * 2.4) : band;
                OpenTextEditor(page, ClampToPage(page, rect));
                break;
            case EditorTool.Redact when !isClick:
                _ = RedactAsync(page, band);
                break;
            case EditorTool.Crop when !isClick:
                _ = CropAsync(page, band);
                break;
            case EditorTool.FieldSignature when _pendingDigitalSignature is { } pending && !isClick:
                Tool = EditorTool.Select;
                _ = ApplyDigitalSignatureAsync(pending, page, band);
                break;
            case var field when IsFieldTool(field):
                var fieldRect = isClick ? DefaultFieldRect(field, _gestureStart) : band;
                InsertField(page, ClampToPage(page, fieldRect), field);
                break;
        }
    }

    // ===== Annotations =====

    /// <summary>The topmost annotation under a point (a little tolerance for thin lines).</summary>
    public AnnotationRef? HitAnnotation(int page, PdfPoint point)
    {
        var tolerance = HitTolerance / Math.Max(0.2, Panel.Scale);
        foreach (var info in Annotations(page).Reverse())
        {
            if (!info.IsHidden && info.Rect.Inflate(tolerance, tolerance).Contains(point))
            {
                return new AnnotationRef(page, info.Index);
            }
        }

        return null;
    }

    private static bool CanResize(PdfAnnotationInfo info) =>
        info.Kind is not (PdfAnnotationKind.Highlight or PdfAnnotationKind.Underline or PdfAnnotationKind.StrikeOut or PdfAnnotationKind.Squiggly or PdfAnnotationKind.Note);

    private PdfRect ResizedRect(PdfPoint end)
    {
        var scale = Panel.Scale;
        var resized = SelectionHandles.Resize(new Rect(_originalRect.X * scale, _originalRect.Y * scale, _originalRect.Width * scale, _originalRect.Height * scale),
            _resizeHandle, (end.X - _gestureStart.X) * scale, (end.Y - _gestureStart.Y) * scale, proportional: IsProportional());
        return new PdfRect(resized.X / scale, resized.Y / scale, resized.Width / scale, resized.Height / scale);

        bool IsProportional() => _dragTarget switch
        {
            DragTarget.Annotation => SelectedAnnotation is { } selected && Annotation(selected)?.Kind is PdfAnnotationKind.Signature or PdfAnnotationKind.Stamp or PdfAnnotationKind.Image,
            DragTarget.Element => SelectedImage is not null,
            _ => false,
        };
    }

    private void MoveAnnotation(AnnotationRef reference, PdfRect rect)
    {
        rect = ClampToPage(reference.Page, rect);
        if (Edit("Verschieben", file => file.SetAnnotationRect(reference.Page, reference.Index, rect), [reference.Page]))
        {
            SelectAnnotation(reference);
        }
    }

    /// <summary>Entf: the selected annotation goes (one undo step).</summary>
    public void DeleteSelectedAnnotation()
    {
        if (SelectedAnnotation is not { } selected || Annotation(selected) is not { } info)
        {
            return;
        }

        if (Edit($"{KindName(info.Kind)} löschen", file => file.RemoveAnnotation(selected.Page, selected.Index), [selected.Page]))
        {
            SelectAnnotation(null);
        }
    }

    /// <summary>A new colour for the selected annotation.</summary>
    public void RecolorSelected(string hex)
    {
        if (SelectedAnnotation is not { } selected)
        {
            return;
        }

        Edit("Farbe ändern", file => file.SetAnnotationColor(selected.Page, selected.Index, ToPdfColor(hex)), [selected.Page]);
    }

    /// <summary>Marks the selected text with the markup <paramref name="tool"/> (Hervorheben, Unterstreichen …); the selection goes.</summary>
    public void MarkSelection(EditorTool tool)
    {
        if (TextSelection is not { } selection || Text(selection.Page) is not { } text)
        {
            return;
        }

        var quads = text.GetRects(selection.Start, selection.Count).Select(PdfQuad.FromRect).ToList();
        if (quads.Count == 0)
        {
            return;
        }

        var kind = MarkupKindOf(tool);
        var color = tool == EditorTool.Highlight ? MarkupColor : tool == EditorTool.Squiggly || tool == EditorTool.Underline || tool == EditorTool.StrikeOut ? MarkupStrokeColor() : MarkupColor;
        if (Edit(ToolLabel(tool), file => file.AddMarkup(selection.Page, kind, quads, ToPdfColor(color), Author), [selection.Page]))
        {
            SelectText(null);
        }
    }

    /// <summary>Underline and strike-through want a strong colour: the ink when the marker colour is a pale highlight colour.</summary>
    private string MarkupStrokeColor() => MarkupPalette.Highlight.Any(entry => entry.Color == MarkupColor) ? InkColor : MarkupColor;

    private void AddNote(int page, PdfPoint point)
    {
        var at = new PdfPoint(Math.Max(0, point.X - 10), Math.Max(0, point.Y - 10));
        Tool = EditorTool.Select; // before the text field opens: a change of the tool closes open fields
        if (!Edit("Notiz", file => file.AddNote(page, at, "", ToPdfColor(MarkupPalette.Note), Author), [page]))
        {
            return;
        }

        if (Annotations(page).LastOrDefault(info => info.Kind == PdfAnnotationKind.Note) is { } note)
        {
            var reference = new AnnotationRef(page, note.Index);
            SelectAnnotation(reference);
            EditAnnotationText(reference);
        }
    }

    /// <summary>The text of a note or text box in a field over it; Strg+Eingabe or a click elsewhere keeps it, Esc leaves it.</summary>
    public void EditAnnotationText(AnnotationRef reference)
    {
        if (Annotation(reference) is not { } info)
        {
            return;
        }

        var isNote = info.Kind == PdfAnnotationKind.Note;
        var rect = isNote ? new PdfRect(info.Rect.Right + 4, info.Rect.Y, 220, 110) : info.Rect;
        var box = NewEditorBox(info.Contents ?? "", isNote ? T("Notiz", "Note") : T("Text", "Text"));
        OpenEditor(reference.Page, rect, box, () =>
        {
            var text = box.Text ?? "";
            if (text == (info.Contents ?? ""))
            {
                return true;
            }

            return Edit(isNote ? "Notiz bearbeiten" : "Text bearbeiten", file => file.SetAnnotationContents(reference.Page, reference.Index, text), [reference.Page]);
        });
    }

    /// <summary>A new text comment (a text box annotation) is written in place; committed when the field loses the keyboard.</summary>
    private void OpenTextEditor(int page, PdfRect rect)
    {
        var box = NewEditorBox("", T("Textkommentar", "Text comment"));
        box.FontSize = FontSize * Panel.Scale;
        var color = InkColor;
        var size = FontSize;
        OpenEditor(page, rect, box, () =>
        {
            var text = (box.Text ?? "").TrimEnd();
            if (text.Length == 0)
            {
                return true;
            }

            var height = Math.Max(rect.Height, (text.Count(character => character == '\n') + 1) * size * 1.35 + 6);
            var target = rect with { Height = height };
            return Edit("Textkommentar", file => file.AddTextBox(page, target, text, size, ToPdfColor(color), null, Author), [page]);
        });
    }

    private TextBox NewEditorBox(string text, string name)
    {
        var box = new TextBox
        {
            Text = text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 24,
        };
        Avalonia.Automation.AutomationProperties.SetName(box, name);
        return box;
    }

    /// <summary>
    /// Shows <paramref name="editor"/> over a rectangle of a page; <paramref name="commit"/> runs when it closes. It closes when the keyboard leaves it –
    /// unless <paramref name="closeOnFocusLoss"/> is false (a text frame: the ribbon formats it while it stays open; a click elsewhere on the pages, Esc,
    /// another tool or saving close it).
    /// </summary>
    public void OpenEditor(int page, PdfRect rect, Control editor, Func<bool> commit, bool closeOnFocusLoss = true)
    {
        CommitOpenEditors();

        // the field lies on the paper: light in the dark theme too, so what is typed looks like what the page will show
        var host = new Avalonia.Controls.ThemeVariantScope { RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light, Child = editor };
        PagesPanel.SetAnchor(host, new PageAnchor(page, rect));
        Panel.Children.Add(host);
        _openEditor = host;
        _openEditorContent = editor;
        _commitEditor = commit;
        editor.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                CloseEditor(commit: false);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
            {
                CloseEditor(commit: true);
                e.Handled = true;
            }
        };
        if (closeOnFocusLoss)
        {
            editor.LostFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(_openEditor, host) && !host.IsKeyboardFocusWithin)
                {
                    CloseEditor(commit: true);
                }
            });
        }
        Avalonia.Threading.Dispatcher.UIThread.Post(() => editor.Focus(), Avalonia.Threading.DispatcherPriority.Input);
    }

    /// <summary>Keeps what the open field holds (before another click, a tool change, saving).</summary>
    public void CommitOpenEditors() => CloseEditor(commit: true);

    /// <summary>True while a field over the pages is open.</summary>
    public bool HasOpenEditor => _openEditor is not null;

    /// <summary>The field over the pages (tests).</summary>
    public Control? OpenEditorControl => _openEditorContent;

    private void CloseEditor(bool commit)
    {
        if (_openEditor is not { } editor)
        {
            return;
        }

        var action = _commitEditor;
        var wasFrame = _frameEditor is not null && ReferenceEquals(_openEditorContent, _frameEditor);
        _openEditor = null;
        _openEditorContent = null;
        _commitEditor = null;
        Panel.Children.Remove(editor);
        if (commit)
        {
            action?.Invoke();
        }

        if (wasFrame)
        {
            _frameEditor = null;
            SelectionChanged();
        }

        Panel.Focus();
    }

    private bool IsInside(Control control, Point panelPoint) => control.Bounds.Contains(panelPoint);

    // ===== Forms =====

    private PdfFormField? HitField(int page, PdfPoint point) =>
        FormFields(page).LastOrDefault(field => field.Rect.Contains(point) && !field.IsReadOnly && field.Kind != PdfFormFieldKind.PushButton);

    /// <summary>Fills a field: text in a field over it, a check box or radio button toggles, a choice opens its list.</summary>
    public async Task FillFieldAsync(int page, PdfFormField field)
    {
        switch (field.Kind)
        {
            case PdfFormFieldKind.CheckBox or PdfFormFieldKind.RadioButton:
                var isChecked = field.Kind == PdfFormFieldKind.RadioButton || !field.IsChecked;
                Edit("Feld ausfüllen", file => file.SetFieldChecked(page, field.AnnotationIndex, isChecked), [page]);
                break;
            case PdfFormFieldKind.ComboBox or PdfFormFieldKind.ListBox when field.Options.Count > 0 && !field.IsEditable:
                var list = new ListBox { ItemsSource = field.Options, SelectedIndex = field.SelectedIndices.FirstOrDefault(-1), MaxHeight = 220 };
                OpenEditor(page, new PdfRect(field.Rect.X, field.Rect.Bottom, Math.Max(field.Rect.Width, 160), Math.Min(220, 22 * field.Options.Count + 8)), list, () =>
                {
                    var chosen = list.SelectedIndex;
                    return chosen < 0 || field.SelectedIndices.Contains(chosen) || Edit("Feld ausfüllen", file => file.SetFieldSelection(page, field.AnnotationIndex, chosen), [page]);
                });
                list.SelectionChanged += (_, _) =>
                {
                    if (list.IsPointerOver)
                    {
                        CommitOpenEditors();
                    }
                };
                break;
            case PdfFormFieldKind.Text or PdfFormFieldKind.ComboBox:
                OpenFieldTextEditor(page, field);
                break;
            case PdfFormFieldKind.Signature:
                await SignIntoFieldAsync(page, field);
                break;
        }
    }

    /// <summary>A text field: a text box over it with its value, in the size the field shows; Tab goes to the next field of the page.</summary>
    private void OpenFieldTextEditor(int page, PdfFormField field)
    {
        var box = new TextBox
        {
            Text = field.Value,
            AcceptsReturn = field.IsMultiline,
            TextWrapping = field.IsMultiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MaxLength = field.MaxLength > 0 ? field.MaxLength : 0,
            PasswordChar = field.IsPassword ? '•' : default,
            FontSize = Math.Clamp(field.Rect.Height * 0.62, 8, 18) * Panel.Scale,
            Padding = new Thickness(3, 0),
            MinHeight = 0,
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        Avalonia.Automation.AutomationProperties.SetName(box, field.Name);
        OpenEditor(page, field.Rect, box, () =>
        {
            var value = box.Text ?? "";
            return value == field.Value || Edit("Feld ausfüllen", file => file.SetFieldText(page, field.AnnotationIndex, value), [page]);
        });
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Tab)
            {
                return;
            }

            e.Handled = true;
            CommitOpenEditors();
            var fields = FormFields(page).Where(candidate => !candidate.IsReadOnly && candidate.Kind is PdfFormFieldKind.Text).ToList();
            var position = fields.FindIndex(candidate => candidate.Name == field.Name && candidate.AnnotationIndex == field.AnnotationIndex);
            var next = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? position - 1 : position + 1;
            if (next >= 0 && next < fields.Count)
            {
                OpenFieldTextEditor(page, fields[next]);
            }
        };
    }

    /// <summary>The fields of a page that can be filled, in order (the side bar's form list and Tab).</summary>
    public IReadOnlyList<PdfFormField> FillableFields(int page) =>
        [.. FormFields(page).Where(field => !field.IsReadOnly && field.Kind != PdfFormFieldKind.PushButton)];

    // ===== Links =====

    private PdfLink? HitLink(int page, PdfPoint point) => Links(page).FirstOrDefault(link => link.Rect.Contains(point));

    private async Task FollowLinkAsync(PdfLink link)
    {
        if (link.TargetPageIndex >= 0)
        {
            GoToPage(link.TargetPageIndex, link.TargetPoint);
            return;
        }

        if (link.Uri is { Length: > 0 } uri
            && await QuestionDialog.ConfirmAsync(_window, T("Link öffnen?", "Open link?"), F("Diese Adresse im Browser öffnen?\n{0}", "Open this address in the browser?\n{0}", uri), T("Öffnen", "Open")))
        {
            Ui.OpenExternal(uri);
        }
    }

    private void UpdateHoverCursor(int page, PdfPoint point)
    {
        if (_tool != EditorTool.Select || page < 0 || page >= Document.PageCount)
        {
            return;
        }

        Cursor cursor;
        if (SelectedFrameRect(page) is { CanResize: true } selection
            && SelectionHandles.At(Panel.ToPanel(page, selection.Rect), Panel.ToPanel(page, point)) is { } handle)
        {
            cursor = SelectionHandles.CursorOf(handle);
        }
        else if (HitAnnotation(page, point) is not null || (_isDesigningForm && HitDesignField(page, point) is not null))
        {
            cursor = new Cursor(StandardCursorType.SizeAll);
        }
        else if (HitElement(page, point) is { } element)
        {
            cursor = new Cursor(SelectedElement == element && Element(element)?.Kind == PdfElementKind.TextFrame ? StandardCursorType.Ibeam : StandardCursorType.SizeAll);
        }
        else if (HitField(page, point) is { } field)
        {
            cursor = new Cursor(field.Kind is PdfFormFieldKind.Text ? StandardCursorType.Ibeam : StandardCursorType.Hand);
        }
        else if (HitLink(page, point) is not null)
        {
            cursor = new Cursor(StandardCursorType.Hand);
        }
        else if (Text(page) is { CharCount: > 0 } text && text.HitTest(point, 2) >= 0)
        {
            cursor = new Cursor(StandardCursorType.Ibeam);
        }
        else
        {
            cursor = Cursor.Default;
        }

        Panel.Cursor = cursor;
    }

    // ===== Keys =====

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (_openEditor is not null)
        {
            return;
        }

        var command = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        var step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 10 : 1;
        switch (e.Key)
        {
            case Key.Delete or Key.Back when HasSelection:
                CommitNudge();
                DeleteSelection();
                e.Handled = true;
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when HasSelection && !command:
                Nudge(e.Key switch { Key.Left => -step, Key.Right => step, _ => 0 }, e.Key switch { Key.Up => -step, Key.Down => step, _ => 0 });
                e.Handled = true;
                break;
            case Key.Enter or Key.F2 when SelectedTextFrame is not null && SelectedElement is { } frame:
                CommitNudge();
                EditTextFrame(frame);
                e.Handled = true;
                break;
            case Key.Enter or Key.F2 when SelectedField is not null:
                CommitNudge();
                _ = EditFieldPropertiesAsync();
                e.Handled = true;
                break;
            case Key.Escape:
                CommitNudge();
                if (_tool != EditorTool.Select)
                {
                    Tool = EditorTool.Select;
                }
                else
                {
                    ClearSelection();
                }

                e.Handled = true;
                break;
            case Key.C when command && TextSelection is not null:
                _ = CopySelectionAsync();
                e.Handled = true;
                break;
            case Key.PageDown or Key.Right when !command && e.Key == Key.PageDown || (e.Key == Key.Right && Fit == FitMode.Page):
                GoToPage(_currentPage + 1);
                e.Handled = true;
                break;
            case Key.PageUp or Key.Left when !command && e.Key == Key.PageUp || (e.Key == Key.Left && Fit == FitMode.Page):
                GoToPage(_currentPage - 1);
                e.Handled = true;
                break;
            case Key.Home when command:
                GoToPage(0);
                e.Handled = true;
                break;
            case Key.End when command:
                GoToPage(Document.PageCount - 1);
                e.Handled = true;
                break;
        }
    }

    /// <summary>Typing while a text frame is selected writes on at its end (like PowerPoint).</summary>
    private void OnPanelTextInput(object? sender, TextInputEventArgs e)
    {
        if (_openEditor is not null || SelectedElement is not { } element || SelectedTextFrame is null || string.IsNullOrEmpty(e.Text) || e.Text.Any(char.IsControl))
        {
            return;
        }

        CommitNudge();
        EditTextFrame(element);
        _frameEditor?.ReplaceSelection(e.Text);
        e.Handled = true;
    }

    /// <summary>Strg+C: the selected text into the clipboard.</summary>
    public async Task CopySelectionAsync()
    {
        var text = SelectedText();
        if (text.Length > 0 && TopLevel.GetTopLevel(Panel)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
            _window.ShowMessage(text.Length == 1 ? T("1 Zeichen kopiert.", "1 character copied.") : F("{0} Zeichen kopiert.", "{0} characters copied.", text.Length), InfoSeverity.Success, isClosable: true);
        }
    }

    // ===== Drawing on top of the pages =====

    internal void DrawOverlays(DrawingContext context, PagesPanel panel, int page, Rect pageRect)
    {
        for (var index = 0; index < SearchHits.Count; index++)
        {
            var hit = SearchHits[index];
            if (hit.PageIndex != page)
            {
                continue;
            }

            using (context.PushOpacity(index == CurrentHit ? 0.45 : 0.28))
            {
                var brush = DocumentPaint.Theme(panel, index == CurrentHit ? "Mat.Accent" : "Mat.Warning");
                foreach (var rect in hit.Rects)
                {
                    context.FillRectangle(brush, panel.ToPanel(page, rect).Inflate(1));
                }
            }
        }

        if (TextSelection is { } selection && selection.Page == page && Text(page) is { } text)
        {
            using (context.PushOpacity(0.5))
            {
                var brush = DocumentPaint.Theme(panel, "Mat.Accent");
                foreach (var rect in text.GetRects(selection.Start, selection.Count))
                {
                    context.FillRectangle(brush, panel.ToPanel(page, rect));
                }
            }
        }

        if (_isDesigningForm)
        {
            DrawFieldOutlines(context, panel, page);
        }

        if (SelectedFrameRect(page) is { } selected && _drag is not (DragMode.Move or DragMode.Resize))
        {
            var frame = panel.ToPanel(page, selected.Rect).Inflate(2);
            if (selected.CanResize)
            {
                SelectionHandles.Draw(context, frame);
            }
            else
            {
                SelectionHandles.DrawFrame(context, Corners(frame), dashed: true);
            }
        }
    }

    /// <summary>
    /// While designing the form: every field framed, its name inside it instead of its value (like Acrobat's form editing) – above it when the field is too
    /// small for the name (check boxes, radio buttons).
    /// </summary>
    private void DrawFieldOutlines(DrawingContext context, PagesPanel panel, int page)
    {
        var accent = DocumentPaint.Theme(panel, "Mat.Accent");
        var tag = DocumentPaint.Theme(panel, "Mat.Surface");
        var pen = new Pen(accent, 1, new DashStyle([3, 2], 0));
        var typeface = new Typeface(Avalonia.Media.FontFamily.Default);
        foreach (var field in FormFields(page))
        {
            var rect = panel.ToPanel(page, field.Rect);
            context.DrawRectangle(pen, rect);
            var label = new FormattedText(field.Name, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 10, accent);
            var fitsInside = label.Width + 8 <= rect.Width && label.Height + 2 <= rect.Height;
            var origin = fitsInside ? new Point(rect.Left + 3, rect.Top + Math.Max(1, (rect.Height - label.Height) / 2)) : new Point(rect.Left, rect.Top - label.Height - 2);
            using (context.PushOpacity(0.92))
            {
                // inside: the name instead of the value (like Acrobat's form editing); above a small field: a tag
                context.FillRectangle(tag, fitsInside ? rect.Deflate(1) : new Rect(origin.X - 2, origin.Y, label.Width + 4, label.Height), fitsInside ? 0 : 2);
            }

            context.DrawText(label, origin);
        }
    }

    internal void DrawToolFeedback(DrawingContext context, PagesPanel panel)
    {
        if (_gesturePage < 0 || _gesturePage >= panel.PageRects.Count)
        {
            return;
        }

        var accent = DocumentPaint.Theme(panel, "Mat.Accent");
        switch (_drag)
        {
            case DragMode.Band:
                var band = panel.ToPanel(_gesturePage, PdfRect.FromEdges(_gestureStart.X, _gestureStart.Y, _gestureEnd.X, _gestureEnd.Y));
                if (_tool is EditorTool.Line or EditorTool.Arrow)
                {
                    context.DrawLine(new Pen(DocumentPaint.Of(InkColor), LineWidth * panel.Scale), panel.ToPanel(_gesturePage, _gestureStart), panel.ToPanel(_gesturePage, _gestureEnd));
                    break;
                }

                if (_tool == EditorTool.Ellipse)
                {
                    context.DrawEllipse(null, new Pen(DocumentPaint.Of(InkColor), LineWidth * panel.Scale), band.Center, band.Width / 2, band.Height / 2);
                    break;
                }

                using (context.PushOpacity(_tool == EditorTool.Redact ? 0.6 : 0.15))
                {
                    context.FillRectangle(_tool == EditorTool.Redact ? DocumentPaint.Of(MarkupPalette.Redaction) : accent, band);
                }

                context.DrawRectangle(new Pen(accent, 1, new DashStyle([4, 3], 0)), band);
                break;
            case DragMode.Ink when _ink is { Count: > 1 } ink:
                var geometry = new StreamGeometry();
                using (var draw = geometry.Open())
                {
                    draw.BeginFigure(panel.ToPanel(_gesturePage, ink[0]), false);
                    foreach (var point in ink.Skip(1))
                    {
                        draw.LineTo(panel.ToPanel(_gesturePage, point));
                    }

                    draw.EndFigure(false);
                }

                context.DrawGeometry(null, new Pen(DocumentPaint.Of(InkColor), LineWidth * panel.Scale, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geometry);
                break;
            case DragMode.Move:
                var moved = _originalRect.Offset(_gestureEnd.X - _gestureStart.X, _gestureEnd.Y - _gestureStart.Y);
                SelectionHandles.DrawFrame(context, Corners(panel.ToPanel(_gesturePage, moved)), dashed: true);
                break;
            case DragMode.Resize:
                SelectionHandles.DrawFrame(context, Corners(panel.ToPanel(_gesturePage, ResizedRect(_gestureEnd))), dashed: true);
                break;
        }
    }

    private static IReadOnlyList<Point> Corners(Rect rect) => [rect.TopLeft, rect.TopRight, rect.BottomRight, rect.BottomLeft];

    // ===== Helpers =====

    public static bool IsMarkupTool(EditorTool tool) => tool is EditorTool.Highlight or EditorTool.Underline or EditorTool.StrikeOut or EditorTool.Squiggly;

    public static bool IsFieldTool(EditorTool tool) => tool is EditorTool.FieldText or EditorTool.FieldMultiline or EditorTool.FieldCheckBox or EditorTool.FieldRadio
        or EditorTool.FieldCombo or EditorTool.FieldList or EditorTool.FieldSignature;

    private static PdfMarkupKind MarkupKindOf(EditorTool tool) => tool switch
    {
        EditorTool.Underline => PdfMarkupKind.Underline,
        EditorTool.StrikeOut => PdfMarkupKind.StrikeOut,
        EditorTool.Squiggly => PdfMarkupKind.Squiggly,
        _ => PdfMarkupKind.Highlight,
    };

    public static string ToolLabel(EditorTool tool) => tool switch
    {
        EditorTool.Highlight => "Hervorheben",
        EditorTool.Underline => "Unterstreichen",
        EditorTool.StrikeOut => "Durchstreichen",
        EditorTool.Squiggly => "Wellenlinie",
        EditorTool.Rectangle => "Rechteck",
        EditorTool.Ellipse => "Ellipse",
        EditorTool.Line => "Linie",
        EditorTool.Arrow => "Pfeil",
        _ => tool.ToString(),
    };

    private PdfRect ClampToPage(int page, PdfRect rect)
    {
        var info = Document.PageInfo(page);
        var width = Math.Min(rect.Width, info.Width);
        var height = Math.Min(rect.Height, info.Height);
        return new PdfRect(Math.Clamp(rect.X, 0, info.Width - width), Math.Clamp(rect.Y, 0, info.Height - height), width, height);
    }

    private static double Distance(PdfPoint a, PdfPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static PdfRect DefaultFieldRect(EditorTool tool, PdfPoint at) => tool switch
    {
        EditorTool.FieldCheckBox or EditorTool.FieldRadio => new PdfRect(at.X - 7, at.Y - 7, 14, 14),
        EditorTool.FieldMultiline or EditorTool.FieldList => new PdfRect(at.X, at.Y, 220, 70),
        EditorTool.FieldSignature => new PdfRect(at.X, at.Y, 200, 50),
        _ => new PdfRect(at.X, at.Y - 10, 180, 20),
    };
}
