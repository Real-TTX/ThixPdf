namespace ThixPdf.Pdf.Tests;

public class PageToolTests
{
    private static byte[] NumberedPages(int count)
    {
        return TestPdfs.Build(Enumerable.Range(0, count).Select(i => TestPdfs.A4(TestPdfs.TextAt(72, 750, 20, $"Seite{(char)('A' + i)}"))).ToArray());
    }

    private static string[] PageNames(PdfFile file)
    {
        return Enumerable.Range(0, file.PageCount).Select(i => file.GetText(i).Text.Trim()).ToArray();
    }

    [Fact]
    public void RotatePages_AddsToRotation()
    {
        using var file = PdfFile.Open(NumberedPages(3));
        file.RotatePages([0, 2], 90);
        file.RotatePages([2], 180);
        file.RotatePages([1], -90);
        Assert.Equal(new[] { 90, 270, 270 }, Enumerable.Range(0, 3).Select(i => file.GetPageInfo(i).Rotation));
        Assert.Equal(842, file.GetPageInfo(0).Width, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => file.RotatePages([0], 45));

        using var reopened = PdfFile.Open(file.Save());
        Assert.Equal(90, reopened.GetPageInfo(0).Rotation);
        Assert.Equal(842, reopened.Render(0, 1).Width);
    }

    [Fact]
    public void DeleteMoveInsert_ChangeOrder()
    {
        using var file = PdfFile.Open(NumberedPages(4));
        file.MovePages([3, 2], 1);
        Assert.Equal(new[] { "SeiteA", "SeiteD", "SeiteC", "SeiteB" }, PageNames(file));
        file.DeletePages([1, 3]);
        Assert.Equal(new[] { "SeiteA", "SeiteC" }, PageNames(file));
        file.InsertBlankPage(1, 300, 400);
        Assert.Equal(3, file.PageCount);
        Assert.Equal(new PdfSize(300, 400), file.GetPageSize(1));
        Assert.Equal("SeiteC", file.GetText(2).Text.Trim());
        Assert.Throws<ArgumentOutOfRangeException>(() => file.MovePages([0], 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => file.DeletePages([7]));
    }

    [Fact]
    public void ImportPages_FromOtherDocumentAndItself()
    {
        using var target = PdfFile.Open(NumberedPages(2));
        using var source = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(TestPdfs.TextAt(72, 750, 20, "Fremd1")), TestPdfs.A4(TestPdfs.TextAt(72, 750, 20, "Fremd2"))));
        target.ImportPages(source, [1], 1);
        Assert.Equal(new[] { "SeiteA", "Fremd2", "SeiteB" }, PageNames(target));
        target.ImportPages(source, null, 3);
        Assert.Equal(new[] { "SeiteA", "Fremd2", "SeiteB", "Fremd1", "Fremd2" }, PageNames(target));
        target.ImportPages(target, [0], 0);
        Assert.Equal("SeiteA", PageNames(target)[0]);
        Assert.Equal(6, target.PageCount);
    }

    [Fact]
    public void ExtractPages_CreatesNewDocument()
    {
        using var file = PdfFile.Open(NumberedPages(4));
        file.AddNote(2, new PdfPoint(10, 10), "Notiz", PdfColor.Yellow, null);
        using var extracted = PdfFile.Open(file.ExtractPages([2, 0]));
        Assert.Equal(new[] { "SeiteC", "SeiteA" }, PageNames(extracted));
        Assert.Single(extracted.GetAnnotations(0));
        Assert.Equal(4, file.PageCount);
    }

    [Fact]
    public void SetCropBox_ChangesVisibleArea()
    {
        using var file = PdfFile.Open(NumberedPages(1));
        var before = file.GetText(0).CharBox(0);
        file.SetCropBox(0, new PdfRect(50, 50, 300, 200));
        var info = file.GetPageInfo(0);
        Assert.Equal(300, info.Width, 1);
        Assert.Equal(200, info.Height, 1);
        var after = file.GetText(0).CharBox(0);
        Assert.Equal(before.X - 50, after.X, 1);
        Assert.Equal(before.Y - 50, after.Y, 1);

        using var reopened = PdfFile.Open(file.Save());
        Assert.Equal(300, reopened.GetPageInfo(0).Width, 1);
    }

    [Fact]
    public void SetCropBox_OnRotatedPage_UsesDisplaySpace()
    {
        using var file = PdfFile.Open(TestPdfs.Build(TestPdfs.A4(TestPdfs.FilledRect(100, 100, 50, 50), 90)));
        file.SetCropBox(0, new PdfRect(0, 0, 400, 300));
        var info = file.GetPageInfo(0);
        Assert.Equal(400, info.Width, 1);
        Assert.Equal(300, info.Height, 1);
        Assert.Equal(90, info.Rotation);
    }
}
