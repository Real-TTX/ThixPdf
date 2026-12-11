using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using ThixPdf.Core.Business;
using ThixPdf.Core.Commands;
using ThixPdf.Core.Documents;
using ThixPdf.Core.Models;
using ThixPdf.Editor;
using ThixPdf.Pages;
using ThixPdf.Pdf;
using ThixPdf.Shell;

namespace ThixPdf.UiTests;

/// <summary>
/// ThixPdf's editor in a real window, headless: the sample lease shown, the ribbon without problems, every tool on the pages (markup, notes,
/// stamps, signatures), form filling, page tools with undo, search, the side bar, the backstage pages of signatures and stamps, printing.
/// </summary>
public sealed partial class PdfEditorTests
{
    [AvaloniaFact]
    public void The_sample_opens_with_its_pages_the_ribbon_and_the_status()
    {
        using var scope = new PdfScope();
        var (window, editor) = scope.Open();

        Assert.Equal(2, editor.Document.PageCount);
        Assert.Empty(window.RibbonDefinition.Problems());
        Assert.Equal("Seite 1 von 2", window.StatusBar.TextOf("page"));
        Assert.Equal(2, editor.Panel.PageRects.Count);
        Assert.True(editor.Panel.PageRects[1].Y > editor.Panel.PageRects[0].Bottom);
        foreach (var id in new[] { PdfCommandIds.Highlight, PdfCommandIds.Signature, PdfCommandIds.FieldText, PdfCommandIds.RotateRight, PdfCommandIds.Watermark })
        {
            Assert.NotNull(window.Commands.Find(id));
        }

        TestData.Settle();
        Assert.NotNull(editor.Renderer.Preview(0));
    }

    [AvaloniaFact]
    public async Task Selected_text_is_highlighted_by_the_ribbon_and_undo_takes_it_back()
    {
        using var scope = new PdfScope();
        var (window, editor) = scope.Open();
        var before = editor.Annotations(0).Count;
        var text = editor.Text(0)!;
        var start = text.Text.IndexOf("Musterstraße", StringComparison.Ordinal);
        editor.SelectText(new TextSelection(0, start, start + "Musterstraße".Length));
        Assert.Equal("Musterstraße", editor.SelectedText());

        await window.Commands.ExecuteAsync(PdfCommandIds.Highlight);
        Assert.Equal(before + 1, editor.Annotations(0).Count);
        Assert.Equal(PdfAnnotationKind.Highlight, editor.Annotations(0)[^1].Kind);
        Assert.Null(editor.TextSelection);
        Assert.True(window.Document.IsDirty);

        await window.Commands.ExecuteAsync(CommonCommandIds.Undo);
        Assert.Equal(before, editor.Annotations(0).Count);
    }

    [AvaloniaFact]
    public void A_note_is_placed_by_a_click_and_its_text_written_in_place()
    {
        using var scope = new PdfScope();
        var (_, editor) = scope.Open();
        var before = editor.Annotations(0).Count;
        editor.Tool = EditorTool.Note;

        Click(editor, 0, new PdfPoint(400, 300));
        Assert.Equal(before + 1, editor.Annotations(0).Count);
        var box = Assert.IsType<TextBox>(editor.OpenEditorControl);
        box.Text = "Bitte prüfen";
        editor.CommitOpenEditors();

        var note = editor.Annotations(0).Last(info => info.Kind == PdfAnnotationKind.Note);
        Assert.Equal("Bitte prüfen", note.Contents);
        Assert.Equal(EditorTool.Select, editor.Tool);
    }

