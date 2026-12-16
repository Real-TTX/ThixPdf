using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using MatDesktop;
using ThixPdf.Core.Business;
using ThixPdf.Core.Commands;
using ThixPdf.Core.Documents;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;
using ThixPdf.Dialogs;
using ThixPdf.Shell;

namespace ThixPdf;

/// <summary>
/// The application object every app of the suite derives from (ThixWrite's <c>App</c>): the app names its definition,
/// its document model, its editor, its commands and its ribbon; everything else happens here, the same for every app:
///  - Windows: the published exe is its own setup ("--update [--restart]", "--uninstall [--quiet]", "--quiet [--start]") with
///    the install options of SETUP-08 (InstallerOptions; "--configure [options]" on both systems; a wrong option: exit code 2);
///  - "--self-test &lt;report&gt;" checks the published program, "--snapshot &lt;folder&gt;" draws its windows (AppProgram);
///  - one instance per user and data folder (MatSingleInstance, DESK-05): a second start – a double click on a document –
///    hands its files to the running one, which opens each in a window of its own (or the window that already has it);
///    &lt;APP&gt;_DATA_DIR makes a development run an instance of its own;
///  - a document per window; the last window closed ends the app (Windows and macOS) – unless "Anwendung ins Tray minimieren" is on
///    (TrayBehavior): then the app stays in the notification area / menu bar (macOS: out of the Dock until a window opens again), and a start at
///    sign-in opens no window; a downloaded update is installed when the app ends (never under the user's hands, like ThixNote); after a crash
///    the recovery files come back as unsaved documents;
///  - crashes and hangs are reported (ProblemReports, UiWatchdog) and shown at the next start.
/// </summary>
public abstract class DocumentApplication : Application
{
    private readonly List<DocumentWindow> _windows = [];
    private readonly List<RecoveryInfo> _protectedRecoveries = [];
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private MatSingleInstance? _instance;
    private Tray.AppTray? _tray;
    private Bitmap? _logo;
    private WindowIcon? _icon;
    private bool _isExiting;
    private bool _hasExited;
    private bool _updateStarted;
    private bool _installingUpdate;

    public static DocumentApplication Instance => (DocumentApplication)Current!;

    /// <summary>The system's file dialogs; tests put in their own answers.</summary>
    public static IFileDialogs FileDialogs { get; set; } = new SystemFileDialogs();

    /// <summary>The app: id, name, accent, document types.</summary>
    public abstract AppDefinition Definition { get; }

    /// <summary>
    /// The ribbon of <paramref name="window"/>: a NEW definition per window (its items carry the window's state), made of
    /// items whose ids are command ids (<see cref="RibbonItems"/>). <see cref="RibbonBinding"/> fills in labels,
    /// icons and shortcuts from the commands, runs them, follows their state and leaves out items whose command the window
    /// does not have (yet). Called after <see cref="AddCommands"/>.
    /// </summary>
    public virtual MatRibbonDefinition CreateRibbon(DocumentWindow window) => new();

    /// <summary>The control of a <see cref="MatRibbonCustom"/> place of the app's ribbon (a picker the ribbon does not know), or null.</summary>
    public virtual Control? CreateRibbonContent(DocumentWindow window, MatRibbonCustom item) => null;

    /// <summary>The assembly with the app's Assets (logo-256.png, &lt;id&gt;.ico): the app itself.</summary>
    protected virtual string AssetsAssembly => Definition.Name;

    /// <summary>The logo (title bar, about page, setup): avares://&lt;App&gt;/Assets/logo-256.png.</summary>
    public Bitmap Logo => _logo ??= new Bitmap(AssetLoader.Open(new Uri($"avares://{AssetsAssembly}/Assets/logo-256.png")));

    /// <summary>The icon of every window (task bar, Alt+Tab): avares://&lt;App&gt;/Assets/&lt;id&gt;.ico.</summary>
    public WindowIcon AppIcon => _icon ??= new WindowIcon(AssetLoader.Open(new Uri($"avares://{AssetsAssembly}/Assets/{Definition.Id}.ico")));

    /// <summary>The document windows that are open, in the order they were opened.</summary>
    public IReadOnlyList<DocumentWindow> DocumentWindows => _windows;

    /// <summary>The self test closes its windows and ends by itself: the last window closed must not end the app then.</summary>
    internal bool KeepsRunningWithoutWindows { get; set; }

    /// <summary>
    /// True while the app runs in the background with its icon in the notification area / menu bar ("Anwendung ins Tray minimieren"): started
    /// at sign-in it opens no window, and closing its last window does not end it (Beenden in the tray does).
    /// </summary>
    public bool RunsInBackground => TrayBehavior.MinimizeToTray;

    /// <summary>The tray (null until "Anwendung ins Tray minimieren" was on once in this run; hidden while it is off).</summary>
    internal Tray.AppTray? AppTray => _tray;

    /// <summary>
    /// Raised when the last document window closed and the app should end ("Anwendung ins Tray minimieren" is off); the running app ends then.
    /// Tests listen here instead of ending the test host.
    /// </summary>
    public event EventHandler? ExitRequested;

