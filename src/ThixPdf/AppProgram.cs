using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using MatDesktop;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;

namespace ThixPdf;

/// <summary>
/// The Main of every app of the suite, in one line: <c>AppProgram.Run&lt;App&gt;(args, ThixWriteApp.Definition)</c>.
/// First of all it names the app (AppInfo) and installs the crash reports; the self test and the snapshots work in a fresh
/// temporary data folder (&lt;APP&gt;_DATA_DIR, before anything reads the data folder); the snapshots draw headless; everything
/// else starts Avalonia with the classic desktop lifetime – the app ends itself when its last window closes (unless "Anwendung ins Tray
/// minimieren" keeps it in the tray: TrayBehavior).
/// </summary>
public static class AppProgram
{
    /// <summary>True in the published single-file program (the setup mode applies only there; a development build is always the app).</summary>
    public static bool IsSingleFile => string.IsNullOrEmpty(typeof(AppProgram).Assembly.Location);

    public static int Run<TApp>(string[] args, AppDefinition definition)
        where TApp : DocumentApplication, new()
    {
        // "Jetzt neu starten" of the setting Sprache: the new process waits here until the old one has ended (then it is the first instance)
        args = MatRestart.WaitForPrevious(args);
        AppInfo.Initialize(definition, typeof(TApp).Assembly);
        var isSnapshot = args.Contains(Snapshot.Argument);
        var isSelfTest = args.Contains(SelfTest.Argument);
        ProblemReports.Install(showMessageBox: !isSelfTest && !isSnapshot);

        if (isSelfTest || isSnapshot)
        {
            Environment.SetEnvironmentVariable(definition.DataDirectoryVariable,
                Path.Combine(Path.GetTempPath(), $"{definition.Id}-{(isSnapshot ? "snapshot" : "self-test")}", Guid.NewGuid().ToString("N")));
        }

        if (isSnapshot)
        {
            return Snapshot.Run<TApp>(args);
        }

        // A Mac opens no window while its display sleeps (Avalonia cannot start): the start waits until somebody wakes it.
        MatDesktop.MatDisplay.WaitUntilOn(args);
        return BuildAvaloniaApp<TApp>().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    /// <summary>The Avalonia set-up of every app (also used by the XAML previewer).</summary>
    public static AppBuilder BuildAvaloniaApp<TApp>()
        where TApp : Application, new() =>
        AppBuilder.Configure<TApp>()
            .UsePlatformDetect()
            .UseMatFonts()
            // "Anwendung ins Tray minimieren" on: it starts in the menu bar only, the Dock shows it while a window is open (TrayBehavior); off: an
            // ordinary app in the Dock. The XAML previewer has no app named yet: in the Dock. The menu of the program with its own items
            // (MatAppMenu reads DisableDefaultApplicationMenuItems; not UseMatAppMenu: Avalonia keeps only the last MacOSPlatformOptions).
            .With(new MacOSPlatformOptions
            {
                ShowInDock = !(AppInfo.IsInitialized && Core.Business.SettingsService.Get().MinimizeToTray),
                DisableDefaultApplicationMenuItems = true,
            })
            .With(new Win32PlatformOptions { OverlayPopups = true })
            .LogToTrace();

    /// <summary>The version of an assembly as built (for the about page of a library).</summary>
    internal static string VersionOf(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "local";
}
