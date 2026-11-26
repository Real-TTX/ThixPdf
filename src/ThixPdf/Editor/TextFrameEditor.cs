using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>
/// The text of a text frame being written on the page, like typing in Word: the caret, selecting with mouse and keys, paragraphs, character and
/// paragraph formatting, lists, the clipboard (with the looks inside ThixPdf) and its own undo while it is open. It draws the text from THE layout of
/// the engine (<see cref="PdfTextFrameLayout"/>) with the screen twins of the PDF's fonts, so the frame looks while typing as the page will show it.
/// Sizes are points; <see cref="Scale"/> turns them into pixels of the page view. The editor of the pages (<see cref="PdfEditor"/>) places it over the
/// frame, writes the frame when it closes and drives the ribbon from <see cref="Format"/>.
/// </summary>
public sealed class TextFrameEditor : Control, ITextField
{
    private const int MaxUndoSteps = 200;
    private static PdfTextFrame? s_clipboardFragment;
    private static string? s_clipboardText;

    private readonly Stack<(PdfTextFrame Frame, FrameSelection Selection)> _undo = new();
    private readonly Stack<(PdfTextFrame Frame, FrameSelection Selection)> _redo = new();
    private readonly DispatcherTimer _blink = new() { Interval = TimeSpan.FromMilliseconds(530) };
    private readonly double _minHeight;
    private PdfTextFrameLayout _layout;
    private bool _caretVisible = true;
    private bool _atLineEnd;
    private double? _preferredX;
    private bool _isSelecting;
    private FrameSelection _clickRange;
    private int _clickCount;
    private double _scale = 1;

    public TextFrameEditor(PdfTextFrame frame, double width, double minHeight)
    {
        Frame = frame;
        FrameWidth = width;
        _minHeight = minHeight;
        _layout = PdfTextFrameLayout.Create(frame, width);
        Selection = FrameSelection.At(TextFrameEditing.End(frame));
        Focusable = true;
        ClipToBounds = false;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        _blink.Tick += (_, _) =>
        {
            _caretVisible = !_caretVisible;
            InvalidateVisual();
        };
    }

    /// <summary>The window leaves Strg+Z, Strg+C, Strg+B … to the frame while it is written.</summary>
    public bool IsEditingText => true;

    /// <summary>The frame as it is now.</summary>
    public PdfTextFrame Frame { get; private set; }

    /// <summary>The frame's width in points (it does not change while typing).</summary>
    public double FrameWidth { get; }

    public FrameSelection Selection { get; private set; }

    /// <summary>The look the next typed character gets when it differs from the text at the caret (Fett pressed before typing), or null.</summary>
    public PdfTextStyle? TypingStyle { get; private set; }

    /// <summary>Pixels of the page view per point.</summary>
    public double Scale
    {
        get => _scale;
        set
        {
            if (Math.Abs(_scale - value) < 0.0001)
            {
                return;
            }

            _scale = value;
            InvalidateVisual();
        }
    }

    /// <summary>The height of the frame in points: the text's, at least the height it was placed with.</summary>
    public double HeightInPoints => Math.Max(_minHeight, _layout.ContentHeight);

    public PdfTextFrameLayout Layout => _layout;

    /// <summary>True once the text or its looks changed.</summary>
    public bool IsModified { get; private set; }

    /// <summary>The colour behind the text while it is written (the frame's fill or the paper): it covers what the page showed of the frame before; null: none (a new frame).</summary>
    public string? Background { get; set; } = MarkupPalette.Paper;

    /// <summary>The text or its looks changed (the frame may have grown).</summary>
    public event EventHandler? FrameChanged;

    /// <summary>The caret or the selection moved (the ribbon shows the looks there).</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Esc: the frame is done.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>What the ribbon shows: the looks of the selection, or of what typing would write.</summary>
    public TextFormat Format => TextFrameEditing.FormatOf(Frame, Selection.Start, Selection.End, TypingStyle);

