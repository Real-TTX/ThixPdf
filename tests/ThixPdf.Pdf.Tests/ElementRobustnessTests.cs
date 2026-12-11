using System.Text;
using PdfSharp.Pdf.IO;
using SkiaSharp;
using ThixPdf.Pdf.Internal;

namespace ThixPdf.Pdf.Tests;

/// <summary>Elements in unusual situations: redaction, encrypted documents, other programs' content, damaged data, bad arguments.</summary>
public class ElementRobustnessTests
{
    private const double Scale = 2;

    private static readonly PdfTextStyle Body = new() { Size = 14 };

    private static string AllText(PdfFile file, int page = 0) => file.GetText(page).GetString(0, int.MaxValue);

    /// <summary>The decoded content streams of a page of a saved file.</summary>
    private static string RawContent(byte[] pdf, int page = 0)
    {
        using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        return Encoding.Latin1.GetString(PageContents.Read(document.Pages[page]));
    }

    private static PdfImage Png(SKColor color) => PdfImage.FromEncoded(TestPdfs.Png(20, 20, color));

    [Fact]
    public void Redact_OverATextFrame_LeavesNothingOfTheRedactedTextInTheFile()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddTextFrame(0, new PdfRect(72, 72, 300, 60), PdfTextFrame.FromPlainText("GEHEIM\nOffen", Body) with { Fill = PdfColor.Yellow });
        var secret = file.Search("GEHEIM", false, false).Single().Rects[0];
        file.Redact(0, secret.Inflate(1, 1));