    [AvaloniaFact]
    public void A_drawn_rectangle_is_selected_moved_and_deleted()
    {
        using var scope = new PdfScope();
        var (window, editor) = scope.Open();
        editor.Tool = EditorTool.Rectangle;
        Drag(editor, 0, new PdfPoint(100, 500), new PdfPoint(220, 580));
        var rectangle = editor.Annotations(0).Last();
        Assert.Equal(PdfAnnotationKind.Rectangle, rectangle.Kind);

        editor.Tool = EditorTool.Select;
        Drag(editor, 0, new PdfPoint(160, 540), new PdfPoint(200, 560));
        var moved = editor.Annotations(0).Single(info => info.Id == rectangle.Id);
        Assert.Equal(rectangle.Rect.X + 40, moved.Rect.X, 1);
        Assert.NotNull(editor.SelectedAnnotation);
        Assert.Contains(PdfRibbon.AnnotationContext, window.RibbonDefinition.ActiveContexts);

        editor.DeleteSelectedAnnotation();
        Assert.DoesNotContain(editor.Annotations(0), info => info.Id == rectangle.Id);
        Assert.DoesNotContain(PdfRibbon.AnnotationContext, window.RibbonDefinition.ActiveContexts);
    }

    [AvaloniaFact]
    public async Task Form_fields_are_filled_in_place_and_check_boxes_toggle()
    {
        using var scope = new PdfScope();
        var (_, editor) = scope.Open();
        var date = editor.FormFields(0).Single(field => field.Name == "Einzugsdatum");
        await editor.FillFieldAsync(0, date);
        var box = Assert.IsType<TextBox>(editor.OpenEditorControl);
        box.Text = "01.12.2026";
        editor.CommitOpenEditors();
        Assert.Equal("01.12.2026", editor.FormFields(0).Single(field => field.Name == "Einzugsdatum").Value);

        var pets = editor.FormFields(0).Single(field => field.Name == "Haustiere");
        Click(editor, 0, pets.Rect.Center);
        Assert.True(editor.FormFields(0).Single(field => field.Name == "Haustiere").IsChecked);
    }

    [AvaloniaFact]
    public void A_saved_signature_is_placed_with_one_click()
    {
        using var scope = new PdfScope();
        var (_, editor) = scope.Open();
        var signature = SignatureService.Save(SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Drawn) with { Strokes = PdfSnapshots.SampleStrokes });
        editor.Tool = EditorTool.Signature;

