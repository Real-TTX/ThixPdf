using System.Runtime.InteropServices;

namespace ThixPdf.Pdf.Native;

internal static unsafe partial class PdfiumNative
{
    // fpdf_formfill.h ----------------------------------------------------------------------

    public const int FormTypeNone = 0;
    public const int FormTypeAcroForm = 1;
    public const int FormTypeXfaFull = 2;
    public const int FormTypeXfaForeground = 3;

    public const int FormFieldUnknown = 0;
    public const int FormFieldPushButton = 1;
    public const int FormFieldCheckBox = 2;
    public const int FormFieldRadioButton = 3;
    public const int FormFieldComboBox = 4;
    public const int FormFieldListBox = 5;
    public const int FormFieldTextField = 6;
    public const int FormFieldSignature = 7;

    [LibraryImport(Library)]
    public static partial nint FPDFDOC_InitFormFillEnvironment(nint document, FpdfFormFillInfo* formInfo);

    [LibraryImport(Library)]
    public static partial void FPDFDOC_ExitFormFillEnvironment(nint formHandle);

    [LibraryImport(Library)]
    public static partial void FORM_OnAfterLoadPage(nint page, nint formHandle);

    [LibraryImport(Library)]
    public static partial void FORM_OnBeforeClosePage(nint page, nint formHandle);

    [LibraryImport(Library)]
    public static partial int FORM_OnLButtonDown(nint formHandle, nint page, int modifier, double pageX, double pageY);

    [LibraryImport(Library)]
    public static partial int FORM_OnLButtonUp(nint formHandle, nint page, int modifier, double pageX, double pageY);

    [LibraryImport(Library)]
    public static partial int FORM_OnChar(nint formHandle, nint page, int character, int modifier);

    [LibraryImport(Library)]
    public static partial void FORM_ReplaceSelection(nint formHandle, nint page, [MarshalAs(UnmanagedType.LPWStr)] string text);

    [LibraryImport(Library)]
    public static partial int FORM_SelectAllText(nint formHandle, nint page);

    [LibraryImport(Library)]
    public static partial int FORM_ForceToKillFocus(nint formHandle);

    [LibraryImport(Library)]
    public static partial int FORM_SetFocusedAnnot(nint formHandle, nint annotation);

    [LibraryImport(Library)]
    public static partial int FORM_SetIndexSelected(nint formHandle, nint page, int index, int selected);

    [LibraryImport(Library)]
    public static partial void FPDF_SetFormFieldHighlightColor(nint formHandle, int fieldType, CULong color);

    [LibraryImport(Library)]
    public static partial void FPDF_SetFormFieldHighlightAlpha(nint formHandle, byte alpha);

    [LibraryImport(Library)]
    public static partial void FPDF_RemoveFormFieldHighlight(nint formHandle);

    [LibraryImport(Library)]
    public static partial void FPDF_FFLDraw(nint formHandle, nint bitmap, nint page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    [LibraryImport(Library)]
    public static partial int FPDF_GetFormType(nint document);
}
