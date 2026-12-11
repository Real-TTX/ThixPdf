using Avalonia.Headless.XUnit;
using Avalonia.Input;
using ThixPdf.Core.Commands;
using ThixPdf.Core.Documents;
using ThixPdf.Editor;
using ThixPdf.Pdf;

namespace ThixPdf.UiTests;

/// <summary>
/// Designing pages like in Word, headless: text frames written in place with paragraphs and looks, moved and written again; pictures moved,
/// resized and copied; form fields put in with a click and moved while designing; watermark and header/footer that stay editable and count pages.
/// </summary>
public sealed partial class PdfEditorTests
{
    [AvaloniaFact]
    public async Task A_text_frame_is_written_in_place_with_paragraphs_and_looks()
    {
        using var scope = new PdfScope();
        var (window, editor) = scope.Open();
        var before = editor.Elements(1).Count;
        editor.GoToPage(1);
        editor.Tool = EditorTool.AddText;
        Click(editor, 1, new PdfPoint(90, 120));

        var frameEditor = Assert.IsType<TextFrameEditor>(editor.OpenEditorControl);
        Assert.Same(frameEditor, editor.FrameEditor);
        Assert.Contains(PdfRibbon.TextFrameContext, window.RibbonDefinition.ActiveContexts);
        Assert.Equal("text", window.Ribbon.SelectedTab?.Id);
        frameEditor.ReplaceSelection("Mietbeginn\nDie Wohnung wird am 1. Dezember übergeben.");
        frameEditor.SelectAll();
        await window.Commands.ExecuteAsync(PdfDesignCommandIds.Bold);
        Assert.True(editor.TextFormat?.Bold);
        await window.Commands.ExecuteAsync(PdfDesignCommandIds.AlignCenter);
        editor.CommitOpenEditors();

        Assert.Null(editor.FrameEditor);
        var frameInfo = Assert.Single(editor.Elements(1).Where(element => element.Kind == PdfElementKind.TextFrame).Skip(before));
        var frame = editor.Document.File.GetTextFrame(1, frameInfo.Id);
        Assert.Equal(["Mietbeginn", "Die Wohnung wird am 1. Dezember übergeben."], frame.Paragraphs.Select(paragraph => paragraph.Text));
        Assert.All(frame.Paragraphs, paragraph =>
        {
            Assert.Equal(PdfTextAlign.Center, paragraph.Align);
            Assert.All(paragraph.Runs, run => Assert.True(run.Style.Bold));
        });
        Assert.Contains("Mietbeginn", editor.Document.File.GetText(1).Text, StringComparison.Ordinal);
        Assert.Equal(new ElementRef(1, frameInfo.Id), editor.SelectedElement);

        await window.Commands.ExecuteAsync(CommonCommandIds.Undo);
        Assert.DoesNotContain(editor.Elements(1), element => element.Id == frameInfo.Id);
    }

    [AvaloniaFact]
    public void A_text_frame_is_selected_moved_written_again_and_kept_across_saving()
    {
        using var scope = new PdfScope();
        var (_, editor) = scope.Open();
        string? id = null;
        Assert.True(editor.Edit("Text", file => id = file.AddTextFrame(1, new PdfRect(80, 150, 300, 20), PdfTextFrame.FromPlainText("Erste Fassung", PdfTextStyle.Default))));
        var placed = editor.Element(new ElementRef(1, id!))!;

        Click(editor, 1, placed.Rect.Center);
        Assert.Equal(new ElementRef(1, id!), editor.SelectedElement);
        Assert.Null(editor.FrameEditor);

        Drag(editor, 1, placed.Rect.Center, placed.Rect.Center.Offset(40, 60));
        var moved = editor.Element(new ElementRef(1, id!))!;
        Assert.Equal(placed.Rect.X + 40, moved.Rect.X, 1);
        Assert.Equal(placed.Rect.Y + 60, moved.Rect.Y, 1);

        Click(editor, 1, moved.Rect.Center); // the second click writes into it
        var frameEditor = Assert.IsType<TextFrameEditor>(editor.FrameEditor);
        frameEditor.SelectAll();
        frameEditor.ReplaceSelection("Zweite Fassung");
        editor.CommitOpenEditors();
        Assert.Equal("Zweite Fassung", editor.Document.File.GetTextFrame(1, id!).PlainText);

        var saved = editor.Document.File.Save(PdfSaveMode.Full);
        editor.Document.Load(saved);
        TestData.Settle();
        var reopened = Assert.Single(editor.Elements(1), element => element.Kind == PdfElementKind.TextFrame);
        Assert.Equal("Zweite Fassung", editor.Document.File.GetTextFrame(1, reopened.Id).PlainText);
        Assert.Equal(moved.Rect.X, reopened.Rect.X, 1);
    }

