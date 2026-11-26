using SkiaSharp;

namespace ThixPdf.Pdf.Tests;

/// <summary>Elements: text frames and pictures written into the page content and found again (also after saving and opening).</summary>
public class ElementTests
{
    private const double Scale = 2;

    private static readonly PdfTextStyle Body = new() { Size = 14 };

    private static PdfTextFrame Frame(string text, PdfTextAlign align = PdfTextAlign.Left) => PdfTextFrame.FromPlainText(text, Body, align);

    private static string AllText(PdfFile file, int page = 0) => file.GetText(page).GetString(0, int.MaxValue);

    private static PdfImage BluePng() => PdfImage.FromEncoded(TestPdfs.Png(20, 10, new SKColor(0, 0, 255)));

    private static PdfImage GreenJpeg() => PdfImage.FromEncoded(TestPdfs.Jpeg(40, 20, new SKColor(0, 160, 0)));

    private static void AssertRect(PdfRect expected, PdfRect actual, double precision = 0.05)
    {
        Assert.Equal(expected.X, actual.X, precision);
        Assert.Equal(expected.Y, actual.Y, precision);
        Assert.Equal(expected.Width, actual.Width, precision);
        Assert.Equal(expected.Height, actual.Height, precision);
    }

    [Fact]
    public void TextFrame_IsRealText_FoundBySearch_AndReadBack()
    {
        using var file = PdfFile.Open(TestPdfs.SimpleText("Vorhanden"));
        var frame = Frame("Größe Prüfung äöüß €\nZweite Zeile");
        var rect = new PdfRect(72, 100, 300, 20);
        var id = file.AddTextFrame(0, rect, frame);

        var element = Assert.Single(file.GetElements(0));
        Assert.Equal(id, element.Id);
        Assert.Equal(PdfElementKind.TextFrame, element.Kind);
        Assert.Equal(0, element.PageIndex);
        Assert.Equal(0, element.Rotation);
        Assert.Equal("Größe Prüfung äöüß € Zweite Zeile", element.Name);

        // As wide as placed, higher because the text needs it.
        var layout = PdfTextFrameLayout.Create(frame, 300);
        AssertRect(new PdfRect(72, 100, 300, layout.ContentHeight), element.Rect);

        var text = AllText(file);
        Assert.Contains("Vorhanden", text);
        Assert.Contains("Größe Prüfung äöüß €", text);
        Assert.Contains("Zweite Zeile", text);
        Assert.Single(file.Search("Zweite Zeile", false, false));

        // Where the layout says: the first character's box starts at the first CharX.
        var page = file.GetText(0);
        var index = page.Text.IndexOf('G', StringComparison.Ordinal);
        Assert.Equal(72 + layout.Lines[0].Segments[0].X, page.CharBox(index).X, 0.6);

        var read = file.GetTextFrame(0, id);
        Assert.Equal(frame.PlainText, read.PlainText);
        Assert.Equal(frame.Padding, read.Padding);
        Assert.Equal(Body, read.Paragraphs[0].Runs[0].Style);
        Assert.Equal(Body, read.Paragraphs[0].Style);
    }

