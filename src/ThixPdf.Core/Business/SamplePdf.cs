using ThixPdf.Core.Documents;
using ThixPdf.Pdf;

namespace ThixPdf.Core.Business;

/// <summary>
/// The sample PDF of the snapshots, the self test and the tests: a two-page residential lease ("Mietvertrag") with a title, paragraphs, a form
/// (tenant, move-in date, pets, signature field) and a few comments – made by the engine, never read from a file. Sample data only: never
/// written into a person's documents.
/// </summary>
public static class SamplePdf
{
    private static readonly PdfColor Ink = new(28, 32, 40);
    private static readonly PdfColor Muted = new(96, 104, 116);

    private static readonly string[] FirstPage =
    [
        "§ 1 Mietsache",
        "Vermietet wird die Wohnung im 2. Obergeschoss rechts des Hauses Musterstraße 12, 10115 Berlin, bestehend aus drei Zimmern, Küche, Bad mit WC, Diele und Balkon. Die Wohnfläche beträgt 78,5 m².",
        "§ 2 Mietzeit",
        "Das Mietverhältnis beginnt am Einzugsdatum und läuft auf unbestimmte Zeit. Es kann von beiden Seiten mit den gesetzlichen Fristen gekündigt werden.",
        "§ 3 Miete und Nebenkosten",
        "Die monatliche Grundmiete beträgt 1.120,00 €. Für Heizung, Wasser und die übrigen Betriebskosten zahlt der Mieter eine Vorauszahlung von 210,00 € monatlich, die jährlich abgerechnet wird.",
        "§ 4 Kaution",
        "Der Mieter leistet eine Kaution in Höhe von drei Grundmieten (3.360,00 €). Sie ist auf einem gesonderten Konto anzulegen und wird nach Ende des Mietverhältnisses mit Zinsen zurückgezahlt.",
    ];

    private static readonly string[] SecondPage =
    [
        "§ 5 Schönheitsreparaturen",
        "Die Wohnung wird renoviert übergeben. Schönheitsreparaturen während der Mietzeit übernimmt der Mieter, soweit sie durch seine Nutzung erforderlich werden.",
        "§ 6 Tierhaltung",
        "Kleintiere dürfen gehalten werden. Für Hunde und Katzen ist die Zustimmung des Vermieters nötig; sie darf nur aus wichtigem Grund verweigert werden.",
        "§ 7 Schlussbestimmungen",
        "Änderungen und Ergänzungen dieses Vertrags bedürfen der Textform. Sollte eine Bestimmung unwirksam sein, bleibt der Vertrag im Übrigen wirksam.",
    ];

