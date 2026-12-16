using ThixPdf.Core.Models;
using ThixPdf.Pages;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>
/// Datei › Drucken of ThixPdf: the pages as the engine draws them – with or without comments and form fields, in colour or grey – through
/// the shell's print page (printers, ranges, copies, preview) and the system's printing (Windows: bands of pixels; macOS: the PDF to CUPS).
/// </summary>
public sealed class PdfPrintSource(PdfEditor editor) : IPrintSource
{
    public IReadOnlyList<string> Scopes { get; } = [T("Dokument und Kommentare", "Document and comments"), T("Nur das Dokument", "Document only")];

    public int Scope { get; set; }

    public IReadOnlyList<string> Variants { get; } = [T("Farbe", "Color"), T("Graustufen", "Grayscale")];

    public string VariantLabel => T("Farbe", "Color");

    public int Variant { get; set; }

    public int CurrentPage => editor.CurrentPage;

    public Func<Task<bool>>? PageSetup => null;

    public IPrintablePages Snapshot()
    {
        editor.CommitOpenEditors();
        return new PdfPrintablePages(editor.Document.File, new PdfRenderOptions
        {
            Annotations = Scope == 0,
            FormFields = Scope == 0,
            Grayscale = Variant == 1,
        });
    }
}

/// <summary>The pages of a PDF for a printer: sizes, bands of pixels at the printer's resolution, and the PDF itself for CUPS.</summary>
public sealed class PdfPrintablePages(PdfFile file, PdfRenderOptions options) : IPrintablePages
{
    public int Count => file.PageCount;

    public (double Width, double Height) SizeOf(int index)
    {
        var info = file.GetPageInfo(index);
        return (info.Width, info.Height);
    }

    public PrintRaster Render(int index, double dotsPerInch, int top, int height)
    {
        var scale = dotsPerInch / 72;
        var info = file.GetPageInfo(index);
        var width = Math.Max(1, (int)Math.Ceiling(info.Width * scale));
        var pageHeight = Math.Max(1, (int)Math.Ceiling(info.Height * scale));
        var bandHeight = Math.Max(1, Math.Min(height, pageHeight - top));
        var picture = file.Render(index, scale, new PdfPixelRect(0, top, width, bandHeight), options);
        var pixels = new byte[picture.Width * 4 * picture.Height];
        for (var row = 0; row < picture.Height; row++)
        {
            Buffer.BlockCopy(picture.Pixels, row * picture.Stride, pixels, row * picture.Width * 4, picture.Width * 4);
        }

        return new PrintRaster(picture.Width, picture.Height, pixels);
    }

    public void WritePdf(IReadOnlyList<int> indexes, Stream output) => output.Write(file.ExtractPages(indexes));
}
