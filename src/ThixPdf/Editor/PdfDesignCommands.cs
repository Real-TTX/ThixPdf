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

        commands.Add(new AppValueCommand(PdfDesignCommandIds.Font, T("Schriftart", "Font"), AppValueKind.Text, () => Format()?.Family is { } family ? PdfDialogs.FamilyNames[(int)family] : null, value =>
        {
            var index = PdfDialogs.FamilyNames.ToList().FindIndex(name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                E()?.FormatText("Schriftart", style => style with { Family = (PdfFontFamily)index });
            }
        })
        {
            Icon = "type",
            Description = T("Die Schrift des Texts: Helvetica, Times oder Courier – die Schriften, die jedes PDF-Programm kennt.", "The font of the text: Helvetica, Times or Courier – the fonts every PDF program knows."),
            Keywords = IsGerman ? ["schrift", "font", "arial", "times"] : ["typeface", "font", "arial", "times"],
            Options = PdfDialogs.FamilyNames,
            CanExecute = CanFormat,
        });
        commands.Add(new AppValueCommand(PdfDesignCommandIds.FontSize, T("Schriftgrad", "Font size"), AppValueKind.Text, () => Format()?.Size is { } size ? size.ToString("0.#", CultureInfo.CurrentCulture) : null, value =>
        {
            if (double.TryParse((value ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var size) && size > 0)
            {
                var clamped = TextFrameEditing.ClampSize(size);
                E()?.FormatText("Schriftgrad", style => style with { Size = clamped });
            }
        })
        {
            Icon = "type",
            Description = T("Die Größe des Texts in Punkt.", "The size of the text in points."),
            Keywords = IsGerman ? ["größe", "schriftgröße", "punkt"] : ["size", "font size", "point"],
            Options = [.. TextFrameEditing.FontSizes.Select(size => size.ToString("0.#", CultureInfo.CurrentCulture))],
            CanExecute = CanFormat,
        });
        Toggle(PdfDesignCommandIds.Bold, T("Fett", "Bold"), "bold", "Ctrl+B", () => Format()?.Bold == true, on => style => style with { Bold = on });
        Toggle(PdfDesignCommandIds.Italic, T("Kursiv", "Italic"), "italic", "Ctrl+I", () => Format()?.Italic == true, on => style => style with { Italic = on });
        Toggle(PdfDesignCommandIds.Underline, T("Unterstrichen", "Underline"), "underline", "Ctrl+U", () => Format()?.Underline == true, on => style => style with { Underline = on });
        commands.Add(new AppValueCommand(PdfDesignCommandIds.TextColor, T("Schriftfarbe", "Font color"), AppValueKind.Color, () => Format()?.Color is { } color ? $"#{color.R:X2}{color.G:X2}{color.B:X2}" : null, value =>
        {
            var color = PdfEditor.ToPdfColor(value ?? MarkupPalette.Text);
            E()?.FormatText("Schriftfarbe", style => style with { Color = color });
        })
        {
            Icon = "font-colour",
            Keywords = IsGerman ? ["farbe", "textfarbe"] : ["color", "text color"],
            Options = [.. MarkupPalette.Ink.Select(entry => entry.Color)],
            CanExecute = CanFormat,
        });

        Align(PdfDesignCommandIds.AlignLeft, T("Linksbündig", "Align left"), "align-left", "Ctrl+L", PdfTextAlign.Left);
        Align(PdfDesignCommandIds.AlignCenter, T("Zentriert", "Center"), "align-center", "Ctrl+E", PdfTextAlign.Center);
        Align(PdfDesignCommandIds.AlignRight, T("Rechtsbündig", "Align right"), "align-right", "Ctrl+R", PdfTextAlign.Right);
        Align(PdfDesignCommandIds.Justify, T("Blocksatz", "Justify"), "align-justify", "Ctrl+J", PdfTextAlign.Justify);
        commands.Add(new AppCommand(PdfDesignCommandIds.Bullets, T("Aufzählung", "Bullets"), () => E()?.ToggleTextList(PdfListStyle.Bullet))
        {
            Icon = "list",
            Keywords = IsGerman ? ["liste", "punkte", "spiegelstriche"] : ["list", "bullets", "dashes"],
            CanExecute = CanFormat,
            IsChecked = () => Format()?.List == PdfListStyle.Bullet,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.Numbering, T("Nummerierung", "Numbering"), () => E()?.ToggleTextList(PdfListStyle.Numbered))
        {
            Icon = "list-ordered",
            Keywords = IsGerman ? ["liste", "nummern", "zahlen"] : ["list", "numbers", "numbering"],
            CanExecute = CanFormat,
            IsChecked = () => Format()?.List == PdfListStyle.Numbered,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.IndentMore, T("Einzug vergrößern", "Increase indent"), () => E()?.ChangeTextIndent(1)) { Icon = "indent", CanExecute = CanFormat });
        commands.Add(new AppCommand(PdfDesignCommandIds.IndentLess, T("Einzug verkleinern", "Decrease indent"), () => E()?.ChangeTextIndent(-1)) { Icon = "outdent", CanExecute = CanFormat });
        commands.Add(new AppCommand(PdfDesignCommandIds.LineSpacing, T("Zeilenabstand", "Line spacing"), () => { }) { Icon = "line-spacing", CanExecute = CanFormat });
        foreach (var spacing in TextFrameEditing.LineSpacings)
        {
            commands.Add(new AppCommand(PdfDesignCommandIds.LineSpacingId(spacing), spacing.ToString("0.0#", CultureInfo.CurrentCulture),
                () => E()?.FormatParagraphs("Zeilenabstand", paragraph => paragraph with { LineSpacing = spacing }))
            {
                CanExecute = CanFormat,
                IsChecked = () => Format()?.LineSpacing is { } current && Math.Abs(current - spacing) < 0.001,
                IsSearchable = false,
            });
        }

        commands.Add(new AppCommand(PdfDesignCommandIds.EditText, T("Text bearbeiten", "Edit text"), () =>
        {
            if (E() is { SelectedElement: { } element } editor)
            {
                editor.EditTextFrame(element);
            }
        })
        {
            Icon = "edit",
            Description = T("Den Text des ausgewählten Textrahmens schreiben (auch: Eingabe oder ein zweiter Klick).", "Write the text of the selected text frame (also: Enter or a second click)."),
            CanExecute = () => E() is { SelectedTextFrame: not null, FrameEditor: null },
        });
        commands.Add(new AppValueCommand(PdfDesignCommandIds.FrameFill, T("Füllung", "Fill"), AppValueKind.Color, () => E()?.FormattedFrame?.Fill is { } fill ? $"#{fill.R:X2}{fill.G:X2}{fill.B:X2}" : null, value =>
        {
            PdfColor? fill = value is null ? null : PdfEditor.ToPdfColor(value);
            E()?.SetFrameLook("Füllung", frame => frame with { Fill = fill });
        })
        {
            Icon = "fill",
            Description = T("Der Hintergrund des Textrahmens.", "The background of the text frame."),
            Keywords = IsGerman ? ["hintergrund", "farbe", "schattierung"] : ["background", "color", "shading"],
            Options = [MarkupPalette.Paper, .. MarkupPalette.Highlight.Select(entry => entry.Color), .. MarkupPalette.Ink.Select(entry => entry.Color)],
            CanExecute = () => E() is { SelectedTextFrame: not null },
        });
        commands.Add(new AppValueCommand(PdfDesignCommandIds.FrameBorder, T("Rahmenlinie", "Border"), AppValueKind.Color, () => E()?.FormattedFrame?.Border is { } border ? $"#{border.R:X2}{border.G:X2}{border.B:X2}" : null, value =>
        {
            PdfColor? border = value is null ? null : PdfEditor.ToPdfColor(value);
            E()?.SetFrameLook("Rahmenlinie", frame => frame with { Border = border });
        })
        {
            Icon = "borders",
            Description = T("Eine Linie um den Textrahmen.", "A line around the text frame."),
            Keywords = IsGerman ? ["rahmen", "linie", "kontur"] : ["border", "line", "outline"],
            Options = [.. MarkupPalette.Ink.Select(entry => entry.Color)],
            CanExecute = () => E() is { SelectedTextFrame: not null },
        });

        commands.Add(new AppCommand(PdfDesignCommandIds.BringToFront, T("In den Vordergrund", "Bring to front"), () => E()?.ArrangeSelected(PdfElementOrder.Front))
        {
            Icon = "arrow-up",
            Description = T("Den Textrahmen oder das Bild vor den übrigen Inhalt der Seite legen.", "Put the text frame or image in front of the rest of the page content."),
            Keywords = IsGerman ? ["anordnen", "nach vorne", "ebene"] : ["arrange", "bring forward", "layer"],
            CanExecute = () => E()?.SelectedElement is not null,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.SendToBack, T("In den Hintergrund", "Send to back"), () => E()?.ArrangeSelected(PdfElementOrder.Back))
        {
            Icon = "arrow-down",
            Description = T("Den Textrahmen oder das Bild hinter den übrigen Inhalt der Seite legen.", "Put the text frame or image behind the rest of the page content."),
            Keywords = IsGerman ? ["anordnen", "nach hinten", "ebene"] : ["arrange", "send backward", "layer"],
            CanExecute = () => E()?.SelectedElement is not null,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.Duplicate, T("Duplizieren", "Duplicate"), () => E()?.DuplicateSelected())
        {
            Icon = "copy",
            Description = T("Den Textrahmen, das Bild oder das Formularfeld noch einmal darunter setzen (auch: Strg beim Ziehen).", "Place the text frame, image or form field once more below it (also: Ctrl while dragging)."),
            Keywords = IsGerman ? ["kopieren", "verdoppeln"] : ["copy", "duplicate"],
            CanExecute = () => E() is { } editor && (editor.SelectedElement is not null || editor.SelectedField is not null),
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.ReplaceImage, T("Bild ersetzen", "Replace image"), () => E()?.ReplaceSelectedImageAsync() ?? Task.CompletedTask)
        {
            Icon = "replace",
            Description = T("Ein anderes Bild an die Stelle des ausgewählten setzen.", "Put another image in place of the selected one."),
            Keywords = IsGerman ? ["bild", "austauschen", "foto"] : ["image", "replace", "photo"],
            CanExecute = () => E()?.SelectedImage is not null,
        });

        commands.Add(new AppCommand(PdfDesignCommandIds.DesignForm, T("Felder bearbeiten", "Edit fields"), () =>
        {
            if (E() is { } editor)
            {
                editor.IsDesigningForm = !editor.IsDesigningForm;
            }
        })
        {
            Icon = "edit",
            Description = T("Formularfelder auswählen, verschieben, in der Größe ändern und ihre Eigenschaften bearbeiten – statt sie auszufüllen.", "Select, move and resize form fields and edit their properties – instead of filling them in."),
            Keywords = IsGerman ? ["formular", "felder", "verschieben", "entwerfen"] : ["form", "fields", "move", "design"],
            IsChecked = () => E()?.IsDesigningForm == true,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.FieldProperties, T("Eigenschaften", "Properties"), () => E()?.EditFieldPropertiesAsync() ?? Task.CompletedTask)
        {
            Icon = "settings",
            Description = T("Name, Auswahl, Pflichtfeld und mehr des ausgewählten Formularfelds (auch: Doppelklick).", "Name, choices, required and more of the selected form field (also: double-click)."),
            Keywords = IsGerman ? ["feld", "name", "pflichtfeld", "auswahl"] : ["field", "name", "required", "choice"],
            CanExecute = () => E()?.SelectedField is not null,
        });

        commands.Add(new AppCommand(PdfDesignCommandIds.RemoveWatermark, T("Wasserzeichen entfernen", "Remove watermark"), () => E()?.RemoveWatermark())
        {
            Icon = "trash",
            Description = T("Das Wasserzeichen von allen Seiten nehmen.", "Take the watermark off all pages."),
            Keywords = IsGerman ? ["wasserzeichen", "löschen", "vertraulich"] : ["watermark", "delete", "confidential"],
            CanExecute = () => E()?.HasWatermark == true,
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.HeaderFooter, T("Kopf- und Fußzeile", "Header and footer"), () => E()?.EditHeaderFooterAsync() ?? Task.CompletedTask)
        {
            Icon = "footer",
            Description = T("Texte oben und unten auf den Seiten, mit Seitenzahl und Seitenanzahl – bleiben bearbeitbar und zählen mit.", "Texts at the top and bottom of the pages, with page number and page count – they stay editable and keep counting."),
            Keywords = IsGerman ? ["kopfzeile", "fußzeile", "seitenzahl", "header", "footer"] : ["header", "footer", "page number"],
        });
        commands.Add(new AppCommand(PdfDesignCommandIds.RemoveHeaderFooter, T("Kopf- und Fußzeile entfernen", "Remove header and footer"), () => E()?.RemoveHeaderFooter())
        {
            Icon = "trash",
            Keywords = IsGerman ? ["kopfzeile", "fußzeile", "seitenzahlen", "löschen"] : ["header", "footer", "page numbers", "delete"],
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
                Keywords = IsGerman ? ["ausrichten", "absatz"] : ["align", "paragraph"],
                CanExecute = CanFormat,
                IsChecked = () => Format()?.Align == align,
            });
    }
}
