namespace ThixPdf.Pdf;

/// <summary>What ThixPdf placed into a page's content and keeps editable.</summary>
public enum PdfElementKind
{
    /// <summary>A text frame (<see cref="PdfTextFrame"/>).</summary>
    TextFrame,

    /// <summary>A picture.</summary>
    Image,

    /// <summary>The watermark of the page (<see cref="PdfWatermark"/>).</summary>
    Watermark,

    /// <summary>The header and footer texts of the page (<see cref="PdfHeaderFooter"/>, page numbers included).</summary>
    HeaderFooter,
}

/// <summary>Where an element goes in the stacking order of its page.</summary>
public enum PdfElementOrder
{
    /// <summary>In front of everything else of the page content.</summary>
    Front,

    /// <summary>Behind everything else of the page content.</summary>
    Back,
}

/// <summary>An element of a page: content that ThixPdf wrote and recognises again, also after saving and opening (see README: "Elemente").</summary>
public sealed record PdfElementInfo
{
    /// <summary>Unique in the document; stays the same while the element is moved or changed.</summary>
    public required string Id { get; init; }

    public required PdfElementKind Kind { get; init; }

    public required int PageIndex { get; init; }

    /// <summary>
    /// Display space. A text frame: the frame (its height grows with the text); a picture: the picture; a watermark and header/footer: the
    /// bounds of their text on this page.
    /// </summary>
    public required PdfRect Rect { get; init; }

    /// <summary>A picture's file name or a short text of the element (tool tips, the undo list); may be null.</summary>
    public string? Name { get; init; }

    /// <summary>
    /// How far the element is turned on the screen, clockwise in degrees (0, 90, 180, 270): 0 when the page has the rotation it had when the element
    /// was placed; the element keeps its orientation on the paper when the page is rotated later. A text frame then reads turned by this angle: its
    /// frame width runs along the rotated direction (lay it out with the width of the unrotated frame).
    /// </summary>
    public int Rotation { get; init; }
}

/// <summary>
/// The watermark of a document: a text across the middle of the pages, turned and see-through. One per document; written into the pages it is on,
/// recognised again by ThixPdf (<see cref="PdfFile.GetWatermark"/>) and replaced or removed as a whole.
/// </summary>
public sealed record PdfWatermark
{
    /// <summary>"\n" separates lines.</summary>
    public required string Text { get; init; }

    public PdfFontFamily Family { get; init; } = PdfFontFamily.Sans;

    public bool Bold { get; init; } = true;

    public double FontSize { get; init; } = 72;

    /// <summary>The colour; its alpha is the opacity.</summary>
    public PdfColor Color { get; init; } = new(128, 128, 128, 77);

    /// <summary>Counter-clockwise as the reader sees the page, in degrees.</summary>
    public double Rotation { get; init; } = 45;

    /// <summary>Behind the page content instead of in front of it.</summary>
    public bool BehindContent { get; init; }

    /// <summary>The pages (0-based) it is on; null = every page, also pages that are added later (<see cref="PdfFile.RefreshDecorations"/>).</summary>
    public IReadOnlyList<int>? Pages { get; init; }
}

/// <summary>
/// The header and footer of a document: up to three texts at the top and three at the bottom of the pages (left, centre, right). "{page}" is the
/// number of the page, "{pages}" the number of pages – "Seite {page} von {pages}". One per document, kept up to date by
/// <see cref="PdfFile.RefreshDecorations"/> when pages come, go or move.
/// </summary>
public sealed record PdfHeaderFooter
{
    public string HeaderLeft { get; init; } = "";

    public string HeaderCenter { get; init; } = "";

    public string HeaderRight { get; init; } = "";

    public string FooterLeft { get; init; } = "";

    public string FooterCenter { get; init; } = "";

    public string FooterRight { get; init; } = "";

    public PdfFontFamily Family { get; init; } = PdfFontFamily.Sans;

    public double FontSize { get; init; } = 10;

    public PdfColor Color { get; init; } = PdfColor.Black;

    /// <summary>Distance of the texts from the edges of the page in points (10 mm).</summary>
    public double Margin { get; init; } = PdfFile.DefaultPageNumberMargin;

    /// <summary>The number "{page}" shows on the first page of the document.</summary>
    public int FirstNumber { get; init; } = 1;

    /// <summary>The pages (0-based) that get them; null = every page, also pages that are added later.</summary>
    public IReadOnlyList<int>? Pages { get; init; }

    /// <summary>True when all six texts are empty.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(HeaderLeft) && string.IsNullOrWhiteSpace(HeaderCenter) && string.IsNullOrWhiteSpace(HeaderRight)
        && string.IsNullOrWhiteSpace(FooterLeft) && string.IsNullOrWhiteSpace(FooterCenter) && string.IsNullOrWhiteSpace(FooterRight);
}

/// <summary>What a form field is like apart from its place (<see cref="PdfDocumentTools.UpdateFormField"/>).</summary>
public sealed record PdfFieldProperties
{
    /// <summary>The new name (no periods; unique except for radio groups).</summary>
    public required string Name { get; init; }

    public string? Tooltip { get; init; }

    public bool IsRequired { get; init; }

    public bool IsReadOnly { get; init; }

    /// <summary>0 = automatic.</summary>
    public double FontSize { get; init; }

    /// <summary>Text fields: 0 = unlimited.</summary>
    public int MaxLength { get; init; }

    /// <summary>Text fields: several lines.</summary>
    public bool IsMultiline { get; init; }

    /// <summary>Combo and list boxes.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>Combo boxes: free text allowed.</summary>
    public bool IsEditable { get; init; }

    /// <summary>List boxes: several selected options.</summary>
    public bool IsMultiSelect { get; init; }
}
