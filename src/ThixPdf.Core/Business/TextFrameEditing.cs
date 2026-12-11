using System.Globalization;
using ThixPdf.Pdf;

namespace ThixPdf.Core.Business;

/// <summary>A selection in the text of a frame: where it began (<see cref="Anchor"/>) and where the caret is (<see cref="Caret"/>).</summary>
public readonly record struct FrameSelection(PdfTextPosition Anchor, PdfTextPosition Caret)
{
    public PdfTextPosition Start => PdfTextPosition.Min(Anchor, Caret);

    public PdfTextPosition End => PdfTextPosition.Max(Anchor, Caret);

    public bool IsEmpty => Anchor == Caret;

    public static FrameSelection At(PdfTextPosition position) => new(position, position);
}

/// <summary>The formatting of a selection as the ribbon shows it: a value where every character (paragraph) agrees, null where they differ.</summary>
public sealed record TextFormat
{
    public PdfFontFamily? Family { get; init; }

    public double? Size { get; init; }

    /// <summary>True when every character is bold (Word shows the button pressed then).</summary>
    public bool Bold { get; init; }

    public bool Italic { get; init; }

    public bool Underline { get; init; }

    public PdfColor? Color { get; init; }

    public PdfTextAlign? Align { get; init; }

    public PdfListStyle? List { get; init; }

    public double? LineSpacing { get; init; }
}

/// <summary>
/// Editing the text of a text frame like in Word: typing and deleting over paragraphs, formatting characters and paragraphs, lists, the moves of the
/// caret by characters and words, copying a piece with its looks. Pure functions on <see cref="PdfTextFrame"/> – the editor keeps the state, the
/// layout (<see cref="PdfTextFrameLayout"/>) shows it.
/// </summary>
public static class TextFrameEditing
{
    /// <summary>The sizes the ribbon offers (any size from <see cref="MinFontSize"/> to <see cref="MaxFontSize"/> can be typed).</summary>
    public static IReadOnlyList<double> FontSizes { get; } = [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 22, 24, 28, 32, 36, 48, 60, 72];

    /// <summary>The line spacings the ribbon offers.</summary>
    public static IReadOnlyList<double> LineSpacings { get; } = [1.0, 1.15, 1.5, 2.0, 2.5, 3.0];

    public const double MinFontSize = 1;

    public const double MaxFontSize = 400;

    /// <summary>How far a list or "Einzug vergrößern" indents (points).</summary>
    public const double IndentStep = 18;

    /// <summary>The style of a new text frame: the font size the editor uses, black, the sans-serif font.</summary>
    public static PdfTextStyle NewStyle(double fontSize, PdfColor color) => PdfTextStyle.Default with { Size = ClampSize(fontSize), Color = color };

    /// <summary>An empty frame whose typing style is <paramref name="style"/>.</summary>
    public static PdfTextFrame Empty(PdfTextStyle style) => new() { Paragraphs = [new PdfParagraph { Style = style }] };

    public static double ClampSize(double size) => Math.Clamp(Math.Round(size * 2, MidpointRounding.AwayFromZero) / 2, MinFontSize, MaxFontSize);

    /// <summary>True when the frame holds no visible character.</summary>
    public static bool IsEmpty(PdfTextFrame frame) => frame.Paragraphs.All(paragraph => paragraph.Text.Trim().Length == 0);

    /// <summary>The position after the last character.</summary>
    public static PdfTextPosition End(PdfTextFrame frame) => new(frame.Paragraphs.Count - 1, frame.Paragraphs[^1].Text.Length);

    /// <summary>The whole text.</summary>
    public static FrameSelection All(PdfTextFrame frame) => new(new PdfTextPosition(0, 0), End(frame));

    /// <summary>A position inside the frame (paragraph and offset kept within their bounds).</summary>
    public static PdfTextPosition Clamp(PdfTextFrame frame, PdfTextPosition position)
    {
        var paragraph = Math.Clamp(position.Paragraph, 0, frame.Paragraphs.Count - 1);
        return new PdfTextPosition(paragraph, Math.Clamp(position.Offset, 0, frame.Paragraphs[paragraph].Text.Length));
    }

    // ===== Typing and deleting =====

