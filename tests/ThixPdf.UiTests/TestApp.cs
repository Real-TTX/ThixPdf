using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ThixPdf.Core.Business;
using MatDesktop;
using ThixPdf.Core.Commands;
using ThixPdf.Core.Documents;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;
using ThixPdf.Shell;

[assembly: Avalonia.Headless.AvaloniaTestApplication(typeof(ThixPdf.UiTests.TestAppBuilder))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ThixPdf.UiTests;

/// <summary>The test app rendered headless with Skia: real pixels, no screen.</summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>"ThixTest": the smallest app of the suite – a text document in a text box, one command of its own, a ribbon of two tabs.</summary>
public sealed class TestApp : DocumentApplication
{
    public static AppDefinition TestDefinition { get; } = new(
        "thixtest",
        "ThixTest",
        "#185ABD",
        "Ein Testprogramm.",
        [
            new DocumentType(".tsx", "ThixTest.Document", "Testdokument", DocumentTypeSupport.Planned, IsDefault: true),
            new DocumentType(".tst", "ThixTest.Text", "Testtext"),
        ])
    {
        UntitledBaseName = "Test",
        CloudAppId = MatCloud.Contract.CloudApps.Write,
    };

    public const string ShoutCommand = "test.shout";

    public override AppDefinition Definition => TestDefinition;

    public const string SizeCommand = "test.size";

    public const string MissingCommand = "test.notYet";

    /// <summary>
    /// Start (Dokument: Neu, Speichern, Großschreiben, a command that does not exist yet; Größe: a combo box of a value
    /// command), Später (only missing commands: left out), Ansicht (Menüband).
    /// </summary>
    public override MatRibbonDefinition CreateRibbon(DocumentWindow window) => PdfMode ? Editor.PdfRibbon.Create(window) : new MatRibbonDefinition().Add(
        new MatRibbonTab("home", "Start").Add(
            new MatRibbonGroup("doc", "Dokument").Add(
                RibbonItems.Button(CommonCommandIds.New, MatRibbonSize.Large),
                RibbonItems.Button(CommonCommandIds.Save),
                RibbonItems.Button(ShoutCommand),
                RibbonItems.Button(MissingCommand)),
            new MatRibbonGroup("size", "Größe").Add(
                RibbonItems.ComboBox(SizeCommand, width: 64, isEditable: true))),
        new MatRibbonTab("later", "Später").Add(
            new MatRibbonGroup("later", "Später").Add(RibbonItems.Button(MissingCommand + "2"))),
        new MatRibbonTab("view", "Ansicht").Add(
            new MatRibbonGroup("ribbon", "Menüband").Add(RibbonItems.Toggle(CommonCommandIds.ToggleRibbon))));

    protected override string AssetsAssembly => "ThixPdf.UiTests";

    /// <summary>True while a test runs ThixPdf's own document, editor, commands, ribbon and backstage in this app (PdfEditorTests).</summary>
    public static bool PdfMode { get; set; }

    public override AppDocument CreateDocument(string untitledName) => PdfMode ? new PdfDocument(untitledName) : new TestTextDocument(untitledName);

    public override DocumentEditor CreateEditor(DocumentWindow window, AppDocument document) =>
        PdfMode ? new Editor.PdfEditor(window, (PdfDocument)document) : new TestEditor((TestTextDocument)document);

    public override Control? CreateRibbonContent(DocumentWindow window, MatRibbonCustom item) => PdfMode ? Editor.PdfGalleries.Create(window, item.Id) : null;

    public override IEnumerable<BackstageItem> CreateBackstageItems(DocumentWindow window) => PdfMode ? ThixPdf.App.BackstageItemsOf(window) : [];

    /// <summary>The value of <see cref="SizeCommand"/> (a stand-in for a font size).</summary>
    public string Size { get; set; } = "11";

    public override void AddCommands(DocumentWindow window)
    {
        if (PdfMode)
        {
            Editor.PdfCommands.Add(window);
            return;
        }

        window.Commands.Add(new AppCommand(ShoutCommand, "Großschreiben", () => ((TestTextDocument)window.Document).Set(((TestTextDocument)window.Document).Text.ToUpperInvariant()))
        {
            Icon = "type",
            Keywords = ["großbuchstaben", "versalien"],
            CanExecute = () => ((TestTextDocument)window.Document).Text.Length > 0,
        });
        window.Commands.Add(new AppValueCommand(SizeCommand, "Schriftgrad", AppValueKind.Text, () => Size, value => Size = value ?? Size)
        {
            Icon = "type",
            Options = ["9", "10", "11", "12"],
            Keywords = ["schriftgröße"],
        });
    }

    protected override void FillSampleDocument(AppDocument document)
    {
        if (document is PdfDocument pdf)
        {
            pdf.Load(SamplePdf.Contract());
            return;
        }

        ((TestTextDocument)document).Set("Beispiel");
    }

    // ThixPdf's snapshots in the PDF mode (LanguageTests draws them in English)
    public override string SampleDocumentName => PdfMode ? "Mietvertrag Musterstraße 12" : base.SampleDocumentName;

    public override IReadOnlyList<string> SnapshotScenes => PdfMode ? ThixPdf.App.Scenes : base.SnapshotScenes;

    public override TopLevel ShowSnapshotScene(DocumentWindow window, string name) => PdfMode ? PdfSnapshots.Show(this, window, name) : base.ShowSnapshotScene(window, name);

    public override void EndSnapshotScene(DocumentWindow window, string name, TopLevel shown)
    {
        if (PdfMode)
        {
            PdfSnapshots.End(window, name, shown);
        }
    }
}

/// <summary>Text with an undo stack of whole texts.</summary>
public sealed class TestTextDocument(string untitledName) : AppDocument(untitledName)
{
    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();

    public string Text { get; private set; } = "";

    public override bool CanUndo => _undo.Count > 0;

    public override bool CanRedo => _redo.Count > 0;

    public void Set(string text)
    {
        _undo.Push(Text);
        _redo.Clear();
        Text = text;
        OnContentChanged();
    }

    public override void Undo()
    {
        _redo.Push(Text);
        Text = _undo.Pop();
        OnContentChanged();
    }

    public override void Redo()
    {
        _undo.Push(Text);
        Text = _redo.Pop();
        OnContentChanged();
    }

    protected override bool Read(Stream stream, string fileName, string? password)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);
        Text = reader.ReadToEnd();
        return false;
    }

    protected override void Write(Stream stream, string? password) => stream.Write(Encoding.UTF8.GetBytes(Text));
}