    [AvaloniaFact]
    public void A_picture_is_moved_resized_copied_with_control_and_deleted()
    {
        using var scope = new PdfScope();
        var (window, editor) = scope.Open();
        string? id = null;
        Assert.True(editor.Edit("Bild einfügen", file => id = file.AddImage(1, new PdfRect(100, 300, 120, 60), PdfImage.FromBgra(4, 2, Enumerable.Repeat((byte)90, 32).ToArray()), "Logo.png")));
        var picture = editor.Element(new ElementRef(1, id!))!;
        Assert.Equal(PdfElementKind.Image, picture.Kind);

        Click(editor, 1, picture.Rect.Center);
        Assert.Contains(PdfRibbon.ImageContext, window.RibbonDefinition.ActiveContexts);
        Drag(editor, 1, picture.Rect.Center, picture.Rect.Center.Offset(30, 0));
        var moved = editor.Element(new ElementRef(1, id!))!;
        Assert.Equal(picture.Rect.X + 30, moved.Rect.X, 1);

        // the handle at the bottom right: proportional, twice as wide
        var corner = new PdfPoint(moved.Rect.Right + 2 / editor.Panel.Scale, moved.Rect.Bottom + 2 / editor.Panel.Scale);
        Drag(editor, 1, corner, corner.Offset(moved.Rect.Width, 0));
        var resized = editor.Element(new ElementRef(1, id!))!;
        Assert.Equal(moved.Rect.Width * 2, resized.Rect.Width, 0);
        Assert.Equal(resized.Rect.Width / 2, resized.Rect.Height, 0);

        var from = resized.Rect.Center;
        editor.PointerPressed(1, from, editor.Panel.ToPanel(1, from), 1, KeyModifiers.None);
        editor.PointerMoved(1, from.Offset(0, 150), editor.Panel.ToPanel(1, from.Offset(0, 150)), isPressed: true, KeyModifiers.Control);
        editor.PointerReleased(1, from.Offset(0, 150), editor.Panel.ToPanel(1, from.Offset(0, 150)), KeyModifiers.Control);
        TestData.Settle();
        Assert.Equal(2, editor.Elements(1).Count(element => element.Kind == PdfElementKind.Image));
        Assert.NotEqual(id, editor.SelectedElement?.Id);

        editor.DeleteSelection();
        Assert.Single(editor.Elements(1), element => element.Kind == PdfElementKind.Image);
    }

    [AvaloniaFact]
    public void Form_fields_go_in_with_a_click_and_are_moved_while_designing()
    {
        using var scope = new PdfScope();
        var (window, editor) = scope.Open();
        window.Ribbon.SelectTab("form");
        Assert.True(editor.IsDesigningForm);

        editor.Tool = EditorTool.FieldText;
        Click(editor, 1, new PdfPoint(100, 420));

        var field = Assert.Single(editor.FormFields(1), candidate => candidate.Name == "Textfeld1");
        Assert.Equal(new FieldRef(1, field.AnnotationIndex), editor.SelectedField);
        Assert.Equal(EditorTool.Select, editor.Tool);
        Assert.Contains(PdfRibbon.FieldContext, window.RibbonDefinition.ActiveContexts);

        Assert.True(editor.Edit("Feld ausfüllen", file => file.SetFieldText(1, field.AnnotationIndex, "bleibt")));
        Drag(editor, 1, field.Rect.Center, field.Rect.Center.Offset(50, 40));
        var moved = Assert.Single(editor.FormFields(1), candidate => candidate.Name == "Textfeld1");
        Assert.Equal(field.Rect.X + 50, moved.Rect.X, 1);
        Assert.Equal(field.Rect.Y + 40, moved.Rect.Y, 1);
        Assert.Equal("bleibt", moved.Value);

        editor.DeleteSelection();
        Assert.DoesNotContain(editor.FormFields(1), candidate => candidate.Name == "Textfeld1");

        window.Ribbon.SelectTab("home");
        Assert.False(editor.IsDesigningForm);
    }

    [AvaloniaFact]
    public async Task The_watermark_stays_editable_and_is_removed()
    {
        using var scope = new PdfScope();
        var (window, editor) = scope.Open();
        Assert.False(editor.HasWatermark);
        Assert.True(editor.Edit("Wasserzeichen", file => file.SetWatermark(new PdfWatermark { Text = "ENTWURF" })));
        Assert.True(editor.HasWatermark);
        Assert.Contains(editor.Elements(0), element => element.Kind == PdfElementKind.Watermark);
        Assert.Equal("ENTWURF", editor.Document.File.GetWatermark()?.Text);

        await window.Commands.ExecuteAsync(PdfDesignCommandIds.RemoveWatermark);
        Assert.False(editor.HasWatermark);
        Assert.DoesNotContain(editor.Elements(0), element => element.Kind == PdfElementKind.Watermark);
    }

    [AvaloniaFact]
    public void Page_numbers_count_on_when_a_page_comes_in()
    {
        using var scope = new PdfScope();
        var (_, editor) = scope.Open();
        Assert.True(editor.Edit("Seitenzahlen", file => file.SetHeaderFooter(new PdfHeaderFooter { FooterCenter = "Seite {page} von {pages}" })));
        Assert.Contains("Seite 2 von 2", editor.Document.File.GetText(1).Text, StringComparison.Ordinal);

        editor.GoToPage(1);
        editor.InsertBlankPage();
        Assert.Equal(3, editor.Document.PageCount);
        Assert.Contains("Seite 1 von 3", editor.Document.File.GetText(0).Text, StringComparison.Ordinal);
        Assert.Contains("Seite 3 von 3", editor.Document.File.GetText(2).Text, StringComparison.Ordinal);
        Assert.True(editor.HasHeaderFooter);
    }
}
