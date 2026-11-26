namespace ThixPdf.Pdf;

/// <summary>Size of a page as displayed (rotation and crop box applied), in points.</summary>
public sealed record PdfPageInfo(double Width, double Height, int Rotation, string? Label);

/// <summary>Document information dictionary.</summary>
public sealed record PdfMetadata
{
    public string? Title { get; init; }

    public string? Author { get; init; }

    public string? Subject { get; init; }

    public string? Keywords { get; init; }

    public string? Creator { get; init; }

    public string? Producer { get; init; }

    public DateTimeOffset? CreationDate { get; init; }

    public DateTimeOffset? ModDate { get; init; }
}

/// <summary>A bookmark. <see cref="PageIndex"/> is -1 if the item has no (resolvable) target page.</summary>
public sealed record PdfOutlineItem(string Title, int PageIndex, PdfPoint? TargetPoint, string? Uri, IReadOnlyList<PdfOutlineItem> Children);

/// <summary>
/// A link annotation. Either <see cref="TargetPageIndex"/> (&gt;= 0, optionally with a <see cref="TargetPoint"/> in the
/// display space of the target page) or <see cref="Uri"/> is set.
/// </summary>
public sealed record PdfLink(PdfRect Rect, int TargetPageIndex, PdfPoint? TargetPoint, string? Uri);

/// <summary>A search match: characters [Start, Start + Count) of the page text, highlighted by <see cref="Rects"/>.</summary>
public sealed record PdfSearchHit(int PageIndex, int Start, int Count, IReadOnlyList<PdfRect> Rects);

/// <summary>A (non-widget, non-link, non-popup) annotation of a page.</summary>
public sealed record PdfAnnotationInfo
{
    /// <summary>Position in the page's /Annots array (use it for the edit calls; changes after removals).</summary>
    public required int Index { get; init; }

    /// <summary>The /NM entry, or "#index" if the annotation has none.</summary>
    public required string Id { get; init; }

    public required PdfAnnotationKind Kind { get; init; }

    /// <summary>The PDF subtype without slash, e.g. "Highlight", "FreeText", "Polygon".</summary>
    public required string Subtype { get; init; }

    public required PdfRect Rect { get; init; }

    public required PdfColor Color { get; init; }

    public string? Contents { get; init; }

    public string? Author { get; init; }

    public DateTimeOffset? Modified { get; init; }

    /// <summary>True if ThixPdf created the annotation (it carries a /ThixPdf kind name).</summary>
    public bool IsOurs { get; init; }

    /// <summary>The name given when a stamp was created by ThixPdf.</summary>
    public string? Name { get; init; }

    /// <summary>True if the annotation is hidden (/F Hidden or NoView).</summary>
    public bool IsHidden { get; init; }

    /// <summary>The quads of a text markup annotation (empty for other kinds).</summary>
    public IReadOnlyList<PdfQuad> Quads { get; init; } = [];
}

/// <summary>A widget of a form field.</summary>
public sealed record PdfFormField
{
    /// <summary>Position in the page's /Annots array.</summary>
    public required int AnnotationIndex { get; init; }

    /// <summary>Fully qualified field name.</summary>
    public required string Name { get; init; }

    public required PdfFormFieldKind Kind { get; init; }

    public required PdfRect Rect { get; init; }

    public string Value { get; init; } = string.Empty;

    public bool IsChecked { get; init; }

    public IReadOnlyList<string> Options { get; init; } = [];

    public IReadOnlyList<int> SelectedIndices { get; init; } = [];

    public bool IsReadOnly { get; init; }

    public bool IsRequired { get; init; }

    public bool IsMultiline { get; init; }

    public bool IsPassword { get; init; }

    /// <summary>Combo box that accepts free text.</summary>
    public bool IsEditable { get; init; }

    /// <summary>List box that allows several selected options.</summary>
    public bool IsMultiSelect { get; init; }

    /// <summary>0 = unlimited.</summary>
    public int MaxLength { get; init; }

    /// <summary>The "on" state of a check box / radio button widget.</summary>
    public string? ExportValue { get; init; }

    /// <summary>The /TU entry (alternate field name, shown as tooltip).</summary>
    public string? Tooltip { get; init; }

    /// <summary>Font size from /DA (0 = automatic).</summary>
    public double FontSize { get; init; }
}

/// <summary>A digital signature found in the document (read-only).</summary>
public sealed record PdfSignatureInfo
{
    public required int Index { get; init; }

    public string? Reason { get; init; }

    /// <summary>The /M entry of the signature dictionary.</summary>
    public DateTimeOffset? Time { get; init; }

    /// <summary>E.g. "adbe.pkcs7.detached" or "ETSI.CAdES.detached".</summary>
    public string? SubFilter { get; init; }

    /// <summary>Common name of the signing certificate (from the PKCS#7 data), if it could be read.</summary>
    public string? SignerName { get; init; }

    /// <summary>
    /// True if the signed bytes are unchanged (cryptographic integrity of the signed range; the certificate's
    /// trust chain is NOT checked); false if they were changed; null if it could not be checked.
    /// </summary>
    public bool? IsIntact { get; init; }

    /// <summary>True if the signature covers the whole file as loaded (no later incremental changes).</summary>
    public bool CoversWholeDocument { get; init; }
}