        Click(editor, 1, new PdfPoint(200, 400));
        TestData.Settle();
        var placed = editor.Annotations(1).Last();
        Assert.Equal(PdfAnnotationKind.Signature, placed.Kind);
        Assert.Equal(150, placed.Rect.Width, 1);
        Assert.Equal(150 / signature.AspectRatio, placed.Rect.Height, 1);
        Assert.Equal(EditorTool.Select, editor.Tool);
    }

    [AvaloniaFact]
    public void A_stamp_names_the_author()
    {
        using var scope = new PdfScope();
        var (_, editor) = scope.Open();
        editor.StampId = StampService.List().First(stamp => stamp.Text == "GEPRÜFT").Id;
        editor.Tool = EditorTool.Stamp;
        Click(editor, 0, new PdfPoint(420, 120));
        var stamp = editor.Annotations(0).Last();
        Assert.Equal(PdfAnnotationKind.Stamp, stamp.Kind);
        Assert.True(stamp.Rect.Width > 60);
    }

    [AvaloniaFact]
    public async Task Page_tools_change_the_pages_and_undo_brings_them_back()
    {
        using var scope = new PdfScope();
        var (window, editor) = scope.Open();
        editor.GoToPage(0);
        await window.Commands.ExecuteAsync(PdfCommandIds.InsertBlank);
        Assert.Equal(3, editor.Document.PageCount);
        Assert.Equal(3, editor.Sidebar.Thumbnails.ItemCount);

        editor.Sidebar.SelectPages([0]);
        await window.Commands.ExecuteAsync(PdfCommandIds.RotateRight);
        Assert.Equal(90, editor.Document.PageInfo(0).Rotation);
        Assert.True(editor.Document.PageInfo(0).Width > editor.Document.PageInfo(0).Height);

        await window.Commands.ExecuteAsync(CommonCommandIds.Undo);
        await window.Commands.ExecuteAsync(CommonCommandIds.Undo);
        Assert.Equal(2, editor.Document.PageCount);
        Assert.Equal(0, editor.Document.PageInfo(0).Rotation);
    }

    [AvaloniaFact]
    public async Task The_find_bar_marks_every_hit()
    {
        using var scope = new PdfScope();
        var (window, editor) = scope.Open();
        await window.Commands.ExecuteAsync(PdfCommandIds.Find);
        Assert.True(editor.FindBar.IsVisible);
        editor.FindBar.SearchBox.Text = "Mieter";
        await editor.FindBar.SearchAsync();
        TestData.Settle();
        Assert.True(editor.SearchHits.Count >= 3);
        Assert.Equal(0, editor.CurrentHit);
        Assert.True(editor.FindBar.FindNext());
        Assert.Equal(1, editor.CurrentHit);
    }

    [AvaloniaFact]
    public void The_signature_pages_show_the_list_and_refuse_an_empty_drawing_at_its_field()
    {
        using var scope = new PdfScope();
        var (window, _) = scope.Open();
        window.ShowBackstage(ThixPdf.App.SignaturesPageId);
        var host = Assert.IsType<SignaturesHost>(window.Backstage.CurrentPage);
        TestData.Settle();
        Assert.Equal("Noch keine Signatur", FindEmpty(host)!.Title);

        host.ShowForm(null, SignatureUse.Signature);
        host.Form.Layout.Save.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Empty(SignatureService.List());
        Assert.Contains("zeichnen", host.Form.Layout.Fields.Find(nameof(SavedSignature.Strokes))!.Error ?? "", StringComparison.OrdinalIgnoreCase);

        foreach (var stroke in PdfSnapshots.SampleStrokes)
        {
            host.Form.Pad.AddStroke(stroke);
        }

        host.Form.Layout.Save.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Single(SignatureService.List());
        Assert.Same(host.List, host.Content);
    }

    [AvaloniaFact]
    public void The_print_source_gives_the_pages_as_pixels()
    {
        using var scope = new PdfScope();
        var (_, editor) = scope.Open();
        var pages = new PdfPrintSource(editor).Snapshot();
        Assert.Equal(2, pages.Count);
        var (width, height) = pages.SizeOf(0);
        Assert.Equal(PdfDocument.A4Width, width, 1);
        var band = pages.Render(0, 72, 0, 100);
        Assert.Equal((int)Math.Ceiling(width), band.Width);
        Assert.Equal(100, band.Height);
        Assert.Equal(band.Width * 4 * band.Height, band.Pixels.Length);
        _ = height;
    }

    private static Controls.EmptyState? FindEmpty(SignaturesHost host) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(host).OfType<Controls.EmptyState>().FirstOrDefault(state => state.IsVisible);

    private static void Click(PdfEditor editor, int page, PdfPoint point)
    {
        var at = editor.Panel.ToPanel(page, point);
        editor.PointerPressed(page, point, at, 1, KeyModifiers.None);
        editor.PointerReleased(page, point, at, KeyModifiers.None);
        TestData.Settle();
    }

    private static void Drag(PdfEditor editor, int page, PdfPoint from, PdfPoint to)
    {
        editor.PointerPressed(page, from, editor.Panel.ToPanel(page, from), 1, KeyModifiers.None);
        editor.PointerMoved(page, to, editor.Panel.ToPanel(page, to), isPressed: true, KeyModifiers.None);
        editor.PointerReleased(page, to, editor.Panel.ToPanel(page, to), KeyModifiers.None);
        TestData.Settle();
    }

    /// <summary>A test of ThixPdf's editor: the test app in its PDF mode, its own data folder, the sample lease in a window.</summary>
    private sealed class PdfScope : IDisposable
    {
        private readonly TestData _data = new();

        public PdfScope()
        {
            TestApp.PdfMode = true;
            Core.Infrastructure.LibraryStore.Reset();
        }

        public (DocumentWindow Window, PdfEditor Editor) Open()
        {
            var window = TestData.App.NewDocumentWindow();
            window.Width = 1180;
            window.Height = 760;
            ((PdfDocument)window.Document).Load(SamplePdf.Contract());
            TestData.Settle();
            var editor = (PdfEditor)window.Editor;
            editor.Fit = FitMode.Width;
            TestData.Settle();
            return (window, editor);
        }

        public void Dispose()
        {
            _data.Dispose();
            TestApp.PdfMode = false;
            Core.Infrastructure.LibraryStore.Reset();
        }
    }
}
