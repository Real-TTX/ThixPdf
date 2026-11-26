using Avalonia.Controls;
using ThixPdf.Shell;

namespace ThixPdf.Editor;

/// <summary>The right click on the pages: what fits there – the text (Kopieren, Markieren), a comment (Bearbeiten, Löschen), the page.</summary>
public static class PdfContextMenu
{
    public static ContextMenu Create(PdfEditor editor)
    {
        var entries = new List<object?>();
        if (editor.TextSelection is not null)
        {
            entries.AddRange([PdfCommandIds.Copy, null, PdfCommandIds.Highlight, PdfCommandIds.Underline, PdfCommandIds.StrikeOut, PdfCommandIds.Squiggly, null]);
        }

        if (editor.SelectedAnnotation is not null)
        {
            entries.AddRange([PdfCommandIds.EditAnnotation, PdfCommandIds.DeleteAnnotation, null]);
        }

        entries.AddRange([
            PdfCommandIds.Note,
            PdfCommandIds.TextBox,
            new CommandMenu.Submenu("Seite", "file", [PdfCommandIds.RotateLeft, PdfCommandIds.RotateRight, null, PdfCommandIds.InsertBlank, PdfCommandIds.Extract, null, PdfCommandIds.DeletePages]),
            null,
            PdfCommandIds.Find,
            PdfCommandIds.Print,
        ]);
        return CommandMenu.Create(editor.Window, entries, hiddenWhenDisabled: [PdfCommandIds.EditAnnotation, PdfCommandIds.Copy]);
    }
}