        // The frame is plain content now: its stored text (with the secret) is gone.
        Assert.Empty(file.GetElements(0));
        var saved = file.Save();
        using var reopened = PdfFile.Open(saved);
        Assert.Empty(reopened.GetElements(0));
        Assert.Contains("Offen", AllText(reopened));
        Assert.DoesNotContain("GEHEIM", AllText(reopened));
        var content = RawContent(saved);
        Assert.DoesNotContain("GEHEIM", content);
        Assert.DoesNotContain("/ThixPdf", content);
    }

    [Fact]
    public void Redact_ElsewhereOnThePage_KeepsTheElement()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(TestPdfs.TextAt(72, 100, 14, "Weg damit"))));
        var id = file.AddTextFrame(0, new PdfRect(72, 72, 300, 30), PdfTextFrame.FromPlainText("Bleibt", Body));
        file.Redact(0, file.Search("Weg damit", false, false).Single().Rects[0]);
        Assert.Equal(id, file.GetElements(0).Single().Id);
    }

    [Fact]
    public void Back_InAnEncryptedDocument_GoesBehindTheOtherElements()
    {
        var pdf = PdfDocumentTools.Encrypt(TestPdfs.Build(TestPdfs.A4(TestPdfs.TextAt(72, 750, 14, "Inhalt"))), "geheim", null, PdfPermissions.All);
        using var file = PdfFile.Open(pdf, "geheim");
        Assert.True(file.IsEncrypted);
        var blue = file.AddImage(0, new PdfRect(100, 100, 100, 100), Png(new SKColor(0, 0, 255)));
        var green = file.AddImage(0, new PdfRect(150, 150, 100, 100), Png(new SKColor(0, 200, 0)));
        file.SetElementOrder(0, green, PdfElementOrder.Back);
        Assert.Equal(new[] { green, blue }, file.GetElements(0).Select(e => e.Id));
        Assert.True(Pixels.At(file.Render(0, Scale), 175 * Scale, 175 * Scale).B > 200);

        file.SetWatermark(new PdfWatermark { Text = "W", BehindContent = true });
        Assert.Equal(PdfElementKind.Watermark, file.GetElements(0)[0].Kind);
        var saved = file.Save(PdfSaveMode.Incremental);
        Assert.True(PdfDocumentTools.RequiresPassword(saved));
        using var reopened = PdfFile.Open(saved, "geheim");
        Assert.Equal(new[] { PdfElementKind.Watermark, PdfElementKind.Image, PdfElementKind.Image }, reopened.GetElements(0).Select(e => e.Kind));
    }

    [Fact]
    public void RefreshDecorations_KeepsTheWatermarkBehindAndTheFooterInFront()
    {
        var green = TestPdfs.FilledRect(0, 0, 595, 842, "0 0.8 0");
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.SetWatermark(new PdfWatermark { Text = "HINTEN", FontSize = 100, Rotation = 0, Color = PdfColor.Red, BehindContent = true });
        file.SetHeaderFooter(new PdfHeaderFooter { FooterCenter = "UNTEN VORNE", FontSize = 30, Color = PdfColor.Blue });
        using (var source = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(green))))
        {
            file.ImportPages(source, null, 1);
        }

        file.RefreshDecorations();
        var elements = file.GetElements(1);
        Assert.Equal(new[] { PdfElementKind.Watermark, PdfElementKind.HeaderFooter }, elements.Select(e => e.Kind));
        var bitmap = file.Render(1, 1);
        Assert.Equal(0, Count(bitmap, elements[0].Rect, c => c.R > 150 && c.G < 80));
        Assert.True(Count(bitmap, elements[1].Rect, c => c.B > 150 && c.G < 120) > 50);

        static int Count(PdfBitmap bitmap, PdfRect area, Func<PdfColor, bool> match)
        {
            var count = 0;
            for (var y = (int)area.Y; y < area.Bottom; y++)
            {
                for (var x = (int)area.X; x < area.Right; x++)
                {
                    count += match(bitmap.GetPixel(x, y)) ? 1 : 0;
                }
            }

            return count;
        }
    }

    [Fact]
    public void RemoveWatermark_CutsOtherProgramsWatermarkOut_TheRestOfTheStreamStays()
    {
        var inlineImage = "q 100 0 0 100 50 600 cm BI /W 2 /H 2 /CS /RGB /BPC 8 ID ÿ\0\0ÿ\0\0ÿ\0\0ÿ\0\0 EI Q\n";
        var content = inlineImage + "/Artifact <</Subtype /Watermark /Type /Pagination>> BDC q " + TestPdfs.TextAt(100, 400, 40, "DRAFT") + "Q EMC\n"
            + TestPdfs.TextAt(72, 300, 14, "Inhalt");
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(content)));
        Assert.True(file.HasOtherWatermark());
        Assert.Equal(1, file.RemoveWatermark());
        Assert.False(file.HasOtherWatermark());
        using var reopened = PdfFile.Open(file.Save());
        var red = Pixels.At(reopened.Render(0, 1), 100, 192);
        Assert.True(red.R > 200 && red.G < 50, red.ToString());
        Assert.DoesNotContain("DRAFT", AllText(reopened));
        Assert.Contains("Inhalt", AllText(reopened));
    }

    [Fact]
    public void ContentScanner_CutsOnlyBalancedSequencesOutsideElements()
    {
        var content = Encoding.Latin1.GetBytes(
            "q /Artifact <</Subtype /Watermark>> BDC (a) Tj EMC Q\n" +
            "/Artifact <</Subtype /Watermark>> BDC q (b) Tj EMC Q\n" +
            "/ThixPdf <</Id (x)>> BDC /Artifact <</Subtype (Watermark)>> BDC (c) Tj EMC EMC\n" +
            "/Artifact /MC0 BDC (d) Tj EMC\n" +
            "/Artifact <</Subtype /Header>> BDC (e) Tj EMC\n");
        var ranges = ContentArtifactScanner.FindWatermarkRanges(content, name => name == "MC0" ? ("Watermark", true) : null);
        var cut = ranges.Select(r => Encoding.Latin1.GetString(content, r.Start, r.End - r.Start)).ToList();
        Assert.Equal(2, cut.Count);
        Assert.Equal("/Artifact <</Subtype /Watermark>> BDC (a) Tj EMC", cut[0]);
        Assert.Equal("/Artifact /MC0 BDC (d) Tj EMC", cut[1]);
    }

    [Fact]
    public void DamagedElementData_DoesNotBreakTheElementList()
    {
        var data = "{\"v\":1,\"box\":[0,0,10,10],\"frame\":{\"paragraphs\":[null],\"styles\":[null]}}";
        var content = $"/ThixPdf <</Id (abc) /Kind (TextFrame) /Data ({data})>> BDC\n" + TestPdfs.TextAt(72, 700, 14, "Fremd") + "EMC\n"
            + "/ThixPdf <</Id (def) /Kind (Image) /Data (kein json)>> BDC\n" + TestPdfs.FilledRect(10, 10, 20, 20) + "EMC\n";
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(content)));
        var elements = file.GetElements(0);
        Assert.Equal(new[] { "abc", "def" }, elements.Select(e => e.Id));
        Assert.Single(file.GetTextFrame(0, "abc").Paragraphs);
        Assert.False(elements[1].Rect.IsEmpty);
    }

    [Fact]
    public void Rectangles_WithNaN_AreRejected_AndChangeNothing()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var image = file.AddImage(0, new PdfRect(100, 100, 50, 50), Png(new SKColor(0, 0, 255)));
        var frame = file.AddTextFrame(0, new PdfRect(100, 300, 200, 20), PdfTextFrame.FromPlainText("x", Body));
        Assert.Throws<ArgumentException>(() => file.SetElementRect(0, image, new PdfRect(double.NaN, 10, 10, 10)));
        Assert.Throws<ArgumentException>(() => file.SetElementRect(0, frame, new PdfRect(10, double.PositiveInfinity, 10, 10)));
        Assert.Throws<ArgumentException>(() => file.AddTextFrame(0, new PdfRect(10, 10, double.NaN, 10), new PdfTextFrame()));
        Assert.Throws<ArgumentOutOfRangeException>(() => file.DuplicateElement(0, image, 5, new PdfRect(10, 10, 10, 10)));
        Assert.Throws<ArgumentOutOfRangeException>(() => file.AddTextFrame(0, new PdfRect(10, 10, 10, 10), new PdfTextFrame { Paragraphs = [new PdfParagraph { SpaceAfter = double.NaN }] }));
        using var reopened = PdfFile.Open(file.Save());
        Assert.Equal(100, reopened.GetElements(0).Single(e => e.Id == image).Rect.X, 0.05);
        Assert.True(Pixels.At(reopened.Render(0, Scale), 125 * Scale, 125 * Scale).B > 200);
    }
}
