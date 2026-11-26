using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// Converts between display space (points, origin top-left of the page as displayed: crop box and /Rotate applied)
/// and PDF user space (points, origin bottom-left, unrotated).
/// </summary>
internal sealed class PageGeometry
{
    private PageGeometry(Matrix2D displayToUser, double displayWidth, double displayHeight, int quarterTurns)
    {
        DisplayToUser = displayToUser;
        UserToDisplay = displayToUser.Invert();
        DisplayWidth = displayWidth;
        DisplayHeight = displayHeight;
        QuarterTurns = quarterTurns;
    }

    public Matrix2D DisplayToUser { get; }

    public Matrix2D UserToDisplay { get; }

    public double DisplayWidth { get; }

    public double DisplayHeight { get; }

    /// <summary>The page's /Rotate in quarter turns clockwise (0..3).</summary>
    public int QuarterTurns { get; }

    public int RotationDegrees => QuarterTurns * 90;

    /// <summary>Builds the mapping from the effective crop box (crop box ∩ media box) and the rotation.</summary>
    public static PageGeometry FromBox(double left, double bottom, double right, double top, int quarterTurns)
    {
        quarterTurns = ((quarterTurns % 4) + 4) % 4;
        var width = right - left;
        var height = top - bottom;
        var matrix = quarterTurns switch
        {
            1 => new Matrix2D(0, 1, 1, 0, left, bottom),
            2 => new Matrix2D(-1, 0, 0, 1, right, bottom),
            3 => new Matrix2D(0, -1, -1, 0, right, top),
            _ => new Matrix2D(1, 0, 0, -1, left, top),
        };
        var odd = quarterTurns % 2 == 1;
        return new PageGeometry(matrix, odd ? height : width, odd ? width : height, quarterTurns);
    }

    /// <summary>Reads the geometry of a loaded page. Must be called under the PDFium lock.</summary>
    public static unsafe PageGeometry FromPage(nint page)
    {
        float mediaLeft, mediaBottom, mediaRight, mediaTop;
        if (PdfiumNative.FPDFPage_GetMediaBox(page, &mediaLeft, &mediaBottom, &mediaRight, &mediaTop) == 0)
        {
            (mediaLeft, mediaBottom, mediaRight, mediaTop) = (0, 0, 612, 792);
        }

        Normalize(ref mediaLeft, ref mediaBottom, ref mediaRight, ref mediaTop);
        var (left, bottom, right, top) = (mediaLeft, mediaBottom, mediaRight, mediaTop);

        float cropLeft, cropBottom, cropRight, cropTop;
        if (PdfiumNative.FPDFPage_GetCropBox(page, &cropLeft, &cropBottom, &cropRight, &cropTop) != 0)
        {
            Normalize(ref cropLeft, ref cropBottom, ref cropRight, ref cropTop);
            var intersectLeft = Math.Max(cropLeft, mediaLeft);
            var intersectBottom = Math.Max(cropBottom, mediaBottom);
            var intersectRight = Math.Min(cropRight, mediaRight);
            var intersectTop = Math.Min(cropTop, mediaTop);
            if (intersectRight > intersectLeft && intersectTop > intersectBottom)
            {
                (left, bottom, right, top) = (intersectLeft, intersectBottom, intersectRight, intersectTop);
            }
        }

        var rotation = PdfiumNative.FPDFPage_GetRotation(page);
        var geometry = FromBox(left, bottom, right, top, rotation);

        // Safety net: if our reading of the boxes disagrees with PDFium (e.g. exotic inheritance), derive the
        // mapping from PDFium's own page-to-device transformation instead.
        var pdfiumWidth = PdfiumNative.FPDF_GetPageWidthF(page);
        var pdfiumHeight = PdfiumNative.FPDF_GetPageHeightF(page);
        if (Math.Abs(pdfiumWidth - geometry.DisplayWidth) > 0.01 || Math.Abs(pdfiumHeight - geometry.DisplayHeight) > 0.01)
        {
            return FromDeviceMapping(page, pdfiumWidth, pdfiumHeight, rotation);
        }

        return geometry;
    }

    private static unsafe PageGeometry FromDeviceMapping(nint page, double width, double height, int rotation)
    {
        const int Scale = 64;
        var sizeX = (int)Math.Max(1, Math.Round(width * Scale));
        var sizeY = (int)Math.Max(1, Math.Round(height * Scale));
        (double X, double Y) DeviceToUser(int deviceX, int deviceY)
        {
            double x, y;
            PdfiumNative.FPDF_DeviceToPage(page, 0, 0, sizeX, sizeY, 0, deviceX, deviceY, &x, &y);
            return (x, y);
        }

        var origin = DeviceToUser(0, 0);
        var alongX = DeviceToUser(sizeX, 0);
        var alongY = DeviceToUser(0, sizeY);
        var matrix = new Matrix2D(
            (alongX.X - origin.X) / width,
            (alongX.Y - origin.Y) / width,
            (alongY.X - origin.X) / height,
            (alongY.Y - origin.Y) / height,
            origin.X,
            origin.Y);
        return new PageGeometry(matrix, width, height, ((rotation % 4) + 4) % 4);
    }

    private static void Normalize(ref float left, ref float bottom, ref float right, ref float top)
    {
        if (left > right)
        {
            (left, right) = (right, left);
        }

        if (bottom > top)
        {
            (bottom, top) = (top, bottom);
        }
    }

    public (double X, double Y) ToUser(PdfPoint point) => DisplayToUser.Transform(point.X, point.Y);

    public PdfPoint ToDisplay(double x, double y)
    {
        var (dx, dy) = UserToDisplay.Transform(x, y);
        return new PdfPoint(dx, dy);
    }

    /// <summary>Display rect to a normalized user-space rect (left, bottom, right, top).</summary>
    public FsRectF RectToUser(PdfRect rect)
    {
        var (x1, y1) = DisplayToUser.Transform(rect.X, rect.Y);
        var (x2, y2) = DisplayToUser.Transform(rect.X + rect.Width, rect.Y + rect.Height);
        return new FsRectF(
            (float)Math.Min(x1, x2),
            (float)Math.Max(y1, y2),
            (float)Math.Max(x1, x2),
            (float)Math.Min(y1, y2));
    }

    /// <summary>User-space rect (any corner order) to a normalized display rect.</summary>
    public PdfRect RectToDisplay(double left, double bottom, double right, double top)
    {
        var a = ToDisplay(left, bottom);
        var b = ToDisplay(right, top);
        return PdfRect.FromEdges(a.X, a.Y, b.X, b.Y);
    }

    public PdfRect RectToDisplay(FsRectF rect) => RectToDisplay(rect.Left, rect.Bottom, rect.Right, rect.Top);
}
