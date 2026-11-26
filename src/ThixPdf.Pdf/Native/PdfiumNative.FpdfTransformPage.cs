using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

internal static unsafe partial class PdfiumNative
{
    // fpdf_transformpage.h -----------------------------------------------------------------

    [LibraryImport(Library)]
    public static partial void FPDFPage_SetCropBox(nint page, float left, float bottom, float right, float top);

    [LibraryImport(Library)]
    public static partial int FPDFPage_GetMediaBox(nint page, float* left, float* bottom, float* right, float* top);

    [LibraryImport(Library)]
    public static partial int FPDFPage_GetCropBox(nint page, float* left, float* bottom, float* right, float* top);
}
