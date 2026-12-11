using ThixPdf.Core.Business;
using ThixPdf.Core.Documents;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Tests;

/// <summary>The PDF model of a window: a new document, edits with undo and redo, reading and writing (with a password, signed files incrementally).</summary>
public sealed class PdfDocumentTests
{
    [Fact]
    public void A_new_document_is_one_empty_A4_page()
    {
        using var document = new PdfDocument("PDF1");
        Assert.Equal(1, document.PageCount);
        Assert.Equal(PdfDocument.A4Width, document.PageInfo(0).Width, 1);
        Assert.False(document.IsDirty);
        Assert.False(document.CanUndo);
    }

    [Fact]
    public void Every_edit_is_one_undo_step_and_tells_the_views_what_changed()
    {
        using var document = new PdfDocument("PDF1");
        var changes = new List<PdfChange>();
        document.Edited += (_, change) => changes.Add(change);

        document.Edit("Leere Seite einfügen", file => file.InsertBlankPage(1, 300, 400), null, structure: true);
        document.Edit("Notiz", file => file.AddNote(1, new PdfPoint(20, 20), "Hallo", new PdfColor(255, 211, 61), "Test"), [1]);
        Assert.Equal(2, document.PageCount);
        Assert.Equal(300, document.PageInfo(1).Width, 1);
        Assert.True(document.IsDirty);
        Assert.Equal("Notiz", document.UndoDescription);
        Assert.Equal([1], changes[^1].Pages);
        Assert.True(changes[0].Structure);

        document.Undo();
        Assert.Empty(document.File.GetAnnotations(1));
        Assert.Equal("Notiz", document.RedoDescription);
        document.Undo();
        Assert.Equal(1, document.PageCount);
        Assert.False(document.CanUndo);

        document.Redo();
        document.Redo();
        Assert.Equal(2, document.PageCount);
        Assert.Single(document.File.GetAnnotations(1));
    }

    [Fact]
    public void A_failed_edit_leaves_the_document_as_it_was()
    {
        using var document = new PdfDocument("PDF1");
        Assert.ThrowsAny<Exception>(() => document.Edit("Kaputt", file =>
        {
            file.InsertBlankPage(1, 300, 400);
            throw new InvalidOperationException("mittendrin");
        }));
        Assert.Equal(1, document.PageCount);
        Assert.False(document.CanUndo);
        Assert.False(document.IsDirty);
    }

    [Fact]
    public void A_document_is_written_and_read_again_with_its_password()
    {
        using var document = new PdfDocument("PDF1");
        document.Load(SamplePdf.Contract());
        document.SetPassword("geheim-2026");
        using var written = new MemoryStream();
        document.WriteContent(written);
        var bytes = written.ToArray();

        using var withoutPassword = new PdfDocument("PDF2");
        Assert.Throws<PasswordRequiredException>(() => withoutPassword.ReadContent(new MemoryStream(bytes), "Vertrag.pdf"));
        Assert.Throws<WrongPasswordException>(() => withoutPassword.ReadContent(new MemoryStream(bytes), "Vertrag.pdf", "falsch"));
        withoutPassword.ReadContent(new MemoryStream(bytes), "Vertrag.pdf", "geheim-2026");
        Assert.True(withoutPassword.HasPassword);
        Assert.Equal(2, withoutPassword.PageCount);
        Assert.False(withoutPassword.IsDirty);

        withoutPassword.SetPassword(null);
        using var plain = new MemoryStream();
        withoutPassword.WriteContent(plain);
        using var reopened = PdfFile.Open(plain.ToArray());
        Assert.Equal(2, reopened.PageCount);
    }

    [Fact]
    public void A_signed_file_keeps_its_signed_bytes_through_edits_undo_and_save()
    {
        using var key = System.Security.Cryptography.RSA.Create(2048);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=Test", key, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1));
        var signed = PdfDocumentTools.SignDigitally(SamplePdf.Contract(), new PdfDigitalSignatureRequest
        {
            Certificate = certificate.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx, "pfx"),
            CertificatePassword = "pfx",
            PageIndex = 1,
            Rect = new PdfRect(72, 600, 200, 50),
        });

        using var document = new PdfDocument("PDF1");
        document.ReadContent(new MemoryStream(signed), "Signiert.pdf");
        Assert.True(document.HasDigitalSignatures);
        document.Edit("Notiz", file => file.AddNote(0, new PdfPoint(30, 30), "Nach der Signatur", new PdfColor(255, 211, 61), "Test"), [0]);
        document.Edit("Notiz", file => file.AddNote(0, new PdfPoint(60, 30), "Noch eine", new PdfColor(255, 211, 61), "Test"), [0]);
        document.Undo();
        Assert.Equal("Dieses PDF ist digital signiert.", Assert.Throws<BusinessException>(() => document.Transform("Feld", bytes => bytes)).Message[..32]);

        using var written = new MemoryStream();
        document.WriteContent(written);
        var bytes = written.ToArray();
        Assert.True(bytes.AsSpan(0, signed.Length).SequenceEqual(signed));
        using var reopened = PdfFile.Open(bytes);
        Assert.Contains(reopened.GetSignatures(), signature => signature.IsIntact == true);
        Assert.Single(reopened.GetAnnotations(0), annotation => annotation.Contents == "Nach der Signatur");
    }

    [Fact]
    public void A_form_with_an_empty_signature_field_is_not_signed_and_takes_more_fields()
    {
        using var document = new PdfDocument("PDF1");
        document.Load(SamplePdf.Contract());
        Assert.False(document.HasDigitalSignatures);

        document.Transform("Textfeld", bytes => PdfDocumentTools.AddFormField(bytes, new PdfNewField { PageIndex = 1, Kind = PdfNewFieldKind.Text, Name = "Ort", Rect = new PdfRect(72, 600, 160, 20) }));
        Assert.Contains(document.File.GetFormFields(1), field => field.Name == "Ort");
    }

    [Fact]
    public void A_damaged_file_is_refused_in_words()
    {
        using var document = new PdfDocument("PDF1");
        var refusal = Assert.Throws<BusinessException>(() => document.ReadContent(new MemoryStream("kein PDF"u8.ToArray()), "Kaputt.pdf"));
        Assert.Contains("Kaputt.pdf", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_sample_lease_has_its_form_and_comments()
    {
        using var file = PdfFile.Open(SamplePdf.Contract());
        Assert.Equal(2, file.PageCount);
        Assert.Contains(file.GetFormFields(0), field => field.Name == "Mieter" && field.Value == "Anna Berger");
        Assert.Contains(file.GetFormFields(0), field => field.Name == "Haustiere" && field.Kind == PdfFormFieldKind.CheckBox);
        Assert.Contains(file.GetFormFields(1), field => field.Kind == PdfFormFieldKind.Signature);
        Assert.Contains(file.GetAnnotations(0), annotation => annotation.Kind == PdfAnnotationKind.Highlight);
        Assert.Contains(file.GetAnnotations(0), annotation => annotation.Kind == PdfAnnotationKind.Note);
        Assert.NotEmpty(file.Search("Kaution", matchCase: false, wholeWord: true));
    }
}
