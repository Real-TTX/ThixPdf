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
using ThixPdf.Shell;

namespace ThixPdf.Editor;

/// <summary>
/// The pictures in the ribbon the ribbon model cannot describe: the stamps (Kommentieren › Stempel) and the signatures (Ausfüllen &amp;
/// Signieren › Signatur), each a large button whose flyout shows them as they will look; a choice arms the tool, the next click places it.
/// </summary>
public static class PdfGalleries
{
    public const string StampGallery = "pdf.gallery.stamps";
    public const string SignatureGallery = "pdf.gallery.signatures";

    public static Control? Create(DocumentWindow window, string id) => id switch
    {
        StampGallery => new RibbonFlyoutButton(window, PdfCommandIds.Stamp, T("Stempel", "Stamp"), "stamp", button => Stamps(window, button), tooltip: T("Stempel setzen", "Place a stamp")),
        SignatureGallery => new RibbonFlyoutButton(window, PdfCommandIds.Signature, T("Signatur", "Signature"), "signature", button => Signatures(window, button), tooltip: T("Unterschrift oder Kürzel setzen", "Place a signature or initials")),
        _ => null,
    };

    private static Control Stamps(DocumentWindow window, RibbonFlyoutButton button)
    {
        var editor = window.Editor as PdfEditor;
        var grid = new WrapPanel { Orientation = Orientation.Horizontal, MaxWidth = 560 };
        var author = SettingsService.AuthorName;
        foreach (var stamp in StampService.List())
        {
            var preview = new StampPreview { Stamp = stamp, Subtext = StampService.FormatSubtext(stamp.Subtext, author, AppClock.Now), Height = 42, Width = 150 };
            var entry = new Button { Content = preview, Margin = new Thickness(3), Padding = new Thickness(6) }.Themed("MatButton.Ghost");
            AutomationProperties.SetName(entry, stamp.Text);
            var id = stamp.Id;
            entry.Click += (_, _) =>
            {
                if (editor is not null)
                {
                    editor.StampId = id;
                    editor.Tool = EditorTool.Stamp;
                }

                button.Close();
            };
            grid.Children.Add(entry);
        }

        var manage = Ui.Button("settings", T("Stempel verwalten …", "Manage stamps …"));
        manage.Click += (_, _) =>
        {
            button.Close();
            window.ShowBackstage(App.StampsPageId);
        };
        return new StackPanel { Spacing = 8, Margin = new Thickness(8), Children = { Heading(T("Stempel – danach auf die Seite klicken", "Stamp – then click on the page")), grid, manage } };
    }

    private static Control Signatures(DocumentWindow window, RibbonFlyoutButton button)
    {
        var editor = window.Editor as PdfEditor;
        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(8), MinWidth = 300 };
        panel.Children.Add(Heading(T("Signatur – danach auf die Seite klicken", "Signature – then click on the page")));
        var signatures = SignatureService.List(sort: SignatureSort.Kind);
        if (signatures.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = SignatureService.IsAllowed ? T("Noch keine Signatur gespeichert.", "No signature saved yet.") : T("Signaturen werden auf diesem Computer nicht gespeichert (Richtlinie).", "Signatures are not saved on this computer (policy)."), TextWrapping = TextWrapping.Wrap, MaxWidth = 280 }.Themed("MatText.Muted"));
        }

        foreach (var signature in signatures)
        {
            var preview = new SignaturePreview { Signature = signature, Width = 180, Height = 50 };
            var label = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
                Children =
                {
                    new TextBlock { Text = signature.Name, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = (signature.Use == SignatureUse.Initials ? T("Kürzel", "Initials") : T("Unterschrift", "Signature")) + (signature.IsDefault ? T(" · Standard", " · Default") : ""), FontSize = MatTokens.Type.FsSm }.Themed("MatText.Muted"),
                },
            };
            var entry = new Button
            {
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { preview, label } },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 4),
            }.Themed("MatButton.Ghost");
            AutomationProperties.SetName(entry, signature.Name);
            var id = signature.Id;
            var use = signature.Use;
            entry.Click += (_, _) =>
            {
                if (editor is not null)
                {
                    editor.SignatureId = id;
                    editor.Tool = use == SignatureUse.Initials ? EditorTool.Initials : EditorTool.Signature;
                }

                button.Close();
            };
            panel.Children.Add(entry);
        }

        var draw = Ui.Button("pen-line", T("Neue Unterschrift zeichnen …", "Draw a new signature …"));
        draw.Click += async (_, _) =>
        {
            button.Close();
            if (await PdfDialogs.DrawSignatureAsync(window, SignatureUse.Signature) is { } drawn && editor is not null)
            {
                if (SignatureService.Find(drawn.Id) is not null)
                {
                    editor.SignatureId = drawn.Id;
                    editor.Tool = EditorTool.Signature;
                }
                else
                {
                    window.ShowMessage(T("Klicken Sie auf die Stelle, an der die Unterschrift stehen soll.", "Click the spot where the signature should go."), InfoSeverity.Info, isClosable: true);
                    editor.PlaceOnNextClick(drawn);
                }
            }
        };
        var manage = Ui.Button("settings", T("Signaturen verwalten …", "Manage signatures …"));
        manage.Click += (_, _) =>
        {
            button.Close();
            window.ShowBackstage(App.SignaturesPageId);
        };
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0), Children = { draw, manage } });
        return panel;
    }

    private static TextBlock Heading(string text) => new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(2, 0, 0, 4) };
}
