using System.Globalization;
using System.Text.RegularExpressions;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Core.Business;

/// <summary>Wasserzeichen (Bearbeiten › Wasserzeichen): the text, its size, colour, opacity and angle, on all pages or the given ones.</summary>
public sealed record WatermarkSettings(string Text, double FontSize, string Color, int OpacityPercent, double Rotation, string Pages);

/// <summary>Seitenzahlen (Bearbeiten › Seitenzahlen): the format with {page} and {pages}, where, how large, on which pages.</summary>
public sealed record PageNumberSettings(string Format, PdfPagePosition Position, double FontSize, string Pages);

/// <summary>A new form field (Formular): its kind, unique name, the choices of a list, required, the tooltip, the group of a radio button.</summary>
public sealed record FieldSettings(PdfNewFieldKind Kind, string Name, string Options, bool IsRequired, string Tooltip, string DefaultValue);

/// <summary>Digital signieren: the certificate file (.pfx/.p12), its password, why and where, visible on the page or not.</summary>
public sealed record DigitalSignatureSettings(string CertificateFile, string Password, string Reason, string Location, bool IsVisible);

/// <summary>
/// The checks of ThixPdf's page and document tools, in the business layer (the dialogs only show them): page ranges ("1-3, 5"), names of
/// form fields, watermark, page numbers, splitting, the digital signature. Every refusal names its field (<see cref="BusinessException.Field"/>).
/// </summary>
public static partial class PdfToolService
{
    public const int MaxWatermarkLength = 60;
    public const int MaxFieldNameLength = 80;

    /// <summary>"1-3, 5, 8-" → 0-based pages in order (each once); empty = all pages. Refused at the field "Pages".</summary>
    public static IReadOnlyList<int> PagesOf(string? text, int pageCount)
    {
        if (pageCount <= 0)
        {
            throw new BusinessException("Das Dokument hat keine Seiten.", "Pages");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return [.. Enumerable.Range(0, pageCount)];
        }

        var pages = new List<int>();
        foreach (var part in text.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var match = RangeRegex().Match(part);
            if (!match.Success)
            {
                throw new BusinessException($"„{part}“ ist keine Seitenangabe. Beispiel: 1-3, 5, 8-", "Pages");
            }

            var from = int.Parse(match.Groups["from"].Value, CultureInfo.InvariantCulture);
            var to = match.Groups["dash"].Success
                ? match.Groups["to"].Success ? int.Parse(match.Groups["to"].Value, CultureInfo.InvariantCulture) : pageCount
                : from;
            if (from < 1 || to < 1 || from > pageCount || to > pageCount)
            {
                throw new BusinessException($"Das Dokument hat {pageCount} Seiten – „{part}“ liegt außerhalb.", "Pages");
            }

            if (to < from)
            {
                (from, to) = (to, from);
            }

            for (var page = from; page <= to; page++)
            {
                if (!pages.Contains(page - 1))
                {
                    pages.Add(page - 1);
                }
            }
        }

        return pages.Count > 0 ? pages : throw new BusinessException("Bitte geben Sie Seiten an.", "Pages");
    }

