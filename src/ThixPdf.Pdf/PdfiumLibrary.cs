using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

/// <summary>
/// Process-wide PDFium state. PDFium is not thread-safe: every native call of the engine runs while holding
/// <see cref="Gate"/>. Callers may lock <see cref="Gate"/> themselves to group several engine calls atomically
/// (the lock is re-entrant).
/// </summary>
public static class PdfiumLibrary
{
    private static volatile bool _initialized;

    /// <summary>The one global lock for all PDFium calls.</summary>
    public static object Gate { get; } = new();

    /// <summary>Initializes PDFium once. Idempotent and thread-safe; called automatically by the engine.</summary>
    public static unsafe void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        lock (Gate)
        {
            if (_initialized)
            {
                return;
            }

            var config = new FpdfLibraryConfig
            {
                Version = 2,
                UserFontPaths = null,
                Isolate = null,
                V8EmbedderSlot = 0,
            };
            PdfiumNative.FPDF_InitLibraryWithConfig(&config);
            _initialized = true;
        }
    }
}
