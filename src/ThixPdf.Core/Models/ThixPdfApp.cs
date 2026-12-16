namespace ThixPdf.Core.Models;

/// <summary>ThixPdf as data: id, name, accent, the PDF type and its cloud id – the definition every shared service takes its names from.</summary>
public static class ThixPdfApp
{
    /// <summary>ThixPdf's accent (crimson, white text 6.3 : 1): the one literal colour of the app.</summary>
    public const string Accent = "#BE123C";

    /// <summary>The id of ThixPdf at MatCloud (CloudApps.Pdf): its devices open and save in MatDrive and keep signatures and stamps in the general sync.</summary>
    public const string CloudAppId = MatCloud.Contract.CloudApps.Pdf;

    /// <summary>The PDF document type: the only type ThixPdf opens and saves, registered with the system.</summary>
    public static DocumentType PdfType { get; } = new(".pdf", "ThixPdf.Document", "PDF-Dokument", IsDefault: true, MimeType: "application/pdf", MacTypeIdentifier: "com.adobe.pdf", EnglishDescription: "PDF document");

    public static AppDefinition Definition { get; } = new(
        "thixpdf",
        "ThixPdf",
        Accent,
        "PDFs ansehen, kommentieren, ausfüllen, unterschreiben, bearbeiten und erstellen.",
        [PdfType])
    {
        EnglishDescription = "View, comment on, fill in, sign, edit and create PDFs.",
        UntitledBaseName = "PDF",
        BlankDocumentLabel = "Leeres PDF",
        EnglishBlankDocumentLabel = "Blank PDF",
        CloudAppId = CloudAppId,
        CloudPurpose = "Ihre PDFs in MatDrive zu öffnen und zu speichern und Ihre Signaturen und Stempel auf allen Geräten zu haben",
        EnglishCloudPurpose = "open and save your PDFs in MatDrive and have your signatures and stamps on all your devices",
    };
}
