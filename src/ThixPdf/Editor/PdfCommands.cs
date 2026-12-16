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

        Tool(PdfCommandIds.Select, T("Auswählen", "Select"), "pointer", EditorTool.Select, T("Text markieren, Kommentare verschieben, Formulare ausfüllen.", "Select text, move comments, fill in forms."), IsGerman ? ["markieren", "zeiger", "ausfüllen"] : ["select", "pointer", "fill in"], "Ctrl+Shift+1");
        Tool(PdfCommandIds.Hand, T("Hand", "Hand"), "hand", EditorTool.Hand, T("Die Seiten mit gedrückter Maustaste verschieben.", "Move the pages while holding down the mouse button."), IsGerman ? ["verschieben", "scrollen"] : ["move", "scroll"]);
        Markup(PdfCommandIds.Highlight, T("Hervorheben", "Highlight"), "highlight", EditorTool.Highlight, IsGerman ? ["markieren", "textmarker", "gelb"] : ["mark", "highlighter", "yellow"]);
        Markup(PdfCommandIds.Underline, T("Unterstreichen", "Underline"), "underline", EditorTool.Underline, IsGerman ? ["linie"] : ["line"]);
        Markup(PdfCommandIds.StrikeOut, T("Durchstreichen", "Strike through"), "strikethrough", EditorTool.StrikeOut, IsGerman ? ["streichen", "löschen"] : ["strike", "delete"]);
        Markup(PdfCommandIds.Squiggly, T("Wellenlinie", "Squiggly"), "waves", EditorTool.Squiggly, IsGerman ? ["wellig", "korrektur"] : ["wavy", "correction"]);
        Tool(PdfCommandIds.Note, T("Notiz", "Note"), "sticky-note", EditorTool.Note, T("Eine Haftnotiz mit Text an eine Stelle heften.", "Pin a sticky note with text to a spot."), IsGerman ? ["kommentar", "haftnotiz", "anmerkung"] : ["comment", "sticky note", "remark"]);
        Tool(PdfCommandIds.TextBox, T("Textkommentar", "Text comment"), "text-box", EditorTool.TextBox, T("Einen Kommentar als Text auf die Seite schreiben (ein Kommentar, kein Seiteninhalt).", "Write a comment as text on the page (a comment, not page content)."), IsGerman ? ["text", "kommentar", "schreiben", "textfeld"] : ["text", "comment", "write", "text box"]);
        Tool(PdfCommandIds.Ink, T("Freihand", "Freehand"), "pen-line", EditorTool.Ink, T("Mit Maus oder Stift auf die Seite zeichnen.", "Draw on the page with the mouse or a pen."), IsGerman ? ["zeichnen", "stift", "malen"] : ["draw", "pen", "paint"]);
        Tool(PdfCommandIds.Rectangle, T("Rechteck", "Rectangle"), "square", EditorTool.Rectangle, T("Ein Rechteck aufziehen.", "Drag out a rectangle."), IsGerman ? ["form", "kasten"] : ["shape", "box"]);
        Tool(PdfCommandIds.Ellipse, T("Ellipse", "Ellipse"), "circle", EditorTool.Ellipse, T("Einen Kreis oder eine Ellipse aufziehen.", "Drag out a circle or an ellipse."), IsGerman ? ["kreis", "form"] : ["circle", "shape"]);
        Tool(PdfCommandIds.Line, T("Linie", "Line"), "minus", EditorTool.Line, T("Eine Linie ziehen.", "Draw a line."), IsGerman ? ["strich"] : ["stroke"]);
        Tool(PdfCommandIds.Arrow, T("Pfeil", "Arrow"), "arrow-right", EditorTool.Arrow, T("Einen Pfeil ziehen.", "Draw an arrow."), IsGerman ? ["zeigen"] : ["point"]);
        Tool(PdfCommandIds.Stamp, T("Stempel", "Stamp"), "stamp", EditorTool.Stamp, T("Einen Stempel setzen (GENEHMIGT, GEPRÜFT …).", "Place a stamp (GENEHMIGT, GEPRÜFT …)."), IsGerman ? ["genehmigt", "geprüft", "entwurf"] : ["approved", "checked", "draft"]);
        Tool(PdfCommandIds.Signature, T("Signatur", "Signature"), "signature", EditorTool.Signature, T("Ihre Unterschrift auf die Seite setzen.", "Place your signature on the page."), IsGerman ? ["unterschreiben", "unterschrift", "signieren"] : ["sign", "signature", "signing"]);
        Tool(PdfCommandIds.Initials, T("Kürzel", "Initials"), "type", EditorTool.Initials, T("Ihr Kürzel (Initialen) setzen.", "Place your initials."), IsGerman ? ["initialen", "paraphe"] : ["initials", "monogram"]);
        Tool(PdfCommandIds.Check, T("Häkchen", "Check mark"), "check", EditorTool.Check, T("Ein Häkchen setzen (für Formulare ohne Felder).", "Place a check mark (for forms without fields)."), IsGerman ? ["ankreuzen", "haken"] : ["tick", "check mark"]);
        Tool(PdfCommandIds.Cross, T("Kreuz", "Cross"), "x", EditorTool.Cross, T("Ein Kreuz setzen.", "Place a cross."), IsGerman ? ["ankreuzen", "x"] : ["cross", "x"]);
        Tool(PdfCommandIds.Date, T("Datum", "Date"), "calendar", EditorTool.Date, T("Das heutige Datum hinschreiben.", "Write today's date."), IsGerman ? ["heute", "datum"] : ["today", "date"]);
        Tool(PdfCommandIds.AddText, T("Text", "Text"), "type", EditorTool.AddText, T("Einen Textrahmen auf die Seite setzen: klicken und schreiben – mit Absätzen und Formatierung wie in Word, später verschieb- und änderbar.", "Place a text frame on the page: click and type – with paragraphs and formatting as in Word, and move or change it later."), IsGerman ? ["schreiben", "textrahmen", "textfeld", "absatz", "text hinzufügen"] : ["write", "text frame", "text box", "paragraph", "add text"]);
        Tool(PdfCommandIds.Image, T("Bild", "Image"), "image", EditorTool.Image, T("Ein Bild (PNG, JPEG) auf die Seite setzen – danach verschieben, in der Größe ändern, ersetzen.", "Place an image (PNG, JPEG) on the page – then move, resize or replace it."), IsGerman ? ["foto", "logo", "grafik"] : ["photo", "logo", "graphic"]);
        Tool(PdfCommandIds.Redact, T("Schwärzen", "Redact"), "eye-off", EditorTool.Redact, T("Inhalt endgültig entfernen und schwarz abdecken.", "Remove content for good and cover it in black."), IsGerman ? ["zensieren", "abdecken", "datenschutz", "entfernen"] : ["censor", "black out", "privacy", "remove"]);
        Tool(PdfCommandIds.Crop, T("Zuschneiden", "Crop"), "crop", EditorTool.Crop, T("Den sichtbaren Bereich der Seiten festlegen.", "Set the visible area of the pages."), IsGerman ? ["beschneiden", "ränder"] : ["trim", "margins"]);
        Tool(PdfCommandIds.FieldText, T("Textfeld", "Text field"), "text-cursor-input", EditorTool.FieldText, T("Ein Formularfeld für eine Zeile Text anlegen.", "Create a form field for one line of text."), IsGerman ? ["formular", "eingabe", "feld"] : ["form", "input", "field"]);
        Tool(PdfCommandIds.FieldMultiline, T("Mehrzeilig", "Multiline"), "align-left", EditorTool.FieldMultiline, T("Ein Formularfeld für mehrere Zeilen anlegen.", "Create a form field for several lines."), IsGerman ? ["formular", "absatz"] : ["form", "paragraph"]);
        Tool(PdfCommandIds.FieldCheckBox, T("Kontrollkästchen", "Check box"), "check-square", EditorTool.FieldCheckBox, T("Ein Kästchen zum Ankreuzen anlegen.", "Create a box to tick."), IsGerman ? ["formular", "checkbox", "haken"] : ["form", "checkbox", "check mark"]);
        Tool(PdfCommandIds.FieldRadio, T("Optionsfeld", "Radio button"), "circle-dot", EditorTool.FieldRadio, T("Eine Auswahl aus mehreren anlegen (eine Gruppe).", "Create a choice of several (a group)."), IsGerman ? ["formular", "radio", "auswahl"] : ["form", "radio", "choice"]);
        Tool(PdfCommandIds.FieldCombo, T("Auswahlliste", "Combo box"), "chevron-down", EditorTool.FieldCombo, T("Eine aufklappbare Liste anlegen.", "Create a drop-down list."), IsGerman ? ["formular", "dropdown", "combo"] : ["form", "dropdown", "combo"]);
        Tool(PdfCommandIds.FieldList, T("Listenfeld", "List box"), "list", EditorTool.FieldList, T("Eine Liste zur Auswahl anlegen.", "Create a list to choose from."), IsGerman ? ["formular", "liste"] : ["form", "list"]);
        Tool(PdfCommandIds.FieldSignature, T("Signaturfeld", "Signature field"), "signature", EditorTool.FieldSignature, T("Ein Feld für eine Unterschrift anlegen.", "Create a field for a signature."), IsGerman ? ["formular", "unterschrift"] : ["form", "signature"]);

        commands.Add(new AppValueCommand(PdfCommandIds.MarkupColor, T("Farbe der Markierung", "Markup color"), AppValueKind.Color, () => E()?.MarkupColor, value =>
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
            Description = T("Die Farbe von Hervorheben, Unterstreichen und Durchstreichen.", "The color of highlight, underline and strike through."),
            Keywords = IsGerman ? ["farbe", "textmarker"] : ["color", "highlighter"],
            Options = [.. MarkupPalette.Highlight.Select(entry => entry.Color), .. MarkupPalette.Ink.Select(entry => entry.Color)],
        });
        commands.Add(new AppValueCommand(PdfCommandIds.InkColor, T("Linienfarbe", "Line color"), AppValueKind.Color, () => E()?.InkColor, value =>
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
            Description = T("Die Farbe von Freihand, Formen, Textfeldern und Text.", "The color of freehand, shapes, text boxes and text."),
            Keywords = IsGerman ? ["farbe", "stift", "tinte"] : ["color", "pen", "ink"],
            Options = [.. MarkupPalette.Ink.Select(entry => entry.Color)],
        });
        commands.Add(new AppValueCommand(PdfCommandIds.LineWidth, T("Linienstärke", "Line width"), AppValueKind.Number, () => E()?.LineWidth.ToString(CultureInfo.InvariantCulture), value =>
        {
            if (E() is { } editor && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var width))
            {
                editor.LineWidth = Math.Clamp(width, 0.5, 12);
            }
        })
        {
            Icon = "minus",
            Keywords = IsGerman ? ["dicke", "strich"] : ["thickness", "stroke"],
        });
        commands.Add(new AppValueCommand(PdfCommandIds.FontSize, T("Schriftgröße", "Font size"), AppValueKind.Number, () => E()?.FontSize.ToString(CultureInfo.InvariantCulture), value =>
        {
            if (E() is { } editor && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var size))
            {
                editor.FontSize = Math.Clamp(size, 6, 72);
            }
        })
        {
            Icon = "type",
            Keywords = IsGerman ? ["schrift", "größe", "text"] : ["font", "size", "text"],
        });

        commands.Add(new AppCommand(PdfCommandIds.Copy, T("Kopieren", "Copy"), () => E()?.CopySelectionAsync() ?? Task.CompletedTask)
        {
            Icon = "copy",
            Description = T("Kopiert den markierten Text.", "Copies the selected text."),
            CanExecute = () => E()?.TextSelection is not null,
            YieldsToTextField = true,
        });
        commands.Add(new AppCommand(PdfCommandIds.DeleteAnnotation, T("Löschen", "Delete"), () => E()?.DeleteSelection())
        {
            Icon = "trash",
            Description = T("Löscht den ausgewählten Kommentar, Stempel, Textrahmen, das Bild oder das Formularfeld.", "Deletes the selected comment, stamp, text frame, image or form field."),
            Keywords = IsGerman ? ["entfernen", "kommentar löschen", "feld löschen", "bild löschen"] : ["remove", "delete comment", "delete field", "delete image"],
            CanExecute = () => E()?.HasSelection == true,
        });
        commands.Add(new AppCommand(PdfCommandIds.EditAnnotation, T("Text bearbeiten", "Edit text"), () =>
        {
            if (E() is { SelectedAnnotation: { } selected } editor)
            {
                editor.EditAnnotationText(selected);
            }
        })
        {
            Icon = "edit",
            Description = T("Den Text der ausgewählten Notiz oder des Textfelds ändern.", "Change the text of the selected note or text box."),
            CanExecute = () => E() is { SelectedAnnotation: { } selected } editor
                && editor.Annotation(selected)?.Kind is Pdf.PdfAnnotationKind.Note or Pdf.PdfAnnotationKind.TextBox,
        });

        commands.Add(new AppCommand(PdfCommandIds.Sidebar, T("Seitenleiste", "Sidebar"), () =>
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
            Description = T("Zeigt oder verbirgt Seitenminiaturen, Lesezeichen und Kommentare.", "Shows or hides page thumbnails, bookmarks and comments."),
            Keywords = IsGerman ? ["miniaturen", "lesezeichen", "übersicht"] : ["thumbnails", "bookmarks", "overview"],
            IsChecked = () => E()?.Sidebar.IsVisible == true,
        });
        commands.Add(new AppCommand(PdfCommandIds.FitWidth, T("Seitenbreite", "Page width"), () => SetFit(FitMode.Width))
        {
            Icon = "columns",
            Shortcut = "Ctrl+2",
            Description = T("Die Seiten so breit wie das Fenster.", "The pages as wide as the window."),
            Keywords = IsGerman ? ["zoom", "breite", "anpassen"] : ["zoom", "width", "fit"],
            IsChecked = () => E()?.Fit == FitMode.Width,
        });
        commands.Add(new AppCommand(PdfCommandIds.FitPage, T("Ganze Seite", "Whole page"), () => SetFit(FitMode.Page))
        {
            Icon = "file",
            Shortcut = "Ctrl+1",
            Description = T("Eine ganze Seite im Fenster.", "One whole page in the window."),
            Keywords = IsGerman ? ["zoom", "seite", "anpassen"] : ["zoom", "page", "fit"],
            IsChecked = () => E()?.Fit == FitMode.Page,
        });
        commands.Add(new AppCommand(PdfCommandIds.FirstPage, T("Erste Seite", "First page"), () => E()?.GoToPage(0)) { Icon = "chevron-up", Shortcut = "Ctrl+Home", CanExecute = () => E()?.CurrentPage > 0 });
        commands.Add(new AppCommand(PdfCommandIds.PreviousPage, T("Vorherige Seite", "Previous page"), () => E()?.GoToPage((E()?.CurrentPage ?? 0) - 1)) { Icon = "chevron-left", CanExecute = () => E()?.CurrentPage > 0 });
        commands.Add(new AppCommand(PdfCommandIds.NextPage, T("Nächste Seite", "Next page"), () => E()?.GoToPage((E()?.CurrentPage ?? 0) + 1)) { Icon = "chevron-right", CanExecute = () => E() is { } editor && editor.CurrentPage < editor.Document.PageCount - 1 });
        commands.Add(new AppCommand(PdfCommandIds.LastPage, T("Letzte Seite", "Last page"), () => E()?.GoToPage(int.MaxValue)) { Icon = "chevron-down", Shortcut = "Ctrl+End", CanExecute = () => E() is { } editor && editor.CurrentPage < editor.Document.PageCount - 1 });
        commands.Add(new AppCommand(PdfCommandIds.GoToPage, T("Gehe zu Seite", "Go to page"), async () =>
        {
            if (E() is { } editor && await PdfDialogs.GoToPageAsync(window, editor.CurrentPage, editor.Document.PageCount) is { } page)
            {
                editor.GoToPage(page);
            }
        })
        {
            Icon = "arrow-right",
            Shortcut = "Ctrl+G",
            Keywords = IsGerman ? ["seite", "springen", "navigieren"] : ["page", "jump", "navigate"],
        });
        commands.Add(new AppCommand(PdfCommandIds.Find, T("Suchen", "Search"), () =>
        {
            if (E() is { } editor)
            {
                editor.FindBar.Open(replace: false);
            }
        })
        {
            Icon = "search",
            Shortcut = "Ctrl+F",
            Description = T("Text im Dokument suchen.", "Search for text in the document."),
            Keywords = IsGerman ? ["finden", "suche"] : ["find", "search"],
        });
        commands.Add(new AppCommand(PdfCommandIds.HighlightFields, T("Felder hervorheben", "Highlight fields"), () =>
        {
            if (E() is { } editor)
            {
                editor.HighlightFields = !editor.HighlightFields;
            }
        })
        {
            Icon = "eye",
            Description = T("Formularfelder hellblau hinterlegen, damit man sie findet.", "Give form fields a light blue background so they are easy to find."),
            Keywords = IsGerman ? ["formular", "ausfüllen", "felder"] : ["form", "fill in", "fields"],
            IsChecked = () => E()?.HighlightFields == true,
        });

        commands.Add(new AppCommand(PdfCommandIds.ManageSignatures, T("Signaturen verwalten", "Manage signatures"), () => window.ShowBackstage(App.SignaturesPageId))
        {
            Icon = "signature",
            Description = T("Unterschriften und Kürzel anlegen, ändern und löschen.", "Create, change and delete signatures and initials."),
            Keywords = IsGerman ? ["unterschrift", "kürzel", "signatur anlegen"] : ["signature", "initials", "create signature"],
        });
        commands.Add(new AppCommand(PdfCommandIds.ManageStamps, T("Stempel verwalten", "Manage stamps"), () => window.ShowBackstage(App.StampsPageId))
        {
            Icon = "stamp",
            Description = T("Eigene Stempel anlegen, ändern und löschen.", "Create, change and delete your own stamps."),
            Keywords = IsGerman ? ["stempel anlegen", "genehmigt"] : ["create stamp", "approved"],
        });
        commands.Add(new AppCommand(PdfCommandIds.SignDigitally, T("Digital signieren", "Sign digitally"), () => E()?.SignDigitallyAsync() ?? Task.CompletedTask)
        {
            Icon = "shield",
            Description = T("Mit Ihrem Zertifikat (.pfx) rechtssicher signieren.", "Sign with your certificate (.pfx) in a legally valid way."),
            Keywords = IsGerman ? ["zertifikat", "signatur", "pfx", "p12", "qualifiziert"] : ["certificate", "signature", "pfx", "p12", "qualified"],
        });
        commands.Add(new AppCommand(PdfCommandIds.Flatten, T("Abflachen", "Flatten"), () => E()?.FlattenAsync() ?? Task.CompletedTask)
        {
            Icon = "layers",
            Description = T("Kommentare und Formularfelder fest in die Seiten übernehmen.", "Make comments and form fields a fixed part of the pages."),
            Keywords = IsGerman ? ["festschreiben", "einbrennen", "abschließen"] : ["flatten", "burn in", "finalize"],
        });
        commands.Add(new AppCommand(PdfCommandIds.Watermark, T("Wasserzeichen", "Watermark"), () => E()?.EditWatermarkAsync() ?? Task.CompletedTask)
        {
            Icon = "fill",
            Description = T("Einen schrägen Text über die Seiten legen (VERTRAULICH, ENTWURF …) – oder das vorhandene ändern oder entfernen.", "Lay a slanted text across the pages (VERTRAULICH, ENTWURF …) – or change or remove the existing one."),
            Keywords = IsGerman ? ["hintergrund", "vertraulich", "entwurf"] : ["background", "confidential", "draft"],
        });
        commands.Add(new AppCommand(PdfCommandIds.PageNumbers, T("Seitenzahlen", "Page numbers"), () => E()?.AddPageNumbersAsync() ?? Task.CompletedTask)
        {
            Icon = "page-number",
            Description = T("Seitenzahlen in die Kopf- oder Fußzeile schreiben – sie zählen mit, wenn Seiten dazukommen oder wegfallen.", "Write page numbers into the header or footer – they keep counting when pages are added or removed."),
            Keywords = IsGerman ? ["nummerieren", "paginierung", "fußzeile"] : ["numbering", "pagination", "footer"],
        });
        commands.Add(new AppCommand(PdfCommandIds.Properties, T("Eigenschaften", "Properties"), () => E()?.EditPropertiesAsync() ?? Task.CompletedTask)
        {
            Icon = "info",
            Shortcut = "Ctrl+D",
            Description = T("Titel, Autor, Thema und Stichwörter des PDFs.", "Title, author, subject and keywords of the PDF."),
            Keywords = IsGerman ? ["metadaten", "titel", "autor"] : ["metadata", "title", "author"],
        });

        commands.Add(new AppCommand(PdfCommandIds.RotateLeft, T("Nach links drehen", "Rotate left"), () => E()?.RotatePages(-90)) { Icon = "rotate-ccw", Keywords = IsGerman ? ["drehen", "rotieren", "gegen uhrzeigersinn"] : ["rotate", "turn", "counterclockwise"], CanExecute = HasPages });
        commands.Add(new AppCommand(PdfCommandIds.RotateRight, T("Nach rechts drehen", "Rotate right"), () => E()?.RotatePages(90)) { Icon = "rotate-cw", Keywords = IsGerman ? ["drehen", "rotieren", "uhrzeigersinn"] : ["rotate", "turn", "clockwise"], CanExecute = HasPages });
        commands.Add(new AppCommand(PdfCommandIds.DeletePages, T("Seiten löschen", "Delete pages"), () => E()?.DeletePagesAsync() ?? Task.CompletedTask) { Icon = "trash", Keywords = IsGerman ? ["entfernen", "seite"] : ["remove", "page"], CanExecute = () => E()?.Document.PageCount > 1 });
        commands.Add(new AppCommand(PdfCommandIds.InsertBlank, T("Leere Seite", "Blank page"), () => E()?.InsertBlankPage()) { Icon = "file-plus", Keywords = IsGerman ? ["einfügen", "neue seite"] : ["insert", "new page"] });
        commands.Add(new AppCommand(PdfCommandIds.InsertFile, T("Aus Datei", "From file"), () => E()?.InsertFromFilesAsync(atEnd: false) ?? Task.CompletedTask) { Icon = "folder-open", Description = T("Seiten eines anderen PDFs nach der aktuellen Seite einfügen.", "Insert pages of another PDF after the current page."), Keywords = IsGerman ? ["einfügen", "pdf", "seiten"] : ["insert", "pdf", "pages"] });
        commands.Add(new AppCommand(PdfCommandIds.AppendFiles, T("Zusammenführen", "Merge"), () => E()?.InsertFromFilesAsync(atEnd: true) ?? Task.CompletedTask) { Icon = "files", Description = T("Andere PDFs hinten anhängen.", "Append other PDFs at the end."), Keywords = IsGerman ? ["kombinieren", "anhängen", "verbinden", "merge"] : ["combine", "append", "join", "merge"] });
        commands.Add(new AppCommand(PdfCommandIds.Extract, T("Extrahieren", "Extract"), () => E()?.ExtractPagesAsync() ?? Task.CompletedTask) { Icon = "export", Description = T("Seiten als neues PDF speichern.", "Save pages as a new PDF."), Keywords = IsGerman ? ["herauslösen", "auszug", "seiten speichern"] : ["pull out", "excerpt", "save pages"], CanExecute = HasPages });
        commands.Add(new AppCommand(PdfCommandIds.Split, T("Teilen", "Split"), () => E()?.SplitAsync() ?? Task.CompletedTask) { Icon = "split-cells", Description = T("Das PDF in mehrere Dateien aufteilen.", "Split the PDF into several files."), Keywords = IsGerman ? ["aufteilen", "trennen", "split"] : ["divide", "separate", "split"], CanExecute = () => E()?.Document.PageCount > 1 });
        commands.Add(new AppCommand(PdfCommandIds.MoveUp, T("Nach vorne", "Move forward"), () => E()?.MovePages(-1)) { Icon = "arrow-up", Keywords = IsGerman ? ["verschieben", "reihenfolge"] : ["move", "order"], CanExecute = () => E() is { } editor && editor.ChosenPages().Count > 0 && editor.ChosenPages().Min() > 0 });
        commands.Add(new AppCommand(PdfCommandIds.MoveDown, T("Nach hinten", "Move back"), () => E()?.MovePages(1)) { Icon = "arrow-down", Keywords = IsGerman ? ["verschieben", "reihenfolge"] : ["move", "order"], CanExecute = () => E() is { } editor && editor.ChosenPages().Count > 0 && editor.ChosenPages().Max() < editor.Document.PageCount - 1 });

        commands.Add(new AppCommand(PdfCommandIds.ExportImages, T("Als Bilder", "As images"), () => E()?.ExportImagesAsync() ?? Task.CompletedTask) { Icon = "image", Description = T("Die Seiten als PNG-Bilder speichern.", "Save the pages as PNG images."), Keywords = IsGerman ? ["png", "exportieren", "bild"] : ["png", "export", "image"] });
        commands.Add(new AppCommand(PdfCommandIds.ExportText, T("Als Text", "As text"), () => E()?.ExportTextAsync() ?? Task.CompletedTask) { Icon = "file-text", Description = T("Den Text des PDFs als .txt speichern.", "Save the text of the PDF as a .txt file."), Keywords = IsGerman ? ["txt", "exportieren", "text"] : ["txt", "export", "text"] });
        commands.Add(new AppCommand(PdfCommandIds.Print, T("Drucken", "Print"), () => window.ShowBackstage(App.PrintPageId))
        {
            Icon = "print",
            Shortcut = "Ctrl+P",
            Description = T("Das PDF drucken.", "Print the PDF."),
            Keywords = IsGerman ? ["drucker", "ausdrucken"] : ["printer", "print out"],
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
                Description = F("{0}: markierten Text sofort, sonst ziehen Sie über den Text.", "{0}: marks the selected text at once; otherwise drag over the text.", label),
                Keywords = keywords,
                IsChecked = () => E()?.Tool == tool,
            });
    }
}
