# ThixPdf – Logo

Ein Blatt mit Eselsohr, darauf eine Textzeile, eine Zeile in der Akzent-Tönung markiert und eine Unterschrift (ein Schnörkel
mit Schlaufe) auf ihrer Unterschriftslinie: **lesen, markieren, unterschreiben**. Auf einer karminroten Thix-Kachel.
Vom „beschriebenen Blatt mit Stift“ von ThixWrite unterscheidet es sich durch Farbe, Markierung und Unterschrift. Die kleinen
Größen behalten nur das Blatt und den Schnörkel.

| Farbe | Wert | Einsatz |
|---|---|---|
| Akzent (Karmin) | **#BE123C** | Wortmarke „Pdf“, Schnörkel, markierte Zeile; weißer Text darauf **6,3 : 1** (WCAG AA, auch für kleinen Text) |
| Verlauf der Kachel | **#F2557A → #A10E33** | `x1=0 y1=0 x2=0.4 y2=1`, wie bei allen Thix-Apps |
| Kachel klein (einfarbig) | **#C8173F** | `logo-small.svg`, Plakette von `logo-document-small.svg` (weiß darauf 5,8 : 1) |
| dunkles Karmin | **#7A0D2A** | Wolke in `logo-cloud.svg` |
| Tönungen | `#FFB8CA` Markierung, `#F5B3C3` Eselsohr, `#EBC6D0` Textzeile und Unterschriftslinie, Blatt `#FFFFFF → #FDEDF1` | nur im Icon |

Alle Detailstufen liegen auf einem 256er-Raster; die Kachel ist `x=16 y=16 width=224 height=224 rx=52`.

| Datei | Detailstufe | Einsatz |
|---|---|---|
| `logo-icon.svg` | voll (ab 48 px): Blatt mit Textzeile, markierter Zeile und Unterschrift auf der Verlaufskachel | App-Icon (Windows .ico ab 48 px, macOS .icns), Titelleiste, Über-Seite, Setup |
| `logo-small.svg` | reduziert (16–32 px): Kachel randlos und einfarbig, großes Blatt, nur der kräftige Schnörkel | kleine .ico-Größen, Taskleiste, Favicon, Windows-Tray |
| `logo-tray.svg` | einfarbig, ohne Kachel: Umriss des Blatts mit Eselsohr und Schnörkel | macOS-Menüleiste (Template-Bild, das System färbt es) |
| `logo-cloud.svg` | voll, randlose Kachel mit Wolke (auch „maskable“) | Kachel in der MatCloud und auf Startbildschirmen: `png/thixpdf-cloud-*.png` |
| `logo-document.svg` | Dateisymbol (ab 48 px): weißes Blatt mit Eselsohr, graue Zeilen (die erste markiert), die App-Kachel als Plakette unten rechts | `.pdf`-Dateien im Explorer / Finder |
| `logo-document-small.svg` | Dateisymbol reduziert (16–32 px): kräftiger Umriss, große Plakette | kleine Größen des Dateisymbols |
| `logo-full.svg` | Icon + Wortmarke „Thix**Pdf**“ („Pdf“ im Akzent) | README, Kopfzeilen, Über-Seiten |

Im Windows-Tray nimmt die App – wie ThixGate – das kleine Farb-Icon (`tray-windows.ico` aus `logo-small.svg`): die
Karminkachel liest sich auf heller und dunkler Taskleiste. `logo-tray.svg` ist nur das Template-Bild der macOS-Menüleiste.

`png/` enthält alle gerenderten Größen. Neu erzeugen (nach jeder Änderung an einer SVG):

```
cd tools && npm install && node render-icons.js
node render-icons.js --preview <datei.png>   # alle Größen hell/dunkel, kleine Größen vergrößert, Nachbarn der Familie – ANSEHEN
```

Das Skript rendert mit Playwrights Headless-Shell (nie Edge oder Chrome unter Windows) nach

- `branding/png/` – App-Icon `thixpdf-16 … -1024.png`, macOS-Varianten `thixpdf-mac-*.png` (mit Apples Rand um die Kachel;
  daraus wird das `.icns` gebaut), Dateisymbol `thixpdf-document-*.png` und `thixpdf-document-mac-*.png`, die Wolkenkachel
  `thixpdf-cloud-{180,192,512}.png`, `thixpdf-tray-44.png`, das Logo mit Wortmarke `thixpdf-full.png` und
  `launcher-thixpdf.png` (256 px, für den Katalog von ThixLauncher);
- `src/ThixPdf/Assets/` – `thixpdf.ico` und `thixpdf-document.ico` (16–256 px, 16–32 px aus den reduzierten Stufen),
  `tray-windows.ico`, `tray-macos.png`, `logo-256.png`, `logo-64.png`.

Das Logo liegt außerdem in der MatCloud (`src/MatCloud/wwwroot/img/apps/thixpdf*`).

Farben in den SVGs sind Markenfarben, keine Oberflächenfarben: die Oberfläche selbst nimmt Farben nur aus MatDesktop
(`{DynamicResource Mat.*}`), einziges Literal ist der Akzent der App.
