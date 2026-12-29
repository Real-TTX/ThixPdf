using SkiaSharp;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// A font that text objects of one document can use, with the metrics needed for layout.
/// Font choice: text that WinAnsiEncoding can represent (all of German incl. äöüß€–„“) uses the standard
/// Helvetica font (not embedded, tiny files). Other text embeds a TrueType font of the system as CID font
/// (subset on save). If no suitable system font exists, Helvetica is used and unsupported characters become '?'.
/// </summary>
internal sealed class TextFont
{
    private readonly SKPaint? _measurePaint;

    private TextFont(nint handle, bool isStandard, SKPaint? measurePaint, double ascent, double descent, double lineHeight)
    {
        Handle = handle;
        IsStandard = isStandard;
        _measurePaint = measurePaint;
        Ascent = ascent;
        Descent = descent;
        LineHeight = lineHeight;
    }

    /// <summary>The FPDF_FONT handle (owned by the cache).</summary>
    public nint Handle { get; }

    public bool IsStandard { get; }

    /// <summary>Ascent in em.</summary>
    public double Ascent { get; }

    /// <summary>Descent in em (positive).</summary>
    public double Descent { get; }

    /// <summary>Distance between baselines in em.</summary>
    public double LineHeight { get; }

    public static TextFont Standard(nint handle) => new(handle, true, null, HelveticaMetrics.Ascent, HelveticaMetrics.Descent, HelveticaMetrics.LineHeight);

    public static TextFont TrueType(nint handle, SKTypeface typeface)
    {
        var paint = new SKPaint { Typeface = typeface, TextSize = 1000, TextEncoding = SKTextEncoding.Utf16 };
        var metrics = paint.FontMetrics;
        var ascent = Math.Abs(metrics.Ascent) / 1000.0;
        var descent = Math.Abs(metrics.Descent) / 1000.0;
        var lineHeight = Math.Max(1.15, ascent + descent + Math.Max(0, metrics.Leading) / 1000.0);
        return new TextFont(handle, false, paint, ascent, descent, lineHeight);
    }

    /// <summary>Width of a string in em.</summary>
    public double MeasureEm(string text)
    {
        if (_measurePaint is null)
        {
            return HelveticaMetrics.MeasureEm(text);
        }

        return _measurePaint.MeasureText(text) / 1000.0;
    }

    /// <summary>Makes the text representable by this font.</summary>
    public string Prepare(string text)
    {
        return IsStandard ? HelveticaMetrics.Sanitize(text) : text.Replace('\t', ' ');
    }
}

/// <summary>Per-document font cache (fonts are created in the document once and reused).</summary>
internal sealed class TextFontCache
{
    private readonly Dictionary<string, TextFont> _fonts = new(StringComparer.Ordinal);

    /// <summary>Returns a font for <paramref name="text"/>. Must be called under the PDFium lock.</summary>
    public unsafe TextFont GetFont(nint document, string text)
    {
        if (HelveticaMetrics.CanEncode(text))
        {
            return GetStandardFont(document);
        }

        var path = SystemFonts.FindFontFile(text);
        if (path is null)
        {
            return GetStandardFont(document);
        }

        return GetEmbeddedFont(document, path) ?? GetStandardFont(document);
    }

