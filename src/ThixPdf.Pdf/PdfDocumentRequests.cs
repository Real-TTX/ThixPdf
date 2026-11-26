namespace ThixPdf.Pdf;

/// <summary>A form field to create with <see cref="PdfDocumentTools.AddFormField"/>.</summary>
public sealed record PdfNewField
{
    public required int PageIndex { get; init; }

    /// <summary>Position on the page in display space.</summary>
    public required PdfRect Rect { get; init; }

    public required PdfNewFieldKind Kind { get; init; }

    /// <summary>
    /// Field name (no periods). Must be unique - except for radio buttons: there it is the group name, and adding a
    /// radio button with the name of an existing radio group adds another button to that group.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>Initial text (text fields), selected option (combo / list box) or caption (push button).</summary>
    public string? DefaultValue { get; init; }

    /// <summary>Options of combo and list boxes.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>Font size of the field text; 0 = automatic.</summary>
    public double FontSize { get; init; }

    public bool IsRequired { get; init; }

    public bool IsReadOnly { get; init; }

    /// <summary>Maximum number of characters of a text field; 0 = unlimited.</summary>
    public int MaxLength { get; init; }

    /// <summary>Tooltip (/TU).</summary>
    public string? Tooltip { get; init; }

    /// <summary>"On" value of a check box (default "Ja") or the value of a radio button (default "Option1", "Option2" …).</summary>
    public string? ExportValue { get; init; }

    /// <summary>Initial state of a check box / radio button.</summary>
    public bool IsChecked { get; init; }

    /// <summary>Combo box accepts free text.</summary>
    public bool IsEditable { get; init; }

    /// <summary>List box allows several selected options.</summary>
    public bool IsMultiSelect { get; init; }
}

/// <summary>What <see cref="PdfDocumentTools.SignDigitally"/> needs.</summary>
public sealed record PdfDigitalSignatureRequest
{
    /// <summary>The certificate with private key as PKCS#12 (.pfx / .p12) bytes.</summary>
    public required byte[] Certificate { get; init; }

    public required string CertificatePassword { get; init; }

    public int PageIndex { get; init; }

    /// <summary>Visible signature box in display space; <see cref="PdfRect.Empty"/> = invisible signature.</summary>
    public PdfRect Rect { get; init; }

    public string? Reason { get; init; }

    public string? Location { get; init; }

    public string? ContactInfo { get; init; }

    /// <summary>Optional image shown in the visible signature (e.g. a scanned handwritten signature).</summary>
    public PdfImage? AppearanceImage { get; init; }

    /// <summary>Text of the visible signature; null = "Digital signiert von …", date, reason and location; "" = no text.</summary>
    public string? AppearanceText { get; init; }

    /// <summary>Optional RFC 3161 time stamp server.</summary>
    public Uri? TimestampServer { get; init; }

    /// <summary>Password of the input document if it is encrypted (the signed result is not encrypted).</summary>
    public string? DocumentPassword { get; init; }
}
