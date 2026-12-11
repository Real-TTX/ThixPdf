using ThixPdf.Core.Business;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Tests;

/// <summary>The page design in the business layer: watermark, header and footer with page numbers, form fields placed like in Word.</summary>
public sealed class PageDesignTests
{
    [Fact]
    public void A_watermark_is_checked_and_reads_back_into_its_dialog()
    {
        var form = PageDesignService.WatermarkFormOf(null);
        Assert.Equal("VERTRAULICH", form.Text);
        Assert.Equal("", form.Pages);

        var watermark = PageDesignService.ToWatermark(form with { Text = "  ENTWURF \r\nintern ", OpacityPercent = 40, Rotation = 120, BehindContent = true }, 4);
        Assert.Equal("ENTWURF \nintern", watermark.Text);
        Assert.Equal(102, watermark.Color.A);
        Assert.Equal(90, watermark.Rotation);
        Assert.True(watermark.BehindContent);
        Assert.Null(watermark.Pages); // every page, also those added later

        var some = PageDesignService.ToWatermark(form with { Pages = "2-3" }, 4);
        Assert.Equal([1, 2], some.Pages);
        var back = PageDesignService.WatermarkFormOf(some);
        Assert.Equal("2-3", back.Pages);
        Assert.Equal(form.Color, back.Color, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(25, back.OpacityPercent);

        Assert.Equal("Text", Assert.Throws<BusinessException>(() => PageDesignService.ToWatermark(form with { Text = " " }, 4)).Field);
        Assert.Equal("FontSize", Assert.Throws<BusinessException>(() => PageDesignService.ToWatermark(form with { FontSize = 4 }, 4)).Field);
        Assert.Equal("Opacity", Assert.Throws<BusinessException>(() => PageDesignService.ToWatermark(form with { OpacityPercent = 1 }, 4)).Field);
        Assert.Equal("Pages", Assert.Throws<BusinessException>(() => PageDesignService.ToWatermark(form with { Pages = "9" }, 4)).Field);
    }

    [Fact]
    public void Header_and_footer_know_page_and_pages_and_nothing_else()
    {
        var form = PageDesignService.HeaderFooterFormOf(null);
        Assert.Equal("Seite {page} von {pages}", form.FooterCenter);

        var headerFooter = PageDesignService.ToHeaderFooter(form with { HeaderLeft = " Mietvertrag ", MarginMillimetres = 15, FirstNumber = 3 }, 5);
        Assert.Equal("Mietvertrag", headerFooter.HeaderLeft);
        Assert.Equal(15 / 25.4 * 72, headerFooter.Margin, 6);
        Assert.Equal(3, headerFooter.FirstNumber);
        Assert.Null(headerFooter.Pages);
        Assert.Equal(15, PageDesignService.HeaderFooterFormOf(headerFooter).MarginMillimetres);

        Assert.Equal("HeaderRight", Assert.Throws<BusinessException>(() => PageDesignService.ToHeaderFooter(form with { HeaderRight = "{datum}" }, 5)).Field);
        Assert.Equal("FooterCenter", Assert.Throws<BusinessException>(() => PageDesignService.ToHeaderFooter(form with { FooterCenter = "" }, 5)).Field);
        Assert.Equal("Margin", Assert.Throws<BusinessException>(() => PageDesignService.ToHeaderFooter(form with { MarginMillimetres = 80 }, 5)).Field);
        Assert.Equal("FirstNumber", Assert.Throws<BusinessException>(() => PageDesignService.ToHeaderFooter(form with { FirstNumber = -1 }, 5)).Field);
        Assert.Equal("Seite 2 von 7", PageDesignService.Preview("Seite {page} von {pages}", 2, 7));
    }

    [Fact]
    public void Page_numbers_go_into_one_place_and_keep_the_other_texts()
    {
        var existing = new PdfHeaderFooter { HeaderLeft = "Angebot", FooterCenter = "Seite {page}" };
        var numbered = PageDesignService.WithPageNumbers(existing, PdfPagePosition.BottomRight, "{page} / {pages}", 9, "", 3);
        Assert.Equal("Angebot", numbered.HeaderLeft);
        Assert.Equal("Seite {page}", numbered.FooterCenter);
        Assert.Equal("{page} / {pages}", numbered.FooterRight);
        Assert.Equal(9, numbered.FontSize);

        var fresh = PageDesignService.WithPageNumbers(null, PdfPagePosition.TopCenter, "– {page} –", 10, "2-", 3);
        Assert.Equal("– {page} –", fresh.HeaderCenter);
        Assert.Equal([1, 2], fresh.Pages);
        Assert.Equal("Format", Assert.Throws<BusinessException>(() => PageDesignService.WithPageNumbers(null, PdfPagePosition.TopCenter, "Seite", 10, "", 3)).Field);
    }

    [Fact]
    public void Pages_read_back_as_ranges()
    {
        Assert.Equal("", PageDesignService.PagesText(null));
        Assert.Equal("1-3, 5, 7-8", PageDesignService.PagesText([0, 1, 2, 4, 6, 7]));
        Assert.Equal("2", PageDesignService.PagesText([1, 1]));
        Assert.Null(PageDesignService.PagesOrEvery(" ", 3));
    }

    [Fact]
    public void A_field_goes_in_with_a_free_name_and_radio_buttons_join_their_group()
    {
        var rect = new PdfRect(10, 10, 100, 20);
        var text = PageDesignService.QuickField(PdfNewFieldKind.Text, 0, rect, ["Textfeld1"]);
        Assert.Equal("Textfeld2", text.Name);
        Assert.Empty(text.Options);

        var combo = PageDesignService.QuickField(PdfNewFieldKind.ComboBox, 0, rect, []);
        Assert.Equal(PageDesignService.DefaultOptions, combo.Options);

        var radio = PageDesignService.QuickField(PdfNewFieldKind.RadioButton, 0, rect, []);
        Assert.Equal("Optionsgruppe1", radio.Name);
        Assert.Equal("Option1", radio.ExportValue);
        var second = PageDesignService.QuickField(PdfNewFieldKind.RadioButton, 0, rect, ["Optionsgruppe1"], "Optionsgruppe1");
        Assert.Equal("Optionsgruppe1", second.Name);
        Assert.Equal("Option2", second.ExportValue);
    }

    [Fact]
    public void Field_properties_are_checked_against_the_other_names()
    {
        var field = new PdfFormField { AnnotationIndex = 0, Name = "Mieter", Kind = PdfFormFieldKind.ComboBox, Rect = new PdfRect(0, 0, 10, 10), Options = ["a", "b"] };
        var form = PageDesignService.FieldFormOf(field);
        Assert.Equal("a\nb", form.Options);

        var properties = PageDesignService.ToFieldProperties(field, form with { Name = "Mieterin", Options = "x\ny\nx", IsEditable = true, IsMultiSelect = true }, ["Mieter", "Ort"]);
        Assert.Equal("Mieterin", properties.Name);
        Assert.Equal(["x", "y"], properties.Options);
        Assert.True(properties.IsEditable);
        Assert.False(properties.IsMultiSelect); // only list boxes choose several

        Assert.Equal("Mieter", PageDesignService.ToFieldProperties(field, form, ["Mieter"]).Name); // its own name is no conflict
        Assert.Equal("Name", Assert.Throws<BusinessException>(() => PageDesignService.ToFieldProperties(field, form with { Name = "Ort" }, ["Mieter", "Ort"])).Field);
        Assert.Equal("Options", Assert.Throws<BusinessException>(() => PageDesignService.ToFieldProperties(field, form with { Options = " " }, [])).Field);
        Assert.Equal("FontSize", Assert.Throws<BusinessException>(() => PageDesignService.ToFieldProperties(field, form with { FontSize = 2 }, [])).Field);
    }
}
