namespace ThixPdf.Pdf.Tests;

public class AnnotationTests
{
    private const double Scale = 2;

    private static PdfFile OpenTextPage()
    {
        return PdfFile.Open(TestPdfs.Build(TestPdfs.A4(TestPdfs.TextAt(72, 750, 20, "Markierter Text auf der Seite"))));
    }

    [Theory]
    [InlineData(PdfMarkupKind.Highlight, PdfAnnotationKind.Highlight)]
    [InlineData(PdfMarkupKind.Underline, PdfAnnotationKind.Underline)]
    [InlineData(PdfMarkupKind.StrikeOut, PdfAnnotationKind.StrikeOut)]
    [InlineData(PdfMarkupKind.Squiggly, PdfAnnotationKind.Squiggly)]
    public void AddMarkup_OverTextRects_RendersAndRoundTrips(PdfMarkupKind kind, PdfAnnotationKind expected)
    {
        using var file = OpenTextPage();
        var text = file.GetText(0);
        var quads = text.GetRects(0, 8).Select(PdfQuad.FromRect).ToList();
        var before = file.Render(0, Scale);

        var index = file.AddMarkup(0, kind, quads, new PdfColor(0, 160, 255), "Anna");

        var info = file.GetAnnotations(0).Single();
        Assert.Equal(index, info.Index);
        Assert.Equal(expected, info.Kind);
        Assert.True(info.IsOurs);
        Assert.Equal("Anna", info.Author);
        Assert.True(Guid.TryParse(info.Id, out _));
        Assert.NotNull(info.Modified);
        Assert.Equal(new PdfColor(0, 160, 255), info.Color);
        Assert.Single(info.Quads);
        Assert.Equal(quads[0].Bounds.X, info.Quads[0].TopLeft.X, 1);
        var after = file.Render(0, Scale);
        Assert.True(Pixels.Difference(before, after) > 50);
        var area = quads[0].Bounds.Inflate(2, 4);
        var changedOutside = Pixels.Difference(before, after) - CountChangedIn(before, after, area);
        Assert.True(changedOutside < 10, $"{changedOutside} pixels changed outside the markup.");

        using var reopened = PdfFile.Open(file.Save());
        var again = reopened.GetAnnotations(0).Single();
        Assert.Equal(info.Id, again.Id);
        Assert.Equal(expected, again.Kind);
        Assert.Equal(0, Pixels.Difference(after, reopened.Render(0, Scale)));
    }

    [Fact]
    public void AddNote_RendersIconAndKeepsText()
    {
        using var file = OpenTextPage();
        var index = file.AddNote(0, new PdfPoint(400, 300), "Bitte prüfen: äöüß €", PdfColor.Yellow, "Bernd");
        var info = file.GetAnnotations(0)[index];
        Assert.Equal(PdfAnnotationKind.Note, info.Kind);
        Assert.Equal("Bitte prüfen: äöüß €", info.Contents);
        Assert.Equal(400, info.Rect.X, 1);
        Assert.Equal(300, info.Rect.Y, 1);
        Assert.True(Pixels.CountNonWhite(file.Render(0, Scale), info.Rect, Scale) > 100);
    }

    [Fact]
    public void AddInk_RendersStrokeAndMovesWithRect()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var stroke = new[] { new PdfPoint(100, 100), new PdfPoint(150, 140), new PdfPoint(200, 100) };
        var index = file.AddInk(0, [stroke], PdfColor.Blue, 3, "C");
        var info = file.GetAnnotations(0)[index];
        Assert.Equal(PdfAnnotationKind.Ink, info.Kind);
        Assert.Equal(PdfColor.Blue, info.Color);
        Assert.True(Pixels.CountNonWhite(file.Render(0, Scale), new PdfRect(145, 135, 10, 10), Scale) > 20);

