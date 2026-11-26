using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

/// <summary>
/// Hand-written, source-generated PDFium bindings. Only the functions the engine uses are declared.
/// Every call must be made while holding <see cref="PdfiumLibrary.Gate"/>.
/// </summary>
internal static unsafe partial class PdfiumNative
{
    private const string Library = "pdfium";

    // fpdfview.h ---------------------------------------------------------------------------

    public const int ErrSuccess = 0;
    public const int ErrUnknown = 1;
    public const int ErrFile = 2;
    public const int ErrFormat = 3;
    public const int ErrPassword = 4;
    public const int ErrSecurity = 5;
    public const int ErrPage = 6;

    public const int RenderAnnotations = 0x01;
    public const int RenderLcdText = 0x02;
    public const int RenderGrayscale = 0x08;

    public const int BitmapFormatGray = 1;
    public const int BitmapFormatBgr = 2;
    public const int BitmapFormatBgrx = 3;
    public const int BitmapFormatBgra = 4;

    [LibraryImport(Library)]
    public static partial void FPDF_InitLibraryWithConfig(FpdfLibraryConfig* config);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint FPDF_LoadMemDocument64(void* dataBuffer, nuint size, string? password);

    [LibraryImport(Library)]
    public static partial CULong FPDF_GetLastError();

    [LibraryImport(Library)]
    public static partial CULong FPDF_GetDocPermissions(nint document);

    [LibraryImport(Library)]
    public static partial int FPDF_GetSecurityHandlerRevision(nint document);

    [LibraryImport(Library)]
    public static partial int FPDF_GetPageCount(nint document);

    [LibraryImport(Library)]
    public static partial nint FPDF_LoadPage(nint document, int pageIndex);

    [LibraryImport(Library)]
    public static partial void FPDF_ClosePage(nint page);

    [LibraryImport(Library)]
    public static partial void FPDF_CloseDocument(nint document);

    [LibraryImport(Library)]
    public static partial float FPDF_GetPageWidthF(nint page);

    [LibraryImport(Library)]
    public static partial float FPDF_GetPageHeightF(nint page);

    [LibraryImport(Library)]
    public static partial int FPDF_GetPageSizeByIndexF(nint document, int pageIndex, FsSizeF* size);

    [LibraryImport(Library)]
    public static partial void FPDF_RenderPageBitmap(nint bitmap, nint page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    [LibraryImport(Library)]
    public static partial int FPDF_DeviceToPage(nint page, int startX, int startY, int sizeX, int sizeY, int rotate, int deviceX, int deviceY, double* pageX, double* pageY);

    [LibraryImport(Library)]
    public static partial int FPDF_PageToDevice(nint page, int startX, int startY, int sizeX, int sizeY, int rotate, double pageX, double pageY, int* deviceX, int* deviceY);

    [LibraryImport(Library)]
    public static partial nint FPDFBitmap_CreateEx(int width, int height, int format, void* firstScan, int stride);

    [LibraryImport(Library)]
    public static partial int FPDFBitmap_FillRect(nint bitmap, int left, int top, int width, int height, CULong color);

    [LibraryImport(Library)]
    public static partial void* FPDFBitmap_GetBuffer(nint bitmap);

    [LibraryImport(Library)]
    public static partial int FPDFBitmap_GetWidth(nint bitmap);

    [LibraryImport(Library)]
    public static partial int FPDFBitmap_GetHeight(nint bitmap);

    [LibraryImport(Library)]
    public static partial int FPDFBitmap_GetStride(nint bitmap);

    [LibraryImport(Library)]
    public static partial int FPDFBitmap_GetFormat(nint bitmap);

    [LibraryImport(Library)]
    public static partial void FPDFBitmap_Destroy(nint bitmap);
}
