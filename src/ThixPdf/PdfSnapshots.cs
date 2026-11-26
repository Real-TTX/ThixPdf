using Avalonia.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Documents;
using ThixPdf.Core.Models;
using ThixPdf.Editor;
using ThixPdf.Pages;
using ThixPdf.Pdf;
using ThixPdf.Shell;

namespace ThixPdf;

/// <summary>
/// ThixPdf's own pictures of "--snapshot" (besides the shell's): Kommentieren with a selected highlight, a form being filled, a signed
/// signature field, the page tools, the backstage pages Signaturen (list and form), Stempel and Drucken – from the sample lease and a sample
/// library (only in the snapshot's temporary data folder).
/// </summary>
public static class PdfSnapshots
{
    /// <summary>A signature as a hand would write "A. Berger": loops and a long stroke, in the unit box of 3 : 1.</summary>
    public static IReadOnlyList<IReadOnlyList<StrokePoint>> SampleStrokes { get; } =
    [
        Curve(t => (0.04 + 0.10 * t, 0.80 - 0.62 * Math.Sin(Math.PI * t * 0.5)), 18),
        Curve(t => (0.14 + 0.06 * t, 0.18 + 0.62 * t), 10),
        Curve(t => (0.08 + 0.12 * t, 0.55 - 0.03 * Math.Sin(Math.PI * t)), 10),
        Curve(t => (0.26 + 0.05 * Math.Sin(2 * Math.PI * t), 0.20 + 0.60 * t + 0.08 * Math.Sin(2 * Math.PI * t)), 26),
        Curve(t => (0.30 + 0.62 * t, 0.60 + 0.12 * Math.Sin(6 * Math.PI * t) * (1 - t) - 0.15 * t), 60),
        Curve(t => (0.22 + 0.74 * t, 0.86 - 0.05 * t), 14),
    ];

    public static TopLevel Show(App app, DocumentWindow window, string name)
    {
        var editor = (PdfEditor)window.Editor;
        switch (name)
        {
            case App.CommentScene:
                window.Ribbon.SelectTab("comment");
                if (editor.Annotations(0).FirstOrDefault(info => info.Kind == PdfAnnotationKind.Highlight) is { } highlight)
                {
                    editor.SelectAnnotation(new AnnotationRef(0, highlight.Index));
                }

                break;
            case App.FormScene:
                window.Ribbon.SelectTab("sign");
                if (editor.FormFields(0).FirstOrDefault(field => field.Name == "Einzugsdatum") is { } date)
                {
                    _ = editor.FillFieldAsync(0, date);
                    if (editor.OpenEditorControl is TextBox box)
                    {
                        box.Text = "01.12.2026";
                        box.CaretIndex = box.Text.Length;
                    }
                }

                break;
            case App.SignScene:
                window.Ribbon.SelectTab("sign");
                var signature = SampleSignature();
                if (editor.FormFields(1).FirstOrDefault(field => field.Kind == PdfFormFieldKind.Signature) is { } field)
                {
                    editor.PlaceSignature(1, new PdfRect(field.Rect.X + 10, field.Rect.Y, 150, 50), signature);
                    editor.GoToPage(1);
                    if (editor.Annotations(1).LastOrDefault() is { } placed)
                    {
                        editor.SelectAnnotation(new AnnotationRef(1, placed.Index));
                    }
                }

                break;
            case App.PagesScene:
                window.Ribbon.SelectTab("pages");
                editor.Sidebar.IsVisible = true;
                editor.Sidebar.SelectPages([1]);
                break;
            case App.SignaturesScene:
                SampleSignature();
                window.ShowBackstage(App.SignaturesPageId);
                break;
            case App.SignatureFormScene:
                var drawn = SampleSignature();
                window.ShowBackstage(App.SignaturesPageId);
                if (window.Backstage.CurrentPage is SignaturesHost host)
                {
                    host.ShowForm(drawn.Id, null);
                }

                break;
            case App.StampsScene:
                StampService.List();
                window.ShowBackstage(App.StampsPageId);
                break;
            case App.PrintScene:
                window.ShowBackstage(App.PrintPageId);
                break;
        }

        WaitForPictures(editor);
        return window;
    }

    public static void End(DocumentWindow window, string name, TopLevel shown)
    {
        var editor = (PdfEditor)window.Editor;
        editor.CommitOpenEditors();
        window.Backstage.Close();
        if (name is App.FormScene or App.SignScene && window.Document is PdfDocument { FilePath: { } path, FileType: { } type } document)
        {
            // the sample as it was, saved: the next pictures show no unsaved changes
            document.Load(SamplePdf.Contract());
            document.MarkSaved(path, type);
        }

        editor.SelectAnnotation(null);
        editor.Tool = EditorTool.Select;
        editor.Sidebar.ClearPageSelection();
        editor.GoToPage(0);
        window.Ribbon.SelectTab("home");
    }

    /// <summary>The sample library: Anna's drawn signature (default) and her typed initials.</summary>
    private static SavedSignature SampleSignature()
    {
        if (SignatureService.List().FirstOrDefault(signature => signature.Kind == SignatureKind.Drawn) is { } existing)
        {
            return existing;
        }

        var drawn = SignatureService.Save(SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Drawn) with
        {
            Name = "Unterschrift",
            Strokes = SampleStrokes,
            IsDefault = true,
        });
        SignatureService.Save(SignatureService.CreateNew(SignatureUse.Initials, SignatureKind.Typed) with { Name = "Kürzel AB", Text = "AB" });
        return drawn;
    }

    /// <summary>Lets the layout and the renderer finish: every visible tile is drawn before the picture is taken (at most 5 s).</summary>
    private static void WaitForPictures(PdfEditor editor)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        do
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            editor.Panel.UpdateLayout();
            Thread.Sleep(25);
        }
        while ((editor.Renderer.IsBusy || Avalonia.Threading.Dispatcher.UIThread.HasJobsWithPriority(Avalonia.Threading.DispatcherPriority.Background)) && DateTime.UtcNow < until);

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static IReadOnlyList<StrokePoint> Curve(Func<double, (double X, double Y)> at, int points) =>
        [.. Enumerable.Range(0, points + 1).Select(index => at(index / (double)points)).Select(point => new StrokePoint(point.X, point.Y))];
}
