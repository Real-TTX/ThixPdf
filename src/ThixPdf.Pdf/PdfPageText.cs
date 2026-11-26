using System.Text;

namespace ThixPdf.Pdf;

/// <summary>
/// An immutable snapshot of the text of a page (no native resources; safe to use from any thread).
/// Character index i corresponds to <c>Text[i]</c>. PDFium adds generated spaces and line breaks ("\r\n") between
/// words and lines; they have empty boxes.
/// </summary>
public sealed class PdfPageText
{
    private readonly PdfRect[] _boxes;
    private readonly int[] _codePoints;
    private readonly bool[] _generated;

    internal PdfPageText(int pageIndex, int[] codePoints, PdfRect[] boxes, bool[] generated)
    {
        PageIndex = pageIndex;
        _codePoints = codePoints;
        _boxes = boxes;
        _generated = generated;
        var builder = new StringBuilder(codePoints.Length);
        foreach (var codePoint in codePoints)
        {
            builder.Append(ToDisplayChar(codePoint));
        }

        Text = builder.ToString();
    }

    public int PageIndex { get; }

    /// <summary>One UTF-16 char per character index (control characters become spaces, non-BMP characters U+FFFD).</summary>
    public string Text { get; }

    public int CharCount => _codePoints.Length;

    /// <summary>The box of a character (display space); empty for generated characters.</summary>
    public PdfRect CharBox(int index)
    {
        return index >= 0 && index < _boxes.Length ? _boxes[index] : PdfRect.Empty;
    }

    /// <summary>True for spaces / line breaks PDFium inserted (not present in the page content).</summary>
    public bool IsGenerated(int index) => index >= 0 && index < _generated.Length && _generated[index];

    /// <summary>
    /// The character at <paramref name="point"/> (display space). If no box contains the point, the nearest
    /// character within <paramref name="tolerance"/> points is returned; -1 if there is none.
    /// </summary>
    public int HitTest(PdfPoint point, double tolerance = 0)
    {
        var best = -1;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < _boxes.Length; i++)
        {
            var box = _boxes[i];
            if (box.IsEmpty)
            {
                continue;
            }

            if (box.Contains(point))
            {
                return i;
            }

            var dx = Math.Max(Math.Max(box.X - point.X, 0), point.X - box.Right);
            var dy = Math.Max(Math.Max(box.Y - point.Y, 0), point.Y - box.Bottom);
            var distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance <= tolerance && distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>
    /// Rectangles covering the characters [start, start + count): one per run of characters on the same line
    /// (use them to draw a selection or as quads for text markup).
    /// </summary>
    public IReadOnlyList<PdfRect> GetRects(int start, int count)
    {
        var (from, to) = Clamp(start, count);
        var rects = new List<PdfRect>();
        var current = PdfRect.Empty;
        for (var i = from; i < to; i++)
        {
            var box = _boxes[i];
            if (box.IsEmpty)
            {
                continue;
            }

            if (current.IsEmpty)
            {
                current = box;
                continue;
            }

            if (IsSameLine(current, box))
            {
                current = current.Union(box);
                continue;
            }

            rects.Add(current);
            current = box;
        }

        if (!current.IsEmpty)
        {
            rects.Add(current);
        }

        return rects;
    }

    /// <summary>
    /// The text of [start, start + count) for copying: ligatures (ﬁ, ﬂ …) are expanded, soft hyphens and NUL
    /// characters removed, non-breaking spaces become spaces and line breaks become <see cref="Environment.NewLine"/>.
    /// </summary>
    public string GetString(int start, int count)
    {
        var (from, to) = Clamp(start, count);
        var builder = new StringBuilder(to - from);
        for (var i = from; i < to; i++)
        {
            var codePoint = _codePoints[i];
            if (codePoint == '\r')
            {
                if (i + 1 < to && _codePoints[i + 1] == '\n')
                {
                    i++;
                }

                builder.Append(Environment.NewLine);
                continue;
            }

            if (codePoint == '\n')
            {
                builder.Append(Environment.NewLine);
                continue;
            }

            AppendNormalized(builder, codePoint);
        }

        return builder.ToString();
    }

    private static void AppendNormalized(StringBuilder builder, int codePoint)
    {
        switch (codePoint)
        {
            case 0:
            case 0xAD:
            case 0xFFFE:
            case 0xFFFF:
                return;
            case 0xA0:
            case '\t':
                builder.Append(' ');
                return;
            case 0xFB00:
                builder.Append("ff");
                return;
            case 0xFB01:
                builder.Append("fi");
                return;
            case 0xFB02:
                builder.Append("fl");
                return;
            case 0xFB03:
                builder.Append("ffi");
                return;
            case 0xFB04:
                builder.Append("ffl");
                return;
            case 0xFB05:
            case 0xFB06:
                builder.Append("st");
                return;
        }

        if (codePoint < 0x20)
        {
            builder.Append(' ');
            return;
        }

        if (codePoint > 0x10FFFF || codePoint is >= 0xD800 and <= 0xDFFF)
        {
            builder.Append('�');
            return;
        }

        builder.Append(char.ConvertFromUtf32(codePoint));
    }

    private static char ToDisplayChar(int codePoint)
    {
        if (codePoint is '\r' or '\n')
        {
            return (char)codePoint;
        }

        if (codePoint < 0x20)
        {
            return ' ';
        }

        return codePoint > 0xFFFF || codePoint is >= 0xD800 and <= 0xDFFF ? '�' : (char)codePoint;
    }

    private (int From, int To) Clamp(int start, int count)
    {
        var from = Math.Clamp(start, 0, _codePoints.Length);
        var to = (int)Math.Clamp((long)start + Math.Max(0, count), from, _codePoints.Length);
        return (from, to);
    }

    private static bool IsSameLine(PdfRect a, PdfRect b)
    {
        var overlap = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
        var smaller = Math.Min(a.Height, b.Height);
        if (smaller <= 0 || overlap < smaller * 0.5)
        {
            return false;
        }

        // A jump back to the left or a wide gap (e.g. the next column with the same baseline) starts a new rect.
        var height = Math.Max(a.Height, b.Height);
        return b.X >= a.X - height && b.X - a.Right <= height * 3;
    }
}
