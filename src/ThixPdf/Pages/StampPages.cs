using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;
using ThixPdf.Dialogs;

namespace ThixPdf.Pages;

/// <summary>Datei › Stempel: the list of stamps and the create/update page in its place (owner's rules like every list).</summary>
public sealed class StampsHost : UserControl
{
    private readonly StampsPage _list = new();
    private readonly StampForm _form = new();

    public StampsHost()
    {
        _list.EditRequested += (_, id) => ShowForm(id);
        _list.NewRequested += (_, _) => ShowForm(null);
        _form.Closed = message =>
        {
            Content = _list;
            _list.Refresh();
            if (message is not null)
            {
                _list.ShowMessage(message, InfoSeverity.Success);
            }
        };
        Content = _list;
    }

    public StampsPage List => _list;

    public StampForm Form => _form;

    public void ShowForm(Guid? id)
    {
        _form.Load(id);
        Content = _form;
    }
}

/// <summary>The stamps: each row the stamp as it is placed (with your name and today's date), the standard ones marked.</summary>
public sealed class StampsPage : UserControl
{
    private readonly ListLayout<SavedStamp> _layout;
    private readonly ComboBox _filter;
    private readonly Button _new = Ui.Button("plus", T("Neuer Stempel", "New stamp"), "MatButton.Primary");
    private readonly Button _edit = Ui.Button("edit", T("Bearbeiten", "Edit"));
    private readonly Button _delete = Ui.Button("trash", T("Löschen", "Delete"), "MatButton.Danger");

    public StampsPage()
    {
        _layout = new ListLayout<SavedStamp>(T("Stempel", "Stamps"),
            T("GENEHMIGT, GEPRÜFT, ENTWURF … und Ihre eigenen. Die zweite Zeile kann Ihren Namen und Datum oder Uhrzeit nennen. Mit MatCloud auf allen Geräten gleich.", "GENEHMIGT, GEPRÜFT, ENTWURF … and your own. The second line can show your name and the date or time. The same on all devices with MatCloud."),
            T("Stempel suchen", "Search stamps"), T("Stempel", "Stamps"), Row);
        _filter = _layout.Toolbar.AddChoice(T("Herkunft", "Origin"), [T("Alle", "All"), T("Standard", "Standard"), T("Eigene", "Custom")], 160);
        _layout.Toolbar.Changed += (_, _) => Refresh();
        _layout.Actions.Children.AddRange([_new, _edit, _delete]);
        ActionBar.SetSeparated(_delete, true);
        _layout.SelectionChanged += (_, _) => ApplyButtons();
        _layout.ItemActivated += (_, stamp) => EditRequested?.Invoke(this, stamp.Id);
        _new.Click += (_, _) => NewRequested?.Invoke(this, EventArgs.Empty);
        _edit.Click += (_, _) =>
        {
            if (_layout.SelectedItem is { } stamp)
            {
                EditRequested?.Invoke(this, stamp.Id);
            }
        };
        _delete.Click += async (_, _) =>
        {
            if (_layout.SelectedItem is { } stamp)
            {
                await StampForm.DeleteAsync(this, stamp, (text, severity) => _layout.Message.Show(text, severity));
            }
        };
        Content = _layout;
        Ui.WhileShown(this, () => StampService.Changed += OnChanged, () => StampService.Changed -= OnChanged, Refresh);
    }

    public event EventHandler<Guid>? EditRequested;

    public event EventHandler? NewRequested;

    public ListLayout<SavedStamp> Layout => _layout;

    public void ShowMessage(string text, InfoSeverity severity) => _layout.Message.Show(text, severity);

    public void Refresh()
    {
        var all = StampService.List();
        var list = StampService.List(_layout.Toolbar.SearchText).Where(stamp => _filter.SelectedIndex switch
        {
            1 => stamp.IsStandard,
            2 => !stamp.IsStandard,
            _ => true,
        }).ToList();
        var count = list.Count == all.Count ? (all.Count == 1 ? T("1 Stempel", "1 stamp") : F("{0} Stempel", "{0} stamps", all.Count)) : F("{0} von {1} Stempeln", "{0} of {1} stamps", list.Count, all.Count);
        var empty = all.Count == 0
            ? new EmptyState("stamp", T("Keine Stempel", "No stamps"), T("Legen Sie einen Stempel an – etwa BEZAHLT oder WEITERGELEITET.", "Create a stamp – for example BEZAHLT or WEITERGELEITET."), NewButton())
            : new EmptyState("search", T("Nichts gefunden", "Nothing found"), T("Kein Stempel passt zu Suche und Filter.", "No stamp matches the search and filter."));
        _layout.Show(list, stamp => stamp.Id, count, empty);
        ApplyButtons();
    }