    /// <summary>The lease as PDF bytes (A4, two pages, a form, comments).</summary>
    public static byte[] Contract()
    {
        byte[] bytes;
        using (var file = PdfFile.CreateEmpty())
        {
            file.InsertBlankPage(0, PdfDocument.A4Width, PdfDocument.A4Height);
            file.InsertBlankPage(1, PdfDocument.A4Width, PdfDocument.A4Height);
            file.SetMetadata(new PdfMetadata { Title = "Mietvertrag Musterstraße 12", Author = "Hausverwaltung Beispiel GmbH", Subject = "Wohnraummietvertrag" });
            file.AddText(0, new PdfRect(72, 64, 451, 32), "Mietvertrag über Wohnraum", 22, Ink);
            file.AddText(0, new PdfRect(72, 100, 451, 36), "zwischen der Hausverwaltung Beispiel GmbH (Vermieter) und dem unten genannten Mieter", 10.5, Muted);
            var y = WriteParagraphs(file, 0, FirstPage, 150);
            file.AddText(0, new PdfRect(72, y + 10, 200, 16), "Mieter", 10, Muted);
            file.AddText(0, new PdfRect(300, y + 10, 200, 16), "Einzugsdatum", 10, Muted);
            file.AddText(0, new PdfRect(90, y + 62, 300, 16), "Haustiere vorhanden", 10, Ink);
            y = WriteParagraphs(file, 1, SecondPage, 72);
            file.AddText(1, new PdfRect(72, y + 20, 200, 16), "Unterschrift Mieter", 10, Muted);
            file.AddText(1, new PdfRect(320, y + 20, 200, 16), "Unterschrift Vermieter", 10, Muted);
            file.AddPageNumbers([0, 1], "Seite {page} von {pages}", PdfPagePosition.BottomCenter, 9, Muted);
            bytes = file.Save();
        }

        var firstFieldsTop = 150 + Height(FirstPage) + 26;
        bytes = PdfDocumentTools.AddFormField(bytes, new PdfNewField { PageIndex = 0, Kind = PdfNewFieldKind.Text, Name = "Mieter", Rect = new PdfRect(72, firstFieldsTop, 200, 22), Tooltip = "Vor- und Nachname" });
        bytes = PdfDocumentTools.AddFormField(bytes, new PdfNewField { PageIndex = 0, Kind = PdfNewFieldKind.Text, Name = "Einzugsdatum", Rect = new PdfRect(300, firstFieldsTop, 140, 22), Tooltip = "TT.MM.JJJJ" });
        bytes = PdfDocumentTools.AddFormField(bytes, new PdfNewField { PageIndex = 0, Kind = PdfNewFieldKind.CheckBox, Name = "Haustiere", Rect = new PdfRect(72, firstFieldsTop + 34, 13, 13) });
        var signatureTop = 72 + Height(SecondPage) + 40;
        bytes = PdfDocumentTools.AddFormField(bytes, new PdfNewField { PageIndex = 1, Kind = PdfNewFieldKind.Signature, Name = "UnterschriftMieter", Rect = new PdfRect(72, signatureTop, 200, 50) });

        using var filled = PdfFile.Open(bytes);
        if (filled.GetFormFields(0).FirstOrDefault(field => field.Name == "Mieter") is { } tenant)
        {
            filled.SetFieldText(0, tenant.AnnotationIndex, "Anna Berger");
        }

        if (filled.Search("drei Grundmieten (3.360,00 €)", matchCase: true, wholeWord: false).FirstOrDefault() is { } deposit)
        {
            filled.AddMarkup(deposit.PageIndex, PdfMarkupKind.Highlight, [.. deposit.Rects.Select(PdfQuad.FromRect)], new PdfColor(255, 225, 77), "Anna Berger");
        }

        if (filled.Search("78,5 m²", matchCase: true, wholeWord: false).FirstOrDefault() is { } area && area.Rects.Count > 0)
        {
            var rect = area.Rects[0];
            filled.AddNote(area.PageIndex, new PdfPoint(rect.Right + 6, rect.Y - 4), "Bitte Wohnfläche mit dem Grundriss abgleichen.", new PdfColor(255, 211, 61), "Anna Berger");
        }

        return filled.Save();
    }

    /// <summary>Writes headings and paragraphs from <paramref name="top"/>; returns the y under the last one.</summary>
    private static double WriteParagraphs(PdfFile file, int page, IReadOnlyList<string> lines, double top)
    {
        var y = top;
        foreach (var line in lines)
        {
            var isHeading = line.StartsWith('§');
            var height = isHeading ? 20 : LinesOf(line) * 15 + 8;
            file.AddText(page, new PdfRect(72, y, 451, height), line, isHeading ? 12.5 : 10.5, isHeading ? Ink : Muted);
            y += height + (isHeading ? 2 : 6);
        }

        return y;
    }

    private static double Height(IReadOnlyList<string> lines) => lines.Sum(line => line.StartsWith('§') ? 22 : LinesOf(line) * 15 + 14);

    /// <summary>About how many lines a paragraph takes at 10.5 pt on 451 pt (~95 characters per line).</summary>
    private static int LinesOf(string text) => (int)Math.Ceiling(text.Length / 92.0);
}
