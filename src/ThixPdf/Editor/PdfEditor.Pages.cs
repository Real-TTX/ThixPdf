using Avalonia.Platform.Storage;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;
using ThixPdf.Dialogs;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>The page tools (Seiten) and the document tools (Bearbeiten, Schützen): each one undo step, the pages chosen in the side bar or the current one.</summary>
public sealed partial class PdfEditor
{
    /// <summary>The pages the page tools act on: those chosen in the side bar's thumbnails, else the current page.</summary>
    public IReadOnlyList<int> ChosenPages()
    {
        var chosen = Sidebar.SelectedPages();
        return chosen.Count > 0 ? chosen : Document.PageCount > 0 ? [_currentPage] : [];
    }

    public void RotatePages(int degrees)
    {
        var pages = ChosenPages();
        if (pages.Count > 0)
        {
            Edit(degrees > 0 ? "Nach rechts drehen" : "Nach links drehen", file => file.RotatePages(pages, degrees), pages, structure: true);
        }
    }

    public async Task DeletePagesAsync()
    {
        var pages = ChosenPages();
        if (pages.Count == 0)
        {
            return;
        }

        if (pages.Count >= Document.PageCount)
        {
            _window.ShowMessage(T("Ein PDF braucht mindestens eine Seite – es können nicht alle Seiten gelöscht werden.", "A PDF needs at least one page – not all pages can be deleted."), InfoSeverity.Warning, isClosable: true);
            return;
        }

        var message = pages.Count == 1
            ? F("Seite {0} werden aus dem Dokument entfernt.", "Page {0} is removed from the document.", pages[0] + 1)
            : F("{0} Seiten werden aus dem Dokument entfernt.", "{0} pages are removed from the document.", pages.Count);
        if (!await QuestionDialog.ConfirmAsync(_window, T("Seiten löschen?", "Delete pages?"), message, T("Löschen", "Delete"), isDestructive: true))
        {
            return;
        }

        if (Edit("Seiten löschen", file => file.DeletePages(pages), null, structure: true))
        {
            Sidebar.ClearPageSelection();
        }
    }

    /// <summary>Nach oben / nach unten: the chosen pages one place earlier or later.</summary>
    public void MovePages(int direction)
    {
        var pages = ChosenPages().Order().ToList();
        if (pages.Count == 0)
        {
            return;
        }

        var destination = direction < 0 ? pages[0] - 1 : pages[^1] + 2 - pages.Count;
        if (destination < 0 || destination + pages.Count > Document.PageCount)
        {
            return;
        }

        if (Edit(direction < 0 ? "Seiten nach oben" : "Seiten nach unten", file => file.MovePages(pages, destination), null, structure: true))
        {
            Sidebar.SelectPages([.. Enumerable.Range(destination, pages.Count)]);
            GoToPage(destination);
        }
    }

    /// <summary>A blank page (the size of the current one) after the current page.</summary>
    public void InsertBlankPage()
    {
        var at = Document.PageCount == 0 ? 0 : _currentPage + 1;
        var size = Document.PageCount == 0 ? new PdfPageInfo(Core.Documents.PdfDocument.A4Width, Core.Documents.PdfDocument.A4Height, 0, null) : Document.PageInfo(_currentPage);
        var (width, height) = size.Rotation is 90 or 270 ? (size.Height, size.Width) : (size.Width, size.Height);
        if (Edit("Leere Seite einfügen", file => file.InsertBlankPage(at, width, height), null, structure: true))
        {
            GoToPage(at);
        }
    }

    /// <summary>Seiten aus Datei: the pages of other PDFs after the current page (or at the end: Zusammenführen).</summary>
    public async Task InsertFromFilesAsync(bool atEnd)
    {
        var files = await _window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = atEnd ? T("PDFs anhängen", "Append PDFs") : T("Seiten aus PDF einfügen", "Insert pages from PDF"),
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType(T("PDF-Dokumente", "PDF documents")) { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
        });
        var paths = files.Select(file => file.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count == 0)
        {
            return;
        }

