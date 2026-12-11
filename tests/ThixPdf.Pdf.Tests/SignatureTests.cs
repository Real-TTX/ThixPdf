using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ThixPdf.Pdf.Tests;

/// <summary>Finding 5: digital signatures with PDFsharp, read back by PDFium, kept valid by incremental saves.</summary>
public class SignatureTests
{
    private const string CertificatePassword = "zertifikat";

    private static byte[] CreateCertificate(string name = "Max Mustermann")
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}, O=ThixPdf Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
        using var certificate = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1));
        return certificate.Export(X509ContentType.Pfx, CertificatePassword);
    }

    private static byte[] Sign(byte[] pdf, PdfRect rect, int pageIndex = 0, PdfImage? image = null)
    {
        return PdfDocumentTools.SignDigitally(pdf, new PdfDigitalSignatureRequest
        {
            Certificate = CreateCertificate(),
            CertificatePassword = CertificatePassword,
            PageIndex = pageIndex,
            Rect = rect,
            Reason = "Freigabe – geprüft",
            Location = "München",
            ContactInfo = "max@example.com",
            AppearanceImage = image,
        });
    }

    [Fact]
    public void AnEmptySignatureField_IsNoSignature()
    {
        var form = PdfDocumentTools.AddFormField(TestPdfs.Build(TestPdfs.A4()), new PdfNewField { PageIndex = 0, Kind = PdfNewFieldKind.Signature, Name = "Unterschrift", Rect = new PdfRect(72, 600, 200, 50) });
        using var file = PdfFile.Open(form);
        Assert.Equal(0, file.SignatureCount);
        Assert.Empty(file.GetSignatures());

        using var signed = PdfFile.Open(Sign(form, new PdfRect(300, 650, 220, 70)));
        Assert.Equal(1, signed.SignatureCount);
        Assert.Single(signed.GetSignatures());
    }

    [Fact]
    public void SignVisible_IsReadBackAndIntact()
    {
        var signed = Sign(TestPdfs.Build(TestPdfs.A4(TestPdfs.TextAt(72, 750, 14, "Vertrag")), TestPdfs.A4()), new PdfRect(300, 650, 220, 70), 1);
        using var file = PdfFile.Open(signed);
        Assert.Equal(1, file.SignatureCount);
        var signature = file.GetSignatures().Single();
        Assert.Equal("Freigabe – geprüft", signature.Reason);
        Assert.Equal("adbe.pkcs7.detached", signature.SubFilter);
        Assert.Equal("Max Mustermann", signature.SignerName);
        Assert.True(signature.IsIntact);
        Assert.True(signature.CoversWholeDocument);
        Assert.NotNull(signature.Time);
        Assert.InRange(signature.Time!.Value, DateTimeOffset.Now.AddMinutes(-5), DateTimeOffset.Now.AddMinutes(5));

        var field = file.GetFormFields(1).Single();
        Assert.Equal(PdfFormFieldKind.Signature, field.Kind);
        Assert.Equal(300, field.Rect.X, 1);
        Assert.Equal(650, field.Rect.Y, 1);
        Assert.True(Pixels.CountNonWhite(file.Render(1, 2), field.Rect, 2) > 300);
    }

    [Fact]
    public void IncrementalSave_AfterAnnotation_KeepsSignedBytesAndValidity()
    {
        var signed = Sign(TestPdfs.SimpleText("Signiert"), new PdfRect(300, 650, 200, 60));
        byte[] incremental;
        byte[] full;
        using (var file = PdfFile.Open(signed))
        {
            file.AddNote(0, new PdfPoint(50, 50), "Nach der Signatur", PdfColor.Yellow, "Prüfer");
            incremental = file.Save(PdfSaveMode.Incremental);
            full = file.Save(PdfSaveMode.Full);
        }

        Assert.True(incremental.Length > signed.Length);
        Assert.True(incremental.AsSpan().StartsWith(signed), "The original signed bytes must be a prefix.");

        using var reopened = PdfFile.Open(incremental);
        Assert.Equal(1, reopened.SignatureCount);
        var signature = reopened.GetSignatures().Single();
        Assert.True(signature.IsIntact);
        Assert.False(signature.CoversWholeDocument);
        Assert.Equal("Nach der Signatur", reopened.GetAnnotations(0).Single().Contents);

        using var rewritten = PdfFile.Open(full);
        Assert.NotEqual(true, rewritten.GetSignatures().Single().IsIntact);
    }

    [Fact]
    public void SetMetadata_OnSignedDocument_KeepsSignatureValid()
    {
        var signed = Sign(TestPdfs.SimpleText(), new PdfRect(300, 650, 200, 60));
        using var file = PdfFile.Open(signed);
        file.SetMetadata(new PdfMetadata { Title = "Signierter Vertrag", Author = "Prüfer" });
        Assert.Equal("Signierter Vertrag", file.GetMetadata().Title);
        var saved = file.Save(PdfSaveMode.Incremental);
        Assert.True(saved.AsSpan().StartsWith(signed));

        using var reopened = PdfFile.Open(saved);
        Assert.Equal("Prüfer", reopened.GetMetadata().Author);
        Assert.True(reopened.GetSignatures().Single().IsIntact);
    }

    [Fact]
    public void UndoSnapshotsOfSignedDocument_UseIncrementalSaves()
    {
        var signed = Sign(TestPdfs.SimpleText(), new PdfRect(300, 650, 200, 60));
        using var file = PdfFile.Open(signed);
        file.AddNote(0, new PdfPoint(50, 50), "Schritt 1", PdfColor.Yellow, null);
        var snapshot = file.Save(PdfSaveMode.Incremental);

        // Restore the snapshot (undo) and keep editing: the signed bytes stay the prefix of every later save.
        using var restored = PdfFile.Open(snapshot);
        restored.AddNote(0, new PdfPoint(90, 50), "Schritt 2", PdfColor.Yellow, null);
        var final = restored.Save(PdfSaveMode.Incremental);
        Assert.True(final.AsSpan().StartsWith(signed));
        using var check = PdfFile.Open(final);
        Assert.True(check.GetSignatures().Single().IsIntact);
        Assert.Equal(2, check.GetAnnotations(0).Count);
    }

    [Fact]
    public void TamperedBytes_AreDetected()
    {
        var signed = Sign(TestPdfs.SimpleText("Hello World"), PdfRect.Empty);

        // The application name in the signature dictionary lies inside the signed byte range.
        var position = signed.AsSpan().IndexOf("/ThixPdf"u8) + 1;
        Assert.True(position > 1);
        signed[position] = (byte)'X';
        using var file = PdfFile.Open(signed);
        Assert.False(file.GetSignatures().Single().IsIntact);
    }

    [Fact]
    public void InvisibleSignature_HasNoVisibleWidget()
    {
        var signed = Sign(TestPdfs.SimpleText(), PdfRect.Empty);
        using var file = PdfFile.Open(signed);
        Assert.Equal(1, file.SignatureCount);
        Assert.True(file.GetSignatures().Single().IsIntact);
        var field = file.GetFormFields(0).Single();
        Assert.True(field.Rect.IsEmpty || field.Rect.Width < 1);
    }

    [Fact]
    public void SignatureWithImage_OnRotatedPage_Renders()
    {
        var image = PdfImage.FromEncoded(TestPdfs.Png(60, 30, new SkiaSharp.SKColor(0, 0, 200)));
        var signed = Sign(TestPdfs.Build(TestPdfs.A4(rotate: 90)), new PdfRect(100, 100, 240, 80), 0, image);
        using var file = PdfFile.Open(signed);
        var field = file.GetFormFields(0).Single();
        Assert.Equal(new PdfRect(100, 100, 240, 80), new PdfRect(Math.Round(field.Rect.X), Math.Round(field.Rect.Y), Math.Round(field.Rect.Width), Math.Round(field.Rect.Height)));
        var bitmap = file.Render(0, 2);

        // The image fills the left part (upright), the text the right part.
        var left = Pixels.At(bitmap, 140 * 2, 140 * 2);
        Assert.True(left.B > 150 && left.R < 60, left.ToString());
        Assert.True(Pixels.CountNonWhite(bitmap, new PdfRect(210, 105, 125, 70), 2) > 100);
    }

    [Fact]
    public void WrongCertificatePassword_ThrowsGermanException()
    {
        var exception = Assert.Throws<PdfException>(() => PdfDocumentTools.SignDigitally(TestPdfs.SimpleText(), new PdfDigitalSignatureRequest
        {
            Certificate = CreateCertificate(),
            CertificatePassword = "falsch",
        }));
        Assert.Equal("Das Kennwort des Zertifikats ist falsch oder die Zertifikatsdatei ist ungültig.", exception.Message);
    }
}
