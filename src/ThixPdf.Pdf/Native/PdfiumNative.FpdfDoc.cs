using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

internal static unsafe partial class PdfiumNative
{
    // fpdf_doc.h ---------------------------------------------------------------------------

    public const uint ActionGoTo = 1;
    public const uint ActionRemoteGoTo = 2;
    public const uint ActionUri = 3;
    public const uint ActionLaunch = 4;

    [LibraryImport(Library)]
    public static partial nint FPDFBookmark_GetFirstChild(nint document, nint bookmark);

    [LibraryImport(Library)]
    public static partial nint FPDFBookmark_GetNextSibling(nint document, nint bookmark);

    [LibraryImport(Library)]
    public static partial CULong FPDFBookmark_GetTitle(nint bookmark, void* buffer, CULong bufferLength);

    [LibraryImport(Library)]
    public static partial nint FPDFBookmark_GetDest(nint document, nint bookmark);

    [LibraryImport(Library)]
    public static partial nint FPDFBookmark_GetAction(nint bookmark);

    [LibraryImport(Library)]
    public static partial CULong FPDFAction_GetType(nint action);

    [LibraryImport(Library)]
    public static partial nint FPDFAction_GetDest(nint document, nint action);

    [LibraryImport(Library)]
    public static partial CULong FPDFAction_GetURIPath(nint document, nint action, void* buffer, CULong bufferLength);

    [LibraryImport(Library)]
    public static partial int FPDFDest_GetDestPageIndex(nint document, nint destination);

    [LibraryImport(Library)]
    public static partial int FPDFDest_GetLocationInPage(nint destination, int* hasX, int* hasY, int* hasZoom, float* x, float* y, float* zoom);

    [LibraryImport(Library)]
    public static partial int FPDFLink_Enumerate(nint page, int* startPosition, nint* linkAnnotation);

    [LibraryImport(Library)]
    public static partial nint FPDFLink_GetDest(nint document, nint link);

    [LibraryImport(Library)]
    public static partial nint FPDFLink_GetAction(nint link);

    [LibraryImport(Library)]
    public static partial int FPDFLink_GetAnnotRect(nint link, FsRectF* rect);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial CULong FPDF_GetMetaText(nint document, string tag, void* buffer, CULong bufferLength);

    [LibraryImport(Library)]
    public static partial CULong FPDF_GetPageLabel(nint document, int pageIndex, void* buffer, CULong bufferLength);
}
