using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

internal static unsafe partial class PdfiumNative
{
    // fpdf_save.h --------------------------------------------------------------------------

    public const uint SaveIncremental = 1 << 0;
    public const uint SaveNoIncremental = 1 << 1;
    public const uint SaveRemoveSecurity = 1 << 2;
    public const uint SaveSubsetNewFonts = 1 << 3;

    [LibraryImport(Library)]
    public static partial int FPDF_SaveAsCopy(nint document, FpdfFileWrite* fileWrite, CULong flags);
}
