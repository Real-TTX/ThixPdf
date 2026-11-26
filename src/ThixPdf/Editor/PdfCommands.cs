using System.Globalization;
using ThixPdf.Core.Business;
using ThixPdf.Core.Commands;
using ThixPdf.Core.Models;
using ThixPdf.Dialogs;
using ThixPdf.Pages;
using ThixPdf.Shell;

namespace ThixPdf.Editor;

/// <summary>The ids of ThixPdf's commands (the ribbon, the search "Was möchten Sie tun?", the context menu and the keys run them by id).</summary>
public static class PdfCommandIds
{
    public const string Select = "pdf.tool.select";
    public const string Hand = "pdf.tool.hand";
    public const string Highlight = "pdf.tool.highlight";
    public const string Underline = "pdf.tool.underline";
    public const string StrikeOut = "pdf.tool.strikeout";
    public const string Squiggly = "pdf.tool.squiggly";
    public const string Note = "pdf.tool.note";
    public const string Ink = "pdf.tool.ink";
    public const string Rectangle = "pdf.tool.rectangle";
    public const string Ellipse = "pdf.tool.ellipse";
    public const string Line = "pdf.tool.line";
    public const string Arrow = "pdf.tool.arrow";
    public const string TextBox = "pdf.tool.textbox";
    public const string Stamp = "pdf.tool.stamp";
    public const string Signature = "pdf.tool.signature";
    public const string Initials = "pdf.tool.initials";
    public const string Check = "pdf.tool.check";
    public const string Cross = "pdf.tool.cross";
    public const string Date = "pdf.tool.date";
    public const string AddText = "pdf.tool.addtext";
    public const string Image = "pdf.tool.image";
    public const string Redact = "pdf.tool.redact";
    public const string Crop = "pdf.tool.crop";
    public const string FieldText = "pdf.field.text";
    public const string FieldMultiline = "pdf.field.multiline";
    public const string FieldCheckBox = "pdf.field.checkbox";
    public const string FieldRadio = "pdf.field.radio";
    public const string FieldCombo = "pdf.field.combo";
    public const string FieldList = "pdf.field.list";
    public const string FieldSignature = "pdf.field.signature";

    public const string MarkupColor = "pdf.markupColor";
    public const string InkColor = "pdf.inkColor";
    public const string LineWidth = "pdf.lineWidth";
    public const string FontSize = "pdf.fontSize";

    public const string Copy = "pdf.copy";
    public const string DeleteAnnotation = "pdf.annotation.delete";
    public const string EditAnnotation = "pdf.annotation.edit";
    public const string AnnotationColor = "pdf.annotation.color";

    public const string Sidebar = "pdf.view.sidebar";
    public const string FitWidth = "pdf.view.fitWidth";
    public const string FitPage = "pdf.view.fitPage";
    public const string FirstPage = "pdf.view.firstPage";
    public const string PreviousPage = "pdf.view.previousPage";
    public const string NextPage = "pdf.view.nextPage";
    public const string LastPage = "pdf.view.lastPage";
    public const string GoToPage = "pdf.view.goToPage";
    public const string Find = "pdf.find";
    public const string HighlightFields = "pdf.view.highlightFields";

    public const string ManageSignatures = "pdf.signatures";
    public const string ManageStamps = "pdf.stamps";
    public const string SignDigitally = "pdf.signDigitally";
    public const string Flatten = "pdf.flatten";
    public const string Watermark = "pdf.watermark";
    public const string PageNumbers = "pdf.pageNumbers";
    public const string Properties = "pdf.properties";

    public const string RotateLeft = "pdf.page.rotateLeft";
    public const string RotateRight = "pdf.page.rotateRight";
    public const string DeletePages = "pdf.page.delete";
    public const string InsertBlank = "pdf.page.insertBlank";
    public const string InsertFile = "pdf.page.insertFile";
    public const string AppendFiles = "pdf.page.append";
    public const string Extract = "pdf.page.extract";
    public const string Split = "pdf.page.split";
    public const string MoveUp = "pdf.page.moveUp";
    public const string MoveDown = "pdf.page.moveDown";

    public const string ExportImages = "pdf.export.images";
    public const string ExportText = "pdf.export.text";
    public const string Print = "pdf.print";
}

