using Avalonia.Platform.Storage;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Infrastructure;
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
            _window.ShowMessage("Ein PDF braucht mindestens eine Seite – es können nicht alle Seiten gelöscht werden.", InfoSeverity.Warning, isClosable: true);
            return;
        }

        var what = pages.Count == 1 ? $"Seite {pages[0] + 1}" : $"{pages.Count} Seiten";
        if (!await QuestionDialog.ConfirmAsync(_window, "Seiten löschen?", $"{what} werden aus dem Dokument entfernt.", "Löschen", isDestructive: true))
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
            Title = atEnd ? "PDFs anhängen" : "Seiten aus PDF einfügen",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("PDF-Dokumente") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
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
                _window.ShowMessage($"{inserted} Seite(n) aus {paths.Count} Datei(en) eingefügt.", InfoSeverity.Success, isClosable: true);
            }
        }
        catch (PdfPasswordException)
        {
            _window.ShowMessage("Ein gewähltes PDF ist mit einem Kennwort geschützt. Öffnen Sie es, entfernen Sie das Kennwort und versuchen Sie es noch einmal.", InfoSeverity.Error, isClosable: true);
        }
        catch (Exception exception) when (exception is PdfException or IOException)
        {
            _window.ShowMessage($"Die Seiten lassen sich nicht einfügen: {exception.Message}", InfoSeverity.Error, isClosable: true);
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
        var pages = await PdfDialogs.PagesAsync(_window, "Seiten extrahieren", "Diese Seiten werden ein neues PDF; das Dokument selbst bleibt, wie es ist.",
            Document.PageCount, initial, "Extrahieren", "export");
        if (pages is null)
        {
            return;
        }

        var name = $"{Path.GetFileNameWithoutExtension(Document.Title)} (Auszug).pdf";
        await SaveCopyAsync(name, () => Document.File.ExtractPages(pages), $"{pages.Count} Seite(n) extrahiert");
    }

    /// <summary>Teilen: every n pages a file next to the document (or in the chosen folder).</summary>
    public async Task SplitAsync()
    {
        if (await PdfDialogs.SplitAsync(_window, Document.PageCount) is not { } parts)
        {
            return;
        }

        var folders = await _window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Ordner für die Teile wählen", AllowMultiple = false });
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

            _window.ShowMessage($"{parts.Count} Teile gespeichert in {folder}.", InfoSeverity.Success, isClosable: true, "Ordner öffnen", () => Ui.OpenExternal(folder));
        }
        catch (Exception exception) when (exception is PdfException or IOException or UnauthorizedAccessException)
        {
            _window.ShowMessage($"Die Teile lassen sich nicht speichern: {exception.Message}", InfoSeverity.Error, isClosable: true);
        }
    }

    public async Task AddWatermarkAsync()
    {
        if (await PdfDialogs.WatermarkAsync(_window, Document.PageCount) is not { } settings)
        {
            return;
        }

        var pages = PdfToolService.PagesOf(settings.Pages, Document.PageCount);
        var color = ToPdfColor(settings.Color).WithAlpha((byte)Math.Round(settings.OpacityPercent * 2.55));
        Edit("Wasserzeichen", file => file.AddWatermark(pages, settings.Text, settings.FontSize, color, settings.Rotation), pages);
    }

    public async Task AddPageNumbersAsync()
    {
        if (await PdfDialogs.PageNumbersAsync(_window, Document.PageCount) is not { } settings)
        {
            return;
        }

        var pages = PdfToolService.PagesOf(settings.Pages, Document.PageCount);
        var color = ToPdfColor(InkColor == Core.Models.MarkupPalette.Ink[0].Color ? Core.Models.MarkupPalette.Ink[3].Color : InkColor);
        Edit("Seitenzahlen", file => file.AddPageNumbers(pages, settings.Format, settings.Position, settings.FontSize, color), pages);
    }

    /// <summary>Abflachen: annotations and form fields become part of the pages (nobody can move or change them any more).</summary>
    public async Task FlattenAsync()
    {
        if (!await QuestionDialog.ConfirmAsync(_window, "Abflachen?",
                "Kommentare, Stempel, Signaturen und Formularfelder werden fest in die Seiten übernommen – sie lassen sich danach nicht mehr verschieben oder ausfüllen.",
                "Abflachen"))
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
            ("Seiten", Document.PageCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("Ort", Document.LocationText),
            ("Erstellt mit", metadata.Creator ?? "–"),
            ("PDF erzeugt von", metadata.Producer ?? "–"),
            ("Formular", Document.File.FormType switch { PdfFormType.AcroForm => "Ja (AcroForm)", PdfFormType.XfaFull or PdfFormType.XfaForeground => "XFA (eingeschränkt)", _ => "Nein" }),
            ("Digitale Signaturen", Document.File.SignatureCount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("Kennwortschutz", Document.HasPassword ? "Ja (AES-256)" : "Nein"),
        };
        if (await PdfDialogs.PropertiesAsync(_window, metadata, facts) is { } changed && changed != metadata)
        {
            Edit("Eigenschaften", file => file.SetMetadata(changed), []);
        }
    }

    /// <summary>Exportieren › Bilder: every page (or the chosen ones) as PNG at 150 dpi into a folder.</summary>
    public async Task ExportImagesAsync()
    {
        var folders = await _window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Ordner für die Bilder wählen", AllowMultiple = false });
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
            _window.ShowMessage($"{pages.Count} Bild(er) gespeichert in {folder}.", InfoSeverity.Success, isClosable: true, "Ordner öffnen", () => Ui.OpenExternal(folder));
        }
        catch (Exception exception) when (exception is PdfException or IOException or UnauthorizedAccessException)
        {
            _window.ShowMessage($"Die Bilder lassen sich nicht speichern: {exception.Message}", InfoSeverity.Error, isClosable: true);
        }
    }

    /// <summary>Exportieren › Text: the text of every page into a .txt file.</summary>
    public async Task ExportTextAsync()
    {
        var name = Path.ChangeExtension(Document.Title, ".txt");
        var file = await _window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Text exportieren",
            SuggestedFileName = name,
            DefaultExtension = "txt",
            FileTypeChoices = [new FilePickerFileType("Textdatei") { Patterns = ["*.txt"] }],
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            var text = string.Join("\n\f\n", Enumerable.Range(0, Document.PageCount).Select(page => Text(page)?.Text ?? ""));
            await File.WriteAllTextAsync(path, text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            _window.ShowMessage($"Text gespeichert: {path}", InfoSeverity.Success, isClosable: true, "Öffnen", () => Ui.OpenExternal(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _window.ShowMessage($"Der Text lässt sich nicht speichern: {exception.Message}", InfoSeverity.Error, isClosable: true);
        }
    }

    /// <summary>Writes a new PDF (made by <paramref name="create"/>) where the person chooses; offers to open it.</summary>
    private async Task SaveCopyAsync(string suggestedName, Func<byte[]> create, string what)
    {
        var file = await _window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Speichern unter",
            SuggestedFileName = suggestedName,
            DefaultExtension = "pdf",
            FileTypeChoices = [new FilePickerFileType("PDF-Dokument") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
        });
        if (file?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            await File.WriteAllBytesAsync(path, create());
            Log.Info($"A copy was written ({what})");
            _window.ShowMessage($"{what}: {Path.GetFileName(path)}", InfoSeverity.Success, isClosable: true, "Öffnen", () => _ = DocumentApplication.Instance.OpenFilesAsync([path]));
        }
        catch (Exception exception) when (exception is PdfException or IOException or UnauthorizedAccessException)
        {
            _window.ShowMessage($"Die Datei lässt sich nicht speichern: {exception.Message}", InfoSeverity.Error, isClosable: true);
        }
    }
}
