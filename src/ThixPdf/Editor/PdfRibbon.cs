using MatDesktop;
using ThixPdf.Core.Business;
using ThixPdf.Core.Commands;
using ThixPdf.Core.Models;
using ThixPdf.Shell;
using static ThixPdf.Shell.RibbonItems;

namespace ThixPdf.Editor;

/// <summary>
/// ThixPdf's ribbon (DESK-11) – Datei | Start | Kommentieren | Ausfüllen &amp; Signieren | Bearbeiten | Seiten | Formular | Schützen | Ansicht, and the
/// contextual tab Kommentar while an annotation is selected – as a MatDesktop definition. Every item's id is a command id
/// (<see cref="PdfCommandIds"/>); the galleries of stamps and signatures are controls of their own (<see cref="PdfGalleries"/>).
/// </summary>
public static class PdfRibbon
{
    /// <summary>The context of the tab Kommentar.</summary>
    public const string AnnotationContext = "annotation";

    /// <summary>The context of the tab Text (a text frame being written or selected).</summary>
    public const string TextFrameContext = "textframe";

    /// <summary>The context of the tab Bild (a selected picture).</summary>
    public const string ImageContext = "image";

    /// <summary>The context of the tab Feld (a selected form field while designing the form).</summary>
    public const string FieldContext = "field";

    public static MatRibbonDefinition Create(DocumentWindow window)
    {
        var definition = new MatRibbonDefinition { FileLabel = T("Datei", "File") };
        var b = new Places();
        definition.Add(HomeTab(b), InsertTab(b), CommentTab(b), SignTab(b), EditTab(b), PagesTab(b), FormTab(b), ProtectTab(b), ViewTab(b), AnnotationTab(b), TextTab(b), ImageTab(b), FieldTab(b));
        AddAliases(window, definition);
        return definition;
    }