        var at = atEnd ? Document.PageCount : _currentPage + 1;
        var sources = new List<PdfFile>();
        try
        {
            foreach (var path in paths)
            {
                sources.Add(PdfFile.Open(await File.ReadAllBytesAsync(path)));
            }

            var inserted = sources.Sum(source => source.PageCount);
            if (Edit(atEnd ? "PDFs anhängen" : "Seiten einfügen", file =>
                {
                    var position = at;
                    foreach (var source in sources)
                    {
                        file.ImportPages(source, null, position);
                        position += source.PageCount;
                    }
                }, null, structure: true))
            {
                GoToPage(at);
                _window.ShowMessage(F("{0} Seite(n) aus {1} Datei(en) eingefügt.", "{0} page(s) inserted from {1} file(s).", inserted, paths.Count), InfoSeverity.Success, isClosable: true);
            }
        }
        catch (PdfPasswordException)
        {
            _window.ShowMessage(T("Ein gewähltes PDF ist mit einem Kennwort geschützt. Öffnen Sie es, entfernen Sie das Kennwort und versuchen Sie es noch einmal.", "One of the chosen PDFs is protected with a password. Open it, remove the password and try again."), InfoSeverity.Error, isClosable: true);
        }
        catch (Exception exception) when (exception is PdfException or IOException)
        {
            _window.ShowMessage(F("Die Seiten lassen sich nicht einfügen: {0}", "The pages cannot be inserted: {0}", exception.Message), InfoSeverity.Error, isClosable: true);
        }
        finally
        {
            foreach (var source in sources)
            {
                source.Dispose();
            }
        }
    }

    /// <summary>Extrahieren: the chosen pages (or a range) as a new PDF, saved where the person says.</summary>
    public async Task ExtractPagesAsync()
    {
        var initial = string.Join(", ", ChosenPages().Select(page => page + 1));
        var pages = await PdfDialogs.PagesAsync(_window, T("Seiten extrahieren", "Extract pages"), T("Diese Seiten werden ein neues PDF; das Dokument selbst bleibt, wie es ist.", "These pages become a new PDF; the document itself stays as it is."),
            Document.PageCount, initial, T("Extrahieren", "Extract"), "export");
        if (pages is null)
        {
            return;
        }

        var name = $"{Path.GetFileNameWithoutExtension(Document.Title)} (Auszug).pdf";
        await SaveCopyAsync(name, () => Document.File.ExtractPages(pages), F("{0} Seite(n) extrahiert", "{0} page(s) extracted", pages.Count));
    }

    /// <summary>Teilen: every n pages a file next to the document (or in the chosen folder).</summary>
    public async Task SplitAsync()
    {
        if (await PdfDialogs.SplitAsync(_window, Document.PageCount) is not { } parts)
        {
            return;
        }

        var folders = await _window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = T("Ordner für die Teile wählen", "Choose a folder for the parts"), AllowMultiple = false });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } folder)
        {
            return;
        }

        try
        {
            for (var index = 0; index < parts.Count; index++)
            {
                var path = Path.Combine(folder, PdfToolService.PartFileName(Document.Title, index + 1));
                await File.WriteAllBytesAsync(path, Document.File.ExtractPages(parts[index]));
            }

            _window.ShowMessage(F("{0} Teile gespeichert in {1}.", "{0} parts saved in {1}.", parts.Count, folder), InfoSeverity.Success, isClosable: true, T("Ordner öffnen", "Open folder"), () => Ui.OpenExternal(folder));
        }
        catch (Exception exception) when (exception is PdfException or IOException or UnauthorizedAccessException)
        {
            _window.ShowMessage(F("Die Teile lassen sich nicht speichern: {0}", "The parts cannot be saved: {0}", exception.Message), InfoSeverity.Error, isClosable: true);
        }
    }

    // ===== Page design: watermark, header and footer (kept editable) =====

    private (PdfWatermark? Watermark, bool OtherWatermark, PdfHeaderFooter? HeaderFooter)? _design;

    /// <summary>The document's watermark and header/footer (read once per state).</summary>
    private (PdfWatermark? Watermark, bool OtherWatermark, PdfHeaderFooter? HeaderFooter) Design() =>
        _design ??= (Safe(() => Document.File.GetWatermark(), null), Safe(() => Document.File.HasOtherWatermark(), false), Safe(() => Document.File.GetHeaderFooter(), null));

    /// <summary>True when the document has a watermark (ThixPdf's or another program's).</summary>
    public bool HasWatermark => Design() is var design && (design.Watermark is not null || design.OtherWatermark);

    public bool HasHeaderFooter => Design().HeaderFooter is not null;

    /// <summary>Wasserzeichen: set it, or change or remove the one there is (the dialog shows it).</summary>
    public async Task EditWatermarkAsync()
    {
        CommitOpenEditors();
        var design = Design();
        var outcome = await PdfDialogs.WatermarkAsync(_window, PageDesignService.WatermarkFormOf(design.Watermark), Document.PageCount, HasWatermark);
        if (outcome is null)
        {
            return;
        }

        if (outcome.Remove)
        {
            RemoveWatermark();
            return;
        }

        var watermark = outcome.Value!;
        Edit(design.Watermark is null ? "Wasserzeichen" : "Wasserzeichen ändern", file => file.SetWatermark(watermark));
    }

    public void RemoveWatermark()
    {
        var removed = 0;
        if (Edit("Wasserzeichen entfernen", file => removed = file.RemoveWatermark()) && removed == 0)
        {
            _window.ShowMessage(T("Das Dokument hat kein Wasserzeichen.", "The document has no watermark."), InfoSeverity.Info, isClosable: true);
        }
    }

    /// <summary>Kopf- und Fußzeile: set them, or change or remove the ones there are.</summary>
    public async Task EditHeaderFooterAsync()
    {
        CommitOpenEditors();
        var current = Design().HeaderFooter;
        var outcome = await PdfDialogs.HeaderFooterAsync(_window, PageDesignService.HeaderFooterFormOf(current), Document.PageCount, current is not null);
        if (outcome is null)
        {
            return;
        }

        if (outcome.Remove)
        {
            RemoveHeaderFooter();
            return;
        }

        var headerFooter = outcome.Value!;
        Edit(current is null ? "Kopf- und Fußzeile" : "Kopf- und Fußzeile ändern", file => file.SetHeaderFooter(headerFooter));
    }

    public void RemoveHeaderFooter() => Edit("Kopf- und Fußzeile entfernen", file => file.RemoveHeaderFooter());

    /// <summary>Seitenzahlen: a page number into one place of the header and footer (its other texts stay); they count on when pages come or go.</summary>
    public async Task AddPageNumbersAsync()
    {
        CommitOpenEditors();
        if (await PdfDialogs.PageNumbersAsync(_window, Document.PageCount) is not { } settings)
        {
            return;
        }

        PdfHeaderFooter headerFooter;
        try
        {
            headerFooter = PageDesignService.WithPageNumbers(Design().HeaderFooter, settings.Position, settings.Format, settings.FontSize, settings.Pages, Document.PageCount);
        }
        catch (BusinessException exception)
        {
            _window.ShowMessage(exception.Message, InfoSeverity.Error, isClosable: true);
            return;
        }

        Edit("Seitenzahlen", file => file.SetHeaderFooter(headerFooter));
    }

    /// <summary>Abflachen: annotations and form fields become part of the pages (nobody can move or change them any more).</summary>
    public async Task FlattenAsync()
    {
        if (!await QuestionDialog.ConfirmAsync(_window, T("Abflachen?", "Flatten?"),
                T("Kommentare, Stempel, Signaturen und Formularfelder werden fest in die Seiten übernommen – sie lassen sich danach nicht mehr verschieben oder ausfüllen.", "Comments, stamps, signatures and form fields become a fixed part of the pages – afterwards they can no longer be moved or filled in."),
                T("Abflachen", "Flatten")))
        {
            return;
        }

        if (Edit("Abflachen", file => file.Flatten(null)))
        {
            SelectAnnotation(null);
        }
    }

    public async Task EditPropertiesAsync()
    {
        var metadata = Document.File.GetMetadata();
        var facts = new List<(string, string)>
        {
            (T("Seiten", "Pages"), Document.PageCount.ToString(System.Globalization.CultureInfo.CurrentCulture)),
            (T("Ort", "Location"), Document.LocationText),
            (T("Erstellt mit", "Created with"), metadata.Creator ?? "–"),
            (T("PDF erzeugt von", "PDF produced by"), metadata.Producer ?? "–"),
            (T("Formular", "Form"), Document.File.FormType switch { PdfFormType.AcroForm => T("Ja (AcroForm)", "Yes (AcroForm)"), PdfFormType.XfaFull or PdfFormType.XfaForeground => T("XFA (eingeschränkt)", "XFA (limited)"), _ => T("Nein", "No") }),
            (T("Digitale Signaturen", "Digital signatures"), Document.File.SignatureCount.ToString(System.Globalization.CultureInfo.CurrentCulture)),
            (T("Kennwortschutz", "Password protection"), Document.HasPassword ? T("Ja (AES-256)", "Yes (AES-256)") : T("Nein", "No")),
        };
        if (await PdfDialogs.PropertiesAsync(_window, metadata, facts) is { } changed && changed != metadata)
        {
            Edit("Eigenschaften", file => file.SetMetadata(changed), []);
        }
    }

    /// <summary>Exportieren › Bilder: every page (or the chosen ones) as PNG at 150 dpi into a folder.</summary>
    public async Task ExportImagesAsync()
    {
        var folders = await _window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = T("Ordner für die Bilder wählen", "Choose a folder for the images"), AllowMultiple = false });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } folder)
        {
            return;
        }

        var pages = Sidebar.SelectedPages() is { Count: > 0 } chosen ? chosen : [.. Enumerable.Range(0, Document.PageCount)];
        var baseName = Path.GetFileNameWithoutExtension(Document.Title);
        try
        {
            await Task.Run(() =>
            {
                foreach (var page in pages)
                {
                    var picture = Document.File.Render(page, 150 / 72.0, new PdfRenderOptions());
                    File.WriteAllBytes(Path.Combine(folder, $"{baseName} – Seite {page + 1}.png"), picture.EncodePng());
                }
            });
            _window.ShowMessage(F("{0} Bild(er) gespeichert in {1}.", "{0} image(s) saved in {1}.", pages.Count, folder), InfoSeverity.Success, isClosable: true, T("Ordner öffnen", "Open folder"), () => Ui.OpenExternal(folder));
        }
        catch (Exception exception) when (exception is PdfException or IOException or UnauthorizedAccessException)
        {
            _window.ShowMessage(F("Die Bilder lassen sich nicht speichern: {0}", "The images cannot be saved: {0}", exception.Message), InfoSeverity.Error, isClosable: true);
        }
    }

    /// <summary>Exportieren › Text: the text of every page into a .txt file.</summary>
    public async Task ExportTextAsync()
    {
        var name = Path.ChangeExtension(Document.Title, ".txt");
        var file = await _window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("Text exportieren", "Export text"),
            SuggestedFileName = name,
            DefaultExtension = "txt",
            FileTypeChoices = [new FilePickerFileType(T("Textdatei", "Text file")) { Patterns = ["*.txt"] }],
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            var text = string.Join("\n\f\n", Enumerable.Range(0, Document.PageCount).Select(page => Text(page)?.Text ?? ""));
            await File.WriteAllTextAsync(path, text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            _window.ShowMessage(F("Text gespeichert: {0}", "Text saved: {0}", path), InfoSeverity.Success, isClosable: true, T("Öffnen", "Open"), () => Ui.OpenExternal(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _window.ShowMessage(F("Der Text lässt sich nicht speichern: {0}", "The text cannot be saved: {0}", exception.Message), InfoSeverity.Error, isClosable: true);
        }
    }

    /// <summary>Writes a new PDF (made by <paramref name="create"/>) where the person chooses; offers to open it.</summary>
    private async Task SaveCopyAsync(string suggestedName, Func<byte[]> create, string what)
    {
        var file = await _window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("Speichern unter", "Save as"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "pdf",
            FileTypeChoices = [new FilePickerFileType(T("PDF-Dokument", "PDF document")) { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            await File.WriteAllBytesAsync(path, create());
            Log.Info($"A copy was written ({what})");
            _window.ShowMessage($"{what}: {Path.GetFileName(path)}", InfoSeverity.Success, isClosable: true, T("Öffnen", "Open"), () => _ = DocumentApplication.Instance.OpenFilesAsync([path]));
        }
        catch (Exception exception) when (exception is PdfException or IOException or UnauthorizedAccessException)
        {
            _window.ShowMessage(F("Die Datei lässt sich nicht speichern: {0}", "The file cannot be saved: {0}", exception.Message), InfoSeverity.Error, isClosable: true);
        }
    }
}