    /// <summary>
    /// Replaces the text from <paramref name="start"/> to <paramref name="end"/> with <paramref name="text"/> in <paramref name="style"/> ("\n" starts a new
    /// paragraph with the formatting of the one it splits). Returns the new frame and the caret after the inserted text.
    /// </summary>
    public static (PdfTextFrame Frame, PdfTextPosition Caret) Replace(PdfTextFrame frame, PdfTextPosition start, PdfTextPosition end, string text, PdfTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (deleted, at) = Delete(frame, start, end);
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace('\t', ' ').Split('\n');
        var paragraphs = deleted.Paragraphs.ToList();
        var host = paragraphs[at.Paragraph];
        var before = Slice(host.Runs, 0, at.Offset);
        var after = Slice(host.Runs, at.Offset, host.Text.Length);
        if (lines.Length == 1)
        {
            paragraphs[at.Paragraph] = host with { Runs = Merge([.. before, new PdfTextRun(lines[0], style), .. after]) };
            return (deleted with { Paragraphs = paragraphs }, new PdfTextPosition(at.Paragraph, at.Offset + lines[0].Length));
        }

        var created = new List<PdfParagraph> { host with { Runs = Merge([.. before, new PdfTextRun(lines[0], style)]) } };
        for (var index = 1; index < lines.Length - 1; index++)
        {
            created.Add(host with { Runs = Merge([new PdfTextRun(lines[index], style)]), Style = style });
        }

        created.Add(host with { Runs = Merge([new PdfTextRun(lines[^1], style), .. after]), Style = style });
        paragraphs.RemoveAt(at.Paragraph);
        paragraphs.InsertRange(at.Paragraph, created);
        return (deleted with { Paragraphs = paragraphs }, new PdfTextPosition(at.Paragraph + lines.Length - 1, lines[^1].Length));
    }

    /// <summary>Replaces a range with a piece of another frame (paste with its looks); its paragraphs keep their formatting. Returns the caret after it.</summary>
    public static (PdfTextFrame Frame, PdfTextPosition Caret) ReplaceWithFragment(PdfTextFrame frame, PdfTextPosition start, PdfTextPosition end, PdfTextFrame fragment)
    {
        var (deleted, at) = Delete(frame, start, end);
        var paragraphs = deleted.Paragraphs.ToList();
        var host = paragraphs[at.Paragraph];
        var before = Slice(host.Runs, 0, at.Offset);
        var after = Slice(host.Runs, at.Offset, host.Text.Length);
        var pieces = fragment.Paragraphs;
        if (pieces.Count == 1)
        {
            paragraphs[at.Paragraph] = host with { Runs = Merge([.. before, .. pieces[0].Runs, .. after]) };
            return (deleted with { Paragraphs = paragraphs }, new PdfTextPosition(at.Paragraph, at.Offset + pieces[0].Text.Length));
        }

        var created = new List<PdfParagraph> { host with { Runs = Merge([.. before, .. pieces[0].Runs]) } };
        created.AddRange(pieces.Skip(1).Take(pieces.Count - 2));
        created.Add(pieces[^1] with { Runs = Merge([.. pieces[^1].Runs, .. after]) });
        paragraphs.RemoveAt(at.Paragraph);
        paragraphs.InsertRange(at.Paragraph, created);
        return (deleted with { Paragraphs = paragraphs }, new PdfTextPosition(at.Paragraph + pieces.Count - 1, pieces[^1].Text.Length));
    }

    /// <summary>Removes the text from <paramref name="start"/> to <paramref name="end"/> (paragraphs in between go, the first one keeps its formatting).</summary>
    public static (PdfTextFrame Frame, PdfTextPosition Caret) Delete(PdfTextFrame frame, PdfTextPosition start, PdfTextPosition end)
    {
        var from = Clamp(frame, PdfTextPosition.Min(start, end));
        var to = Clamp(frame, PdfTextPosition.Max(start, end));
        if (from == to)
        {
            return (frame, from);
        }

        var paragraphs = frame.Paragraphs.ToList();
        var first = paragraphs[from.Paragraph];
        var last = paragraphs[to.Paragraph];
        var runs = Merge([.. Slice(first.Runs, 0, from.Offset), .. Slice(last.Runs, to.Offset, last.Text.Length)]);
        paragraphs[from.Paragraph] = first with { Runs = runs };
        paragraphs.RemoveRange(from.Paragraph + 1, to.Paragraph - from.Paragraph);
        return (frame with { Paragraphs = paragraphs }, from);
    }

