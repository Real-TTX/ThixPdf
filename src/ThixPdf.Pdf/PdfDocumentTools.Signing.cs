using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PdfSharp.Drawing;
using PdfSharp.Pdf.Annotations;
using PdfSharp.Pdf.Signatures;
using ThixPdf.Pdf.Internal;

namespace ThixPdf.Pdf;

public static partial class PdfDocumentTools
{
    /// <summary>
    /// Signs the document (PAdES-compatible "adbe.pkcs7.detached", SHA-256) with a certificate from a PKCS#12 file.
    /// The input is normalised first, so a document that already carries signatures loses their validity (PDFsharp
    /// 6.2.4 cannot sign incrementally). The signature field is named "Signature1" (fixed by PDFsharp).
    /// </summary>
    public static byte[] SignDigitally(byte[] pdf, PdfDigitalSignatureRequest request)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(request);
        using var certificate = LoadCertificate(request.Certificate, request.CertificatePassword);
        var (normalized, geometry, _) = PdfSharpBridge.Normalize(pdf, request.DocumentPassword, request.PageIndex);
        using var document = PdfSharpBridge.OpenForModify(normalized);

        var displayRect = request.Rect.Normalize();
        var rectangle = new XRect(0, 0, 0, 0);
        IAnnotationAppearanceHandler? appearance = null;
        if (!displayRect.IsEmpty)
        {
            var user = geometry.RectToUser(displayRect);
            rectangle = new XRect(user.Left, user.Bottom, user.Right - user.Left, user.Top - user.Bottom);
            var signer = certificate.GetNameInfo(X509NameType.SimpleName, false);
            var text = request.AppearanceText ?? DefaultAppearanceText(signer, request.Reason, request.Location);
            var png = SignatureAppearanceRenderer.Render(displayRect.Width, displayRect.Height, request.AppearanceImage, text, geometry.QuarterTurns);
            appearance = new ImageAppearanceHandler(png);
        }

        var options = new DigitalSignatureOptions
        {
            Reason = request.Reason ?? string.Empty,
            Location = request.Location ?? string.Empty,
            ContactInfo = request.ContactInfo ?? string.Empty,
            AppName = "ThixPdf",
            PageIndex = request.PageIndex,
            Rectangle = rectangle,
            AppearanceHandler = appearance ?? new ImageAppearanceHandler(null),
        };
        var digitalSigner = new PdfSharpDefaultSigner(certificate, PdfMessageDigestType.SHA256, request.TimestampServer);
        DigitalSignatureHandler.ForDocument(document, digitalSigner, options);
        return PdfSharpBridge.Save(document);
    }

    private static X509Certificate2 LoadCertificate(byte[] data, string password)
    {
        ArgumentNullException.ThrowIfNull(data);
        X509Certificate2 certificate;
        try
        {
            var flags = OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;
            certificate = X509CertificateLoader.LoadPkcs12(data, password, flags);
        }
        catch (CryptographicException exception)
        {
            throw new PdfException(T("Das Kennwort des Zertifikats ist falsch oder die Zertifikatsdatei ist ungültig.", "The password of the certificate is wrong or the certificate file is not valid."), exception);
        }

        if (!certificate.HasPrivateKey)
        {
            certificate.Dispose();
            throw new PdfException(T("Das Zertifikat enthält keinen privaten Schlüssel und kann nicht zum Signieren verwendet werden.", "The certificate contains no private key and can’t be used for signing."));
        }

        return certificate;
    }

    private static string DefaultAppearanceText(string? signer, string? reason, string? location)
    {
        var lines = new List<string> { $"Digital signiert von {signer}", $"Datum: {DateTime.Now:dd.MM.yyyy HH:mm}" };
        if (!string.IsNullOrWhiteSpace(reason))
        {
            lines.Add($"Grund: {reason}");
        }

        if (!string.IsNullOrWhiteSpace(location))
        {
            lines.Add($"Ort: {location}");
        }

        return string.Join('\n', lines);
    }

    /// <summary>Draws the pre-rendered appearance image into the signature widget (no PDFsharp fonts needed).</summary>
    private sealed class ImageAppearanceHandler(byte[]? png) : IAnnotationAppearanceHandler
    {
        public void DrawAppearance(XGraphics gfx, XRect rect)
        {
            if (png is null)
            {
                return;
            }

            using var image = XImage.FromStream(new MemoryStream(png, writable: false));
            gfx.DrawImage(image, 0, 0, rect.Width, rect.Height);
        }
    }
}
