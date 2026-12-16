using System.Runtime.InteropServices;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

public sealed unsafe partial class PdfFile
{
    private const long MaxBitmapBytes = int.MaxValue - 1024;

    /// <summary>Renders a whole page. The bitmap has round(width * scale) × round(height * scale) pixels.</summary>
    public PdfBitmap Render(int pageIndex, double scale, PdfRenderOptions? options = null)
    {
        using var scope = Enter();
        var (fullWidth, fullHeight) = GetPixelSize(pageIndex, scale);
        return RenderCore(pageIndex, fullWidth, fullHeight, new PdfPixelRect(0, 0, fullWidth, fullHeight), options ?? PdfRenderOptions.Default);
    }

    /// <summary>
    /// Renders a part of a page at <paramref name="scale"/>: <paramref name="clip"/> is given in pixels of the whole
    /// page rendered at that scale (for tiles at high zoom).
    /// </summary>
    public PdfBitmap Render(int pageIndex, double scale, PdfPixelRect clip, PdfRenderOptions? options = null)
    {
        using var scope = Enter();
        var (fullWidth, fullHeight) = GetPixelSize(pageIndex, scale);
        return RenderCore(pageIndex, fullWidth, fullHeight, clip, options ?? PdfRenderOptions.Default);
    }

    private (int Width, int Height) GetPixelSize(int pageIndex, double scale)
    {
        if (!(scale > 0) || double.IsInfinity(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be positive.");
        }

        var geometry = GetGeometry(pageIndex);
        var width = Math.Round(geometry.DisplayWidth * scale);
        var height = Math.Round(geometry.DisplayHeight * scale);
        if (width > int.MaxValue / 2 || height > int.MaxValue / 2)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale is too large.");
        }

        return ((int)Math.Max(1, width), (int)Math.Max(1, height));
    }

    private PdfBitmap RenderCore(int pageIndex, int fullWidth, int fullHeight, PdfPixelRect clip, PdfRenderOptions options)
    {
        if (clip.Width <= 0 || clip.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(clip), clip, "The clip must not be empty.");
        }

        var stride = (long)clip.Width * 4;
        if (stride * clip.Height > MaxBitmapBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(clip), clip, "The bitmap would be too large; render tiles instead.");
        }

        var page = GetPage(pageIndex);
        var pixels = new byte[stride * clip.Height];
        var flags = (options.Annotations ? PdfiumNative.RenderAnnotations : 0)
            | (options.Grayscale ? PdfiumNative.RenderGrayscale : 0)
            | (options.LcdText ? PdfiumNative.RenderLcdText : 0);
        var background = options.Background;
        fixed (byte* buffer = pixels)
        {
            var bitmap = PdfiumNative.FPDFBitmap_CreateEx(clip.Width, clip.Height, PdfiumNative.BitmapFormatBgra, buffer, (int)stride);
            if (bitmap == 0)
            {
                throw new PdfException(T("Für die Darstellung der Seite ist nicht genug Speicher vorhanden.", "There is not enough memory to display the page."));
            }

            try
            {
                var argb = ((uint)background.A << 24) | ((uint)background.R << 16) | ((uint)background.G << 8) | background.B;
                PdfiumNative.FPDFBitmap_FillRect(bitmap, 0, 0, clip.Width, clip.Height, new CULong(argb));
                PdfiumNative.FPDF_RenderPageBitmap(bitmap, page, -clip.X, -clip.Y, fullWidth, fullHeight, 0, flags);
                if (options.FormFields && _formHandle != 0)
                {
                    ApplyFormHighlight(options.FormFieldHighlight);
                    PdfiumNative.FPDF_FFLDraw(_formHandle, bitmap, page, -clip.X, -clip.Y, fullWidth, fullHeight, 0, flags);
                }
            }
            finally
            {
                PdfiumNative.FPDFBitmap_Destroy(bitmap);
            }
        }

        if (background.A != 255)
        {
            Premultiply(pixels);
        }

        return new PdfBitmap(clip.Width, clip.Height, (int)stride, pixels);
    }

    private void ApplyFormHighlight(PdfColor? highlight)
    {
        if (highlight is not { } color || color.A == 0)
        {
            PdfiumNative.FPDF_RemoveFormFieldHighlight(_formHandle);
            return;
        }

        // The header says 0xRRGGBB, but PDFium treats the value as a Windows COLORREF (0x00BBGGRR) - verified by test.
        var colorRef = ((uint)color.B << 16) | ((uint)color.G << 8) | color.R;
        PdfiumNative.FPDF_SetFormFieldHighlightColor(_formHandle, 0, new CULong(colorRef));
        PdfiumNative.FPDF_SetFormFieldHighlightAlpha(_formHandle, color.A);
    }

    private static void Premultiply(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            if (alpha == 255)
            {
                continue;
            }

            pixels[i] = (byte)((pixels[i] * alpha + 127) / 255);
            pixels[i + 1] = (byte)((pixels[i + 1] * alpha + 127) / 255);
            pixels[i + 2] = (byte)((pixels[i + 2] * alpha + 127) / 255);
        }
    }

    /// <summary>
    /// Forces PDFium to generate missing annotation appearance streams (it does so while building the annotation
    /// list for rendering), so that they are stored in the document and saved.
    /// </summary>
    private static void RefreshAnnotationAppearances(nint page)
    {
        var pixel = 0u;
        var bitmap = PdfiumNative.FPDFBitmap_CreateEx(1, 1, PdfiumNative.BitmapFormatBgra, &pixel, 4);
        if (bitmap == 0)
        {
            return;
        }

        PdfiumNative.FPDF_RenderPageBitmap(bitmap, page, 0, 0, 1, 1, 0, PdfiumNative.RenderAnnotations);
        PdfiumNative.FPDFBitmap_Destroy(bitmap);
    }
}
