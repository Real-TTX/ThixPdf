namespace ThixPdf.Pdf.Tests;

/// <summary>Finding 4: encryption with PDFsharp (AES-256), opening with PDFium, removal.</summary>
public class SecurityTests
{
    [Fact]
    public void Encrypt_OpenWithoutPassword_Throws_WithPasswordWorks()
    {
        var encrypted = PdfDocumentTools.Encrypt(TestPdfs.SimpleText("Vertraulich"), "geheim", "chef", PdfPermissions.Print);

        var missing = Assert.Throws<PdfPasswordException>(() => PdfFile.Open(encrypted));
        Assert.False(missing.IsWrongPassword);
        Assert.Equal("Dieses PDF ist mit einem Kennwort geschützt.", missing.Message);

        var wrong = Assert.Throws<PdfPasswordException>(() => PdfFile.Open(encrypted, "falsch"));
        Assert.True(wrong.IsWrongPassword);
        Assert.Equal("Das Kennwort ist falsch.", wrong.Message);
        Assert.True(PdfDocumentTools.RequiresPassword(encrypted));

        using var file = PdfFile.Open(encrypted, "geheim");
        Assert.True(file.IsEncrypted);
        Assert.Contains("Vertraulich", file.GetText(0).Text);
        Assert.Equal(PdfPermissions.Print, file.Permissions & (PdfPermissions.Print | PdfPermissions.Modify | PdfPermissions.CopyContent));

        using var asOwner = PdfFile.Open(encrypted, "chef");
        Assert.Equal(PdfPermissions.All, asOwner.Permissions & PdfPermissions.All);
    }

    [Fact]
    public void Encrypt_UsesAes256Revision6()
    {
        var encrypted = PdfDocumentTools.Encrypt(TestPdfs.SimpleText(), "a", null, PdfPermissions.All);
        Assert.True(encrypted.AsSpan().IndexOf("/AESV3"u8) >= 0);
        Assert.True(encrypted.AsSpan().IndexOf("/R 6"u8) >= 0);
        Assert.True(encrypted.AsSpan().IndexOf("Hello"u8) < 0);
    }

    [Fact]
    public void Decrypt_RemovesPassword()
    {
        var encrypted = PdfDocumentTools.Encrypt(TestPdfs.SimpleText("Offen"), "pw", null, PdfPermissions.None);
        Assert.Throws<PdfPasswordException>(() => PdfDocumentTools.Decrypt(encrypted, "nein"));
        var decrypted = PdfDocumentTools.Decrypt(encrypted, "pw");
        using var file = PdfFile.Open(decrypted);
        Assert.False(file.IsEncrypted);
        Assert.Contains("Offen", file.GetText(0).Text);
        Assert.False(PdfDocumentTools.RequiresPassword(decrypted));
    }

    [Fact]
    public void Save_Full_IsAlwaysUnencrypted_Incremental_KeepsEncryption()
    {
        var encrypted = PdfDocumentTools.Encrypt(TestPdfs.SimpleText("Inhalt"), "pw", null, PdfPermissions.All);
        using var file = PdfFile.Open(encrypted, "pw");
        file.AddNote(0, new PdfPoint(50, 50), "Neue Notiz", PdfColor.Yellow, null);

        using (var full = PdfFile.Open(file.Save(PdfSaveMode.Full)))
        {
            Assert.False(full.IsEncrypted);
            Assert.Single(full.GetAnnotations(0));
        }

        var incremental = file.Save(PdfSaveMode.Incremental);
        Assert.True(incremental.AsSpan().StartsWith(encrypted));
        Assert.Throws<PdfPasswordException>(() => PdfFile.Open(incremental));
        using var reopened = PdfFile.Open(incremental, "pw");
        Assert.True(reopened.IsEncrypted);
        Assert.Equal("Neue Notiz", reopened.GetAnnotations(0).Single().Contents);
        Assert.Contains("Inhalt", reopened.GetText(0).Text);
    }

    [Fact]
    public void Tools_AcceptPasswordForEncryptedInput()
    {
        var encrypted = PdfDocumentTools.Encrypt(TestPdfs.SimpleText(), "pw", null, PdfPermissions.All);
        Assert.Throws<PdfPasswordException>(() => PdfDocumentTools.AddFormField(encrypted, new PdfNewField { PageIndex = 0, Rect = new PdfRect(10, 10, 100, 20), Kind = PdfNewFieldKind.Text, Name = "F" }));
        var withField = PdfDocumentTools.AddFormField(encrypted, new PdfNewField { PageIndex = 0, Rect = new PdfRect(10, 10, 100, 20), Kind = PdfNewFieldKind.Text, Name = "F" }, "pw");
        using var file = PdfFile.Open(withField);
        Assert.False(file.IsEncrypted);
        Assert.Single(file.GetFormFields(0));
    }
}
