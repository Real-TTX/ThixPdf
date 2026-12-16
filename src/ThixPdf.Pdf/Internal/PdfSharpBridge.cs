using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// The byte bridge between PDFium and PDFsharp: PDFium opens and fully re-saves the input (which also removes
/// encryption and repairs what PDFium tolerates but PDFsharp does not), PDFsharp modifies and saves.
/// </summary>
internal static class PdfSharpBridge
{
    public static string ProcessingFailedMessage => T("Das PDF konnte nicht verarbeitet werden.", "The PDF couldn’t be processed.");

    /// <summary>Opens <paramref name="pdf"/> with PDFium and returns unencrypted, normalised bytes.</summary>
    public static byte[] Normalize(byte[] pdf, string? password)
    {
        using var file = PdfFile.Open(pdf, password);
        return file.Save(PdfSaveMode.Full);
    }

    /// <summary>Like <see cref="Normalize"/>, also returning the geometry of one page.</summary>
    public static (byte[] Bytes, PageGeometry Geometry, int PageCount) Normalize(byte[] pdf, string? password, int pageIndex)
    {
        using var file = PdfFile.Open(pdf, password);
        lock (PdfiumLibrary.Gate)
        {
            var pageCount = file.PageCount;
            if (pageIndex < 0 || pageIndex >= pageCount)
            {
                throw new ArgumentOutOfRangeException(nameof(pageIndex), pageIndex, $"The document has {pageCount} page(s).");
            }

            return (file.Save(PdfSaveMode.Full), file.GetPageGeometry(pageIndex), pageCount);
        }
    }

    /// <summary>Opens normalised bytes with PDFsharp for modification.</summary>
    public static PdfDocument OpenForModify(byte[] normalized)
    {
        try
        {
            return PdfReader.Open(new MemoryStream(normalized, writable: false), PdfDocumentOpenMode.Modify);
        }
        catch (Exception exception) when (exception is not PdfException and not OutOfMemoryException)
        {
            throw new PdfFormatException(ProcessingFailedMessage, exception);
        }
    }

    public static byte[] Save(PdfDocument document)
    {
        try
        {
            using var output = new MemoryStream();
            document.Save(output, false);
            return output.ToArray();
        }
        catch (Exception exception) when (exception is not PdfException and not OutOfMemoryException)
        {
            throw new PdfException(ProcessingFailedMessage, exception);
        }
    }

    public static byte[] SetMetadata(byte[] normalized, PdfMetadata metadata)
    {
        using var document = OpenForModify(normalized);
        var info = document.Info.Elements;
        SetText(info, "/Title", metadata.Title);
        SetText(info, "/Author", metadata.Author);
        SetText(info, "/Subject", metadata.Subject);
        SetText(info, "/Keywords", metadata.Keywords);
        SetText(info, "/Creator", metadata.Creator);
        SetText(info, "/Producer", metadata.Producer);
        SetDate(info, "/CreationDate", metadata.CreationDate);
        SetDate(info, "/ModDate", metadata.ModDate);
        return Save(document);
    }

    public static PdfString Text(string value)
    {
        return value.All(c => c < 128) ? new PdfString(value) : new PdfString(value, PdfStringEncoding.Unicode);
    }

    private static void SetText(PdfDictionary.DictionaryElements elements, string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            elements.Remove(key);
            return;
        }

        elements[key] = Text(value);
    }

    private static void SetDate(PdfDictionary.DictionaryElements elements, string key, DateTimeOffset? value)
    {
        if (value is null)
        {
            elements.Remove(key);
            return;
        }

        elements[key] = new PdfString(PdfDateFormat.Format(value.Value));
    }
}
