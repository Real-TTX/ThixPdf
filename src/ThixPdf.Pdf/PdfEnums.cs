namespace ThixPdf.Pdf;

/// <summary>Kind of interactive form in a document.</summary>
public enum PdfFormType
{
    None,
    AcroForm,

    /// <summary>XFA-only form (not supported by the engine: fields cannot be shown or filled).</summary>
    XfaFull,

    /// <summary>XFA form with an AcroForm fallback (filled through the AcroForm fields).</summary>
    XfaForeground,
}

public enum PdfSaveMode
{
    /// <summary>Rewrites the whole file (smallest result; invalidates existing digital signatures).</summary>
    Full,

    /// <summary>Appends the changes to the original bytes (keeps existing digital signatures valid).</summary>
    Incremental,
}

public enum PdfPageSizeMode
{
    /// <summary>The page has the size of the image (at its stored resolution, 96 dpi if unknown), no margin.</summary>
    FitImage,

    /// <summary>A4 page (portrait or landscape to match the image), image centred with a margin.</summary>
    A4,

    /// <summary>US Letter page (portrait or landscape to match the image), image centred with a margin.</summary>
    Letter,
}

public enum PdfMarkupKind
{
    Highlight,
    Underline,
    StrikeOut,
    Squiggly,
}

public enum PdfShapeKind
{
    Rectangle,
    Ellipse,

    /// <summary>A straight line from (X, Y) to (X + Width, Y + Height) of the rect; width/height may be negative.</summary>
    Line,

    /// <summary>Like <see cref="Line"/> with an arrow head at the end point.</summary>
    Arrow,
}

public enum PdfStampKind
{
    Signature,
    Stamp,
    Image,
}

public enum PdfAnnotationKind
{
    Highlight,
    Underline,
    StrikeOut,
    Squiggly,
    Note,
    Ink,
    Rectangle,
    Ellipse,
    Line,
    Arrow,
    TextBox,
    Signature,
    Stamp,
    Image,
    Other,
}

public enum PdfFormFieldKind
{
    Unknown,
    Text,
    CheckBox,
    RadioButton,
    ComboBox,
    ListBox,
    PushButton,
    Signature,
}

public enum PdfPagePosition
{
    TopLeft,
    TopCenter,
    TopRight,
    BottomLeft,
    BottomCenter,
    BottomRight,
}

/// <summary>Kinds of form fields <see cref="PdfDocumentTools.AddFormField"/> can create.</summary>
public enum PdfNewFieldKind
{
    Text,
    MultilineText,
    CheckBox,
    RadioButton,
    ComboBox,
    ListBox,
    Signature,
    PushButton,
}

/// <summary>Permissions of an encrypted document (what a user who opens it with the user password may do).</summary>
[Flags]
public enum PdfPermissions
{
    None = 0,
    Print = 1 << 0,
    PrintHighQuality = 1 << 1,
    Modify = 1 << 2,
    CopyContent = 1 << 3,
    Annotate = 1 << 4,
    FillForms = 1 << 5,
    Assemble = 1 << 6,
    ExtractForAccessibility = 1 << 7,
    All = Print | PrintHighQuality | Modify | CopyContent | Annotate | FillForms | Assemble | ExtractForAccessibility,
}
