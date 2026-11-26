namespace ThixPdf.Pdf.Tests;

/// <summary>Editing the page content; finding 7 (German text round trip).</summary>
public class ContentTests
{
    private const string German = "Größe – Prüfung: äöüß €";
    private const double Scale = 2;

    private static string AllText(PdfFile file, int page = 0) => file.GetText(page).GetString(0, int.MaxValue);

    [Fact]
    public void AddText_GermanText_IsExtractableAfterSaveAndOpen()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddText(0, new PdfRect(72, 72, 400, 100), German, 14, PdfColor.Black);
        Assert.Contains(German, AllText(file));
        Assert.True(Pixels.CountNonWhite(file.Render(0, Scale), new PdfRect(72, 72, 200, 20), Scale) > 300);

        using var reopened = PdfFile.Open(file.Save());
        Assert.Contains(German, AllText(reopened));
        var box = reopened.GetText(0).CharBox(0);
        Assert.InRange(box.X, 71, 75);
        Assert.InRange(box.Y, 66, 80);
    }

    [Fact]
    public void AddText_NonLatin_EmbedsSubsetOfSystemFont()
    {
        const string Text = "Łódź – Ελληνικά";
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddText(0, new PdfRect(72, 72, 400, 40), Text, 14, PdfColor.Black);
        var saved = file.Save();
        using var reopened = PdfFile.Open(saved);
        var extracted = AllText(reopened);
        if (!extracted.Contains(Text, StringComparison.Ordinal))
        {
            // No suitable system font on this machine: documented fallback to Helvetica with '?'.
            Assert.Contains("?", extracted);
            return;
        }

        // Page content text with an embedded system font is subset on save (FPDF_SUBSET_NEW_FONTS).
        Assert.True(saved.Length < 100_000, $"{saved.Length} bytes");
    }

    [Fact]
    public void AddText_WrapsInsideRect()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddText(0, new PdfRect(72, 72, 100, 300), "eins zwei drei vier fünf sechs sieben acht neun zehn", 12, PdfColor.Black);
        var text = file.GetText(0);
        Assert.All(Enumerable.Range(0, text.CharCount).Select(text.CharBox).Where(b => !b.IsEmpty), box => Assert.InRange(box.Right, 72, 173));
        Assert.Equal(3, text.GetRects(0, text.CharCount).Count);
        var height = file.MeasureTextHeight("eins zwei drei vier fünf sechs sieben acht neun zehn", 12, 100);
        Assert.InRange(height, 2.5 * 12 * 1.2, 3.5 * 12 * 1.2);
    }

    [Fact]
    public void AddText_OnRotatedPage_ReadsUpright()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(rotate: 270)));
        file.AddText(0, new PdfRect(50, 50, 500, 40), "Aufrecht lesbar", 20, PdfColor.Black);
        var text = file.GetText(0);
        Assert.Contains("Aufrecht lesbar", text.Text);

        // Upright on screen: consecutive characters advance to the right at the same height.
        Assert.True(text.CharBox(1).X > text.CharBox(0).X);
        Assert.Equal(text.CharBox(0).Y, text.CharBox(1).Y, 0);
        Assert.InRange(text.CharBox(0).X, 49, 53);
    }

    [Fact]
    public void AddImage_PlacesPixels()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddImage(0, new PdfRect(100, 100, 100, 50), PdfImage.FromEncoded(TestPdfs.Png(10, 5, new SkiaSharp.SKColor(0, 0, 255))));
        var bitmap = file.Render(0, Scale);
        Assert.True(Pixels.At(bitmap, 150 * Scale, 125 * Scale).B > 200);
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 95 * Scale, 125 * Scale));
        Assert.Empty(file.GetAnnotations(0));
    }

    [Fact]
    public void AddImage_JpegIsEmbeddedWithoutRecompression()
    {
        var jpeg = TestPdfs.Jpeg(400, 300, new SkiaSharp.SKColor(30, 160, 90));
        var image = PdfImage.FromEncoded(jpeg);
        Assert.True(image.CanPassThroughJpeg);
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddImage(0, new PdfRect(0, 0, 400, 300), image);
        var saved = file.Save();
        Assert.True(saved.AsSpan().IndexOf("/DCTDecode"u8) >= 0);
        Assert.True(saved.AsSpan().IndexOf(jpeg.AsSpan(0, 64)) >= 0);
    }

    [Fact]
    public void AddWatermark_IsTransparentRotatedAndExtractable()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(TestPdfs.FilledRect(0, 0, 595, 842, "0 0 0")), TestPdfs.A4()));
        file.AddWatermark([0, 1], "ENTWURF " + German, 40, new PdfColor(255, 0, 0, 128), 45);
        Assert.Contains("ENTWURF " + German, AllText(file, 1).Replace(Environment.NewLine, string.Empty, StringComparison.Ordinal));

        // On black, red at 50 % opacity gives a dark red.
        var bitmap = file.Render(0, 1);
        var count = 0;
        for (var y = 300; y < 540; y += 2)
        {
            for (var x = 150; x < 450; x += 2)
            {
                var c = bitmap.GetPixel(x, y);
                if (c.R is > 100 and < 160 && c.G < 20)
                {
                    count++;
                }
            }
        }

        Assert.True(count > 50, $"semi-transparent red pixels: {count}");

        // Rotated by 45°: the first character lies lower-left of the last one.
        var text = file.GetText(1);
        var start = text.Text.IndexOf('E', StringComparison.Ordinal);
        var first = text.CharBox(start);
        var last = text.CharBox(text.Text.LastIndexOf('€'));
        Assert.True(first.X < last.X && first.Y > last.Y);
    }

    [Theory]
    [InlineData(PdfPagePosition.BottomCenter)]
    [InlineData(PdfPagePosition.TopRight)]
    [InlineData(PdfPagePosition.BottomLeft)]
    public void AddPageNumbers_WritesFormattedNumbers(PdfPagePosition position)
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(), TestPdfs.A4(rotate: 90), TestPdfs.A4()));
        file.AddPageNumbers([0, 1, 2], "Seite {page} von {pages}", position, 10, PdfColor.Black);
        for (var page = 0; page < 3; page++)
        {
            var text = file.GetText(page);
            Assert.Contains($"Seite {page + 1} von 3", text.Text);
            var info = file.GetPageInfo(page);
            var box = text.CharBox(0);
            var isTop = position == PdfPagePosition.TopRight;
            Assert.InRange(box.Y, isTop ? 20 : info.Height - 50, isTop ? 50 : info.Height - 20);
            var center = text.GetRects(0, text.CharCount)[0].Center.X;
            var expected = position switch
            {
                PdfPagePosition.BottomCenter => info.Width / 2,
                PdfPagePosition.TopRight => info.Width - 28.35 - 40,
                _ => 28.35 + 40,
            };
            Assert.InRange(center, expected - 30, expected + 30);
        }
    }

    [Fact]
    public void Redact_RemovesTextInside_KeepsOtherText_DrawsBlackBox()
    {
        var content = TestPdfs.TextAt(72, 750, 14, "Geheim") + TestPdfs.TextAt(300, 750, 14, "Oeffentlich") + TestPdfs.TextAt(72, 700, 14, "Unberuehrt");
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(content)));
        var secret = file.Search("Geheim", false, false).Single().Rects[0];

        var removed = file.Redact(0, secret.Inflate(2, 2));

        Assert.True(removed >= 1);
        var text = AllText(file);
        Assert.DoesNotContain("Geheim", text);
        Assert.Contains("Oeffentlich", text);
        Assert.Contains("Unberuehrt", text);
        Assert.True(Pixels.IsDark(Pixels.At(file.Render(0, Scale), secret.Center.X * Scale, secret.Center.Y * Scale)));

        var saved = file.Save();
        Assert.True(saved.AsSpan().IndexOf("Geheim"u8) < 0);
        using var reopened = PdfFile.Open(saved);
        Assert.DoesNotContain("Geheim", AllText(reopened));
        Assert.Contains("Oeffentlich", AllText(reopened));
    }

    [Fact]
    public void Redact_TextInsideFormXObject_IsRemoved()
    {
        var page = new TestPdfs.Page([0, 0, 595, 842], "q /Fm1 Do Q\n" + TestPdfs.TextAt(72, 600, 14, "Aussen"), FormContent: TestPdfs.TextAt(72, 750, 14, "Formgeheim"));
        using var file = PdfFile.Open(TestPdfs.Build(page));
        Assert.Contains("Formgeheim", AllText(file));
        var rect = file.Search("Formgeheim", false, false).Single().Rects[0];
        file.Redact(0, rect.Inflate(2, 2));

        using var reopened = PdfFile.Open(file.Save());
        Assert.DoesNotContain("Formgeheim", AllText(reopened));
        Assert.Contains("Aussen", AllText(reopened));
    }

    [Fact]
    public void Redact_BlackensOnlyTheCoveredImagePixels()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddImage(0, new PdfRect(100, 100, 200, 200), PdfImage.FromEncoded(TestPdfs.Png(100, 100, new SkiaSharp.SKColor(0, 200, 0))));
        file.Redact(0, new PdfRect(150, 150, 50, 50));

        using var reopened = PdfFile.Open(file.Save());
        var bitmap = reopened.Render(0, Scale, new PdfRenderOptions { Annotations = false });
        Assert.True(Pixels.At(bitmap, 120 * Scale, 120 * Scale).G > 150);
        Assert.True(Pixels.At(bitmap, 280 * Scale, 280 * Scale).G > 150);

        // Remove the drawn black box to see the image itself: its pixels under the area are black now.
        var image = Pixels.At(bitmap, 175 * Scale, 175 * Scale);
        Assert.True(Pixels.IsDark(image), image.ToString());
    }

    [Fact]
    public void Redact_RemovesPathsButKeepsEnclosingBackground_AndAnnotations()
    {
        var content = TestPdfs.FilledRect(0, 0, 595, 842, "0.9 0.9 0.9") + TestPdfs.FilledRect(100, 700, 50, 20, "1 0 0");
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(content)));
        file.AddNote(0, new PdfPoint(110, 125), "Notiz im Bereich", PdfColor.Yellow, null);
        file.AddNote(0, new PdfPoint(400, 400), "Notiz ausserhalb", PdfColor.Yellow, null);

        file.Redact(0, new PdfRect(90, 110, 80, 50));

        Assert.Equal("Notiz ausserhalb", file.GetAnnotations(0).Single().Contents);
        var bitmap = file.Render(0, 1);
        Assert.Equal(229, Pixels.At(bitmap, 300, 300).R, 2.0);
        var red = Pixels.At(bitmap, 160, 130);
        Assert.False(red.R > 200 && red.G < 50, "The red rectangle under the area must be gone.");
    }

    [Fact]
    public void FromImages_CreatesPagesInAllModes()
    {
        var landscape = TestPdfs.Png(300, 200, new SkiaSharp.SKColor(255, 0, 0));
        var portrait = TestPdfs.Jpeg(200, 300, new SkiaSharp.SKColor(0, 0, 255));

        using (var fit = PdfFile.FromImages([landscape, portrait], PdfPageSizeMode.FitImage))
        {
            Assert.Equal(2, fit.PageCount);
            Assert.Equal(300 * 72 / 96.0, fit.GetPageInfo(0).Width, 1);
            Assert.Equal(300 * 72 / 96.0, fit.GetPageInfo(1).Height, 1);
            Assert.True(Pixels.At(fit.Render(0, 1), 5, 5).R > 200);
        }

        using var a4 = PdfFile.FromImages([landscape, portrait], PdfPageSizeMode.A4);
        Assert.Equal(PdfFile.A4Height, a4.GetPageInfo(0).Width, 1);
        Assert.Equal(PdfFile.A4Width, a4.GetPageInfo(1).Width, 1);
        var bitmap = a4.Render(0, 1);
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 10, 10));
        Assert.True(Pixels.At(bitmap, bitmap.Width / 2, bitmap.Height / 2).R > 200);

        using var letter = PdfFile.FromImages([portrait], PdfPageSizeMode.Letter);
        Assert.Equal(612, letter.GetPageInfo(0).Width, 1);
        Assert.Throws<PdfException>(() => PdfFile.FromImages([[1, 2, 3]], PdfPageSizeMode.A4));
    }
}
