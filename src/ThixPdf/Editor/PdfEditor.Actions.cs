using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;
using ThixPdf.Dialogs;
using ThixPdf.Pdf;

namespace ThixPdf.Editor;

/// <summary>What the tools and the ribbon do to the PDF: place, sign, redact, crop, create fields, and the page and document tools.</summary>
public sealed partial class PdfEditor
{
    private DigitalSignatureSettings? _pendingDigitalSignature;
    private SavedSignature? _oneTimeSignature;

    /// <summary>A signature drawn for this document only (not saved): the next click places it.</summary>
    public void PlaceOnNextClick(SavedSignature signature)
    {
        SignatureId = null;
        Tool = signature.Use == SignatureUse.Initials ? EditorTool.Initials : EditorTool.Signature;
        _oneTimeSignature = signature;
    }

    // ===== Placing =====

    private async Task PlaceAsync(int page, PdfPoint point)
    {
        switch (_tool)
        {
            case EditorTool.Stamp:
                PlaceStamp(page, point);
                break;
            case EditorTool.Signature:
                await PlaceSignatureAsync(page, point, SignatureUse.Signature);
                break;
            case EditorTool.Initials:
                await PlaceSignatureAsync(page, point, SignatureUse.Initials);
                break;
            case EditorTool.Check or EditorTool.Cross:
                PlaceMark(page, point, _tool == EditorTool.Check);
                break;
            case EditorTool.Date:
                var size = FontSize;
                var date = PdfToolService.Today(AppClock.Now);
                var color = InkColor;
                var rect = ClampToPage(page, new PdfRect(point.X, point.Y - size, size * 6.2, size * 1.6));
                Edit("Datum", file => file.AddTextBox(page, rect, date, size, ToPdfColor(color), null, Author), [page]);
                break;
            case EditorTool.Image:
                await PlaceImageAsync(page, point);
                break;
        }
    }

    /// <summary>The chosen stamp (or the first one) with your name and the date, centred on <paramref name="point"/>.</summary>
    public void PlaceStamp(int page, PdfPoint point)
    {
        var stamp = (StampId is { } id ? StampService.Find(id) : null) ?? StampService.List().FirstOrDefault();
        if (stamp is null)
        {
            _window.ShowMessage("Es gibt keinen Stempel. Legen Sie einen an unter Datei › Stempel.", InfoSeverity.Info, isClosable: true);
            return;
        }

        var subtext = StampService.FormatSubtext(stamp.Subtext, Author, AppClock.Now);
        var (png, size) = LibraryPictures.StampPng(stamp, subtext);
        var rect = ClampToPage(page, new PdfRect(point.X - size.Width / 2, point.Y - size.Height / 2, size.Width, size.Height));
        if (Edit($"Stempel {stamp.Text}", file => file.AddImageStamp(page, rect, PdfImage.FromEncoded(png), PdfStampKind.Stamp, stamp.Text, Author), [page]))
        {
            SelectLastAnnotation(page);
        }
    }

    /// <summary>
    /// A signature (the chosen one, else the default of its use; none saved yet: drawn now) placed centred on <paramref name="point"/>: drawn
    /// ones as vector lines, typed and pictures as an image.
    /// </summary>
    public async Task PlaceSignatureAsync(int page, PdfPoint point, SignatureUse use)
    {
        var signature = _oneTimeSignature is { } once && once.Use == use
            ? once
            : (SignatureId is { } id ? SignatureService.Find(id) : null) is { } chosen && chosen.Use == use ? chosen : SignatureService.DefaultOf(use);
        _oneTimeSignature = null;
        signature ??= await PdfDialogs.DrawSignatureAsync(_window, use);
        if (signature is null)
        {
            return;
        }

        var width = use == SignatureUse.Initials ? 60 : 150;
        var height = width / signature.AspectRatio;
        var rect = ClampToPage(page, new PdfRect(point.X - width / 2.0, point.Y - height / 2, width, height));
        if (PlaceSignature(page, rect, signature))
        {
            SelectLastAnnotation(page);
            Tool = EditorTool.Select;
        }
    }