    // ===== Commands (ribbon and keys) =====

    /// <summary>Changes the look of the selection; without one, of what is typed next (and of an empty paragraph, so its line shows it).</summary>
    public void ApplyStyle(Func<PdfTextStyle, PdfTextStyle> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (Selection.IsEmpty)
        {
            TypingStyle = change(TypingStyle ?? TextFrameEditing.StyleAt(Frame, Selection.Caret));
            if (Frame.Paragraphs[Selection.Caret.Paragraph].Text.Length == 0)
            {
                Change(TextFrameEditing.ApplyStyle(Frame, Selection.Caret, Selection.Caret, change), Selection);
            }

            RaiseSelectionChanged();
            return;
        }

        Change(TextFrameEditing.ApplyStyle(Frame, Selection.Start, Selection.End, change), Selection);
    }

    /// <summary>Changes the paragraphs of the selection (alignment, spacing).</summary>
    public void ApplyParagraphs(Func<PdfParagraph, PdfParagraph> change) =>
        Change(TextFrameEditing.ApplyParagraphs(Frame, Selection.Start, Selection.End, change), Selection);

    public void ToggleList(PdfListStyle style) => Change(TextFrameEditing.ToggleList(Frame, Selection.Start, Selection.End, style), Selection);

    public void ChangeIndent(int steps) => Change(TextFrameEditing.ChangeIndent(Frame, Selection.Start, Selection.End, steps), Selection);

    public void SelectAll() => Select(TextFrameEditing.All(Frame));

    /// <summary>Selects a range of the text (the ribbon and tests).</summary>
    public void SelectRange(FrameSelection range) => Select(range);

    /// <summary>Puts the caret at <paramref name="position"/> (a click that opened the frame).</summary>
    public void PlaceCaret(PdfTextPosition position) => Select(FrameSelection.At(TextFrameEditing.Clamp(Frame, position)));

    /// <summary>Puts the caret at a point of the frame (points from its top-left corner).</summary>
    public void PlaceCaretAt(double x, double y)
    {
        var position = _layout.HitTest(x, y, out var atLineEnd);
        Select(FrameSelection.At(TextFrameEditing.Clamp(Frame, position)), atLineEnd: atLineEnd);
    }

    public void Undo()
    {
        if (!_undo.TryPop(out var previous))
        {
            return;
        }

        _redo.Push((Frame, Selection));
        SetFrame(previous.Frame, previous.Selection);
    }

    public void Redo()
    {
        if (!_redo.TryPop(out var next))
        {
            return;
        }

        _undo.Push((Frame, Selection));
        SetFrame(next.Frame, next.Selection);
    }

    public async Task CopyAsync()
    {
        if (Selection.IsEmpty || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        s_clipboardFragment = TextFrameEditing.Fragment(Frame, Selection.Start, Selection.End);
        s_clipboardText = TextFrameEditing.PlainText(Frame, Selection.Start, Selection.End);
        await clipboard.SetTextAsync(s_clipboardText);
    }

    public async Task CutAsync()
    {
        if (Selection.IsEmpty)
        {
            return;
        }

        await CopyAsync();
        ReplaceSelection("");
    }

    /// <summary>Strg+V: text copied here comes with its looks, other text in the look at the caret.</summary>
    public async Task PasteAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard || await clipboard.TryGetTextAsync() is not { Length: > 0 } text)
        {
            return;
        }

        if (s_clipboardFragment is { } fragment && text == s_clipboardText)
        {
            var (frame, caret) = TextFrameEditing.ReplaceWithFragment(Frame, Selection.Start, Selection.End, fragment);
            Change(frame, FrameSelection.At(caret));
            return;
        }