    [Theory]
    [InlineData(PdfSaveMode.Full)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Elements_SurviveSaveAndOpen(PdfSaveMode mode)
    {
        byte[] saved;
        string frameId;
        string imageId;
        PdfTextFrame frame;
        using (var file = PdfFile.Open(TestPdfs.SimpleText("Original")))
        {
            frame = new PdfTextFrame
            {
                Paragraphs =
                [
                    new PdfParagraph { Runs = [new PdfTextRun("Fett ", Body with { Bold = true }), new PdfTextRun("kursiv (Klammern) \\ \"Zitat\"", Body with { Italic = true, Color = PdfColor.Red })], Align = PdfTextAlign.Center },
                    new PdfParagraph { Runs = [new PdfTextRun("Punkt", Body with { Family = PdfFontFamily.Serif, Underline = true })], List = PdfListStyle.Bullet, SpaceBefore = 6, LineSpacing = 1.5 },
                    new PdfParagraph { Style = Body with { Size = 20 } },
                ],
                Padding = 4,
                Fill = PdfColor.Yellow,
                Border = PdfColor.Blue,
                BorderWidth = 2,
            };
            frameId = file.AddTextFrame(0, new PdfRect(50, 300, 250, 120), frame);
            imageId = file.AddImage(0, new PdfRect(350, 300, 100, 50), BluePng(), "Logo äöü.png");
            saved = file.Save(mode);
        }

        using var reopened = PdfFile.Open(saved);
        var elements = reopened.GetElements(0);
        Assert.Equal(new[] { frameId, imageId }, elements.Select(e => e.Id));
        Assert.Equal(new[] { PdfElementKind.TextFrame, PdfElementKind.Image }, elements.Select(e => e.Kind));
        AssertRect(new PdfRect(50, 300, 250, 120), elements[0].Rect);
        AssertRect(new PdfRect(350, 300, 100, 50), elements[1].Rect);
        Assert.Equal("Logo äöü.png", elements[1].Name);

        var read = reopened.GetTextFrame(0, frameId);
        Assert.Equal(frame.Paragraphs.Count, read.Paragraphs.Count);
        for (var i = 0; i < frame.Paragraphs.Count; i++)
        {
            var (expected, actual) = (frame.Paragraphs[i], read.Paragraphs[i]);
            Assert.Equal(expected.Runs, actual.Runs);
            Assert.Equal(expected with { Runs = [] }, actual with { Runs = [] });
        }

        Assert.Equal(frame with { Paragraphs = [] }, read with { Paragraphs = [] });
        Assert.Contains("kursiv (Klammern) \\ \"Zitat\"", AllText(reopened));

        // The frame's fill is drawn behind the text, the picture where it was placed.
        var bitmap = reopened.Render(0, Scale);
        var fill = Pixels.At(bitmap, 55 * Scale, 410 * Scale);
        Assert.True(fill.R > 200 && fill.G > 200 && fill.B < 60, fill.ToString());
        Assert.True(Pixels.At(bitmap, 400 * Scale, 325 * Scale).B > 200);
    }

    [Fact]
    public void TextFrame_CanBeChangedMovedAndRemoved_ReopenedPagesStayIntact()
    {
        var content = TestPdfs.TextAt(72, 750, 14, "Seiteninhalt");
        byte[] saved;
        string id;
        using (var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(content))))
        {
            id = file.AddTextFrame(0, new PdfRect(72, 200, 200, 30), Frame("Erster Text"));
            saved = file.Save();
        }

        using var reopened = PdfFile.Open(saved);
        reopened.SetTextFrame(0, id, Frame("Neuer Text mit mehr Worten, die umbrechen"));
        var text = AllText(reopened);
        Assert.DoesNotContain("Erster", text);
        Assert.Contains("Neuer Text", text);
        Assert.Contains("Seiteninhalt", text);
        var element = Assert.Single(reopened.GetElements(0));
        Assert.Equal(id, element.Id);
        Assert.Equal(72, element.Rect.X, 0.05);
        Assert.Equal(200, element.Rect.Y, 0.05);
        Assert.True(element.Rect.Height > 30);

        // Moving: the text follows; a narrower frame wraps more.
        reopened.SetElementRect(0, id, new PdfRect(300, 500, 100, 20));
        element = Assert.Single(reopened.GetElements(0));
        Assert.Equal(300, element.Rect.X, 0.05);
        Assert.Equal(100, element.Rect.Width, 0.05);
        var page = reopened.GetText(0);
        var first = page.CharBox(page.Text.IndexOf("Neuer", StringComparison.Ordinal));
        Assert.InRange(first.X, 300, 305);
        Assert.InRange(first.Y, 498, 520);
        var expected = PdfTextFrameLayout.Create(Frame("Neuer Text mit mehr Worten, die umbrechen"), 100);
        Assert.Equal(expected.ContentHeight, element.Rect.Height, 0.05);