    /// <summary>Puts <paramref name="signature"/> into <paramref name="rect"/> of a page (one undo step).</summary>
    public bool PlaceSignature(int page, PdfRect rect, SavedSignature signature)
    {
        var name = signature.Name;
        if (signature.Kind == SignatureKind.Drawn)
        {
            var strokes = signature.Strokes.Select(stroke => (IReadOnlyList<PdfPoint>)[.. stroke.Select(point => new PdfPoint(point.X, point.Y))]).ToList();
            var width = signature.StrokeWidth * rect.Height / 40;
            return Edit("Signatur", file => file.AddVectorStamp(page, rect, strokes, ToPdfColor(signature.Color), width, PdfStampKind.Signature, name, Author), [page]);
        }

        var png = signature.ImageBase64 is { Length: > 0 } image ? SignatureService.DecodeImage(image) : LibraryPictures.TypedSignaturePng(signature);
        return Edit("Signatur", file => file.AddImageStamp(page, rect, PdfImage.FromEncoded(png), PdfStampKind.Signature, name, Author), [page]);
    }

    /// <summary>✓ or ✗ (Ausfüllen &amp; Signieren): two vector strokes in the ink, 12 pt, centred on the point.</summary>
    private void PlaceMark(int page, PdfPoint point, bool isCheck)
    {
        const double size = 12;
        var x = point.X - size / 2;
        var y = point.Y - size / 2;
        IReadOnlyList<IReadOnlyList<PdfPoint>> strokes = isCheck
            ? [[new(x, y + size * 0.55), new(x + size * 0.38, y + size * 0.92), new(x + size, y + size * 0.08)]]
            : [[new(x, y), new(x + size, y + size)], [new(x + size, y), new(x, y + size)]];
        var color = InkColor;
        Edit(isCheck ? "Häkchen" : "Kreuz", file => file.AddInk(page, strokes, ToPdfColor(color), 1.8, Author), [page]);
    }

