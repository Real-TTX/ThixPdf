using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using MatDesktop;
using ThixPdf.Controls;
using ThixPdf.Core.Business;
using ThixPdf.Core.Models;
using ThixPdf.Dialogs;

namespace ThixPdf.Pages;

/// <summary>
/// Datei › Signaturen: the list of saved signatures (owner's rules: toolbar above – search, filter by use, sort –, the actions below, left,
/// positive to negative, Löschen apart) and the create/update page in its place. Several of these on one screen work (no static state).
/// </summary>
public sealed class SignaturesHost : UserControl
{
    private readonly SignaturesPage _list = new();
    private readonly SignatureForm _form = new();

    public SignaturesHost()
    {
        _list.EditRequested += (_, id) => ShowForm(id, null);
        _list.NewRequested += (_, use) => ShowForm(null, use);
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

    public SignaturesPage List => _list;

    public SignatureForm Form => _form;

    /// <summary>The form for a signature (null: a new one of <paramref name="use"/>).</summary>
    public void ShowForm(Guid? id, SignatureUse? use)
    {
        _form.Load(id, use ?? SignatureUse.Signature);
        Content = _form;
    }
}

/// <summary>The list of saved signatures: each row the signature as it looks, its name, use and kind, the default marked.</summary>
public sealed class SignaturesPage : UserControl
{
    private readonly ListLayout<SavedSignature> _layout;
    private readonly ComboBox _filter;
    private readonly ComboBox _sort;
    private readonly Button _new = Ui.Button("plus", T("Neue Signatur", "New signature"), "MatButton.Primary");
    private readonly Button _newInitials = Ui.Button("plus", T("Neues Kürzel", "New initials"));
    private readonly Button _edit = Ui.Button("edit", T("Bearbeiten", "Edit"));
    private readonly Button _default = Ui.Button("star", T("Als Standard", "Set as default"));
    private readonly Button _delete = Ui.Button("trash", T("Löschen", "Delete"), "MatButton.Danger");

    public SignaturesPage()
    {
        _layout = new ListLayout<SavedSignature>(T("Signaturen", "Signatures"),
            T("Unterschriften und Kürzel zum Platzieren mit einem Klick (Ausfüllen & Signieren › Signatur). Mit MatCloud auf allen Ihren Geräten gleich.", "Signatures and initials to place with one click (Fill & Sign › Signature). The same on all your devices with MatCloud."),
            T("Name oder Text suchen", "Search name or text"), T("Signaturen", "Signatures"), Row);
        _filter = _layout.Toolbar.AddChoice(T("Verwendung", "Use"), [T("Alle", "All"), T("Unterschriften", "Signatures"), T("Kürzel", "Initials")], 180);
        _sort = _layout.Toolbar.AddChoice(T("Sortierung", "Sort"), [T("Name", "Name"), T("Neueste zuerst", "Newest first"), T("Art", "Kind")], 170);
        _layout.Toolbar.Changed += (_, _) => Refresh();
        _layout.Actions.Children.AddRange([_new, _newInitials, _edit, _default, _delete]);
        ActionBar.SetSeparated(_delete, true);
        _layout.SelectionChanged += (_, _) => ApplyButtons();
        _layout.ItemActivated += (_, signature) => EditRequested?.Invoke(this, signature.Id);
        _new.Click += (_, _) => NewRequested?.Invoke(this, SignatureUse.Signature);
        _newInitials.Click += (_, _) => NewRequested?.Invoke(this, SignatureUse.Initials);
        _edit.Click += (_, _) =>
        {
            if (_layout.SelectedItem is { } signature)
            {
                EditRequested?.Invoke(this, signature.Id);
            }
        };
        _default.Click += (_, _) =>
        {
            if (_layout.SelectedItem is { } signature)
            {
                Run(() => SignatureService.SetDefault(signature.Id), signature.Use == SignatureUse.Initials
                    ? F("„{0}“ ist jetzt die Standard-Kürzel.", "“{0}” are now the default initials.", signature.Name)
                    : F("„{0}“ ist jetzt die Standard-Unterschrift.", "“{0}” is now the default signature.", signature.Name));
            }
        };
        _delete.Click += async (_, _) =>
        {
            if (_layout.SelectedItem is { } signature)
            {
                await SignatureForm.DeleteAsync(this, signature, (text, severity) => _layout.Message.Show(text, severity));
            }
        };
        Content = _layout;
        Ui.WhileShown(this, () => SignatureService.Changed += OnChanged, () => SignatureService.Changed -= OnChanged, Refresh);
    }

