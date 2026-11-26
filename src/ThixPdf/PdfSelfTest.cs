using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ThixPdf.Core.Business;
using ThixPdf.Pdf;

namespace ThixPdf;

/// <summary>
/// The PDF part of "ThixPdf.exe --self-test": what trimming or the single file could break in the engine – PDFium loaded and drawing, text and
/// search, annotations and form fields across a save, PDFsharp's form fields, AES-256 and the digital signature (with a certificate made for the
/// test). Runs on a worker; throws on the first failure.
/// </summary>
public static class PdfSelfTest
{
    public static Task<string> RunAsync() => Task.Run(Run);

    private static string Run()
    {
        var watch = Stopwatch.StartNew();
        var bytes = SamplePdf.Contract();
        using var file = PdfFile.Open(bytes);
        Ensure(file.PageCount == 2, "the sample has not two pages");

        var picture = file.Render(0, 1.0);
        Ensure(picture.Width >= 590 && picture.Height >= 838, "the page was not drawn in its size");
        Ensure(HasInk(picture), "the page was drawn empty");

        Ensure(file.Search("Kaution", matchCase: false, wholeWord: false).Count > 0, "the text was not found");
        Ensure(file.GetFormFields(0).Any(field => field.Name == "Mieter" && field.Value == "Anna Berger"), "the form field lost its value");
        Ensure(file.GetAnnotations(0).Any(annotation => annotation.Kind == PdfAnnotationKind.Highlight), "the highlight is missing");

        file.AddMarkup(0, PdfMarkupKind.Underline, [PdfQuad.FromRect(new PdfRect(72, 160, 200, 12))], new PdfColor(31, 79, 168), "Selbsttest");
        using (var again = PdfFile.Open(file.Save()))
        {
            Ensure(again.GetAnnotations(0).Any(annotation => annotation.Kind == PdfAnnotationKind.Underline), "the underline did not survive a save");
        }

        // elements: a text frame with two looks, the watermark and the page numbers stay editable across a save (their settings are JSON in the page)
        var frame = new PdfTextFrame
        {
            Paragraphs =
            [
                new PdfParagraph { Runs = [new PdfTextRun("Selbsttest ", PdfTextStyle.Default), new PdfTextRun("fett", PdfTextStyle.Default with { Bold = true })] },
                new PdfParagraph { Runs = [new PdfTextRun("Punkt", PdfTextStyle.Default)], List = PdfListStyle.Bullet },
            ],
        };
        var frameId = file.AddTextFrame(1, new PdfRect(72, 640, 300, 30), frame);
        file.SetWatermark(new PdfWatermark { Text = "SELBSTTEST" });
        file.SetHeaderFooter(new PdfHeaderFooter { FooterCenter = "Blatt {page} von {pages}" });
        using (var again = PdfFile.Open(file.Save()))
        {
            Ensure(again.GetTextFrame(1, frameId).Paragraphs is [{ Runs: [_, { Style.Bold: true }] }, { List: PdfListStyle.Bullet }], "the text frame lost its looks across a save");
            Ensure(again.GetWatermark()?.Text == "SELBSTTEST", "the watermark was not found again");
            Ensure(again.GetText(1).Text.Contains("Blatt 2 von 2", StringComparison.Ordinal), "the page numbers are missing");
            Ensure(PdfTextFrameLayout.Create(frame, 300).Lines.Count == 2, "the text frame was not laid out");
        }

        const string password = "Selbsttest-Kennwort";
        var encrypted = PdfDocumentTools.Encrypt(bytes, password, null, PdfPermissions.All);
        Ensure(Throws<PdfPasswordException>(() => PdfFile.Open(encrypted).Dispose()), "the protected PDF opened without its password");
        using (var opened = PdfFile.Open(encrypted, password))
        {
            Ensure(opened.PageCount == 2, "the protected PDF did not open with its password");
        }

        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=ThixPdf Selbsttest", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1));
        var signed = PdfDocumentTools.SignDigitally(bytes, new PdfDigitalSignatureRequest
        {
            Certificate = certificate.Export(X509ContentType.Pfx, "zertifikat"),
            CertificatePassword = "zertifikat",
            PageIndex = 1,
            Rect = new PdfRect(72, 600, 200, 50),
            Reason = "Selbsttest",
            Location = "Selbsttest",
        });
        using (var signedFile = PdfFile.Open(signed))
        {
            Ensure(signedFile.GetSignatures().Any(signature => signature.IsIntact == true), "the digital signature is missing or not intact");
        }

        return $"{watch.ElapsedMilliseconds} ms, PDFium and PDFsharp";
    }

    private static bool HasInk(PdfBitmap picture)
    {
        for (var index = 0; index < picture.Pixels.Length; index += 4 * 97)
        {
            if (picture.Pixels[index] < 200)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Throws<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
            return false;
        }
        catch (TException)
        {
            return true;
        }
    }

    private static void Ensure(bool condition, string failure)
    {
        if (!condition)
        {
            throw new InvalidOperationException(failure);
        }
    }
}
