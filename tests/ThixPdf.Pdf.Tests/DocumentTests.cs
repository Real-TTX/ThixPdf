namespace ThixPdf.Pdf.Tests;

public class DocumentTests
{
    [Fact]
    public void Open_ValidPdf_ReadsBasics()
    {
        using var file = PdfFile.Open(TestPdfs.SimpleText());

        Assert.Equal(1, file.PageCount);
        Assert.False(file.IsEncrypted);
        Assert.False(file.HasForm);
        Assert.Equal(PdfFormType.None, file.FormType);
        Assert.Equal(0, file.SignatureCount);
        Assert.Equal(PdfPermissions.All, file.Permissions);
        var info = file.GetPageInfo(0);
        Assert.Equal(TestPdfs.A4Width, info.Width, 3);
        Assert.Equal(TestPdfs.A4Height, info.Height, 3);
        Assert.Equal(0, info.Rotation);
        Assert.Null(info.Label);
        Assert.Equal(new PdfSize(TestPdfs.A4Width, TestPdfs.A4Height), file.GetPageSize(0));
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 })]
    public void Open_Garbage_ThrowsFormatException(byte[] data)
    {
        var exception = Assert.Throws<PdfFormatException>(() => PdfFile.Open(data));
        Assert.Equal("Die Datei ist kein gültiges PDF oder beschädigt.", exception.Message);
    }

    [Fact]
    public void Open_TruncatedPdf_ThrowsFormatExceptionOrRepairs()
    {
        var bytes = TestPdfs.SimpleText();
        var truncated = bytes.AsSpan(0, bytes.Length / 3).ToArray();

        // PDFium repairs what it can; a broken file must never crash, only throw PdfFormatException.
        try
        {
            using var file = PdfFile.Open(truncated);
            for (var i = 0; i < file.PageCount; i++)
            {
                try
                {
                    file.Render(i, 0.5);
                }
                catch (PdfFormatException)
                {
                }
            }
        }
        catch (PdfFormatException)
        {
        }
    }

    [Fact]
    public void Open_RandomCorruption_NeverCrashes()
    {
        var original = TestPdfs.Build(TestPdfs.A4(TestPdfs.TextAt(72, 700, 20, "Korrupt")), TestPdfs.A4());
        var random = new Random(4711);
        for (var round = 0; round < 40; round++)
        {
            var bytes = (byte[])original.Clone();
            for (var i = 0; i < 20; i++)
            {
                bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
            }

            try
            {
                using var file = PdfFile.Open(bytes);
                for (var page = 0; page < file.PageCount; page++)
                {
                    try
                    {
                        file.Render(page, 0.3);
                        file.GetText(page);
                    }
                    catch (PdfFormatException)
                    {
                    }
                }
            }
            catch (PdfFormatException)
            {
            }
        }
    }

    [Fact]
    public void PageLabels_AreRead()
    {
        var pages = new[] { TestPdfs.A4(), TestPdfs.A4(), TestPdfs.A4() };
        using var file = PdfFile.Open(TestPdfs.Build(pages, false, "/PageLabels << /Nums [0 << /S /r >> 2 << /S /D /P (S. ) >>] >>"));
        Assert.Equal(new[] { "i", "ii", "S. 1" }, Enumerable.Range(0, 3).Select(i => file.GetPageInfo(i).Label));
    }

    [Fact]
    public void CreateEmpty_InsertPages_SaveAndOpen()
    {
        using var file = PdfFile.CreateEmpty();
        Assert.Equal(0, file.PageCount);
        file.InsertBlankPage(0, 595, 842);
        file.InsertBlankPage(1, 842, 595);
        var bytes = file.Save();

        using var reopened = PdfFile.Open(bytes);
        Assert.Equal(2, reopened.PageCount);
        Assert.Equal(842, reopened.GetPageInfo(1).Width, 3);
    }

    [Fact]
    public void Dispose_ThenUse_ThrowsObjectDisposed()
    {
        var file = PdfFile.Open(TestPdfs.SimpleText());
        file.Dispose();
        file.Dispose();
        Assert.Throws<ObjectDisposedException>(() => file.PageCount);
    }

    [Fact]
    public void Finalizer_ReleasesWithoutCrash()
    {
        static void OpenAndForget()
        {
            for (var i = 0; i < 5; i++)
            {
                var file = PdfFile.Open(TestPdfs.SimpleText());
                file.Render(0, 0.2);
            }
        }

        OpenAndForget();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    [Fact]
    public void Metadata_SetAndGet_RoundTrip()
    {
        using var file = PdfFile.Open(TestPdfs.SimpleText());
        var created = new DateTimeOffset(2024, 3, 1, 12, 30, 0, TimeSpan.FromHours(1));
        file.SetMetadata(new PdfMetadata
        {
            Title = "Größe – Prüfung",
            Author = "Jürgen Müller",
            Subject = "Betreff",
            Keywords = "a, b",
            Creator = "ThixPdf",
            CreationDate = created,
            ModDate = created.AddDays(1),
            Producer = "Mein Producer",
        });

        var metadata = file.GetMetadata();
        Assert.Equal("Größe – Prüfung", metadata.Title);
        Assert.Equal("Jürgen Müller", metadata.Author);
        Assert.Equal("Betreff", metadata.Subject);
        Assert.Equal("a, b", metadata.Keywords);
        Assert.Equal("ThixPdf", metadata.Creator);
        Assert.Equal(created, metadata.CreationDate);
        Assert.Equal("Mein Producer", metadata.Producer);
        Assert.Equal(created.AddDays(1), metadata.ModDate);
        Assert.Equal(1, file.PageCount);

        using var reopened = PdfFile.Open(file.Save());
        Assert.Equal("Größe – Prüfung", reopened.GetMetadata().Title);
    }

    [Fact]
    public void Outline_And_Links_AreRead()
    {
        var pages = new[] { TestPdfs.A4(), TestPdfs.A4(), new TestPdfs.Page([0, 0, 600, 800], CropBox: [0, 0, 600, 800]) };
        using var file = PdfFile.Open(TestPdfs.Build(pages, withOutlineAndLinks: true));

        var outline = file.GetOutline();
        Assert.Equal(3, outline.Count);
        Assert.Equal("Kapitel 1", outline[0].Title);
        Assert.Equal(new[] { 0, 1, 2 }, outline.Select(item => item.PageIndex));
        Assert.NotNull(outline[2].TargetPoint);
        Assert.Equal(800 - 700, outline[2].TargetPoint!.Value.Y, 1);

        var links = file.GetLinks(0);
        Assert.Equal(2, links.Count);
        var pageLink = links.Single(link => link.TargetPageIndex >= 0);
        Assert.Equal(2, pageLink.TargetPageIndex);
        Assert.Equal(300, pageLink.TargetPoint!.Value.Y, 1);
        Assert.Equal(72, pageLink.Rect.X, 1);
        Assert.Equal(TestPdfs.A4Height - 620, pageLink.Rect.Y, 1);
        Assert.Equal(200, pageLink.Rect.Width, 1);
        var uriLink = links.Single(link => link.Uri is not null);
        Assert.Equal("https://example.com/thix", uriLink.Uri);
        Assert.Equal(-1, uriLink.TargetPageIndex);
    }

    [Fact]
    public async Task ThreadSafety_ParallelRenderingAndEditing()
    {
        var pages = Enumerable.Range(0, 6).Select(i => TestPdfs.A4(TestPdfs.TextAt(72, 700, 30, $"Seite {i + 1}"))).ToArray();
        using var file = PdfFile.Open(TestPdfs.Build(pages));
        var renderers = Enumerable.Range(0, 4).Select(worker => Task.Run(() =>
        {
            for (var round = 0; round < 10; round++)
            {
                var bitmap = file.Render((worker + round) % file.PageCount, 0.5);
                Assert.True(bitmap.Width > 0);
            }
        })).ToArray();
        for (var i = 0; i < 10; i++)
        {
            file.AddNote(i % 6, new PdfPoint(10 + i, 10), "Notiz " + i, PdfColor.Yellow, "Test");
            file.GetText(i % 6);
        }

        await Task.WhenAll(renderers);
        Assert.Equal(10, Enumerable.Range(0, 6).Sum(page => file.GetAnnotations(page).Count));
    }
}
