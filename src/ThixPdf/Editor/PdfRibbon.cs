using MatDesktop;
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

    public static MatRibbonDefinition Create(DocumentWindow window)
    {
        var definition = new MatRibbonDefinition { FileLabel = "Datei" };
        var b = new Places();
        definition.Add(HomeTab(b), CommentTab(b), SignTab(b), EditTab(b), PagesTab(b), FormTab(b), ProtectTab(b), ViewTab(b), AnnotationTab(b));
        AddAliases(window, definition);
        return definition;
    }

    private static MatRibbonTab HomeTab(Places b) =>
        new MatRibbonTab("home", "Start").Add(
            new MatRibbonGroup("tools", "Werkzeuge") { Icon = "pointer", ShrinkOrder = 4 }.Add(
                Toggle(b.Id(PdfCommandIds.Select, "home"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Hand, "home"), "tool", MatRibbonSize.Large)),
            new MatRibbonGroup("clipboard", "Zwischenablage") { Icon = "copy", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.Copy, "home")),
                Button(b.Id(PdfCommandIds.Find, "home"))),
            new MatRibbonGroup("quick-markup", "Markieren") { Icon = "highlight", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(PdfCommandIds.Highlight, "home"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Note, "home"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Signature, "home"), "tool", MatRibbonSize.Large)),
            new MatRibbonGroup("zoom", "Zoom") { Icon = "zoom-in", ShrinkOrder = 2 }.Add(
                new MatRibbonStack("zoom-rows",
                    Button(b.Id(CommonCommandIds.ZoomIn, "home")),
                    Button(b.Id(CommonCommandIds.ZoomOut, "home")),
                    Button(b.Id(CommonCommandIds.Zoom100, "home"))),
                new MatRibbonStack("fit-rows",
                    Toggle(b.Id(PdfCommandIds.FitWidth, "home"), "fit"),
                    Toggle(b.Id(PdfCommandIds.FitPage, "home"), "fit"))),
            new MatRibbonGroup("navigate", "Navigation") { Icon = "arrow-right", ShrinkOrder = 0 }.Add(
                new MatRibbonStack("navigate-rows",
                    Button(b.Id(PdfCommandIds.FirstPage, "home")),
                    Button(b.Id(PdfCommandIds.PreviousPage, "home")),
                    Button(b.Id(PdfCommandIds.NextPage, "home"))),
                new MatRibbonStack("navigate-rows-2",
                    Button(b.Id(PdfCommandIds.LastPage, "home")),
                    Button(b.Id(PdfCommandIds.GoToPage, "home")))),
            new MatRibbonGroup("output", "Ausgabe") { Icon = "print", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.Print, "home"), MatRibbonSize.Large)));

    private static MatRibbonTab CommentTab(Places b) =>
        new MatRibbonTab("comment", "Kommentieren").Add(
            new MatRibbonGroup("markup", "Markieren") { Icon = "highlight", ShrinkOrder = 4 }.Add(
                Toggle(b.Id(PdfCommandIds.Highlight, "comment"), "tool", MatRibbonSize.Large),
                new MatRibbonStack("markup-rows",
                    Toggle(b.Id(PdfCommandIds.Underline, "comment"), "tool"),
                    Toggle(b.Id(PdfCommandIds.StrikeOut, "comment"), "tool"),
                    Toggle(b.Id(PdfCommandIds.Squiggly, "comment"), "tool")),
                ColorPicker(b.Id(PdfCommandIds.MarkupColor, "comment"), [.. MarkupPalette.Highlight.Select(entry => entry.Color), .. MarkupPalette.Ink.Select(entry => entry.Color)], null)),
            new MatRibbonGroup("notes", "Kommentar") { Icon = "sticky-note", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(PdfCommandIds.Note, "comment"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.TextBox, "comment"), "tool", MatRibbonSize.Large)),
            new MatRibbonGroup("draw", "Zeichnen") { Icon = "pen-line", ShrinkOrder = 2 }.Add(
                Toggle(b.Id(PdfCommandIds.Ink, "comment"), "tool", MatRibbonSize.Large),
                new MatRibbonStack("draw-rows",
                    Toggle(b.Id(PdfCommandIds.Rectangle, "comment"), "tool"),
                    Toggle(b.Id(PdfCommandIds.Ellipse, "comment"), "tool"),
                    Toggle(b.Id(PdfCommandIds.Line, "comment"), "tool")),
                new MatRibbonStack("draw-rows-2",
                    Toggle(b.Id(PdfCommandIds.Arrow, "comment"), "tool"),
                    ColorPicker(b.Id(PdfCommandIds.InkColor, "comment"), MarkupPalette.Ink.Select(entry => entry.Color), null),
                    Number(b.Id(PdfCommandIds.LineWidth, "comment"), 0.5, 12, 0.5, "pt", 1))),
            new MatRibbonGroup("stamps", "Stempel") { Icon = "stamp", ShrinkOrder = 1 }.Add(
                new MatRibbonCustom(PdfGalleries.StampGallery, "Stempel") { IsTall = true },
                Button(b.Id(PdfCommandIds.ManageStamps, "comment"))),
            new MatRibbonGroup("comment-selection", "Auswahl") { Icon = "trash", ShrinkOrder = 0 }.Add(
                Button(b.Id(PdfCommandIds.EditAnnotation, "comment")),
                Button(b.Id(PdfCommandIds.DeleteAnnotation, "comment"))));

    private static MatRibbonTab SignTab(Places b) =>
        new MatRibbonTab("sign", "Ausfüllen & Signieren").Add(
            new MatRibbonGroup("fill", "Ausfüllen") { Icon = "text-cursor-input", ShrinkOrder = 2 }.Add(
                Toggle(b.Id(PdfCommandIds.Select, "sign"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.HighlightFields, "sign"))),
            new MatRibbonGroup("signature", "Signieren") { Icon = "signature", ShrinkOrder = 4 }.Add(
                new MatRibbonCustom(PdfGalleries.SignatureGallery, "Signatur") { IsTall = true },
                new MatRibbonStack("signature-rows",
                    Toggle(b.Id(PdfCommandIds.Initials, "sign"), "tool"),
                    Button(b.Id(PdfCommandIds.ManageSignatures, "sign")))),
            new MatRibbonGroup("marks", "Einfügen") { Icon = "check", ShrinkOrder = 3 }.Add(
                new MatRibbonStack("marks-rows",
                    Toggle(b.Id(PdfCommandIds.TextBox, "sign"), "tool"),
                    Toggle(b.Id(PdfCommandIds.Date, "sign"), "tool"),
                    Toggle(b.Id(PdfCommandIds.Check, "sign"), "tool")),
                new MatRibbonStack("marks-rows-2",
                    Toggle(b.Id(PdfCommandIds.Cross, "sign"), "tool"),
                    Number(b.Id(PdfCommandIds.FontSize, "sign"), 6, 72, 1, "pt"))),
            new MatRibbonGroup("certify", "Abschließen") { Icon = "shield", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.SignDigitally, "sign"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.Flatten, "sign"), MatRibbonSize.Large)));

    private static MatRibbonTab EditTab(Places b) =>
        new MatRibbonTab("edit", "Bearbeiten").Add(
            new MatRibbonGroup("content", "Inhalt") { Icon = "type", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(PdfCommandIds.AddText, "edit"), "tool", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Image, "edit"), "tool", MatRibbonSize.Large),
                ColorPicker(b.Id(PdfCommandIds.InkColor, "edit"), MarkupPalette.Ink.Select(entry => entry.Color), null)),
            new MatRibbonGroup("redact", "Schwärzen") { Icon = "eye-off", ShrinkOrder = 2 }.Add(
                Toggle(b.Id(PdfCommandIds.Redact, "edit"), "tool", MatRibbonSize.Large)),
            new MatRibbonGroup("decorate", "Seitengestaltung") { Icon = "fill", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.Watermark, "edit"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.PageNumbers, "edit"), MatRibbonSize.Large)));

    private static MatRibbonTab PagesTab(Places b) =>
        new MatRibbonTab("pages", "Seiten").Add(
            new MatRibbonGroup("rotate", "Drehen") { Icon = "rotate-cw", ShrinkOrder = 3 }.Add(
                Button(b.Id(PdfCommandIds.RotateLeft, "pages"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.RotateRight, "pages"), MatRibbonSize.Large)),
            new MatRibbonGroup("organize", "Anordnen") { Icon = "arrow-up", ShrinkOrder = 2 }.Add(
                new MatRibbonStack("organize-rows",
                    Button(b.Id(PdfCommandIds.MoveUp, "pages")),
                    Button(b.Id(PdfCommandIds.MoveDown, "pages")),
                    Button(b.Id(PdfCommandIds.DeletePages, "pages")))),
            new MatRibbonGroup("insert", "Einfügen") { Icon = "file-plus", ShrinkOrder = 4 }.Add(
                Button(b.Id(PdfCommandIds.InsertBlank, "pages"), MatRibbonSize.Large),
                new MatRibbonStack("insert-rows",
                    Button(b.Id(PdfCommandIds.InsertFile, "pages")),
                    Button(b.Id(PdfCommandIds.AppendFiles, "pages")))),
            new MatRibbonGroup("divide", "Aufteilen") { Icon = "split-cells", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.Extract, "pages"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.Split, "pages"), MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Crop, "pages"), "tool", MatRibbonSize.Large)));

    private static MatRibbonTab FormTab(Places b) =>
        new MatRibbonTab("form", "Formular").Add(
            new MatRibbonGroup("fields", "Felder anlegen") { Icon = "text-cursor-input", ShrinkOrder = 2 }.Add(
                Toggle(b.Id(PdfCommandIds.FieldText, "form"), "tool", MatRibbonSize.Large),
                new MatRibbonStack("field-rows",
                    Toggle(b.Id(PdfCommandIds.FieldMultiline, "form"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldCheckBox, "form"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldRadio, "form"), "tool")),
                new MatRibbonStack("field-rows-2",
                    Toggle(b.Id(PdfCommandIds.FieldCombo, "form"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldList, "form"), "tool"),
                    Toggle(b.Id(PdfCommandIds.FieldSignature, "form"), "tool"))),
            new MatRibbonGroup("form-view", "Anzeige") { Icon = "eye", ShrinkOrder = 1 }.Add(
                Toggle(b.Id(PdfCommandIds.HighlightFields, "form"), size: MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.Select, "form"), "tool", MatRibbonSize.Large)));

    private static MatRibbonTab ProtectTab(Places b) =>
        new MatRibbonTab("protect", "Schützen").Add(
            new MatRibbonGroup("password", "Kennwort") { Icon = "lock", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(CommonCommandIds.Encrypt, "protect"), size: MatRibbonSize.Large)),
            new MatRibbonGroup("certificate", "Zertifikat") { Icon = "shield", ShrinkOrder = 2 }.Add(
                Button(b.Id(PdfCommandIds.SignDigitally, "protect"), MatRibbonSize.Large)),
            new MatRibbonGroup("remove", "Inhalte entfernen") { Icon = "eye-off", ShrinkOrder = 1 }.Add(
                Toggle(b.Id(PdfCommandIds.Redact, "protect"), "tool", MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.Flatten, "protect"), MatRibbonSize.Large)),
            new MatRibbonGroup("document", "Dokument") { Icon = "info", ShrinkOrder = 0 }.Add(
                Button(b.Id(PdfCommandIds.Properties, "protect"), MatRibbonSize.Large)));

    private static MatRibbonTab ViewTab(Places b) =>
        new MatRibbonTab("view", "Ansicht").Add(
            new MatRibbonGroup("panes", "Bereiche") { Icon = "sidebar", ShrinkOrder = 2 }.Add(
                Toggle(b.Id(PdfCommandIds.Sidebar, "view"), size: MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.HighlightFields, "view"), size: MatRibbonSize.Large)),
            new MatRibbonGroup("view-zoom", "Zoom") { Icon = "zoom-in", ShrinkOrder = 3 }.Add(
                Toggle(b.Id(PdfCommandIds.FitWidth, "view"), "fit", MatRibbonSize.Large),
                Toggle(b.Id(PdfCommandIds.FitPage, "view"), "fit", MatRibbonSize.Large),
                new MatRibbonStack("view-zoom-rows",
                    Button(b.Id(CommonCommandIds.ZoomIn, "view")),
                    Button(b.Id(CommonCommandIds.ZoomOut, "view")),
                    Button(b.Id(CommonCommandIds.Zoom100, "view")))),
            new MatRibbonGroup("export", "Exportieren") { Icon = "export", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.ExportImages, "view"), MatRibbonSize.Large),
                Button(b.Id(PdfCommandIds.ExportText, "view"), MatRibbonSize.Large)));

    private static MatRibbonTab AnnotationTab(Places b) =>
        new MatRibbonTab("annotation", "Kommentar") { Context = AnnotationContext }.Add(
            new MatRibbonGroup("annotation-edit", "Kommentar") { Icon = "edit", ShrinkOrder = 1 }.Add(
                Button(b.Id(PdfCommandIds.EditAnnotation, "annotation"), MatRibbonSize.Large),
                ColorPicker(b.Id(PdfCommandIds.InkColor, "annotation"), MarkupPalette.Ink.Select(entry => entry.Color), null),
                ColorPicker(b.Id(PdfCommandIds.MarkupColor, "annotation"), [.. MarkupPalette.Highlight.Select(entry => entry.Color)], null)),
            new MatRibbonGroup("annotation-delete", "Entfernen") { Icon = "trash", ShrinkOrder = 0 }.Add(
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
