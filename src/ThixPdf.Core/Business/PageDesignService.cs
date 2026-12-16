using System.Globalization;
using System.Text.RegularExpressions;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Core.Business;

/// <summary>What the dialog Wasserzeichen holds: the text and its look, on every page or the given ones ("" = every page, also pages added later).</summary>
public sealed record WatermarkForm(string Text, PdfFontFamily Family, bool Bold, double FontSize, string Color, int OpacityPercent, double Rotation, bool BehindContent, string Pages);

/// <summary>What the dialog Kopf- und Fußzeile holds: three texts at the top, three at the bottom ({page}, {pages}), their look, distance, first number, pages.</summary>
public sealed record HeaderFooterForm(
    string HeaderLeft,
    string HeaderCenter,
    string HeaderRight,
    string FooterLeft,
    string FooterCenter,
    string FooterRight,
    PdfFontFamily Family,
    double FontSize,
    string Color,
    double MarginMillimetres,
    int FirstNumber,
    string Pages);

/// <summary>What the dialog of a form field's properties holds.</summary>
public sealed record FieldPropertiesForm(string Name, string Tooltip, bool IsRequired, bool IsReadOnly, double FontSize, int MaxLength, bool IsMultiline, string Options, bool IsEditable, bool IsMultiSelect);

/// <summary>
/// The page design of ThixPdf in the business layer: watermark, header and footer (page numbers), and form fields placed like in Word – inserted at once
/// with a free name, their properties changed later. The checks name their field (<see cref="BusinessException.Field"/>); the dialogs only show them.
/// </summary>
public static partial class PageDesignService
{
    public const int MaxHeaderFooterLength = 120;

    /// <summary>The choices of a new list or combo box until the user names his own.</summary>
    public static IReadOnlyList<string> DefaultOptions { get; } = ["Option 1", "Option 2", "Option 3"];

    // ===== Watermark =====

    /// <summary>The dialog's values for the document's watermark (none yet: VERTRAULICH, grey, 45°, a quarter opaque).</summary>
    public static WatermarkForm WatermarkFormOf(PdfWatermark? watermark) => watermark is null
        ? new WatermarkForm("VERTRAULICH", PdfFontFamily.Sans, true, 72, MarkupPalette.Ink[3].Color, 25, 45, false, "")
        : new WatermarkForm(watermark.Text, watermark.Family, watermark.Bold, watermark.FontSize, Hex(watermark.Color), (int)Math.Round(watermark.Color.A / 2.55),
            watermark.Rotation, watermark.BehindContent, PagesText(watermark.Pages));

