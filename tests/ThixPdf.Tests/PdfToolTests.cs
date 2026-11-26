using ThixPdf.Core.Business;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Tests;

/// <summary>The checks of the page and document tools in the business layer: page ranges, field names, watermark, page numbers, splitting.</summary>
public sealed class PdfToolTests
{
    [Fact]
    public void Page_ranges_are_read_like_a_print_dialog()
    {
        Assert.Equal([0, 1, 2, 3, 4], PdfToolService.PagesOf(null, 5));
        Assert.Equal([0, 1, 2, 4], PdfToolService.PagesOf("1-3, 5", 5));
        Assert.Equal([3, 4], PdfToolService.PagesOf("4-", 5));
        Assert.Equal([2, 1], PdfToolService.PagesOf("3; 2; 3", 5));
        Assert.Equal([1, 2, 3], PdfToolService.PagesOf("4-2", 5));

        Assert.Equal("Pages", Assert.Throws<BusinessException>(() => PdfToolService.PagesOf("6", 5)).Field);
        Assert.Equal("Pages", Assert.Throws<BusinessException>(() => PdfToolService.PagesOf("0", 5)).Field);
        Assert.Equal("Pages", Assert.Throws<BusinessException>(() => PdfToolService.PagesOf("a-b", 5)).Field);
        Assert.Equal("Pages", Assert.Throws<BusinessException>(() => PdfToolService.PagesOf(" , ", 5)).Field);
        Assert.Equal("Pages", Assert.Throws<BusinessException>(() => PdfToolService.PagesOf("1", 0)).Field);
    }

    [Fact]
    public void A_field_needs_a_free_name_without_a_dot()
    {
        string[] existing = ["Mieter", "Textfeld1"];
        Assert.Equal("Vermieter", PdfToolService.CheckFieldName(" Vermieter ", existing));
        Assert.Equal("Name", Assert.Throws<BusinessException>(() => PdfToolService.CheckFieldName("", existing)).Field);
        Assert.Equal("Name", Assert.Throws<BusinessException>(() => PdfToolService.CheckFieldName("Mieter", existing)).Field);
        Assert.Equal("Name", Assert.Throws<BusinessException>(() => PdfToolService.CheckFieldName("a.b", existing)).Field);
        Assert.Equal("Name", Assert.Throws<BusinessException>(() => PdfToolService.CheckFieldName(new string('x', 81), existing)).Field);

        Assert.Equal("Textfeld2", PdfToolService.SuggestFieldName(PdfNewFieldKind.Text, existing));
        Assert.Equal("Kontrollkästchen1", PdfToolService.SuggestFieldName(PdfNewFieldKind.CheckBox, existing));
    }

    [Fact]
    public void A_list_field_needs_its_choices()
    {
        Assert.Equal(["Ja", "Nein"], PdfToolService.OptionsOf("Ja\n Nein \nJa\n\n"));
        Assert.Equal("Options", Assert.Throws<BusinessException>(() => PdfToolService.OptionsOf(" \n ")).Field);

        var settings = new FieldSettings(PdfNewFieldKind.ComboBox, "Anrede", "Frau\nHerr\nDivers", IsRequired: true, "Bitte wählen", "");
        var field = PdfToolService.ToNewField(settings, 0, new PdfRect(72, 100, 120, 20), []);
        Assert.Equal("Anrede", field.Name);
        Assert.Equal(["Frau", "Herr", "Divers"], field.Options);
        Assert.True(field.IsRequired);
        Assert.Equal("Options", Assert.Throws<BusinessException>(() => PdfToolService.ToNewField(settings with { Options = "" }, 0, default, [])).Field);
    }

    [Fact]
    public void Watermark_and_page_numbers_are_checked()
    {
        var watermark = PdfToolService.Check(new WatermarkSettings(" ENTWURF ", 72, "#151515", 25, 45, ""), 3);
        Assert.Equal("ENTWURF", watermark.Text);
        Assert.Equal("Text", Assert.Throws<BusinessException>(() => PdfToolService.Check(watermark with { Text = " " }, 3)).Field);
        Assert.Equal("FontSize", Assert.Throws<BusinessException>(() => PdfToolService.Check(watermark with { FontSize = 4 }, 3)).Field);
        Assert.Equal("Opacity", Assert.Throws<BusinessException>(() => PdfToolService.Check(watermark with { OpacityPercent = 0 }, 3)).Field);
        Assert.Equal("Pages", Assert.Throws<BusinessException>(() => PdfToolService.Check(watermark with { Pages = "9" }, 3)).Field);

        var numbers = PdfToolService.Check(new PageNumberSettings("Seite {page} von {pages}", PdfPagePosition.BottomCenter, 10, "2-"), 3);
        Assert.Equal("Seite {page} von {pages}", numbers.Format);
        Assert.Equal("Format", Assert.Throws<BusinessException>(() => PdfToolService.Check(numbers with { Format = "Seite" }, 3)).Field);
    }

    [Fact]
    public void Splitting_makes_parts_of_the_chosen_size()
    {
        var parts = PdfToolService.SplitParts(2, 5);
        Assert.Equal(3, parts.Count);
        Assert.Equal([0, 1], parts[0]);
        Assert.Equal([4], parts[2]);
        Assert.Equal("PagesPerPart", Assert.Throws<BusinessException>(() => PdfToolService.SplitParts(5, 5)).Field);
        Assert.Equal("PagesPerPart", Assert.Throws<BusinessException>(() => PdfToolService.SplitParts(1, 1)).Field);
        Assert.Equal("Vertrag (Teil 2).pdf", PdfToolService.PartFileName("Vertrag.pdf", 2));
    }

    [Fact]
    public void A_digital_signature_needs_a_certificate_file()
    {
        Assert.Equal("Certificate", Assert.Throws<BusinessException>(() => PdfToolService.Check(new DigitalSignatureSettings("", "", "", "", true))).Field);
        Assert.Equal("Certificate", Assert.Throws<BusinessException>(() => PdfToolService.Check(new DigitalSignatureSettings(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pfx"), "", "", "", true))).Field);
        Assert.Equal("26.11.2026", PdfToolService.Today(new DateTimeOffset(2026, 11, 26, 8, 0, 0, TimeSpan.Zero)));
    }
}