    public event EventHandler<Guid>? EditRequested;

    public event EventHandler<SignatureUse>? NewRequested;

    public ListLayout<SavedSignature> Layout => _layout;

    public void ShowMessage(string text, InfoSeverity severity) => _layout.Message.Show(text, severity);

    public void Refresh()
    {
        var allowed = SignatureService.IsAllowed;
        _layout.ShowPolicy(allowed ? null : T("Von Ihrer Organisation festgelegt: Signaturen werden nicht gespeichert (Richtlinie DisableSavedSignatures). Eine Signatur lässt sich beim Platzieren für dieses Dokument zeichnen.", "Set by your organization: signatures are not saved (policy DisableSavedSignatures). A signature can be drawn for this document when you place it."));
        var all = SignatureService.List();
        var use = _filter.SelectedIndex switch
        {
            1 => SignatureUse.Signature,
            2 => SignatureUse.Initials,
            _ => (SignatureUse?)null,
        };
        var sort = _sort.SelectedIndex switch
        {
            1 => SignatureSort.Newest,
            2 => SignatureSort.Kind,
            _ => SignatureSort.Name,
        };
        var list = SignatureService.List(_layout.Toolbar.SearchText, sort, use);
        var count = list.Count == all.Count ? (all.Count == 1 ? T("1 Signatur", "1 signature") : F("{0} Signaturen", "{0} signatures", all.Count)) : F("{0} von {1} Signaturen", "{0} of {1} signatures", list.Count, all.Count);
        var empty = all.Count == 0
            ? new EmptyState("signature", T("Noch keine Signatur", "No signature yet"), T("Zeichnen oder tippen Sie Ihre Unterschrift einmal – danach setzen Sie sie mit einem Klick in jedes PDF.", "Draw or type your signature once – then place it in any PDF with one click."), allowed ? NewButton() : null)
            : new EmptyState("search", T("Nichts gefunden", "Nothing found"), T("Keine Signatur passt zu Suche und Filter.", "No signature matches the search and filter."));
        _layout.Show(list, signature => signature.Id, count, empty);
        ApplyButtons();
    }

    private Button NewButton()
    {
        var button = Ui.Button("plus", T("Neue Signatur", "New signature"), "MatButton.Primary");
        button.Click += (_, _) => NewRequested?.Invoke(this, SignatureUse.Signature);
        return button;
    }