    /// <summary>The text from <paramref name="start"/> to <paramref name="end"/> as a frame of its own (copy with the looks).</summary>
    public static PdfTextFrame Fragment(PdfTextFrame frame, PdfTextPosition start, PdfTextPosition end)
    {
        var from = Clamp(frame, PdfTextPosition.Min(start, end));
        var to = Clamp(frame, PdfTextPosition.Max(start, end));
        var paragraphs = new List<PdfParagraph>();
        for (var index = from.Paragraph; index <= to.Paragraph; index++)
        {
            var paragraph = frame.Paragraphs[index];
            var first = index == from.Paragraph ? from.Offset : 0;
            var last = index == to.Paragraph ? to.Offset : paragraph.Text.Length;
            paragraphs.Add(paragraph with { Runs = Slice(paragraph.Runs, first, last) });
        }

        return frame with { Paragraphs = paragraphs };
    }

    /// <summary>The plain text from <paramref name="start"/> to <paramref name="end"/>, paragraphs separated by line breaks.</summary>
    public static string PlainText(PdfTextFrame frame, PdfTextPosition start, PdfTextPosition end) =>
        string.Join(Environment.NewLine, Fragment(frame, start, end).Paragraphs.Select(paragraph => paragraph.Text));

    // ===== Formatting =====

    /// <summary>
    /// The look a character typed at <paramref name="position"/> gets: the look of the character before it (at the start of a paragraph: of the first
    /// character, in an empty paragraph: of the paragraph mark).
    /// </summary>
    public static PdfTextStyle StyleAt(PdfTextFrame frame, PdfTextPosition position)
    {
        position = Clamp(frame, position);
        var paragraph = frame.Paragraphs[position.Paragraph];
        if (paragraph.Runs.Count == 0)
        {
            return paragraph.Style;
        }

        var offset = 0;
        foreach (var run in paragraph.Runs)
        {
            if (position.Offset <= offset + run.Text.Length && position.Offset > offset)
            {
                return run.Style;
            }

            offset += run.Text.Length;
        }

        return paragraph.Runs[0].Style;
    }

    /// <summary>
    /// Changes the look of the characters from <paramref name="start"/> to <paramref name="end"/>. Paragraphs the range covers completely (and empty
    /// ones in it) change their paragraph mark too, so their empty lines and list markers follow.
    /// </summary>
    public static PdfTextFrame ApplyStyle(PdfTextFrame frame, PdfTextPosition start, PdfTextPosition end, Func<PdfTextStyle, PdfTextStyle> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var from = Clamp(frame, PdfTextPosition.Min(start, end));
        var to = Clamp(frame, PdfTextPosition.Max(start, end));
        var paragraphs = frame.Paragraphs.ToList();
        for (var index = from.Paragraph; index <= to.Paragraph; index++)
        {
            var paragraph = paragraphs[index];
            var length = paragraph.Text.Length;
            var first = index == from.Paragraph ? from.Offset : 0;
            var last = index == to.Paragraph ? to.Offset : length;
            var runs = Merge(
            [
                .. Slice(paragraph.Runs, 0, first),
                .. Slice(paragraph.Runs, first, last).Select(run => run with { Style = change(run.Style) }),
                .. Slice(paragraph.Runs, last, length),
            ]);
            var coversAll = first == 0 && last == length;
            paragraphs[index] = paragraph with { Runs = runs, Style = coversAll ? change(paragraph.Style) : paragraph.Style };
        }

        return frame with { Paragraphs = paragraphs };
    }

    /// <summary>Changes the paragraphs the range touches (alignment, spacing, list, indent).</summary>
    public static PdfTextFrame ApplyParagraphs(PdfTextFrame frame, PdfTextPosition start, PdfTextPosition end, Func<PdfParagraph, PdfParagraph> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var from = Clamp(frame, PdfTextPosition.Min(start, end));
        var to = Clamp(frame, PdfTextPosition.Max(start, end));
        var paragraphs = frame.Paragraphs.ToList();
        for (var index = from.Paragraph; index <= to.Paragraph; index++)
        {
            paragraphs[index] = change(paragraphs[index]);
        }

        return frame with { Paragraphs = paragraphs };
    }

