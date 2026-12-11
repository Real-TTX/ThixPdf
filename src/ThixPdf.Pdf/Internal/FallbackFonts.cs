using System.Collections.Concurrent;
using SkiaSharp;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// A system TrueType font for characters the standard fonts lack (Greek, Cyrillic, Polish …), measured like PDFium writes it: advance widths
/// in whole 1/1000 em (the /W entries PDFium creates when it embeds the font), no hinting, no kerning. Thread-safe.
/// </summary>
internal sealed class FallbackFont
{
    private readonly SKTypeface _typeface;
    private readonly SKFont _font;
    private readonly int _unitsPerEm;
    private readonly ConcurrentDictionary<int, double> _advances = new();

    private FallbackFont(string path, SKTypeface typeface)
    {
        Path = path;
        _typeface = typeface;
        _unitsPerEm = Math.Max(16, typeface.UnitsPerEm);
        _font = new SKFont(typeface, _unitsPerEm) { Hinting = SKFontHinting.None, LinearMetrics = true, Subpixel = true };
        var metrics = _font.Metrics;
        Ascent = Math.Abs(metrics.Ascent) / _unitsPerEm;
        Descent = Math.Abs(metrics.Descent) / _unitsPerEm;
        LineHeight = Ascent + Descent + Math.Max(0, metrics.Leading) / _unitsPerEm;
        FamilyName = string.IsNullOrWhiteSpace(typeface.FamilyName) ? System.IO.Path.GetFileNameWithoutExtension(path) : typeface.FamilyName;
    }

    /// <summary>The font file (embedded by PDFium when the text is written).</summary>
    public string Path { get; }

    /// <summary>The family name the screen draws the text with ("Arial", "Segoe UI" …).</summary>
    public string FamilyName { get; }

    public double Ascent { get; }

    public double Descent { get; }

    public double LineHeight { get; }

    public static FallbackFont? Create(string path)
    {
        var typeface = SystemFonts.GetTypeface(path);
        return typeface is null ? null : new FallbackFont(path, typeface);
    }

    /// <summary>True if the font has a glyph for the code point.</summary>
    public bool Covers(int codePoint)
    {
        lock (_font)
        {
            return _font.ContainsGlyph(codePoint);
        }
    }

    /// <summary>The advance width of a code point in em.</summary>
    public double AdvanceEm(int codePoint)
    {
        return _advances.GetOrAdd(codePoint, Measure);
    }

    private double Measure(int codePoint)
    {
        lock (_font)
        {
            var glyph = _font.GetGlyph(codePoint);
            if (glyph == 0)
            {
                return 0;
            }

            Span<float> widths = stackalloc float[1];
            _font.GetGlyphWidths([glyph], widths, Span<SKRect>.Empty, null);
            var units = widths[0];

            // PDFium writes the width as integer 1/1000 em (advance * 1000 / unitsPerEm, truncated).
            return Math.Floor(units * 1000.0 / _unitsPerEm + 1e-6) / 1000.0;
        }
    }

    public override string ToString() => $"{FamilyName} ({_typeface.FamilyName})";
}

/// <summary>Finds and caches fallback fonts for text the standard fonts cannot show. Thread-safe.</summary>
internal static class FallbackFonts
{
    private static readonly ConcurrentDictionary<string, FallbackFont?> ByPath = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<int, FallbackFont?> ByCodePoint = new();

    /// <summary>The first system font (in the order of <see cref="SystemFonts"/>) that has a glyph for the code point, or null if none has.</summary>
    public static FallbackFont? Find(int codePoint)
    {
        return ByCodePoint.GetOrAdd(codePoint, static key =>
        {
            foreach (var path in SystemFonts.CandidateFiles)
            {
                if (ByPath.GetOrAdd(path, FallbackFont.Create) is { } font && font.Covers(key))
                {
                    return font;
                }
            }

            return null;
        });
    }
}
