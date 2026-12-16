using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using MatDesktop;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Documents;
using ThixPdf.Core.Models;
using ThixPdf.Editor;
using ThixPdf.Pages;
using ThixPdf.Pdf;
using ThixPdf.Shell;

namespace ThixPdf;

/// <summary>
/// ThixPdf on the document shell: the definition (<see cref="ThixPdfApp"/>), the document (<see cref="PdfDocument"/>), the editor
/// (<see cref="PdfEditor"/>), the commands and the ribbon, the backstage pages Drucken, Signaturen and Stempel, the tiles of Neu, the self test
/// of the PDF engine and the snapshot scenes. Start-up, single instance, tray, setup, updates, the window, the backstage and the settings are
/// <see cref="DocumentApplication"/>'s.
/// </summary>
public partial class App : DocumentApplication
{
    public const string PrintPageId = "print";
    public const string SignaturesPageId = "signatures";
    public const string StampsPageId = "stamps";

    public const string CommentScene = "main-comment";
    public const string FormScene = "main-form";
    public const string SignScene = "main-sign";
    public const string PagesScene = "main-pages";
    public const string DesignScene = "main-design";
    public const string FormDesignScene = "main-form-design";
    public const string SignaturesScene = "backstage-signatures";
    public const string SignatureFormScene = "backstage-signature-form";
    public const string StampsScene = "backstage-stamps";
    public const string PrintScene = "backstage-print";

    public override AppDefinition Definition => ThixPdfApp.Definition;

    public override string SampleDocumentName => "Mietvertrag Musterstraße 12";

    /// <summary>The scenes of the snapshots (also drawn by the UI tests' app in its PDF mode: LanguageTests).</summary>
    public static IReadOnlyList<string> Scenes { get; } = [CommentScene, FormScene, SignScene, PagesScene, DesignScene, FormDesignScene, SignaturesScene, SignatureFormScene, StampsScene, PrintScene];

    public override IReadOnlyList<string> SnapshotScenes => Scenes;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        base.Initialize();
    }

    public override AppDocument CreateDocument(string untitledName) => new PdfDocument(untitledName);

    public override DocumentEditor CreateEditor(DocumentWindow window, AppDocument document)
    {
        var editor = new PdfEditor(window, (PdfDocument)document);
        editor.Sidebar.IsVisible = SettingsService.AppValue("sidebar") != "0";
        return editor;
    }

    public override void AddCommands(DocumentWindow window) => PdfCommands.Add(window);

    public override MatRibbonDefinition CreateRibbon(DocumentWindow window) => PdfRibbon.Create(window);

    public override Control? CreateRibbonContent(DocumentWindow window, MatRibbonCustom item) => PdfGalleries.Create(window, item.Id);

    public override IEnumerable<BackstageItem> CreateBackstageItems(DocumentWindow window) => BackstageItemsOf(window);

    /// <summary>Drucken, Signaturen and Stempel in the backstage (also used by the UI tests' app).</summary>
    public static IEnumerable<BackstageItem> BackstageItemsOf(DocumentWindow window) =>
    [
        new(PrintPageId, T("Drucken", "Print"), "print", () => new PrintPage(window, new PdfPrintSource((PdfEditor)window.Editor)), Shortcut: window.Commands.Find(PdfCommandIds.Print)?.CurrentShortcut),
        new(SignaturesPageId, T("Signaturen", "Signatures"), "signature", () => new SignaturesHost()),
        new(StampsPageId, T("Stempel", "Stamps"), "stamp", () => new StampsHost()),
    ];

    public override IEnumerable<NewTile> NewTiles(DocumentWindow window) =>
    [
        new(T("Aus Bildern", "From images"), "image", T("Fotos oder Scans (PNG, JPEG) werden ein PDF – eine Seite je Bild.", "Photos or scans (PNG, JPEG) become a PDF – one page per image."), () => NewFromImagesAsync(window)),
        new(T("Zusammenführen", "Merge"), "files", T("Mehrere PDFs werden ein neues PDF, in der gewählten Reihenfolge.", "Several PDFs become one new PDF, in the order you choose."), () => NewFromPdfsAsync(window)),
    ];

    public override IEnumerable<(string Name, Func<Task<string>> Check)> SelfTestChecks() => [("PDF engine (open, render, text, annotate, forms, pages, password, signature)", PdfSelfTest.RunAsync)];

    /// <summary>The sample contract of the snapshots: two pages of text, a form, a highlight and a note.</summary>
    protected override void FillSampleDocument(AppDocument document) => ((PdfDocument)document).Load(SamplePdf.Contract());

    public override TopLevel ShowSnapshotScene(DocumentWindow window, string name) => PdfSnapshots.Show(this, window, name);

    public override void EndSnapshotScene(DocumentWindow window, string name, TopLevel shown) => PdfSnapshots.End(window, name, shown);

    /// <summary>Neu › Aus Bildern: the chosen pictures, one page each (A4, the picture fitted), in a new window.</summary>
    private async Task NewFromImagesAsync(DocumentWindow owner)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("Bilder für das PDF wählen", "Choose images for the PDF"),
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType(T("Bilder", "Images")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp"] }],
        });
        var paths = files.Select(file => file.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count == 0)
        {
            return;
        }

        await CreateDocumentFromAsync(owner, T("Aus Bildern", "From images"), async () =>
        {
            var images = new List<byte[]>();
            foreach (var path in paths)
            {
                images.Add(await File.ReadAllBytesAsync(path));
            }

            using var file = PdfFile.FromImages(images, PdfPageSizeMode.A4);
            return file.Save();
        });
    }

    /// <summary>Neu › Zusammenführen: the chosen PDFs one after the other, in a new window.</summary>
    private async Task NewFromPdfsAsync(DocumentWindow owner)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("PDFs zum Zusammenführen wählen", "Choose PDFs to merge"),
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType(T("PDF-Dokumente", "PDF documents")) { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
        });
        var paths = files.Select(file => file.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count == 0)
        {
            return;
        }

        await CreateDocumentFromAsync(owner, T("Zusammenführen", "Merge"), async () =>
        {
            using var merged = PdfFile.CreateEmpty();
            foreach (var path in paths)
            {
                using var source = PdfFile.Open(await File.ReadAllBytesAsync(path));
                merged.ImportPages(source, null, merged.PageCount);
            }

            return merged.Save();
        });
    }

    /// <summary>A new, unsaved document from the bytes <paramref name="create"/> makes (shown in a window of its own); a refusal in words.</summary>
    private async Task CreateDocumentFromAsync(DocumentWindow owner, string what, Func<Task<byte[]>> create)
    {
        try
        {
            var bytes = await create();
            var window = NewDocumentWindow();
            ((PdfDocument)window.Document).Replace(what, bytes);
        }
        catch (PdfPasswordException)
        {
            owner.ShowMessage(T("Ein gewähltes PDF ist mit einem Kennwort geschützt. Öffnen Sie es und entfernen Sie das Kennwort zuerst.", "One of the chosen PDFs is protected with a password. Open it and remove the password first."), InfoSeverity.Error, isClosable: true);
        }
        catch (Exception exception) when (exception is PdfException or IOException)
        {
            owner.ShowMessage(F("Das PDF lässt sich nicht erstellen: {0}", "The PDF can’t be created: {0}", exception.Message), InfoSeverity.Error, isClosable: true);
        }
    }
}
