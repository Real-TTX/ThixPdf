<p align="center"><img src="branding/png/thixpdf-full.png" alt="ThixPdf" width="420"></p>

# ThixPdf

**PDFs ansehen, kommentieren, ausfüllen, unterschreiben, bearbeiten und erstellen – für Windows, macOS und Linux.** Ein Dokumentprogramm der
Thix-Familie: ein Fenster je PDF, Menüband, Backstage („Datei“) und Statusleiste wie in ThixWrite, ThixCalc und ThixShow. Ihre PDFs liegen auf
Wunsch in **MatDrive**, Ihre Signaturen und Stempel sind über die **MatCloud** auf allen Geräten gleich.

![ThixPdf](docs/images/thixpdf-main-light.png)

## Funktionen

| | |
|---|---|
| **Ansehen** | Seiten fortlaufend, gestochen scharf in jedem Zoom (10–500 %, Seitenbreite, ganze Seite), Seitenleiste mit Miniaturen, Lesezeichen und Kommentaren, Suche mit Treffern auf den Seiten, Links, Text markieren und kopieren. |
| **Kommentieren** | Hervorheben, Unterstreichen, Durchstreichen, Wellenlinie (Farben wie Textmarker), Notizen, Textfelder, Freihand, Rechteck, Ellipse, Linie, Pfeil, Stempel (GENEHMIGT, GEPRÜFT, ENTWURF … und eigene, mit Name und Datum). Alles verschieben, Größe ändern, umfärben, löschen – jeder Schritt mit Rückgängig. |
| **Ausfüllen & Signieren** | Formularfelder direkt ausfüllen (Text, Kontrollkästchen, Optionsfelder, Listen; Tab springt weiter), Felder hervorheben. Unterschrift und Kürzel **zeichnen, tippen oder als Bild** – einmal anlegen, mit einem Klick setzen. Häkchen, Kreuz, Datum. **Digital signieren** mit Ihrem Zertifikat (.pfx/.p12). Abflachen. |
| **Gestalten wie in Word** | Menüband **Einfügen**: **Text** (Textrahmen mit Absätzen – klicken und schreiben, Schriftart, Größe, fett, kursiv, unterstrichen, Farbe, Ausrichtung, Aufzählung, Nummerierung, Einzug, Zeilenabstand, Füllung, Rahmenlinie), **Bilder**, **Formularfelder**, **Kopf- und Fußzeile**, **Seitenzahlen**, **Wasserzeichen**. Alles bleibt bearbeitbar, auch nach dem Speichern: auswählen, ziehen, Griffe, Pfeiltasten, Strg+Ziehen kopiert, Vorder- und Hintergrund, Entf. Seitenzahlen zählen mit, wenn Seiten dazukommen. **Noch nicht:** Fließtext über Seiten – ein Textrahmen läuft nicht auf die nächste Seite weiter. |
| **Formulare erstellen** | Textfeld, mehrzeilig, Kontrollkästchen, Optionsfeld, Auswahlliste, Listenfeld, Signaturfeld – ein Klick setzt das Feld, im Tab **Formular** werden Felder verschoben, in der Größe geändert, dupliziert; ein Doppelklick öffnet die Eigenschaften (Name, Auswahl, Pflichtfeld, Schreibschutz, Schriftgröße, Kurzinfo). |
| **Bearbeiten** | Text und Bilder einfügen und später ändern, **Schwärzen** (Inhalt wird wirklich entfernt), Wasserzeichen, Kopf- und Fußzeile, Seitenzahlen ändern oder entfernen. |
| **Seiten** | Drehen, löschen, verschieben, leere Seite, Seiten aus anderen PDFs einfügen, zusammenführen, extrahieren, teilen, zuschneiden. |
| **Erstellen** | Leeres PDF, PDF aus Bildern (Fotos, Scans), mehrere PDFs zu einem. |
| **Schützen** | Kennwort mit AES-256, digitale Signatur, Schwärzen, Abflachen, Dokumenteigenschaften. Digital signierte PDFs werden angehängt gespeichert – die Signatur bleibt prüfbar. |
| **Drucken & Exportieren** | Drucken mit Vorschau (mit oder ohne Kommentare, Farbe oder Graustufen), Seiten als PNG, Text als .txt. |
| **MatCloud** | PDFs in MatDrive öffnen und speichern (wie ThixWrite), Signaturen und Stempel auf allen Geräten; Anmeldung im Browser oder über MatLauncher. |
| **Desktop** | „Anwendung ins Tray minimieren“ (standardmäßig aus: das letzte Fenster beendet ThixPdf; an: Infobereich / Menüleiste mit den zuletzt verwendeten PDFs, ThixPdf läuft nach dem letzten Fenster dort weiter und ist auf dem Mac nur mit offenem Fenster im Dock), Autostart (mit der Tray-Option still im Infobereich), Hell/Dunkel, Updates über das Netz (auf Wunsch vollautomatisch beim Schließen; „Jetzt installieren“ startet ThixPdf danach mit den geöffneten PDFs wieder), Setup ohne Administratorrechte (Windows), App-Bundle (macOS), „Öffnen mit“ für .pdf. |
| **Richtlinien** | `LockConfiguration`, `DisableUpdates`, `DisableCloud`, `DisableFileAssociations`, `DisablePrinting`, `DisableSavedSignatures` – Windows `HKLM\SOFTWARE\Policies\ThixPdf`, macOS Profil `info.schmoldt.thixpdf`. |

| | |
|---|---|
| ![Kommentieren](docs/images/thixpdf-main-comment-light.png) | ![Ausfüllen](docs/images/thixpdf-main-form-light.png) |
| ![Signieren](docs/images/thixpdf-main-sign-dark.png) | ![Signaturen](docs/images/thixpdf-backstage-signatures-light.png) |
| ![Seiten](docs/images/thixpdf-main-pages-light.png) | ![Stempel](docs/images/thixpdf-backstage-stamps-dark.png) |

## Installation

- **Windows:** `ThixPdfSetup.exe` aus den [Releases](https://github.com/Real-TTX/ThixPdf/releases) – installiert für Ihr Konto, ohne Administratorrechte.
- **macOS:** `ThixPdf-macOS-arm64.dmg` (Apple Silicon) bzw. `-x64.dmg` (Intel) öffnen und ThixPdf in „Programme“ ziehen.
- **Linux** (x64): `ThixPdf-linux-x64.tar.gz` entpacken und `./install.sh` starten – ohne Root-Rechte; `./install.sh --remove` entfernt es wieder.

Kanäle: `main` → Release (`0.1.<build>-<datum>`), `dev` → Nightly (`nightly-<build>-<datum>`); installierte Versionen aktualisieren sich selbst.

## Entwicklung

```
dotnet build ThixPdf.slnx
dotnet test ThixPdf.slnx
dotnet run --project src/ThixPdf
```

Aufbau, Regeln und Tests: [CLAUDE.md](CLAUDE.md). Plan und Lücken: [docs/PLAN.md](docs/PLAN.md). Logo: [branding/](branding/README.md).
Die PDF-Engine: [src/ThixPdf.Pdf](src/ThixPdf.Pdf/README.md) (PDFium, PDFsharp 6.2.4 – MIT; neuere PDFsharp-Versionen stehen unter AGPL und werden nicht verwendet).

© Matthias Schmoldt
