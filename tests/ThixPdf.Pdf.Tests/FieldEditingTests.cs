namespace ThixPdf.Pdf.Tests;

/// <summary>Changing form fields after they were created: place and size, properties, copies; PDFium's annotation index in PDFsharp.</summary>
public class FieldEditingTests
{
    private const double Scale = 2;

    /// <summary>A form whose widgets are mixed with other annotations, so annotation indices differ from field positions.</summary>
    private static byte[] CreateForm(int rotation = 0)
    {
        var pdf = TestPdfs.Build(TestPdfs.A4(TestPdfs.TextAt(72, 800, 14, "Formular"), rotation), TestPdfs.A4());
        using (var file = PdfFile.Open(pdf))
        {
            file.AddNote(0, new PdfPoint(500, 20), "Notiz vorne", PdfColor.Yellow, "Test");
            file.AddShape(0, PdfShapeKind.Rectangle, new PdfRect(400, 600, 50, 30), PdfColor.Red, null, 1, "Test");
            pdf = file.Save();
        }

        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 100, 200, 24), Kind = PdfNewFieldKind.Text, Name = "Name", DefaultValue = "Max", Tooltip = "Ihr Name", MaxLength = 30 });
        using (var file = PdfFile.Open(pdf))
        {
            file.AddNote(0, new PdfPoint(500, 60), "Notiz dazwischen", PdfColor.Yellow, "Test");
            pdf = file.Save();
        }

        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 140, 200, 60), Kind = PdfNewFieldKind.MultilineText, Name = "Bemerkung", FontSize = 10 });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 220, 16, 16), Kind = PdfNewFieldKind.CheckBox, Name = "Zustimmung", ExportValue = "Ja", IsChecked = true });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 260, 16, 16), Kind = PdfNewFieldKind.RadioButton, Name = "Anrede", ExportValue = "Herr", IsChecked = true });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(120, 260, 16, 16), Kind = PdfNewFieldKind.RadioButton, Name = "Anrede", ExportValue = "Frau" });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 300, 150, 22), Kind = PdfNewFieldKind.ComboBox, Name = "Land", Options = ["Deutschland", "Österreich", "Schweiz"], DefaultValue = "Deutschland" });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(72, 340, 150, 60), Kind = PdfNewFieldKind.ListBox, Name = "Farbe", Options = ["Rot", "Grün", "Blau"], DefaultValue = "Grün" });
        pdf = PdfDocumentTools.AddFormField(pdf, new PdfNewField { PageIndex = 0, Rect = new PdfRect(300, 200, 100, 24), Kind = PdfNewFieldKind.PushButton, Name = "Knopf", DefaultValue = "Drücken" });
        return pdf;
    }

    private static PdfFormField Field(PdfFile file, string name, int page = 0) => file.GetFormFields(page).First(f => f.Name == name);

    private static void AssertRect(PdfRect expected, PdfRect actual)
    {
        Assert.Equal(expected.X, actual.X, 0.05);
        Assert.Equal(expected.Y, actual.Y, 0.05);
        Assert.Equal(expected.Width, actual.Width, 0.05);
        Assert.Equal(expected.Height, actual.Height, 0.05);
    }

    [Fact]
    public void AnnotationIndex_OfPdfium_AddressesTheSameWidgetInPdfSharp()
    {
        var pdf = CreateForm();
        using var file = PdfFile.Open(pdf);
        var fields = file.GetFormFields(0);
        Assert.True(file.GetAnnotations(0).Count >= 3);
        Assert.NotEqual(Enumerable.Range(0, fields.Count), fields.Select(f => f.AnnotationIndex));

        // Every widget, moved by its PDFium index, is the one that moves.
        foreach (var field in fields)
        {
            var target = new PdfRect(350, 400 + field.AnnotationIndex * 30, 40, 20);
            using var moved = PdfFile.Open(PdfDocumentTools.SetFormFieldRect(file.Save(), 0, field.AnnotationIndex, target));
            var after = moved.GetFormFields(0);
            var same = after.Single(f => f.AnnotationIndex == field.AnnotationIndex);
            Assert.Equal(field.Name, same.Name);
            Assert.Equal(field.ExportValue, same.ExportValue);
            AssertRect(target, same.Rect);
            Assert.All(after.Where(f => f.AnnotationIndex != field.AnnotationIndex), other => AssertRect(fields.Single(f => f.AnnotationIndex == other.AnnotationIndex).Rect, other.Rect));
        }

        var note = file.GetAnnotations(0)[0].Index;
        Assert.Throws<ArgumentException>(() => PdfDocumentTools.SetFormFieldRect(pdf, 0, note, new PdfRect(1, 1, 10, 10)));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentTools.SetFormFieldRect(pdf, 0, 99, new PdfRect(1, 1, 10, 10)));
    }

    [Fact]
    public void SetFormFieldRect_KeepsTheValue_AndDrawsAtTheNewPlace()
    {
        byte[] pdf;
        using (var file = PdfFile.Open(CreateForm()))
        {
            file.SetFieldText(0, Field(file, "Name").AnnotationIndex, "Größe Prüfung");
            file.SetFieldChecked(0, Field(file, "Zustimmung").AnnotationIndex, true);
            pdf = file.Save();
        }

        int Index(string name)
        {
            using var file = PdfFile.Open(pdf);
            return Field(file, name).AnnotationIndex;
        }

        var target = new PdfRect(300, 500, 250, 40);
        pdf = PdfDocumentTools.SetFormFieldRect(pdf, 0, Index("Name"), target);
        pdf = PdfDocumentTools.SetFormFieldRect(pdf, 0, Index("Zustimmung"), new PdfRect(300, 600, 30, 30));
        using var moved = PdfFile.Open(pdf);
        var name = Field(moved, "Name");
        Assert.Equal("Größe Prüfung", name.Value);
        Assert.Equal(30, name.MaxLength);
        Assert.Equal("Ihr Name", name.Tooltip);
        AssertRect(target, name.Rect);
        Assert.True(Field(moved, "Zustimmung").IsChecked);

        var bitmap = moved.Render(0, Scale);
        Assert.True(Pixels.CountNonWhite(bitmap, new PdfRect(302, 505, 100, 30), Scale) > 300);
        Assert.Equal(0, Pixels.CountNonWhite(bitmap, new PdfRect(73, 101, 198, 22), Scale));
        Assert.True(Pixels.IsDark(Pixels.At(bitmap, 315 * Scale, 615 * Scale)));

        // The appearance shows the value: flattened it is page text at the new place.
        moved.Flatten();
        var text = moved.GetText(0);
        var index = text.Text.IndexOf("Größe Prüfung", StringComparison.Ordinal);
        Assert.True(index >= 0);
        Assert.InRange(text.CharBox(index).X, 300, 306);
    }

    [Fact]
    public void SetFormFieldRect_OnARotatedPage_KeepsTheFieldUpright()
    {
        var pdf = PdfDocumentTools.AddFormField(TestPdfs.Build(TestPdfs.A4(rotate: 90)),
            new PdfNewField { PageIndex = 0, Rect = new PdfRect(100, 100, 300, 40), Kind = PdfNewFieldKind.Text, Name = "Quer", FontSize = 20, DefaultValue = "WWWWWWWWWWWW" });
        pdf = PdfDocumentTools.SetFormFieldRect(pdf, 0, 0, new PdfRect(200, 300, 400, 50));
        using var file = PdfFile.Open(pdf);
        AssertRect(new PdfRect(200, 300, 400, 50), Field(file, "Quer").Rect);
        var bitmap = file.Render(0, Scale);
        Assert.True(Pixels.CountNonWhite(bitmap, new PdfRect(205, 305, 60, 40), Scale) > 200);
        Assert.True(Pixels.CountNonWhite(bitmap, new PdfRect(300, 305, 60, 40), Scale) > 200);
    }

    [Fact]
    public void UpdateFormField_ChangesNameFlagsFontSizeAndLength()
    {
        var pdf = CreateForm();
        pdf = PdfDocumentTools.UpdateFormField(pdf, "Name", new PdfFieldProperties
        {
            Name = "Nachname",
            Tooltip = "Familienname",
            IsRequired = true,
            IsReadOnly = true,
            FontSize = 14,
            MaxLength = 2,
            IsMultiline = true,
        });
        using var file = PdfFile.Open(pdf);
        Assert.DoesNotContain(file.GetFormFields(0), f => f.Name == "Name");
        var field = Field(file, "Nachname");
        Assert.Equal("Familienname", field.Tooltip);
        Assert.True(field.IsRequired);
        Assert.True(field.IsReadOnly);
        Assert.True(field.IsMultiline);
        Assert.Equal(14, field.FontSize);
        Assert.Equal(2, field.MaxLength);
        Assert.Equal("Ma", field.Value);
        AssertRect(new PdfRect(72, 100, 200, 24), field.Rect);

        pdf = PdfDocumentTools.UpdateFormField(pdf, "Nachname", new PdfFieldProperties { Name = "Nachname" });
        using var cleared = PdfFile.Open(pdf);
        field = Field(cleared, "Nachname");
        Assert.Null(field.Tooltip);
        Assert.False(field.IsRequired);
        Assert.False(field.IsReadOnly);
        Assert.False(field.IsMultiline);
        Assert.Equal(0, field.MaxLength);
        Assert.Equal("Ma", field.Value);
    }

    [Fact]
    public void UpdateFormField_NewOptions_ClearChoicesNoLongerAmongThem()
    {
        var pdf = CreateForm();
        pdf = PdfDocumentTools.UpdateFormField(pdf, "Land", new PdfFieldProperties { Name = "Land", Options = ["Österreich", "Schweiz", "Liechtenstein"] });
        pdf = PdfDocumentTools.UpdateFormField(pdf, "Farbe", new PdfFieldProperties { Name = "Farbe", Options = ["Grün", "Gelb"], IsMultiSelect = true });
        using var file = PdfFile.Open(pdf);
        var land = Field(file, "Land");
        Assert.Equal(new[] { "Österreich", "Schweiz", "Liechtenstein" }, land.Options);
        Assert.Equal(string.Empty, land.Value);
        Assert.Empty(land.SelectedIndices);
        var farbe = Field(file, "Farbe");
        Assert.Equal(new[] { "Grün", "Gelb" }, farbe.Options);
        Assert.True(farbe.IsMultiSelect);
        Assert.Equal(new[] { 0 }, farbe.SelectedIndices);
        Assert.Equal("Grün", farbe.Value);

        // The list draws its new options.
        file.Flatten();
        var text = file.GetText(0).GetString(0, int.MaxValue);
        Assert.Contains("Gelb", text);
        Assert.DoesNotContain("Blau", text);

        // An editable combo box keeps free text.
        var editable = PdfDocumentTools.UpdateFormField(CreateForm(), "Land", new PdfFieldProperties { Name = "Land", Options = ["A", "B"], IsEditable = true });
        using var free = PdfFile.Open(editable);
        Assert.True(Field(free, "Land").IsEditable);
        Assert.Equal("Deutschland", Field(free, "Land").Value);
    }

    [Fact]
    public void UpdateFormField_RenamesARadioGroup_AllButtonsKeepTheirState()
    {
        var pdf = PdfDocumentTools.UpdateFormField(CreateForm(), "Anrede", new PdfFieldProperties { Name = "Titel", IsRequired = true });
        using var file = PdfFile.Open(pdf);
        var radios = file.GetFormFields(0).Where(f => f.Kind == PdfFormFieldKind.RadioButton).ToList();
        Assert.Equal(2, radios.Count);
        Assert.All(radios, r => Assert.Equal("Titel", r.Name));
        Assert.All(radios, r => Assert.True(r.IsRequired));
        Assert.True(radios[0].IsChecked);
        Assert.False(radios[1].IsChecked);
        Assert.Equal(new[] { "Herr", "Frau" }, radios.Select(r => r.ExportValue));
        var bitmap = file.Render(0, Scale);
        Assert.True(Pixels.IsDark(Pixels.At(bitmap, radios[0].Rect.Center.X * Scale, radios[0].Rect.Center.Y * Scale)));
    }

    [Fact]
    public void UpdateFormField_NameTakenOrFieldMissing_ThrowsGermanException()
    {
        var pdf = CreateForm();
        var taken = Assert.Throws<PdfException>(() => PdfDocumentTools.UpdateFormField(pdf, "Name", new PdfFieldProperties { Name = "Land" }));
        Assert.Equal("Ein Formularfeld mit dem Namen „Land“ ist bereits vorhanden.", taken.Message);
        var missing = Assert.Throws<PdfException>(() => PdfDocumentTools.UpdateFormField(pdf, "Fehlt", new PdfFieldProperties { Name = "X" }));
        Assert.Equal("Das Formularfeld „Fehlt“ wurde nicht gefunden.", missing.Message);
        Assert.Throws<PdfException>(() => PdfDocumentTools.UpdateFormField(pdf, "Name", new PdfFieldProperties { Name = "a.b" }));
    }

    [Fact]
    public void DuplicateFormField_CopiesKindAndProperties_NotTheValue()
    {
        var pdf = CreateForm();
        int Index(byte[] bytes, string name)
        {
            using var file = PdfFile.Open(bytes);
            return Field(file, name).AnnotationIndex;
        }

        pdf = PdfDocumentTools.DuplicateFormField(pdf, 0, Index(pdf, "Name"), "Name2", 1, new PdfRect(72, 100, 200, 24));
        pdf = PdfDocumentTools.DuplicateFormField(pdf, 0, Index(pdf, "Land"), "Land2", 0, new PdfRect(300, 300, 150, 22));
        pdf = PdfDocumentTools.DuplicateFormField(pdf, 0, Index(pdf, "Zustimmung"), "Zustimmung2", 0, new PdfRect(300, 400, 16, 16));
        pdf = PdfDocumentTools.DuplicateFormField(pdf, 0, Index(pdf, "Knopf"), "Knopf2", 0, new PdfRect(300, 450, 100, 24));
        using var file = PdfFile.Open(pdf);
        var name2 = Field(file, "Name2", 1);
        Assert.Equal(PdfFormFieldKind.Text, name2.Kind);
        Assert.Equal(string.Empty, name2.Value);
        Assert.Equal(30, name2.MaxLength);
        Assert.Equal("Ihr Name", name2.Tooltip);
        AssertRect(new PdfRect(72, 100, 200, 24), name2.Rect);

        var land2 = Field(file, "Land2");
        Assert.Equal(PdfFormFieldKind.ComboBox, land2.Kind);
        Assert.Equal(new[] { "Deutschland", "Österreich", "Schweiz" }, land2.Options);
        Assert.Equal(string.Empty, land2.Value);
        Assert.Equal("Deutschland", Field(file, "Land").Value);

        var check = Field(file, "Zustimmung2");
        Assert.Equal("Ja", check.ExportValue);
        Assert.False(check.IsChecked);
        file.SetFieldChecked(0, check.AnnotationIndex, true);
        Assert.True(Field(file, "Zustimmung2").IsChecked);
        Assert.True(Pixels.CountNonWhite(file.Render(0, Scale), Field(file, "Knopf2").Rect, Scale) > 100);

        var exception = Assert.Throws<PdfException>(() => PdfDocumentTools.DuplicateFormField(pdf, 0, Index(pdf, "Name"), "Land", 0, new PdfRect(10, 10, 50, 20)));
        Assert.Equal("Ein Formularfeld mit dem Namen „Land“ ist bereits vorhanden.", exception.Message);
    }

    [Fact]
    public void DuplicateFormField_RadioButton_JoinsItsGroupOrStartsANewOne()
    {
        var pdf = CreateForm();
        int Index(byte[] bytes)
        {
            using var file = PdfFile.Open(bytes);
            return file.GetFormFields(0).First(f => f.Name == "Anrede" && f.ExportValue == "Frau").AnnotationIndex;
        }

        pdf = PdfDocumentTools.DuplicateFormField(pdf, 0, Index(pdf), "Anrede", 0, new PdfRect(168, 260, 16, 16));
        pdf = PdfDocumentTools.DuplicateFormField(pdf, 0, Index(pdf), "Anrede", 1, new PdfRect(72, 72, 16, 16));
        pdf = PdfDocumentTools.DuplicateFormField(pdf, 0, Index(pdf), "Andere", 0, new PdfRect(72, 500, 16, 16));
        using var file = PdfFile.Open(pdf);
        var group = file.GetFormFields(0).Where(f => f.Name == "Anrede").ToList();
        Assert.Equal(new[] { "Herr", "Frau", "Frau2" }, group.Select(f => f.ExportValue));
        Assert.Equal("Frau3", Field(file, "Anrede", 1).ExportValue);
        Assert.Equal("Frau", Field(file, "Andere").ExportValue);

        // One group: checking the copy unchecks the others.
        file.SetFieldChecked(0, group[2].AnnotationIndex, true);
        var after = file.GetFormFields(0).Where(f => f.Name == "Anrede").ToList();
        Assert.Equal(new[] { false, false, true }, after.Select(f => f.IsChecked));
        Assert.False(Field(file, "Andere").IsChecked);
        var bitmap = file.Render(0, Scale);
        Assert.True(Pixels.IsDark(Pixels.At(bitmap, after[2].Rect.Center.X * Scale, after[2].Rect.Center.Y * Scale)));
        Assert.False(Pixels.IsDark(Pixels.At(bitmap, after[0].Rect.Center.X * Scale, after[0].Rect.Center.Y * Scale)));
    }
}