        using var again = PdfFile.Open(reopened.Save());
        Assert.Contains("Seiteninhalt", AllText(again));
        again.RemoveElement(0, id);
        Assert.Empty(again.GetElements(0));
        Assert.DoesNotContain("Neuer", AllText(again));
        Assert.Contains("Seiteninhalt", AllText(again));
        Assert.Throws<ArgumentException>(() => again.RemoveElement(0, id));
    }

    [Fact]
    public void EmptyTextFrame_IsKeptAsElement()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var id = file.AddTextFrame(0, new PdfRect(100, 100, 200, 50), new PdfTextFrame());
        using var reopened = PdfFile.Open(file.Save());
        var element = Assert.Single(reopened.GetElements(0));
        Assert.Equal(id, element.Id);
        AssertRect(new PdfRect(100, 100, 200, 50), element.Rect);
        Assert.Equal(0, Pixels.CountNonWhite(reopened.Render(0, 1), element.Rect));
    }

    [Fact]
    public void Images_AreElements_MovedResizedDuplicatedRemoved()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(), TestPdfs.A4()));
        var png = file.AddImage(0, new PdfRect(100, 100, 100, 50), BluePng(), "blau.png");
        var jpeg = file.AddImage(0, new PdfRect(300, 100, 100, 50), GreenJpeg(), "grün.jpg");
        Assert.NotEqual(png, jpeg);

        file.SetElementRect(0, png, new PdfRect(100, 400, 200, 100));
        AssertRect(new PdfRect(100, 400, 200, 100), file.GetElements(0).Single(e => e.Id == png).Rect);
        var bitmap = file.Render(0, Scale);
        Assert.True(Pixels.At(bitmap, 290 * Scale, 490 * Scale).B > 200);
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 150 * Scale, 125 * Scale));

        var copy = file.DuplicateElement(0, png, 1, new PdfRect(10, 10, 50, 50));
        var jpegCopy = file.DuplicateElement(0, jpeg, 0, new PdfRect(300, 600, 100, 50));
        Assert.Equal("blau.png", file.GetElements(1).Single().Name);
        Assert.Equal(copy, file.GetElements(1).Single().Id);
        Assert.Equal(3, file.GetElements(0).Count);
        Assert.True(Pixels.At(file.Render(1, Scale), 35 * Scale, 35 * Scale).B > 200);
        var green = Pixels.At(file.Render(0, Scale), 350 * Scale, 625 * Scale);
        Assert.True(green.G > 120 && green.R < 60, green.ToString());

        var saved = file.Save();
        Assert.True(saved.AsSpan().IndexOf(TestPdfs.Jpeg(40, 20, new SKColor(0, 160, 0)).AsSpan(0, 64)) >= 0);
        using var reopened = PdfFile.Open(saved);
        reopened.RemoveElement(0, jpegCopy);
        Assert.Equal(new[] { png, jpeg }, reopened.GetElements(0).Select(e => e.Id));
        Assert.Equal(PdfColor.White, Pixels.At(reopened.Render(0, Scale), 350 * Scale, 625 * Scale));
    }

    [Fact]
    public void DuplicateAndOrder_KeepThePicturesTransparency()
    {
        // Left half transparent, right half red; on a black page.
        using var bitmap = new SKBitmap(20, 20, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (var y = 0; y < 20; y++)
        {
            for (var x = 0; x < 20; x++)
            {
                bitmap.SetPixel(x, y, x < 10 ? SKColors.Transparent : new SKColor(255, 0, 0));
            }
        }

        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var black = TestPdfs.FilledRect(0, 0, 595, 842, "0 0 0");
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(black)));
        var id = file.AddImage(0, new PdfRect(100, 100, 200, 200), PdfImage.FromEncoded(encoded.ToArray()));
        var copy = file.DuplicateElement(0, id, 0, new PdfRect(100, 400, 200, 200));
        file.SetElementOrder(0, id, PdfElementOrder.Front);
        using var reopened = PdfFile.Open(file.Save());
        var render = reopened.Render(0, 1);
        foreach (var top in new[] { 100, 400 })
        {
            Assert.True(Pixels.IsDark(Pixels.At(render, 150, top + 100)), $"transparent half at {top}");
            var red = Pixels.At(render, 250, top + 100);
            Assert.True(red.R > 200 && red.G < 50, $"red half at {top}: {red}");
        }

        Assert.Equal(new[] { copy, id }, reopened.GetElements(0).Select(e => e.Id));
    }

    [Fact]
    public void DuplicateTextFrame_CopiesTheText()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(), TestPdfs.A4(rotate: 90)));
        var id = file.AddTextFrame(0, new PdfRect(72, 72, 200, 20), Frame("Kopiervorlage"));
        var copy = file.DuplicateElement(0, id, 0, new PdfRect(72, 300, 200, 20));
        var other = file.DuplicateElement(0, id, 1, new PdfRect(50, 50, 200, 20));
        Assert.Equal(new[] { id, copy }, file.GetElements(0).Select(e => e.Id));
        Assert.Equal(2, file.Search("Kopiervorlage", false, false).Count(hit => hit.PageIndex == 0));

        // On the rotated page the copy reads upright for its reader.
        var text = file.GetText(1);
        Assert.Contains("Kopiervorlage", text.Text);
        Assert.True(text.CharBox(1).X > text.CharBox(0).X);
        Assert.Equal(text.CharBox(0).Y, text.CharBox(1).Y, 0);
        Assert.Equal(0, file.GetElements(1).Single(e => e.Id == other).Rotation);
    }

    [Fact]
    public void Order_FrontAndBack_AmongElements()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var blue = file.AddImage(0, new PdfRect(100, 100, 100, 100), BluePng());
        var green = file.AddImage(0, new PdfRect(150, 150, 100, 100), GreenJpeg());
        Assert.Equal(new[] { blue, green }, file.GetElements(0).Select(e => e.Id));
        Assert.True(Pixels.At(file.Render(0, Scale), 175 * Scale, 175 * Scale).G > 100);

        file.SetElementOrder(0, blue, PdfElementOrder.Front);
        Assert.Equal(new[] { green, blue }, file.GetElements(0).Select(e => e.Id));
        Assert.True(Pixels.At(file.Render(0, Scale), 175 * Scale, 175 * Scale).B > 200);

        file.SetElementOrder(0, blue, PdfElementOrder.Back);
        Assert.Equal(new[] { blue, green }, file.GetElements(0).Select(e => e.Id));

        using var reopened = PdfFile.Open(file.Save());
        Assert.Equal(new[] { blue, green }, reopened.GetElements(0).Select(e => e.Id));
        var pixel = Pixels.At(reopened.Render(0, Scale), 175 * Scale, 175 * Scale);
        Assert.True(pixel.G > 100 && pixel.B < 100, pixel.ToString());
        AssertRect(new PdfRect(100, 100, 100, 100), reopened.GetElements(0)[0].Rect);
    }

    [Fact]
    public void Order_Back_GoesBehindThePagesOwnContent()
    {
        var content = TestPdfs.FilledRect(0, 0, 595, 842, "0 0 0") + TestPdfs.TextAt(72, 750, 14, "Eigener Inhalt");
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(content)));
        var frame = file.AddTextFrame(0, new PdfRect(100, 100, 200, 50), new PdfTextFrame { Fill = PdfColor.Red, Paragraphs = [new PdfParagraph()] });
        Assert.True(Pixels.At(file.Render(0, Scale), 150 * Scale, 125 * Scale).R > 200);

        file.SetElementOrder(0, frame, PdfElementOrder.Back);
        Assert.True(Pixels.IsDark(Pixels.At(file.Render(0, Scale), 150 * Scale, 125 * Scale)));
        Assert.Equal(frame, file.GetElements(0).Single().Id);
        Assert.Contains("Eigener Inhalt", AllText(file));

        // A second element behind joins the first one's content stream (the page's own content is not written anew).
        var image = file.AddImage(0, new PdfRect(300, 300, 50, 50), BluePng());
        file.SetElementOrder(0, image, PdfElementOrder.Back);
        Assert.Equal(new[] { image, frame }, file.GetElements(0).Select(e => e.Id));
        Assert.True(Pixels.IsDark(Pixels.At(file.Render(0, Scale), 325 * Scale, 325 * Scale)));

        using var reopened = PdfFile.Open(file.Save());
        Assert.Equal(new[] { image, frame }, reopened.GetElements(0).Select(e => e.Id));
        Assert.True(Pixels.IsDark(Pixels.At(reopened.Render(0, Scale), 150 * Scale, 125 * Scale)));
        reopened.SetElementOrder(0, frame, PdfElementOrder.Front);
        Assert.True(Pixels.At(reopened.Render(0, Scale), 150 * Scale, 125 * Scale).R > 200);
    }

    [Fact]
    public void ElementOperations_NeverRewriteThePagesOwnContent()
    {
        // PDFium cannot write inline images: if the page's own stream were generated anew, the red square would be gone.
        var inlineImage = "q 100 0 0 100 50 600 cm BI /W 2 /H 2 /CS /RGB /BPC 8 ID ÿ\0\0ÿ\0\0ÿ\0\0ÿ\0\0 EI Q\n";
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(inlineImage)));
        bool RedSquare(PdfFile f) => Pixels.At(f.Render(0, 1), 100, 192).R > 200 && Pixels.At(f.Render(0, 1), 100, 192).G < 50;
        Assert.True(RedSquare(file));

        var frame = file.AddTextFrame(0, new PdfRect(300, 300, 100, 20), Frame("Rahmen"));
        var image = file.AddImage(0, new PdfRect(300, 400, 50, 50), BluePng());
        file.SetElementOrder(0, image, PdfElementOrder.Back);
        file.SetElementOrder(0, frame, PdfElementOrder.Back);
        file.SetTextFrame(0, frame, Frame("Anders"));
        file.SetElementRect(0, image, new PdfRect(300, 500, 50, 50));
        file.SetElementOrder(0, image, PdfElementOrder.Front);
        file.SetWatermark(new PdfWatermark { Text = "ENTWURF", BehindContent = true });
        file.SetHeaderFooter(new PdfHeaderFooter { FooterCenter = "Seite {page}" });
        file.RemoveElement(0, frame);
        Assert.True(RedSquare(file));

        using var reopened = PdfFile.Open(file.Save());
        Assert.True(RedSquare(reopened));
        reopened.RemoveWatermark();
        reopened.RemoveHeaderFooter();
        reopened.RemoveElement(0, image);
        Assert.Empty(reopened.GetElements(0));
        using var last = PdfFile.Open(reopened.Save(PdfSaveMode.Incremental));
        Assert.True(RedSquare(last));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void TextFrame_OnRotatedPage_ReadsUpright_AndKeepsItsPlaceWhenThePageTurns(int rotation)
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(rotate: rotation)));
        var rect = new PdfRect(60, 80, 260, 30);
        var id = file.AddTextFrame(0, rect, Frame("Aufrecht lesbar"));
        var element = Assert.Single(file.GetElements(0));
        Assert.Equal(0, element.Rotation);
        Assert.Equal(rect.X, element.Rect.X, 0.05);
        Assert.Equal(rect.Y, element.Rect.Y, 0.05);
        Assert.Equal(rect.Width, element.Rect.Width, 0.05);

        var text = file.GetText(0);
        Assert.Contains("Aufrecht lesbar", text.Text);
        Assert.True(text.CharBox(1).X > text.CharBox(0).X);
        Assert.Equal(text.CharBox(0).Y, text.CharBox(1).Y, 0);
        Assert.InRange(text.CharBox(0).X, 60, 64);

        // The page turns by 90°: the frame turns with the paper.
        file.RotatePages([0], 90);
        var turned = Assert.Single(file.GetElements(0));
        Assert.Equal(90, turned.Rotation);
        Assert.Equal(element.Rect.Width, turned.Rect.Height, 0.05);
        Assert.Equal(element.Rect.Height, turned.Rect.Width, 0.05);
        text = file.GetText(0);
        Assert.True(text.CharBox(1).Y > text.CharBox(0).Y);

        // Resizing on the turned page keeps the orientation on the paper: the frame's width is the rectangle's height now.
        file.SetElementRect(0, id, new PdfRect(turned.Rect.X, turned.Rect.Y, turned.Rect.Width, 300));
        var resized = Assert.Single(file.GetElements(0));
        Assert.Equal(300, resized.Rect.Height, 0.05);
        Assert.Equal(90, resized.Rotation);
        using var reopened = PdfFile.Open(file.Save());
        Assert.Equal(90, reopened.GetElements(0).Single().Rotation);
        Assert.Contains("Aufrecht lesbar", AllText(reopened));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Image_OnRotatedPage_FillsItsRect(int rotation)
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(rotate: rotation)));
        var id = file.AddImage(0, new PdfRect(100, 100, 120, 60), BluePng());
        AssertRect(new PdfRect(100, 100, 120, 60), file.GetElements(0).Single().Rect);
        var bitmap = file.Render(0, Scale);
        Assert.True(Pixels.At(bitmap, 105 * Scale, 105 * Scale).B > 200);
        Assert.True(Pixels.At(bitmap, 215 * Scale, 155 * Scale).B > 200);
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 225 * Scale, 130 * Scale));

        file.SetElementRect(0, id, new PdfRect(200, 300, 60, 120));
        bitmap = file.Render(0, Scale);
        Assert.True(Pixels.At(bitmap, 255 * Scale, 415 * Scale).B > 200);
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 105 * Scale, 105 * Scale));
    }

    [Fact]
    public void Elements_OnACroppedPage_AndOnImportedPages()
    {
        var cropped = new TestPdfs.Page([0, 0, 600, 800], TestPdfs.TextAt(150, 600, 12, "Beschnitten"), [100, 50, 500, 750], 90);
        using var file = PdfFile.Open(TestPdfs.Build(cropped));
        var rect = new PdfRect(40, 30, 200, 20);
        var id = file.AddTextFrame(0, rect, Frame("Im Ausschnitt"));
        Assert.Equal(rect.X, file.GetElements(0).Single().Rect.X, 0.05);
        Assert.Equal(rect.Y, file.GetElements(0).Single().Rect.Y, 0.05);
        var text = file.GetText(0);
        Assert.InRange(text.CharBox(text.Text.IndexOf("Im", StringComparison.Ordinal)).X, 40, 44);

        // Imported into another document, the element comes along and stays editable.
        using var target = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        target.ImportPages(file, null, 1);
        var element = target.GetElements(1).Single();
        Assert.Equal(id, element.Id);
        target.SetTextFrame(1, id, Frame("Importiert"));
        Assert.Contains("Importiert", AllText(target, 1));
        Assert.Contains("Beschnitten", AllText(target, 1));
    }

    [Fact]
    public void SeveralElements_HaveUniqueIds_AndOldApisStillWork()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var ids = Enumerable.Range(0, 12).Select(i => file.AddTextFrame(0, new PdfRect(50, 40 + i * 60, 300, 20), Frame($"Rahmen {i}"))).ToList();
        file.AddText(0, new PdfRect(400, 100, 150, 40), "Ohne Element", 12, PdfColor.Black);
        file.AddPageNumbers([0], "Seite {page}", PdfPagePosition.BottomCenter, 9, PdfColor.Black);
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(ids, file.GetElements(0).Select(e => e.Id));
        Assert.Contains("Ohne Element", AllText(file));
        Assert.Contains("Rahmen 11", AllText(file));
    }

    [Fact]
    public void Justify_IsWrittenAtTheLayoutsPositions()
    {
        var frame = PdfTextFrame.FromPlainText("Blocksatz verteilt die Wörter gleichmäßig über die ganze Breite der Zeile hinweg", Body, PdfTextAlign.Justify) with { Padding = 0 };
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddTextFrame(0, new PdfRect(100, 100, 200, 20), frame);
        var layout = PdfTextFrameLayout.Create(frame, 200);
        Assert.True(layout.Lines.Count > 1);
        var page = file.GetText(0);
        var segment = layout.Lines[0].Segments[0];
        var lastWordStart = segment.Text.TrimEnd().LastIndexOf(' ') + 1;
        var index = page.Text.IndexOf(segment.Text[lastWordStart..].TrimEnd(), StringComparison.Ordinal);
        Assert.Equal(100 + segment.CharX[lastWordStart], page.CharBox(index).X, 0.6);
        Assert.Equal(300, page.CharBox(index + segment.Text.TrimEnd().Length - lastWordStart - 1).Right, 0.8);
    }

    [Fact]
    public void FallbackCharacters_AreWrittenWithTheSystemFont()
    {
        const string Text = "Łódź – Ελλάδα";
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddTextFrame(0, new PdfRect(72, 72, 400, 30), Frame(Text));
        var layout = PdfTextFrameLayout.Create(Frame(Text), 400);
        using var reopened = PdfFile.Open(file.Save());
        var extracted = AllText(reopened);
        if (!layout.Lines[0].Segments.Any(s => s.IsEmbeddedFont))
        {
            Assert.Contains("?", extracted);
            return;
        }

        Assert.Contains(Text, extracted);
        var page = reopened.GetText(0);
        var lambda = page.Text.IndexOf('λ');
        var segment = layout.Lines[0].Segments.First(s => s.Text.Contains('λ'));
        Assert.Equal(72 + segment.CharX[segment.Text.IndexOf('λ')], page.CharBox(lambda).X, 1);
    }

    [Fact]
    public void Arguments_AreChecked()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        Assert.Throws<ArgumentException>(() => file.AddTextFrame(0, new PdfRect(10, 10, 0, 10), Frame("x")));
        Assert.Throws<ArgumentOutOfRangeException>(() => file.AddTextFrame(0, new PdfRect(10, 10, 100, 10), Frame("x") with { Paragraphs = [new PdfParagraph { Style = Body with { Size = 0 } }] }));
        Assert.Throws<ArgumentException>(() => file.AddImage(0, PdfRect.Empty, BluePng()));
        Assert.Throws<ArgumentException>(() => file.GetTextFrame(0, "fehlt"));
        var image = file.AddImage(0, new PdfRect(10, 10, 10, 10), BluePng());
        Assert.Throws<ArgumentException>(() => file.GetTextFrame(0, image));
    }
}