    private Button NewButton()
    {
        var button = Ui.Button("plus", T("Neuer Stempel", "New stamp"), "MatButton.Primary");
        button.Click += (_, _) => NewRequested?.Invoke(this, EventArgs.Empty);
        return button;
    }

    private void OnChanged(object? sender, EventArgs e) => Ui.Post(Refresh);

    private void ApplyButtons()
    {
        var stamp = _layout.SelectedItem;
        _edit.IsEnabled = stamp is not null;
        _delete.IsEnabled = stamp is not null;
    }

    private static Control Row(SavedStamp stamp)
    {
        var preview = new Border
        {
            Width = 170,
            Height = 52,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 6),
            Child = new StampPreview { Stamp = stamp, Subtext = StampService.FormatSubtext(stamp.Subtext, SettingsService.AuthorName, AppClock.Now) },
        }.Use(Border.BackgroundProperty, "Mat.Bg");
        var shape = stamp.Shape switch
        {
            StampShape.Rounded => T("Abgerundet", "Rounded"),
            StampShape.Rectangle => T("Rechteckig", "Rectangular"),
            _ => T("Nur Text", "Text only"),
        };
        var text = new StackPanel
        {
            Margin = new Thickness(16, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 3,
            Children =
            {
                new TextBlock { Text = stamp.Text, FontWeight = FontWeight.SemiBold, FontSize = MatTokens.Type.FsLg, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = $"{shape} · {(stamp.Subtext.Length > 0 ? stamp.Subtext : T("ohne zweite Zeile", "no second line"))}", TextTrimming = TextTrimming.CharacterEllipsis }.Themed("MatText.Muted"),
            },
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 60 };
        row.Children.Add(preview);
        row.Children.Add(Ui.Cell(text, 0, 1));
        if (stamp.IsStandard)
        {
            row.Children.Add(Ui.Cell(new StatePill(T("Standard", "Standard"), "check", Tone.Muted), 0, 2));
        }

        AutomationProperties.SetName(row, stamp.Text);
        return row;
    }
}

/// <summary>Create / update a stamp: the word, the second line ({name}, {date}, {time}), colour and frame, with a live preview.</summary>
public sealed class StampForm : UserControl
{
    private readonly EditLayout _layout = new();
    private readonly TextBox _text = new() { MaxLength = StampService.MaxTextLength };
    private readonly TextBox _subtext = new() { MaxLength = StampService.MaxSubtextLength };
    private readonly ComboBox _color = new() { ItemsSource = StampService.Palette.Select(color => color.Name).ToList(), MinWidth = 160 };
    private readonly ComboBox _shape = new() { ItemsSource = new[] { T("Abgerundet", "Rounded"), T("Rechteckig", "Rectangular"), T("Nur Text", "Text only") }, MinWidth = 160 };
    private readonly StampPreview _preview = new() { Height = 70 };
    private SavedStamp? _existing;
    private bool _isLoading;