    private void Run(Action action, string success)
    {
        try
        {
            action();
            _layout.Message.Show(success, InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            _layout.Message.Show(exception.Message, InfoSeverity.Error);
        }
    }

    private void OnChanged(object? sender, EventArgs e) => Ui.Post(Refresh);

    private void ApplyButtons()
    {
        var signature = _layout.SelectedItem;
        var allowed = SignatureService.IsAllowed;
        _new.IsEnabled = _newInitials.IsEnabled = allowed;
        _edit.IsEnabled = signature is not null;
        _default.IsEnabled = signature is { IsDefault: false } && allowed;
        _delete.IsEnabled = signature is not null && allowed;
    }

    private static Control Row(SavedSignature signature)
    {
        var preview = new Border
        {
            Width = 150,
            Height = 52,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 4),
            Child = new SignaturePreview { Signature = signature },
        }.Use(Border.BackgroundProperty, "Mat.Bg");
        var kind = signature.Kind switch
        {
            SignatureKind.Drawn => T("Gezeichnet", "Drawn"),
            SignatureKind.Typed => T("Getippt", "Typed"),
            _ => T("Bild", "Image"),
        };
        var text = new StackPanel
        {
            Margin = new Thickness(16, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 3,
            Children =
            {
                new TextBlock { Text = signature.Name, FontWeight = FontWeight.SemiBold, FontSize = MatTokens.Type.FsLg, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = F("{0} · {1} · geändert {2}", "{0} · {1} · changed {2}", signature.Use == SignatureUse.Initials ? T("Kürzel", "Initials") : T("Unterschrift", "Signature"), kind, Ui.FormatDateTime(signature.UpdateDate)), TextTrimming = TextTrimming.CharacterEllipsis }.Themed("MatText.Muted"),
            },
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 60 };
        row.Children.Add(preview);
        row.Children.Add(Ui.Cell(text, 0, 1));
        if (signature.IsDefault)
        {
            row.Children.Add(Ui.Cell(new StatePill(T("Standard", "Default"), "star", Tone.Accent), 0, 2));
        }

        AutomationProperties.SetName(row, signature.Name);
        return row;
    }
}

/// <summary>
/// Create / update a signature: name, use (Unterschrift | Kürzel) and how it is made – Zeichnen (the pad, ink, line width), Tippen (text and
/// handwriting style) or Bild (a PNG/JPEG) – each with only its own fields; a live preview. Speichern, Zurück … Löschen.
/// </summary>
public sealed class SignatureForm : UserControl
{
    private readonly EditLayout _layout = new();
    private readonly TextBox _name = new() { MaxLength = SignatureService.MaxNameLength };
    private readonly ComboBox _use = new() { ItemsSource = new[] { T("Unterschrift", "Signature"), T("Kürzel", "Initials") }, MinWidth = 200 };
    private readonly ComboBox _kind = new() { ItemsSource = new[] { T("Zeichnen", "Draw"), T("Tippen", "Type"), T("Bild", "Image") }, MinWidth = 200 };
    private readonly ComboBox _ink = new() { ItemsSource = SignatureInks.All.Select(ink => ink.Name).ToList(), MinWidth = 160 };
    private readonly Slider _width = new() { Minimum = 0.8, Maximum = 4, Width = 200, TickFrequency = 0.2, IsSnapToTickEnabled = true };
    private readonly SignaturePad _pad = new() { Height = 200 };
    private readonly Button _clear = Ui.Button("x", T("Leeren", "Clear"));
    private readonly Button _undo = Ui.Button("undo", T("Letzten Strich entfernen", "Remove last stroke"));
    private readonly TextBox _text = new() { MaxLength = SignatureService.MaxTextLength };
    private readonly ComboBox _font = new() { ItemsSource = SignatureFonts.All.Select(font => SignatureFonts.DisplayName(font.Name)).ToList(), MinWidth = 200 };
    private readonly Button _chooseImage = Ui.Button("image", T("Bild wählen …", "Choose image …"));
    private readonly SignaturePreview _preview = new() { Height = 90 };
    private readonly CheckBox _isDefault = new() { Content = T("Als Standard verwenden (wird mit einem Klick platziert)", "Use as default (placed with one click)") };
    private readonly MatFormField _padField;
    private readonly MatFormField _inkField;
    private readonly MatFormField _textField;
    private readonly MatFormField _fontField;
    private readonly MatFormField _imageField;
    private SavedSignature? _existing;
    private string? _imageBase64;
    private bool _isLoading;