    /// <summary>The checked watermark as the engine takes it.</summary>
    public static PdfWatermark ToWatermark(WatermarkForm form, int pageCount)
    {
        ArgumentNullException.ThrowIfNull(form);
        var text = (form.Text ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        if (text.Length == 0)
        {
            throw new BusinessException(T("Bitte geben Sie den Text des Wasserzeichens ein.", "Please enter the text of the watermark."), "Text");
        }

        if (text.Length > PdfToolService.MaxWatermarkLength)
        {
            throw new BusinessException(F("Der Text darf höchstens {0} Zeichen lang sein.", "The text can be at most {0} characters long.", PdfToolService.MaxWatermarkLength), "Text");
        }

        if (!double.IsFinite(form.FontSize) || form.FontSize < 8 || form.FontSize > 200)
        {
            throw new BusinessException(T("Die Schriftgröße muss zwischen 8 und 200 pt liegen.", "The font size must be between 8 and 200 pt."), "FontSize");
        }

        if (form.OpacityPercent is < 5 or > 100)
        {
            throw new BusinessException(T("Die Deckkraft muss zwischen 5 und 100 % liegen.", "The opacity must be between 5 and 100%."), "Opacity");
        }

        var color = ColorOf(form.Color);
        return new PdfWatermark
        {
            Text = text,
            Family = form.Family,
            Bold = form.Bold,
            FontSize = form.FontSize,
            Color = new PdfColor(color.R, color.G, color.B, (byte)Math.Round(form.OpacityPercent * 2.55)),
            Rotation = double.IsFinite(form.Rotation) ? Math.Clamp(form.Rotation, -90, 90) : 45,
            BehindContent = form.BehindContent,
            Pages = PagesOrEvery(form.Pages, pageCount),
        };
    }

    // ===== Header and footer =====

    /// <summary>The dialog's values for the document's header and footer (none yet: "Seite {page} von {pages}" in the middle of the footer).</summary>
    public static HeaderFooterForm HeaderFooterFormOf(PdfHeaderFooter? headerFooter) => headerFooter is null
        ? new HeaderFooterForm("", "", "", "", "Seite {page} von {pages}", "", PdfFontFamily.Sans, 10, MarkupPalette.Text, 10, 1, "")
        : new HeaderFooterForm(headerFooter.HeaderLeft, headerFooter.HeaderCenter, headerFooter.HeaderRight, headerFooter.FooterLeft, headerFooter.FooterCenter,
            headerFooter.FooterRight, headerFooter.Family, headerFooter.FontSize, Hex(headerFooter.Color), Math.Round(headerFooter.Margin / 72 * 25.4, 1),
            headerFooter.FirstNumber, PagesText(headerFooter.Pages));

    /// <summary>The checked header and footer as the engine takes them: at least one text, only {page} and {pages} as fields.</summary>
    public static PdfHeaderFooter ToHeaderFooter(HeaderFooterForm form, int pageCount)
    {
        ArgumentNullException.ThrowIfNull(form);
        var texts = new[]
        {
            ("HeaderLeft", form.HeaderLeft), ("HeaderCenter", form.HeaderCenter), ("HeaderRight", form.HeaderRight),
            ("FooterLeft", form.FooterLeft), ("FooterCenter", form.FooterCenter), ("FooterRight", form.FooterRight),
        }.Select(entry => (entry.Item1, Text: CheckSlot(entry.Item2, entry.Item1))).ToList();
        if (texts.All(entry => entry.Text.Length == 0))
        {
            throw new BusinessException(T("Bitte schreiben Sie etwas in die Kopf- oder Fußzeile – oder entfernen Sie sie.", "Please write something in the header or footer – or remove them."), "FooterCenter");
        }

        if (!double.IsFinite(form.FontSize) || form.FontSize < 6 || form.FontSize > 48)
        {
            throw new BusinessException(T("Die Schriftgröße muss zwischen 6 und 48 pt liegen.", "The font size must be between 6 and 48 pt."), "FontSize");
        }

        if (!double.IsFinite(form.MarginMillimetres) || form.MarginMillimetres < 0 || form.MarginMillimetres > 50)
        {
            throw new BusinessException(T("Der Abstand zum Rand muss zwischen 0 und 50 mm liegen.", "The distance from the edge must be between 0 and 50 mm."), "Margin");
        }

        if (form.FirstNumber is < 0 or > 99999)
        {
            throw new BusinessException(T("Die erste Seitenzahl muss zwischen 0 und 99999 liegen.", "The first page number must be between 0 and 99999."), "FirstNumber");
        }

        return new PdfHeaderFooter
        {
            HeaderLeft = texts[0].Text,
            HeaderCenter = texts[1].Text,
            HeaderRight = texts[2].Text,
            FooterLeft = texts[3].Text,
            FooterCenter = texts[4].Text,
            FooterRight = texts[5].Text,
            Family = form.Family,
            FontSize = form.FontSize,
            Color = ToPdf(ColorOf(form.Color)),
            Margin = form.MarginMillimetres / 25.4 * 72,
            FirstNumber = form.FirstNumber,
            Pages = PagesOrEvery(form.Pages, pageCount),
        };
    }

    /// <summary>
    /// Seitenzahlen: <paramref name="format"/> into one of the six places of the header and footer – the other texts of an existing one stay.
    /// </summary>
    public static PdfHeaderFooter WithPageNumbers(PdfHeaderFooter? existing, PdfPagePosition position, string format, double fontSize, string pages, int pageCount)
    {
        var text = (format ?? "").Trim();
        if (!text.Contains("{page}", StringComparison.Ordinal))
        {
            throw new BusinessException(T("Das Format braucht {page} für die Seitenzahl, z. B. „Seite {page} von {pages}“.", "The format needs {page} for the page number, e.g. “Page {page} of {pages}”."), "Format");
        }

        text = CheckSlot(text, "Format");
        if (!double.IsFinite(fontSize) || fontSize < 6 || fontSize > 48)
        {
            throw new BusinessException(T("Die Schriftgröße muss zwischen 6 und 48 pt liegen.", "The font size must be between 6 and 48 pt."), "FontSize");
        }

        var start = existing ?? new PdfHeaderFooter();
        var placed = position switch
        {
            PdfPagePosition.TopLeft => start with { HeaderLeft = text },
            PdfPagePosition.TopCenter => start with { HeaderCenter = text },
            PdfPagePosition.TopRight => start with { HeaderRight = text },
            PdfPagePosition.BottomLeft => start with { FooterLeft = text },
            PdfPagePosition.BottomRight => start with { FooterRight = text },
            _ => start with { FooterCenter = text },
        };
        return placed with { FontSize = fontSize, Pages = PagesOrEvery(pages, pageCount) };
    }

    /// <summary>The text of a place with its page numbers filled in, as the page shows it (previews: "Seite 1 von 4").</summary>
    public static string Preview(string text, int page, int pages) =>
        (text ?? "").Replace("{page}", page.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{pages}", pages.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    private static string CheckSlot(string? text, string field)
    {
        var trimmed = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (trimmed.Length > MaxHeaderFooterLength)
        {
            throw new BusinessException(F("Ein Text darf höchstens {0} Zeichen lang sein.", "A text can be at most {0} characters long.", MaxHeaderFooterLength), field);
        }

        foreach (Match match in PlaceholderRegex().Matches(trimmed))
        {
            if (match.Value is not ("{page}" or "{pages}"))
            {
                throw new BusinessException(F("„{0}“ kennt ThixPdf nicht – möglich sind {{page}} (Seitenzahl) und {{pages}} (Anzahl der Seiten).", "ThixPdf doesn’t know “{0}” – possible are {{page}} (page number) and {{pages}} (number of pages).", match.Value), field);
            }
        }

        return trimmed;
    }

    // ===== Form fields like in Word =====

    /// <summary>
    /// A field inserted with one click (no dialog): a free name of its kind, three choices for lists; a radio button joins <paramref name="radioGroup"/>
    /// (the group being placed) or starts a new one. Its properties are changed later (<see cref="ToFieldProperties"/>).
    /// </summary>
    public static PdfNewField QuickField(PdfNewFieldKind kind, int pageIndex, PdfRect rect, IReadOnlyCollection<string> existingNames, string? radioGroup = null)
    {
        var isRadio = kind == PdfNewFieldKind.RadioButton;
        var name = isRadio && radioGroup is { Length: > 0 } group ? group : PdfToolService.SuggestFieldName(kind, existingNames);
        var buttons = isRadio ? existingNames.Count(existing => existing == name) : 0;
        return new PdfNewField
        {
            PageIndex = pageIndex,
            Rect = rect,
            Kind = kind,
            Name = name,
            Options = kind is PdfNewFieldKind.ComboBox or PdfNewFieldKind.ListBox ? DefaultOptions : [],
            ExportValue = isRadio ? $"Option{buttons + 1}" : null,
        };
    }

    /// <summary>The dialog's values for a field.</summary>
    public static FieldPropertiesForm FieldFormOf(PdfFormField field) =>
        new(field.Name, field.Tooltip ?? "", field.IsRequired, field.IsReadOnly, field.FontSize, field.MaxLength, field.IsMultiline, string.Join("\n", field.Options),
            field.IsEditable, field.IsMultiSelect);

    /// <summary>
    /// The checked properties of <paramref name="field"/>: a new name must be free (a radio group keeps its buttons together), lists need choices, the font
    /// size is 0 (automatic) or 4 … 72 pt.
    /// </summary>
    public static PdfFieldProperties ToFieldProperties(PdfFormField field, FieldPropertiesForm form, IEnumerable<string> existingNames)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(form);
        var name = PdfToolService.CheckFieldName(form.Name, existingNames.Where(existing => !string.Equals(existing, field.Name, StringComparison.Ordinal)));
        var hasOptions = field.Kind is PdfFormFieldKind.ComboBox or PdfFormFieldKind.ListBox;
        if (!double.IsFinite(form.FontSize) || (form.FontSize != 0 && (form.FontSize < 4 || form.FontSize > 72)))
        {
            throw new BusinessException(T("Die Schriftgröße ist 0 (automatisch) oder liegt zwischen 4 und 72 pt.", "The font size is 0 (automatic) or between 4 and 72 pt."), "FontSize");
        }

        if (form.MaxLength is < 0 or > 10000)
        {
            throw new BusinessException(T("Die Länge liegt zwischen 0 (unbegrenzt) und 10000 Zeichen.", "The length is between 0 (unlimited) and 10000 characters."), "MaxLength");
        }

        return new PdfFieldProperties
        {
            Name = name,
            Tooltip = (form.Tooltip ?? "").Trim() is { Length: > 0 } tooltip ? tooltip : null,
            IsRequired = form.IsRequired,
            IsReadOnly = form.IsReadOnly,
            FontSize = form.FontSize,
            MaxLength = field.Kind == PdfFormFieldKind.Text ? form.MaxLength : 0,
            IsMultiline = field.Kind == PdfFormFieldKind.Text && form.IsMultiline,
            Options = hasOptions ? PdfToolService.OptionsOf(form.Options) : [],
            IsEditable = field.Kind == PdfFormFieldKind.ComboBox && form.IsEditable,
            IsMultiSelect = field.Kind == PdfFormFieldKind.ListBox && form.IsMultiSelect,
        };
    }

    // ===== Helpers =====

    /// <summary>"" = every page (null for the engine: also pages added later); else the pages of the range.</summary>
    public static IReadOnlyList<int>? PagesOrEvery(string? text, int pageCount) =>
        string.IsNullOrWhiteSpace(text) ? null : PdfToolService.PagesOf(text, pageCount);

    /// <summary>0-based pages as the dialogs show them: "1-3, 5" (null: "" = every page).</summary>
    public static string PagesText(IReadOnlyList<int>? pages)
    {
        if (pages is null || pages.Count == 0)
        {
            return "";
        }

        var sorted = pages.Distinct().Order().ToList();
        var parts = new List<string>();
        var start = sorted[0];
        var previous = start;
        foreach (var page in sorted.Skip(1).Append(int.MinValue))
        {
            if (page == previous + 1)
            {
                previous = page;
                continue;
            }

            parts.Add(start == previous ? $"{start + 1}" : $"{start + 1}-{previous + 1}");
            start = previous = page;
        }

        return string.Join(", ", parts);
    }

    private static ColorValue ColorOf(string? hex) => ColorValue.Parse(string.IsNullOrWhiteSpace(hex) ? MarkupPalette.Text : hex);

    private static PdfColor ToPdf(ColorValue color) => new(color.R, color.G, color.B, color.A);

    private static string Hex(PdfColor color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex PlaceholderRegex();
}