    private static MatRibbonTab HomeTab(Places b) =>
        new MatRibbonTab("home", T("Start", "Home")).Add(
            new MatRibbonGroup("tools", T("Werkzeuge", "Tools")) { Icon = "pointer", ShrinkOrder = 4 }.Add(
                Toggle(b.Id(PdfCommandIds.Select, "home"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Hand, "home"), "tool", MatRibbonSize.Large)),
            new MatRibbonGroup("clipboard", T("Zwischenablage", "Clipboard")) { Icon = "copy", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.Copy, "home")),
                Button(b.Id(PdfCommandIds.Find, "home"))),
            new MatRibbonGroup("quick-markup", T("Markieren", "Highlight")) { Icon = "highlight", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(PdfCommandIds.Highlight, "home"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Note, "home"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Signature, "home"), "tool", MatRibbonSize.Large)),
            new MatRibbonGroup("zoom", T("Zoom", "Zoom")) { Icon = "zoom-in", ShrinkOrder = 2 }.Add(
                new MatRibbonStack("zoom-rows",
                    Button(b.Id(CommonCommandIds.ZoomIn, "home")),
                    Button(b.Id(CommonCommandIds.ZoomOut, "home")),
                    Button(b.Id(CommonCommandIds.Zoom100, "home"))),
                new MatRibbonStack("fit-rows",
                    Toggle(b.Id(PdfCommandIds.FitWidth, "home"), "fit"),
                    Toggle(b.Id(PdfCommandIds.FitPage, "home"), "fit"))),
            new MatRibbonGroup("navigate", T("Navigation", "Navigation")) { Icon = "arrow-right", ShrinkOrder = 0 }.Add(
                new MatRibbonStack("navigate-rows",
                    Button(b.Id(PdfCommandIds.FirstPage, "home")),
                    Button(b.Id(PdfCommandIds.PreviousPage, "home")),
                    Button(b.Id(PdfCommandIds.NextPage, "home"))),
                new MatRibbonStack("navigate-rows-2",
                    Button(b.Id(PdfCommandIds.LastPage, "home")),
                    Button(b.Id(PdfCommandIds.GoToPage, "home")))),
            new MatRibbonGroup("output", T("Ausgabe", "Output")) { Icon = "print", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.Print, "home"), MatRibbonSize.Large)));

    /// <summary>Einfügen – like Word's: text, pictures, form fields, header/footer, page numbers, watermark, a blank page.</summary>
    private static MatRibbonTab InsertTab(Places b) =>
        new MatRibbonTab("insert", T("Einfügen", "Insert")).Add(
            new MatRibbonGroup("insert-pages", T("Seiten", "Pages")) { Icon = "file-plus", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.InsertBlank, "insert"), MatRibbonSize.Large)),
            new MatRibbonGroup("insert-text", T("Text", "Text")) { Icon = "type", ShrinkOrder = 5 }.Add(
                Toggle(b.Id(PdfCommandIds.AddText, "insert"), "tool", MatRibbonSize.Large)),
            new MatRibbonGroup("insert-pictures", T("Illustrationen", "Illustrations")) { Icon = "image", ShrinkOrder = 4 }.Add(
                Toggle(b.Id(PdfCommandIds.Image, "insert"), "tool", MatRibbonSize.Large)),
            new MatRibbonGroup("insert-fields", T("Formularfelder", "Form fields")) { Icon = "text-cursor-input", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(PdfCommandIds.FieldText, "insert"), "tool", MatRibbonSize.Large),
                new MatRibbonStack("insert-field-rows",
                    Toggle(b.Id(PdfCommandIds.FieldMultiline, "insert"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldCheckBox, "insert"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldRadio, "insert"), "tool")),
                new MatRibbonStack("insert-field-rows-2",
                    Toggle(b.Id(PdfCommandIds.FieldCombo, "insert"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldList, "insert"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldSignature, "insert"), "tool"))),
            new MatRibbonGroup("insert-design", T("Kopf- und Fußzeile", "Header and footer")) { Icon = "footer", ShrinkOrder = 2 }.Add(
                Button(b.Id(PdfDesignCommandIds.HeaderFooter, "insert"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.PageNumbers, "insert"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.Watermark, "insert"), MatRibbonSize.Large)));

    /// <summary>Text (while a text frame is written or selected): Schriftart, Absatz, the frame and its place – like Word's Start for a text box.</summary>
    private static MatRibbonTab TextTab(Places b) =>
        new MatRibbonTab("text", T("Text", "Text")) { Context = TextFrameContext }.Add(
            new MatRibbonGroup("text-font", T("Schriftart", "Font")) { Icon = "type", ShrinkOrder = 4 }.Add(
                new MatRibbonStack("text-font-rows",
                    new MatRibbonRow("text-font-row-1",
                        ComboBox(b.Id(PdfDesignCommandIds.Font, "text"), width: 120),
                        ComboBox(b.Id(PdfDesignCommandIds.FontSize, "text"), width: 64, isEditable: true)),
                    new MatRibbonRow("text-font-row-2",
                        Toggle(b.Id(PdfDesignCommandIds.Bold, "text"), size: MatRibbonSize.Small),
                        Toggle(b.Id(PdfDesignCommandIds.Italic, "text"), size: MatRibbonSize.Small),
                        Toggle(b.Id(PdfDesignCommandIds.Underline, "text"), size: MatRibbonSize.Small),
                        new MatRibbonSeparator("text-font-separator"),
                        ColorPicker(b.Id(PdfDesignCommandIds.TextColor, "text"), MarkupPalette.Ink.Select(entry => entry.Color), null)))),
            new MatRibbonGroup("text-paragraph", T("Absatz", "Paragraph")) { Icon = "align-left", ShrinkOrder = 3 }.Add(
                new MatRibbonStack("text-paragraph-rows",
                    new MatRibbonRow("text-paragraph-row-1",
                        Toggle(b.Id(PdfDesignCommandIds.Bullets, "text"), size: MatRibbonSize.Small),
                        Toggle(b.Id(PdfDesignCommandIds.Numbering, "text"), size: MatRibbonSize.Small),
                        Button(b.Id(PdfDesignCommandIds.IndentLess, "text"), MatRibbonSize.Small),
                        Button(b.Id(PdfDesignCommandIds.IndentMore, "text"), MatRibbonSize.Small)),
                    new MatRibbonRow("text-paragraph-row-2",
                        Toggle(b.Id(PdfDesignCommandIds.AlignLeft, "text"), "align", MatRibbonSize.Small),
                        Toggle(b.Id(PdfDesignCommandIds.AlignCenter, "text"), "align", MatRibbonSize.Small),
                        Toggle(b.Id(PdfDesignCommandIds.AlignRight, "text"), "align", MatRibbonSize.Small),
                        Toggle(b.Id(PdfDesignCommandIds.Justify, "text"), "align", MatRibbonSize.Small),
                        new MatRibbonMenuButton(b.Id(PdfDesignCommandIds.LineSpacing, "text"), "", null,
                            [.. TextFrameEditing.LineSpacings.Select(spacing => Toggle(b.Id(PdfDesignCommandIds.LineSpacingId(spacing), "text"), "lineSpacing"))]) { Size = MatRibbonSize.Small }))),
            new MatRibbonGroup("text-frame", T("Rahmen", "Frame")) { Icon = "borders", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfDesignCommandIds.EditText, "text"), MatRibbonSize.Large),
                new MatRibbonStack("text-frame-rows",
                    ColorPicker(b.Id(PdfDesignCommandIds.FrameFill, "text"), [MarkupPalette.Paper, .. MarkupPalette.Highlight.Select(entry => entry.Color), .. MarkupPalette.Ink.Select(entry => entry.Color)], T("Keine Füllung", "No fill")),
                    ColorPicker(b.Id(PdfDesignCommandIds.FrameBorder, "text"), MarkupPalette.Ink.Select(entry => entry.Color), T("Keine Linie", "No line")))),
            ArrangeGroup(b, "text"));

    /// <summary>Bild (a selected picture): replace it, arrange it.</summary>
    private static MatRibbonTab ImageTab(Places b) =>
        new MatRibbonTab("image", T("Bild", "Image")) { Context = ImageContext }.Add(
            new MatRibbonGroup("image-picture", T("Bild", "Image")) { Icon = "image", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfDesignCommandIds.ReplaceImage, "image"), MatRibbonSize.Large)),
            ArrangeGroup(b, "image"));

    /// <summary>Feld (a selected form field while designing): its properties, a copy, delete.</summary>
    private static MatRibbonTab FieldTab(Places b) =>
        new MatRibbonTab("field", T("Feld", "Field")) { Context = FieldContext }.Add(
            new MatRibbonGroup("field-edit", T("Feld", "Field")) { Icon = "text-cursor-input", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfDesignCommandIds.FieldProperties, "field"), MatRibbonSize.Large),
                Button(b.Id(PdfDesignCommandIds.Duplicate, "field"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.DeleteAnnotation, "field"), MatRibbonSize.Large)));

    /// <summary>Anordnen: front, back, a copy, delete – for text frames and pictures.</summary>
    private static MatRibbonGroup ArrangeGroup(Places b, string place) =>
        new MatRibbonGroup($"{place}-arrange", T("Anordnen", "Arrange")) { Icon = "layers", ShrinkOrder = 0 }.Add(
            new MatRibbonStack($"{place}-arrange-rows",
                Button(b.Id(PdfDesignCommandIds.BringToFront, place)),
                Button(b.Id(PdfDesignCommandIds.SendToBack, place)),
                Button(b.Id(PdfDesignCommandIds.Duplicate, place))),
            Button(b.Id(PdfCommandIds.DeleteAnnotation, place), MatRibbonSize.Large));

    private static MatRibbonTab CommentTab(Places b) =>
        new MatRibbonTab("comment", T("Kommentieren", "Comment")).Add(
            new MatRibbonGroup("markup", T("Markieren", "Highlight")) { Icon = "highlight", ShrinkOrder = 4 }.Add(
                Toggle(b.Id(PdfCommandIds.Highlight, "comment"), "tool", MatRibbonSize.Large),
                new MatRibbonStack("markup-rows",
                    Toggle(b.Id(PdfCommandIds.Underline, "comment"), "tool"),
                    Toggle(b.Id(PdfCommandIds.StrikeOut, "comment"), "tool"),
                    Toggle(b.Id(PdfCommandIds.Squiggly, "comment"), "tool")),
                ColorPicker(b.Id(PdfCommandIds.MarkupColor, "comment"), [.. MarkupPalette.Highlight.Select(entry => entry.Color), .. MarkupPalette.Ink.Select(entry => entry.Color)], null)),
            new MatRibbonGroup("notes", T("Kommentar", "Comment")) { Icon = "sticky-note", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(PdfCommandIds.Note, "comment"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.TextBox, "comment"), "tool", MatRibbonSize.Large)),
            new MatRibbonGroup("draw", T("Zeichnen", "Draw")) { Icon = "pen-line", ShrinkOrder = 2 }.Add(
                Toggle(b.Id(PdfCommandIds.Ink, "comment"), "tool", MatRibbonSize.Large),
                new MatRibbonStack("draw-rows",
                    Toggle(b.Id(PdfCommandIds.Rectangle, "comment"), "tool"),
                    Toggle(b.Id(PdfCommandIds.Ellipse, "comment"), "tool"),
                    Toggle(b.Id(PdfCommandIds.Line, "comment"), "tool")),
                new MatRibbonStack("draw-rows-2",
                    Toggle(b.Id(PdfCommandIds.Arrow, "comment"), "tool"),
                    ColorPicker(b.Id(PdfCommandIds.InkColor, "comment"), MarkupPalette.Ink.Select(entry => entry.Color), null),
                    Number(b.Id(PdfCommandIds.LineWidth, "comment"), 0.5, 12, 0.5, "pt", 1))),
            new MatRibbonGroup("stamps", T("Stempel", "Stamp")) { Icon = "stamp", ShrinkOrder = 1 }.Add(
                new MatRibbonCustom(PdfGalleries.StampGallery, T("Stempel", "Stamp")) { IsTall = true },
                Button(b.Id(PdfCommandIds.ManageStamps, "comment"))),
            new MatRibbonGroup("comment-selection", T("Auswahl", "Selection")) { Icon = "trash", ShrinkOrder = 0 }.Add(
                Button(b.Id(PdfCommandIds.EditAnnotation, "comment")),
                Button(b.Id(PdfCommandIds.DeleteAnnotation, "comment"))));

    private static MatRibbonTab SignTab(Places b) =>
        new MatRibbonTab("sign", T("Ausfüllen & Signieren", "Fill & Sign")).Add(
            new MatRibbonGroup("fill", T("Ausfüllen", "Fill")) { Icon = "text-cursor-input", ShrinkOrder = 2 }.Add(
                Toggle(b.Id(PdfCommandIds.Select, "sign"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.HighlightFields, "sign"))),
            new MatRibbonGroup("signature", T("Signieren", "Sign")) { Icon = "signature", ShrinkOrder = 4 }.Add(
                new MatRibbonCustom(PdfGalleries.SignatureGallery, T("Signatur", "Signature")) { IsTall = true },
                new MatRibbonStack("signature-rows",
                    Toggle(b.Id(PdfCommandIds.Initials, "sign"), "tool"),
                    Button(b.Id(PdfCommandIds.ManageSignatures, "sign")))),
            new MatRibbonGroup("marks", T("Einfügen", "Insert")) { Icon = "check", ShrinkOrder = 3 }.Add(
                new MatRibbonStack("marks-rows",
                    Toggle(b.Id(PdfCommandIds.TextBox, "sign"), "tool"),
                    Toggle(b.Id(PdfCommandIds.Date, "sign"), "tool"),
                    Toggle(b.Id(PdfCommandIds.Check, "sign"), "tool")),
                new MatRibbonStack("marks-rows-2",
                    Toggle(b.Id(PdfCommandIds.Cross, "sign"), "tool"),
                    Number(b.Id(PdfCommandIds.FontSize, "sign"), 6, 72, 1, "pt"))),
            new MatRibbonGroup("certify", T("Abschließen", "Finalize")) { Icon = "shield", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.SignDigitally, "sign"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.Flatten, "sign"), MatRibbonSize.Large)));

    private static MatRibbonTab EditTab(Places b) =>
        new MatRibbonTab("edit", T("Bearbeiten", "Edit")).Add(
            new MatRibbonGroup("content", T("Inhalt", "Content")) { Icon = "type", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(PdfCommandIds.AddText, "edit"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Image, "edit"), "tool", MatRibbonSize.Large),
                ColorPicker(b.Id(PdfCommandIds.InkColor, "edit"), MarkupPalette.Ink.Select(entry => entry.Color), null)),
            new MatRibbonGroup("edit-arrange", T("Anordnen", "Arrange")) { Icon = "layers", ShrinkOrder = 0 }.Add(
                new MatRibbonStack("edit-arrange-rows",
                    Button(b.Id(PdfDesignCommandIds.BringToFront, "edit")),
                    Button(b.Id(PdfDesignCommandIds.SendToBack, "edit")),
                    Button(b.Id(PdfDesignCommandIds.Duplicate, "edit")))),
            new MatRibbonGroup("redact", T("Schwärzen", "Redact")) { Icon = "eye-off", ShrinkOrder = 2 }.Add(
                Toggle(b.Id(PdfCommandIds.Redact, "edit"), "tool", MatRibbonSize.Large)),
            new MatRibbonGroup("decorate", T("Seitengestaltung", "Page design")) { Icon = "fill", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfDesignCommandIds.HeaderFooter, "edit"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.PageNumbers, "edit"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.Watermark, "edit"), MatRibbonSize.Large),
                new MatRibbonStack("decorate-rows",
                    Button(b.Id(PdfDesignCommandIds.RemoveHeaderFooter, "edit")),
                    Button(b.Id(PdfDesignCommandIds.RemoveWatermark, "edit")))));

    private static MatRibbonTab PagesTab(Places b) =>
        new MatRibbonTab("pages", T("Seiten", "Pages")).Add(
            new MatRibbonGroup("rotate", T("Drehen", "Rotate")) { Icon = "rotate-cw", ShrinkOrder = 3 }.Add(
                Button(b.Id(PdfCommandIds.RotateLeft, "pages"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.RotateRight, "pages"), MatRibbonSize.Large)),
            new MatRibbonGroup("organize", T("Anordnen", "Arrange")) { Icon = "arrow-up", ShrinkOrder = 2 }.Add(
                new MatRibbonStack("organize-rows",
                    Button(b.Id(PdfCommandIds.MoveUp, "pages")),
                    Button(b.Id(PdfCommandIds.MoveDown, "pages")),
                    Button(b.Id(PdfCommandIds.DeletePages, "pages")))),
            new MatRibbonGroup("pages-insert", T("Einfügen", "Insert")) { Icon = "file-plus", ShrinkOrder = 4 }.Add(
                Button(b.Id(PdfCommandIds.InsertBlank, "pages"), MatRibbonSize.Large),
                new MatRibbonStack("insert-rows",
                    Button(b.Id(PdfCommandIds.InsertFile, "pages")),
                    Button(b.Id(PdfCommandIds.AppendFiles, "pages")))),
            new MatRibbonGroup("divide", T("Aufteilen", "Divide")) { Icon = "split-cells", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.Extract, "pages"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.Split, "pages"), MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Crop, "pages"), "tool", MatRibbonSize.Large)));

    private static MatRibbonTab FormTab(Places b) =>
        new MatRibbonTab("form", T("Formular", "Form")).Add(
            new MatRibbonGroup("fields", T("Felder anlegen", "Create fields")) { Icon = "text-cursor-input", ShrinkOrder = 2 }.Add(
                Toggle(b.Id(PdfCommandIds.FieldText, "form"), "tool", MatRibbonSize.Large),
                new MatRibbonStack("field-rows",
                    Toggle(b.Id(PdfCommandIds.FieldMultiline, "form"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldCheckBox, "form"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldRadio, "form"), "tool")),
                new MatRibbonStack("field-rows-2",
                    Toggle(b.Id(PdfCommandIds.FieldCombo, "form"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldList, "form"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldSignature, "form"), "tool"))),
            new MatRibbonGroup("form-arrange", T("Feld", "Field")) { Icon = "edit", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(PdfDesignCommandIds.DesignForm, "form"), size: MatRibbonSize.Large),
                new MatRibbonStack("form-arrange-rows",
                    Button(b.Id(PdfDesignCommandIds.FieldProperties, "form")),
                    Button(b.Id(PdfDesignCommandIds.Duplicate, "form")),
                    Button(b.Id(PdfCommandIds.DeleteAnnotation, "form")))),
            new MatRibbonGroup("form-view", T("Anzeige", "Display")) { Icon = "eye", ShrinkOrder = 1 }.Add(
                Toggle(b.Id(PdfCommandIds.HighlightFields, "form"), size: MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Select, "form"), "tool", MatRibbonSize.Large)));

    private static MatRibbonTab ProtectTab(Places b) =>
        new MatRibbonTab("protect", T("Schützen", "Protect")).Add(
            new MatRibbonGroup("password", T("Kennwort", "Password")) { Icon = "lock", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(CommonCommandIds.Encrypt, "protect"), size: MatRibbonSize.Large)),
            new MatRibbonGroup("certificate", T("Zertifikat", "Certificate")) { Icon = "shield", ShrinkOrder = 2 }.Add(
                Button(b.Id(PdfCommandIds.SignDigitally, "protect"), MatRibbonSize.Large)),
            new MatRibbonGroup("remove", T("Inhalte entfernen", "Remove content")) { Icon = "eye-off", ShrinkOrder = 1 }.Add(
                Toggle(b.Id(PdfCommandIds.Redact, "protect"), "tool", MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.Flatten, "protect"), MatRibbonSize.Large)),
            new MatRibbonGroup("document", T("Dokument", "Document")) { Icon = "info", ShrinkOrder = 0 }.Add(
                Button(b.Id(PdfCommandIds.Properties, "protect"), MatRibbonSize.Large)));

    private static MatRibbonTab ViewTab(Places b) =>
        new MatRibbonTab("view", T("Ansicht", "View")).Add(
            new MatRibbonGroup("panes", T("Bereiche", "Panes")) { Icon = "sidebar", ShrinkOrder = 2 }.Add(
                Toggle(b.Id(PdfCommandIds.Sidebar, "view"), size: MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.HighlightFields, "view"), size: MatRibbonSize.Large)),
            new MatRibbonGroup("view-zoom", T("Zoom", "Zoom")) { Icon = "zoom-in", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(PdfCommandIds.FitWidth, "view"), "fit", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.FitPage, "view"), "fit", MatRibbonSize.Large),
                new MatRibbonStack("view-zoom-rows",
                    Button(b.Id(CommonCommandIds.ZoomIn, "view")),
                    Button(b.Id(CommonCommandIds.ZoomOut, "view")),
                    Button(b.Id(CommonCommandIds.Zoom100, "view")))),
            new MatRibbonGroup("export", T("Exportieren", "Export")) { Icon = "export", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.ExportImages, "view"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.ExportText, "view"), MatRibbonSize.Large)));

    private static MatRibbonTab AnnotationTab(Places b) =>
        new MatRibbonTab("annotation", T("Kommentar", "Comment")) { Context = AnnotationContext }.Add(
            new MatRibbonGroup("annotation-edit", T("Kommentar", "Comment")) { Icon = "edit", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.EditAnnotation, "annotation"), MatRibbonSize.Large),
                ColorPicker(b.Id(PdfCommandIds.InkColor, "annotation"), MarkupPalette.Ink.Select(entry => entry.Color), null),
                ColorPicker(b.Id(PdfCommandIds.MarkupColor, "annotation"), [.. MarkupPalette.Highlight.Select(entry => entry.Color)], null)),
            new MatRibbonGroup("annotation-delete", T("Entfernen", "Remove")) { Icon = "trash", ShrinkOrder = 0 }.Add(
                Button(b.Id(PdfCommandIds.DeleteAnnotation, "annotation"), MatRibbonSize.Large)));

    /// <summary>The ids of one ribbon: a command's first place is its own id, every further place an alias "id@tab" (ids are unique in a definition).</summary>
    private sealed class Places
    {
        private readonly HashSet<string> _used = new(StringComparer.Ordinal);

        public string Id(string commandId, string place) => _used.Add(commandId) ? commandId : $"{commandId}@{place}";
    }

    /// <summary>
    /// The aliases of the ribbon ("id@tab") as commands of the window: each runs, reads and enables like its command (the search finds
    /// only the command itself).
    /// </summary>
    private static void AddAliases(DocumentWindow window, MatRibbonDefinition definition)
    {
        var commands = window.Commands;
        foreach (var id in definition.Tabs.SelectMany(tab => tab.Groups).SelectMany(group => group.Items).SelectMany(Walk).Select(item => item.Id).Where(id => id.Contains('@')))
        {
            if (commands.Find(id) is not null || commands.Find(id[..id.IndexOf('@')]) is not { } command)
            {
                continue;
            }

            commands.Add(command switch
            {
                AppValueCommand value => new AppValueCommand(id, value.Label, value.Kind, () => value.Value, chosen => value.ApplyAsync(chosen))
                {
                    Icon = value.Icon, CanExecute = () => value.IsEnabled, Options = value.Options, Description = value.Description, IsSearchable = false,
                },
                _ => new AppCommand(id, command.Label, () => command.ExecuteAsync())
                {
                    Icon = command.Icon, CanExecute = () => command.IsEnabled, IsChecked = command.IsChecked, Description = command.Description, IsSearchable = false,
                },
            });
        }

        static IEnumerable<MatRibbonItem> Walk(MatRibbonItem item) => [item, .. item.Children.SelectMany(Walk)];
    }
}