        ReplaceSelection(text);
    }

    /// <summary>Types <paramref name="text"/> over the selection ("\n" = a new paragraph).</summary>
    public void ReplaceSelection(string text)
    {
        var style = TypingStyle ?? TextFrameEditing.StyleAt(Frame, Selection.Start == Selection.End ? Selection.Caret : TextFrameEditing.NextCharacter(Frame, Selection.Start));
        var (frame, caret) = TextFrameEditing.Replace(Frame, Selection.Start, Selection.End, text, style);
        TypingStyle = null;
        Change(frame, FrameSelection.At(caret));
    }

    // ===== Drawing =====

    protected override Size MeasureOverride(Size availableSize) => new(FrameWidth * _scale, HeightInPoints * _scale);

    public override void Render(DrawingContext context)
    {
        var scale = _scale;
        var bounds = new Rect(0, 0, FrameWidth * scale, HeightInPoints * scale);
        if (Background is { } background)
        {
            context.FillRectangle(DocumentPaint.Of(background), bounds);
        }
        else
        {
            context.FillRectangle(DocumentPaint.Transparent, bounds); // the whole frame takes the pointer
        }
        if (Frame.Border is { } border)
        {
            context.DrawRectangle(new Pen(new SolidColorBrush(ToColor(border)), Frame.BorderWidth * scale), bounds.Deflate(Frame.BorderWidth * scale / 2));
        }

        if (!Selection.IsEmpty)
        {
            using (context.PushOpacity(0.32))
            {
                var brush = DocumentPaint.Theme(this, "Mat.Accent");
                foreach (var rect in _layout.GetSelectionRects(Selection.Start, Selection.End))
                {
                    context.FillRectangle(brush, new Rect(rect.X * scale, rect.Y * scale, rect.Width * scale, rect.Height * scale));
                }
            }
        }

        foreach (var line in _layout.Lines)
        {
            foreach (var segment in line.Segments)
            {
                DrawSegment(context, segment, line.Baseline, scale);
            }
        }

        foreach (var underline in _layout.Underlines)
        {
            var rect = underline.Rect;
            context.FillRectangle(new SolidColorBrush(ToColor(underline.Color)), new Rect(rect.X * scale, rect.Y * scale, rect.Width * scale, Math.Max(1, rect.Height * scale)));
        }

        if (IsFocused && _caretVisible && Selection.IsEmpty)
        {
            var caret = _layout.GetCaret(Selection.Caret, _atLineEnd);
            var color = ToColor((TypingStyle ?? TextFrameEditing.StyleAt(Frame, Selection.Caret)).Color);
            var x = Math.Round(caret.X * scale) + 0.5;
            context.DrawLine(new Pen(new SolidColorBrush(color), Math.Max(1, scale * 0.6)), new Point(x, caret.Top * scale), new Point(x, (caret.Top + caret.Height) * scale));
        }

        // the frame being written: a dashed edge in the accent, like Word's text box
        context.DrawRectangle(new Pen(DocumentPaint.Theme(this, "Mat.Accent"), 1, new DashStyle([4, 3], 0)), bounds.Inflate(1.5));
    }

    /// <summary>The characters of a piece at their places (<see cref="PdfTextSegment.CharX"/>), in the screen twin of its PDF font.</summary>
    private static void DrawSegment(DrawingContext context, PdfTextSegment segment, double baseline, double scale)
    {
        if (segment.Text.Length == 0)
        {
            return;
        }

        var style = segment.Style;
        var brush = new SolidColorBrush(ToColor(style.Color));
        var typeface = new Typeface(ScreenFamily(segment), style.Italic ? FontStyle.Italic : FontStyle.Normal, style.Bold ? FontWeight.Bold : FontWeight.Normal);
        if (typeface.GlyphTypeface is { } glyphs)
        {
            var infos = new List<GlyphInfo>(segment.Text.Length);
            var characters = segment.Text;
            for (var index = 0; index < characters.Length; index++)
            {
                var isPair = char.IsHighSurrogate(characters[index]) && index + 1 < characters.Length && char.IsLowSurrogate(characters[index + 1]);
                var codepoint = isPair ? char.ConvertToUtf32(characters[index], characters[index + 1]) : characters[index];
                var next = Math.Min(index + (isPair ? 2 : 1), segment.CharX.Count - 1);
                var advance = (segment.CharX[next] - segment.CharX[index]) * scale;
                infos.Add(new GlyphInfo(glyphs.GetGlyph((uint)codepoint), index, advance));
                if (isPair)
                {
                    index++;
                }
            }

            var run = new GlyphRun(glyphs, style.Size * scale, characters.AsMemory(), infos, new Point(segment.X * scale, baseline * scale));
            context.DrawGlyphRun(brush, run);
        }
    }

    /// <summary>The screen font of a piece: the metric twins of the standard fonts, or the embedded system font itself.</summary>
    public static FontFamily ScreenFamily(PdfTextSegment segment)
    {
        if (segment.IsEmbeddedFont)
        {
            return new FontFamily(segment.FontName);
        }

        return ScreenFamily(segment.Style.Family);
    }

    public static FontFamily ScreenFamily(PdfFontFamily family) => family switch
    {
        PdfFontFamily.Serif => new FontFamily("Times New Roman, Times, Liberation Serif, serif"),
        PdfFontFamily.Mono => new FontFamily("Courier New, Courier, Liberation Mono, monospace"),
        _ => new FontFamily("Arial, Helvetica, Liberation Sans, sans-serif"),
    };

    private static Color ToColor(PdfColor color) => new(color.A, color.R, color.G, color.B);

    // ===== Keys =====

    protected override void OnGotFocus(GotFocusEventArgs e)
    {
        base.OnGotFocus(e);
        RestartBlink();
    }

    protected override void OnLostFocus(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        _blink.Stop();
        InvalidateVisual();
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (string.IsNullOrEmpty(e.Text) || e.Text.Any(char.IsControl))
        {
            return;
        }

        ReplaceSelection(e.Text);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        var command = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left:
                MoveHorizontally(shift, command, forward: false);
                break;
            case Key.Right:
                MoveHorizontally(shift, command, forward: true);
                break;
            case Key.Up or Key.Down:
                var caret = _layout.GetCaret(Selection.Caret, _atLineEnd);
                _preferredX ??= caret.X;
                var target = _layout.MoveVertically(Selection.Caret, _preferredX.Value, e.Key == Key.Up ? -1 : 1, _atLineEnd);
                MoveTo(target, shift, keepPreferredX: true);
                break;
            case Key.Home:
                MoveTo(command ? new PdfTextPosition(0, 0) : _layout.LineBounds(Selection.Caret, _atLineEnd).Start, shift);
                break;
            case Key.End:
                if (command)
                {
                    MoveTo(TextFrameEditing.End(Frame), shift);
                    break;
                }

                MoveTo(_layout.LineBounds(Selection.Caret, _atLineEnd).End, shift, atLineEnd: true);
                break;
            case Key.Back:
                DeleteBackward(command);
                break;
            case Key.Delete:
                DeleteForward(command);
                break;
            case Key.Enter when !command:
                PressEnter();
                break;
            case Key.Tab when !command:
                PressTab(shift);
                break;
            case Key.Escape:
                CloseRequested?.Invoke(this, EventArgs.Empty);
                break;
            case Key.A when command:
                SelectAll();
                break;
            case Key.Z when command && shift:
            case Key.Y when command:
                Redo();
                break;
            case Key.Z when command:
                Undo();
                break;
            case Key.C when command:
                _ = CopyAsync();
                break;
            case Key.X when command:
                _ = CutAsync();
                break;
            case Key.V when command:
                _ = PasteAsync();
                break;
            case Key.B when command:
                var bold = !Format.Bold;
                ApplyStyle(style => style with { Bold = bold });
                break;
            case Key.I when command:
                var italic = !Format.Italic;
                ApplyStyle(style => style with { Italic = italic });
                break;
            case Key.U when command:
                var underline = !Format.Underline;
                ApplyStyle(style => style with { Underline = underline });
                break;
            case Key.L when command:
                ApplyParagraphs(paragraph => paragraph with { Align = PdfTextAlign.Left });
                break;
            case Key.E when command:
                ApplyParagraphs(paragraph => paragraph with { Align = PdfTextAlign.Center });
                break;
            case Key.R when command:
                ApplyParagraphs(paragraph => paragraph with { Align = PdfTextAlign.Right });
                break;
            case Key.J when command:
                ApplyParagraphs(paragraph => paragraph with { Align = PdfTextAlign.Justify });
                break;
            default:
                e.Handled = false; // Strg+S, Strg+P …: the window's commands
                break;
        }
    }

    private void MoveHorizontally(bool shift, bool word, bool forward)
    {
        if (!shift && !Selection.IsEmpty && !word)
        {
            MoveTo(forward ? Selection.End : Selection.Start, extend: false);
            return;
        }

        var target = forward
            ? word ? TextFrameEditing.WordRight(Frame, Selection.Caret) : TextFrameEditing.NextCharacter(Frame, Selection.Caret)
            : word ? TextFrameEditing.WordLeft(Frame, Selection.Caret) : TextFrameEditing.PreviousCharacter(Frame, Selection.Caret);
        MoveTo(target, shift);
    }

    private void DeleteBackward(bool word)
    {
        if (!Selection.IsEmpty)
        {
            ReplaceSelection("");
            return;
        }

        var caret = Selection.Caret;
        var paragraph = Frame.Paragraphs[caret.Paragraph];
        if (caret.Offset == 0 && (paragraph.List != PdfListStyle.None || paragraph.Indent > 0))
        {
            // like Word: Rücktaste at the start of a list item ends the list (then the indent) before it joins paragraphs
            var cleared = paragraph.List != PdfListStyle.None ? paragraph with { List = PdfListStyle.None } : paragraph with { Indent = 0 };
            Change(TextFrameEditing.ApplyParagraphs(Frame, caret, caret, _ => cleared), Selection);
            return;
        }

        var from = word ? TextFrameEditing.WordLeft(Frame, caret) : TextFrameEditing.PreviousCharacter(Frame, caret);
        if (from == caret)
        {
            return;
        }

        var (frame, at) = TextFrameEditing.Delete(Frame, from, caret);
        Change(frame, FrameSelection.At(at));
    }

    private void DeleteForward(bool word)
    {
        if (!Selection.IsEmpty)
        {
            ReplaceSelection("");
            return;
        }

        var caret = Selection.Caret;
        var to = word ? TextFrameEditing.WordRight(Frame, caret) : TextFrameEditing.NextCharacter(Frame, caret);
        if (to == caret)
        {
            return;
        }

        var (frame, at) = TextFrameEditing.Delete(Frame, caret, to);
        Change(frame, FrameSelection.At(at));
    }

    /// <summary>Eingabe: a new paragraph – in an empty list item it ends the list instead (like Word).</summary>
    private void PressEnter()
    {
        var caret = Selection.Caret;
        var paragraph = Frame.Paragraphs[caret.Paragraph];
        if (Selection.IsEmpty && paragraph.Text.Length == 0 && paragraph.List != PdfListStyle.None)
        {
            Change(TextFrameEditing.ApplyParagraphs(Frame, caret, caret, current => current with { List = PdfListStyle.None }), Selection);
            return;
        }

        ReplaceSelection("\n");
    }

    /// <summary>Tab: in a list item one level in (Umschalt+Tab: out); elsewhere spaces.</summary>
    private void PressTab(bool shift)
    {
        var paragraph = Frame.Paragraphs[Selection.Start.Paragraph];
        if (paragraph.List != PdfListStyle.None || shift)
        {
            ChangeIndent(shift ? -1 : 1);
            return;
        }

        ReplaceSelection("    ");
    }

    // ===== Pointer =====

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        var position = _layout.HitTest(point.Position.X / _scale, point.Position.Y / _scale, out var atLineEnd);
        _clickCount = e.ClickCount;
        _clickRange = e.ClickCount switch
        {
            2 => TextFrameEditing.WordAt(Frame, position),
            >= 3 => TextFrameEditing.ParagraphAt(Frame, position),
            _ => FrameSelection.At(position),
        };
        if (e.ClickCount == 1 && (e.KeyModifiers & KeyModifiers.Shift) != 0)
        {
            MoveTo(position, extend: true, atLineEnd: atLineEnd);
        }
        else
        {
            Select(_clickRange, atLineEnd: e.ClickCount == 1 && atLineEnd);
        }

        _isSelecting = true;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_isSelecting)
        {
            return;
        }

        var point = e.GetPosition(this);
        var position = _layout.HitTest(point.X / _scale, point.Y / _scale, out var atLineEnd);
        if (_clickCount >= 2)
        {
            // by words (paragraphs): the selection grows by whole units from the one clicked
            var unit = _clickCount == 2 ? TextFrameEditing.WordAt(Frame, position) : TextFrameEditing.ParagraphAt(Frame, position);
            Select(position < _clickRange.Start ? new FrameSelection(_clickRange.End, unit.Start) : new FrameSelection(_clickRange.Start, PdfTextPosition.Max(unit.End, _clickRange.End)));
            return;
        }

        Select(new FrameSelection(Selection.Anchor, position), atLineEnd: atLineEnd);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_isSelecting)
        {
            return;
        }

        _isSelecting = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    // ===== State =====

    private void MoveTo(PdfTextPosition target, bool extend, bool keepPreferredX = false, bool atLineEnd = false)
    {
        if (!keepPreferredX)
        {
            _preferredX = null;
        }

        _atLineEnd = atLineEnd;
        Select(extend ? new FrameSelection(Selection.Anchor, target) : FrameSelection.At(target), keepPreferredX, atLineEnd);
    }

    private void Select(FrameSelection range, bool keepPreferredX = false, bool atLineEnd = false)
    {
        if (!keepPreferredX)
        {
            _preferredX = null;
        }

        _atLineEnd = atLineEnd;
        var clamped = new FrameSelection(TextFrameEditing.Clamp(Frame, range.Anchor), TextFrameEditing.Clamp(Frame, range.Caret));
        if (clamped != Selection)
        {
            TypingStyle = null;
        }

        Selection = clamped;
        RestartBlink();
        RaiseSelectionChanged();
    }

    /// <summary>One change of the text: kept for Strg+Z, laid out again, the frame may grow.</summary>
    private void Change(PdfTextFrame frame, FrameSelection selection)
    {
        _undo.Push((Frame, Selection));
        if (_undo.Count > MaxUndoSteps)
        {
            var kept = _undo.Take(MaxUndoSteps).Reverse().ToList();
            _undo.Clear();
            foreach (var entry in kept)
            {
                _undo.Push(entry);
            }
        }

        _redo.Clear();
        SetFrame(frame, selection);
    }

    private void SetFrame(PdfTextFrame frame, FrameSelection selection)
    {
        var height = HeightInPoints;
        Frame = frame;
        IsModified = true;
        _layout = PdfTextFrameLayout.Create(frame, FrameWidth);
        Selection = new FrameSelection(TextFrameEditing.Clamp(frame, selection.Anchor), TextFrameEditing.Clamp(frame, selection.Caret));
        _atLineEnd = false;
        _preferredX = null;
        if (Math.Abs(height - HeightInPoints) > 0.01)
        {
            InvalidateMeasure();
        }

        RestartBlink();
        FrameChanged?.Invoke(this, EventArgs.Empty);
        RaiseSelectionChanged();
    }

    private void RaiseSelectionChanged()
    {
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RestartBlink()
    {
        _caretVisible = true;
        _blink.Stop();
        if (IsFocused)
        {
            _blink.Start();
        }

        InvalidateVisual();
    }
}
