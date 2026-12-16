using ThixPdf.Pdf.Internal;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

public sealed unsafe partial class PdfFile
{
    public const double A4Width = 595.276;
    public const double A4Height = 841.89;
    public const double LetterWidth = 612;
    public const double LetterHeight = 792;

    /// <summary>Margin around images on A4 / Letter pages created by <see cref="FromImages"/> (half an inch).</summary>
    public const double ImagePageMargin = 36;

    /// <summary>
    /// Creates a document with one page per image (PNG, JPEG, WebP, BMP, GIF …). <see cref="PdfPageSizeMode.FitImage"/>:
    /// the page has the physical size of the image (its stored resolution, 96 dpi if unknown);
    /// A4 / Letter: portrait or landscape like the image, image centred inside a margin, scaled down to fit (never up).
    /// Plain JPEGs are embedded without re-compression.
    /// </summary>
    public static PdfFile FromImages(IReadOnlyList<byte[]> encodedImages, PdfPageSizeMode mode)
    {
        ArgumentNullException.ThrowIfNull(encodedImages);

        // Check every image first (cheap: headers only), then decode one at a time outside the PDFium lock.
        foreach (var data in encodedImages)
        {
            PdfImage.FromEncoded(data);
        }

        var file = CreateEmpty();
        try
        {
            for (var i = 0; i < encodedImages.Count; i++)
            {
                var image = PdfImage.FromEncoded(encodedImages[i]);
                image.PrepareForEmbedding();
                using var scope = file.Enter();
                file.AppendImagePage(i, image, mode);
            }

            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private void AppendImagePage(int pageIndex, PdfImage image, PdfPageSizeMode mode)
    {
        var naturalWidth = image.Width * 72.0 / image.DpiX;
        var naturalHeight = image.Height * 72.0 / image.DpiY;
        double pageWidth;
        double pageHeight;
        PdfRect imageRect;
        if (mode == PdfPageSizeMode.FitImage)
        {
            var limit = Math.Min(1, MaxPageSize / Math.Max(naturalWidth, naturalHeight));
            pageWidth = Math.Max(1, naturalWidth * limit);
            pageHeight = Math.Max(1, naturalHeight * limit);
            imageRect = new PdfRect(0, 0, pageWidth, pageHeight);
        }
        else
        {
            (pageWidth, pageHeight) = mode == PdfPageSizeMode.Letter ? (LetterWidth, LetterHeight) : (A4Width, A4Height);
            if (naturalWidth > naturalHeight)
            {
                (pageWidth, pageHeight) = (pageHeight, pageWidth);
            }

            var availableWidth = pageWidth - 2 * ImagePageMargin;
            var availableHeight = pageHeight - 2 * ImagePageMargin;
            var scale = Math.Min(1, Math.Min(availableWidth / naturalWidth, availableHeight / naturalHeight));
            var width = naturalWidth * scale;
            var height = naturalHeight * scale;
            imageRect = new PdfRect((pageWidth - width) / 2, (pageHeight - height) / 2, width, height);
        }

        var page = PdfiumNative.FPDFPage_New(_document, pageIndex, pageWidth, pageHeight);
        if (page == 0)
        {
            throw new PdfException(T("Die Seite konnte nicht erstellt werden.", "The page couldn’t be created."));
        }

        try
        {
            var geometry = PageGeometry.FromBox(0, 0, pageWidth, pageHeight, 0);
            var imageObject = CreateImageObject(geometry.DisplayToUser, imageRect, image);
            PdfiumNative.FPDFPage_InsertObject(page, imageObject);
            GeneratePageContent(page);
        }
        finally
        {
            PdfiumNative.FPDF_ClosePage(page);
        }
    }
}
