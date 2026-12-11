using System.Globalization;
using ThixPdf.Core.Business;
using ThixPdf.Core.Commands;
using ThixPdf.Core.Models;
using ThixPdf.Dialogs;
using ThixPdf.Pdf;
using ThixPdf.Shell;

namespace ThixPdf.Editor;

/// <summary>The ids of the commands that design pages like in Word: text formatting, arranging elements, form fields, watermark, header and footer.</summary>
public static class PdfDesignCommandIds
{
    public const string Font = "pdf.text.font";
    public const string FontSize = "pdf.text.size";
    public const string Bold = "pdf.text.bold";
    public const string Italic = "pdf.text.italic";
    public const string Underline = "pdf.text.underline";
    public const string TextColor = "pdf.text.color";
    public const string AlignLeft = "pdf.text.alignLeft";
    public const string AlignCenter = "pdf.text.alignCenter";
    public const string AlignRight = "pdf.text.alignRight";
    public const string Justify = "pdf.text.justify";
    public const string Bullets = "pdf.text.bullets";
    public const string Numbering = "pdf.text.numbering";
    public const string IndentMore = "pdf.text.indentMore";
    public const string IndentLess = "pdf.text.indentLess";
    public const string LineSpacing = "pdf.text.lineSpacing";
    public const string EditText = "pdf.text.edit";
    public const string FrameFill = "pdf.frame.fill";
    public const string FrameBorder = "pdf.frame.border";

    public const string BringToFront = "pdf.element.front";
    public const string SendToBack = "pdf.element.back";
    public const string Duplicate = "pdf.selection.duplicate";
    public const string ReplaceImage = "pdf.image.replace";

    public const string DesignForm = "pdf.form.design";
    public const string FieldProperties = "pdf.field.properties";

    public const string RemoveWatermark = "pdf.watermark.remove";
    public const string HeaderFooter = "pdf.headerFooter";
    public const string RemoveHeaderFooter = "pdf.headerFooter.remove";

    /// <summary>The id of a line spacing in the menu Zeilenabstand ("pdf.text.lineSpacing.1.15").</summary>
    public static string LineSpacingId(double spacing) => $"{LineSpacing}.{spacing.ToString("0.##", CultureInfo.InvariantCulture)}";
}

