using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

internal static unsafe partial class PdfiumNative
{
    // fpdf_signature.h ---------------------------------------------------------------------

    [LibraryImport(Library)]
    public static partial int FPDF_GetSignatureCount(nint document);

    [LibraryImport(Library)]
    public static partial nint FPDF_GetSignatureObject(nint document, int index);

    [LibraryImport(Library)]
    public static partial CULong FPDFSignatureObj_GetContents(nint signature, void* buffer, CULong length);

    [LibraryImport(Library)]
    public static partial CULong FPDFSignatureObj_GetByteRange(nint signature, int* buffer, CULong length);

    [LibraryImport(Library)]
    public static partial CULong FPDFSignatureObj_GetSubFilter(nint signature, byte* buffer, CULong length);

    [LibraryImport(Library)]
    public static partial CULong FPDFSignatureObj_GetReason(nint signature, void* buffer, CULong length);

    [LibraryImport(Library)]
    public static partial CULong FPDFSignatureObj_GetTime(nint signature, byte* buffer, CULong length);
}
