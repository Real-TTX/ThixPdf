namespace ThixPdf.Pdf;

/// <summary>The font families of text frames: the standard fonts of every PDF reader (not embedded, tiny files).</summary>
public enum PdfFontFamily
{
    /// <summary>Helvetica (on screen: Arial – the same widths).</summary>
    Sans,

    /// <summary>Times (on screen: Times New Roman).</summary>
    Serif,

    /// <summary>Courier (on screen: Courier New).</summary>
    Mono,
}

/// <summary>How the lines of a paragraph sit between the edges of its frame.</summary>
public enum PdfTextAlign
{
    Left,
    Center,
    Right,

    /// <summary>Both edges; the last line of a paragraph stays left.</summary>
    Justify,
}

/// <summary>A paragraph as an item of a list.</summary>
public enum PdfListStyle
{
    None,

    /// <summary>"•" in front.</summary>
    Bullet,

    /// <summary>"1.", "2." … – counted over the consecutive numbered paragraphs of a frame.</summary>
    Numbered,
}

/// <summary>How a piece of text looks (character formatting).</summary>
public sealed record PdfTextStyle
{
    public static PdfTextStyle Default { get; } = new();

    public PdfFontFamily Family { get; init; } = PdfFontFamily.Sans;

    /// <summary>Points (1 … 1000; <see cref="PdfFile.AddTextFrame"/> throws outside, the layout clamps).</summary>
    public double Size { get; init; } = 11;

    public bool Bold { get; init; }

    public bool Italic { get; init; }

    public bool Underline { get; init; }

    public PdfColor Color { get; init; } = PdfColor.Black;
}

/// <summary>Text of one look. Never contains line breaks (a new line is a new paragraph); tabs count as spaces.</summary>
public sealed record PdfTextRun(string Text, PdfTextStyle Style);

/// <summary>A paragraph: runs of text and its paragraph formatting.</summary>
public sealed record PdfParagraph
{
    /// <summary>The text with its looks, in order. Empty for an empty paragraph.</summary>
    public IReadOnlyList<PdfTextRun> Runs { get; init; } = [];

    /// <summary>The look of the paragraph mark: the height of an empty paragraph, the list marker, what is typed into an empty paragraph.</summary>
    public PdfTextStyle Style { get; init; } = PdfTextStyle.Default;

    public PdfTextAlign Align { get; init; } = PdfTextAlign.Left;

    /// <summary>Line spacing as a multiple of single spacing (1 = single, 1.15 like Word, 1.5, 2 …; more than 0, at most 10). The extra space lies below the text.</summary>
    public double LineSpacing { get; init; } = 1.15;

    /// <summary>Space above the paragraph in points (not above the first paragraph of a frame).</summary>
    public double SpaceBefore { get; init; }

    /// <summary>Space below the paragraph in points (not below the last paragraph of a frame).</summary>
    public double SpaceAfter { get; init; } = 4;

    public PdfListStyle List { get; init; } = PdfListStyle.None;

    /// <summary>Left indent in points (a list item is indented further by its marker: see <see cref="PdfTextFrameLayout"/>).</summary>
    public double Indent { get; init; }

    /// <summary>The text of all runs.</summary>
    public string Text => string.Concat(Runs.Select(run => run.Text));
}

/// <summary>
/// A text frame: paragraphs inside a rectangle of a page, like a text box in Word. The frame is as wide as it is placed; it grows downwards with its
/// text. Written into the page content as real text (searchable, selectable in every reader) and kept editable by ThixPdf (<see cref="PdfFile.AddTextFrame"/>).
/// </summary>
public sealed record PdfTextFrame
{
    /// <summary>At least one paragraph.</summary>
    public IReadOnlyList<PdfParagraph> Paragraphs { get; init; } = [new PdfParagraph()];

    /// <summary>Distance of the text from the edges of the frame (all four sides), in points.</summary>
    public double Padding { get; init; } = 2;

    /// <summary>Background of the frame (the whole frame, also where it grew with the text), drawn behind the text; null = none (transparent).</summary>
    public PdfColor? Fill { get; init; }

    /// <summary>Border line of the frame, drawn behind the text and inside the frame (the outer edge of the line is the frame edge); null = none.</summary>
    public PdfColor? Border { get; init; }

    /// <summary>Width of the border line in points.</summary>
    public double BorderWidth { get; init; } = 1;

    /// <summary>The text of all paragraphs, one line each.</summary>
    public string PlainText => string.Join("\n", Paragraphs.Select(paragraph => paragraph.Text));