/// <summary>A text box on the document; status: the number of characters.</summary>
public sealed class TestEditor : DocumentEditor
{
    private readonly TestTextDocument _document;
    private bool _updating;

    public TestEditor(TestTextDocument document)
    {
        _document = document;
        Box = new TextBox { Text = document.Text, AcceptsReturn = true };
        Box.TextChanged += (_, _) =>
        {
            if (!_updating && Box.Text != _document.Text)
            {
                _document.Set(Box.Text ?? "");
            }
        };
        _document.Changed += OnChanged;
    }

    public TextBox Box { get; }

    public override Control View => Box;

    public override void FocusDocument() => Box.Focus();

    public override void UpdateStatus(DocumentStatusBar statusBar) => statusBar.SetItem("chars", $"{_document.Text.Length} Zeichen");

    public override void Detach() => _document.Changed -= OnChanged;

    private void OnChanged(object? sender, EventArgs e)
    {
        _updating = true;
        Box.Text = _document.Text;
        _updating = false;
    }
}

/// <summary>The file dialogs answer what the test says (never a real dialog).</summary>
public sealed class FakeFileDialogs : IFileDialogs
{
    public Queue<string?> SaveTargets { get; } = new();

    public Queue<IReadOnlyList<string>> OpenAnswers { get; } = new();

    public int SaveAsked { get; private set; }

    public Task<IReadOnlyList<string>> PickFilesToOpenAsync(Window owner, string startFolder) =>
        Task.FromResult(OpenAnswers.Count > 0 ? OpenAnswers.Dequeue() : (IReadOnlyList<string>)[]);

    public Task<string?> PickSaveTargetAsync(Window owner, string suggestedFileName, string startFolder)
    {
        SaveAsked++;
        return Task.FromResult(SaveTargets.Count > 0 ? SaveTargets.Dequeue() : null);
    }

    public Task<string?> PickFolderAsync(Window owner, string startFolder) => Task.FromResult<string?>(startFolder);
}

/// <summary>
/// Every test: its own data folder, no policies, an in-memory registry and the fake file dialogs; afterwards every window
/// is closed without asking.
/// </summary>
public sealed class TestData : IDisposable
{
    public TestData()
    {
        AppInfo.Initialize(TestApp.TestDefinition, typeof(TestData).Assembly);
        Folder = Path.Combine(Path.GetTempPath(), "thixoffice-desktop-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DocumentsFolder);
        AppPaths.UseDirectoryForTests(Path.Combine(Folder, "data"));
        UserRegistry.UseForTests(new MemoryUserRegistry());
        AccessPolicy.UsePolicyReaderForTests(name => Policies.Contains(name));
        SettingsService.ResetCache();
        RecentDocuments.ResetCache();
        DocumentService.ResetUntitledCountForTests();
        DocumentApplication.FileDialogs = Dialogs;
        Ui.OpenExternalForTests = Opened.Add;
        TokenStore.UseMemoryForTests(true);
        CloudService.ResetForTests();
        MatCloud.Contract.CloudHandoff.Folder = Path.Combine(Folder, "handoff");
    }

    public string Folder { get; }

    public string DocumentsFolder => Path.Combine(Folder, "Dokumente");

    public HashSet<string> Policies { get; } = [];

    public FakeFileDialogs Dialogs { get; } = new();

    public List<string> Opened { get; } = [];

    public static TestApp App => (TestApp)Application.Current!;

    public string File(string name, string content)
    {
        var path = Path.Combine(DocumentsFolder, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    public void Dispose()
    {
        foreach (var window in App.DocumentWindows.ToList())
        {
            window.CloseKeepingRecovery();
        }

        Settle();
        App.Size = "11";
        DocumentApplication.FileDialogs = new SystemFileDialogs();
        Ui.OpenExternalForTests = null;
        CloudService.ResetForTests();
        TokenStore.UseMemoryForTests(false);
        MatCloud.Contract.CloudHandoff.Folder = MatCloud.Contract.CloudHandoff.DefaultFolder();
        AccessPolicy.UsePolicyReaderForTests(null);
        UserRegistry.UseForTests(null);
        SettingsService.ResetCache();
        RecentDocuments.ResetCache();
        AppPaths.UseDirectoryForTests(null);
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Lets the dispatcher, the layout and the render timer run.</summary>
    public static void Settle()
    {
        for (var round = 0; round < 6; round++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Ctrl on Windows and Linux, Cmd on macOS: the command key of the shortcuts.</summary>
    public static RawInputModifiers CommandKey => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
}