/// <summary>
/// ThixPdf's commands on a window: every tool, the colours, the selection, the view, the page and document tools. They find the editor when
/// they run (the window makes its editor after its commands, and a new document gets a new one).
/// </summary>
public static class PdfCommands
{
    public static void Add(DocumentWindow window)
    {
        PdfEditor? E() => window.Editor as PdfEditor;
        var commands = window.Commands;

        Tool(PdfCommandIds.Select, "Auswählen", "pointer", EditorTool.Select, "Text markieren, Kommentare verschieben, Formulare ausfüllen.", ["markieren", "zeiger", "ausfüllen"], "Ctrl+Shift+1");
        Tool(PdfCommandIds.Hand, "Hand", "hand", EditorTool.Hand, "Die Seiten mit gedrückter Maustaste verschieben.", ["verschieben", "scrollen"]);
        Markup(PdfCommandIds.Highlight, "Hervorheben", "highlight", EditorTool.Highlight, ["markieren", "textmarker", "gelb"]);
        Markup(PdfCommandIds.Underline, "Unterstreichen", "underline", EditorTool.Underline, ["linie"]);
        Markup(PdfCommandIds.StrikeOut, "Durchstreichen", "strikethrough", EditorTool.StrikeOut, ["streichen", "löschen"]);
        Markup(PdfCommandIds.Squiggly, "Wellenlinie", "waves", EditorTool.Squiggly, ["wellig", "korrektur"]);
        Tool(PdfCommandIds.Note, "Notiz", "sticky-note", EditorTool.Note, "Eine Haftnotiz mit Text an eine Stelle heften.", ["kommentar", "haftnotiz", "anmerkung"]);
        Tool(PdfCommandIds.TextBox, "Textkommentar", "text-box", EditorTool.TextBox, "Einen Kommentar als Text auf die Seite schreiben (ein Kommentar, kein Seiteninhalt).", ["text", "kommentar", "schreiben", "textfeld"]);
        Tool(PdfCommandIds.Ink, "Freihand", "pen-line", EditorTool.Ink, "Mit Maus oder Stift auf die Seite zeichnen.", ["zeichnen", "stift", "malen"]);
        Tool(PdfCommandIds.Rectangle, "Rechteck", "square", EditorTool.Rectangle, "Ein Rechteck aufziehen.", ["form", "kasten"]);
        Tool(PdfCommandIds.Ellipse, "Ellipse", "circle", EditorTool.Ellipse, "Einen Kreis oder eine Ellipse aufziehen.", ["kreis", "form"]);
        Tool(PdfCommandIds.Line, "Linie", "minus", EditorTool.Line, "Eine Linie ziehen.", ["strich"]);
        Tool(PdfCommandIds.Arrow, "Pfeil", "arrow-right", EditorTool.Arrow, "Einen Pfeil ziehen.", ["zeigen"]);
        Tool(PdfCommandIds.Stamp, "Stempel", "stamp", EditorTool.Stamp, "Einen Stempel setzen (GENEHMIGT, GEPRÜFT …).", ["genehmigt", "geprüft", "entwurf"]);
        Tool(PdfCommandIds.Signature, "Signatur", "signature", EditorTool.Signature, "Ihre Unterschrift auf die Seite setzen.", ["unterschreiben", "unterschrift", "signieren"]);
        Tool(PdfCommandIds.Initials, "Kürzel", "type", EditorTool.Initials, "Ihr Kürzel (Initialen) setzen.", ["initialen", "paraphe"]);
        Tool(PdfCommandIds.Check, "Häkchen", "check", EditorTool.Check, "Ein Häkchen setzen (für Formulare ohne Felder).", ["ankreuzen", "haken"]);
        Tool(PdfCommandIds.Cross, "Kreuz", "x", EditorTool.Cross, "Ein Kreuz setzen.", ["ankreuzen", "x"]);
        Tool(PdfCommandIds.Date, "Datum", "calendar", EditorTool.Date, "Das heutige Datum hinschreiben.", ["heute", "datum"]);
        Tool(PdfCommandIds.AddText, "Text", "type", EditorTool.AddText, "Einen Textrahmen auf die Seite setzen: klicken und schreiben – mit Absätzen und Formatierung wie in Word, später verschieb- und änderbar.", ["schreiben", "textrahmen", "textfeld", "absatz", "text hinzufügen"]);
        Tool(PdfCommandIds.Image, "Bild", "image", EditorTool.Image, "Ein Bild (PNG, JPEG) auf die Seite setzen – danach verschieben, in der Größe ändern, ersetzen.", ["foto", "logo", "grafik"]);
        Tool(PdfCommandIds.Redact, "Schwärzen", "eye-off", EditorTool.Redact, "Inhalt endgültig entfernen und schwarz abdecken.", ["zensieren", "abdecken", "datenschutz", "entfernen"]);
        Tool(PdfCommandIds.Crop, "Zuschneiden", "crop", EditorTool.Crop, "Den sichtbaren Bereich der Seiten festlegen.", ["beschneiden", "ränder"]);
        Tool(PdfCommandIds.FieldText, "Textfeld", "text-cursor-input", EditorTool.FieldText, "Ein Formularfeld für eine Zeile Text anlegen.", ["formular", "eingabe", "feld"]);
        Tool(PdfCommandIds.FieldMultiline, "Mehrzeilig", "align-left", EditorTool.FieldMultiline, "Ein Formularfeld für mehrere Zeilen anlegen.", ["formular", "absatz"]);
        Tool(PdfCommandIds.FieldCheckBox, "Kontrollkästchen", "check-square", EditorTool.FieldCheckBox, "Ein Kästchen zum Ankreuzen anlegen.", ["formular", "checkbox", "haken"]);
        Tool(PdfCommandIds.FieldRadio, "Optionsfeld", "circle-dot", EditorTool.FieldRadio, "Eine Auswahl aus mehreren anlegen (eine Gruppe).", ["formular", "radio", "auswahl"]);
        Tool(PdfCommandIds.FieldCombo, "Auswahlliste", "chevron-down", EditorTool.FieldCombo, "Eine aufklappbare Liste anlegen.", ["formular", "dropdown", "combo"]);
        Tool(PdfCommandIds.FieldList, "Listenfeld", "list", EditorTool.FieldList, "Eine Liste zur Auswahl anlegen.", ["formular", "liste"]);
        Tool(PdfCommandIds.FieldSignature, "Signaturfeld", "signature", EditorTool.FieldSignature, "Ein Feld für eine Unterschrift anlegen.", ["formular", "unterschrift"]);

        commands.Add(new AppValueCommand(PdfCommandIds.MarkupColor, "Farbe der Markierung", AppValueKind.Color, () => E()?.MarkupColor, value =>
        {
            if (E() is { } editor && value is not null)
            {
                editor.MarkupColor = value;
                if (editor.SelectedAnnotation is not null)
                {
                    editor.RecolorSelected(value);
                }
            }
        })
        {
            Icon = "highlight",
            Description = "Die Farbe von Hervorheben, Unterstreichen und Durchstreichen.",
            Keywords = ["farbe", "textmarker"],
            Options = [.. MarkupPalette.Highlight.Select(entry => entry.Color), .. MarkupPalette.Ink.Select(entry => entry.Color)],
        });
        commands.Add(new AppValueCommand(PdfCommandIds.InkColor, "Linienfarbe", AppValueKind.Color, () => E()?.InkColor, value =>
        {
            if (E() is { } editor && value is not null)
            {
                editor.InkColor = value;
                if (editor.SelectedAnnotation is not null)
                {
                    editor.RecolorSelected(value);
                }
            }
        })
        {
            Icon = "palette",
            Description = "Die Farbe von Freihand, Formen, Textfeldern und Text.",
            Keywords = ["farbe", "stift", "tinte"],
            Options = [.. MarkupPalette.Ink.Select(entry => entry.Color)],
        });
        commands.Add(new AppValueCommand(PdfCommandIds.LineWidth, "Linienstärke", AppValueKind.Number, () => E()?.LineWidth.ToString(CultureInfo.InvariantCulture), value =>
        {
            if (E() is { } editor && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var width))
            {
                editor.LineWidth = Math.Clamp(width, 0.5, 12);
            }
        })
        {
            Icon = "minus",
            Keywords = ["dicke", "strich"],
        });
        commands.Add(new AppValueCommand(PdfCommandIds.FontSize, "Schriftgröße", AppValueKind.Number, () => E()?.FontSize.ToString(CultureInfo.InvariantCulture), value =>
        {
            if (E() is { } editor && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var size))
            {
                editor.FontSize = Math.Clamp(size, 6, 72);
            }
        })
        {
            Icon = "type",
            Keywords = ["schrift", "größe", "text"],
        });

        commands.Add(new AppCommand(PdfCommandIds.Copy, "Kopieren", () => E()?.CopySelectionAsync() ?? Task.CompletedTask)
        {
            Icon = "copy",
            Description = "Kopiert den markierten Text.",
            CanExecute = () => E()?.TextSelection is not null,
            YieldsToTextField = true,
        });
        commands.Add(new AppCommand(PdfCommandIds.DeleteAnnotation, "Löschen", () => E()?.DeleteSelection())
        {
            Icon = "trash",
            Description = "Löscht den ausgewählten Kommentar, Stempel, Textrahmen, das Bild oder das Formularfeld.",
            Keywords = ["entfernen", "kommentar löschen", "feld löschen", "bild löschen"],
            CanExecute = () => E()?.HasSelection == true,
        });
        commands.Add(new AppCommand(PdfCommandIds.EditAnnotation, "Text bearbeiten", () =>
        {
            if (E() is { SelectedAnnotation: { } selected } editor)
            {
                editor.EditAnnotationText(selected);
            }
        })
        {
            Icon = "edit",
            Description = "Den Text der ausgewählten Notiz oder des Textfelds ändern.",
            CanExecute = () => E() is { SelectedAnnotation: { } selected } editor
                && editor.Annotation(selected)?.Kind is Pdf.PdfAnnotationKind.Note or Pdf.PdfAnnotationKind.TextBox,
        });

        commands.Add(new AppCommand(PdfCommandIds.Sidebar, "Seitenleiste", () =>
        {
            if (E() is { } editor)
            {
                editor.Sidebar.IsVisible = !editor.Sidebar.IsVisible;
                SettingsService.RememberAppValue("sidebar", editor.Sidebar.IsVisible ? "1" : "0");
                editor.CommandsChanged();
            }
        })
        {
            Icon = "sidebar",
            Shortcut = "F4",
            Description = "Zeigt oder verbirgt Seitenminiaturen, Lesezeichen und Kommentare.",
            Keywords = ["miniaturen", "lesezeichen", "übersicht"],
            IsChecked = () => E()?.Sidebar.IsVisible == true,
        });
        commands.Add(new AppCommand(PdfCommandIds.FitWidth, "Seitenbreite", () => SetFit(FitMode.Width))
        {
            Icon = "columns",
            Shortcut = "Ctrl+2",
            Description = "Die Seiten so breit wie das Fenster.",
            Keywords = ["zoom", "breite", "anpassen"],
            IsChecked = () => E()?.Fit == FitMode.Width,
        });
        commands.Add(new AppCommand(PdfCommandIds.FitPage, "Ganze Seite", () => SetFit(FitMode.Page))
        {
            Icon = "file",
            Shortcut = "Ctrl+1",
            Description = "Eine ganze Seite im Fenster.",
            Keywords = ["zoom", "seite", "anpassen"],
            IsChecked = () => E()?.Fit == FitMode.Page,
        });
        commands.Add(new AppCommand(PdfCommandIds.FirstPage, "Erste Seite", () => E()?.GoToPage(0)) { Icon = "chevron-up", Shortcut = "Ctrl+Home", CanExecute = () => E()?.CurrentPage > 0 });
        commands.Add(new AppCommand(PdfCommandIds.PreviousPage, "Vorherige Seite", () => E()?.GoToPage((E()?.CurrentPage ?? 0) - 1)) { Icon = "chevron-left", CanExecute = () => E()?.CurrentPage > 0 });
        commands.Add(new AppCommand(PdfCommandIds.NextPage, "Nächste Seite", () => E()?.GoToPage((E()?.CurrentPage ?? 0) + 1)) { Icon = "chevron-right", CanExecute = () => E() is { } editor && editor.CurrentPage < editor.Document.PageCount - 1 });
        commands.Add(new AppCommand(PdfCommandIds.LastPage, "Letzte Seite", () => E()?.GoToPage(int.MaxValue)) { Icon = "chevron-down", Shortcut = "Ctrl+End", CanExecute = () => E() is { } editor && editor.CurrentPage < editor.Document.PageCount - 1 });
        commands.Add(new AppCommand(PdfCommandIds.GoToPage, "Gehe zu Seite", async () =>
        {
            if (E() is { } editor && await PdfDialogs.GoToPageAsync(window, editor.CurrentPage, editor.Document.PageCount) is { } page)
            {
                editor.GoToPage(page);
            }
        })
        {
            Icon = "arrow-right",
            Shortcut = "Ctrl+G",
            Keywords = ["seite", "springen", "navigieren"],
        });
        commands.Add(new AppCommand(PdfCommandIds.Find, "Suchen", () =>
        {
            if (E() is { } editor)
            {
                editor.FindBar.Open(replace: false);
            }
        })
        {
            Icon = "search",
            Shortcut = "Ctrl+F",
            Description = "Text im Dokument suchen.",
            Keywords = ["finden", "suche"],
        });
        commands.Add(new AppCommand(PdfCommandIds.HighlightFields, "Felder hervorheben", () =>
        {
            if (E() is { } editor)
            {
                editor.HighlightFields = !editor.HighlightFields;
            }
        })
        {
            Icon = "eye",
            Description = "Formularfelder hellblau hinterlegen, damit man sie findet.",
            Keywords = ["formular", "ausfüllen", "felder"],
            IsChecked = () => E()?.HighlightFields == true,
        });

        commands.Add(new AppCommand(PdfCommandIds.ManageSignatures, "Signaturen verwalten", () => window.ShowBackstage(App.SignaturesPageId))
        {
            Icon = "signature",
            Description = "Unterschriften und Kürzel anlegen, ändern und löschen.",
            Keywords = ["unterschrift", "kürzel", "signatur anlegen"],
        });
        commands.Add(new AppCommand(PdfCommandIds.ManageStamps, "Stempel verwalten", () => window.ShowBackstage(App.StampsPageId))
        {
            Icon = "stamp",
            Description = "Eigene Stempel anlegen, ändern und löschen.",
            Keywords = ["stempel anlegen", "genehmigt"],
        });
        commands.Add(new AppCommand(PdfCommandIds.SignDigitally, "Digital signieren", () => E()?.SignDigitallyAsync() ?? Task.CompletedTask)
        {
            Icon = "shield",
            Description = "Mit Ihrem Zertifikat (.pfx) rechtssicher signieren.",
            Keywords = ["zertifikat", "signatur", "pfx", "p12", "qualifiziert"],
        });
        commands.Add(new AppCommand(PdfCommandIds.Flatten, "Abflachen", () => E()?.FlattenAsync() ?? Task.CompletedTask)
        {
            Icon = "layers",
            Description = "Kommentare und Formularfelder fest in die Seiten übernehmen.",
            Keywords = ["festschreiben", "einbrennen", "abschließen"],
        });
        commands.Add(new AppCommand(PdfCommandIds.Watermark, "Wasserzeichen", () => E()?.EditWatermarkAsync() ?? Task.CompletedTask)
        {
            Icon = "fill",
            Description = "Einen schrägen Text über die Seiten legen (VERTRAULICH, ENTWURF …) – oder das vorhandene ändern oder entfernen.",
            Keywords = ["hintergrund", "vertraulich", "entwurf"],
        });
        commands.Add(new AppCommand(PdfCommandIds.PageNumbers, "Seitenzahlen", () => E()?.AddPageNumbersAsync() ?? Task.CompletedTask)
        {
            Icon = "page-number",
            Description = "Seitenzahlen in die Kopf- oder Fußzeile schreiben – sie zählen mit, wenn Seiten dazukommen oder wegfallen.",
            Keywords = ["nummerieren", "paginierung", "fußzeile"],
        });
        commands.Add(new AppCommand(PdfCommandIds.Properties, "Eigenschaften", () => E()?.EditPropertiesAsync() ?? Task.CompletedTask)
        {
            Icon = "info",
            Shortcut = "Ctrl+D",
            Description = "Titel, Autor, Thema und Stichwörter des PDFs.",
            Keywords = ["metadaten", "titel", "autor"],
        });

        commands.Add(new AppCommand(PdfCommandIds.RotateLeft, "Nach links drehen", () => E()?.RotatePages(-90)) { Icon = "rotate-ccw", Keywords = ["drehen", "rotieren", "gegen uhrzeigersinn"], CanExecute = HasPages });
        commands.Add(new AppCommand(PdfCommandIds.RotateRight, "Nach rechts drehen", () => E()?.RotatePages(90)) { Icon = "rotate-cw", Keywords = ["drehen", "rotieren", "uhrzeigersinn"], CanExecute = HasPages });
        commands.Add(new AppCommand(PdfCommandIds.DeletePages, "Seiten löschen", () => E()?.DeletePagesAsync() ?? Task.CompletedTask) { Icon = "trash", Keywords = ["entfernen", "seite"], CanExecute = () => E()?.Document.PageCount > 1 });
        commands.Add(new AppCommand(PdfCommandIds.InsertBlank, "Leere Seite", () => E()?.InsertBlankPage()) { Icon = "file-plus", Keywords = ["einfügen", "neue seite"] });
        commands.Add(new AppCommand(PdfCommandIds.InsertFile, "Aus Datei", () => E()?.InsertFromFilesAsync(atEnd: false) ?? Task.CompletedTask) { Icon = "folder-open", Description = "Seiten eines anderen PDFs nach der aktuellen Seite einfügen.", Keywords = ["einfügen", "pdf", "seiten"] });
        commands.Add(new AppCommand(PdfCommandIds.AppendFiles, "Zusammenführen", () => E()?.InsertFromFilesAsync(atEnd: true) ?? Task.CompletedTask) { Icon = "files", Description = "Andere PDFs hinten anhängen.", Keywords = ["kombinieren", "anhängen", "verbinden", "merge"] });
        commands.Add(new AppCommand(PdfCommandIds.Extract, "Extrahieren", () => E()?.ExtractPagesAsync() ?? Task.CompletedTask) { Icon = "export", Description = "Seiten als neues PDF speichern.", Keywords = ["herauslösen", "auszug", "seiten speichern"], CanExecute = HasPages });
        commands.Add(new AppCommand(PdfCommandIds.Split, "Teilen", () => E()?.SplitAsync() ?? Task.CompletedTask) { Icon = "split-cells", Description = "Das PDF in mehrere Dateien aufteilen.", Keywords = ["aufteilen", "trennen", "split"], CanExecute = () => E()?.Document.PageCount > 1 });
        commands.Add(new AppCommand(PdfCommandIds.MoveUp, "Nach vorne", () => E()?.MovePages(-1)) { Icon = "arrow-up", Keywords = ["verschieben", "reihenfolge"], CanExecute = () => E() is { } editor && editor.ChosenPages().Count > 0 && editor.ChosenPages().Min() > 0 });
        commands.Add(new AppCommand(PdfCommandIds.MoveDown, "Nach hinten", () => E()?.MovePages(1)) { Icon = "arrow-down", Keywords = ["verschieben", "reihenfolge"], CanExecute = () => E() is { } editor && editor.ChosenPages().Count > 0 && editor.ChosenPages().Max() < editor.Document.PageCount - 1 });

        commands.Add(new AppCommand(PdfCommandIds.ExportImages, "Als Bilder", () => E()?.ExportImagesAsync() ?? Task.CompletedTask) { Icon = "image", Description = "Die Seiten als PNG-Bilder speichern.", Keywords = ["png", "exportieren", "bild"] });
        commands.Add(new AppCommand(PdfCommandIds.ExportText, "Als Text", () => E()?.ExportTextAsync() ?? Task.CompletedTask) { Icon = "file-text", Description = "Den Text des PDFs als .txt speichern.", Keywords = ["txt", "exportieren", "text"] });
        commands.Add(new AppCommand(PdfCommandIds.Print, "Drucken", () => window.ShowBackstage(App.PrintPageId))
        {
            Icon = "print",
            Shortcut = "Ctrl+P",
            Description = "Das PDF drucken.",
            Keywords = ["drucker", "ausdrucken"],
            CanExecute = () => !PrintService.IsDisabled,
        });

        PdfDesignCommands.Add(window);

        bool HasPages() => E()?.Document.PageCount > 0;

        void SetFit(FitMode mode)
        {
            if (E() is { } editor)
            {
                editor.Fit = mode;
            }
        }

        void Tool(string id, string label, string icon, EditorTool tool, string description, string[] keywords, string? shortcut = null) =>
            commands.Add(new AppCommand(id, label, () =>
            {
                if (E() is { } editor)
                {
                    editor.Tool = editor.Tool == tool && tool != EditorTool.Select ? EditorTool.Select : tool;
                }
            })
            {
                Icon = icon,
                Description = description,
                Keywords = keywords,
                Shortcut = shortcut,
                IsChecked = () => E()?.Tool == tool,
            });

        // a markup tool marks the selected text at once; without a selection it becomes the tool
        void Markup(string id, string label, string icon, EditorTool tool, string[] keywords) =>
            commands.Add(new AppCommand(id, label, () =>
            {
                if (E() is not { } editor)
                {
                    return;
                }

                if (editor.TextSelection is not null)
                {
                    editor.MarkSelection(tool);
                    return;
                }

                editor.Tool = editor.Tool == tool ? EditorTool.Select : tool;
            })
            {
                Icon = icon,
                Description = $"{label}: markierten Text sofort, sonst ziehen Sie über den Text.",
                Keywords = keywords,
                IsChecked = () => E()?.Tool == tool,
            });
    }
}