    /// <summary>A frame of plain text: every line a paragraph in one look.</summary>
    public static PdfTextFrame FromPlainText(string text, PdfTextStyle style, PdfTextAlign align = PdfTextAlign.Left)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        var paragraphs = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n')
            .Select(line => new PdfParagraph
            {
                Runs = line.Length == 0 ? [] : [new PdfTextRun(line.Replace('\t', ' '), style)],
                Style = style,
                Align = align,
            })
            .ToList();
        return new PdfTextFrame { Paragraphs = paragraphs };
    }
}

/// <summary>A place in the text of a frame: paragraph and offset in its <see cref="PdfParagraph.Text"/> (0 … length).</summary>
public readonly record struct PdfTextPosition(int Paragraph, int Offset) : IComparable<PdfTextPosition>
{
    public int CompareTo(PdfTextPosition other) => Paragraph != other.Paragraph ? Paragraph.CompareTo(other.Paragraph) : Offset.CompareTo(other.Offset);

    public static bool operator <(PdfTextPosition left, PdfTextPosition right) => left.CompareTo(right) < 0;

    public static bool operator >(PdfTextPosition left, PdfTextPosition right) => left.CompareTo(right) > 0;

    public static bool operator <=(PdfTextPosition left, PdfTextPosition right) => left.CompareTo(right) <= 0;

    public static bool operator >=(PdfTextPosition left, PdfTextPosition right) => left.CompareTo(right) >= 0;

    public static PdfTextPosition Min(PdfTextPosition a, PdfTextPosition b) => a <= b ? a : b;

    public static PdfTextPosition Max(PdfTextPosition a, PdfTextPosition b) => a >= b ? a : b;
}

/// <summary>
/// Where the caret stands: relative to the top-left corner of the frame, in points. <see cref="Top"/> and <see cref="Height"/> cover the ascent and
/// descent of the font at the caret (see <see cref="PdfTextFrameLayout.GetCaret"/>); <see cref="Baseline"/> is the line's baseline.
/// </summary>
public readonly record struct PdfCaret(double X, double Top, double Height, double Baseline);

/// <summary>
/// A piece of a laid-out line in one look and one font. <see cref="CharX"/> holds the left edge of every character and, last, the right edge of
/// the piece (Text.Length + 1 values, relative to the frame's left edge; justified lines spread their spaces).
/// </summary>
public sealed record PdfTextSegment
{
    /// <summary>Offset of the first character in the paragraph's text; -1 for a list marker.</summary>
    public required int Start { get; init; }

    /// <summary>
    /// The characters as they are written and drawn: as many as the paragraph's text has from <see cref="Start"/> (tabs as spaces, characters no font
    /// has as '?'); a line's trailing spaces included.
    /// </summary>
    public required string Text { get; init; }

    public required PdfTextStyle Style { get; init; }

    public required IReadOnlyList<double> CharX { get; init; }

    /// <summary>
    /// The font the text is written in: a standard font ("Helvetica-Bold", "Times-Italic" …) or, for characters the standard fonts lack, the family
    /// name of the embedded system font ("Segoe UI"). Screens draw a standard font with its metric twin (Arial, Times New Roman, Courier New).
    /// </summary>
    public required string FontName { get; init; }

    /// <summary>True when <see cref="FontName"/> is an embedded system font instead of a standard font.</summary>
    public bool IsEmbeddedFont { get; init; }

    public double X => CharX[0];

    public double Right => CharX[^1];

    /// <summary>The file of the embedded system font (null for standard fonts).</summary>
    internal string? FontFile { get; init; }
}

/// <summary>An underline of a laid-out frame: a filled rectangle relative to the frame's top-left corner, in the colour of its text.</summary>
public readonly record struct PdfTextUnderline(PdfRect Rect, PdfColor Color);

/// <summary>One laid-out line of a frame. Offsets <see cref="Start"/> … <see cref="End"/> (exclusive) of its paragraph; spaces at the end belong to the line.</summary>
public sealed record PdfTextLine
{
    public required int Paragraph { get; init; }

    public required int Start { get; init; }

    public required int End { get; init; }

    /// <summary>Top of the line box, relative to the frame's top edge (padding included).</summary>
    public required double Top { get; init; }

    /// <summary>The largest font line height × size on the line × the paragraph's line spacing (see <see cref="PdfTextFrameLayout"/>).</summary>
    public required double Height { get; init; }

    /// <summary>Baseline, relative to the frame's top edge.</summary>
    public required double Baseline { get; init; }

    /// <summary>The pieces of text from left to right; the list marker (Start = -1) first on the first line of a list item.</summary>
    public required IReadOnlyList<PdfTextSegment> Segments { get; init; }

    public double Bottom => Top + Height;
}
