namespace ThixPdf.Pdf.Tests;

/// <summary>Findings 2 and 3: form fill environment, and fields created with PDFsharp work in PDFium.</summary>
public class FormTests
{
    private const double Scale = 2;

    private static byte[] CreateForm(int rotation = 0)
    {
        var pdf = TestPdfs.Build(TestPdfs.A4(TestPdfs.TextAt(72, 800, 14, "Formular"), rotation), TestPdfs.A4());
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 100, 200, 24), Kind = PdfNewFieldKind.Text, Name = "Name", DefaultValue = "Max", Tooltip = "Ihr Name", MaxLength = 30, IsRequired = true });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 140, 200, 60), Kind = PdfNewFieldKind.MultilineText, Name = "Bemerkung", FontSize = 10 });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 220, 16, 16), Kind = PdfNewFieldKind.CheckBox, Name = "Zustimmung", ExportValue = "Ja" });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 260, 16, 16), Kind = PdfNewFieldKind.RadioButton, Name = "Anrede", ExportValue = "Herr", IsChecked = true });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(120, 260, 16, 16), Kind = PdfNewFieldKind.RadioButton, Name = "Anrede", ExportValue = "Frau" });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 300, 150, 22), Kind = PdfNewFieldKind.ComboBox, Name = "Land", Options = ["Deutschland", "Österreich", "Schweiz"], DefaultValue = "Deutschland" });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 340, 150, 60), Kind = PdfNewFieldKind.ListBox, Name = "Farbe", Options = ["Rot", "Grün", "Blau"] });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(300, 100, 150, 50), Kind = PdfNewFieldKind.Signature, Name = "Unterschrift" });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(300, 200, 100, 24), Kind = PdfNewFieldKind.PushButton, Name = "Knopf", DefaultValue = "Drücken" });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 1, Rect = new PdfRect(72, 100, 200, 24), Kind = PdfNewFieldKind.Text, Name = "Gesperrt", DefaultValue = "fest", IsReadOnly = true });
        return pdf;
    }

    [Fact]
    public void CreatedFields_AreReadBackByPdfium()
    {
        using var file = PdfFile.Open(CreateForm());
        Assert.True(file.HasForm);
        Assert.Equal(PdfFormType.AcroForm, file.FormType);
        var fields = file.GetFormFields(0);
        Assert.Equal(new[] { "Name", "Bemerkung", "Zustimmung", "Anrede", "Anrede", "Land", "Farbe", "Unterschrift", "Knopf" }, fields.Select(f => f.Name));
        Assert.Equal(
            new[] { PdfFormFieldKind.Text, PdfFormFieldKind.Text, PdfFormFieldKind.CheckBox, PdfFormFieldKind.RadioButton, PdfFormFieldKind.RadioButton, PdfFormFieldKind.ComboBox, PdfFormFieldKind.ListBox, PdfFormFieldKind.Signature, PdfFormFieldKind.PushButton },
            fields.Select(f => f.Kind));

        var name = fields[0];
        Assert.Equal("Max", name.Value);
        Assert.True(name.IsRequired);
        Assert.Equal(30, name.MaxLength);
        Assert.Equal("Ihr Name", name.Tooltip);
        Assert.Equal(new PdfRect(72, 100, 200, 24), Round(name.Rect));
        Assert.True(fields[1].IsMultiline);
        Assert.False(fields[2].IsChecked);
        Assert.Equal("Ja", fields[2].ExportValue);
        Assert.True(fields[3].IsChecked);
        Assert.False(fields[4].IsChecked);
        Assert.Equal("Frau", fields[4].ExportValue);
        Assert.Equal(new[] { "Deutschland", "Österreich", "Schweiz" }, fields[5].Options);
        Assert.Equal(new[] { 0 }, fields[5].SelectedIndices);
        Assert.Equal("Deutschland", fields[5].Value);
        Assert.Empty(fields[6].SelectedIndices);
        Assert.True(file.GetFormFields(1).Single().IsReadOnly);
    }

    [Fact]
    public void CreatedFields_HaveAppearances()
    {
        using var file = PdfFile.Open(CreateForm());
        var bitmap = file.Render(0, Scale);
        foreach (var field in file.GetFormFields(0))
        {
            Assert.True(Pixels.CountNonWhite(bitmap, field.Rect, Scale) > 20, $"{field.Name} has no visible appearance.");
        }

        // The checked radio button shows its dot, the unchecked one does not.
        var radios = file.GetFormFields(0).Where(f => f.Kind == PdfFormFieldKind.RadioButton).ToList();
        Assert.True(Pixels.IsDark(Pixels.At(bitmap, radios[0].Rect.Center.X * Scale, radios[0].Rect.Center.Y * Scale)));
        Assert.False(Pixels.IsDark(Pixels.At(bitmap, radios[1].Rect.Center.X * Scale, radios[1].Rect.Center.Y * Scale)));

        // Without the form module PDFium does not draw widgets at all.
        var withoutFields = file.Render(0, Scale, new PdfRenderOptions { FormFields = false });
        Assert.Equal(0, Pixels.CountNonWhite(withoutFields, file.GetFormFields(0)[0].Rect, Scale));
    }

    [Fact]
    public void FieldHighlight_TintsFields()
    {
        using var file = PdfFile.Open(CreateForm());
        var rect = file.GetFormFields(0)[1].Rect;
        var plain = Pixels.At(file.Render(0, Scale), rect.Center.X * Scale, (rect.Y + 50) * Scale);
        var tinted = Pixels.At(file.Render(0, Scale, new PdfRenderOptions { FormFieldHighlight = new PdfColor(0, 0, 255, 100) }), rect.Center.X * Scale, (rect.Y + 50) * Scale);
        Assert.Equal(PdfColor.White, plain);
        Assert.True(tinted.B > tinted.R + 40, tinted.ToString());
    }

    [Fact]
    public void FillAllKinds_SurvivesSaveAndOpen_AndRenders()
    {
        byte[] saved;
        PdfBitmap filledRender;
        using (var file = PdfFile.Open(CreateForm()))
        {
            var fields = file.GetFormFields(0);
            file.SetFieldText(0, fields[0].AnnotationIndex, "Größe Prüfung äöüß €");
            file.SetFieldText(0, fields[1].AnnotationIndex, "Zeile 1\nZeile 2");
            file.SetFieldChecked(0, fields[2].AnnotationIndex, true);
            file.SetFieldChecked(0, fields[4].AnnotationIndex, true);
            file.SetFieldSelection(0, fields[5].AnnotationIndex, 2);
            file.SetFieldSelection(0, fields[6].AnnotationIndex, 1);

            fields = file.GetFormFields(0);
            Assert.Equal("Größe Prüfung äöüß €", fields[0].Value);
            Assert.Contains("Zeile 2", fields[1].Value);
            Assert.True(fields[2].IsChecked);
            Assert.False(fields[3].IsChecked);
            Assert.True(fields[4].IsChecked);
            Assert.Equal("Schweiz", fields[5].Value);
            Assert.Equal(new[] { 1 }, fields[6].SelectedIndices);

            file.SetFieldChecked(0, fields[2].AnnotationIndex, false);
            Assert.False(file.GetFormFields(0)[2].IsChecked);
            file.SetFieldChecked(0, fields[2].AnnotationIndex, true);

            filledRender = file.Render(0, Scale);
            saved = file.Save();
        }

        using var reopened = PdfFile.Open(saved);
        var again = reopened.GetFormFields(0);
        Assert.Equal("Größe Prüfung äöüß €", again[0].Value);
        Assert.True(again[2].IsChecked);
        Assert.True(again[4].IsChecked);
        Assert.False(again[3].IsChecked);
        Assert.Equal("Schweiz", again[5].Value);
        Assert.Equal(new[] { 1 }, again[6].SelectedIndices);
        var render = reopened.Render(0, Scale);
        Assert.True(Pixels.Difference(filledRender, render) < 50);

        // The new values are drawn (not the old default "Max"): flattening makes them page text.
        reopened.Flatten();
        var text = reopened.GetText(0).GetString(0, int.MaxValue);
        Assert.Contains("Größe Prüfung äöüß €", text);
        Assert.Contains("Schweiz", text);
        Assert.DoesNotContain("Max", text);
    }

    [Fact]
    public void ReadOnlyField_CannotBeFilled()
    {
        using var file = PdfFile.Open(CreateForm());
        var field = file.GetFormFields(1).Single();
        var exception = Assert.Throws<PdfException>(() => file.SetFieldText(1, field.AnnotationIndex, "neu"));
        Assert.Equal("Das Formularfeld ist schreibgeschützt.", exception.Message);
    }

    [Fact]
    public void AddFormField_DuplicateName_ThrowsGermanException()
    {
        var pdf = CreateForm();
        var exception = Assert.Throws<PdfException>(() => PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(10, 10, 50, 20), Kind = PdfNewFieldKind.Text, Name = "Land" }));
        Assert.Equal("Ein Formularfeld mit dem Namen „Land“ ist bereits vorhanden.", exception.Message);
        Assert.Throws<PdfException>(() => PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(10, 10, 20, 20), Kind = PdfNewFieldKind.RadioButton, Name = "Anrede", ExportValue = "Herr" }));
        Assert.Throws<PdfException>(() => PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(10, 10, 20, 20), Kind = PdfNewFieldKind.Text, Name = "a.b" }));
    }

    [Fact]
    public void RemoveFormField_RemovesFieldAndWidgets()
    {
        var pdf = PdfDocumentTools.RemoveFormField(CreateForm(), "Anrede");
        using var file = PdfFile.Open(pdf);
        Assert.DoesNotContain(file.GetFormFields(0), f => f.Name == "Anrede");
        Assert.Equal(7, file.GetFormFields(0).Count);
        Assert.Throws<PdfException>(() => PdfDocumentTools.RemoveFormField(pdf, "Gibt es nicht"));
    }

    [Fact]
    public void FieldsOnRotatedPage_ReadUpright()
    {
        var pdf = TestPdfs.Build(TestPdfs.A4(rotate: 90));
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(100, 100, 300, 40), Kind = PdfNewFieldKind.Text, Name = "Quer", FontSize = 20 });
        using var file = PdfFile.Open(pdf);
        var field = file.GetFormFields(0).Single();
        Assert.Equal(new PdfRect(100, 100, 300, 40), Round(field.Rect));
        file.SetFieldText(0, field.AnnotationIndex, "WWWWWWWWWWWW");
        var bitmap = file.Render(0, Scale);

        // Upright text runs along the wide side of the field: ink in the left and the middle part of it.
        Assert.True(Pixels.CountNonWhite(bitmap, new PdfRect(105, 105, 60, 30), Scale) > 200);
        Assert.True(Pixels.CountNonWhite(bitmap, new PdfRect(180, 105, 60, 30), Scale) > 200);
    }

    private static PdfRect Round(PdfRect rect) => new(Math.Round(rect.X, 1), Math.Round(rect.Y, 1), Math.Round(rect.Width, 1), Math.Round(rect.Height, 1));
}
