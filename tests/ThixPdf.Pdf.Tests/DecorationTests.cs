namespace ThixPdf.Pdf.Tests;

/// <summary>The watermark and header/footer: set, read, replaced, removed, kept up to date when pages change; other programs' watermarks.</summary>
public class DecorationTests
{
    private static string AllText(PdfFile file, int page) => file.GetText(page).GetString(0, int.MaxValue).Replace(Environment.NewLine, " ", StringComparison.Ordinal);

    private static byte[] Pages(int count, int rotate = 0) => TestPdfs.Build(Enumerable.Range(0, count).Select(i => TestPdfs.A4(TestPdfs.TextAt(72, 750, 12, $"Inhalt {i + 1}"), rotate)).ToArray());

    private static void AssertWatermark(PdfWatermark expected, PdfWatermark? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected with { Pages = null }, actual with { Pages = null });
        Assert.Equal(expected.Pages, actual.Pages);
    }

    [Fact]
    public void Watermark_IsSetReadReplacedAndRemoved()
    {
        using var file = PdfFile.Open(Pages(3));
        Assert.Null(file.GetWatermark());
        var watermark = new PdfWatermark { Text = "ENTWURF\nVertraulich – äöü", Color = new PdfColor(255, 0, 0, 128), FontSize = 50, Rotation = 30 };
        file.SetWatermark(watermark);
        AssertWatermark(watermark, file.GetWatermark());
        for (var page = 0; page < 3; page++)
        {
            var element = file.GetElements(page).Single();
            Assert.Equal(PdfElementKind.Watermark, element.Kind);
            Assert.Equal("ENTWURF Vertraulich – äöü", element.Name);
            Assert.InRange(element.Rect.Center.X, 277, 318);
            Assert.InRange(element.Rect.Center.Y, 400, 442);
            Assert.Contains("ENTWURF", AllText(file, page));
            Assert.Contains("Vertraulich – äöü", AllText(file, page));
            Assert.Contains($"Inhalt {page + 1}", AllText(file, page));
        }

        Assert.Equal(3, file.GetElements(0).Concat(file.GetElements(1)).Concat(file.GetElements(2)).Select(e => e.Id).Distinct().Count());

        // Replacing keeps one watermark per page.
        var replacement = new PdfWatermark { Text = "KOPIE", Family = PdfFontFamily.Serif, Bold = false };
        file.SetWatermark(replacement);
        Assert.DoesNotContain("ENTWURF", AllText(file, 1));
        Assert.Contains("KOPIE", AllText(file, 1));
        Assert.Single(file.GetElements(1));
        AssertWatermark(replacement, file.GetWatermark());

        using var reopened = PdfFile.Open(file.Save());
        AssertWatermark(replacement, reopened.GetWatermark());
        Assert.False(reopened.HasOtherWatermark());
        Assert.Equal(3, reopened.RemoveWatermark());
        Assert.Null(reopened.GetWatermark());
        Assert.DoesNotContain("KOPIE", AllText(reopened, 0));
        Assert.Contains("Inhalt 1", AllText(reopened, 0));
        Assert.Empty(reopened.GetElements(0));
        Assert.Equal(0, reopened.RemoveWatermark());
    }

    [Fact]
    public void Watermark_IsTransparentRotatedAndCentred()
    {
        var black = TestPdfs.FilledRect(0, 0, 595, 842, "0 0 0");
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(black), TestPdfs.A4(rotate: 90)));
        file.SetWatermark(new PdfWatermark { Text = "ENTWURF", FontSize = 60, Color = new PdfColor(255, 0, 0, 128), Rotation = 45 });
        var bitmap = file.Render(0, 1);
        var count = 0;
        for (var y = 300; y < 540; y += 2)
        {
            for (var x = 150; x < 450; x += 2)
            {
                var c = bitmap.GetPixel(x, y);
                count += c.R is > 100 and < 160 && c.G < 20 ? 1 : 0;
            }
        }

        Assert.True(count > 50, $"semi-transparent red pixels: {count}");

        // On the turned page it reads for its reader: rising from lower left to upper right, centred on the displayed page.
        var text = file.GetText(1);
        var info = file.GetPageInfo(1);
        var first = text.CharBox(text.Text.IndexOf('E'));
        var last = text.CharBox(text.Text.LastIndexOf('F'));
        Assert.True(first.X < last.X && first.Y > last.Y);
        var element = file.GetElements(1).Single();
        Assert.Equal(info.Width / 2, element.Rect.Center.X, 3.0);
        Assert.Equal(info.Height / 2, element.Rect.Center.Y, 3.0);
    }

    [Fact]
    public void Watermark_BehindContent_IsCoveredByThePage()
    {
        var black = TestPdfs.FilledRect(0, 0, 595, 842, "0 0 0");
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(black)));
        var watermark = new PdfWatermark { Text = "HINTEN", FontSize = 120, Color = new PdfColor(255, 0, 0), Rotation = 0, BehindContent = true };
        file.SetWatermark(watermark);
        var rect = file.GetElements(0).Single().Rect;
        Assert.Equal(0, CountRed(file.Render(0, 1), rect));
        Assert.Contains("HINTEN", AllText(file, 0));

        file.SetWatermark(watermark with { BehindContent = false });
        Assert.True(CountRed(file.Render(0, 1), rect) > 100);

        var id = file.GetElements(0).Single().Id;
        file.SetElementOrder(0, id, PdfElementOrder.Back);
        Assert.True(file.GetWatermark()!.BehindContent);
        Assert.Equal(0, CountRed(file.Render(0, 1), rect));

        using var reopened = PdfFile.Open(file.Save());
        Assert.Equal(0, CountRed(reopened.Render(0, 1), rect));
        Assert.True(reopened.GetWatermark()!.BehindContent);

        static int CountRed(PdfBitmap bitmap, PdfRect area)
        {
            var count = 0;
            for (var y = (int)area.Y; y < area.Bottom; y++)
            {
                for (var x = (int)area.X; x < area.Right; x++)
                {
                    var c = bitmap.GetPixel(x, y);
                    count += c.R > 150 && c.G < 50 ? 1 : 0;
                }
            }

            return count;
        }
    }

    [Fact]
    public void Watermark_ExplicitPagesVersusEveryPage_AfterPageChanges()
    {
        using var file = PdfFile.Open(Pages(3));
        file.SetWatermark(new PdfWatermark { Text = "NUR ZWEI", Pages = [1] });
        Assert.Empty(file.GetElements(0));
        Assert.Single(file.GetElements(1));
        Assert.Equal(new[] { 1 }, file.GetWatermark()!.Pages);

        // The page with it moves to the front: the list follows it.
        file.MovePages([1], 0);
        file.RefreshDecorations();
        Assert.Equal(new[] { 0 }, file.GetWatermark()!.Pages);
        Assert.Contains("NUR ZWEI", AllText(file, 0));
        file.InsertBlankPage(0, 595, 842);
        file.RefreshDecorations();
        Assert.Equal(new[] { 1 }, file.GetWatermark()!.Pages);
        Assert.Empty(file.GetElements(0));

        // Every page: also pages that come later.
        file.SetWatermark(new PdfWatermark { Text = "ALLE" });
        Assert.Null(file.GetWatermark()!.Pages);
        file.InsertBlankPage(4, 300, 300);
        Assert.Empty(file.GetElements(4));
        file.RefreshDecorations();
        Assert.Single(file.GetElements(4));
        Assert.Contains("ALLE", AllText(file, 4));
        Assert.Equal(5, Enumerable.Range(0, 5).Count(page => file.GetElements(page).Any(e => e.Kind == PdfElementKind.Watermark)));

        // Removing the element of one page keeps it on the others, which now list their pages.
        var id = file.GetElements(2).Single().Id;
        file.RemoveElement(2, id);
        Assert.Equal(new[] { 0, 1, 3, 4 }, file.GetWatermark()!.Pages);
        file.RefreshDecorations();
        Assert.Empty(file.GetElements(2));
    }

    [Fact]
    public void RefreshDecorations_WithoutDecorations_ChangesNothing()
    {
        // PDFium writes a new file id with every save: compare without it.
        static string WithoutId(byte[] pdf) => System.Text.RegularExpressions.Regex.Replace(System.Text.Encoding.Latin1.GetString(pdf), @"/ID\s*\[[^\]]*\]", "");

        using var file = PdfFile.Open(Pages(2));
        var before = WithoutId(file.Save());
        file.RefreshDecorations();
        Assert.Equal(before, WithoutId(file.Save()));

        file.SetHeaderFooter(new PdfHeaderFooter { FooterCenter = "Seite {page}" });
        var withFooter = WithoutId(file.Save());
        file.RefreshDecorations();
        Assert.Equal(withFooter, WithoutId(file.Save()));

        // Rotating a page makes its footer out of date: only then it is written anew.
        file.RotatePages([1], 90);
        file.RefreshDecorations();
        Assert.NotEqual(withFooter, WithoutId(file.Save()));
    }

    [Fact]
    public void HeaderFooter_WritesSixTextsWithPageNumbers()
    {
        using var file = PdfFile.Open(Pages(3));
        var settings = new PdfHeaderFooter
        {
            HeaderLeft = "Mietvertrag",
            HeaderRight = "Entwurf",
            FooterCenter = "Seite {page} von {pages}",
            FooterRight = "äöü €",
            FontSize = 9,
            FirstNumber = 5,
        };
        file.SetHeaderFooter(settings);
        var read = file.GetHeaderFooter();
        Assert.Equal(settings, read);
        for (var page = 0; page < 3; page++)
        {
            var text = file.GetText(page);
            Assert.Contains($"Seite {page + 5} von 3", AllText(file, page));
            Assert.Contains("Mietvertrag", text.Text);
            var element = file.GetElements(page).Single();
            Assert.Equal(PdfElementKind.HeaderFooter, element.Kind);
            Assert.Equal("Mietvertrag", element.Name);

            var header = text.CharBox(text.Text.IndexOf("Mietvertrag", StringComparison.Ordinal));
            Assert.InRange(header.X, 28, 30);
            Assert.InRange(header.Y, 28, 34);
            var right = text.CharBox(text.Text.IndexOf("Entwurf", StringComparison.Ordinal) + "Entwurf".Length - 1);
            Assert.InRange(right.Right, 595 - 28.35 - 1, 595 - 28.35 + 0.5);
            var footer = text.GetRects(text.Text.IndexOf("Seite", StringComparison.Ordinal), 12)[0];
            Assert.Equal(595 / 2.0, footer.Center.X, 15.0);
            Assert.InRange(footer.Bottom, 842 - 28.35 - 6, 842 - 28.35);
        }

        using var reopened = PdfFile.Open(file.Save(PdfSaveMode.Incremental));
        Assert.Equal(settings, reopened.GetHeaderFooter());
        Assert.Equal(3, reopened.RemoveHeaderFooter());
        Assert.Null(reopened.GetHeaderFooter());
        Assert.DoesNotContain("Seite", AllText(reopened, 0));
        Assert.Contains("Inhalt 1", AllText(reopened, 0));
    }

    [Fact]
    public void HeaderFooter_IsCountedAnew_WhenPagesComeGoAndMove()
    {
        using var file = PdfFile.Open(Pages(3));
        file.SetHeaderFooter(new PdfHeaderFooter { FooterCenter = "Seite {page} von {pages}" });
        file.InsertBlankPage(1, 595, 842);
        file.RefreshDecorations();
        Assert.Equal(4, Enumerable.Range(0, 4).Count(page => AllText(file, page).Contains($"Seite {page + 1} von 4", StringComparison.Ordinal)));

        file.DeletePages([0]);
        file.RefreshDecorations();
        Assert.Contains("Seite 1 von 3", AllText(file, 0));
        Assert.Contains("Seite 3 von 3", AllText(file, 2));
        Assert.Contains("Inhalt 3", AllText(file, 2));

        file.MovePages([2], 0);
        file.RefreshDecorations();
        Assert.Contains("Inhalt 3", AllText(file, 0));
        Assert.Contains("Seite 1 von 3", AllText(file, 0));
        Assert.DoesNotContain("Seite 3", AllText(file, 0));
        Assert.Single(file.GetElements(0));

        // A page turned later gets its footer at the bottom as its reader sees it.
        file.RotatePages([1], 90);
        file.RefreshDecorations();
        var info = file.GetPageInfo(1);
        var text = file.GetText(1);
        var box = text.CharBox(text.Text.IndexOf("Seite", StringComparison.Ordinal));
        Assert.InRange(box.Y, info.Height - 45, info.Height - 28);
        Assert.True(text.CharBox(text.Text.IndexOf("Seite", StringComparison.Ordinal) + 1).X > box.X);
    }

    [Fact]
    public void HeaderFooter_OnExplicitPages_AndEmptySettingsRemove()
    {
        using var file = PdfFile.Open(Pages(3));
        file.SetHeaderFooter(new PdfHeaderFooter { HeaderCenter = "Nur {page}", Pages = [0, 2] });
        Assert.Contains("Nur 1", AllText(file, 0));
        Assert.Empty(file.GetElements(1));
        Assert.Contains("Nur 3", AllText(file, 2));
        file.InsertBlankPage(3, 595, 842);
        file.RefreshDecorations();
        Assert.Empty(file.GetElements(3));
        Assert.Equal(new[] { 0, 2 }, file.GetHeaderFooter()!.Pages);

        file.SetHeaderFooter(new PdfHeaderFooter());
        Assert.Null(file.GetHeaderFooter());
        Assert.Empty(file.GetElements(0));
    }

    [Fact]
    public void OtherProgramsWatermark_IsReportedAndRemoved_OtherArtifactsStay()
    {
        var content =
            "/Artifact <</Subtype /Watermark /Type /Pagination >>BDC\nq 0.5 g " + TestPdfs.TextAt(100, 400, 60, "FREMD") + "Q\nEMC\n" +
            "/Artifact <</Attached [/Top] /Subtype /Header /Type /Pagination >>BDC\n" + TestPdfs.TextAt(72, 800, 10, "Kopfzeile") + "EMC\n" +
            TestPdfs.TextAt(72, 700, 14, "Inhalt");
        var withProperties = new TestPdfs.Page([0, 0, 595, 842],
            "/Artifact /MC0 BDC\n" + TestPdfs.TextAt(100, 300, 40, "ANDERS") + "EMC\n" + "/Artifact <</Subtype (Watermark)>> BDC\n" + TestPdfs.TextAt(100, 200, 40, "TEXTART") + "EMC\n" + TestPdfs.TextAt(72, 700, 14, "Zweite"),
            ExtraResources: "/Properties << /MC0 << /Type /Pagination /Subtype /Watermark >> >>");
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(content), TestPdfs.A4(TestPdfs.TextAt(72, 700, 14, "Ohne")), withProperties));
        Assert.True(file.HasOtherWatermark());
        Assert.Null(file.GetWatermark());
        file.SetWatermark(new PdfWatermark { Text = "UNSERES", Pages = [1] });

        Assert.Equal(3, file.RemoveWatermark());
        Assert.False(file.HasOtherWatermark());
        var first = AllText(file, 0);
        Assert.DoesNotContain("FREMD", first);
        Assert.Contains("Kopfzeile", first);
        Assert.Contains("Inhalt", first);
        Assert.DoesNotContain("UNSERES", AllText(file, 1));
        var third = AllText(file, 2);
        Assert.DoesNotContain("ANDERS", third);
        Assert.DoesNotContain("TEXTART", third);
        Assert.Contains("Zweite", third);

        using var reopened = PdfFile.Open(file.Save());
        Assert.False(reopened.HasOtherWatermark());
        Assert.Contains("Kopfzeile", AllText(reopened, 0));
    }

    [Fact]
    public void OldAddWatermark_IsRemovedByRemoveWatermark()
    {
        using var file = PdfFile.Open(Pages(2));
        file.AddWatermark([0, 1], "ALT\nZweizeilig", 40, new PdfColor(0, 0, 255, 100), 45);
        Assert.Null(file.GetWatermark());
        Assert.True(file.HasOtherWatermark());
        Assert.Empty(file.GetElements(0));
        Assert.Equal(2, file.RemoveWatermark());
        Assert.DoesNotContain("ALT", AllText(file, 1));
        Assert.Contains("Inhalt 2", AllText(file, 1));
    }

    [Fact]
    public void OtherProgramsHeader_IsNoWatermark()
    {
        var content = "/Artifact <</Attached [/Top] /Subtype /Header /Type /Pagination >>BDC\n" + TestPdfs.TextAt(72, 800, 10, "Kopfzeile") + "EMC\n";
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(content)));
        Assert.False(file.HasOtherWatermark());
        Assert.Equal(0, file.RemoveWatermark());
        Assert.Contains("Kopfzeile", AllText(file, 0));
    }

    [Fact]
    public void Decorations_AreChecked()
    {
        using var file = PdfFile.Open(Pages(1));
        Assert.Throws<ArgumentException>(() => file.SetWatermark(new PdfWatermark { Text = " " }));
        Assert.Throws<ArgumentOutOfRangeException>(() => file.SetWatermark(new PdfWatermark { Text = "x", Pages = [3] }));
        Assert.Throws<ArgumentOutOfRangeException>(() => file.SetHeaderFooter(new PdfHeaderFooter { HeaderLeft = "x", FontSize = 0 }));
        file.SetHeaderFooter(new PdfHeaderFooter { HeaderLeft = "x" });
        var id = file.GetElements(0).Single().Id;
        Assert.Throws<ArgumentException>(() => file.SetElementRect(0, id, new PdfRect(0, 0, 10, 10)));
        Assert.Throws<ArgumentException>(() => file.DuplicateElement(0, id, 0, new PdfRect(0, 0, 10, 10)));
        Assert.Throws<ArgumentException>(() => file.SetElementOrder(0, id, PdfElementOrder.Back));
    }
}