    /// <summary>Aufzählung / Nummerierung: on for every paragraph of the range, or off when all of them already are this kind of list.</summary>
    public static PdfTextFrame ToggleList(PdfTextFrame frame, PdfTextPosition start, PdfTextPosition end, PdfListStyle style)
    {
        var from = Clamp(frame, PdfTextPosition.Min(start, end));
        var to = Clamp(frame, PdfTextPosition.Max(start, end));
        var allOn = Enumerable.Range(from.Paragraph, to.Paragraph - from.Paragraph + 1).All(index => frame.Paragraphs[index].List == style);
        return ApplyParagraphs(frame, from, to, paragraph => paragraph with { List = allOn ? PdfListStyle.None : style });
    }

    /// <summary>Einzug vergrößern / verkleinern by <see cref="IndentStep"/> (never below 0).</summary>
    public static PdfTextFrame ChangeIndent(PdfTextFrame frame, PdfTextPosition start, PdfTextPosition end, int steps) =>
        ApplyParagraphs(frame, start, end, paragraph => paragraph with { Indent = Math.Max(0, paragraph.Indent + steps * IndentStep) });

    /// <summary>What the ribbon shows for the range (an empty range: the look typing would get and its paragraph).</summary>
    public static TextFormat FormatOf(PdfTextFrame frame, PdfTextPosition start, PdfTextPosition end, PdfTextStyle? typingStyle = null)
    {
        var from = Clamp(frame, PdfTextPosition.Min(start, end));
        var to = Clamp(frame, PdfTextPosition.Max(start, end));
        IReadOnlyList<PdfTextStyle> styles = from == to ? [typingStyle ?? StyleAt(frame, from)] : StylesIn(frame, from, to);
        var paragraphs = frame.Paragraphs.Skip(from.Paragraph).Take(to.Paragraph - from.Paragraph + 1).ToList();
        return new TextFormat
        {
            Family = Same(styles, style => style.Family),
            Size = Same(styles, style => style.Size),
            Bold = styles.All(style => style.Bold),
            Italic = styles.All(style => style.Italic),
            Underline = styles.All(style => style.Underline),
            Color = Same(styles, style => style.Color),
            Align = Same(paragraphs, paragraph => paragraph.Align),
            List = Same(paragraphs, paragraph => paragraph.List),
            LineSpacing = Same(paragraphs, paragraph => paragraph.LineSpacing),
        };
    }

    // ===== Moving the caret =====

    /// <summary>One character (grapheme) back; from the start of a paragraph to the end of the one before.</summary>
    public static PdfTextPosition PreviousCharacter(PdfTextFrame frame, PdfTextPosition position)
    {
        position = Clamp(frame, position);
        if (position.Offset == 0)
        {
            return position.Paragraph == 0 ? position : new PdfTextPosition(position.Paragraph - 1, frame.Paragraphs[position.Paragraph - 1].Text.Length);
        }

        var text = frame.Paragraphs[position.Paragraph].Text;
        var previous = 0;
        foreach (var boundary in Graphemes(text))
        {
            if (boundary >= position.Offset)
            {
                break;
            }

            previous = boundary;
        }

        return position with { Offset = previous };
    }

    /// <summary>One character (grapheme) on; from the end of a paragraph to the start of the next.</summary>
    public static PdfTextPosition NextCharacter(PdfTextFrame frame, PdfTextPosition position)
    {
        position = Clamp(frame, position);
        var text = frame.Paragraphs[position.Paragraph].Text;
        if (position.Offset >= text.Length)
        {
            return position.Paragraph == frame.Paragraphs.Count - 1 ? position : new PdfTextPosition(position.Paragraph + 1, 0);
        }

        return position with { Offset = Graphemes(text).First(boundary => boundary > position.Offset) };
    }

    /// <summary>Strg+←: to the start of the word (or of the word before).</summary>
    public static PdfTextPosition WordLeft(PdfTextFrame frame, PdfTextPosition position)
    {
        position = Clamp(frame, position);
        if (position.Offset == 0)
        {
            return PreviousCharacter(frame, position);
        }

        var text = frame.Paragraphs[position.Paragraph].Text;
        var index = position.Offset;
        while (index > 0 && char.IsWhiteSpace(text[index - 1]))
        {
            index--;
        }

        while (index > 0 && !char.IsWhiteSpace(text[index - 1]))
        {
            index--;
        }

        return position with { Offset = index };
    }

