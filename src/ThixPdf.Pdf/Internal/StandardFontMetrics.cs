namespace ThixPdf.Pdf.Internal;

/// <summary>
/// Metrics of the standard fonts (Helvetica, Times, Courier with bold and italic) for the characters of WinAnsiEncoding: the advance widths
/// every PDF reader uses for these fonts (generated table, see <c>StandardFontMetrics.Widths.cs</c>) and vertical metrics for line spacing.
/// The vertical metrics are those of the screen twins (Arial, Times New Roman, Courier New), so that a line is as high as in a word processor.
/// </summary>
internal static partial class StandardFontMetrics
{
    /// <summary>Width of every Courier glyph in 1/1000 em.</summary>
    private const int CourierWidth = 600;

    /// <summary>The PostScript name of the standard font (the name PDFium loads and readers know).</summary>
    public static string FontName(PdfFontFamily family, bool bold, bool italic)
    {
        return family switch
        {
            PdfFontFamily.Serif => (bold, italic) switch
            {
                (true, true) => "Times-BoldItalic",
                (true, false) => "Times-Bold",
                (false, true) => "Times-Italic",
                _ => "Times-Roman",
            },
            PdfFontFamily.Mono => (bold, italic) switch
            {
                (true, true) => "Courier-BoldOblique",
                (true, false) => "Courier-Bold",
                (false, true) => "Courier-Oblique",
                _ => "Courier",
            },
            _ => (bold, italic) switch
            {
                (true, true) => "Helvetica-BoldOblique",
                (true, false) => "Helvetica-Bold",
                (false, true) => "Helvetica-Oblique",
                _ => "Helvetica",
            },
        };
    }

    /// <summary>The font name of a text style.</summary>
    public static string FontName(PdfTextStyle style) => FontName(style.Family, style.Bold, style.Italic);

    /// <summary>True if the character exists in WinAnsiEncoding (and therefore in every standard font).</summary>
    public static bool CanEncode(char c) => HelveticaMetrics.CanEncode(c);

    /// <summary>Advance width of a character in em (the character must be encodable; others are measured as '?').</summary>
    public static double WidthEm(PdfFontFamily family, bool bold, bool italic, char c)
    {
        if (family == PdfFontFamily.Mono)
        {
            return CourierWidth / 1000.0;
        }

        var code = CanEncode(c) ? HelveticaMetrics.ToWinAnsi(c) : (byte)'?';
        if (code < 32)
        {
            code = (byte)'?';
        }

        var table = family == PdfFontFamily.Serif
            ? (bold, italic) switch
            {
                (true, true) => TimesBoldItalicWidths,
                (true, false) => TimesBoldWidths,
                (false, true) => TimesItalicWidths,
                _ => TimesRomanWidths,
            }
            : bold ? HelveticaBoldWidths : HelveticaWidths;
        return table[code - 32] / 1000.0;
    }

    /// <summary>Ascent above the baseline in em.</summary>
    public static double Ascent(PdfFontFamily family) => family switch
    {
        PdfFontFamily.Serif => 1825 / 2048.0,
        PdfFontFamily.Mono => 1705 / 2048.0,
        _ => 1854 / 2048.0,
    };

    /// <summary>Descent below the baseline in em (positive).</summary>
    public static double Descent(PdfFontFamily family) => family switch
    {
        PdfFontFamily.Serif => 443 / 2048.0,
        PdfFontFamily.Mono => 615 / 2048.0,
        _ => 434 / 2048.0,
    };

    /// <summary>Single line spacing (ascent + descent + line gap) in em: 1.15 for Sans and Serif, 1.13 for Mono.</summary>
    public static double LineHeight(PdfFontFamily family) => family switch
    {
        PdfFontFamily.Serif => (1825 + 443 + 87) / 2048.0,
        PdfFontFamily.Mono => (1705 + 615) / 2048.0,
        _ => (1854 + 434 + 67) / 2048.0,
    };
}