/// <summary>
/// The commands of designing pages on a window. Text formatting works on the text frame being written (its selection) or on the selected frame (all of
/// its text); arranging on the selected element or form field.
/// </summary>
public static class PdfDesignCommands
{
    public static void Add(DocumentWindow window)
    {
        PdfEditor? E() => window.Editor as PdfEditor;
        var commands = window.Commands;
        bool CanFormat() => E()?.CanFormatText == true;
        TextFormat? Format() => E()?.TextFormat;

        commands.Add(new AppValueCommand(PdfDesignCommandIds.Font, "Schriftart", AppValueKind.Text, () => Format()?.Family is { } family ? PdfDialogs.FamilyNames[(int)family] : null, value =>
        {
            var index = PdfDialogs.FamilyNames.ToList().FindIndex(name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                E()?.FormatText("Schriftart", style => style with { Family = (PdfFontFamily)index });
            }
        })
        {
            Icon = "type",
            Description = "Die Schrift des Texts: Helvetica, Times oder Courier – die Schriften, die jedes PDF-Programm kennt.",
            Keywords = ["schrift", "font", "arial", "times"],
            Options = PdfDialogs.FamilyNames,
            CanExecute = CanFormat,
        });
        commands.Add(new AppValueCommand(PdfDesignCommandIds.FontSize, "Schriftgrad", AppValueKind.Text, () => Format()?.Size is { } size ? size.ToString("0.#", CultureInfo.GetCultureInfo("de-DE")) : null, value =>
        {
            if (double.TryParse((value ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var size) && size > 0)
            {
                var clamped = TextFrameEditing.ClampSize(size);
                E()?.FormatText("Schriftgrad", style => style with { Size = clamped });
            }
        })
        {
            Icon = "type",
            Description = "Die Größe des Texts in Punkt.",
            Keywords = ["größe", "schriftgröße", "punkt"],
            Options = [.. TextFrameEditing.FontSizes.Select(size => size.ToString("0.#", CultureInfo.GetCultureInfo("de-DE")))],
            CanExecute = CanFormat,
        });
        Toggle(PdfDesignCommandIds.Bold, "Fett", "bold", "Ctrl+B", () => Format()?.Bold == true, on => style => style with { Bold = on });
        Toggle(PdfDesignCommandIds.Italic, "Kursiv", "italic", "Ctrl+I", () => Format()?.Italic == true, on => style => style with { Italic = on });
        Toggle(PdfDesignCommandIds.Underline, "Unterstrichen", "underline", "Ctrl+U", () => Format()?.Underline == true, on => style => style with { Underline = on });
        commands.Add(new AppValueCommand(PdfDesignCommandIds.TextColor, "Schriftfarbe", AppValueKind.Color, () => Format()?.Color is { } color ? $"#{color.R:X2}{color.G:X2}{color.B:X2}" : null, value =>
        {
            var color = PdfEditor.ToPdfColor(value ?? MarkupPalette.Text);
            E()?.FormatText("Schriftfarbe", style => style with { Color = color });
        })
        {
            Icon = "font-colour",
            Keywords = ["farbe", "textfarbe"],
            Options = [.. MarkupPalette.Ink.Select(entry => entry.Color)],
            CanExecute = CanFormat,
        });

        Align(PdfDesignCommandIds.AlignLeft, "Linksbündig", "align-left", "Ctrl+L", PdfTextAlign.Left);
        Align(PdfDesignCommandIds.AlignCenter, "Zentriert", "align-center", "Ctrl+E", PdfTextAlign.Center);
        Align(PdfDesignCommandIds.AlignRight, "Rechtsbündig", "align-right", "Ctrl+R", PdfTextAlign.Right);
        Align(PdfDesignCommandIds.Justify, "Blocksatz", "align-justify", "Ctrl+J", PdfTextAlign.Justify);
        commands.Add(new AppCommand(PdfDesignCommandIds.Bullets, "Aufzählung", () => E()?.ToggleTextList(PdfListStyle.Bullet))
        {
            Icon = "list",
            Keywords = ["liste", "punkte", "spiegelstriche"],
            CanExecute = CanFormat,
            IsChecked = () => Format()?.List == PdfListStyle.Bullet,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.Numbering, "Nummerierung", () => E()?.ToggleTextList(PdfListStyle.Numbered))
        {
            Icon = "list-ordered",
            Keywords = ["liste", "nummern", "zahlen"],
            CanExecute = CanFormat,
            IsChecked = () => Format()?.List == PdfListStyle.Numbered,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.IndentMore, "Einzug vergrößern", () => E()?.ChangeTextIndent(1)) { Icon = "indent", CanExecute = CanFormat });
        commands.Add(new AppCommand(PdfDesignCommandIds.IndentLess, "Einzug verkleinern", () => E()?.ChangeTextIndent(-1)) { Icon = "outdent", CanExecute = CanFormat });
        commands.Add(new AppCommand(PdfDesignCommandIds.LineSpacing, "Zeilenabstand", () => { }) { Icon = "line-spacing", CanExecute = CanFormat });
        foreach (var spacing in TextFrameEditing.LineSpacings)
        {
            commands.Add(new AppCommand(PdfDesignCommandIds.LineSpacingId(spacing), spacing.ToString("0.0#", CultureInfo.GetCultureInfo("de-DE")),
                () => E()?.FormatParagraphs("Zeilenabstand", paragraph => paragraph with { LineSpacing = spacing }))
            {
                CanExecute = CanFormat,
                IsChecked = () => Format()?.LineSpacing is { } current && Math.Abs(current - spacing) < 0.001,
                IsSearchable = false,
            });
        }

        commands.Add(new AppCommand(PdfDesignCommandIds.EditText, "Text bearbeiten", () =>
        {
            if (E() is { SelectedElement: { } element } editor)
            {
                editor.EditTextFrame(element);
            }
        })
        {
            Icon = "edit",
            Description = "Den Text des ausgewählten Textrahmens schreiben (auch: Eingabe oder ein zweiter Klick).",
            CanExecute = () => E() is { SelectedTextFrame: not null, FrameEditor: null },
        });
        commands.Add(new AppValueCommand(PdfDesignCommandIds.FrameFill, "Füllung", AppValueKind.Color, () => E()?.FormattedFrame?.Fill is { } fill ? $"#{fill.R:X2}{fill.G:X2}{fill.B:X2}" : null, value =>
        {
            PdfColor? fill = value is null ? null : PdfEditor.ToPdfColor(value);
            E()?.SetFrameLook("Füllung", frame => frame with { Fill = fill });
        })
        {
            Icon = "fill",
            Description = "Der Hintergrund des Textrahmens.",
            Keywords = ["hintergrund", "farbe", "schattierung"],
            Options = [MarkupPalette.Paper, .. MarkupPalette.Highlight.Select(entry => entry.Color), .. MarkupPalette.Ink.Select(entry => entry.Color)],
            CanExecute = () => E() is { SelectedTextFrame: not null },
        });
        commands.Add(new AppValueCommand(PdfDesignCommandIds.FrameBorder, "Rahmenlinie", AppValueKind.Color, () => E()?.FormattedFrame?.Border is { } border ? $"#{border.R:X2}{border.G:X2}{border.B:X2}" : null, value =>
        {
            PdfColor? border = value is null ? null : PdfEditor.ToPdfColor(value);
            E()?.SetFrameLook("Rahmenlinie", frame => frame with { Border = border });
        })
        {
            Icon = "borders",
            Description = "Eine Linie um den Textrahmen.",
            Keywords = ["rahmen", "linie", "kontur"],
            Options = [.. MarkupPalette.Ink.Select(entry => entry.Color)],
            CanExecute = () => E() is { SelectedTextFrame: not null },
        });

        commands.Add(new AppCommand(PdfDesignCommandIds.BringToFront, "In den Vordergrund", () => E()?.ArrangeSelected(PdfElementOrder.Front))
        {
            Icon = "arrow-up",
            Description = "Den Textrahmen oder das Bild vor den übrigen Inhalt der Seite legen.",
            Keywords = ["anordnen", "nach vorne", "ebene"],
            CanExecute = () => E()?.SelectedElement is not null,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.SendToBack, "In den Hintergrund", () => E()?.ArrangeSelected(PdfElementOrder.Back))
        {
            Icon = "arrow-down",
            Description = "Den Textrahmen oder das Bild hinter den übrigen Inhalt der Seite legen.",
            Keywords = ["anordnen", "nach hinten", "ebene"],
            CanExecute = () => E()?.SelectedElement is not null,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.Duplicate, "Duplizieren", () => E()?.DuplicateSelected())
        {
            Icon = "copy",
            Description = "Den Textrahmen, das Bild oder das Formularfeld noch einmal darunter setzen (auch: Strg beim Ziehen).",
            Keywords = ["kopieren", "verdoppeln"],
            CanExecute = () => E() is { } editor && (editor.SelectedElement is not null || editor.SelectedField is not null),
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.ReplaceImage, "Bild ersetzen", () => E()?.ReplaceSelectedImageAsync() ?? Task.CompletedTask)
        {
            Icon = "replace",
            Description = "Ein anderes Bild an die Stelle des ausgewählten setzen.",
            Keywords = ["bild", "austauschen", "foto"],
            CanExecute = () => E()?.SelectedImage is not null,
        });

        commands.Add(new AppCommand(PdfDesignCommandIds.DesignForm, "Felder bearbeiten", () =>
        {
            if (E() is { } editor)
            {
                editor.IsDesigningForm = !editor.IsDesigningForm;
            }
        })
        {
            Icon = "edit",
            Description = "Formularfelder auswählen, verschieben, in der Größe ändern und ihre Eigenschaften bearbeiten – statt sie auszufüllen.",
            Keywords = ["formular", "felder", "verschieben", "entwerfen"],
            IsChecked = () => E()?.IsDesigningForm == true,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.FieldProperties, "Eigenschaften", () => E()?.EditFieldPropertiesAsync() ?? Task.CompletedTask)
        {
            Icon = "settings",
            Description = "Name, Auswahl, Pflichtfeld und mehr des ausgewählten Formularfelds (auch: Doppelklick).",
            Keywords = ["feld", "name", "pflichtfeld", "auswahl"],
            CanExecute = () => E()?.SelectedField is not null,
        });

        commands.Add(new AppCommand(PdfDesignCommandIds.RemoveWatermark, "Wasserzeichen entfernen", () => E()?.RemoveWatermark())
        {
            Icon = "trash",
            Description = "Das Wasserzeichen von allen Seiten nehmen.",
            Keywords = ["wasserzeichen", "löschen", "vertraulich"],
            CanExecute = () => E()?.HasWatermark == true,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.HeaderFooter, "Kopf- und Fußzeile", () => E()?.EditHeaderFooterAsync() ?? Task.CompletedTask)
        {
            Icon = "footer",
            Description = "Texte oben und unten auf den Seiten, mit Seitenzahl und Seitenanzahl – bleiben bearbeitbar und zählen mit.",
            Keywords = ["kopfzeile", "fußzeile", "seitenzahl", "header", "footer"],
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.RemoveHeaderFooter, "Kopf- und Fußzeile entfernen", () => E()?.RemoveHeaderFooter())
        {
            Icon = "trash",
            Keywords = ["kopfzeile", "fußzeile", "seitenzahlen", "löschen"],
            CanExecute = () => E()?.HasHeaderFooter == true,
        });

        void Toggle(string id, string label, string icon, string shortcut, Func<bool> isOn, Func<bool, Func<PdfTextStyle, PdfTextStyle>> change) =>
            commands.Add(new AppCommand(id, label, () =>
            {
                var on = !isOn();
                E()?.FormatText(label, change(on));
            })
            {
                Icon = icon,
                Shortcut = shortcut,
                YieldsToTextField = true,
                CanExecute = CanFormat,
                IsChecked = isOn,
            });

        void Align(string id, string label, string icon, string shortcut, PdfTextAlign align) =>
            commands.Add(new AppCommand(id, label, () => E()?.FormatParagraphs(label, paragraph => paragraph with { Align = align }))
            {
                Icon = icon,
                Shortcut = shortcut,
                YieldsToTextField = true,
                Keywords = ["ausrichten", "absatz"],
                CanExecute = CanFormat,
                IsChecked = () => Format()?.Align == align,
            });
    }
}
