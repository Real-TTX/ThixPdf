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
        var dialog = new FormDialog(T("Gehe zu Seite", "Go to page"), 380, FormDialog.FieldFor("Page", F("Seite (1–{0})", "Page (1–{0})", pageCount), box), () =>
        {
            result = (int)(box.Value ?? 1) - 1;
            return true;
        }, T("Gehe zu", "Go to"), "arrow-right");
        return await dialog.ShowAsync(owner) ? result : null;
    }

    /// <summary>Seiten wählen (Extrahieren, Löschen …): "1-3, 5" checked by <see cref="PdfToolService.PagesOf"/>.</summary>
    public static async Task<IReadOnlyList<int>?> PagesAsync(Window owner, string title, string intro, int pageCount, string initial, string okText, string okIcon)
    {
        var box = new TextBox { Text = initial, Watermark = T("z. B. 1-3, 5, 8-", "e.g. 1-3, 5, 8-") };
        IReadOnlyList<int>? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = intro, TextWrapping = TextWrapping.Wrap }.Themed("MatText.Muted"),
                FormDialog.FieldFor("Pages", T("Seiten", "Pages"), box, F("Leer: alle {0} Seiten", "Empty: all {0} pages", pageCount)),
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
                new TextBlock { Text = F("Das Dokument hat {0} Seiten. Jeder Teil wird ein eigenes PDF im selben Ordner.", "The document has {0} pages. Each part becomes a PDF of its own in the same folder.", pageCount), TextWrapping = TextWrapping.Wrap }.Themed("MatText.Muted"),
                FormDialog.FieldFor("PagesPerPart", T("Seiten je Teil", "Pages per part"), box),
            },
        };
        dialog = new FormDialog(T("Dokument teilen", "Split document"), 460, body, () => dialog!.Try(() => parts = PdfToolService.SplitParts((int)(box.Value ?? 1), pageCount)), T("Teilen", "Split"), "split-cells");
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
        var bold = new CheckBox { Content = T("Fett", "Bold"), IsChecked = initial.Bold, VerticalAlignment = VerticalAlignment.Bottom };
        var size = new NumericUpDown { Minimum = 8, Maximum = 200, Value = (decimal)initial.FontSize, FormatString = "0", Width = 110 };
        var opacity = new NumericUpDown { Minimum = 5, Maximum = 100, Value = initial.OpacityPercent, FormatString = "0", Width = 110 };
        var rotation = new NumericUpDown { Minimum = -90, Maximum = 90, Value = (decimal)initial.Rotation, FormatString = "0", Width = 110 };
        var colorIndex = Math.Max(0, MarkupPalette.Ink.ToList().FindIndex(entry => string.Equals(entry.Color, initial.Color, StringComparison.OrdinalIgnoreCase)));
        var color = new ComboBox { ItemsSource = MarkupPalette.Ink.Select(entry => entry.Name).ToList(), SelectedIndex = colorIndex, MinWidth = 140 };
        var behind = new CheckBox { Content = T("Hinter dem Inhalt der Seite", "Behind the page content"), IsChecked = initial.BehindContent };
        var pages = new TextBox { Text = initial.Pages, Watermark = T("Alle Seiten", "All pages") };
        PdfWatermark? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                FormDialog.FieldFor("Text", T("Text", "Text"), text),
                Pair(FormDialog.FieldFor("Family", T("Schrift", "Font"), family), bold),
                Pair(FormDialog.FieldFor("FontSize", T("Größe (pt)", "Size (pt)"), size), FormDialog.FieldFor("Opacity", T("Deckkraft (%)", "Opacity (%)"), opacity)),
                Pair(FormDialog.FieldFor("Rotation", T("Winkel (°)", "Angle (°)"), rotation), FormDialog.FieldFor("Color", T("Farbe", "Color"), color)),
                behind,
                FormDialog.FieldFor("Pages", T("Seiten", "Pages"), pages, T("Leer: alle Seiten, auch später eingefügte; sonst z. B. 1-3, 5", "Empty: all pages, including ones inserted later; otherwise e.g. 1-3, 5")),
                new TextBlock { Text = T("Das Wasserzeichen bleibt bearbeitbar: Ein Doppelklick darauf oder Bearbeiten › Wasserzeichen ändert oder entfernt es.", "The watermark stays editable: a double-click on it or Edit › Watermark changes or removes it."), TextWrapping = TextWrapping.Wrap }.Themed("MatText.Faint"),
            },
        };
        dialog = new FormDialog(T("Wasserzeichen", "Watermark"), 540, body, () => dialog!.Try(() => result = PageDesignService.ToWatermark(new WatermarkForm(
            text.Text ?? "", (PdfFontFamily)Math.Max(0, family.SelectedIndex), bold.IsChecked == true, (double)(size.Value ?? 72),
            MarkupPalette.Ink[Math.Max(0, color.SelectedIndex)].Color, (int)(opacity.Value ?? 25), (double)(rotation.Value ?? 45), behind.IsChecked == true, pages.Text ?? ""), pageCount)),
            canRemove ? T("Übernehmen", "Apply") : T("Einfügen", "Insert"), "layers");
        if (canRemove)
        {
            dialog.AddRemove(T("Entfernen", "Remove"));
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
        var headerLeft = Slot(initial.HeaderLeft, T("Links", "Left"));
        var headerCenter = Slot(initial.HeaderCenter, T("Mitte", "Center"));
        var headerRight = Slot(initial.HeaderRight, T("Rechts", "Right"));
        var footerLeft = Slot(initial.FooterLeft, T("Links", "Left"));
        var footerCenter = Slot(initial.FooterCenter, T("Mitte", "Center"));
        var footerRight = Slot(initial.FooterRight, T("Rechts", "Right"));
        var family = new ComboBox { ItemsSource = FamilyNames, SelectedIndex = (int)initial.Family, MinWidth = 140 };
        var size = new NumericUpDown { Minimum = 6, Maximum = 48, Value = (decimal)initial.FontSize, FormatString = "0", Width = 110 };
        var colorIndex = Math.Max(0, MarkupPalette.Ink.ToList().FindIndex(entry => string.Equals(entry.Color, initial.Color, StringComparison.OrdinalIgnoreCase)));
        var color = new ComboBox { ItemsSource = MarkupPalette.Ink.Select(entry => entry.Name).ToList(), SelectedIndex = colorIndex, MinWidth = 140 };
        var margin = new NumericUpDown { Minimum = 0, Maximum = 50, Value = (decimal)initial.MarginMillimetres, FormatString = "0.#", Increment = 1, Width = 110 };
        var first = new NumericUpDown { Minimum = 0, Maximum = 99999, Value = initial.FirstNumber, FormatString = "0", Width = 110 };
        var pages = new TextBox { Text = initial.Pages, Watermark = T("Alle Seiten", "All pages") };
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
                FormDialog.FieldFor("HeaderCenter", T("Kopfzeile", "Header"), Three(headerLeft, headerCenter, headerRight)),
                FormDialog.FieldFor("FooterCenter", T("Fußzeile", "Footer"), Three(footerLeft, footerCenter, footerRight)),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Insert(T("Seitenzahl einfügen", "Insert page number"), "{page}"), Insert(T("Seitenanzahl einfügen", "Insert page count"), "{pages}") } },
                Pair(FormDialog.FieldFor("Family", T("Schrift", "Font"), family), FormDialog.FieldFor("FontSize", T("Größe (pt)", "Size (pt)"), size)),
                Pair(FormDialog.FieldFor("Color", T("Farbe", "Color"), color), FormDialog.FieldFor("Margin", T("Abstand zum Rand (mm)", "Distance from the edge (mm)"), margin)),
                Pair(FormDialog.FieldFor("FirstNumber", T("Erste Seitenzahl", "First page number"), first), FormDialog.FieldFor("Pages", T("Seiten", "Pages"), pages, T("Leer: alle Seiten", "Empty: all pages"))),
                new TextBlock { Text = T("{page} wird zur Seitenzahl, {pages} zur Anzahl der Seiten. Kommen Seiten dazu oder fallen weg, zählt ThixPdf neu.", "{page} becomes the page number, {pages} the number of pages. When pages are added or removed, ThixPdf counts again."), TextWrapping = TextWrapping.Wrap }.Themed("MatText.Faint"),
            },
        };
        dialog = new FormDialog(T("Kopf- und Fußzeile", "Header and footer"), 640, body, () => dialog!.Try(() => result = PageDesignService.ToHeaderFooter(new HeaderFooterForm(
            headerLeft.Text ?? "", headerCenter.Text ?? "", headerRight.Text ?? "", footerLeft.Text ?? "", footerCenter.Text ?? "", footerRight.Text ?? "",
            (PdfFontFamily)Math.Max(0, family.SelectedIndex), (double)(size.Value ?? 10), MarkupPalette.Ink[Math.Max(0, color.SelectedIndex)].Color,
            (double)(margin.Value ?? 10), (int)(first.Value ?? 1), pages.Text ?? ""), pageCount)),
            canRemove ? T("Übernehmen", "Apply") : T("Einfügen", "Insert"), "footer");
        if (canRemove)
        {
            dialog.AddRemove(T("Entfernen", "Remove"));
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
        var tooltip = new TextBox { Text = initial.Tooltip, Watermark = T("Erklärung beim Darüberfahren (optional)", "Explanation on hover (optional)") };
        var required = new CheckBox { Content = T("Pflichtfeld", "Required"), IsChecked = initial.IsRequired };
        var readOnly = new CheckBox { Content = T("Schreibgeschützt", "Read only"), IsChecked = initial.IsReadOnly };
        var fontSize = new NumericUpDown { Minimum = 0, Maximum = 72, Value = (decimal)initial.FontSize, FormatString = "0.#", Width = 110 };
        var maxLength = new NumericUpDown { Minimum = 0, Maximum = 10000, Value = initial.MaxLength, FormatString = "0", Width = 110 };
        var multiline = new CheckBox { Content = T("Mehrere Zeilen", "Multiple lines"), IsChecked = initial.IsMultiline };
        var options = new TextBox { Text = initial.Options, AcceptsReturn = true, Height = 96, TextWrapping = TextWrapping.Wrap, Watermark = T("Eine Auswahl je Zeile", "One choice per line") };
        var editable = new CheckBox { Content = T("Eigene Eingabe erlauben", "Allow custom entry"), IsChecked = initial.IsEditable };
        var multiSelect = new CheckBox { Content = T("Mehrfachauswahl", "Multiple selection"), IsChecked = initial.IsMultiSelect };
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(FormDialog.FieldFor("Name", isRadio ? T("Gruppe", "Group") : T("Name", "Name"), name, isRadio ? T("Optionsfelder mit derselben Gruppe schließen sich gegenseitig aus", "Radio buttons of the same group exclude each other") : T("Eindeutig im Dokument, ohne Punkt", "Unique in the document, without a period")));
        if (field.Kind is PdfFormFieldKind.ComboBox or PdfFormFieldKind.ListBox)
        {
            body.Children.Add(FormDialog.FieldFor("Options", T("Auswahl", "Choices"), options));
            body.Children.Add(field.Kind == PdfFormFieldKind.ComboBox ? editable : multiSelect);
        }

        if (field.Kind == PdfFormFieldKind.Text)
        {
            body.Children.Add(Pair(FormDialog.FieldFor("MaxLength", T("Höchstens Zeichen (0: beliebig)", "Maximum characters (0: any)"), maxLength), multiline));
        }

        if (field.Kind is not (PdfFormFieldKind.CheckBox or PdfFormFieldKind.RadioButton or PdfFormFieldKind.Signature))
        {
            body.Children.Add(FormDialog.FieldFor("FontSize", T("Schriftgröße (0: automatisch)", "Font size (0: automatic)"), fontSize));
        }

        body.Children.Add(FormDialog.FieldFor("Tooltip", T("Kurzinfo", "Tooltip"), tooltip));
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Children = { required, readOnly } });
        FormDialog? dialog = null;
        dialog = new FormDialog(F("{0} – Eigenschaften", "{0} – Properties", KindTitle(field.Kind)), 500, body, () => dialog!.Try(() =>
        {
            var form = new FieldPropertiesForm(name.Text ?? "", tooltip.Text ?? "", required.IsChecked == true, readOnly.IsChecked == true, (double)(fontSize.Value ?? 0),
                (int)(maxLength.Value ?? 0), multiline.IsChecked == true, options.Text ?? "", editable.IsChecked == true, multiSelect.IsChecked == true);
            if (!apply(form))
            {
                throw new BusinessException(T("Die Eigenschaften konnten nicht übernommen werden.", "The properties could not be applied."));
            }
        }), T("Übernehmen", "Apply"), "check");
        return await dialog.ShowAsync(owner);
    }

    private static string KindTitle(PdfFormFieldKind kind) => kind switch
    {
        PdfFormFieldKind.CheckBox => T("Kontrollkästchen", "Check box"),
        PdfFormFieldKind.RadioButton => T("Optionsfeld", "Radio button"),
        PdfFormFieldKind.ComboBox => T("Auswahlliste", "Combo box"),
        PdfFormFieldKind.ListBox => T("Listenfeld", "List box"),
        PdfFormFieldKind.Signature => T("Signaturfeld", "Signature field"),
        PdfFormFieldKind.PushButton => T("Schaltfläche", "Button"),
        _ => T("Textfeld", "Text field"),
    };

    /// <summary>Bearbeiten › Seitenzahlen: one place of the header and footer (the other texts stay).</summary>
    public static async Task<PageNumberSettings?> PageNumbersAsync(Window owner, int pageCount)
    {
        var format = new TextBox { Text = "Seite {page} von {pages}" };
        var position = new ComboBox
        {
            ItemsSource = new[] { T("Oben links", "Top left"), T("Oben Mitte", "Top center"), T("Oben rechts", "Top right"), T("Unten links", "Bottom left"), T("Unten Mitte", "Bottom center"), T("Unten rechts", "Bottom right") },
            SelectedIndex = 4,
            MinWidth = 170,
        };
        var size = new NumericUpDown { Minimum = 6, Maximum = 48, Value = 10, FormatString = "0", Width = 110 };
        var pages = new TextBox { Watermark = T("Alle Seiten", "All pages") };
        PageNumberSettings? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                FormDialog.FieldFor("Format", T("Format", "Format"), format, T("{page} = Seitenzahl, {pages} = Anzahl der Seiten", "{page} = page number, {pages} = number of pages")),
                Pair(FormDialog.FieldFor("Position", T("Position", "Position"), position), FormDialog.FieldFor("FontSize", T("Größe (pt)", "Size (pt)"), size)),
                FormDialog.FieldFor("Pages", T("Seiten", "Pages"), pages, T("Leer: alle Seiten; sonst z. B. 2-", "Empty: all pages; otherwise e.g. 2-")),
            },
        };
        dialog = new FormDialog(T("Seitenzahlen", "Page numbers"), 500, body, () => dialog!.Try(() => result = PdfToolService.Check(new PageNumberSettings(
            format.Text ?? "", (PdfPagePosition)Math.Max(0, position.SelectedIndex), (double)(size.Value ?? 10), pages.Text ?? ""), pageCount)), T("Einfügen", "Insert"), "page-number");
        return await dialog.ShowAsync(owner) ? result : null;
    }

    /// <summary>Formular › a new field: name (suggested), the choices of a list, required, tooltip.</summary>
    public static async Task<FieldSettings?> FieldAsync(Window owner, PdfNewFieldKind kind, IReadOnlyList<string> existingNames, Func<FieldSettings, bool> check)
    {
        var isRadio = kind == PdfNewFieldKind.RadioButton;
        var name = new TextBox { Text = isRadio ? existingNames.LastOrDefault(candidate => candidate.StartsWith("Optionsgruppe", StringComparison.Ordinal)) ?? PdfToolService.SuggestFieldName(kind, existingNames) : PdfToolService.SuggestFieldName(kind, existingNames) };
        var options = new TextBox { AcceptsReturn = true, Height = 96, TextWrapping = TextWrapping.Wrap, Watermark = T("Eine Auswahl je Zeile", "One choice per line") };
        var value = new TextBox { Watermark = isRadio ? T("z. B. Ja", "e.g. Yes") : T("Leer lassen", "Leave empty") };
        var required = new CheckBox { Content = T("Pflichtfeld", "Required") };
        var tooltip = new TextBox { Watermark = T("Erklärung beim Darüberfahren (optional)", "Explanation on hover (optional)") };
        var hasOptions = kind is PdfNewFieldKind.ComboBox or PdfNewFieldKind.ListBox;
        var hasValue = kind is PdfNewFieldKind.Text or PdfNewFieldKind.MultilineText or PdfNewFieldKind.RadioButton;
        FieldSettings? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(FormDialog.FieldFor("Name", isRadio ? T("Gruppe", "Group") : T("Name", "Name"), name, isRadio ? T("Optionsfelder mit derselben Gruppe schließen sich gegenseitig aus", "Radio buttons of the same group exclude each other") : T("Eindeutig im Dokument, ohne Punkt", "Unique in the document, without a period")));
        if (hasOptions)
        {
            body.Children.Add(FormDialog.FieldFor("Options", T("Auswahl", "Choices"), options));
        }

        if (hasValue)
        {
            body.Children.Add(FormDialog.FieldFor("DefaultValue", isRadio ? T("Wert dieser Option", "Value of this option") : T("Vorgabewert", "Default value"), value));
        }

        body.Children.Add(FormDialog.FieldFor("Tooltip", T("Kurzinfo", "Tooltip"), tooltip));
        body.Children.Add(required);
        dialog = new FormDialog(FieldTitle(kind), 480, body, () =>
        {
            var settings = new FieldSettings(kind, name.Text ?? "", options.Text ?? "", required.IsChecked == true, tooltip.Text ?? "", value.Text ?? "");
            return dialog!.Try(() =>
            {
                if (!check(settings))
                {
                    throw new BusinessException(T("Das Feld konnte nicht angelegt werden.", "The field could not be created."));
                }

                result = settings;
            });
        }, T("Feld anlegen", "Create field"), "plus");
        return await dialog.ShowAsync(owner) ? result : null;
    }

    public static string FieldTitle(PdfNewFieldKind kind) => kind switch
    {
        PdfNewFieldKind.MultilineText => T("Mehrzeiliges Textfeld", "Multiline text field"),
        PdfNewFieldKind.CheckBox => T("Kontrollkästchen", "Check box"),
        PdfNewFieldKind.RadioButton => T("Optionsfeld", "Radio button"),
        PdfNewFieldKind.ComboBox => T("Auswahlliste", "Combo box"),
        PdfNewFieldKind.ListBox => T("Listenfeld", "List box"),
        PdfNewFieldKind.Signature => T("Signaturfeld", "Signature field"),
        PdfNewFieldKind.PushButton => T("Schaltfläche", "Button"),
        _ => T("Textfeld", "Text field"),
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
                FormDialog.FieldFor("Title", T("Titel", "Title"), title),
                FormDialog.FieldFor("Author", T("Autor", "Author"), author),
                FormDialog.FieldFor("Subject", T("Thema", "Subject"), subject),
                FormDialog.FieldFor("Keywords", T("Stichwörter", "Keywords"), keywords),
                factsPanel,
            },
        };
        var dialog = new FormDialog(T("Dokumenteigenschaften", "Document properties"), 560, body, () =>
        {
            result = metadata with { Title = title.Text?.Trim(), Author = author.Text?.Trim(), Subject = subject.Text?.Trim(), Keywords = keywords.Text?.Trim() };
            return true;
        }, T("Übernehmen", "Apply"));
        return await dialog.ShowAsync(owner) ? result : null;
    }

    /// <summary>Schützen › Digital signieren: the certificate, its password, reason and place, visible or not.</summary>
    public static async Task<DigitalSignatureSettings?> DigitalSignatureAsync(Window owner)
    {
        var file = new TextBox { IsReadOnly = true, Watermark = T("Kein Zertifikat gewählt", "No certificate chosen") };
        var choose = Ui.Button("folder-open", T("Wählen …", "Choose …"));
        var password = new TextBox { PasswordChar = '•' };
        var reason = new TextBox { Text = "Ich bin der Verfasser dieses Dokuments" };
        var location = new TextBox();
        var visible = new CheckBox { Content = T("Sichtbar auf der Seite (danach die Stelle anklicken)", "Visible on the page (then click the spot)"), IsChecked = true };
        choose.Click += async (_, _) =>
        {
            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = T("Zertifikat wählen", "Choose a certificate"),
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType(T("Zertifikat mit privatem Schlüssel (.pfx, .p12)", "Certificate with private key (.pfx, .p12)")) { Patterns = ["*.pfx", "*.p12"] }],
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
                new TextBlock { Text = T("Eine digitale Signatur mit Ihrem Zertifikat beweist, wer unterschrieben hat und dass das PDF danach nicht verändert wurde. Sie wird beim Signieren gespeichert.", "A digital signature with your certificate proves who signed and that the PDF was not changed afterwards. It is saved when you sign."), TextWrapping = TextWrapping.Wrap }.Themed("MatText.Muted"),
                FormDialog.FieldFor("Certificate", T("Zertifikat", "Certificate"), new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { file, Ui.Cell(choose, 0, 1) } }),
                FormDialog.FieldFor("Password", T("Kennwort des Zertifikats", "Password of the certificate"), password),
                Pair(FormDialog.FieldFor("Reason", T("Grund", "Reason"), reason), FormDialog.FieldFor("Location", T("Ort", "Location"), location)),
                visible,
            },
        };
        choose.Margin = new Avalonia.Thickness(8, 0, 0, 0);
        dialog = new FormDialog(T("Digital signieren", "Sign digitally"), 560, body, () => dialog!.Try(() => result = PdfToolService.Check(new DigitalSignatureSettings(
            file.Text ?? "", password.Text ?? "", reason.Text ?? "", location.Text ?? "", visible.IsChecked == true))), T("Weiter", "Next"), "arrow-right");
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
        var clear = Ui.Button("x", T("Leeren", "Clear"));
        clear.Click += (_, _) => pad.Clear();
        var keep = new CheckBox { Content = T("Für später speichern (Datei › Signaturen)", "Save for later (File › Signatures)"), IsChecked = SignatureService.IsAllowed, IsVisible = SignatureService.IsAllowed };
        SavedSignature? result = null;
        FormDialog? dialog = null;
        var body = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                FormDialog.FieldFor("Strokes", use == SignatureUse.Initials ? T("Ihr Kürzel", "Your initials") : T("Ihre Unterschrift", "Your signature"),
                    new Border { Child = pad, CornerRadius = new Avalonia.CornerRadius(10), BorderThickness = new Avalonia.Thickness(1) }
                        .Use(Border.BackgroundProperty, "Mat.Surface").Use(Border.BorderBrushProperty, "Mat.Border")),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new TextBlock { Text = T("Tinte", "Ink"), VerticalAlignment = VerticalAlignment.Center }, ink, clear } },
                keep,
            },
        };
        dialog = new FormDialog(use == SignatureUse.Initials ? T("Kürzel zeichnen", "Draw initials") : T("Unterschrift zeichnen", "Draw signature"), 640, body, () => dialog!.Try(() =>
        {
            var signature = SignatureService.Check(SignatureService.CreateNew(use, SignatureKind.Drawn) with
            {
                Strokes = pad.Strokes,
                Color = SignatureInks.All[Math.Max(0, ink.SelectedIndex)].Color,
            });
            result = keep.IsChecked == true ? SignatureService.Save(signature) : signature;
        }), T("Platzieren", "Place"), "edit");
        return await dialog.ShowAsync(owner) ? result : null;
    }

    private static Grid Pair(Control left, Control right) => FormFields.Pair(left, right);
}
