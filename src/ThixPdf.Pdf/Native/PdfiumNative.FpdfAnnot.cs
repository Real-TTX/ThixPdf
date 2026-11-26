using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

internal static unsafe partial class PdfiumNative
{
    // fpdf_annot.h -------------------------------------------------------------------------

    public const int AnnotUnknown = 0;
    public const int AnnotText = 1;
    public const int AnnotLink = 2;
    public const int AnnotFreeText = 3;
    public const int AnnotLine = 4;
    public const int AnnotSquare = 5;
    public const int AnnotCircle = 6;
    public const int AnnotPolygon = 7;
    public const int AnnotPolyline = 8;
    public const int AnnotHighlight = 9;
    public const int AnnotUnderline = 10;
    public const int AnnotSquiggly = 11;
    public const int AnnotStrikeOut = 12;
    public const int AnnotStamp = 13;
    public const int AnnotCaret = 14;
    public const int AnnotInk = 15;
    public const int AnnotPopup = 16;
    public const int AnnotFileAttachment = 17;
    public const int AnnotWidget = 20;
    public const int AnnotRedact = 28;

    public const int AnnotFlagInvisible = 1 << 0;
    public const int AnnotFlagHidden = 1 << 1;
    public const int AnnotFlagPrint = 1 << 2;
    public const int AnnotFlagNoView = 1 << 5;

    public const int AppearanceModeNormal = 0;

    public const int ColorTypeColor = 0;
    public const int ColorTypeInteriorColor = 1;

    public const int ObjectTypeString = 3;
    public const int ObjectTypeName = 4;

    [LibraryImport(Library)]
    public static partial nint FPDFPage_CreateAnnot(nint page, int subtype);

    [LibraryImport(Library)]
    public static partial int FPDFPage_GetAnnotCount(nint page);

    [LibraryImport(Library)]
    public static partial nint FPDFPage_GetAnnot(nint page, int index);

    [LibraryImport(Library)]
    public static partial int FPDFPage_GetAnnotIndex(nint page, nint annotation);

    [LibraryImport(Library)]
    public static partial void FPDFPage_CloseAnnot(nint annotation);

    [LibraryImport(Library)]
    public static partial int FPDFPage_RemoveAnnot(nint page, int index);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetSubtype(nint annotation);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_UpdateObject(nint annotation, nint pageObject);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_AddInkStroke(nint annotation, FsPointF* points, nuint pointCount);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_RemoveInkList(nint annotation);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_AppendObject(nint annotation, nint pageObject);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetObjectCount(nint annotation);

    [LibraryImport(Library)]
    public static partial nint FPDFAnnot_GetObject(nint annotation, int index);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_RemoveObject(nint annotation, int index);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_SetColor(nint annotation, int colorType, uint r, uint g, uint b, uint a);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetColor(nint annotation, int colorType, uint* r, uint* g, uint* b, uint* a);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_HasAttachmentPoints(nint annotation);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_SetAttachmentPoints(nint annotation, nuint quadIndex, FsQuadPointsF* quadPoints);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_AppendAttachmentPoints(nint annotation, FsQuadPointsF* quadPoints);

    [LibraryImport(Library)]
    public static partial nuint FPDFAnnot_CountAttachmentPoints(nint annotation);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetAttachmentPoints(nint annotation, nuint quadIndex, FsQuadPointsF* quadPoints);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_SetRect(nint annotation, FsRectF* rect);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetRect(nint annotation, FsRectF* rect);

    [LibraryImport(Library)]
    public static partial CULong FPDFAnnot_GetInkListCount(nint annotation);

    [LibraryImport(Library)]
    public static partial CULong FPDFAnnot_GetInkListPath(nint annotation, CULong pathIndex, FsPointF* buffer, CULong length);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_SetBorder(nint annotation, float horizontalRadius, float verticalRadius, float borderWidth);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetBorder(nint annotation, float* horizontalRadius, float* verticalRadius, float* borderWidth);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int FPDFAnnot_HasKey(nint annotation, string key);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int FPDFAnnot_GetValueType(nint annotation, string key);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int FPDFAnnot_SetStringValue(nint annotation, string key, [MarshalAs(UnmanagedType.LPWStr)] string value);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial CULong FPDFAnnot_GetStringValue(nint annotation, string key, ushort* buffer, CULong bufferLength);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int FPDFAnnot_GetNumberValue(nint annotation, string key, float* value);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_SetAP(nint annotation, int appearanceMode, ushort* value);

    [LibraryImport(Library)]
    public static partial CULong FPDFAnnot_GetAP(nint annotation, int appearanceMode, ushort* buffer, CULong bufferLength);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint FPDFAnnot_GetLinkedAnnot(nint annotation, string key);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetFlags(nint annotation);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_SetFlags(nint annotation, int flags);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetFormFieldFlags(nint formHandle, nint annotation);

    [LibraryImport(Library)]
    public static partial CULong FPDFAnnot_GetFormFieldName(nint formHandle, nint annotation, ushort* buffer, CULong bufferLength);

    [LibraryImport(Library)]
    public static partial CULong FPDFAnnot_GetFormFieldAlternateName(nint formHandle, nint annotation, ushort* buffer, CULong bufferLength);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetFormFieldType(nint formHandle, nint annotation);

    [LibraryImport(Library)]
    public static partial CULong FPDFAnnot_GetFormFieldValue(nint formHandle, nint annotation, ushort* buffer, CULong bufferLength);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetOptionCount(nint formHandle, nint annotation);

    [LibraryImport(Library)]
    public static partial CULong FPDFAnnot_GetOptionLabel(nint formHandle, nint annotation, int index, ushort* buffer, CULong bufferLength);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_IsOptionSelected(nint formHandle, nint annotation, int index);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetFontSize(nint formHandle, nint annotation, float* value);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_IsChecked(nint formHandle, nint annotation);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetFormControlCount(nint formHandle, nint annotation);

    [LibraryImport(Library)]
    public static partial int FPDFAnnot_GetFormControlIndex(nint formHandle, nint annotation);

    [LibraryImport(Library)]
    public static partial CULong FPDFAnnot_GetFormFieldExportValue(nint formHandle, nint annotation, ushort* buffer, CULong bufferLength);
}
