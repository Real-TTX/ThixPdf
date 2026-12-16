using Avalonia.Media.Imaging;
using Avalonia.Platform;
using MatDesktop;
using ThixPdf.Core.Business;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Pages;

namespace ThixPdf.Tray;

/// <summary>
/// ThixPdf in the notification area (Windows) or the menu bar (macOS) while "Anwendung ins Tray minimieren" is on (TrayBehavior shows and hides
/// it) – started at sign-in (autostart) it waits there, and it stays there after its last window: PDFs open at once. MatDesktop's tray (TRAY-01 … TRAY-03): "ThixPdf 1.0.0", the state,
/// "ThixPdf öffnen", ThixPdf's own items (Neues PDF, PDF öffnen …, the last documents), "Einstellungen …", "Log-Ordner öffnen", "Update
/// installieren …" while one waits, "Beenden". Windows: a left click opens a window, the right button the menu; macOS: every click the menu.
/// </summary>
internal sealed class AppTray : IDisposable
{
    private const int DocumentsInMenu = 8;

    private readonly DocumentApplication _app;
    private readonly MatTrayMenu _menu;
    private readonly MatTray _tray;
    private bool _refreshPosted;

    public AppTray(DocumentApplication app)
    {
        _app = app;
        _menu = new MatTrayMenu(AppInfo.ProductName, AppInfo.Version, app.ExitApplication)
        {
            Open = () => app.HandleActivation([]),
            OpenText = F("{0} öffnen", "Open {0}", AppInfo.ProductName),
            Settings = () => app.ShowInWindow(window => window.ShowSettings(SettingsPage.GeneralTab)),
            LogFolder = () => Ui.OpenExternal(AppPaths.LogDirectory),
        };
        Update();
        _tray = new MatTray(app, _menu, Mark());
        _tray.MenuOpening += (_, _) => Update();
        RecentDocuments.Changed += OnChanged;
        UpdateCoordinator.Changed += OnChanged;
    }

    /// <summary>The model of the menu (MatTray builds the menu from it; the tests read it).</summary>
    public MatTrayMenu Menu => _menu;

    /// <summary>The mark the tray icons are drawn from: the logo on Windows, the template image (black on transparent) on macOS.</summary>
    public static Bitmap Mark(bool? template = null) =>
        new(AssetLoader.Open(new Uri((template ?? OperatingSystem.IsMacOS()) ? "avares://ThixPdf/Assets/tray-macos.png" : "avares://ThixPdf/Assets/logo-64.png")));

    public void Dispose()
    {
        RecentDocuments.Changed -= OnChanged;
        UpdateCoordinator.Changed -= OnChanged;
        _tray.Dispose();
    }

    private void OnChanged(object? sender, EventArgs e)
    {
        if (_refreshPosted)
        {
            return;
        }

        _refreshPosted = true;
        Ui.Post(() =>
        {
            _refreshPosted = false;
            Update();
            _tray.Refresh();
        });
    }

    /// <summary>The model: the state, what an update waits for, the last documents.</summary>
    private void Update()
    {
        _menu.State = MatState.Running;
        _menu.TooltipText = T("PDFs ansehen, bearbeiten und unterschreiben", "View, edit and sign PDFs");
        _menu.InstallUpdate = UpdateCoordinator.AvailableVersion is not null
            ? () => _app.ShowInWindow(window => window.ShowSettings(SettingsPage.UpdatesTab))
            : null;
        _menu.ClearOwn();
        _menu.AddOwn(T("Neues PDF", "New PDF"), () => _app.NewDocumentWindow());
        _menu.AddOwn(T("PDF öffnen …", "Open PDF …"), () => _app.ShowInWindow(window => _ = window.OpenWithDialogAsync()));
        _menu.AddOwnSeparator();

        var recent = RecentDocuments.List().Where(item => item.Exists).Take(DocumentsInMenu).ToList();
        _menu.AddOwn(T("Zuletzt verwendet", "Recent"), null, enabled: false);
        if (recent.Count == 0)
        {
            _menu.AddOwn(T("   Noch keine Dokumente", "   No documents yet"), null, enabled: false);
        }

        foreach (var item in recent)
        {
            var path = item.Document.Path;
            _menu.AddOwn($"   {MenuName(Path.GetFileName(path))}", () => _ = _app.OpenFilesAsync([path]));
        }
    }

    private static string MenuName(string name) => name.Length <= 40 ? name : name[..39] + "…";
}