    /// <summary>A TrueType font file of the system, embedded as CID font (subset on save); null if it cannot be loaded.</summary>
    public unsafe TextFont? GetEmbeddedFont(nint document, string path)
    {
        if (_fonts.TryGetValue(path, out var cached))
        {
            return cached;
        }

        byte[] data;
        try
        {
            data = File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        nint handle;
        fixed (byte* pointer = data)
        {
            handle = PdfiumNative.FPDFText_LoadFont(document, pointer, (uint)data.Length, PdfiumNative.FontTypeTrueType, 1);
        }

        var typeface = SystemFonts.GetTypeface(path);
        if (handle == 0 || typeface is null)
        {
            if (handle != 0)
            {
                PdfiumNative.FPDFFont_Close(handle);
            }

            return null;
        }

        var font = TextFont.TrueType(handle, typeface);
        _fonts[path] = font;
        return font;
    }

    /// <summary>A standard font by its PostScript name ("Helvetica-Bold", "Times-Italic" …), not embedded.</summary>
    public TextFont GetStandardFont(nint document, string name = "Helvetica")
    {
        var key = "standard:" + name;
        if (_fonts.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var handle = PdfiumNative.FPDFText_LoadStandardFont(document, name);
        if (handle == 0)
        {
            throw new PdfException(T("Die Schrift konnte nicht geladen werden.", "The font couldn’t be loaded."));
        }

        var font = TextFont.Standard(handle);
        _fonts[key] = font;
        return font;
    }

    /// <summary>Closes all font handles. Must be called under the lock before the document is closed.</summary>
    public void Clear()
    {
        foreach (var font in _fonts.Values)
        {
            PdfiumNative.FPDFFont_Close(font.Handle);
        }

        _fonts.Clear();
    }
}

/// <summary>Looks up TrueType fonts of the operating system (plain .ttf only; collections cannot be embedded).</summary>
internal static class SystemFonts
{
    private static readonly Lazy<IReadOnlyList<string>> Candidates = new(FindCandidates);
    private static readonly Dictionary<string, SKTypeface?> Typefaces = new(StringComparer.Ordinal);

    /// <summary>The candidate font files of this system that exist, in order of preference.</summary>
    public static IReadOnlyList<string> CandidateFiles => Candidates.Value;

    /// <summary>The first candidate font that has glyphs for every character of the text (else the best one).</summary>
    public static string? FindFontFile(string text)
    {
        var needed = text.Where(c => !char.IsControl(c) && !char.IsWhiteSpace(c)).Distinct().ToArray();
        string? best = null;
        var bestCovered = -1;
        foreach (var path in Candidates.Value)
        {
            var typeface = GetTypeface(path);
            if (typeface is null)
            {
                continue;
            }

            using var font = new SKFont(typeface);
            var covered = needed.Count(c => font.ContainsGlyph(c));
            if (covered == needed.Length)
            {
                return path;
            }

            if (covered > bestCovered)
            {
                best = path;
                bestCovered = covered;
            }
        }

        return best;
    }

    public static SKTypeface? GetTypeface(string path)
    {
        lock (Typefaces)
        {
            if (!Typefaces.TryGetValue(path, out var typeface))
            {
                typeface = SKTypeface.FromFile(path);
                Typefaces[path] = typeface;
            }

            return typeface;
        }
    }

    private static IReadOnlyList<string> FindCandidates()
    {
        var paths = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            if (string.IsNullOrEmpty(fonts))
            {
                fonts = Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? @"C:\Windows", "Fonts");
            }

            paths.AddRange(new[] { "arial.ttf", "segoeui.ttf", "tahoma.ttf", "calibri.ttf", "verdana.ttf" }.Select(name => Path.Combine(fonts, name)));
        }
        else if (OperatingSystem.IsMacOS())
        {
            paths.AddRange(
            [
                "/System/Library/Fonts/Supplemental/Arial.ttf",
                "/Library/Fonts/Arial.ttf",
                "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
                "/Library/Fonts/Arial Unicode.ttf",
                "/System/Library/Fonts/Supplemental/Verdana.ttf",
                "/System/Library/Fonts/Supplemental/Tahoma.ttf",
                "/System/Library/Fonts/Geneva.ttf",
            ]);
        }
        else
        {
            paths.AddRange(
            [
                "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                "/usr/share/fonts/dejavu/DejaVuSans.ttf",
                "/usr/share/fonts/TTF/DejaVuSans.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
                "/usr/share/fonts/liberation-sans/LiberationSans-Regular.ttf",
                "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf",
                "/usr/share/fonts/noto/NotoSans-Regular.ttf",
                "/usr/share/fonts/dejavu-sans-fonts/DejaVuSans.ttf",
                "/usr/share/fonts/liberation-sans-fonts/LiberationSans-Regular.ttf",
                "/usr/share/fonts/liberation/LiberationSans-Regular.ttf",
                "/usr/share/fonts/truetype/DejaVuSans.ttf",
                "/usr/share/fonts/truetype/LiberationSans-Regular.ttf",
            ]);
        }

        return paths.Where(File.Exists).ToList();
    }
}
