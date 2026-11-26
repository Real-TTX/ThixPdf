using System.Globalization;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// Finds the first fill or stroke colour operator in an appearance stream (used to report the colour of
/// annotations whose /C cannot be read through PDFium because they have an appearance stream).
/// </summary>
internal static class AppearanceColorParser
{
    public static PdfColor? FindColor(string content, bool preferFill)
    {
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        PdfColor? fill = null;
        PdfColor? stroke = null;
        var operands = new List<double>();
        foreach (var token in content.Split([' ', '\r', '\n', '\t', '\f', '\0'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                operands.Add(number);
                continue;
            }

            var color = token switch
            {
                "rg" or "RG" when operands.Count >= 3 => FromRgb(operands[^3], operands[^2], operands[^1]),
                "g" or "G" when operands.Count >= 1 => FromRgb(operands[^1], operands[^1], operands[^1]),
                "k" or "K" when operands.Count >= 4 => FromCmyk(operands[^4], operands[^3], operands[^2], operands[^1]),
                "sc" or "SC" or "scn" or "SCN" when operands.Count == 3 => FromRgb(operands[0], operands[1], operands[2]),
                _ => (PdfColor?)null,
            };

            if (color is not null)
            {
                if (token is "rg" or "g" or "k" or "sc" or "scn")
                {
                    fill ??= color;
                }
                else
                {
                    stroke ??= color;
                }
            }

            operands.Clear();
            if (preferFill ? fill is not null : stroke is not null)
            {
                break;
            }
        }

        return preferFill ? fill ?? stroke : stroke ?? fill;
    }

    private static PdfColor FromRgb(double r, double g, double b)
    {
        return new PdfColor(ToByte(r), ToByte(g), ToByte(b));
    }

    private static PdfColor FromCmyk(double c, double m, double y, double k)
    {
        return FromRgb((1 - c) * (1 - k), (1 - m) * (1 - k), (1 - y) * (1 - k));
    }

    private static byte ToByte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
}
