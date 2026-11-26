using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using MatDesktop;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Dialogs;

/// <summary>
/// A dialog of fields (Wasserzeichen, Seitenzahlen, Formularfeld …): the body, OK runs <c>apply</c> – the business layer's checks – and a
/// refusal shows at its field (<see cref="FormErrors"/>) or above the fields; the dialog stays open until it went through.
/// </summary>
public sealed class FormDialog : AppDialog
{
    private readonly Func<bool> _apply;
    private readonly InfoBar _message = new() { IsVisible = false, Margin = new Avalonia.Thickness(0, 0, 0, 10) };
    private readonly Control _body;

    public FormDialog(string title, double width, Control body, Func<bool> apply, string okText = "OK", string okIcon = "check")
        : base(title, width)
    {
        _apply = apply;
        _body = body;
        OkButton.Content = new IconLabel { Icon = okIcon, Text = okText };
        SetBody(new StackPanel { Children = { _message, body } });
    }

    /// <summary>Runs a check of the business layer; a refusal is shown, the dialog stays.</summary>
    public bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (BusinessException exception)
        {
            if (!FormErrors.ShowError(_body, exception.Field, exception.Message))
            {
                _message.Show(exception.Message, InfoSeverity.Error);
            }

            return false;
        }
    }

    /// <summary>True when the dialog was closed with its <see cref="AddRemove"/> button.</summary>
    public bool Removed { get; private set; }

    /// <summary>A destructive button after a gap ("Entfernen"): it closes the dialog as confirmed with <see cref="Removed"/> set – no checks run.</summary>
    public void AddRemove(string text)
    {
        var button = new Button { Content = new IconLabel { Icon = "trash", Text = text } }.Themed("MatButton.Danger");
        button.Click += (_, _) =>
        {
            Removed = true;
            CloseConfirmed();
        };
        AddAction(button, separated: true);
    }

    protected override bool Apply() => _apply();

    /// <summary>A labelled field that shows the refusals of <paramref name="field"/>.</summary>
    public static MatFormField FieldFor(string field, string label, Control control, string? hint = null)
    {
        var formField = new MatFormField { Label = label, Content = control, Hint = hint };
        FormErrors.SetField(formField, field);
        AutomationProperties.SetName(control, label);
        return formField;
    }
}

/// <summary>What a dialog of the page design decided: a value to set, or to remove what there is (<see cref="Remove"/>).</summary>
public sealed record DesignOutcome<T>(T? Value, bool Remove)
    where T : class
{
    public static DesignOutcome<T> Removing { get; } = new(null, true);
}

