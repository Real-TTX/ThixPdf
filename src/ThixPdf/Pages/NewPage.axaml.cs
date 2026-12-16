using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ThixPdf.Core.Infrastructure;
using MatDesktop;
using ThixPdf.Shell;

namespace ThixPdf.Pages;

/// <summary>Datei › Neu: an empty document in a window of its own (Strg+N does the same).</summary>
public partial class NewPage : UserControl
{
    private readonly DocumentWindow? _window;

    /// <summary>For the XAML previewer.</summary>
    public NewPage()
    {
        InitializeComponent();
    }

    public NewPage(DocumentWindow window)
        : this()
    {
        _window = window;
        var definition = AppInfo.Definition;
        BlankLabel.Text = definition.BlankDocumentLabel;
        AutomationProperties.SetName(BlankButton, definition.BlankDocumentLabel);
        ToolTip.SetTip(BlankButton, Ui.Tooltip(definition.BlankDocumentLabel, "Ctrl+N"));
        Hint.Text = F("Ein neues Dokument öffnet sich in einem eigenen Fenster. Gespeichert wird es als {0} ({1}).", "A new document opens in a window of its own. It is saved as {0} ({1}).", definition.SaveType.Description, definition.SaveType.Extension);
        foreach (var tile in DocumentApplication.Instance.NewTiles(window))
        {
            Tiles.Children.Add(Tile(tile));
        }
    }

    /// <summary>A tile of the app (ThixPdf: Aus Bildern, Zusammenführen) like the empty document's: a sheet with its icon and the label.</summary>
    private Button Tile(NewTile tile)
    {
        var sheet = new Border { Child = new MatDesktop.MatIcon { Icon = tile.Icon, Size = 40, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }.Use(MatDesktop.MatIcon.ForegroundProperty, "Mat.Accent") };
        sheet.Classes.Add("sheet");
        var button = new Button
        {
            Content = new StackPanel { Spacing = 10, Children = { sheet, new TextBlock { Text = tile.Label, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, FontWeight = Avalonia.Media.FontWeight.SemiBold } } },
        }.Themed("MatButton.Ghost");
        button.Classes.Add("tile");
        AutomationProperties.SetName(button, tile.Label);
        ToolTip.SetTip(button, tile.Description);
        button.Click += async (_, _) =>
        {
            _window?.Backstage.Close();
            await tile.Run();
        };
        return button;
    }

    private void OnBlankClick(object? sender, RoutedEventArgs e)
    {
        _window?.Backstage.Close();
        DocumentApplication.Instance.NewDocumentWindow();
    }
}
