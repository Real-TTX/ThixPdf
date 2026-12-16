using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using MatDesktop;
using ThixPdf.Core.Business;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Pages;
using ThixPdf.Shell;

namespace ThixPdf.UiTests;

/// <summary>
/// ThixPdf in English (MatDesign docs/LANGUAGES.md, section 6): the program is drawn in English exactly as <c>--snapshot</c> draws it (the window with the sample
/// lease, every scene – comment, form, sign, pages, design, the signature and stamp pages, print –, the backstage pages, Einstellungen, Info, the cloud pages, the
/// dialogs, the setup), and every text a person reads or hears in each picture is looked at: the text of a text block, the content and header of a control, a
/// watermark, a tooltip, the name for a screen reader, the title, description, label and hint of MatDesktop's rows and fields. On top, every tab, group and item of
/// the ribbon (contextual tabs too) and every command (label, description, search words). A text with ä, ö, ü or ß or with a German word of <see cref="GermanWord"/>
/// is a finding, unless <see cref="IsData"/> says it is data (the sample document, the library's standard stamps, names on the disk …).
/// </summary>
public sealed partial class LanguageTests
{
    /// <summary>Texts that are German on purpose everywhere: the name of a language in itself.</summary>
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) { "Deutsch" };

    [GeneratedRegex(@"[äöüÄÖÜß]|\b(?:und|oder|nicht|kein|keine|keinen|mit|ohne|für|bei|auf|von|vom|zum|zur|der|die|das|den|dem|des|ist|sind|wird|werden|alle|Alle|Dokument|Dokumente|Datei|Dateien|Seite|Seiten|Einfügen|Ansicht|Speichern|Schließen|Einstellungen|Abbrechen|Zurück|Suchen|Neu|Neue|Neuer|Strg|Umschalt|Entf|Passwort|Kennwort|Anmelden|Abmelden|Bearbeiten|Ordner|Drucken|Kopieren|Ausschneiden|Rückgängig|Wiederholen|Schriftart|Kommentar|Kommentare|Bild|Bilder|Formen|Beenden|Konto|Feld|Felder|Formular|Stempel|Unterschrift|Unterschriften|Signatur|Werkzeuge|Lesezeichen|Notiz|Markieren|Drehen|Uhr|Heute|Gestern|Ja|Nein)\b")]
    private static partial Regex GermanWord();

    [AvaloniaFact]
    public void ThixPdf_speaks_english()
    {
        using var data = new TestData();
        TestApp.PdfMode = true;
        LibraryStore.Reset();
        var found = new SortedSet<string>(StringComparer.Ordinal);
        void Look(string where, string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            text = text.Trim();
            if (!Allowed.Contains(text) && GermanWord().IsMatch(text) && !IsData(text))
            {
                found.Add($"{where}: {text}");
            }
        }

        DocumentApplication.ApplyLanguage("en");
        try
        {
            Assert.False(MatLanguage.IsGerman);
            Snapshot.InspectForTests = (topLevel, name) =>
            {
                if (name.EndsWith("-dark.png", StringComparison.Ordinal))
                {
                    return; // the same texts as in light
                }

                var where = name[..^"-light.png".Length];
                foreach (var text in TextsOf(topLevel))
                {
                    Look(where, text);
                }

                if (topLevel is DocumentWindow window && where.EndsWith("-main", StringComparison.Ordinal))
                {
                    LookAtCommands(window, Look);
                }
            };
            Snapshot.Render(TestData.App, Path.Combine(data.Folder, "english"));
        }
        finally
        {
            Snapshot.InspectForTests = null;
            DocumentApplication.ApplyLanguage("de");
            TestApp.PdfMode = false;
            LibraryStore.Reset();
        }

        Assert.True(found.Count == 0, "German texts in the English program:\n" + string.Join("\n", found));
    }

    [AvaloniaFact]
    public void The_setting_row_offers_the_system_deutsch_and_english_in_english()
    {
        using var data = new TestData();
        DocumentApplication.ApplyLanguage("en");
        try
        {
            var window = TestData.App.NewDocumentWindow();
            window.ShowSettings(SettingsPage.GeneralTab);
            TestData.Settle();
            var row = window.GetVisualDescendants().OfType<MatLanguageRow>().Single();
            Assert.Equal(["Deutsch", "English"], row.Choice.Items.OfType<MatLanguageChoice>().Skip(1).Select(choice => choice.Label));
            Assert.StartsWith("Like the system", row.Choice.Items.OfType<MatLanguageChoice>().First().Label, StringComparison.Ordinal);
            window.Close();
        }
        finally
        {
            DocumentApplication.ApplyLanguage("de");
        }
    }

    /// <summary>
    /// Texts that are data, not texts of the program: the sample lease and what is written into it (document content stays as it is), the names of the sample's
    /// files and folders in "Zuletzt verwendet", the library's standard stamps (fixed ids, synced), the sample signatures, the test app's own definition.
    /// </summary>
    private static bool IsData(string text) => GermanWord().IsMatch(Data.Aggregate(text, (rest, data) => rest.Replace(data, "", StringComparison.Ordinal))) is false;

    private static readonly string[] Data =
    [
        // the test app (the shell's stand-in for ThixPdf's definition)
        "ThixTest", "Ein Testprogramm.", "Testdokument", "Testtext",
        // the sample's files and folders (Snapshot.Isolate: the documents folder, "Zuletzt verwendet", the MatDrive of the sample cloud) and its printer
        @"C:\Users\Anna\Dokumente", "Mietvertrag Musterstraße 12", "Angebot Müller GmbH", "Dokumente", "Büro – Laserdrucker",
        // the library's standard stamps (fixed ids, synced; the descriptions name them as they are)
        "GENEHMIGT", "GEPRÜFT",
    ];

    /// <summary>Every tab, group and item of the ribbon (contextual tabs too) and every command of the window.</summary>
    private static void LookAtCommands(DocumentWindow window, Action<string, string?> look)
    {
        var definition = window.RibbonDefinition;
        look("ribbon", definition.FileLabel);
        foreach (var tab in definition.Tabs)
        {
            look($"ribbon tab {tab.Id}", tab.Label);
            foreach (var group in tab.Groups)
            {
                look($"ribbon group {group.Id}", group.Label);
            }
        }

        foreach (var item in definition.AllItems())
        {
            look($"ribbon item {item.Id}", item.Label);
            look($"ribbon item {item.Id}", item.ToolTip);
        }

        foreach (var command in window.Commands.All)
        {
            look($"command {command.Id}", command.Label);
            look($"command {command.Id}", command.Description);
            foreach (var keyword in command.Keywords)
            {
                look($"command {command.Id} (search word)", keyword);
            }
        }
    }

    /// <summary>What a person reads or hears in a window or dialog, as it is drawn now.</summary>
    private static IEnumerable<string> TextsOf(TopLevel topLevel)
    {
        if (topLevel is Window { Title: { } title })
        {
            yield return title;
        }

        var controls = topLevel.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible)
            .Concat(topLevel.GetLogicalDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible))
            .Distinct();
        foreach (var control in controls)
        {
            foreach (var text in TextsOf(control))
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    yield return text.Trim();
                }
            }
        }
    }

    private static IEnumerable<string?> TextsOf(Control control)
    {
        yield return AutomationProperties.GetName(control);
        yield return ToolTip.GetTip(control) as string;
        switch (control)
        {
            case TextBlock block:
                yield return block.Text;
                break;
            case TextBox box:
                yield return box.Watermark;
                break;
            case MatSettingRow row:
                yield return row.Title;
                yield return row.Description;
                break;
            case MatFormField field:
                yield return field.Label;
                yield return field.Hint;
                break;
            case Avalonia.Controls.Primitives.HeaderedContentControl headered:
                yield return headered.Header as string;
                yield return headered.Content as string;
                break;
            case ContentControl content:
                yield return content.Content as string;
                break;
        }
    }
}
