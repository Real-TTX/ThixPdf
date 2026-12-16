using System.Security.Cryptography;
using ThixPdf.Pdf.Internal;

namespace ThixPdf.Pdf;

public static partial class PdfDocumentTools
{
    /// <summary>
    /// Encrypts with AES-256 (security handler revision 6). Without <paramref name="ownerPassword"/> a random owner
    /// password is used, so the permissions cannot be lifted. The input must not be encrypted.
    /// </summary>
    public static byte[] Encrypt(byte[] pdf, string userPassword, string? ownerPassword, PdfPermissions permissions)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(userPassword);
        var normalized = PdfSharpBridge.Normalize(pdf, null);
        using var document = PdfSharpBridge.OpenForModify(normalized);
        var owner = string.IsNullOrEmpty(ownerPassword) ? Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) : ownerPassword;
        if (userPassword.Length == 0 && owner.Length == 0)
        {
            throw new PdfException(T("Bitte ein Kennwort angeben.", "Please enter a password."));
        }

        var settings = document.SecuritySettings;
        settings.UserPassword = userPassword;
        settings.OwnerPassword = owner;
        document.SecurityHandler.SetEncryptionToV5(true);
        settings.PermitPrint = permissions.HasFlag(PdfPermissions.Print);
        settings.PermitFullQualityPrint = permissions.HasFlag(PdfPermissions.PrintHighQuality);
        settings.PermitModifyDocument = permissions.HasFlag(PdfPermissions.Modify);
        settings.PermitExtractContent = permissions.HasFlag(PdfPermissions.CopyContent);
        settings.PermitAnnotations = permissions.HasFlag(PdfPermissions.Annotate);
        settings.PermitFormsFill = permissions.HasFlag(PdfPermissions.FillForms);
        settings.PermitAssembleDocument = permissions.HasFlag(PdfPermissions.Assemble);
        return PdfSharpBridge.Save(document);
    }

    /// <summary>Removes the password protection (needs the user or owner password). Unencrypted input is returned as it is.</summary>
    public static byte[] Decrypt(byte[] pdf, string password)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(password);
        using var file = PdfFile.Open(pdf, password);
        if (!file.IsEncrypted)
        {
            return pdf;
        }

        // A full save of PDFium always writes the document without its security handler.
        return file.Save(PdfSaveMode.Full);
    }

    /// <summary>True if the bytes are an encrypted PDF that needs a password to be opened.</summary>
    public static bool RequiresPassword(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        try
        {
            using var file = PdfFile.Open(pdf);
            return false;
        }
        catch (PdfPasswordException)
        {
            return true;
        }
    }
}
