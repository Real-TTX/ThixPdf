using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

internal static unsafe partial class PdfiumNative
{
    // fpdf_text.h --------------------------------------------------------------------------

    public const uint FindMatchCase = 0x1;
    public const uint FindMatchWholeWord = 0x2;

    [LibraryImport(Library)]
    public static partial nint FPDFText_LoadPage(nint page);

    [LibraryImport(Library)]
    public static partial void FPDFText_ClosePage(nint textPage);

    [LibraryImport(Library)]
    public static partial int FPDFText_CountChars(nint textPage);

    [LibraryImport(Library)]
    public static partial uint FPDFText_GetUnicode(nint textPage, int index);

    [LibraryImport(Library)]
    public static partial nint FPDFText_GetTextObject(nint textPage, int index);

    [LibraryImport(Library)]
    public static partial int FPDFText_IsGenerated(nint textPage, int index);

    [LibraryImport(Library)]
    public static partial int FPDFText_IsHyphen(nint textPage, int index);

    [LibraryImport(Library)]
    public static partial int FPDFText_GetCharBox(nint textPage, int index, double* left, double* right, double* bottom, double* top);

    [LibraryImport(Library)]
    public static partial int FPDFText_GetLooseCharBox(nint textPage, int index, FsRectF* rect);

    [LibraryImport(Library)]
    public static partial int FPDFText_GetCharOrigin(nint textPage, int index, double* x, double* y);

    [LibraryImport(Library)]
    public static partial int FPDFText_CountRects(nint textPage, int startIndex, int count);

    [LibraryImport(Library)]
    public static partial int FPDFText_GetRect(nint textPage, int rectIndex, double* left, double* top, double* right, double* bottom);

    [LibraryImport(Library)]
    public static partial nint FPDFText_FindStart(nint textPage, [MarshalAs(UnmanagedType.LPWStr)] string findWhat, CULong flags, int startIndex);

    [LibraryImport(Library)]
    public static partial int FPDFText_FindNext(nint searchHandle);

    [LibraryImport(Library)]
    public static partial int FPDFText_GetSchResultIndex(nint searchHandle);

    [LibraryImport(Library)]
    public static partial int FPDFText_GetSchCount(nint searchHandle);

    [LibraryImport(Library)]
    public static partial void FPDFText_FindClose(nint searchHandle);
}