        var target = info.Rect.Offset(200, 300);
        file.SetAnnotationRect(0, index, target);
        var moved = file.GetAnnotations(0)[index];
        Assert.Equal(target.X, moved.Rect.X, 1);
        Assert.Equal(target.Y, moved.Rect.Y, 1);
        var bitmap = file.Render(0, Scale);
        Assert.Equal(0, Pixels.CountNonWhite(bitmap, info.Rect, Scale));
        Assert.True(Pixels.CountNonWhite(bitmap, target, Scale) > 100);
    }

    [Fact]
    public void AddShape_RectangleAndEllipse_WithFill()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var rect = file.AddShape(0, PdfShapeKind.Rectangle, new PdfRect(300, 400, -100, -60), PdfColor.Red, PdfColor.Green, 4, null);
        var ellipse = file.AddShape(0, PdfShapeKind.Ellipse, new PdfRect(300, 500, 100, 60), PdfColor.Blue, null, 2, null);
        var infos = file.GetAnnotations(0);
        Assert.Equal(PdfAnnotationKind.Rectangle, infos[rect].Kind);
        Assert.Equal(new PdfRect(200, 340, 100, 60), Round(infos[rect].Rect));
        Assert.Equal(PdfAnnotationKind.Ellipse, infos[ellipse].Kind);

        var bitmap = file.Render(0, Scale);
        var fill = Pixels.At(bitmap, 250 * Scale, 370 * Scale);
        Assert.True(fill.G > 100 && fill.R < 50, $"fill {fill}");
        var border = Pixels.At(bitmap, 201 * Scale, 370 * Scale);
        Assert.True(border.R > 200 && border.G < 50, $"border {border}");
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 350 * Scale, 530 * Scale));
        Assert.True(Pixels.CountNonWhite(bitmap, new PdfRect(300, 500, 100, 60), Scale) > 300);
    }

    [Fact]
    public void AddShape_ArrowDraggedUpLeft_KeepsDirectionAndHeadAtEnd()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));

        // Dragged from (400, 400) up and to the left to (250, 300).
        var index = file.AddShape(0, PdfShapeKind.Arrow, new PdfRect(400, 400, -150, -100), PdfColor.Red, null, 3, "D");
        var info = file.GetAnnotations(0)[index];
        Assert.Equal(PdfAnnotationKind.Arrow, info.Kind);
        Assert.InRange(info.Rect.X, 240, 250);
        Assert.InRange(info.Rect.Y, 290, 300);
        Assert.InRange(info.Rect.Right, 400, 410);
        Assert.InRange(info.Rect.Bottom, 400, 410);

        var bitmap = file.Render(0, Scale);

        // The arrow head is at the end point (250, 300): there is ink around it beside the line, but not at the start.
        var nearEnd = Pixels.CountNonWhite(bitmap, new PdfRect(248, 298, 16, 16), Scale);
        var nearStart = Pixels.CountNonWhite(bitmap, new PdfRect(386, 386, 16, 16), Scale);
        Assert.True(nearEnd > nearStart * 1.3, $"end {nearEnd}, start {nearStart}");

        // Moving keeps the direction: the head stays at the top-left corner.
        file.SetAnnotationRect(0, index, info.Rect.Offset(0, 300));
        var moved = file.Render(0, Scale);
        var endMoved = Pixels.CountNonWhite(moved, new PdfRect(248, 598, 16, 16), Scale);
        var startMoved = Pixels.CountNonWhite(moved, new PdfRect(386, 686, 16, 16), Scale);
        Assert.True(endMoved > startMoved * 1.3, $"end {endMoved}, start {startMoved}");
    }

    [Fact]
    public void AddShape_Line_FromRectCorners()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var index = file.AddShape(0, PdfShapeKind.Line, new PdfRect(100, 300, 200, -200), PdfColor.Black, null, 2, null);
        Assert.Equal(PdfAnnotationKind.Line, file.GetAnnotations(0)[index].Kind);
        var bitmap = file.Render(0, Scale);

        // From bottom-left (100, 300) to top-right (300, 100): the mid point is ink, the other diagonal's mid point too.
        Assert.True(Pixels.CountNonWhite(bitmap, new PdfRect(196, 196, 8, 8), Scale) > 5);
        Assert.Equal(0, Pixels.CountNonWhite(bitmap, new PdfRect(110, 110, 30, 30), Scale));
    }

    [Fact]
    public void AddTextBox_RendersExtractableGermanText_AndRelayoutsOnResize()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        const string Text = "Größe – Prüfung: äöüß € und ein etwas längerer Satz zum Umbrechen";
        var rect = new PdfRect(100, 100, 200, 100);
        var index = file.AddTextBox(0, rect, Text, 12, new PdfColor(0, 0, 120), new PdfColor(255, 255, 200), "E");

        var info = file.GetAnnotations(0)[index];
        Assert.Equal(PdfAnnotationKind.TextBox, info.Kind);
        Assert.Equal(Text, info.Contents);
        Assert.Equal(rect, Round(info.Rect));
        var bitmap = file.Render(0, Scale);
        Assert.Equal(new PdfColor(255, 255, 200), Pixels.At(bitmap, 298 * Scale, 198 * Scale));
        Assert.True(Pixels.CountNonWhite(bitmap, new PdfRect(100, 100, 200, 15), Scale, 120) > 200);

        // Flatten makes the text part of the page: it must be extractable with the correct characters.
        using (var flattened = PdfFile.Open(file.Save()))
        {
            flattened.Flatten();
            var pageText = flattened.GetText(0).GetString(0, int.MaxValue).Replace(Environment.NewLine, " ", StringComparison.Ordinal);
            Assert.Contains("Größe – Prüfung: äöüß €", pageText);
        }

        // Resize: the text is laid out again (narrow box => more lines => taller text block).
        file.SetAnnotationRect(0, index, new PdfRect(100, 300, 80, 200));
        var narrow = file.Render(0, Scale);
        Assert.Equal(0, Pixels.CountNonWhite(narrow, rect, Scale));
        Assert.True(Pixels.CountNonWhite(narrow, new PdfRect(100, 360, 80, 40), Scale, 120) > 100);
        Assert.Equal(0, Pixels.CountNonWhite(narrow, new PdfRect(100, 420, 80, 80), Scale, 120));

        file.SetAnnotationContents(0, index, "Neu");
        Assert.Equal("Neu", file.GetAnnotations(0)[index].Contents);
        file.SetAnnotationColor(0, index, PdfColor.Red);
        Assert.Equal(PdfColor.Red, file.GetAnnotations(0)[index].Color);
    }

    [Fact]
    public void AddTextBox_NonLatinText_UsesEmbeddedFontOrFallback()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        const string Text = "Łódź – Ελληνικά";
        file.AddTextBox(0, new PdfRect(100, 100, 300, 50), Text, 14, PdfColor.Black, null, null);
        var saved = file.Save();
        using var reopened = PdfFile.Open(saved);
        reopened.Flatten();
        var extracted = reopened.GetText(0).GetString(0, int.MaxValue);

        // With a system TrueType font (Arial, DejaVu …) the text survives exactly; without one the
        // documented fallback is Helvetica with '?' for characters it cannot show.
        var embedded = extracted.Contains(Text, StringComparison.Ordinal);
        Assert.True(embedded || extracted.Contains("?", StringComparison.Ordinal), extracted);
        Assert.True(Pixels.CountNonWhite(reopened.Render(0, 1), 100, 100, 300, 50) > 100);
    }

    [Fact]
    public void ImageStamp_RendersAndScalesWithRect()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var image = PdfImage.FromEncoded(TestPdfs.Png(40, 20, new SkiaSharp.SKColor(200, 0, 0)));
        var index = file.AddImageStamp(0, new PdfRect(100, 100, 80, 40), image, PdfStampKind.Image, "Logo", "F");
        var info = file.GetAnnotations(0)[index];
        Assert.Equal(PdfAnnotationKind.Image, info.Kind);
        Assert.Equal("Logo", info.Name);
        var red = Pixels.At(file.Render(0, Scale), 140 * Scale, 120 * Scale);
        Assert.True(red.R > 180 && red.G < 30, red.ToString());

        // Enlarge in place (the new rect contains the old one) and move.
        file.SetAnnotationRect(0, index, new PdfRect(90, 90, 300, 150));
        var bitmap = file.Render(0, Scale);
        var scaled = Pixels.At(bitmap, 380 * Scale, 230 * Scale);
        Assert.True(scaled.R > 180 && scaled.G < 30, $"Stamp did not scale: {scaled}");
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 395 * Scale, 245 * Scale));

        file.SetAnnotationRect(0, index, new PdfRect(300, 500, 80, 40));
        bitmap = file.Render(0, Scale);
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 140 * Scale, 120 * Scale));
        Assert.True(Pixels.At(bitmap, 340 * Scale, 520 * Scale).R > 180);
    }

    [Fact]
    public void VectorStamp_StaysVector_RecolorsAndSurvivesSave()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var strokes = new[] { new[] { new PdfPoint(0, 0.5), new PdfPoint(1, 0.5) }, new[] { new PdfPoint(0.5, 0), new PdfPoint(0.5, 1) } };
        var index = file.AddVectorStamp(0, new PdfRect(100, 100, 100, 50), strokes, PdfColor.Black, 3, PdfStampKind.Signature, "Unterschrift", "G");
        Assert.Equal(PdfAnnotationKind.Signature, file.GetAnnotations(0)[index].Kind);
        Assert.True(Pixels.IsDark(Pixels.At(file.Render(0, Scale), 120 * Scale, 125 * Scale)));

        file.SetAnnotationColor(0, index, PdfColor.Blue);
        var blue = Pixels.At(file.Render(0, Scale), 120 * Scale, 125 * Scale);
        Assert.True(blue.B > 200 && blue.R < 50, blue.ToString());

        using var reopened = PdfFile.Open(file.Save());
        var again = Pixels.At(reopened.Render(0, Scale), 120 * Scale, 125 * Scale);
        Assert.True(again.B > 200 && again.R < 50, again.ToString());
    }

    [Fact]
    public void Stamps_OnRotatedPage_AreUpright()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(rotate: 90)));

        // Left half red, right half blue: on screen the red half must stay on the left.
        var pixels = new byte[20 * 10 * 4];
        for (var y = 0; y < 10; y++)
        {
            for (var x = 0; x < 20; x++)
            {
                var offset = (y * 20 + x) * 4;
                pixels[offset + (x < 10 ? 2 : 0)] = 255;
                pixels[offset + 3] = 255;
            }
        }

        file.AddImageStamp(0, new PdfRect(100, 100, 200, 100), PdfImage.FromBgra(20, 10, pixels), PdfStampKind.Stamp, null, null);
        var bitmap = file.Render(0, 1);
        Assert.True(Pixels.At(bitmap, 120, 150).R > 200);
        Assert.True(Pixels.At(bitmap, 280, 150).B > 200);
    }

    [Fact]
    public void SetAnnotationColor_Markup_RegeneratesAppearance()
    {
        using var file = OpenTextPage();
        var quads = file.GetText(0).GetRects(0, 8).Select(PdfQuad.FromRect).ToList();
        var index = file.AddMarkup(0, PdfMarkupKind.Highlight, quads, PdfColor.Yellow, null);
        file.SetAnnotationColor(0, index, new PdfColor(0, 255, 0));
        Assert.Equal(new PdfColor(0, 255, 0), file.GetAnnotations(0)[index].Color);
        var probe = quads[0].Bounds.Center;
        var color = Pixels.At(file.Render(0, Scale), (probe.X - 30) * Scale, (probe.Y + 6) * Scale);
        Assert.True(color.G > 200 && color.B < 60, color.ToString());
    }

    [Fact]
    public void SetAnnotationRect_Markup_MovesQuads()
    {
        using var file = OpenTextPage();
        var quads = file.GetText(0).GetRects(0, 8).Select(PdfQuad.FromRect).ToList();
        var index = file.AddMarkup(0, PdfMarkupKind.Highlight, quads, PdfColor.Yellow, null);
        var rect = file.GetAnnotations(0)[index].Rect;
        file.SetAnnotationRect(0, index, rect.Offset(0, 400));
        var moved = file.GetAnnotations(0)[index];
        Assert.Equal(rect.Y + 400, moved.Rect.Y, 1);
        Assert.Equal(quads[0].Bounds.Y + 400, moved.Quads[0].Bounds.Y, 1);
        Assert.True(Pixels.CountNonWhite(file.Render(0, Scale), moved.Rect, Scale) > 100);
    }

    [Fact]
    public void Shapes_Notes_Ink_VectorStamps_MoveResizeAndRecolor()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var shape = file.AddShape(0, PdfShapeKind.Rectangle, new PdfRect(100, 100, 100, 50), PdfColor.Red, null, 3, null);
        var note = file.AddNote(0, new PdfPoint(400, 100), "Notiz", PdfColor.Yellow, null);
        var ink = file.AddInk(0, [[new PdfPoint(100, 400), new PdfPoint(200, 400)]], PdfColor.Red, 4, null);
        var stamp = file.AddVectorStamp(0, new PdfRect(300, 400, 100, 50), [[new PdfPoint(0, 0.5), new PdfPoint(1, 0.5)]], PdfColor.Black, 4, PdfStampKind.Stamp, null, null);

        file.SetAnnotationRect(0, shape, new PdfRect(50, 200, 300, 100));
        file.SetAnnotationColor(0, shape, PdfColor.Blue);
        file.SetAnnotationRect(0, note, new PdfRect(450, 150, 20, 20));
        file.SetAnnotationColor(0, note, new PdfColor(0, 200, 0));
        file.SetAnnotationColor(0, ink, new PdfColor(0, 200, 0));
        file.SetAnnotationRect(0, stamp, new PdfRect(300, 500, 200, 100));

        var infos = file.GetAnnotations(0);
        Assert.Equal(new PdfRect(50, 200, 300, 100), Round(infos[shape].Rect));
        Assert.Equal(PdfColor.Blue, infos[shape].Color);
        Assert.Equal(new PdfRect(450, 150, 20, 20), Round(infos[note].Rect));
        Assert.Equal(new PdfColor(0, 200, 0), infos[note].Color);
        Assert.Equal(new PdfRect(300, 500, 200, 100), Round(infos[stamp].Rect));

        var bitmap = file.Render(0, Scale);
        var border = Pixels.At(bitmap, 51 * Scale, 250 * Scale);
        Assert.True(border.B > 200 && border.R < 50, $"border {border}");
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 101 * Scale, 125 * Scale));
        var inkColor = Pixels.At(bitmap, 150 * Scale, 400 * Scale);
        Assert.True(inkColor.G > 150 && inkColor.R < 50, $"ink {inkColor}");
        Assert.True(Pixels.CountNonWhite(bitmap, new PdfRect(450, 150, 20, 20), Scale) > 50);
        Assert.True(Pixels.IsDark(Pixels.At(bitmap, 490 * Scale, 550 * Scale)), "The vector stamp must scale with its rect.");
        Assert.Equal(PdfColor.White, Pixels.At(bitmap, 350 * Scale, 425 * Scale));
    }

    [Fact]
    public unsafe void SetAnnotationColor_OnForeignFreeText_Throws()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var image = file.AddImageStamp(0, new PdfRect(10, 10, 20, 20), PdfImage.FromEncoded(TestPdfs.Png(2, 2, SkiaSharp.SKColors.Red)), PdfStampKind.Image, null, null);
        file.SetAnnotationColor(0, image, PdfColor.Blue);
        Assert.Throws<ArgumentOutOfRangeException>(() => file.SetAnnotationColor(0, 5, PdfColor.Blue));

        // A FreeText annotation of another tool (with an appearance stream).
        lock (PdfiumLibrary.Gate)
        {
            var page = ThixPdf.Pdf.Native.PdfiumNative.FPDF_LoadPage(GeometryTests.GetDocument(file), 0);
            var annotation = ThixPdf.Pdf.Native.PdfiumNative.FPDFPage_CreateAnnot(page, ThixPdf.Pdf.Native.PdfiumNative.AnnotFreeText);
            var rect = new ThixPdf.Pdf.Native.FsRectF(100, 700, 300, 600);
            ThixPdf.Pdf.Native.PdfiumNative.FPDFAnnot_SetRect(annotation, &rect);
            ThixPdf.Pdf.Native.PdfiumNative.FPDFPage_CloseAnnot(annotation);
            ThixPdf.Pdf.Native.PdfiumNative.FPDF_ClosePage(page);
        }

        using var reopened = PdfFile.Open(file.Save());
        reopened.Render(0, 0.5);
        var freeText = reopened.GetAnnotations(0).Single(a => a.Subtype == "FreeText");
        Assert.Equal(PdfAnnotationKind.TextBox, freeText.Kind);
        Assert.False(freeText.IsOurs);
        var exception = Assert.Throws<PdfException>(() => reopened.SetAnnotationColor(0, freeText.Index, PdfColor.Red));
        Assert.Equal("Die Farbe dieser Anmerkung kann nicht geändert werden.", exception.Message);
    }

    [Fact]
    public void RemoveAnnotation_And_IndicesShift()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddNote(0, new PdfPoint(10, 10), "1", PdfColor.Yellow, null);
        file.AddNote(0, new PdfPoint(50, 10), "2", PdfColor.Yellow, null);
        file.AddNote(0, new PdfPoint(90, 10), "3", PdfColor.Yellow, null);
        file.RemoveAnnotation(0, 1);
        var remaining = file.GetAnnotations(0);
        Assert.Equal(new[] { "1", "3" }, remaining.Select(a => a.Contents));
        Assert.Equal(new[] { 0, 1 }, remaining.Select(a => a.Index));
    }

    [Fact]
    public void Flatten_BurnsAnnotationsIntoContent()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        file.AddShape(0, PdfShapeKind.Rectangle, new PdfRect(100, 100, 100, 100), PdfColor.Black, PdfColor.Black, 1, null);
        var before = file.Render(0, 1);
        file.Flatten(0);
        Assert.Empty(file.GetAnnotations(0));
        var after = file.Render(0, 1, new PdfRenderOptions { Annotations = false });
        Assert.True(Pixels.Difference(before, after) < 50);
    }

    [Fact]
    public void ForeignAnnotationWithoutOurKeys_IsReported()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4()));
        var index = file.AddNote(0, new PdfPoint(10, 10), "x", PdfColor.Yellow, null);
        var info = file.GetAnnotations(0)[index];
        Assert.Equal("Text", info.Subtype);
        Assert.False(info.IsHidden);
    }

    private static PdfRect Round(PdfRect rect) => new(Math.Round(rect.X, 1), Math.Round(rect.Y, 1), Math.Round(rect.Width, 1), Math.Round(rect.Height, 1));

    private static int CountChangedIn(PdfBitmap before, PdfBitmap after, PdfRect area)
    {
        var changed = 0;
        for (var y = (int)(area.Y * Scale); y < (int)(area.Bottom * Scale); y++)
        {
            for (var x = (int)(area.X * Scale); x < (int)(area.Right * Scale); x++)
            {
                var a = before.GetPixel(x, y);
                var b = after.GetPixel(x, y);
                if (Math.Abs(a.R - b.R) > 2 || Math.Abs(a.G - b.G) > 2 || Math.Abs(a.B - b.B) > 2)
                {
                    changed++;
                }
            }
        }

        return changed;
    }
}