    /// <summary>Runs <paramref name="action"/> in the window in front (a new one when there is none): Einstellungen and PDF öffnen of the tray.</summary>
    public void ShowInWindow(Action<DocumentWindow> action)
    {
        var window = _windows.LastOrDefault() ?? NewDocumentWindow();
        window.BringToFront();
        action(window);
    }

    /// <summary>
    /// Makes the tray the first time "Anwendung ins Tray minimieren" wants it (<see cref="TrayBehavior.ApplyTrayIcon"/> shows and hides it):
    /// only in the running app – not in the setup, the self test, the snapshots or the tests.
    /// </summary>
    internal void EnsureTray()
    {
        if (_tray is null && _desktop is not null && !_isExiting)
        {
            _tray = new Tray.AppTray(this);
        }
    }

    /// <summary>The program file; shortcuts and file types point to it.</summary>
    public string ExecutablePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, Definition.Name);

    /// <summary>A new, empty document of the app named <paramref name="untitledName"/>.</summary>
    public abstract AppDocument CreateDocument(string untitledName);

    /// <summary>The editor of <paramref name="document"/> in <paramref name="window"/>.</summary>
    public abstract DocumentEditor CreateEditor(DocumentWindow window, AppDocument document);

    /// <summary>
    /// The document the snapshots show: made by the app, filled with its sample content (<see cref="FillSampleDocument"/>),
    /// as if it were saved at <paramref name="path"/> (no file is written).
    /// </summary>
    public AppDocument CreateSampleDocument(string path)
    {
        var document = CreateDocument(DocumentService.NextUntitledName());
        FillSampleDocument(document);
        document.MarkSaved(path, Definition.SaveType);
        return document;
    }

    /// <summary>
    /// A workspace app's snapshots: its document (the workspace) filled with the sample data (<see cref="FillSampleDocument"/>; a workspace app
    /// keeps the sample in its store in the temporary data folder of the snapshot).
    /// </summary>
    public AppDocument CreateWorkspaceSample()
    {
        var document = CreateDocument(DocumentService.NextUntitledName());
        FillSampleDocument(document);
        return document;
    }

    /// <summary>After the snapshots of a workspace app: the app lets go of its sample (closes its store).</summary>
    public virtual void EndWorkspaceSample(DocumentWindow window)
    {
    }

    /// <summary>The file name (without extension) the sample document is shown under in the snapshots.</summary>
    public virtual string SampleDocumentName => "Projektbericht";

    /// <summary>
    /// After a snapshot scene changed the sample and took the change back: the document counts as saved again (the next pictures show
    /// no unsaved dot).
    /// </summary>
    protected static void MarkSampleUnchanged(AppDocument document)
    {
        if (document.FilePath is { } path && document.FileType is { } type)
        {
            document.MarkSaved(path, type);
        }
    }

    /// <summary>Puts the app's sample content into a new document (snapshots, tests).</summary>
    protected virtual void FillSampleDocument(AppDocument document)
    {
    }

    /// <summary>The app adds its own commands to a new window (the shell's are there already).</summary>
    public virtual void AddCommands(DocumentWindow window)
    {
    }

    /// <summary>The app's own backstage pages of <paramref name="window"/> (Drucken/Exportieren), shown after "Speichern unter".</summary>
    public virtual IEnumerable<BackstageItem> CreateBackstageItems(DocumentWindow window) => [];

    /// <summary>
    /// The app's own checks of the published program (<c>--self-test</c>): its document model, its formats, its editor in a
    /// real window. Each returns a note for the report or throws.
    /// </summary>
    public virtual IEnumerable<(string Name, Func<Task<string>> Check)> SelfTestChecks() => [];

    /// <summary>
    /// The app's own pictures of <c>--snapshot</c> ("main-find" …), drawn after the main window with the sample document:
    /// <see cref="ShowSnapshotScene"/> prepares one and returns the top level to draw, <see cref="EndSnapshotScene"/> undoes it.
    /// </summary>
    public virtual IReadOnlyList<string> SnapshotScenes => [];

    /// <summary>Prepares the snapshot scene <paramref name="name"/> in <paramref name="window"/>; returns what to draw (the window or a dialog).</summary>
    public virtual TopLevel ShowSnapshotScene(DocumentWindow window, string name) => window;

    /// <summary>Undoes the snapshot scene <paramref name="name"/> (closes a dialog, the find bar, the backstage).</summary>
    public virtual void EndSnapshotScene(DocumentWindow window, string name, TopLevel shown)
    {
    }

    public override void Initialize()
    {
        if (!AppInfo.IsInitialized)
        {
            AppInfo.Initialize(Definition, GetType().Assembly);
        }

        // German or English (the system, or the setting Sprache): MatDesktop's texts, the windows and the core libraries follow this one choice.
        ApplyLanguage(LanguageForTests ?? SettingsService.Get().Language);
        MatTheme.Install(this, new MatThemeOptions(Definition.Accent) { Icon = AppIcon });
        // the menu of the program on macOS: Info and Einstellungen of the backstage of the window in front (a new window when there is none)
        MatAppMenu.Install(this, Definition.Name,
            about: () => ShowInWindow(window => window.ShowBackstage(DocumentWindow.AboutPageId)),
            settings: () => ShowInWindow(window => window.ShowSettings(Pages.SettingsPage.GeneralTab)));
        Styles.Add(RibbonLabelRoom());
    }

    /// <summary>
    /// Room below the label of a large ribbon button (two lines of 15 px in MatDesktop 0.3.1): the descenders of "Einfügen", "Signatur" or a second
    /// line ("Nachverfolgung") were cut at the label's bounds. A style from outside the MatDesktop copy (a wish for MatDesign is in docs/PLAN.md).
    /// </summary>
    internal static Avalonia.Styling.Style RibbonLabelRoom() => new(selector => Avalonia.Styling.Selectors.PropertyEquals(Avalonia.Styling.Selectors.OfType<Avalonia.Controls.TextBlock>(Avalonia.Styling.Selectors.Descendant(Avalonia.Styling.Selectors.OfType<MatRibbon>(selector))), Avalonia.Controls.TextBlock.MaxLinesProperty, 2))
    {
        Setters = { new Avalonia.Styling.Setter(Avalonia.Controls.TextBlock.PaddingProperty, new Avalonia.Thickness(0, 0, 0, 4)) },
    };

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        _desktop = desktop;
        var args = desktop.Args ?? [];

        var selfTest = Array.IndexOf(args, SelfTest.Argument);
        if (selfTest >= 0)
        {
            var report = selfTest + 1 < args.Length ? args[selfTest + 1] : Path.Combine(AppPaths.DataDirectory, "self-test.txt");
            Dispatcher.UIThread.Post(async () => EndProcess(await SelfTest.RunAsync(this, report)));
            return;
        }

        if (RunSetupIfRequested(args))
        {
            return;
        }

        var files = DocumentFilesIn(args);
        if (!TakeSingleInstance(files))
        {
            EndProcess(0);
            return;
        }

        Start(files);
    }

    // ===== Documents and windows =====

    /// <summary>
    /// "Neu": a new, empty document in a window of its own. A workspace app (<see cref="AppDefinition.IsWorkspace"/>) has ONE window: it
    /// comes to the front (made when there is none yet).
    /// </summary>
    public DocumentWindow NewDocumentWindow()
    {
        if (Definition.IsWorkspace && _windows.FirstOrDefault() is { } main)
        {
            main.BringToFront();
            return main;
        }

        return ShowWindow(CreateDocument(DocumentService.NextUntitledName()));
    }

    /// <summary>The one window of a workspace app (null while it is not shown), or the first document window.</summary>
    public DocumentWindow? MainWindow => _windows.FirstOrDefault();

    /// <summary>
    /// A workspace app gets the files handed to it (a double click on a .vcf, "Öffnen mit", a second start): it imports them into its own data.
    /// The default does nothing. Never called for a document app (it opens its files).
    /// </summary>
    public virtual Task ImportFilesAsync(DocumentWindow window, IReadOnlyList<string> files) => Task.CompletedTask;

    /// <summary>The app's own tiles of Datei › Neu after the empty document (ThixPdf: Aus Bildern, Zusammenführen).</summary>
    public virtual IEnumerable<NewTile> NewTiles(DocumentWindow window) => [];

    /// <summary>
    /// The app's own tabs of Einstellungen, shown after "Allgemein" (ThixMail: Lesen, Verfassen, Signaturen, Benachrichtigungen). Made anew with the
    /// page; each control saves at once through the business layer like the shared tabs.
    /// </summary>
    public virtual IEnumerable<Pages.SettingsTab> CreateSettingsTabs(DocumentWindow window) => [];

    /// <summary>
    /// "Abmelden" in Einstellungen › Cloud (also while the cloud has ended the sign-in): asks, then signs out. True when it signed out. A workspace app
    /// with data of the account overrides it (ThixContacts asks whether a copy of the account's contacts stays on this computer).
    /// </summary>
    public virtual async Task<bool> SignOutAsync(Window owner)
    {
        if (!await QuestionDialog.ConfirmAsync(owner, T("Von der MatCloud abmelden?", "Sign out of MatCloud?"),
                T("Dieser Computer wird aus Ihrem Konto der MatCloud entfernt. Dokumente in MatDrive öffnen und speichern Sie erst nach einer neuen Anmeldung wieder; " +
                "die Arbeitskopien auf diesem Computer bleiben erhalten.",
                "This computer will be removed from your MatCloud account. You can open and save documents in MatDrive again after you sign in again; " +
                "the working copies on this computer are kept."),
                T("Abmelden", "Sign out"), isDestructive: true))
        {
            return false;
        }

        await CloudService.DisconnectAsync();
        return true;
    }

    /// <summary>Shows <paramref name="document"/> in a new window.</summary>
    public DocumentWindow ShowWindow(AppDocument document)
    {
        var window = new DocumentWindow(this, document);
        _windows.Add(window);
        window.Closed += (_, _) => OnWindowClosed(window);
        if (_desktop is not null && _desktop.MainWindow is null)
        {
            _desktop.MainWindow = window;
        }

        TrayBehavior.ApplyDock(windowShown: true);
        window.Show();
        window.Activate();
        return window;
    }

    /// <summary>
    /// Opens files: a document that is open already comes to the front; otherwise it goes into <paramref name="into"/> when
    /// that window holds an untouched new document (like Word's "Dokument1"), else into a window of its own. Problems are
    /// shown, one message per file.
    /// </summary>
    public async Task OpenFilesAsync(IReadOnlyList<string> paths, DocumentWindow? into = null)
    {
        foreach (var path in paths)
        {
            await OpenFileAsync(path, into);
            into = null;
        }
    }

    /// <summary>Opens one file (see <see cref="OpenFilesAsync"/>); returns its window, or null when it could not be opened.</summary>
    public async Task<DocumentWindow?> OpenFileAsync(string path, DocumentWindow? into = null)
    {
        var open = WindowOf(path);
        if (open is not null)
        {
            open.BringToFront();
            return open;
        }

        return await OpenProtectedAsync(password => Task.FromResult(DocumentService.Open(path, CreateDocument, password)), into);
    }

    /// <summary>
    /// Opens a file of MatDrive (downloaded into its working copy): a window that has it already comes to the front; otherwise like
    /// <see cref="OpenFileAsync"/>. Null when it could not be opened (the reason was shown).
    /// </summary>
    public async Task<DocumentWindow?> OpenFromDriveAsync(long itemId, DocumentWindow? into = null)
    {
        if (WindowOfDriveItem(itemId) is { } open)
        {
            open.BringToFront();
            return open;
        }

        return await OpenProtectedAsync(password => DriveService.OpenAsync(itemId, CreateDocument, password: password), into);
    }

    /// <summary>
    /// Opens an entry of "Zuletzt verwendet": a file of this computer, or a MatDrive document – from the Drive, or from its working
    /// copy when the cloud cannot be reached.
    /// </summary>
    public async Task<DocumentWindow?> OpenRecentAsync(RecentDocument entry, DocumentWindow? into = null)
    {
        if (entry.Drive is not { } drive)
        {
            return await OpenFileAsync(entry.Path, into);
        }

        if ((WindowOfDriveItem(drive.ItemId) ?? WindowOf(entry.Path)) is { } open)
        {
            open.BringToFront();
            return open;
        }

        return await OpenProtectedAsync(password => DriveService.OpenRecentAsync(entry, CreateDocument, password: password), into);
    }

    /// <summary>
    /// Runs an open; a file protected with a password asks for it (<see cref="DocumentPasswordDialog"/>: a wrong password is said at
    /// the field, the open is tried again with each password typed; Abbrechen opens nothing and says nothing). Other refusals are shown.
    /// </summary>
    private async Task<DocumentWindow?> OpenProtectedAsync(Func<string?, Task<AppDocument>> open, DocumentWindow? into)
    {
        try
        {
            return Place(await open(null), into);
        }
        catch (PasswordRequiredException required)
        {
            AppDocument? opened = null;
            var dialog = DocumentPasswordDialog.ForOpening(required.FileName, async password => opened = await open(password));
            if (await dialog.ShowAsync(into ?? _windows.LastOrDefault()) && opened is not null)
            {
                return Place(opened, into);
            }

            if (dialog.Failure is { } failure)
            {
                await ShowOpenProblemAsync(into, failure);
            }

            return null;
        }
        catch (BusinessException exception)
        {
            await ShowOpenProblemAsync(into, exception);
            return null;
        }
    }

    /// <summary>The window that has this MatDrive item open, or null.</summary>
    public DocumentWindow? WindowOfDriveItem(long itemId) =>
        _windows.FirstOrDefault(window => window.Document.Drive is { } drive && drive.ItemId == itemId && CloudService.IsSignedInTo(drive.ServerUrl, drive.UserName));

    /// <summary>An opened document goes into <paramref name="into"/> when that window holds an untouched new document, else into a window of its own.</summary>
    private DocumentWindow Place(AppDocument document, DocumentWindow? into)
    {
        var target = into ?? _windows.LastOrDefault(window => window.IsActive) ?? _windows.LastOrDefault();
        if (target is not null && target.Document.IsPristine)
        {
            target.ReplaceDocument(document);
            target.BringToFront();
            return target;
        }

        return ShowWindow(document);
    }

    private async Task ShowOpenProblemAsync(DocumentWindow? into, BusinessException exception)
    {
        var owner = into ?? _windows.LastOrDefault();
        if (owner is not null)
        {
            await QuestionDialog.ShowMessageAsync(owner, T("Öffnen nicht möglich", "Could not open"), exception.Message);
        }
        else
        {
            MatNotification.Show(T("Öffnen nicht möglich", "Could not open"), exception.Message, isWarning: true);
        }
    }

    /// <summary>The window that has this file open, or null.</summary>
    public DocumentWindow? WindowOf(string path)
    {
        var fullPath = Path.GetFullPath(path);
        return _windows.FirstOrDefault(window => window.Document.FilePath is { } open &&
                                                 string.Equals(open, fullPath, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A second start (or Finder) handed over files: open them, or bring a window to the front when there are none.</summary>
    public void HandleActivation(IReadOnlyList<string> files)
    {
        if (_isExiting)
        {
            return;
        }

        if (Definition.IsWorkspace)
        {
            var main = NewDocumentWindow();
            if (files.Count > 0)
            {
                _ = ImportFilesAsync(main, files);
            }

            return;
        }

        if (files.Count > 0)
        {
            _ = OpenFilesAsync(files);
            return;
        }

        if (_windows.LastOrDefault() is { } window)
        {
            window.BringToFront();
        }
        else
        {
            NewDocumentWindow();
        }
    }

    /// <summary>The setting "Erscheinungsbild": Wie das System, Hell, Dunkel (DESK-02).</summary>
    public static void ApplyTheme(ThemeChoice theme) => MatTheme.SetAppearance(theme switch
    {
        ThemeChoice.Light => MatAppearance.Light,
        ThemeChoice.Dark => MatAppearance.Dark,
        _ => MatAppearance.System,
    });

    /// <summary>
    /// Ends the app once its last window has closed: a downloaded update is installed when automatic updates are on – the
    /// app is closed anyway, nobody is interrupted.
    /// </summary>
    public void ExitApplication()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        if (_desktop is null)
        {
            OnExit();
            return;
        }

        _desktop.Shutdown(0); // raises Exit: OnExit
        OnExit();
    }

    /// <summary>
    /// The app ends – after its last window on Windows, by ⌘Q on macOS or by <see cref="ExitApplication"/>: a downloaded
    /// update is installed when automatic updates are on (unless "Jetzt installieren" started it already).
    /// </summary>
    private void OnExit()
    {
        if (_hasExited)
        {
            return;
        }

        _hasExited = true;
        _tray?.Dispose();
        _tray = null;
        LibrarySyncService.Stop();
        _isExiting = true;
        UiWatchdog.Stop();
        var update = UpdateService.Downloaded;
        if (!_updateStarted && update is not null && SettingsService.Get().InstallUpdatesAutomatically && UpdateService.CanUpdate)
        {
            try
            {
                // Off the UI thread: its continuations must not wait for the thread that waits here.
                Task.Run(() => UpdateService.StartInstallerAsync(update, restart: false)).GetAwaiter().GetResult();
            }
            catch (Exception exception) when (exception is IOException or BusinessException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Log.Warning($"The waiting update could not be started: {exception.Message}");
            }
        }

        _instance?.Dispose();
        Log.Info($"{Definition.Name} ended");
    }

    /// <summary>
    /// "Jetzt installieren": every window is closed (each asks about its changes), then the update starts and opens the app again with
    /// the documents that were open (local files; a new one when there were none). Closing the last window does not end the app meanwhile
    /// (on Windows it did, and the update then ran without a restart, or not at all). Abbrechen at a document keeps the app; the documents
    /// closed before it open again.
    /// </summary>
    public async Task<bool> InstallUpdateNowAsync(DownloadedUpdate update)
    {
        var reopen = new List<string>();
        _installingUpdate = true;
        try
        {
            foreach (var window in _windows.ToList())
            {
                window.Close();
                await Task.Delay(50);
                while (window.IsVisible && window.OwnedWindows.Count > 0)
                {
                    await Task.Delay(100);
                }

                if (_windows.Contains(window))
                {
                    _installingUpdate = false;
                    await OpenFilesAsync(reopen);
                    return false; // the user kept a document open (Abbrechen)
                }

                if (window.Document is { IsInDrive: false, FilePath: { } path })
                {
                    reopen.Add(path); // saved while closing, too
                }
            }

            // Before the installer starts: on Windows it signals this instance to end at once, and OnExit must not start it again.
            _updateStarted = true;
            await UpdateService.StartInstallerAsync(update, restart: true, reopen);
        }
        catch (Exception exception) when (exception is IOException or BusinessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warning($"The update could not be started: {exception.Message}");
            _updateStarted = false;
            _installingUpdate = false;
            await OpenFilesAtStartAsync(reopen);
            if (_windows.LastOrDefault() is { } owner)
            {
                await QuestionDialog.ShowMessageAsync(owner, T("Update nicht möglich", "Could not update"), exception.Message);
            }

            return false;
        }

        _isExiting = false;
        ExitApplication();
        return true;
    }

    /// <summary>The language the tests pin (GermanTexts): <see cref="Initialize"/> takes it before the setting, so an English runner of CI keeps the tests German.</summary>
    internal static string? LanguageForTests { get; set; }

    /// <summary>Applies the setting Sprache (<c>de</c>, <c>en</c>, null = the system) to the whole process and returns the language in force.</summary>
    public static string ApplyLanguage(string? setting) => MatLanguage.Apply(setting);

    /// <summary>
    /// "Jetzt neu starten" of the setting Sprache: every window is closed (each asks about its changes; Abbrechen keeps the app, and the documents closed
    /// before open again), then a new process starts with the documents that were open (local files) and waits until this one has ended.
    /// A development build started through <c>dotnet</c> cannot start itself: then the documents open again and nothing else happens.
    /// </summary>
    public async Task RestartAsync()
    {
        var reopen = new List<string>();
        _installingUpdate = true; // closing the last window must not end the app before the new process starts
        foreach (var window in _windows.ToList())
        {
            window.Close();
            await Task.Delay(50);
            while (window.IsVisible && window.OwnedWindows.Count > 0)
            {
                await Task.Delay(100);
            }

            if (_windows.Contains(window))
            {
                _installingUpdate = false;
                await OpenFilesAsync(reopen);
                return; // the user kept a document open (Abbrechen)
            }

            if (window.Document is { IsInDrive: false, FilePath: { } path })
            {
                reopen.Add(path);
            }
        }

        _installingUpdate = false;
        if (MatRestart.Start(reopen))
        {
            Log.Info($"{Definition.Name} restarts for the language");
            _isExiting = false;
            ExitApplication();
            return;
        }

        await OpenFilesAtStartAsync(reopen);
    }

    // ===== Start =====

    /// <summary>
    /// Ends the process through the main loop. Shutting down straight from OnFrameworkInitializationCompleted (update, quiet
    /// uninstall, second instance) throws "Dispatcher shut down" because the loop has not started yet.
    /// </summary>
    private void EndProcess(int exitCode) => Dispatcher.UIThread.Post(() => _desktop?.Shutdown(exitCode));

    private void Start(IReadOnlyList<string> files)
    {
        // The app decides when it ends (OnWindowClosed: after the last window unless it minimizes into the tray, else by Beenden / ⌘Q);
        // either way OnExit runs.
        if (_desktop is not null)
        {
            _desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _desktop.Exit += (_, _) => OnExit();
        }

        ExitRequested += (_, _) => ExitApplication();

        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
        UiWatchdog.Start();
        Log.Info($"{Definition.Name} {AppInfo.Version} starting on {UpdateService.PlatformKey}");
        if (Definition.ShowsNotifications && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 10240))
        {
            ThixPdf.Core.Platform.Windows.WindowsToasts.UseAppUserModelId(Definition.AppUserModelId);
        }

        // After "Jetzt installieren": the documents that were open (the marker lives in the update folder, which goes next).
        var reopen = UpdateService.TakeReopenAfterUpdate();
        UpdateService.RemoveOldPackages();

        ApplyTheme(SettingsService.Get().Theme);
        SettingsService.Changed += (_, settings) => Ui.Post(() => ApplyTheme(settings.Theme));

        // "Anwendung ins Tray minimieren": the icon only while it is on (Einstellungen › Allgemein changes it at once)
        TrayBehavior.ApplyTrayIcon();
        SettingsService.Changed += (_, _) => Ui.Post(TrayBehavior.ApplyTrayIcon);

        if (Definition.IsWorkspace)
        {
            // one main window over the app's own data; files the system handed over are imported into it
            var main = NewDocumentWindow();
            if (files.Count > 0)
            {
                Dispatcher.UIThread.Post(() => _ = ImportFilesAsync(main, files), DispatcherPriority.Background);
            }
        }
        else
        {
            // started at sign-in (autostart) while it minimizes into the tray: no window, ThixPdf waits in the notification area / menu bar;
            // without the tray such a start would leave nothing to see: then a window shows
            var startsHidden = _desktop?.Args?.Contains(AutostartService.StartupArgument) == true && TrayBehavior.MinimizeToTray;
            var recovered = RecoverDocuments();
            var documents = files.Concat(reopen).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (documents.Count > 0)
            {
                _ = OpenFilesAtStartAsync(documents);
            }
            else if (recovered == 0 && !startsHidden)
            {
                NewDocumentWindow();
            }

            if (_protectedRecoveries.Count > 0)
            {
                Dispatcher.UIThread.Post(() => _ = RecoverProtectedDocumentsAsync(), DispatcherPriority.Background);
            }
        }

        // Crashed or hung last time: say so, with the report.
        Dispatcher.UIThread.Post(() => ProblemReportDialog.ShowUnseen(), DispatcherPriority.Background);

        // macOS: Finder hands opened documents over as an activation; opening the app again shows a window.
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
        {
            activatable.Activated += (_, activation) =>
            {
                if (activation is FileActivatedEventArgs opened)
                {
                    var paths = opened.Files.Select(file => file.TryGetLocalPath()).OfType<string>().ToList();
                    Ui.Post(() => HandleActivation(paths));
                }
                else if (activation.Kind == ActivationKind.Reopen)
                {
                    Ui.Post(() => HandleActivation([]));
                }
            };
        }

        UpdateCoordinator.Start();
        _ = Task.Run(ConnectCloudAtStartAsync);
        LibrarySyncService.Start(); // signatures and stamps through the general sync (waits while not signed in)
    }

    /// <summary>
    /// MatCloud at the start, in the background and silent: the sign-in MatLauncher left is redeemed (when the app is not signed in),
    /// then the account is asked once (the state: online, offline, signed out by the cloud, switched off).
    /// </summary>
    private static async Task ConnectCloudAtStartAsync()
    {
        if (!AppInfo.Definition.HasCloud)
        {
            return;
        }

        try
        {
            await CloudService.ConnectFromLauncherAsync();
            await CloudService.RefreshAccountAsync();
        }
        catch (BusinessException exception)
        {
            Log.Warning($"MatCloud at the start: {exception.Message}");
        }
    }

    /// <summary>The files handed over at the start; when none of them opened (refused, a password not given) an empty document shows.</summary>
    private async Task OpenFilesAtStartAsync(IReadOnlyList<string> files)
    {
        await OpenFilesAsync(files);
        if (_windows.Count == 0 && !_isExiting)
        {
            NewDocumentWindow();
        }
    }

    /// <summary>
    /// What a crash left behind comes back as unsaved documents, each in its window; returns how many. The recovery file of a document
    /// protected with a password waits for <see cref="RecoverProtectedDocumentsAsync"/> (it is never discarded for that).
    /// </summary>
    internal int RecoverDocuments()
    {
        var count = 0;
        _protectedRecoveries.Clear();
        foreach (var info in DocumentService.RecoveredDocuments())
        {
            try
            {
                ShowWindow(DocumentService.Recover(info, CreateDocument));
                count++;
            }
            catch (PasswordRequiredException)
            {
                _protectedRecoveries.Add(info);
            }
            catch (Exception exception) when (exception is BusinessException or IOException or InvalidDataException or FormatException)
            {
                Log.Warning($"A recovery file could not be opened: {exception.Message}");
                DocumentService.DiscardRecovery(info);
            }
        }

        return count;
    }

    /// <summary>The recovery files that wait for their document's password (tests).</summary>
    internal IReadOnlyList<RecoveryInfo> ProtectedRecoveries => _protectedRecoveries;

    /// <summary>
    /// Asks for the password of each protected recovery file (<see cref="DocumentPasswordDialog.ForRecovery"/>): the document comes back
    /// with its password; Abbrechen keeps the file for the next start; "Verwerfen" deletes it. Returns how many came back.
    /// </summary>
    internal async Task<int> RecoverProtectedDocumentsAsync()
    {
        var count = 0;
        foreach (var info in _protectedRecoveries.ToList())
        {
            _protectedRecoveries.Remove(info);
            AppDocument? recovered = null;
            var dialog = DocumentPasswordDialog.ForRecovery(info.Title, password =>
            {
                recovered = DocumentService.Recover(info, CreateDocument, password);
                return Task.CompletedTask;
            });
            if (await dialog.ShowAsync(_windows.LastOrDefault()) && recovered is not null)
            {
                Place(recovered, null);
                count++;
            }
            else if (dialog.IsDiscarded)
            {
                DocumentService.DiscardRecovery(info);
            }
            else if (dialog.Failure is { } failure)
            {
                Log.Warning($"A recovery file could not be opened: {failure.Message}");
                DocumentService.DiscardRecovery(info);
            }
        }

        if (_windows.Count == 0 && !_isExiting && !Definition.IsWorkspace)
        {
            NewDocumentWindow();
        }

        return count;
    }

    private void OnWindowClosed(DocumentWindow window)
    {
        _windows.Remove(window);
        if (_desktop is not null && ReferenceEquals(_desktop.MainWindow, window))
        {
            _desktop.MainWindow = _windows.FirstOrDefault();
        }

        if (_windows.Count > 0 || KeepsRunningWithoutWindows || _installingUpdate)
        {
            return;
        }

        // "Anwendung ins Tray minimieren" off: the app ends with its last window (Windows and macOS); on, it stays in the tray / menu bar and
        // leaves the Dock (macOS)
        if (!TrayBehavior.MinimizeToTray)
        {
            ExitRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        TrayBehavior.ApplyDock(windowShown: false);
    }

    /// <summary>
    /// The command line of SETUP-05 with the install options of SETUP-08 (InstallerOptions; a wrong option or value: the message
    /// on stderr and in the log, exit code 2, nothing installed). Both systems: "--configure [options]" applies the options to the
    /// installed app and ends (macOS: MatLauncher calls it after it copied the bundle). Windows: the published exe is its own
    /// setup (InstallService):
    ///  - "--uninstall" (from "Installierte Apps"): the uninstall assistant, or silently with "--quiet";
    ///  - "--update [options]" (the update, MatLauncher): installs itself silently, an installed app keeps its choices; with
    ///    "--restart" it starts the app again;
    ///  - "--quiet [options] [--start]" (MatLauncher, ThixInstall, an administrator): installs itself without a window, options
    ///    not given take the default of installer.json; "--start" starts the app afterwards;
    ///  - started anywhere else than the program folder without a document: the setup assistant.
    /// A development build (not single-file) runs as the application otherwise.
    /// </summary>
    private bool RunSetupIfRequested(string[] args)
    {
        SetupRequest request;
        try
        {
            request = InstallerOptions.Parse(args);
        }
        catch (BusinessException exception)
        {
            Log.Warning($"Setup arguments refused: {exception.Message}");
            Console.Error.WriteLine(exception.Message);
            EndProcess(2);
            return true;
        }

        if (request.Action == SetupAction.Configure)
        {
            var executable = OperatingSystem.IsWindows() && File.Exists(InstallService.InstalledExecutable) ? InstallService.InstalledExecutable : ExecutablePath;
            InstallerOptions.Apply(request.Choices, executable, Log.Info);
            EndProcess(0);
            return true;
        }

        return OperatingSystem.IsWindows() && RunWindowsSetup(request, args);
    }

    [SupportedOSPlatform("windows")]
    private bool RunWindowsSetup(SetupRequest request, string[] args)
    {
        if (request.Action == SetupAction.Uninstall)
        {
            if (request.Quiet)
            {
                if (InstallService.Uninstall(deleteUserData: false, Log.Info))
                {
                    InstallService.ScheduleProgramFolderRemoval();
                }

                EndProcess(0);
                return true;
            }

            AppSetup.Run(this, isUninstall: true, removeProgramFolder =>
            {
                if (removeProgramFolder)
                {
                    InstallService.ScheduleProgramFolderRemoval();
                }

                EndProcess(0);
            });
            return true;
        }

        if (request.Action is SetupAction.Install or SetupAction.Update)
        {
            var exitCode = 0;
            try
            {
                InstallService.Install(ExecutablePath, request.Choices, Log.Info);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
                                                  or System.Runtime.InteropServices.COMException or System.Security.SecurityException)
            {
                Log.Error(request.Action == SetupAction.Update ? "Update failed" : "Silent installation failed", exception);
                Console.Error.WriteLine(exception.Message);
                exitCode = 1;
            }

            if (request.Start && File.Exists(InstallService.InstalledExecutable))
            {
                InstallService.StartInstalled();
            }

            EndProcess(exitCode);
            return true;
        }

        if (AppProgram.IsSingleFile && !InstallService.IsInstalledExecutable(ExecutablePath) && DocumentFilesIn(args).Count == 0)
        {
            AppSetup.Run(this, isUninstall: false, _ => EndProcess(0));
            return true;
        }

        return false;
    }

    /// <summary>The documents named on the command line (a double click, "Öffnen mit"), as full paths of existing files.</summary>
    internal static IReadOnlyList<string> DocumentFilesIn(IEnumerable<string> args) =>
        args.Where(argument => !argument.StartsWith("--", StringComparison.Ordinal))
            .Select(argument =>
            {
                if (IsOwnLink(argument))
                {
                    return argument; // a click on a notification: "thixmail:message?id=…", handed to the app as it is
                }

                try
                {
                    return Path.GetFullPath(argument);
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    return null;
                }
            })
            .OfType<string>()
            .Where(argument => IsOwnLink(argument) || File.Exists(argument))
            .ToList();

    /// <summary>A link of the app's own URL scheme (only apps with notifications have one: ThixMail's toasts start "thixmail:…").</summary>
    internal static bool IsOwnLink(string argument) =>
        AppInfo.IsInitialized && AppInfo.Definition.ShowsNotifications && argument.StartsWith(AppInfo.Definition.UrlScheme + ":", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The instance of an app: per user, and per <paramref name="scope"/> (the data folder of a development or test run).
    /// A scoped name uses the capitals of the app ("TW"): on macOS the pipe is a socket in the temporary folder whose path
    /// may have 103 characters – "ThixWrite" with a scope and a user name was one too many.
    /// </summary>
    internal static MatSingleInstance InstanceOf(AppDefinition definition, string? scope)
    {
        if (string.IsNullOrEmpty(scope))
        {
            return new MatSingleInstance(definition.Name);
        }

        return new MatSingleInstance(string.Concat(definition.Name.Where(char.IsUpper)), scope);
    }

    /// <summary>
    /// One instance per user and data folder (a named mutex and a pipe; on macOS a lock file and a socket): a second start
    /// hands its files to the first one and ends. On Windows the setup may also ask the running instance to end.
    /// </summary>
    private bool TakeSingleInstance(IReadOnlyList<string> files)
    {
        _instance = InstanceOf(Definition, AppPaths.HasOverride ? AppPaths.DataDirectory : null);
        if (!ClaimInstance(_instance, files))
        {
            Log.Info($"{Definition.Name} runs already: the files were handed to it");
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            ListenForExitSignal();
        }

        return true;
    }

    /// <summary>
    /// Claims <paramref name="instance"/> with the documents of this start's command line: true = the first start (from now on
    /// the documents of every later start open here, <see cref="HandleActivation"/>); false = an instance runs already and got
    /// <paramref name="files"/>.
    /// </summary>
    internal bool ClaimInstance(MatSingleInstance instance, IReadOnlyList<string> files)
    {
        instance.SecondStart += (_, args) => Ui.Post(() => HandleActivation(DocumentFilesIn(args)));
        return instance.TryClaim([.. files]);
    }

    /// <summary>The setup asks a running instance to end (update, uninstall): unsaved changes go into recovery files, then it ends.</summary>
    [SupportedOSPlatform("windows")]
    private void ListenForExitSignal()
    {
        if (AppPaths.HasOverride)
        {
            return; // a development run with its own data folder is none of the setup's business
        }

        var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstallService.ExitSignalName);
        var listener = new Thread(() =>
        {
            exitSignal.WaitOne();
            Ui.Post(() =>
            {
                Log.Info("Setup asked the app to end");
                foreach (var window in _windows.ToList())
                {
                    window.CloseKeepingRecovery();
                }

                ExitApplication();
            });
        })
        {
            IsBackground = true,
            Name = "Exit signal listener",
        };
        listener.Start();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled error", e.Exception);
        e.Handled = true;
        var text = e.Exception is BusinessException ? e.Exception.Message : F("{0} – Details im Protokoll ({1}).", "{0} – details in the log ({1}).", e.Exception.Message, AppPaths.LogDirectory);
        MatNotification.Show(e.Exception is BusinessException ? Definition.Name : T("Unerwarteter Fehler", "Unexpected error"), text, isWarning: true);
    }
}
