using ThixPdf.Pdf.Internal;

namespace ThixPdf.Pdf;

/// <summary>
/// THE layout of a text frame: line breaking, alignment, lists and spacing – the same result the page content is written from and the editor draws
/// and places its caret by (what you type is what the PDF shows). Pure computation on the metrics of the standard fonts (and of the system font for
/// characters they lack): no PDFium, safe on any thread. All coordinates in points, relative to the frame's top-left corner, padding included.
/// <para>The rules:</para>
/// <list type="bullet">
/// <item><b>Characters.</b> Characters of WinAnsiEncoding (all of German, €, „“, –, •) use the standard font of their style with the widths every
/// reader uses; others use the first system font that has them (embedded when written, regular weight) and become "?" when none has. Tabs count
/// as spaces. No kerning: every character stands at its <see cref="PdfTextSegment.CharX"/>.</item>
/// <item><b>Line breaking.</b> Greedy: a line breaks after a run of spaces or after a hyphen between letters/digits; the spaces belong to the line
/// that ends with them (they do not count for alignment and may stand beyond the right edge). A word longer than the line is broken between
/// characters (at least one character per line).</item>
/// <item><b>Width.</b> The text of a paragraph runs from <c>Padding + Indent</c> (+ the list indent) to <c>Width - Padding</c>.</item>
/// <item><b>Lists.</b> The marker ("•" or "1.", "2." … counted over consecutive numbered paragraphs) is written in the paragraph's
/// <see cref="PdfParagraph.Style"/> at <c>Padding + Indent</c>; the text of every line of the item starts at
/// <c>Padding + Indent + max(1.5 em, marker width + 0.35 em)</c> (em = the size of the paragraph's style): a hanging indent.</item>
/// <item><b>Alignment.</b> Left, centre, right inside the text width, by the width without the trailing spaces. Justify spreads the remaining width
/// evenly over the spaces before the last visible character of a line, except on the last line of a paragraph and on lines without spaces.</item>
/// <item><b>Line height.</b> The largest <c>font line height × size</c> of the characters on the line (and of the marker on the first line of a list
/// item; an empty line: of the paragraph's style) × <see cref="PdfParagraph.LineSpacing"/>. Font line height: 1.15 em for Sans and Serif, 1.13 em
/// for Mono (the metrics of Arial, Times New Roman, Courier New), a fallback font's own. The baseline lies <c>max(ascent + half line gap)</c>
/// below the top of the line; the extra space of a line spacing above 1 lies below the text.</item>
/// <item><b>Paragraph spacing.</b> <see cref="PdfParagraph.SpaceAfter"/> of a paragraph plus <see cref="PdfParagraph.SpaceBefore"/> of the next one
/// lie between them; nothing above the first or below the last paragraph. Sizes are clamped to 1 … 1000 points, line spacing to 0.25 … 10,
/// negative spacing, indent and padding count as 0.</item>
/// <item><b>Underline.</b> A filled rectangle <c>max(0.5, 0.05 em)</c> high whose centre lies 0.1 em below the baseline, under the characters of the
/// segment up to the last visible character of the line (<see cref="Underlines"/>).</item>
/// </list>
/// </summary>
public sealed class PdfTextFrameLayout
{
    /// <summary>The hanging indent of list items in em of the paragraph's style (at least the marker width + <see cref="ListGapEm"/>).</summary>
    public const double ListIndentEm = 1.5;

    /// <summary>The least gap between a list marker and the text in em.</summary>
    public const double ListGapEm = 0.35;

    /// <summary>The width of a selected paragraph mark in em of the paragraph's style.</summary>
    public const double ParagraphMarkEm = 0.3;

    private const double Epsilon = 1e-9;
    private const double UnderlineOffsetEm = 0.1;
    private const double UnderlineThicknessEm = 0.05;
    private const double MinUnderlineThickness = 0.5;

