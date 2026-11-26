using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

internal static unsafe partial class PdfiumNative
{
    // fpdf_ppo.h ---------------------------------------------------------------------------

    [LibraryImport(Library)]
    public static partial int FPDF_ImportPagesByIndex(nint destDocument, nint sourceDocument, int* pageIndices, CULong length, int index);
}
