namespace ThixPdf.Pdf;

/// <summary>Options for <see cref="PdfFile.Render(int, double, PdfRenderOptions?)"/>.</summary>
public sealed record PdfRenderOptions
{
    public static PdfRenderOptions Default { get; } = new();

    /// <summary>Draw annotations (comments, markup, stamps …).</summary>
    public bool Annotations { get; init; } = true;

    /// <summary>Draw form fields (PDFium draws widgets only through the form fill module).</summary>
    public bool FormFields { get; init; } = true;

    /// <summary>Acrobat-like tint over form fields (alpha = strength); null = none.</summary>
    public PdfColor? FormFieldHighlight { get; init; }

    public bool Grayscale { get; init; }

    /// <summary>Page background. A non-opaque background yields premultiplied transparent pixels.</summary>
    public PdfColor Background { get; init; } = PdfColor.White;

    /// <summary>Sub-pixel (LCD) text anti-aliasing.</summary>
    public bool LcdText { get; init; }
}
