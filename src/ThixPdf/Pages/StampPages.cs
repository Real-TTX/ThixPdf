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
    private readonly Button _new = Ui.Button("plus", "Neuer Stempel", "MatButton.Primary");
    private readonly Button _edit = Ui.Button("edit", "Bearbeiten");
    private readonly Button _delete = Ui.Button("trash", "Löschen", "MatButton.Danger");

    public StampsPage()
    {
        _layout = new ListLayout<SavedStamp>("Stempel",
            "GENEHMIGT, GEPRÜFT, ENTWURF … und Ihre eigenen. Die zweite Zeile kann Ihren Namen und Datum oder Uhrzeit nennen. Mit ThixCloud auf allen Geräten gleich.",
            "Stempel suchen", "Stempel", Row);
        _filter = _layout.Toolbar.AddChoice("Herkunft", ["Alle", "Standard", "Eigene"], 160);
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
        var count = list.Count == all.Count ? (all.Count == 1 ? "1 Stempel" : $"{all.Count} Stempel") : $"{list.Count} von {all.Count} Stempeln";
        var empty = all.Count == 0
            ? new EmptyState("stamp", "Keine Stempel", "Legen Sie einen Stempel an – etwa BEZAHLT oder WEITERGELEITET.", NewButton())
            : new EmptyState("search", "Nichts gefunden", "Kein Stempel passt zu Suche und Filter.");
        _layout.Show(list, stamp => stamp.Id, count, empty);
        ApplyButtons();
    }

    private Button NewButton()
    {
        var button = Ui.Button("plus", "Neuer Stempel", "MatButton.Primary");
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
            StampShape.Rounded => "Abgerundet",
            StampShape.Rectangle => "Rechteckig",
            _ => "Nur Text",
        };
        var text = new StackPanel
        {
            Margin = new Thickness(16, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 3,
            Children =
            {
                new TextBlock { Text = stamp.Text, FontWeight = FontWeight.SemiBold, FontSize = MatTokens.Type.FsLg, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = $"{shape} · {(stamp.Subtext.Length > 0 ? stamp.Subtext : "ohne zweite Zeile")}", TextTrimming = TextTrimming.CharacterEllipsis }.Themed("MatText.Muted"),
            },
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 60 };
        row.Children.Add(preview);
        row.Children.Add(Ui.Cell(text, 0, 1));
        if (stamp.IsStandard)
        {
            row.Children.Add(Ui.Cell(new StatePill("Standard", "check", Tone.Muted), 0, 2));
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
    private readonly ComboBox _shape = new() { ItemsSource = new[] { "Abgerundet", "Rechteckig", "Nur Text" }, MinWidth = 160 };
    private readonly StampPreview _preview = new() { Height = 70 };
    private SavedStamp? _existing;
    private bool _isLoading;

    public StampForm()
    {
        AutomationProperties.SetName(_text, "Text des Stempels");
        var general = _layout.AddTab("Stempel");
        EditLayout.ColumnOf(general).Children.AddRange(
        [
            _layout.Fields.Add(nameof(SavedStamp.Text), "Text", _text, "Wird in Großbuchstaben gestempelt, z. B. „BEZAHLT“", general),
            _layout.Fields.Add(nameof(SavedStamp.Subtext), "Zweite Zeile", _subtext, "{name} = Ihr Name, {date} = Datum, {time} = Uhrzeit – leer: keine zweite Zeile", general),
            FormFields.Pair(
                _layout.Fields.Add(nameof(SavedStamp.Color), "Farbe", _color, tab: general),
                _layout.Fields.Add(nameof(SavedStamp.Shape), "Rahmen", _shape, tab: general)),
            _layout.Fields.Add("Preview", "Vorschau", new Border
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
                Closed?.Invoke($"Der Stempel „{saved!.Text}“ wurde gespeichert.");
            }
        };
        _layout.Back.Click += (_, _) => Closed?.Invoke(null);
        _layout.Delete.Click += async (_, _) =>
        {
            if (_existing is { } stamp && await DeleteAsync(this, stamp, (text, severity) => _layout.Message.Show(text, severity)))
            {
                Closed?.Invoke($"Der Stempel „{stamp.Text}“ wurde gelöscht.");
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
        _layout.SetHead("stamp", _existing is null ? "Neuer Stempel" : stamp.Text, _existing?.IsStandard == true ? "Ein Standardstempel – Änderungen gelten auf allen Geräten" : "Ein eigener Stempel");
        _layout.Delete.IsVisible = _existing is not null;
        _isLoading = false;
        OnInput();
    }

    public static async Task<bool> DeleteAsync(Control owner, SavedStamp stamp, Action<string, InfoSeverity> show)
    {
        if (Ui.WindowOf(owner) is not { } window || !await QuestionDialog.ConfirmAsync(window, "Stempel löschen?",
                $"Der Stempel „{stamp.Text}“ wird auf diesem Computer und – mit ThixCloud – auf allen Ihren Geräten gelöscht. PDFs, auf denen er schon steht, bleiben, wie sie sind.",
                "Löschen", isDestructive: true))
        {
            return false;
        }

        try
        {
            StampService.Delete(stamp.Id);
            show($"Der Stempel „{stamp.Text}“ wurde gelöscht.", InfoSeverity.Success);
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
        _preview.Stamp = stamp.Text.Trim().Length > 0 ? stamp with { Text = stamp.Text.Trim() } : stamp with { Text = "STEMPEL" };
        _preview.Subtext = StampService.FormatSubtext(stamp.Subtext.Trim(), SettingsService.AuthorName, AppClock.Now);
    }
}
