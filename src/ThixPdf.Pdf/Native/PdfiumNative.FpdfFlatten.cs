using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

internal static unsafe partial class PdfiumNative
{
    // fpdf_flatten.h -----------------------------------------------------------------------

    public const int FlattenFail = 0;
    public const int FlattenSuccess = 1;
    public const int FlattenNothingToDo = 2;
    public const int FlattenNormalDisplay = 0;

    [LibraryImport(Library)]
    public static partial int FPDFPage_Flatten(nint page, int flag);
}