    public SignatureForm()
    {
        AutomationProperties.SetName(_name, T("Name", "Name"));
        AutomationProperties.SetName(_pad, T("Unterschriftenfeld", "Signature pad"));
        AutomationProperties.SetName(_text, T("Text der Signatur", "Text of the signature"));
        var general = _layout.AddTab(T("Signatur", "Signature"));
        _padField = _layout.Fields.Add(nameof(SavedSignature.Strokes), T("Unterschrift", "Signature"), new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new Border { Child = _pad, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) }
                    .Use(Border.BackgroundProperty, "Mat.Surface").Use(Border.BorderBrushProperty, "Mat.Border"),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _undo, _clear } },
            },
        }, T("Mit Maus, Stift oder Finger – so groß wie es bequem ist; ThixPdf passt die Größe beim Platzieren an.", "With mouse, pen or finger – as large as is comfortable; ThixPdf adjusts the size when placing it."), general);
        _inkField = _layout.Fields.Add(nameof(SavedSignature.Color), T("Tinte", "Ink"), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { _ink, new TextBlock { Text = T("Strichstärke", "Stroke width"), VerticalAlignment = VerticalAlignment.Center }, _width } }, tab: general);
        _textField = _layout.Fields.Add(nameof(SavedSignature.Text), T("Text", "Text"), _text, T("Ihr Name oder Ihre Initialen", "Your name or your initials"), general);
        _fontField = _layout.Fields.Add(nameof(SavedSignature.Font), T("Schriftstil", "Handwriting style"), _font, tab: general);
        _imageField = _layout.Fields.Add("Image", T("Bild", "Image"), _chooseImage, T("PNG oder JPEG, am besten mit transparentem oder weißem Hintergrund, höchstens 1,5 MB.", "PNG or JPEG, ideally with a transparent or white background, at most 1.5 MB."), general);
        var previewCard = new Border
        {
            Child = _preview,
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
        }.Use(Border.BackgroundProperty, "Mat.Surface").Use(Border.BorderBrushProperty, "Mat.Border");
        EditLayout.ColumnOf(general).Children.AddRange(
        [
            FormFields.Pair(
                _layout.Fields.Add(nameof(SavedSignature.Name), T("Name", "Name"), _name, T("z. B. „Unterschrift“ oder „Kürzel MS“", "e.g. “Signature” or “Initials MS”"), general),
                _layout.Fields.Add(nameof(SavedSignature.Use), T("Verwendung", "Use"), _use, tab: general)),
            _layout.Fields.Add(nameof(SavedSignature.Kind), T("Art", "Kind"), _kind, tab: general),
            _padField,
            _inkField,
            _textField,
            _fontField,
            _imageField,
            _layout.Fields.Add("Preview", T("Vorschau", "Preview"), previewCard, tab: general),
            _isDefault,
        ]);

        _kind.SelectionChanged += (_, _) => OnInput();
        _use.SelectionChanged += (_, _) => OnInput();
        _ink.SelectionChanged += (_, _) => OnInput();
        _font.SelectionChanged += (_, _) => OnInput();
        _width.PropertyChanged += (_, args) =>
        {
            if (args.Property == Avalonia.Controls.Primitives.RangeBase.ValueProperty)
            {
                OnInput();
            }
        };
        _text.TextChanged += (_, _) => OnInput();
        _pad.StrokesChanged += (_, _) => OnInput();
        _clear.Click += (_, _) => _pad.Clear();
        _undo.Click += (_, _) => _pad.UndoStroke();
        _chooseImage.Click += async (_, _) => await ChooseImageAsync();

        _layout.Save.Click += (_, _) =>
        {
            SavedSignature? saved = null;
            if (_layout.Run(() => saved = SignatureService.Save(Collect(forSave: true))))
            {
                Closed?.Invoke(F("„{0}“ wurde gespeichert.", "“{0}” was saved.", saved!.Name));
            }
        };
        _layout.Back.Click += (_, _) => Closed?.Invoke(null);
        _layout.Delete.Click += async (_, _) =>
        {
            if (_existing is { } signature && await DeleteAsync(this, signature, (text, severity) => _layout.Message.Show(text, severity)))
            {
                Closed?.Invoke(F("„{0}“ wurde gelöscht.", "“{0}” was deleted.", signature.Name));
            }
        };
        Content = _layout;
    }

    public Action<string?>? Closed { get; set; }

    public EditLayout Layout => _layout;

    public TextBox NameBox => _name;

    public ComboBox KindChoice => _kind;

    public SignaturePad Pad => _pad;

    public TextBox TextBox => _text;

    public void Load(Guid? id, SignatureUse use)
    {
        _isLoading = true;
        _layout.Reset();
        _existing = id is { } existingId ? SignatureService.Find(existingId) : null;
        var signature = _existing ?? SignatureService.CreateNew(use, SignatureKind.Drawn);
        _name.Text = signature.Name;
        _use.SelectedIndex = (int)signature.Use;
        _kind.SelectedIndex = (int)signature.Kind;
        _ink.SelectedIndex = Math.Max(0, SignatureInks.All.ToList().FindIndex(ink => string.Equals(ink.Color, signature.Color, StringComparison.OrdinalIgnoreCase)));
        _width.Value = signature.StrokeWidth;
        _pad.SetStrokes(signature.Strokes);
        _text.Text = signature.Text;
        _font.SelectedIndex = Math.Max(0, SignatureFonts.All.ToList().FindIndex(font => font.Name == signature.Font));
        _imageBase64 = signature.Kind == SignatureKind.Image ? signature.ImageBase64 : null;
        _isDefault.IsChecked = signature.IsDefault;
        _layout.SetHead("signature", _existing?.Name ?? (use == SignatureUse.Initials ? T("Neues Kürzel", "New initials") : T("Neue Signatur", "New signature")),
            _existing is null ? T("Einmal anlegen, in jedem PDF mit einem Klick platzieren", "Create once, place in any PDF with one click") : F("Geändert {0}", "Changed {0}", Ui.FormatDateTime(signature.UpdateDate)));
        _layout.Delete.IsVisible = _existing is not null;
        _layout.Save.IsEnabled = _layout.Delete.IsEnabled = SignatureService.IsAllowed;
        _isLoading = false;
        OnInput();
    }

    public static async Task<bool> DeleteAsync(Control owner, SavedSignature signature, Action<string, InfoSeverity> show)
    {
        if (Ui.WindowOf(owner) is not { } window || !await QuestionDialog.ConfirmAsync(window, T("Signatur löschen?", "Delete signature?"),
                F("„{0}“ wird auf diesem Computer und – mit MatCloud – auf allen Ihren Geräten gelöscht. PDFs, in denen sie schon steht, bleiben, wie sie sind.", "“{0}” is deleted on this computer and – with MatCloud – on all your devices. PDFs that already contain it stay as they are.", signature.Name),
                T("Löschen", "Delete"), isDestructive: true))
        {
            return false;
        }

        try
        {
            SignatureService.Delete(signature.Id);
            show(F("„{0}“ wurde gelöscht.", "“{0}” was deleted.", signature.Name), InfoSeverity.Success);
            return true;
        }
        catch (BusinessException exception)
        {
            show(exception.Message, InfoSeverity.Error);
            return false;
        }
    }

    /// <summary>The form as a signature; for a save a typed one carries the picture of its text (so every device shows the same).</summary>
    private SavedSignature Collect(bool forSave)
    {
        var kind = (SignatureKind)Math.Max(0, _kind.SelectedIndex);
        var use = (SignatureUse)Math.Max(0, _use.SelectedIndex);
        var signature = (_existing ?? SignatureService.CreateNew(use, kind)) with
        {
            Name = _name.Text ?? "",
            Use = use,
            Kind = kind,
            Color = SignatureInks.All[Math.Max(0, _ink.SelectedIndex)].Color,
            StrokeWidth = Math.Round(_width.Value, 1),
            Strokes = kind == SignatureKind.Drawn ? _pad.Strokes : [],
            AspectRatio = use == SignatureUse.Initials ? 1.6 : 3,
            Text = kind == SignatureKind.Typed ? _text.Text ?? "" : "",
            Font = SignatureFonts.All[Math.Max(0, _font.SelectedIndex)].Name,
            ImageBase64 = kind == SignatureKind.Image ? _imageBase64 : null,
            IsDefault = _isDefault.IsChecked == true,
        };
        if (kind == SignatureKind.Image && _imageBase64 is not null && TryImageAspect(_imageBase64) is { } aspect)
        {
            signature = signature with { AspectRatio = aspect };
        }

        if (forSave && kind == SignatureKind.Typed && signature.Text.Trim().Length > 0)
        {
            signature = signature with { ImageBase64 = Convert.ToBase64String(LibraryPictures.TypedSignaturePng(signature with { Text = signature.Text.Trim() })) };
        }

        return signature;
    }

    /// <summary>Shows only the fields of the chosen kind and redraws the preview.</summary>
    private void OnInput()
    {
        if (_isLoading)
        {
            return;
        }

        var kind = (SignatureKind)Math.Max(0, _kind.SelectedIndex);
        _padField.IsVisible = kind == SignatureKind.Drawn;
        _inkField.IsVisible = kind != SignatureKind.Image;
        _width.IsVisible = kind == SignatureKind.Drawn;
        _textField.IsVisible = _fontField.IsVisible = kind == SignatureKind.Typed;
        _imageField.IsVisible = kind == SignatureKind.Image;
        var use = (SignatureUse)Math.Max(0, _use.SelectedIndex);
        _pad.AspectRatio = use == SignatureUse.Initials ? 1.6 : 3;
        _pad.Ink = SignatureInks.All[Math.Max(0, _ink.SelectedIndex)].Color;
        _pad.StrokeWidth = _width.Value;
        _preview.Signature = Collect(forSave: false);
    }

    private async Task ChooseImageAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("Bild der Unterschrift wählen", "Choose an image of the signature"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(T("Bilder (PNG, JPEG)", "Images (PNG, JPEG)")) { Patterns = ["*.png", "*.jpg", "*.jpeg"] }],
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path)
        {
            return;
        }

        try
        {
            var base64 = Convert.ToBase64String(await File.ReadAllBytesAsync(path));
            _ = SignatureService.DecodeImage(base64);
            _imageBase64 = base64;
            _layout.Message.Hide();
            OnInput();
        }
        catch (BusinessException exception)
        {
            _layout.Fields.ShowError(exception.Field, exception.Message);
        }
        catch (IOException exception)
        {
            _layout.Message.Show(F("Das Bild konnte nicht gelesen werden: {0}", "The image could not be read: {0}", exception.Message), InfoSeverity.Error);
        }
    }

    private static double? TryImageAspect(string base64)
    {
        try
        {
            using var bitmap = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(Convert.FromBase64String(base64)));
            return bitmap.PixelSize.Height > 0 ? Math.Clamp((double)bitmap.PixelSize.Width / bitmap.PixelSize.Height, 0.5, 12) : null;
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }
}