    private readonly LineInfo[] _lineInfos;
    private readonly int[] _firstLineOfParagraph;
    private readonly int[] _paragraphLengths;

    private PdfTextFrameLayout(PdfTextFrame frame, double width, LineInfo[] lines, int[] firstLineOfParagraph, int[] paragraphLengths, double contentHeight, IReadOnlyList<PdfTextUnderline> underlines)
    {
        Frame = frame;
        Width = width;
        _lineInfos = lines;
        _firstLineOfParagraph = firstLineOfParagraph;
        _paragraphLengths = paragraphLengths;
        Lines = lines.Select(line => line.Line).ToArray();
        ContentHeight = contentHeight;
        Underlines = underlines;
    }

    public PdfTextFrame Frame { get; }

    /// <summary>The width the frame was laid out in (padding included).</summary>
    public double Width { get; }

    /// <summary>The height the text needs (padding included; an empty frame is one line high).</summary>
    public double ContentHeight { get; }

    /// <summary>The lines from top to bottom.</summary>
    public IReadOnlyList<PdfTextLine> Lines { get; }

    /// <summary>The underlines of the text (drawn in front of the text, written into the page as filled rectangles).</summary>
    public IReadOnlyList<PdfTextUnderline> Underlines { get; }

    /// <summary>Lays out <paramref name="frame"/> in a frame <paramref name="width"/> points wide.</summary>
    public static PdfTextFrameLayout Create(PdfTextFrame frame, double width)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (double.IsNaN(width) || double.IsInfinity(width))
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "The width must be a finite number.");
        }

        return new Builder(frame, Math.Max(0, width)).Build();
    }

    /// <summary>The font size a style is laid out and written with (clamped to 1 … 1000 points).</summary>
    internal static double EffectiveSize(PdfTextStyle style) => double.IsNaN(style.Size) ? 11 : Math.Clamp(style.Size, 1, 1000);

    /// <summary>
    /// The caret at <paramref name="position"/>. At a soft line break (the end of one line is the start of the next) the caret stands at the start of
    /// the next line, or at the end of the previous one with <paramref name="atLineEnd"/>. Its height is the ascent + descent of the font of the
    /// character before the position (at the start of a paragraph: of the first character; in an empty paragraph: of its style); X is the left edge of
    /// the character at the position.
    /// </summary>
    public PdfCaret GetCaret(PdfTextPosition position, bool atLineEnd = false)
    {
        position = Clamp(position);
        var info = _lineInfos[LineOf(position, atLineEnd)];
        var x = info.XAt(position.Offset);
        var (ascent, descent) = info.CaretMetrics(position.Offset);
        return new PdfCaret(x, info.Line.Baseline - ascent, ascent + descent, info.Line.Baseline);
    }

    /// <summary>
    /// The position nearest to a point (clicks): the line under y (above the first: the first, below the last: the last; between two paragraphs: the
    /// nearer one), then the nearest character edge. On a line that ends with a soft break its end is not offered (it belongs to the next line): the
    /// position before the last character is the rightmost one – use the overload with <c>atLineEnd</c> to reach the very end.
    /// </summary>
    public PdfTextPosition HitTest(double x, double y)
    {
        var info = _lineInfos[LineAt(y)];
        return new PdfTextPosition(info.Line.Paragraph, info.NearestOffset(x, includeSoftEnd: false));
    }

    /// <summary>
    /// Like <see cref="HitTest(double, double)"/>, but the end of a line with a soft break is offered too: then <paramref name="atLineEnd"/> is true
    /// (pass it to <see cref="GetCaret"/> so the caret stays at the end of that line).
    /// </summary>
    public PdfTextPosition HitTest(double x, double y, out bool atLineEnd)
    {
        var info = _lineInfos[LineAt(y)];
        var offset = info.NearestOffset(x, includeSoftEnd: true);
        atLineEnd = !info.IsLastOfParagraph && offset == info.Line.End && info.Line.End > info.Line.Start;
        return new PdfTextPosition(info.Line.Paragraph, offset);
    }

    /// <summary>
    /// The rectangles that mark the text from <paramref name="start"/> to <paramref name="end"/> (one per line, as high as the line; trailing spaces
    /// included). When the selection goes on past the end of a paragraph, the rectangle of its last line gets <see cref="ParagraphMarkEm"/> more for
    /// the paragraph mark – so empty lines get a small width.
    /// </summary>
    public IReadOnlyList<PdfRect> GetSelectionRects(PdfTextPosition start, PdfTextPosition end)
    {
        start = Clamp(start);
        end = Clamp(end);
        if (start > end)
        {
            (start, end) = (end, start);
        }

        var rects = new List<PdfRect>();
        if (start == end)
        {
            return rects;
        }

        foreach (var info in _lineInfos)
        {
            var line = info.Line;
            var paragraph = line.Paragraph;
            if (paragraph < start.Paragraph || paragraph > end.Paragraph)
            {
                continue;
            }

            var from = paragraph == start.Paragraph ? start.Offset : 0;
            var to = paragraph == end.Paragraph ? end.Offset : _paragraphLengths[paragraph];
            var low = Math.Max(from, line.Start);
            var high = Math.Min(to, line.End);
            var markSelected = info.IsLastOfParagraph && paragraph < end.Paragraph && from <= line.End;
            if (low > high || (low == high && !markSelected))
            {
                continue;
            }

            var left = info.XAt(low);
            var right = info.XAt(high);
            if (markSelected)
            {
                right += ParagraphMarkEm * EffectiveSize(Paragraph(paragraph).Style);
            }

            if (right > left)
            {
                rects.Add(new PdfRect(left, line.Top, right - left, line.Height));
            }
        }

        return rects;
    }

    /// <summary>The line that holds <paramref name="position"/> (index in <see cref="Lines"/>), with the same rule as <see cref="GetCaret"/>.</summary>
    public int LineOf(PdfTextPosition position, bool atLineEnd = false)
    {
        position = Clamp(position);
        var first = _firstLineOfParagraph[position.Paragraph];
        for (var index = first; index < _lineInfos.Length && _lineInfos[index].Line.Paragraph == position.Paragraph; index++)
        {
            var info = _lineInfos[index];
            if (position.Offset < info.Line.End || info.IsLastOfParagraph)
            {
                return index;
            }

            if (position.Offset == info.Line.End && atLineEnd)
            {
                return index;
            }
        }

        return first;
    }

    /// <summary>
    /// The position on the line <paramref name="lines"/> above (negative) or below (positive), nearest to <paramref name="x"/> (arrow up/down). Above
    /// the first line: the start of the first line; below the last: the end of the last line.
    /// </summary>
    public PdfTextPosition MoveVertically(PdfTextPosition position, double x, int lines) => MoveVertically(position, x, lines, atLineEnd: false);

    /// <summary>
    /// Like <see cref="MoveVertically(PdfTextPosition, double, int)"/> for a caret that stands at the end of a line with a soft break
    /// (<paramref name="atLineEnd"/>, see <see cref="GetCaret"/>): counted from that line.
    /// </summary>
    public PdfTextPosition MoveVertically(PdfTextPosition position, double x, int lines, bool atLineEnd)
    {
        var current = LineOf(position, atLineEnd);
        var target = current + lines;
        if (target < 0)
        {
            var first = _lineInfos[0].Line;
            return new PdfTextPosition(first.Paragraph, first.Start);
        }

        if (target >= _lineInfos.Length)
        {
            var last = _lineInfos[^1].Line;
            return new PdfTextPosition(last.Paragraph, last.End);
        }

        var info = _lineInfos[target];
        return new PdfTextPosition(info.Line.Paragraph, info.NearestOffset(x, includeSoftEnd: false));
    }

    /// <summary>
    /// Start and end of the line that holds <paramref name="position"/> (Pos1/Ende). The end of a line with a soft break is the start of the next line:
    /// show the caret there with <c>atLineEnd</c>.
    /// </summary>
    public (PdfTextPosition Start, PdfTextPosition End) LineBounds(PdfTextPosition position, bool atLineEnd = false)
    {
        var line = _lineInfos[LineOf(position, atLineEnd)].Line;
        return (new PdfTextPosition(line.Paragraph, line.Start), new PdfTextPosition(line.Paragraph, line.End));
    }

    private PdfParagraph Paragraph(int index) => Frame.Paragraphs.Count == 0 ? new PdfParagraph() : Frame.Paragraphs[index];

    private PdfTextPosition Clamp(PdfTextPosition position)
    {
        var paragraph = Math.Clamp(position.Paragraph, 0, _paragraphLengths.Length - 1);
        if (paragraph != position.Paragraph)
        {
            return new PdfTextPosition(paragraph, position.Paragraph < 0 ? 0 : _paragraphLengths[paragraph]);
        }

        return new PdfTextPosition(paragraph, Math.Clamp(position.Offset, 0, _paragraphLengths[paragraph]));
    }

    private int LineAt(double y)
    {
        if (y < _lineInfos[0].Line.Top)
        {
            return 0;
        }

        for (var index = 0; index < _lineInfos.Length; index++)
        {
            var line = _lineInfos[index].Line;
            if (y < line.Bottom)
            {
                if (y >= line.Top || index == 0)
                {
                    return index;
                }

                // In the gap between two paragraphs: the nearer line.
                var previous = _lineInfos[index - 1].Line;
                return y - previous.Bottom < line.Top - y ? index - 1 : index;
            }
        }

        return _lineInfos.Length - 1;
    }

    // Fonts of the layout -------------------------------------------------------------------

    /// <summary>A font a character is laid out and written with: a standard font or a fallback system font.</summary>
    private sealed class LayoutFont
    {
        private static readonly Dictionary<string, LayoutFont> StandardFonts = CreateStandardFonts();
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<FallbackFont, LayoutFont> Fallbacks = new();

        private LayoutFont(string name, bool isEmbedded, string? file, double ascent, double descent, double lineHeight, PdfFontFamily family, bool bold, bool italic, FallbackFont? fallback)
        {
            Name = name;
            IsEmbedded = isEmbedded;
            File = file;
            Ascent = ascent;
            Descent = descent;
            LineHeight = lineHeight;
            Family = family;
            Bold = bold;
            Italic = italic;
            Fallback = fallback;
        }

        public string Name { get; }

        public bool IsEmbedded { get; }

        public string? File { get; }

        public double Ascent { get; }

        public double Descent { get; }

        public double LineHeight { get; }

        public PdfFontFamily Family { get; }

        public bool Bold { get; }

        public bool Italic { get; }

        public FallbackFont? Fallback { get; }

        /// <summary>Ascent plus half the line gap: the distance from the top of a single-spaced line to the baseline, in em.</summary>
        public double Top => Ascent + (LineHeight - Ascent - Descent) / 2;

        public static LayoutFont Standard(PdfTextStyle style) => StandardFonts[StandardFontMetrics.FontName(style)];

        public static LayoutFont ForFallback(FallbackFont font) => Fallbacks.GetOrAdd(font, static f =>
            new LayoutFont(f.FamilyName, true, f.Path, f.Ascent, f.Descent, f.LineHeight, PdfFontFamily.Sans, false, false, f));

        public double WidthEm(int codePoint) => Fallback is { } fallback
            ? fallback.AdvanceEm(codePoint)
            : StandardFontMetrics.WidthEm(Family, Bold, Italic, (char)codePoint);

        private static Dictionary<string, LayoutFont> CreateStandardFonts()
        {
            var fonts = new Dictionary<string, LayoutFont>(StringComparer.Ordinal);
            foreach (var family in Enum.GetValues<PdfFontFamily>())
            {
                foreach (var bold in new[] { false, true })
                {
                    foreach (var italic in new[] { false, true })
                    {
                        var name = StandardFontMetrics.FontName(family, bold, italic);
                        fonts[name] = new LayoutFont(name, false, null, StandardFontMetrics.Ascent(family), StandardFontMetrics.Descent(family),
                            StandardFontMetrics.LineHeight(family), family, bold, italic, null);
                    }
                }
            }

            return fonts;
        }
    }

    /// <summary>A paragraph's characters as they are laid out: shown text, style, font and advance (points) per UTF-16 unit.</summary>
    private sealed class MeasuredParagraph
    {
        public MeasuredParagraph(PdfParagraph paragraph)
        {
            Paragraph = paragraph;
            var source = new System.Text.StringBuilder();
            var styleList = new List<PdfTextStyle>();
            foreach (var run in paragraph.Runs ?? [])
            {
                if (run?.Text is not { Length: > 0 } text)
                {
                    continue;
                }

                var style = run.Style ?? PdfTextStyle.Default;
                source.Append(text);
                for (var i = 0; i < text.Length; i++)
                {
                    styleList.Add(style);
                }
            }

            var length = source.Length;
            Styles = [.. styleList];
            Fonts = new LayoutFont[length];
            Advances = new double[length];
            var shown = new char[length];
            InsidePair = new bool[length];
            for (var i = 0; i < length; i++)
            {
                var c = source[i];
                var style = Styles[i];
                var size = EffectiveSize(style);
                if (char.IsHighSurrogate(c) && i + 1 < length && char.IsLowSurrogate(source[i + 1]))
                {
                    InsidePair[i + 1] = true;
                    var codePoint = char.ConvertToUtf32(c, source[i + 1]);
                    if (FallbackFonts.Find(codePoint) is { } pairFont)
                    {
                        var font = LayoutFont.ForFallback(pairFont);
                        shown[i] = c;
                        shown[i + 1] = source[i + 1];
                        Fonts[i] = Fonts[i + 1] = font;
                        Advances[i] = font.WidthEm(codePoint) * size;
                        Advances[i + 1] = 0;
                        i++;
                        continue;
                    }
                }

                if (c == '\t' || char.IsControl(c))
                {
                    c = ' ';
                }
                else if (char.IsSurrogate(c))
                {
                    c = '?';
                }

                if (StandardFontMetrics.CanEncode(c))
                {
                    SetStandard(i, c, style, size);
                    continue;
                }

                if (FallbackFonts.Find(c) is { } fallback)
                {
                    var font = LayoutFont.ForFallback(fallback);
                    shown[i] = c;
                    Fonts[i] = font;
                    Advances[i] = font.WidthEm(c) * size;
                    continue;
                }

                SetStandard(i, '?', style, size);
            }

            Text = new string(shown);

            void SetStandard(int index, char character, PdfTextStyle style, double size)
            {
                var font = LayoutFont.Standard(style);
                shown[index] = character;
                Fonts[index] = font;
                Advances[index] = font.WidthEm(character) * size;
            }
        }

        public PdfParagraph Paragraph { get; }

        /// <summary>The text as written (tabs and control characters as spaces, unsupported characters as '?'); as long as the paragraph's text.</summary>
        public string Text { get; }

        public PdfTextStyle[] Styles { get; }

        /// <summary>True for the second half of a surrogate pair of the paragraph's text: no position, no line break before it.</summary>
        public bool[] InsidePair { get; }

        public LayoutFont[] Fonts { get; }

        public double[] Advances { get; }

        public double Sum(int start, int end)
        {
            var sum = 0.0;
            for (var i = start; i < end; i++)
            {
                sum += Advances[i];
            }

            return sum;
        }
    }

    // Line information for caret and hit testing ----------------------------------------

    private sealed class LineInfo(PdfTextLine line, double[] xs, bool isLastOfParagraph, MeasuredParagraph paragraph)
    {
        public PdfTextLine Line { get; } = line;

        public bool IsLastOfParagraph { get; } = isLastOfParagraph;

        /// <summary>The x of every offset of the line (Start … End).</summary>
        public double XAt(int offset) => xs[Math.Clamp(offset - Line.Start, 0, xs.Length - 1)];

        public int NearestOffset(double x, bool includeSoftEnd)
        {
            var last = Line.End;
            if (!includeSoftEnd && !IsLastOfParagraph && Line.End > Line.Start)
            {
                last = Line.End - 1;
            }

            var best = Line.Start;
            var bestDistance = double.MaxValue;
            for (var offset = Line.Start; offset <= last; offset++)
            {
                if (offset < paragraph.InsidePair.Length && paragraph.InsidePair[offset])
                {
                    continue;
                }

                var distance = Math.Abs(XAt(offset) - x);
                if (distance < bestDistance)
                {
                    best = offset;
                    bestDistance = distance;
                }
            }

            return best;
        }

        public (double Ascent, double Descent) CaretMetrics(int offset)
        {
            var length = paragraph.Text.Length;
            if (length == 0)
            {
                var style = paragraph.Paragraph.Style ?? PdfTextStyle.Default;
                var font = LayoutFont.Standard(style);
                var size = EffectiveSize(style);
                return (font.Ascent * size, font.Descent * size);
            }

            var index = Math.Clamp(offset > 0 ? offset - 1 : 0, 0, length - 1);
            var charSize = EffectiveSize(paragraph.Styles[index]);
            var charFont = paragraph.Fonts[index];
            return (charFont.Ascent * charSize, charFont.Descent * charSize);
        }
    }

    // The builder --------------------------------------------------------------------------

    private sealed class Builder(PdfTextFrame frame, double width)
    {
        private readonly List<LineInfo> _lines = [];
        private readonly List<PdfTextUnderline> _underlines = [];

        public PdfTextFrameLayout Build()
        {
            var paragraphs = frame.Paragraphs is { Count: > 0 } list ? list : [new PdfParagraph()];
            var padding = NonNegative(frame.Padding);
            var firstLines = new int[paragraphs.Count];
            var lengths = new int[paragraphs.Count];
            var y = padding;
            var number = 0;
            for (var index = 0; index < paragraphs.Count; index++)
            {
                var paragraph = paragraphs[index] ?? new PdfParagraph();
                if (index > 0)
                {
                    y += NonNegative((paragraphs[index - 1] ?? new PdfParagraph()).SpaceAfter) + NonNegative(paragraph.SpaceBefore);
                }

                number = paragraph.List == PdfListStyle.Numbered ? number + 1 : 0;
                firstLines[index] = _lines.Count;
                var measured = new MeasuredParagraph(paragraph);
                lengths[index] = measured.Text.Length;
                y = LayoutParagraph(index, measured, number, padding, y);
            }

            return new PdfTextFrameLayout(frame, width, [.. _lines], firstLines, lengths, y + padding, _underlines);
        }

        private double LayoutParagraph(int index, MeasuredParagraph measured, int number, double padding, double y)
        {
            var paragraph = measured.Paragraph;
            var style = paragraph.Style ?? PdfTextStyle.Default;
            var styleSize = EffectiveSize(style);
            var lineSpacing = double.IsNaN(paragraph.LineSpacing) ? 1 : Math.Clamp(paragraph.LineSpacing, 0.25, 10);
            var left = padding + NonNegative(paragraph.Indent);
            PdfTextSegment? marker = null;
            var textLeft = left;
            if (paragraph.List != PdfListStyle.None)
            {
                var markerText = paragraph.List == PdfListStyle.Bullet ? "•" : number.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".";
                var markerFont = LayoutFont.Standard(style);
                var xs = new List<double> { left };
                foreach (var c in markerText)
                {
                    xs.Add(xs[^1] + markerFont.WidthEm(c) * styleSize);
                }

                marker = new PdfTextSegment { Start = -1, Text = markerText, Style = style, CharX = xs, FontName = markerFont.Name };
                textLeft = left + Math.Max(ListIndentEm * styleSize, xs[^1] - left + ListGapEm * styleSize);
            }

            var available = Math.Max(0, width - padding - textLeft);
            var ranges = BreakLines(measured, available);
            for (var k = 0; k < ranges.Count; k++)
            {
                var (start, end) = ranges[k];
                var isLast = k == ranges.Count - 1;
                var line = BuildLine(index, measured, start, end, isLast, k == 0 ? marker : null, textLeft, available, lineSpacing, styleSize, y);
                y += line.Line.Height;
            }

            return y;
        }

        private LineInfo BuildLine(int paragraphIndex, MeasuredParagraph measured, int start, int end, bool isLast, PdfTextSegment? marker, double textLeft,
            double available, double lineSpacing, double styleSize, double top)
        {
            var paragraph = measured.Paragraph;
            var text = measured.Text;
            var lastVisible = end - 1;
            while (lastVisible >= start && text[lastVisible] == ' ')
            {
                lastVisible--;
            }

            var visibleEnd = lastVisible + 1;
            var contentWidth = measured.Sum(start, visibleEnd);
            var free = available - contentWidth;
            var offset = paragraph.Align switch
            {
                PdfTextAlign.Center when end > start => Math.Max(0, free / 2),
                PdfTextAlign.Right when end > start => Math.Max(0, free),
                PdfTextAlign.Center => available / 2,
                PdfTextAlign.Right => available,
                _ => 0,
            };
            var extra = 0.0;
            if (paragraph.Align == PdfTextAlign.Justify && !isLast && free > Epsilon)
            {
                var spaces = 0;
                for (var i = start; i < lastVisible; i++)
                {
                    spaces += text[i] == ' ' ? 1 : 0;
                }

                extra = spaces > 0 ? free / spaces : 0;
            }

            // Characters, segments (same style and font) and the x of every offset.
            var xs = new double[end - start + 1];
            var segments = new List<PdfTextSegment>();
            if (marker is not null)
            {
                segments.Add(marker);
            }

            var x = textLeft + offset;
            var segmentStart = start;
            var charX = new List<double>();
            for (var i = start; i < end; i++)
            {
                if (i > segmentStart && (!Equals(measured.Styles[i], measured.Styles[segmentStart]) || measured.Fonts[i] != measured.Fonts[segmentStart]))
                {
                    charX.Add(x);
                    segments.Add(CreateSegment(measured, segmentStart, i, charX));
                    segmentStart = i;
                    charX = [];
                }

                xs[i - start] = x;
                charX.Add(x);
                x += measured.Advances[i] + (extra > 0 && text[i] == ' ' && i < lastVisible ? extra : 0);
            }

            xs[end - start] = x;
            if (end > segmentStart)
            {
                charX.Add(x);
                segments.Add(CreateSegment(measured, segmentStart, end, charX));
            }

            // Vertical metrics.
            var natural = 0.0;
            var ascentPart = 0.0;
            void Include(LayoutFont font, double size)
            {
                natural = Math.Max(natural, font.LineHeight * size);
                ascentPart = Math.Max(ascentPart, font.Top * size);
            }

            for (var i = start; i < end; i++)
            {
                Include(measured.Fonts[i], EffectiveSize(measured.Styles[i]));
            }

            if (end == start || marker is not null)
            {
                Include(LayoutFont.Standard(paragraph.Style ?? PdfTextStyle.Default), styleSize);
            }

            var line = new PdfTextLine
            {
                Paragraph = paragraphIndex,
                Start = start,
                End = end,
                Top = top,
                Height = natural * lineSpacing,
                Baseline = top + ascentPart,
                Segments = segments,
            };
            AddUnderlines(line, visibleEnd);
            var info = new LineInfo(line, xs, isLast, measured);
            _lines.Add(info);
            return info;
        }

        private void AddUnderlines(PdfTextLine line, int visibleEnd)
        {
            foreach (var segment in line.Segments)
            {
                if (segment.Start < 0 || !segment.Style.Underline)
                {
                    continue;
                }

                var count = Math.Min(segment.Text.Length, visibleEnd - segment.Start);
                if (count <= 0)
                {
                    continue;
                }

                var size = EffectiveSize(segment.Style);
                var thickness = Math.Max(MinUnderlineThickness, UnderlineThicknessEm * size);
                var left = segment.CharX[0];
                var right = segment.CharX[count];
                if (right - left > Epsilon)
                {
                    var rect = new PdfRect(left, line.Baseline + UnderlineOffsetEm * size - thickness / 2, right - left, thickness);
                    _underlines.Add(new PdfTextUnderline(rect, segment.Style.Color));
                }
            }
        }

        private static PdfTextSegment CreateSegment(MeasuredParagraph measured, int start, int end, List<double> charX)
        {
            var font = measured.Fonts[start];
            return new PdfTextSegment
            {
                Start = start,
                Text = measured.Text[start..end],
                Style = measured.Styles[start],
                CharX = charX,
                FontName = font.Name,
                IsEmbeddedFont = font.IsEmbedded,
                FontFile = font.File,
            };
        }

        /// <summary>Greedy line breaking; returns [start, end) of every line (an empty paragraph has one empty line).</summary>
        private static List<(int Start, int End)> BreakLines(MeasuredParagraph measured, double available)
        {
            var text = measured.Text;
            var length = text.Length;
            var lines = new List<(int, int)>();
            var lineStart = 0;
            var lineWidth = 0.0;
            var i = 0;
            while (i < length)
            {
                // The next word: visible characters up to a break opportunity, then its spaces.
                var coreEnd = i;
                while (coreEnd < length && text[coreEnd] != ' ')
                {
                    coreEnd++;
                    if (IsBreakAfterHyphen(text, coreEnd - 1))
                    {
                        break;
                    }
                }

                var wordEnd = coreEnd;
                while (wordEnd < length && text[wordEnd] == ' ')
                {
                    wordEnd++;
                }

                var core = measured.Sum(i, coreEnd);
                var spaces = measured.Sum(coreEnd, wordEnd);
                if (i > lineStart && lineWidth + core > available + Epsilon)
                {
                    lines.Add((lineStart, i));
                    lineStart = i;
                    lineWidth = 0;
                }

                if (i == lineStart && core > available + Epsilon)
                {
                    // A word longer than the line: break it between characters.
                    var pieceStart = i;
                    var pieceWidth = 0.0;
                    for (var k = i; k < coreEnd; k++)
                    {
                        var advance = measured.Advances[k];
                        var insidePair = measured.InsidePair[k];
                        if (k > pieceStart && !insidePair && pieceWidth + advance > available + Epsilon)
                        {
                            lines.Add((pieceStart, k));
                            pieceStart = k;
                            pieceWidth = 0;
                        }

                        pieceWidth += advance;
                    }

                    lineStart = pieceStart;
                    lineWidth = pieceWidth + spaces;
                }
                else
                {
                    lineWidth += core + spaces;
                }

                i = wordEnd;
            }

            lines.Add((lineStart, length));
            return lines;
        }

        private static bool IsBreakAfterHyphen(string text, int index)
        {
            return text[index] == '-' && index > 0 && index + 1 < text.Length && char.IsLetterOrDigit(text[index - 1]) && char.IsLetterOrDigit(text[index + 1]);
        }

        private static double NonNegative(double value) => double.IsNaN(value) || value < 0 ? 0 : value;
    }
}