    public StampForm()
    {
        AutomationProperties.SetName(_text, T("Text des Stempels", "Text of the stamp"));
        var general = _layout.AddTab(T("Stempel", "Stamp"));
        EditLayout.ColumnOf(general).Children.AddRange(
        [
            _layout.Fields.Add(nameof(SavedStamp.Text), T("Text", "Text"), _text, T("Wird in Großbuchstaben gestempelt, z. B. „BEZAHLT“", "Stamped in capital letters, e.g. “BEZAHLT”"), general),
            _layout.Fields.Add(nameof(SavedStamp.Subtext), T("Zweite Zeile", "Second line"), _subtext, T("{name} = Ihr Name, {date} = Datum, {time} = Uhrzeit – leer: keine zweite Zeile", "{name} = your name, {date} = date, {time} = time – empty: no second line"), general),
            FormFields.Pair(
                _layout.Fields.Add(nameof(SavedStamp.Color), T("Farbe", "Color"), _color, tab: general),
                _layout.Fields.Add(nameof(SavedStamp.Shape), T("Rahmen", "Frame"), _shape, tab: general)),
            _layout.Fields.Add("Preview", T("Vorschau", "Preview"), new Border
            {
                Child = _preview,
                Padding = new Thickness(16),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
            }.Use(Border.BackgroundProperty, "Mat.Surface").Use(Border.BorderBrushProperty, "Mat.Border"), tab: general),
        ]);
        _text.TextChanged += (_, _) => OnInput();
        _subtext.TextChanged += (_, _) => OnInput();
        _color.SelectionChanged += (_, _) => OnInput();
        _shape.SelectionChanged += (_, _) => OnInput();
        _layout.Save.Click += (_, _) =>
        {
            SavedStamp? saved = null;
            if (_layout.Run(() => saved = StampService.Save(Collect())))
            {
                Closed?.Invoke(F("Der Stempel „{0}“ wurde gespeichert.", "The stamp “{0}” was saved.", saved!.Text));
            }
        };
        _layout.Back.Click += (_, _) => Closed?.Invoke(null);
        _layout.Delete.Click += async (_, _) =>
        {
            if (_existing is { } stamp && await DeleteAsync(this, stamp, (text, severity) => _layout.Message.Show(text, severity)))
            {
                Closed?.Invoke(F("Der Stempel „{0}“ wurde gelöscht.", "The stamp “{0}” was deleted.", stamp.Text));
            }
        };
        Content = _layout;
    }

    public Action<string?>? Closed { get; set; }

    public EditLayout Layout => _layout;

    public TextBox TextBox => _text;

    public void Load(Guid? id)
    {
        _isLoading = true;
        _layout.Reset();
        _existing = id is { } existingId ? StampService.Find(existingId) : null;
        var stamp = _existing ?? StampService.CreateNew();
        _text.Text = stamp.Text;
        _subtext.Text = stamp.Subtext;
        _color.SelectedIndex = Math.Max(0, StampService.Palette.ToList().FindIndex(color => string.Equals(color.Color, stamp.Color, StringComparison.OrdinalIgnoreCase)));
        _shape.SelectedIndex = (int)stamp.Shape;
        _layout.SetHead("stamp", _existing is null ? T("Neuer Stempel", "New stamp") : stamp.Text, _existing?.IsStandard == true ? T("Ein Standardstempel – Änderungen gelten auf allen Geräten", "A standard stamp – changes apply on all devices") : T("Ein eigener Stempel", "A stamp of your own"));
        _layout.Delete.IsVisible = _existing is not null;
        _isLoading = false;
        OnInput();
    }

    public static async Task<bool> DeleteAsync(Control owner, SavedStamp stamp, Action<string, InfoSeverity> show)
    {
        if (Ui.WindowOf(owner) is not { } window || !await QuestionDialog.ConfirmAsync(window, T("Stempel löschen?", "Delete stamp?"),
                F("Der Stempel „{0}“ wird auf diesem Computer und – mit MatCloud – auf allen Ihren Geräten gelöscht. PDFs, auf denen er schon steht, bleiben, wie sie sind.", "The stamp “{0}” is deleted on this computer and – with MatCloud – on all your devices. PDFs that already carry it stay as they are.", stamp.Text),
                T("Löschen", "Delete"), isDestructive: true))
        {
            return false;
        }

        try
        {
            StampService.Delete(stamp.Id);
            show(F("Der Stempel „{0}“ wurde gelöscht.", "The stamp “{0}” was deleted.", stamp.Text), InfoSeverity.Success);
            return true;
        }
        catch (BusinessException exception)
        {
            show(exception.Message, InfoSeverity.Error);
            return false;
        }
    }

    private SavedStamp Collect() => (_existing ?? StampService.CreateNew()) with
    {
        Text = _text.Text ?? "",
        Subtext = _subtext.Text ?? "",
        Color = StampService.Palette[Math.Max(0, _color.SelectedIndex)].Color,
        Shape = (StampShape)Math.Max(0, _shape.SelectedIndex),
    };

    private void OnInput()
    {
        if (_isLoading)
        {
            return;
        }

        var stamp = Collect();
        _preview.Stamp = stamp.Text.Trim().Length > 0 ? stamp with { Text = stamp.Text.Trim() } : stamp with { Text = T("STEMPEL", "STAMP") };
        _preview.Subtext = StampService.FormatSubtext(stamp.Subtext.Trim(), SettingsService.AuthorName, AppClock.Now);
    }
}
