using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using ThixPdf.Core.Business;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Platform.MacOS;

namespace ThixPdf;

/// <summary>
/// "Anwendung ins Tray minimieren" (<see cref="Core.Models.AppSettings.MinimizeToTray"/>, installer.json, Einstellungen › Allgemein). A document
/// window always closes its document; the option decides what the app does after its last window (<see cref="DocumentApplication"/>). On: the
/// icon in the tray (macOS: the menu bar), the app keeps running there after its last window, a start at sign-in opens no window, and on macOS
/// the Dock shows the app only while a window is open. Off (ThixPdf's default): no tray icon, the app ends with its last window (macOS too),
/// every start shows a window, and on macOS it is an ordinary app in the Dock.
/// </summary>
internal static class TrayBehavior
{
    /// <summary>The words of the option – the same in Einstellungen, the setup and MatLauncher's install dialog.</summary>
    public static string Title => T("Anwendung ins Tray minimieren", "Minimize to tray");

    /// <summary>The setting as it is stored.</summary>
    public static bool MinimizeToTray => SettingsService.Get().MinimizeToTray;

    /// <summary>What the option does on this system.</summary>
    public static string Description => OperatingSystem.IsMacOS()
        ? F("Beim Schließen läuft {0} in der Menüleiste weiter, ohne Symbol im Dock – aus: Schließen beendet {0}", "When closed, {0} keeps running in the menu bar, without an icon in the Dock – off: closing quits {0}", AppInfo.ProductName)
        : F("Beim Schließen läuft {0} im Infobereich der Taskleiste weiter – aus: kein Symbol dort, Schließen beendet {0}", "When closed, {0} keeps running in the notification area of the taskbar – off: no icon there, closing quits {0}", AppInfo.ProductName);

    /// <summary>
    /// Shows or hides the tray icon as the setting says (at start and after every change in Einstellungen). The app's tray is made the first
    /// time it is wanted (an app that never uses it never puts an icon there), after that it is only shown and hidden.
    /// </summary>
    public static void ApplyTrayIcon()
    {
        var visible = MinimizeToTray;
        if (Application.Current is not { } application)
        {
            return;
        }

        if (visible && application is DocumentApplication app)
        {
            app.EnsureTray();
        }

        if (Avalonia.Controls.TrayIcon.GetIcons(application) is { } icons)
        {
            foreach (var icon in icons)
            {
                icon.IsVisible = visible;
            }
        }
    }

    /// <summary>macOS: in the Dock while a window is shown – or always, when the app does not live in the menu bar (<see cref="MacDock"/>).</summary>
    public static void ApplyDock(bool windowShown)
    {
        // only in the running app: the headless tests and the snapshots have no Dock
        if (OperatingSystem.IsMacOS() && Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime)
        {
            MacDock.Show(windowShown || !MinimizeToTray);
        }
    }
}
