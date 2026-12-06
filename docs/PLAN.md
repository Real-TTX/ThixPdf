# ThixPdf – Plan

Stand: 26.11.2026 (Version 0.1). Vorbild beim Funktionsumfang: „PDF X: PDF Editor & PDF Reader“ (Microsoft Store 9P3CP9G025RM) – Ansehen,
Markieren (Hervorheben, Unterstreichen, Durchstreichen), Kommentare und Textfelder, Freihand, Wasserzeichen, Stempel, Formulare ausfüllen,
Signieren, Seiten zusammenführen, teilen, extrahieren, drehen und löschen, Lesezeichen, Zoom, Textauswahl, Drucken.

## 1. Architektur

| Schicht | Projekt | Inhalt |
|---|---|---|
| PDF-Engine | `ThixPdf.Pdf` | PDFium (Anzeige, Text, Kommentare, Formulare ausfüllen, Seiten, Inhalt, Speichern) und PDFsharp 6.2.4 (Formularfelder anlegen, AES-256, digitale Signatur). Keine Oberfläche. |
| Kern | `ThixPdf.Core` | Das Dokument-Grundgerüst von ThixOffice (Dateien, Zuletzt verwendet, Wiederherstellung, Einstellungen, Richtlinien, Setup, Updates, Drucken, MatCloud, ThixDrive) und die Geschäftslogik von ThixPdf (PdfDocument, Signaturen, Stempel, Abgleich, Werkzeug-Prüfungen). |
| Oberfläche | `ThixPdf` | Avalonia + MatDesktop 0.5.1: Fenster je Dokument mit Menüband, Backstage, Statusleiste; Editor (Seiten, Werkzeuge, Seitenleiste, Suche); Infobereich und Autostart. |

Entscheidungen:
- **Dokumentprogramm (DESK-11)** statt Menü-App: Wer PDFs bearbeitet, sucht die Funktionen in einem Menüband (wie PDF X, Acrobat, Word).
- **PDFium** für alles, was es kann (schnell, verbreitet, BSD/Apache); **PDFsharp** nur für Formularfelder, Verschlüsselung und digitale
  Signaturen – fest auf **6.2.4 (MIT)**, weil ab 6.5.0 AGPL-3.0 gilt.
- **Rückgängig** über Schnappschüsse der Bytes vor jeder Änderung (höchstens 40 Schritte / 400 MB): robust für jede Art von Änderung.
- **Autostart**: angeboten im Setup und in den Einstellungen, **standardmäßig aus** (wie bei den ThixOffice-Programmen).
- **„Anwendung ins Tray minimieren“** (wie in jeder Thix-App, auch in ThixLaunchers Installationsdialog): **standardmäßig aus** – ein gewöhnliches
  Dokumentprogramm, das letzte Fenster beendet ThixPdf (auch auf dem Mac), jeder Start zeigt ein Fenster. Eingeschaltet: Symbol im Infobereich /
  in der Menüleiste, ThixPdf bleibt nach dem letzten Fenster dort, ein Autostart öffnet kein Fenster, auf dem Mac im Dock nur mit offenem Fenster.

## 2. Stand 0.1

Seit 26.11.2026 (nach Rückmeldung: „Sollte sich beim Erstellen auch wie Word anfühlen“): **Elemente** – Textrahmen mit Absätzen und Formatierung,
Bilder, Wasserzeichen, Kopf- und Fußzeile bleiben bearbeitbar (markierter Seiteninhalt), Formularfelder werden per Klick eingefügt und im Tab
Formular verschoben, in der Größe geändert, dupliziert und in ihren Eigenschaften geändert; Menüband „Einfügen“ wie in Word. ThixPdf steht im
Katalog des ThixLaunchers und auf thixapps.de/apps/pdf.

Fertig: alles aus der Funktionstabelle der README – Ansehen, Kommentieren, Ausfüllen, Signieren (gezeichnet, getippt, Bild, digital),
Formulare erstellen, Bearbeiten (Text, Bild, Schwärzen, Wasserzeichen, Seitenzahlen), Seitenwerkzeuge, Erstellen, Kennwort, Drucken,
Exportieren, ThixDrive, Abgleich von Signaturen und Stempeln, Infobereich, Autostart, Setup, Updates, CI.

## 3. Lücken und nächste Schritte

| Thema | Was fehlt | Idee |
|---|---|---|
| Fremden Text ändern | Was ThixPdf einfügt, bleibt bearbeitbar (Elemente); Text und Bilder, die andere Programme geschrieben haben, lassen sich nur schwärzen | Textobjekte und Bilder der Seite als Elemente anbieten (verschieben, löschen; Text mit Ersatzschrift neu setzen) |
| Fließtext über Seiten | Textrahmen laufen nicht auf die nächste Seite weiter (Entscheidung 26.11.2026: erst Textrahmen) | Verkettete Rahmen: der Rest eines Rahmens fließt in einen Rahmen der nächsten Seite, neue Seiten nach Bedarf |
| Textrahmen über Bildern | Beim Schreiben deckt der Rahmen seine Fläche ab (Papier oder Füllung) – darunterliegender Inhalt ist kurz verdeckt | Die Seite ohne das Element rendern, solange es bearbeitet wird |
| Lesezeichen bearbeiten | Lesezeichen werden angezeigt, nicht angelegt | PDFsharp `PdfOutline` |
| Seiten per Ziehen umsortieren | Umsortieren über „Nach vorne/hinten“ | Drag & Drop in den Miniaturen |
| OCR | Gescannte PDFs haben keinen Text | Windows.Media.Ocr / Apple Vision, Text als unsichtbare Ebene |
| Konvertieren | Kein Export nach Word/Excel | Text mit Layout nach .docx über ThixWrite.Core |
| Komprimieren | Keine Bildverkleinerung | Bilder über PDFium lesen, mit Skia neu kodieren |
| XFA-Formulare | Werden angezeigt (Vordergrund), nicht ausgefüllt | PDFium mit XFA-Build |
| Vergleich | Kein Vergleich zweier PDFs | Text je Seite vergleichen |
| Englisch | Oberfläche nur Deutsch (DESK-08) | Ressourcen wie die anderen Thix-Apps |
| macOS | In CI gebaut und getestet, nicht von Hand auf einem Mac geprüft | Druck über CUPS, Dateizuordnung, Schlüsselbund ausprobieren |