/// <summary>ThixPdf's small dialogs: each asks, checks through the business layer and returns the choice (null: Abbrechen).</summary>
public static class PdfDialogs
{
    /// <summary>Gehe zu Seite: a page number 1 … <paramref name="pageCount"/>; returns it 0-based.</summary>
    public static async Task<int?> GoToPageAsync(Window owner, int current, int pageCount)
    {
        var box = new NumericUpDown { Minimum = 1, Maximum = pageCount, Value = current + 1, FormatString = "0", Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        int? result = null;
        var dialog = new FormDialog("Gehe zu Seite", 380, FormDialog.FieldFor("Page", $"Seite (1–{pageCount})", box), () =>
        {
            result = (int)(box.Value ?? 1) - 1;
            return true;
        }, "Gehe zu", "arrow-right");
        return await dialog.ShowAsync(owner) ? result : null;
    }

    /// <summary>Seiten wählen (Extrahieren, Löschen …): "1-3, 5" checked by <see cref="PdfToolService.PagesOf"/>.</summary>
    public static async Task<IReadOnlyList<int>?> PagesAsync(Window owner, string title, string intro, int pageCount, string initial, string okText, string okIcon)
    {
        var box = new TextBox { Text = initial, Watermark = "z. B. 1-3, 5, 8-" };
        IReadOnlyList<int>? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = intro, TextWrapping = TextWrapping.Wrap }.Themed("MatText.Muted"),
                FormDialog.FieldFor("Pages", "Seiten", box, $"Leer: alle {pageCount} Seiten"),
            },
        };
        dialog = new FormDialog(title, 460, body, () => dialog!.Try(() => result = PdfToolService.PagesOf(box.Text, pageCount)), okText, okIcon);
        return await dialog.ShowAsync(owner) ? result : null;
    }

    /// <summary>Teilen: so many pages per new file.</summary>
    public static async Task<IReadOnlyList<IReadOnlyList<int>>?> SplitAsync(Window owner, int pageCount)
    {
        var box = new NumericUpDown { Minimum = 1, Maximum = Math.Max(1, pageCount - 1), Value = Math.Max(1, pageCount / 2), FormatString = "0", Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        IReadOnlyList<IReadOnlyList<int>>? parts = null;
        FormDialog? dialog = null;
        var body = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = $"Das Dokument hat {pageCount} Seiten. Jeder Teil wird ein eigenes PDF im selben Ordner.", TextWrapping = TextWrapping.Wrap }.Themed("MatText.Muted"),
                FormDialog.FieldFor("PagesPerPart", "Seiten je Teil", box),
            },
        };
        dialog = new FormDialog("Dokument teilen", 460, body, () => dialog!.Try(() => parts = PdfToolService.SplitParts((int)(box.Value ?? 1), pageCount)), "Teilen", "split-cells");
        return await dialog.ShowAsync(owner) ? parts : null;
    }

    /// <summary>The font families of watermark, header and footer as the dialogs name them (the order of <see cref="PdfFontFamily"/>).</summary>
    public static IReadOnlyList<string> FamilyNames { get; } = ["Helvetica", "Times", "Courier"];

    /// <summary>
    /// Wasserzeichen: the document's watermark (or a new one) to set or change, or – when it has one – to remove. Returns null for Abbrechen, the
    /// outcome otherwise (<see cref="DesignOutcome{T}.Remove"/> for Entfernen).
    /// </summary>
    public static async Task<DesignOutcome<PdfWatermark>?> WatermarkAsync(Window owner, WatermarkForm initial, int pageCount, bool canRemove)
    {
        var text = new TextBox { Text = initial.Text, MaxLength = PdfToolService.MaxWatermarkLength, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 34 };
        var family = new ComboBox { ItemsSource = FamilyNames, SelectedIndex = (int)initial.Family, MinWidth = 140 };
        var bold = new CheckBox { Content = "Fett", IsChecked = initial.Bold, VerticalAlignment = VerticalAlignment.Bottom };
        var size = new NumericUpDown { Minimum = 8, Maximum = 200, Value = (decimal)initial.FontSize, FormatString = "0", Width = 110 };
        var opacity = new NumericUpDown { Minimum = 5, Maximum = 100, Value = initial.OpacityPercent, FormatString = "0", Width = 110 };
        var rotation = new NumericUpDown { Minimum = -90, Maximum = 90, Value = (decimal)initial.Rotation, FormatString = "0", Width = 110 };
        var colorIndex = Math.Max(0, MarkupPalette.Ink.ToList().FindIndex(entry => string.Equals(entry.Color, initial.Color, StringComparison.OrdinalIgnoreCase)));
        var color = new ComboBox { ItemsSource = MarkupPalette.Ink.Select(entry => entry.Name).ToList(), SelectedIndex = colorIndex, MinWidth = 140 };
        var behind = new CheckBox { Content = "Hinter dem Inhalt der Seite", IsChecked = initial.BehindContent };
        var pages = new TextBox { Text = initial.Pages, Watermark = "Alle Seiten" };
        PdfWatermark? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                FormDialog.FieldFor("Text", "Text", text),
                Pair(FormDialog.FieldFor("Family", "Schrift", family), bold),
                Pair(FormDialog.FieldFor("FontSize", "Größe (pt)", size), FormDialog.FieldFor("Opacity", "Deckkraft (%)", opacity)),
                Pair(FormDialog.FieldFor("Rotation", "Winkel (°)", rotation), FormDialog.FieldFor("Color", "Farbe", color)),
                behind,
                FormDialog.FieldFor("Pages", "Seiten", pages, "Leer: alle Seiten, auch später eingefügte; sonst z. B. 1-3, 5"),
                new TextBlock { Text = "Das Wasserzeichen bleibt bearbeitbar: Ein Doppelklick darauf oder Bearbeiten › Wasserzeichen ändert oder entfernt es.", TextWrapping = TextWrapping.Wrap }.Themed("MatText.Faint"),
            },
        };
        dialog = new FormDialog("Wasserzeichen", 540, body, () => dialog!.Try(() => result = PageDesignService.ToWatermark(new WatermarkForm(
            text.Text ?? "", (PdfFontFamily)Math.Max(0, family.SelectedIndex), bold.IsChecked == true, (double)(size.Value ?? 72),
            MarkupPalette.Ink[Math.Max(0, color.SelectedIndex)].Color, (int)(opacity.Value ?? 25), (double)(rotation.Value ?? 45), behind.IsChecked == true, pages.Text ?? ""), pageCount)),
            canRemove ? "Übernehmen" : "Einfügen", "layers");
        if (canRemove)
        {
            dialog.AddRemove("Entfernen");
        }

        if (!await dialog.ShowAsync(owner))
        {
            return null;
        }

        return dialog.Removed ? DesignOutcome<PdfWatermark>.Removing : new DesignOutcome<PdfWatermark>(result, false);
    }

    /// <summary>Kopf- und Fußzeile: three texts above and three below ({page}, {pages}), their look, distance, first number and pages.</summary>
    public static async Task<DesignOutcome<PdfHeaderFooter>?> HeaderFooterAsync(Window owner, HeaderFooterForm initial, int pageCount, bool canRemove)
    {
        TextBox Slot(string value, string hint) => new() { Text = value, Watermark = hint };
        var headerLeft = Slot(initial.HeaderLeft, "Links");
        var headerCenter = Slot(initial.HeaderCenter, "Mitte");
        var headerRight = Slot(initial.HeaderRight, "Rechts");
        var footerLeft = Slot(initial.FooterLeft, "Links");
        var footerCenter = Slot(initial.FooterCenter, "Mitte");
        var footerRight = Slot(initial.FooterRight, "Rechts");
        var family = new ComboBox { ItemsSource = FamilyNames, SelectedIndex = (int)initial.Family, MinWidth = 140 };
        var size = new NumericUpDown { Minimum = 6, Maximum = 48, Value = (decimal)initial.FontSize, FormatString = "0", Width = 110 };
        var colorIndex = Math.Max(0, MarkupPalette.Ink.ToList().FindIndex(entry => string.Equals(entry.Color, initial.Color, StringComparison.OrdinalIgnoreCase)));
        var color = new ComboBox { ItemsSource = MarkupPalette.Ink.Select(entry => entry.Name).ToList(), SelectedIndex = colorIndex, MinWidth = 140 };
        var margin = new NumericUpDown { Minimum = 0, Maximum = 50, Value = (decimal)initial.MarginMillimetres, FormatString = "0.#", Increment = 1, Width = 110 };
        var first = new NumericUpDown { Minimum = 0, Maximum = 99999, Value = initial.FirstNumber, FormatString = "0", Width = 110 };
        var pages = new TextBox { Text = initial.Pages, Watermark = "Alle Seiten" };
        PdfHeaderFooter? result = null;
        FormDialog? dialog = null;

        // a click puts a field at the caret of the text box that had the keyboard last (default: the middle of the footer)
        var slots = new[] { headerLeft, headerCenter, headerRight, footerLeft, footerCenter, footerRight };
        var lastSlot = footerCenter;
        foreach (var slot in slots)
        {
            slot.GotFocus += (_, _) => lastSlot = slot;
        }

        Button Insert(string label, string field)
        {
            var button = new Button { Content = label }.Themed("MatButton.Ghost");
            button.Click += (_, _) =>
            {
                var caret = Math.Clamp(lastSlot.CaretIndex, 0, (lastSlot.Text ?? "").Length);
                lastSlot.Text = (lastSlot.Text ?? "").Insert(caret, field);
                lastSlot.CaretIndex = caret + field.Length;
                lastSlot.Focus();
            };
            return button;
        }

        var body = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                FormDialog.FieldFor("HeaderCenter", "Kopfzeile", Three(headerLeft, headerCenter, headerRight)),
                FormDialog.FieldFor("FooterCenter", "Fußzeile", Three(footerLeft, footerCenter, footerRight)),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Insert("Seitenzahl einfügen", "{page}"), Insert("Seitenanzahl einfügen", "{pages}") } },
                Pair(FormDialog.FieldFor("Family", "Schrift", family), FormDialog.FieldFor("FontSize", "Größe (pt)", size)),
                Pair(FormDialog.FieldFor("Color", "Farbe", color), FormDialog.FieldFor("Margin", "Abstand zum Rand (mm)", margin)),
                Pair(FormDialog.FieldFor("FirstNumber", "Erste Seitenzahl", first), FormDialog.FieldFor("Pages", "Seiten", pages, "Leer: alle Seiten")),
                new TextBlock { Text = "{page} wird zur Seitenzahl, {pages} zur Anzahl der Seiten. Kommen Seiten dazu oder fallen weg, zählt ThixPdf neu.", TextWrapping = TextWrapping.Wrap }.Themed("MatText.Faint"),
            },
        };
        dialog = new FormDialog("Kopf- und Fußzeile", 640, body, () => dialog!.Try(() => result = PageDesignService.ToHeaderFooter(new HeaderFooterForm(
            headerLeft.Text ?? "", headerCenter.Text ?? "", headerRight.Text ?? "", footerLeft.Text ?? "", footerCenter.Text ?? "", footerRight.Text ?? "",
            (PdfFontFamily)Math.Max(0, family.SelectedIndex), (double)(size.Value ?? 10), MarkupPalette.Ink[Math.Max(0, color.SelectedIndex)].Color,
            (double)(margin.Value ?? 10), (int)(first.Value ?? 1), pages.Text ?? ""), pageCount)),
            canRemove ? "Übernehmen" : "Einfügen", "footer");
        if (canRemove)
        {
            dialog.AddRemove("Entfernen");
        }

        if (!await dialog.ShowAsync(owner))
        {
            return null;
        }

        return dialog.Removed ? DesignOutcome<PdfHeaderFooter>.Removing : new DesignOutcome<PdfHeaderFooter>(result, false);

        static Grid Three(Control left, Control center, Control right)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
            grid.Children.Add(left);
            grid.Children.Add(Ui.Cell(center, 0, 2));
            grid.Children.Add(Ui.Cell(right, 0, 4));
            return grid;
        }
    }

    /// <summary>Feld › Eigenschaften: what the field is like apart from its place; <paramref name="apply"/> checks and writes (false keeps the dialog).</summary>
    public static async Task<bool> FieldPropertiesAsync(Window owner, PdfFormField field, Func<FieldPropertiesForm, bool> apply)
    {
        var initial = PageDesignService.FieldFormOf(field);
        var isRadio = field.Kind == PdfFormFieldKind.RadioButton;
        var name = new TextBox { Text = initial.Name };
        var tooltip = new TextBox { Text = initial.Tooltip, Watermark = "Erklärung beim Darüberfahren (optional)" };
        var required = new CheckBox { Content = "Pflichtfeld", IsChecked = initial.IsRequired };
        var readOnly = new CheckBox { Content = "Schreibgeschützt", IsChecked = initial.IsReadOnly };
        var fontSize = new NumericUpDown { Minimum = 0, Maximum = 72, Value = (decimal)initial.FontSize, FormatString = "0.#", Width = 110 };
        var maxLength = new NumericUpDown { Minimum = 0, Maximum = 10000, Value = initial.MaxLength, FormatString = "0", Width = 110 };
        var multiline = new CheckBox { Content = "Mehrere Zeilen", IsChecked = initial.IsMultiline };
        var options = new TextBox { Text = initial.Options, AcceptsReturn = true, Height = 96, TextWrapping = TextWrapping.Wrap, Watermark = "Eine Auswahl je Zeile" };
        var editable = new CheckBox { Content = "Eigene Eingabe erlauben", IsChecked = initial.IsEditable };
        var multiSelect = new CheckBox { Content = "Mehrfachauswahl", IsChecked = initial.IsMultiSelect };
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(FormDialog.FieldFor("Name", isRadio ? "Gruppe" : "Name", name, isRadio ? "Optionsfelder mit derselben Gruppe schließen sich gegenseitig aus" : "Eindeutig im Dokument, ohne Punkt"));
        if (field.Kind is PdfFormFieldKind.ComboBox or PdfFormFieldKind.ListBox)
        {
            body.Children.Add(FormDialog.FieldFor("Options", "Auswahl", options));
            body.Children.Add(field.Kind == PdfFormFieldKind.ComboBox ? editable : multiSelect);
        }

        if (field.Kind == PdfFormFieldKind.Text)
        {
            body.Children.Add(Pair(FormDialog.FieldFor("MaxLength", "Höchstens Zeichen (0: beliebig)", maxLength), multiline));
        }

        if (field.Kind is not (PdfFormFieldKind.CheckBox or PdfFormFieldKind.RadioButton or PdfFormFieldKind.Signature))
        {
            body.Children.Add(FormDialog.FieldFor("FontSize", "Schriftgröße (0: automatisch)", fontSize));
        }

        body.Children.Add(FormDialog.FieldFor("Tooltip", "Kurzinfo", tooltip));
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Children = { required, readOnly } });
        FormDialog? dialog = null;
        dialog = new FormDialog($"{KindTitle(field.Kind)} – Eigenschaften", 500, body, () => dialog!.Try(() =>
        {
            var form = new FieldPropertiesForm(name.Text ?? "", tooltip.Text ?? "", required.IsChecked == true, readOnly.IsChecked == true, (double)(fontSize.Value ?? 0),
                (int)(maxLength.Value ?? 0), multiline.IsChecked == true, options.Text ?? "", editable.IsChecked == true, multiSelect.IsChecked == true);
            if (!apply(form))
            {
                throw new BusinessException("Die Eigenschaften konnten nicht übernommen werden.");
            }
        }), "Übernehmen", "check");
        return await dialog.ShowAsync(owner);
    }

    private static string KindTitle(PdfFormFieldKind kind) => kind switch
    {
        PdfFormFieldKind.CheckBox => "Kontrollkästchen",
        PdfFormFieldKind.RadioButton => "Optionsfeld",
        PdfFormFieldKind.ComboBox => "Auswahlliste",
        PdfFormFieldKind.ListBox => "Listenfeld",
        PdfFormFieldKind.Signature => "Signaturfeld",
        PdfFormFieldKind.PushButton => "Schaltfläche",
        _ => "Textfeld",
    };

    /// <summary>Bearbeiten › Seitenzahlen: one place of the header and footer (the other texts stay).</summary>
    public static async Task<PageNumberSettings?> PageNumbersAsync(Window owner, int pageCount)
    {
        var format = new TextBox { Text = "Seite {page} von {pages}" };
        var position = new ComboBox
        {
            ItemsSource = new[] { "Oben links", "Oben Mitte", "Oben rechts", "Unten links", "Unten Mitte", "Unten rechts" },
            SelectedIndex = 4,
            MinWidth = 170,
        };
        var size = new NumericUpDown { Minimum = 6, Maximum = 48, Value = 10, FormatString = "0", Width = 110 };
        var pages = new TextBox { Watermark = "Alle Seiten" };
        PageNumberSettings? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                FormDialog.FieldFor("Format", "Format", format, "{page} = Seitenzahl, {pages} = Anzahl der Seiten"),
                Pair(FormDialog.FieldFor("Position", "Position", position), FormDialog.FieldFor("FontSize", "Größe (pt)", size)),
                FormDialog.FieldFor("Pages", "Seiten", pages, "Leer: alle Seiten; sonst z. B. 2-"),
            },
        };
        dialog = new FormDialog("Seitenzahlen", 500, body, () => dialog!.Try(() => result = PdfToolService.Check(new PageNumberSettings(
            format.Text ?? "", (PdfPagePosition)Math.Max(0, position.SelectedIndex), (double)(size.Value ?? 10), pages.Text ?? ""), pageCount)), "Einfügen", "page-number");
        return await dialog.ShowAsync(owner) ? result : null;
    }

    /// <summary>Formular › a new field: name (suggested), the choices of a list, required, tooltip.</summary>
    public static async Task<FieldSettings?> FieldAsync(Window owner, PdfNewFieldKind kind, IReadOnlyList<string> existingNames, Func<FieldSettings, bool> check)
    {
        var isRadio = kind == PdfNewFieldKind.RadioButton;
        var name = new TextBox { Text = isRadio ? existingNames.LastOrDefault(candidate => candidate.StartsWith("Optionsgruppe", StringComparison.Ordinal)) ?? PdfToolService.SuggestFieldName(kind, existingNames) : PdfToolService.SuggestFieldName(kind, existingNames) };
        var options = new TextBox { AcceptsReturn = true, Height = 96, TextWrapping = TextWrapping.Wrap, Watermark = "Eine Auswahl je Zeile" };
        var value = new TextBox { Watermark = isRadio ? "z. B. Ja" : "Leer lassen" };
        var required = new CheckBox { Content = "Pflichtfeld" };
        var tooltip = new TextBox { Watermark = "Erklärung beim Darüberfahren (optional)" };
        var hasOptions = kind is PdfNewFieldKind.ComboBox or PdfNewFieldKind.ListBox;
        var hasValue = kind is PdfNewFieldKind.Text or PdfNewFieldKind.MultilineText or PdfNewFieldKind.RadioButton;
        FieldSettings? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(FormDialog.FieldFor("Name", isRadio ? "Gruppe" : "Name", name, isRadio ? "Optionsfelder mit derselben Gruppe schließen sich gegenseitig aus" : "Eindeutig im Dokument, ohne Punkt"));
        if (hasOptions)
        {
            body.Children.Add(FormDialog.FieldFor("Options", "Auswahl", options));
        }

        if (hasValue)
        {
            body.Children.Add(FormDialog.FieldFor("DefaultValue", isRadio ? "Wert dieser Option" : "Vorgabewert", value));
        }

        body.Children.Add(FormDialog.FieldFor("Tooltip", "Kurzinfo", tooltip));
        body.Children.Add(required);
        dialog = new FormDialog(FieldTitle(kind), 480, body, () =>
        {
            var settings = new FieldSettings(kind, name.Text ?? "", options.Text ?? "", required.IsChecked == true, tooltip.Text ?? "", value.Text ?? "");
            return dialog!.Try(() =>
            {
                if (!check(settings))
                {
                    throw new BusinessException("Das Feld konnte nicht angelegt werden.");
                }

                result = settings;
            });
        }, "Feld anlegen", "plus");
        return await dialog.ShowAsync(owner) ? result : null;
    }

    public static string FieldTitle(PdfNewFieldKind kind) => kind switch
    {
        PdfNewFieldKind.MultilineText => "Mehrzeiliges Textfeld",
        PdfNewFieldKind.CheckBox => "Kontrollkästchen",
        PdfNewFieldKind.RadioButton => "Optionsfeld",
        PdfNewFieldKind.ComboBox => "Auswahlliste",
        PdfNewFieldKind.ListBox => "Listenfeld",
        PdfNewFieldKind.Signature => "Signaturfeld",
        PdfNewFieldKind.PushButton => "Schaltfläche",
        _ => "Textfeld",
    };

    /// <summary>Datei › Eigenschaften: title, author, subject, keywords (and what the file says about itself).</summary>
    public static async Task<PdfMetadata?> PropertiesAsync(Window owner, PdfMetadata metadata, IReadOnlyList<(string Label, string Value)> facts)
    {
        var title = new TextBox { Text = metadata.Title ?? "" };
        var author = new TextBox { Text = metadata.Author ?? "" };
        var subject = new TextBox { Text = metadata.Subject ?? "" };
        var keywords = new TextBox { Text = metadata.Keywords ?? "" };
        var factsPanel = new StackPanel { Spacing = 4, Margin = new Avalonia.Thickness(0, 6, 0, 0) };
        foreach (var (label, value) in facts)
        {
            factsPanel.Children.Add(new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("150,*"),
                Children = { new TextBlock { Text = label }.Themed("MatText.Muted"), Ui.Cell(new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap }, 0, 1) },
            });
        }

        PdfMetadata? result = null;
        var body = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                FormDialog.FieldFor("Title", "Titel", title),
                FormDialog.FieldFor("Author", "Autor", author),
                FormDialog.FieldFor("Subject", "Thema", subject),
                FormDialog.FieldFor("Keywords", "Stichwörter", keywords),
                factsPanel,
            },
        };
        var dialog = new FormDialog("Dokumenteigenschaften", 560, body, () =>
        {
            result = metadata with { Title = title.Text?.Trim(), Author = author.Text?.Trim(), Subject = subject.Text?.Trim(), Keywords = keywords.Text?.Trim() };
            return true;
        }, "Übernehmen");
        return await dialog.ShowAsync(owner) ? result : null;
    }

    /// <summary>Schützen › Digital signieren: the certificate, its password, reason and place, visible or not.</summary>
    public static async Task<DigitalSignatureSettings?> DigitalSignatureAsync(Window owner)
    {
        var file = new TextBox { IsReadOnly = true, Watermark = "Kein Zertifikat gewählt" };
        var choose = Ui.Button("folder-open", "Wählen …");
        var password = new TextBox { PasswordChar = '•' };
        var reason = new TextBox { Text = "Ich bin der Verfasser dieses Dokuments" };
        var location = new TextBox();
        var visible = new CheckBox { Content = "Sichtbar auf der Seite (danach die Stelle anklicken)", IsChecked = true };
        choose.Click += async (_, _) =>
        {
            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Zertifikat wählen",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Zertifikat mit privatem Schlüssel (.pfx, .p12)") { Patterns = ["*.pfx", "*.p12"] }],
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            {
                file.Text = path;
            }
        };
        DigitalSignatureSettings? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Eine digitale Signatur mit Ihrem Zertifikat beweist, wer unterschrieben hat und dass das PDF danach nicht verändert wurde. Sie wird beim Signieren gespeichert.", TextWrapping = TextWrapping.Wrap }.Themed("MatText.Muted"),
                FormDialog.FieldFor("Certificate", "Zertifikat", new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { file, Ui.Cell(choose, 0, 1) } }),
                FormDialog.FieldFor("Password", "Kennwort des Zertifikats", password),
                Pair(FormDialog.FieldFor("Reason", "Grund", reason), FormDialog.FieldFor("Location", "Ort", location)),
                visible,
            },
        };
        choose.Margin = new Avalonia.Thickness(8, 0, 0, 0);
        dialog = new FormDialog("Digital signieren", 560, body, () => dialog!.Try(() => result = PdfToolService.Check(new DigitalSignatureSettings(
            file.Text ?? "", password.Text ?? "", reason.Text ?? "", location.Text ?? "", visible.IsChecked == true))), "Weiter", "arrow-right");
        return await dialog.ShowAsync(owner) ? result : null;
    }

    /// <summary>
    /// A signature drawn for this moment (no saved one yet, or the policy forbids keeping one): the pad, and – when allowed – "Für später
    /// speichern" (on), which saves it through the business layer.
    /// </summary>
    public static async Task<SavedSignature?> DrawSignatureAsync(Window owner, SignatureUse use)
    {
        var pad = new SignaturePad { Height = 180, AspectRatio = use == SignatureUse.Initials ? 1.6 : 3 };
        var ink = new ComboBox { ItemsSource = SignatureInks.All.Select(entry => entry.Name).ToList(), SelectedIndex = 0, MinWidth = 130 };
        ink.SelectionChanged += (_, _) => pad.Ink = SignatureInks.All[Math.Max(0, ink.SelectedIndex)].Color;
        var clear = Ui.Button("x", "Leeren");
        clear.Click += (_, _) => pad.Clear();
        var keep = new CheckBox { Content = "Für später speichern (Datei › Signaturen)", IsChecked = SignatureService.IsAllowed, IsVisible = SignatureService.IsAllowed };
        SavedSignature? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                FormDialog.FieldFor("Strokes", use == SignatureUse.Initials ? "Ihr Kürzel" : "Ihre Unterschrift",
                    new Border { Child = pad, CornerRadius = new Avalonia.CornerRadius(10), BorderThickness = new Avalonia.Thickness(1) }
                        .Use(Border.BackgroundProperty, "Mat.Surface").Use(Border.BorderBrushProperty, "Mat.Border")),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new TextBlock { Text = "Tinte", VerticalAlignment = VerticalAlignment.Center }, ink, clear } },
                keep,
            },
        };
        dialog = new FormDialog(use == SignatureUse.Initials ? "Kürzel zeichnen" : "Unterschrift zeichnen", 640, body, () => dialog!.Try(() =>
        {
            var signature = SignatureService.Check(SignatureService.CreateNew(use, SignatureKind.Drawn) with
            {
                Strokes = pad.Strokes,
                Color = SignatureInks.All[Math.Max(0, ink.SelectedIndex)].Color,
            });
            result = keep.IsChecked == true ? SignatureService.Save(signature) : signature;
        }), "Platzieren", "edit");
        return await dialog.ShowAsync(owner) ? result : null;
    }

    private static Grid Pair(Control left, Control right) => FormFields.Pair(left, right);
}
