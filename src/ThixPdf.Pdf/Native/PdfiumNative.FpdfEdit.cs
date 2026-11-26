using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

internal static unsafe partial class PdfiumNative
{
    // fpdf_edit.h --------------------------------------------------------------------------

    public const int PageObjectUnknown = 0;
    public const int PageObjectText = 1;
    public const int PageObjectPath = 2;
    public const int PageObjectImage = 3;
    public const int PageObjectShading = 4;
    public const int PageObjectForm = 5;

    public const int SegmentLineTo = 0;
    public const int SegmentBezierTo = 1;
    public const int SegmentMoveTo = 2;

    public const int FillModeNone = 0;
    public const int FillModeAlternate = 1;
    public const int FillModeWinding = 2;

    public const int FontTypeTrueType = 2;

    public const int LineCapRound = 1;
    public const int LineJoinRound = 1;

    [LibraryImport(Library)]
    public static partial nint FPDF_CreateNewDocument();

    [LibraryImport(Library)]
    public static partial nint FPDFPage_New(nint document, int pageIndex, double width, double height);

    [LibraryImport(Library)]
    public static partial void FPDFPage_Delete(nint document, int pageIndex);

    [LibraryImport(Library)]
    public static partial int FPDF_MovePages(nint document, int* pageIndices, CULong pageIndicesLength, int destPageIndex);

    [LibraryImport(Library)]
    public static partial int FPDFPage_GetRotation(nint page);

    [LibraryImport(Library)]
    public static partial void FPDFPage_SetRotation(nint page, int rotate);

    [LibraryImport(Library)]
    public static partial int FPDFPage_InsertObject(nint page, nint pageObject);

    [LibraryImport(Library)]
    public static partial int FPDFPage_RemoveObject(nint page, nint pageObject);

    [LibraryImport(Library)]
    public static partial int FPDFPage_CountObjects(nint page);

    [LibraryImport(Library)]
    public static partial nint FPDFPage_GetObject(nint page, int index);

    [LibraryImport(Library)]
    public static partial int FPDFPage_GenerateContent(nint page);

    [LibraryImport(Library)]
    public static partial void FPDFPageObj_Destroy(nint pageObject);

    [LibraryImport(Library)]
    public static partial int FPDFPageObj_GetType(nint pageObject);

    [LibraryImport(Library)]
    public static partial void FPDFPageObj_Transform(nint pageObject, double a, double b, double c, double d, double e, double f);

    [LibraryImport(Library)]
    public static partial int FPDFPageObj_GetMatrix(nint pageObject, FsMatrix* matrix);

    [LibraryImport(Library)]
    public static partial int FPDFPageObj_SetMatrix(nint pageObject, FsMatrix* matrix);

    [LibraryImport(Library)]
    public static partial int FPDFPageObj_GetBounds(nint pageObject, float* left, float* bottom, float* right, float* top);

    [LibraryImport(Library)]
    public static partial int FPDFPageObj_SetStrokeColor(nint pageObject, uint r, uint g, uint b, uint a);

    [LibraryImport(Library)]
    public static partial int FPDFPageObj_SetStrokeWidth(nint pageObject, float width);

    [LibraryImport(Library)]
    public static partial int FPDFPageObj_SetFillColor(nint pageObject, uint r, uint g, uint b, uint a);

    [LibraryImport(Library)]
    public static partial int FPDFPageObj_SetLineJoin(nint pageObject, int lineJoin);

    [LibraryImport(Library)]
    public static partial int FPDFPageObj_SetLineCap(nint pageObject, int lineCap);

    [LibraryImport(Library)]
    public static partial nint FPDFPageObj_NewImageObj(nint document);

    [LibraryImport(Library)]
    public static partial int FPDFImageObj_LoadJpegFileInline(nint* pages, int count, nint imageObject, FpdfFileAccess* fileAccess);

    [LibraryImport(Library)]
    public static partial int FPDFImageObj_SetMatrix(nint imageObject, double a, double b, double c, double d, double e, double f);

    [LibraryImport(Library)]
    public static partial int FPDFImageObj_SetBitmap(nint* pages, int count, nint imageObject, nint bitmap);

    [LibraryImport(Library)]
    public static partial nint FPDFImageObj_GetBitmap(nint imageObject);

    [LibraryImport(Library)]
    public static partial nint FPDFPageObj_CreateNewPath(float x, float y);

    [LibraryImport(Library)]
    public static partial nint FPDFPageObj_CreateNewRect(float x, float y, float width, float height);

    [LibraryImport(Library)]
    public static partial int FPDFPath_CountSegments(nint path);

    [LibraryImport(Library)]
    public static partial nint FPDFPath_GetPathSegment(nint path, int index);

    [LibraryImport(Library)]
    public static partial int FPDFPathSegment_GetPoint(nint segment, float* x, float* y);

    [LibraryImport(Library)]
    public static partial int FPDFPathSegment_GetType(nint segment);

    [LibraryImport(Library)]
    public static partial int FPDFPath_MoveTo(nint path, float x, float y);

    [LibraryImport(Library)]
    public static partial int FPDFPath_LineTo(nint path, float x, float y);

    [LibraryImport(Library)]
    public static partial int FPDFPath_BezierTo(nint path, float x1, float y1, float x2, float y2, float x3, float y3);

    [LibraryImport(Library)]
    public static partial int FPDFPath_Close(nint path);

    [LibraryImport(Library)]
    public static partial int FPDFPath_SetDrawMode(nint path, int fillMode, int stroke);

    [LibraryImport(Library)]
    public static partial nint FPDFText_LoadFont(nint document, byte* data, uint size, int fontType, int cid);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint FPDFText_LoadStandardFont(nint document, string font);

    [LibraryImport(Library)]
    public static partial void FPDFFont_Close(nint font);

    [LibraryImport(Library)]
    public static partial nint FPDFPageObj_CreateTextObj(nint document, nint font, float fontSize);

    [LibraryImport(Library)]
    public static partial int FPDFText_SetText(nint textObject, [MarshalAs(UnmanagedType.LPWStr)] string text);

    [LibraryImport(Library)]
    public static partial int FPDFFormObj_CountObjects(nint formObject);

    [LibraryImport(Library)]
    public static partial nint FPDFFormObj_GetObject(nint formObject, CULong index);

    [LibraryImport(Library)]
    public static partial int FPDFFormObj_RemoveObject(nint formObject, nint pageObject);
}
