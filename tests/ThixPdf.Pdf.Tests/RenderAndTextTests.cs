namespace ThixPdf.Pdf.Tests;

public class RenderAndTextTests
{
    [Fact]
    public void Render_SizeIsRoundedPageSizeTimesScale()
    {
        using var file = PdfFile.Open(TestPdfs.SimpleText());
        var bitmap = file.Render(0, 1.5);
        Assert.Equal((int)Math.Round(595 * 1.5), bitmap.Width);
        Assert.Equal((int)Math.Round(842 * 1.5), bitmap.Height);
        Assert.Equal(bitmap.Width * 4, bitmap.Stride);
        Assert.Equal(255, Pixels.At(bitmap, 5, 5).A);
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 5, 5));
        Assert.True(Pixels.CountNonWhite(bitmap, 72 * 1.5, (842 - 760) * 1.5, 200 * 1.5, 25 * 1.5) > 100);
    }

    [Fact]
    public void Render_Clip_EqualsPartOfFullRender()
    {
        using var file = PdfFile.Open(TestPdfs.SimpleText());
        const double Scale = 3;
        var full = file.Render(0, Scale);
        var clip = new PdfPixelRect(200, 200, 300, 150);
        var tile = file.Render(0, Scale, clip);
        Assert.Equal(300, tile.Width);
        Assert.Equal(150, tile.Height);
        var different = 0;
        for (var y = 0; y < tile.Height; y++)
        {
            for (var x = 0; x < tile.Width; x++)
            {
                var a = tile.GetPixel(x, y);
                var b = full.GetPixel(clip.X + x, clip.Y + y);
                if (Math.Abs(a.R - b.R) > 3 || Math.Abs(a.G - b.G) > 3 || Math.Abs(a.B - b.B) > 3)
                {
                    different++;
                }
            }
        }

        Assert.True(Pixels.CountNonWhite(tile, 0, 0, tile.Width, tile.Height) > 100);
        Assert.True(different < 20, $"{different} pixels differ.");
    }

    [Fact]
    public void Render_TransparentBackground_IsPremultiplied()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(TestPdfs.FilledRect(0, 0, 100, 842, "1 0 0"))));
        var bitmap = file.Render(0, 1, new PdfRenderOptions { Background = PdfColor.Transparent });
        Assert.Equal(new PdfColor(0, 0, 0, 0), Pixels.At(bitmap, 300, 300));
        Assert.Equal(new PdfColor(255, 0, 0, 255), Pixels.At(bitmap, 50, 300));
    }

    [Fact]
    public void Render_Grayscale_And_Background()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(TestPdfs.FilledRect(0, 0, 100, 842, "1 0 0"))));
        var gray = Pixels.At(file.Render(0, 1, new PdfRenderOptions { Grayscale = true }), 50, 300);
        Assert.Equal(gray.R, gray.G);
        Assert.Equal(gray.G, gray.B);
        var background = Pixels.At(file.Render(0, 1, new PdfRenderOptions { Background = new PdfColor(10, 20, 30) }), 300, 300);
        Assert.Equal(new PdfColor(10, 20, 30), background);
    }

    [Fact]
    public void Render_AnnotationsOption_HidesAnnotations()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddShape(0, PdfShapeKind.Rectangle, new PdfRect(100, 100, 100, 100), PdfColor.Black, PdfColor.Black, 2, null);
        Assert.True(Pixels.CountNonWhite(file.Render(0, 1), 100, 100, 100, 100) > 9000);
        Assert.Equal(0, Pixels.CountNonWhite(file.Render(0, 1, new PdfRenderOptions { Annotations = false }), 100, 100, 100, 100));
    }

    [Fact]
    public void Bitmap_EncodesPngAndJpeg()
    {
        using var file = PdfFile.Open(TestPdfs.SimpleText());
        var bitmap = file.Render(0, 0.5);
        var png = bitmap.EncodePng();
        var jpeg = bitmap.EncodeJpeg(80);
        Assert.Equal(0x89, png[0]);
        Assert.Equal(0xFF, jpeg[0]);
        Assert.Equal(bitmap.Width, PdfImage.FromEncoded(png).Width);
    }

    [Fact]
    public void Text_ExtractsCharactersBoxesAndStrings()
    {
        var content = TestPdfs.TextAt(72, 750, 20, "Hallo Welt") + TestPdfs.TextAt(72, 700, 20, "Zweite Zeile");
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(content)));
        var text = file.GetText(0);

        Assert.Contains("Hallo Welt", text.Text);
        Assert.Contains("Zweite Zeile", text.Text);
        Assert.Equal(text.Text.Length, text.CharCount);
        var start = text.Text.IndexOf("Welt", StringComparison.Ordinal);
        Assert.Equal("Welt", text.GetString(start, 4));
        Assert.Equal("Hallo Welt" + Environment.NewLine + "Zweite Zeile", text.GetString(0, text.CharCount).Trim());

        var box = text.CharBox(start);
        Assert.InRange(box.Y, 842 - 750 - 20, 842 - 750);
        Assert.InRange(box.Bottom, 842 - 750, 842 - 750 + 8);
        Assert.Equal(start, text.HitTest(box.Center));
        Assert.Equal(-1, text.HitTest(new PdfPoint(500, 500)));
        Assert.Equal(start, text.HitTest(new PdfPoint(box.Center.X, box.Y - 2), 5));

        var rects = text.GetRects(0, text.CharCount);
        Assert.Equal(2, rects.Count);
        Assert.True(rects[0].Width > 80);
        Assert.True(rects[1].Y > rects[0].Bottom - 1);
    }

    [Fact]
    public void Text_GetString_ExpandsLigaturesAndRemovesSoftHyphens()
    {
        int[] codePoints = ['O', 0xFB03, 'c', 'e', 0xAD, 'x', 0xA0, 'y', '\r', '\n', 'z', 0x1F600];
        var text = new PdfPageText(0, codePoints, new PdfRect[12], new bool[12]);
        Assert.Equal("Oﬃce­x y\r\nz�", text.Text);
        Assert.Equal(12, text.CharCount);
        Assert.Equal("Office" + "x y" + Environment.NewLine + "z\U0001F600", text.GetString(0, 12));
        Assert.Equal("ffi", text.GetString(1, 1));
    }

    [Fact]
    public void Search_FindsAllMatchesWithRects()
    {
        var pages = new[]
        {
            TestPdfs.A4(TestPdfs.TextAt(72, 750, 20, "Rechnung und rechnung") + TestPdfs.TextAt(72, 700, 20, "Abrechnung")),
            TestPdfs.A4(TestPdfs.TextAt(72, 750, 20, "Keine Treffer")),
            TestPdfs.A4(TestPdfs.TextAt(72, 750, 20, "RECHNUNG")),
        };
        using var file = PdfFile.Open(TestPdfs.Build(pages));

        var all = file.Search("rechnung", matchCase: false, wholeWord: false);
        Assert.Equal(new[] { 0, 0, 0, 2 }, all.Select(hit => hit.PageIndex));
        Assert.All(all, hit => Assert.NotEmpty(hit.Rects));

        var caseSensitive = file.Search("rechnung", matchCase: true, wholeWord: false);
        Assert.Equal(2, caseSensitive.Count);

        var wholeWord = file.Search("rechnung", matchCase: false, wholeWord: true);
        Assert.Equal(3, wholeWord.Count);

        var first = all[0];
        var text = file.GetText(0);
        Assert.Equal("Rechnung", text.GetString(first.Start, first.Count));
        Assert.InRange(first.Rects[0].X, 71, 75);

        Assert.Empty(file.Search("", false, false));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => file.Search("x", false, false, cancellation.Token));
    }
}
