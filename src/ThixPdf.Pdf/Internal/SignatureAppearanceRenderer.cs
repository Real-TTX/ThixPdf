using System.Runtime.InteropServices;
using SkiaSharp;

namespace ThixPdf.Pdf.Internal;

/// <summary>Renders the visible part of a digital signature (image and/or text) into a PNG with SkiaSharp.</summary>
internal static class SignatureAppearanceRenderer
{
    private const float PixelsPerPoint = 3;

    /// <summary>
    /// Renders an appearance of <paramref name="width"/> × <paramref name="height"/> points (as the reader sees it),
    /// turned counter-clockwise by <paramref name="quarterTurns"/> so that it reads upright on a rotated page.
    /// </summary>
    public static byte[] Render(double width, double height, PdfImage? image, string text, int quarterTurns)
    {
        var pixelWidth = Math.Max(1, (int)Math.Ceiling(width * PixelsPerPoint));
        var pixelHeight = Math.Max(1, (int)Math.Ceiling(height * PixelsPerPoint));
        using var upright = SKSurface.Create(new SKImageInfo(pixelWidth, pixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul))
            ?? throw new PdfException(T("Die Darstellung der Signatur konnte nicht erstellt werden.", "The appearance of the signature couldn’t be created."));
        var canvas = upright.Canvas;
        canvas.Clear(SKColors.Transparent);
        var hasText = !string.IsNullOrWhiteSpace(text);
        var padding = 2 * PixelsPerPoint;
        if (image is not null)
        {
            var area = hasText ? new SKRect(0, 0, pixelWidth * 0.4f, pixelHeight) : new SKRect(0, 0, pixelWidth, pixelHeight);
            DrawImage(canvas, image, area);
        }

        if (hasText)
        {
            var left = image is null ? padding : pixelWidth * 0.42f;
            DrawText(canvas, text, new SKRect(left, padding, pixelWidth - padding, pixelHeight - padding));
        }

        canvas.Flush();
        using var snapshot = upright.Snapshot();
        using var rotated = Rotate(snapshot, ((quarterTurns % 4) + 4) % 4);
        using var data = rotated.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new PdfException(T("Die Darstellung der Signatur konnte nicht erstellt werden.", "The appearance of the signature couldn’t be created."));
        return data.ToArray();
    }

    private static void DrawImage(SKCanvas canvas, PdfImage image, SKRect area)
    {
        var decoded = image.Decode();
        var info = new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        Marshal.Copy(decoded.Pixels, 0, bitmap.GetPixels(), decoded.Pixels.Length);
        var scale = Math.Min(area.Width / decoded.Width, area.Height / decoded.Height);
        var width = decoded.Width * scale;
        var height = decoded.Height * scale;
        var target = SKRect.Create(area.MidX - width / 2, area.MidY - height / 2, width, height);
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
        canvas.DrawBitmap(bitmap, target, paint);
    }

    private static void DrawText(SKCanvas canvas, string text, SKRect area)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        using var typeface = TextTypeface();
        using var paint = new SKPaint { Typeface = typeface, TextSize = 100, Color = new SKColor(0x10, 0x10, 0x10), IsAntialias = true };
        var widest = lines.Max(line => paint.MeasureText(line));
        var sizeByHeight = area.Height / (lines.Length * 1.25f);
        var sizeByWidth = widest > 0 ? area.Width / widest * 100 : sizeByHeight;
        paint.TextSize = Math.Max(1, Math.Min(sizeByHeight, sizeByWidth));
        var lineHeight = paint.TextSize * 1.25f;
        var top = area.MidY - lines.Length * lineHeight / 2;
        for (var i = 0; i < lines.Length; i++)
        {
            canvas.DrawText(lines[i], area.Left, top + i * lineHeight + paint.TextSize, paint);
        }
    }

    /// <summary>Arial, on Linux its twin or the font that can draw a letter (SkiaSharp's default font may have none there).</summary>
    private static SKTypeface TextTypeface()
    {
        var fonts = SKFontManager.Default;
        return Usable(fonts.MatchFamily("Arial")) ?? Usable(fonts.MatchFamily("Liberation Sans")) ?? fonts.MatchCharacter('a') ?? SKTypeface.Default;

        static SKTypeface? Usable(SKTypeface? typeface) => typeface is { GlyphCount: > 0 } ? typeface : null;
    }

    private static SKImage Rotate(SKImage source, int quarterTurns)
    {
        var width = source.Width;
        var height = source.Height;
        var odd = quarterTurns % 2 == 1;
        var info = new SKImageInfo(odd ? height : width, odd ? width : height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info) ?? throw new PdfException(T("Die Darstellung der Signatur konnte nicht erstellt werden.", "The appearance of the signature couldn’t be created."));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        var matrix = quarterTurns switch
        {
            1 => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
            2 => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
            3 => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
            _ => SKMatrix.Identity,
        };
        canvas.SetMatrix(matrix);
        canvas.DrawImage(source, 0, 0);
        canvas.Flush();
        return surface.Snapshot();
    }
}