    /// <summary>The name of a new form field: not empty, not too long, no dot (PDF builds hierarchies with it), not taken. Returns it trimmed.</summary>
    public static string CheckFieldName(string? name, IEnumerable<string> existing)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0)
        {
            throw new BusinessException("Bitte geben Sie dem Feld einen Namen.", "Name");
        }

        if (trimmed.Length > MaxFieldNameLength)
        {
            throw new BusinessException($"Der Name darf höchstens {MaxFieldNameLength} Zeichen lang sein.", "Name");
        }

        if (trimmed.Contains('.'))
        {
            throw new BusinessException("Der Name darf keinen Punkt enthalten.", "Name");
        }

        if (existing.Any(other => string.Equals(other, trimmed, StringComparison.Ordinal)))
        {
            throw new BusinessException($"Ein Feld „{trimmed}“ gibt es schon. Bitte wählen Sie einen anderen Namen.", "Name");
        }

        return trimmed;
    }

    /// <summary>"Textfeld1", "Textfeld2" … – the first name of the kind not taken.</summary>
    public static string SuggestFieldName(PdfNewFieldKind kind, IEnumerable<string> existing)
    {
        var baseName = kind switch
        {
            PdfNewFieldKind.CheckBox => "Kontrollkästchen",
            PdfNewFieldKind.RadioButton => "Optionsgruppe",
            PdfNewFieldKind.ComboBox => "Auswahl",
            PdfNewFieldKind.ListBox => "Liste",
            PdfNewFieldKind.Signature => "Unterschrift",
            PdfNewFieldKind.PushButton => "Schaltfläche",
            _ => "Textfeld",
        };
        var taken = existing.ToHashSet(StringComparer.Ordinal);
        var number = 1;
        while (taken.Contains($"{baseName}{number}"))
        {
            number++;
        }

        return $"{baseName}{number}";
    }

    /// <summary>The choices of a list field: one per line, at least one, each once. Refused at the field "Options".</summary>
    public static IReadOnlyList<string> OptionsOf(string? text)
    {
        var options = (text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToList();
        return options.Count > 0 ? options : throw new BusinessException("Bitte geben Sie mindestens eine Auswahl an (eine je Zeile).", "Options");
    }

    /// <summary>The new field as the engine takes it (all checks done).</summary>
    public static PdfNewField ToNewField(FieldSettings settings, int pageIndex, PdfRect rect, IEnumerable<string> existingNames)
    {
        var isRadio = settings.Kind == PdfNewFieldKind.RadioButton;
        var name = isRadio ? CheckRadioGroup(settings.Name) : CheckFieldName(settings.Name, existingNames);
        var options = settings.Kind is PdfNewFieldKind.ComboBox or PdfNewFieldKind.ListBox ? OptionsOf(settings.Options) : [];
        return new PdfNewField
        {
            PageIndex = pageIndex,
            Rect = rect,
            Kind = settings.Kind,
            Name = name,
            Options = options,
            IsRequired = settings.IsRequired,
            Tooltip = settings.Tooltip.Trim(),
            DefaultValue = settings.DefaultValue.Trim(),
            ExportValue = isRadio ? (settings.DefaultValue.Trim() is { Length: > 0 } value ? value : "Option") : null,
        };
    }

    /// <summary>A radio button joins its group by name (several buttons share it); only the name's form is checked.</summary>
    private static string CheckRadioGroup(string? name) => CheckFieldName(name, []);

    /// <summary>The checks of a watermark; returns it cleaned up.</summary>
    public static WatermarkSettings Check(WatermarkSettings settings, int pageCount)
    {
        var text = (settings.Text ?? "").Trim();
        if (text.Length == 0)
        {
            throw new BusinessException("Bitte geben Sie den Text des Wasserzeichens ein.", "Text");
        }

        if (text.Length > MaxWatermarkLength)
        {
            throw new BusinessException($"Der Text darf höchstens {MaxWatermarkLength} Zeichen lang sein.", "Text");
        }

        if (!double.IsFinite(settings.FontSize) || settings.FontSize < 8 || settings.FontSize > 200)
        {
            throw new BusinessException("Die Schriftgröße muss zwischen 8 und 200 pt liegen.", "FontSize");
        }

        if (settings.OpacityPercent is < 5 or > 100)
        {
            throw new BusinessException("Die Deckkraft muss zwischen 5 und 100 % liegen.", "Opacity");
        }

        _ = PagesOf(settings.Pages, pageCount);
        return settings with { Text = text, Rotation = double.IsFinite(settings.Rotation) ? Math.Clamp(settings.Rotation, -90, 90) : 45 };
    }

    /// <summary>The checks of page numbers: the format must contain {page}.</summary>
    public static PageNumberSettings Check(PageNumberSettings settings, int pageCount)
    {
        var format = (settings.Format ?? "").Trim();
        if (!format.Contains("{page}", StringComparison.Ordinal))
        {
            throw new BusinessException("Das Format braucht {page} für die Seitenzahl, z. B. „Seite {page} von {pages}“.", "Format");
        }

        if (!double.IsFinite(settings.FontSize) || settings.FontSize < 6 || settings.FontSize > 48)
        {
            throw new BusinessException("Die Schriftgröße muss zwischen 6 und 48 pt liegen.", "FontSize");
        }

        _ = PagesOf(settings.Pages, pageCount);
        return settings with { Format = format };
    }

    /// <summary>Teilen: every <paramref name="pagesPerPart"/> pages a new file; at least 1 and fewer than all.</summary>
    public static IReadOnlyList<IReadOnlyList<int>> SplitParts(int pagesPerPart, int pageCount)
    {
        if (pageCount < 2)
        {
            throw new BusinessException("Ein Dokument mit einer Seite lässt sich nicht teilen.", "PagesPerPart");
        }

        if (pagesPerPart < 1 || pagesPerPart >= pageCount)
        {
            throw new BusinessException($"Bitte wählen Sie 1 bis {pageCount - 1} Seiten je Teil.", "PagesPerPart");
        }

        return [.. Enumerable.Range(0, (pageCount + pagesPerPart - 1) / pagesPerPart)
            .Select(part => (IReadOnlyList<int>)[.. Enumerable.Range(part * pagesPerPart, Math.Min(pagesPerPart, pageCount - part * pagesPerPart))])];
    }

    /// <summary>"Vertrag (Teil 2).pdf" next to the original name.</summary>
    public static string PartFileName(string baseName, int part) => $"{Path.GetFileNameWithoutExtension(baseName)} (Teil {part}).pdf";

    /// <summary>The checks of a digital signature: the certificate file is there and has a sensible size.</summary>
    public static DigitalSignatureSettings Check(DigitalSignatureSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.CertificateFile) || !File.Exists(settings.CertificateFile))
        {
            throw new BusinessException("Bitte wählen Sie Ihr Zertifikat (.pfx oder .p12).", "Certificate");
        }

        if (new FileInfo(settings.CertificateFile).Length is 0 or > 1_000_000)
        {
            throw new BusinessException("Diese Datei ist kein Zertifikat.", "Certificate");
        }

        return settings with { Reason = settings.Reason.Trim(), Location = settings.Location.Trim() };
    }

    /// <summary>Today as Ausfüllen › Datum writes it: 26.11.2026.</summary>
    public static string Today(DateTimeOffset now) => now.ToString("dd.MM.yyyy", CultureInfo.GetCultureInfo("de-DE"));

    [GeneratedRegex(@"^(?<from>\d{1,5})\s*(?<dash>-\s*(?<to>\d{1,5})?)?$")]
    private static partial Regex RangeRegex();
}