    /// <summary>Ein Bild: chosen in the system's dialog, placed at its natural size (at most half the page wide), movable like a stamp.</summary>
    private async Task PlaceImageAsync(int page, PdfPoint point)
    {
        var files = await _window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Bild einfügen",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Bilder") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp"] }],
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            var image = PdfImage.FromEncoded(await File.ReadAllBytesAsync(path));
            var info = Document.PageInfo(page);
            var width = Math.Min(image.Width * 72 / Math.Max(72, image.DpiX), info.Width / 2);
            var height = width * image.Height / Math.Max(1, image.Width);
            var rect = ClampToPage(page, new PdfRect(point.X - width / 2, point.Y - height / 2, width, height));
            if (Edit("Bild einfügen", file => file.AddImageStamp(page, rect, image, PdfStampKind.Image, Path.GetFileName(path), Author), [page]))
            {
                SelectLastAnnotation(page);
                Tool = EditorTool.Select;
            }
        }
        catch (Exception exception) when (exception is PdfException or IOException)
        {
            _window.ShowMessage($"Das Bild lässt sich nicht einfügen: {exception.Message}", InfoSeverity.Error, isClosable: true);
        }
    }

    private void SelectLastAnnotation(int page)
    {
        if (Annotations(page).LastOrDefault() is { } last)
        {
            SelectAnnotation(new AnnotationRef(page, last.Index));
        }
    }

    // ===== Redact, crop =====

    private async Task RedactAsync(int page, PdfRect area)
    {
        if (!await QuestionDialog.ConfirmAsync(_window, "Bereich schwärzen?",
                "Text, Bilder und Linien in diesem Bereich werden aus der Seite entfernt und durch einen schwarzen Balken ersetzt. Nach dem Speichern lässt sich das nicht mehr rückgängig machen.",
                "Schwärzen", isDestructive: true))
        {
            return;
        }

        Edit("Schwärzen", file => file.Redact(page, area), [page]);
    }

    private async Task CropAsync(int page, PdfRect area)
    {
        var pages = await PdfDialogs.PagesAsync(_window, "Seiten zuschneiden", "Der aufgezogene Bereich bleibt von diesen Seiten sichtbar; der Rest wird ausgeblendet (nicht gelöscht).",
            Document.PageCount, (page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), "Zuschneiden", "crop");
        if (pages is null)
        {
            return;
        }

        Edit("Zuschneiden", file =>
        {
            foreach (var index in pages)
            {
                file.SetCropBox(index, area);
            }
        }, pages, structure: true);
        Tool = EditorTool.Select;
    }

    // ===== Form fields =====

    private static PdfNewFieldKind FieldKindOf(EditorTool tool) => tool switch
    {
        EditorTool.FieldMultiline => PdfNewFieldKind.MultilineText,
        EditorTool.FieldCheckBox => PdfNewFieldKind.CheckBox,
        EditorTool.FieldRadio => PdfNewFieldKind.RadioButton,
        EditorTool.FieldCombo => PdfNewFieldKind.ComboBox,
        EditorTool.FieldList => PdfNewFieldKind.ListBox,
        EditorTool.FieldSignature => PdfNewFieldKind.Signature,
        _ => PdfNewFieldKind.Text,
    };

    /// <summary>All field names of the document (for unique names).</summary>
    public IReadOnlyList<string> FieldNames() =>
        [.. Enumerable.Range(0, Document.PageCount).SelectMany(FormFields).Select(field => field.Name).Distinct(StringComparer.Ordinal)];

    private async Task CreateFieldAsync(int page, PdfRect rect, EditorTool tool)
    {
        var kind = FieldKindOf(tool);
        var names = FieldNames();
        await PdfDialogs.FieldAsync(_window, kind, names, settings =>
        {
            var field = PdfToolService.ToNewField(settings, page, rect, names);
            return Transform(PdfDialogs.FieldTitle(kind), bytes => PdfDocumentTools.AddFormField(bytes, field));
        });
    }

    /// <summary>Deletes the form field under the selection of the side bar (Formular › Feld löschen).</summary>
    public async Task RemoveFieldAsync(string name)
    {
        if (!await QuestionDialog.ConfirmAsync(_window, "Feld löschen?", $"Das Formularfeld „{name}“ und sein Wert werden entfernt.", "Löschen", isDestructive: true))
        {
            return;
        }

        Transform("Feld löschen", bytes => PdfDocumentTools.RemoveFormField(bytes, name));
    }

    /// <summary>A signature field: the default signature goes into it (none saved: drawn now).</summary>
    private async Task SignIntoFieldAsync(int page, PdfFormField field)
    {
        var signature = SignatureService.DefaultOf(SignatureUse.Signature) ?? await PdfDialogs.DrawSignatureAsync(_window, SignatureUse.Signature);
        if (signature is null)
        {
            return;
        }

        var box = field.Rect;
        var width = Math.Min(box.Width, box.Height * signature.AspectRatio);
        var height = width / signature.AspectRatio;
        PlaceSignature(page, new PdfRect(box.X + (box.Width - width) / 2, box.Y + (box.Height - height) / 2, width, height), signature);
    }

    // ===== Digital signature =====

    /// <summary>
    /// Schützen › Digital signieren: certificate, password, reason; visible signatures ask for a place by the next drag of a rectangle. The
    /// document is saved signed at once (a signature must be the last change before the file is written).
    /// </summary>
    public async Task SignDigitallyAsync()
    {
        if (await PdfDialogs.DigitalSignatureAsync(_window) is not { } settings)
        {
            return;
        }

        if (!settings.IsVisible)
        {
            await ApplyDigitalSignatureAsync(settings, _currentPage, PdfRect.Empty);
            return;
        }

        _pendingDigitalSignature = settings;
        _window.ShowMessage("Ziehen Sie jetzt das Feld auf, in dem die Signatur sichtbar sein soll.", InfoSeverity.Info, isClosable: true);
        Tool = EditorTool.FieldSignature;
    }

    private async Task ApplyDigitalSignatureAsync(DigitalSignatureSettings settings, int page, PdfRect rect)
    {
        _pendingDigitalSignature = null;
        PdfDigitalSignatureRequest request;
        try
        {
            request = new PdfDigitalSignatureRequest
            {
                Certificate = await File.ReadAllBytesAsync(settings.CertificateFile),
                CertificatePassword = settings.Password,
                PageIndex = page,
                Rect = rect,
                Reason = settings.Reason,
                Location = settings.Location,
                ContactInfo = Author,
            };
        }
        catch (IOException exception)
        {
            _window.ShowMessage($"Das Zertifikat lässt sich nicht lesen: {exception.Message}", InfoSeverity.Error, isClosable: true);
            return;
        }

        if (Transform("Digital signieren", bytes => PdfDocumentTools.SignDigitally(bytes, request)))
        {
            await _window.SaveAsync();
            _window.ShowMessage("Das PDF ist digital signiert und gespeichert. Jede weitere Änderung wird angehängt, die Signatur bleibt prüfbar.", InfoSeverity.Success, isClosable: true);
        }
    }
}
