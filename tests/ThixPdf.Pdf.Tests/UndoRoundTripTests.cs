namespace ThixPdf.Pdf.Tests;

/// <summary>
/// The app snapshots Save(Full) before each edit and re-opens the bytes on undo: everything must survive and render
/// identically.
/// </summary>
public class UndoRoundTripTests
{
    [Fact]
    public void EditSaveOpen_RendersIdentically()
    {
        var pdf = TestPdfs.Build(
            TestPdfs.A4(TestPdfs.TextAt(72, 750, 16, "Erste Seite mit Text")),
            TestPdfs.A4(TestPdfs.TextAt(72, 750, 16, "Zweite Seite"), 90),
            TestPdfs.A4(TestPdfs.TextAt(72, 750, 16, "Dritte Seite")));
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 200, 200, 24), Kind = PdfNewFieldKind.Text, Name = "Name" });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 240, 16, 16), Kind = PdfNewFieldKind.CheckBox, Name = "Ok" });

        using var file = PdfFile.Open(pdf);
        var fields = file.GetFormFields(0);
        file.SetFieldText(0, fields[0].AnnotationIndex, "Jörg Ölmann");
        file.SetFieldChecked(0, fields[1].AnnotationIndex, true);
        var quads = file.GetText(0).GetRects(0, 5).Select(PdfQuad.FromRect).ToList();
        file.AddMarkup(0, PdfMarkupKind.Highlight, quads, PdfColor.Yellow, "U");
        file.AddInk(1, [[new PdfPoint(50, 50), new PdfPoint(150, 120)]], PdfColor.Red, 2, "U");
        file.AddTextBox(2, new PdfRect(72, 300, 200, 60), "Größe – Prüfung", 12, PdfColor.Black, PdfColor.White, "U");
        file.AddImageStamp(2, new PdfRect(300, 300, 100, 50), PdfImage.FromEncoded(TestPdfs.Png(20, 10, new SkiaSharp.SKColor(0, 120, 0))), PdfStampKind.Stamp, "Grün", "U");
        file.AddText(2, new PdfRect(72, 500, 300, 40), "Inhalt äöü", 12, PdfColor.Blue);
        file.MovePages([2], 0);
        file.RotatePages([1], 90);

        var before = Enumerable.Range(0, file.PageCount).Select(i => file.Render(i, 1)).ToList();
        var annotationsBefore = Enumerable.Range(0, file.PageCount).Select(i => file.GetAnnotations(i).Select(a => (a.Id, a.Kind, a.Rect)).ToList()).ToList();

        using var restored = PdfFile.Open(file.Save());
        Assert.Equal(file.PageCount, restored.PageCount);
        for (var i = 0; i < restored.PageCount; i++)
        {
            Assert.Equal(0, Pixels.Difference(before[i], restored.Render(i, 1)));
            var annotations = restored.GetAnnotations(i).Select(a => (a.Id, a.Kind, a.Rect)).ToList();
            Assert.Equal(annotationsBefore[i].Count, annotations.Count);
            for (var a = 0; a < annotations.Count; a++)
            {
                Assert.Equal(annotationsBefore[i][a].Id, annotations[a].Id);
                Assert.Equal(annotationsBefore[i][a].Kind, annotations[a].Kind);
                Assert.Equal(annotationsBefore[i][a].Rect.X, annotations[a].Rect.X, 2);
                Assert.Equal(annotationsBefore[i][a].Rect.Y, annotations[a].Rect.Y, 2);
            }
        }

        var restoredFields = restored.GetFormFields(1);
        Assert.Equal("Jörg Ölmann", restoredFields[0].Value);
        Assert.True(restoredFields[1].IsChecked);

        // Undo again from the restored copy: a second round trip is stable too.
        using var second = PdfFile.Open(restored.Save());
        Assert.Equal(0, Pixels.Difference(before[0], second.Render(0, 1)));
    }
}