    /// <summary>Strg+→: to the start of the next word.</summary>
    public static PdfTextPosition WordRight(PdfTextFrame frame, PdfTextPosition position)
    {
        position = Clamp(frame, position);
        var text = frame.Paragraphs[position.Paragraph].Text;
        if (position.Offset >= text.Length)
        {
            return NextCharacter(frame, position);
        }

        var index = position.Offset;
        while (index < text.Length && !char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        while (index < text.Length && char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        return position with { Offset = index };
    }

    /// <summary>The word at a position (double click); spaces count as a word of their own.</summary>
    public static FrameSelection WordAt(PdfTextFrame frame, PdfTextPosition position)
    {
        position = Clamp(frame, position);
        var text = frame.Paragraphs[position.Paragraph].Text;
        if (text.Length == 0)
        {
            return FrameSelection.At(position);
        }

        var index = Math.Min(position.Offset, text.Length - 1);
        var isSpace = char.IsWhiteSpace(text[index]);
        var start = index;
        var end = index;
        while (start > 0 && char.IsWhiteSpace(text[start - 1]) == isSpace)
        {
            start--;
        }

        while (end < text.Length && char.IsWhiteSpace(text[end]) == isSpace)
        {
            end++;
        }

        return new FrameSelection(position with { Offset = start }, position with { Offset = end });
    }

    /// <summary>The paragraph at a position (triple click).</summary>
    public static FrameSelection ParagraphAt(PdfTextFrame frame, PdfTextPosition position)
    {
        position = Clamp(frame, position);
        return new FrameSelection(new PdfTextPosition(position.Paragraph, 0), new PdfTextPosition(position.Paragraph, frame.Paragraphs[position.Paragraph].Text.Length));
    }

    // ===== Runs =====

    /// <summary>The runs of the characters <paramref name="start"/> … <paramref name="end"/> (exclusive) of a paragraph.</summary>
    private static List<PdfTextRun> Slice(IReadOnlyList<PdfTextRun> runs, int start, int end)
    {
        var result = new List<PdfTextRun>();
        var offset = 0;
        foreach (var run in runs)
        {
            var runStart = offset;
            var runEnd = offset + run.Text.Length;
            offset = runEnd;
            var from = Math.Max(start, runStart);
            var to = Math.Min(end, runEnd);
            if (to > from)
            {
                result.Add(run with { Text = run.Text[(from - runStart)..(to - runStart)] });
            }
        }

        return result;
    }

    /// <summary>Drops empty runs and joins neighbours of the same look.</summary>
    private static List<PdfTextRun> Merge(IEnumerable<PdfTextRun> runs)
    {
        var result = new List<PdfTextRun>();
        foreach (var run in runs)
        {
            if (run.Text.Length == 0)
            {
                continue;
            }

            if (result.Count > 0 && result[^1].Style == run.Style)
            {
                result[^1] = result[^1] with { Text = result[^1].Text + run.Text };
                continue;
            }

            result.Add(run);
        }

        return result;
    }

    private static List<PdfTextStyle> StylesIn(PdfTextFrame frame, PdfTextPosition from, PdfTextPosition to)
    {
        var styles = Fragment(frame, from, to).Paragraphs.SelectMany(paragraph => paragraph.Runs).Select(run => run.Style).ToList();
        return styles.Count > 0 ? styles : [StyleAt(frame, from)];
    }

    private static T? Same<TItem, T>(IReadOnlyList<TItem> items, Func<TItem, T> value)
        where T : struct
    {
        if (items.Count == 0)
        {
            return null;
        }

        var first = value(items[0]);
        return items.All(item => EqualityComparer<T>.Default.Equals(value(item), first)) ? first : null;
    }

    /// <summary>The offsets after each grapheme of <paramref name="text"/>.</summary>
    private static IEnumerable<int> Graphemes(string text)
    {
        var index = 0;
        while (index < text.Length)
        {
            index += Math.Max(1, StringInfo.GetNextTextElementLength(text, index));
            yield return index;
        }
    }
}
