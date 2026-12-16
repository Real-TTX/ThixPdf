using System.Globalization;

namespace ThixPdf.Core.Models;

/// <summary>
/// A colour of the document's content (ink, stamp, highlight, shape) as data: "#RRGGBB" and its channels. These are the colours a person
/// puts INTO a PDF – the chrome of the windows takes its colours from MatDesktop only (DESK-02).
/// </summary>
public readonly record struct ColorValue(byte R, byte G, byte B, byte A = 255)
{
    /// <summary>"#1F3A93" (or "#801F3A93" with alpha first); anything else is black.</summary>
    public static ColorValue Parse(string? text)
    {
        if (text is null || text.Length is not (7 or 9) || text[0] != '#' || !uint.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
        {
            return new ColorValue(0, 0, 0);
        }

        return text.Length == 7
            ? new ColorValue((byte)(value >> 16), (byte)(value >> 8), (byte)value)
            : new ColorValue((byte)(value >> 16), (byte)(value >> 8), (byte)value, (byte)(value >> 24));
    }

    /// <summary>"#RRGGBB" (alpha left out).</summary>
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";

    public ColorValue WithAlpha(byte alpha) => this with { A = alpha };
}

/// <summary>The colours the tools of Kommentieren offer (like the markers on a desk), in the order of the ribbon.</summary>
public static class MarkupPalette
{
    public static IReadOnlyList<(string Name, string Color)> Highlight =>
    [
        (T("Gelb", "Yellow"), "#FFE14D"),
        (T("Grün", "Green"), "#7CE38B"),
        (T("Blau", "Blue"), "#7CC7FF"),
        (T("Rosa", "Pink"), "#FF8FC7"),
        ("Orange", "#FFB35C"),
    ];

    public static IReadOnlyList<(string Name, string Color)> Ink =>
    [
        (T("Rot", "Red"), "#D7263D"),
        (T("Blau", "Blue"), "#1F4FA8"),
        (T("Grün", "Green"), "#1E7B34"),
        (T("Schwarz", "Black"), "#151515"),
        ("Orange", "#E8710A"),
    ];

    /// <summary>The colour of new text (text frames, header and footer): the black of the ink palette.</summary>
    public const string Text = "#151515";

    /// <summary>The colour of a new note (sticky note yellow).</summary>
    public const string Note = "#FFD33D";

    /// <summary>The paper under a page while it is drawn.</summary>
    public const string Paper = "#FFFFFF";

    /// <summary>The cover of "Schwärzen".</summary>
    public const string Redaction = "#000000";

    /// <summary>The tint of form fields while filling (Acrobat-like light blue).</summary>
    public const string FieldHighlight = "#CCE0FF";
}
