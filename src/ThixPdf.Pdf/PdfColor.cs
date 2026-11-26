using System.Globalization;

namespace ThixPdf.Pdf;

/// <summary>An sRGB colour with alpha (0 = transparent, 255 = opaque).</summary>
public readonly record struct PdfColor(byte R, byte G, byte B, byte A = 255)
{
    public static PdfColor Black => new(0, 0, 0);

    public static PdfColor White => new(255, 255, 255);

    public static PdfColor Red => new(255, 0, 0);

    public static PdfColor Green => new(0, 128, 0);

    public static PdfColor Blue => new(0, 0, 255);

    public static PdfColor Yellow => new(255, 255, 0);

    public static PdfColor Transparent => new(0, 0, 0, 0);

    public PdfColor WithAlpha(byte alpha) => this with { A = alpha };

    /// <summary>"#RRGGBBAA".</summary>
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}{A:X2}";

    /// <summary>Parses "#RRGGBB" or "#RRGGBBAA"; returns null for anything else.</summary>
    public static PdfColor? TryParseHex(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var hex = text.Trim().TrimStart('#');
        if (hex.Length != 6 && hex.Length != 8)
        {
            return null;
        }

        if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        if (hex.Length == 6)
        {
            return new PdfColor((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        }

        return new PdfColor((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    public override string ToString() => ToHex();
}
