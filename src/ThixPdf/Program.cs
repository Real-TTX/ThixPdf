using Avalonia;
using ThixPdf.Core.Models;

namespace ThixPdf;

internal static class Program
{
    /// <summary>
    /// One program for everything (DocumentApplication decides): the PDF program and – on Windows – its own setup, the self test
    /// (--self-test) and the snapshots (--snapshot).
    /// </summary>
    [STAThread]
    public static int Main(string[] args) => AppProgram.Run<App>(args, ThixPdfApp.Definition);

    /// <summary>Used by the XAML previewer.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppProgram.BuildAvaloniaApp<App>();
}
