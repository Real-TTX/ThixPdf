# CLAUDE.md

Guidance for working in this repository. Keep it in sync with the code: update it whenever architecture, interfaces or conventions change.
The plan and the gaps are in `docs/PLAN.md` (German).

## What ThixPdf is

The **PDF program** of the Thix apps for **Windows and macOS** (like PDF X, Acrobat Reader, PDF-XChange): view, search, comment (highlight,
underline, strike-through, notes, text boxes, freehand, shapes, stamps), **fill forms**, **sign** (drawn, typed or a picture; digitally with a
certificate), **create forms** (text, check box, radio, list, signature fields), **edit** (text, images, redaction, watermark, page numbers),
**page tools** (rotate, delete, move, insert, merge, extract, split, crop), **create PDFs** (blank, from pictures, merged), protect with a password
(AES-256), print, export as pictures or text. A **document program** (MatDesign DESK-11): a window per document with the ribbon, the backstage and
the status bar – the shell comes from **ThixOffice** (the reference document program), the PDF from the engine. **ThixCloud** (MatCloud, sibling
repository `../MatCloud`, app id `pdf`, contract 1.9.0): PDFs open and save in **ThixDrive** (a guest of the Drive like ThixWrite), signatures and
stamps travel in the **general sync** (collections `signatures`, `stamps`). UI language German (the document programs say **"Sie"**); code,
comments and identifiers English.

Stack: **.NET 10** (`global.json` 10.0.100, latestMinor), C#, **Avalonia 11.3.22** with **MatDesktop 0.3.1** (a COPY in `src/ThixPdf/MatDesktop/`),
**PDFium** (bblanchon.PDFium.* 160.0.8179, own `LibraryImport` bindings), **PDFsharp 6.2.4 – pinned: 6.5.0 and later are AGPL-3.0, never update**,
SkiaSharp 2.88.9 (the one Avalonia uses), xunit + Avalonia.Headless.

## Build / run / test

- `dotnet build ThixPdf.slnx` – expected: 0 warnings, 0 errors. On Windows the desktop projects target `net10.0-windows10.0.19041.0`, elsewhere
  `net10.0` (`DesktopTargetFramework` in `Directory.Build.props`); the engine `ThixPdf.Pdf` stays `net10.0`.
- `dotnet test ThixPdf.slnx`:
  - `tests/ThixPdf.Pdf.Tests` – the engine on PDFs made in the tests (render, text, search, every annotation kind, forms filled and created,
    pages, content tools, password, digital signature, coordinates under every rotation).
  - `tests/ThixPdf.Tests` – the core: the shell's services (from ThixOffice: definition and version, settings, recent list, atomic save, recovery,
    install/uninstall/file types in an in-memory registry, autostart, updates, policies, commands, ThixCloud and ThixDrive against `SampleCloud`), the
    PDF document model (`PdfDocumentTests`), signatures and stamps with the sync of two computers (`LibraryTests`), the tool checks (`PdfToolTests`).
  - `tests/ThixPdf.UiTests` – headless: the shell with a small test app (`TestApp`: window, backstage pages, keys, unsaved prompt, ThixDrive), the
    house rules (no literal colour outside `MatDesktop/` – document colours come from `ColorValue`/`MarkupPalette` of the core; the copies of MatDesktop
    and of the MatCloud contract unchanged), and ThixPdf's editor (`PdfEditorTests`).
  Tests never touch real documents, settings, the registry, the Keychain or LaunchAgents.
- **Snapshots:** `dotnet run --project src/ThixPdf -- --snapshot docs/images` draws every window headless (light, dark) from the sample lease
  (`SamplePdf`) and a sample library (`PdfSnapshots`): `thixpdf-main`, `-main-comment`, `-main-form`, `-main-sign`, `-main-pages`, the backstage
  pages (`-backstage-signatures`, `-signature-form`, `-stamps`, `-print`, the shell's), dialogs, setup. A new scene: `App.SnapshotScenes` + `PdfSnapshots`.
- `ThixPdf.exe --self-test <report>` checks the published (trimmed) program: the shell's checks plus `PdfSelfTest` (PDFium draws, text, annotations
  and forms across a save, PDFsharp fields, AES-256, a digital signature with a certificate made for the test). CI runs it after every Windows publish.
- **The MatCloud contract** (`src/ThixPdf.Core/MatCloud/`) is a COPY: change it in MatCloud, copy with `node ../MatCloud/tools/contract-copy.js src/ThixPdf.Core`.
- **MatDesktop** (`src/ThixPdf/MatDesktop/`) is a COPY from MatDesign (branch `feature/ribbon`, 0.3.1): `node ../MatDesign-ribbon/tools/matdesktop-copy.js src/ThixPdf`.
  Symbols the sprite lacks (pointer, hand, rotate, stamp, signature …) are resources of `App.axaml` (`MatIcon.<name>`) until MatDesign has them.
- Icons: `cd tools && npm install && node render-icons.js` renders `branding/*.svg` into `branding/png` and `src/ThixPdf/Assets` (`--preview <png>`).
- `THIXPDF_DATA_DIR=<folder>` runs an own instance with its own data.
- `scripts/package-macos.sh` builds `ThixPdf.app` (PDF as a document type, rank Alternate), the update zip and the dmg.

## Map

```
src/ThixPdf.Pdf          THE PDF engine, no UI, no app concerns (README.md there): PdfFile (PDFium: open with password, render whole/clip, text,
                         search, outline, links, annotations, form fill environment, pages, content, save full/incremental, ELEMENTS: text frames,
                         pictures, watermark, header/footer as marked page content that stays editable – PdfFile.Elements), PdfTextFrame +
                         PdfTextFrameLayout (THE layout of a text frame: the page is written and the editor draws from it), PdfDocumentTools
                         (PDFsharp: create/remove/move/change/copy form fields, AES-256 encrypt/decrypt, digital signature), display-space
                         coordinates (points, top-left, rotation applied), one global lock (PdfiumLibrary.Gate). German exception messages.
src/ThixPdf.Core         (no UI) the shell's core from ThixOffice + ThixPdf's business layer (static classes)
  Models/                AppDefinition (+ ThixPdfApp: id thixpdf, accent #BE123C, .pdf, cloud app pdf), AppSettings, CloudSettings, DriveOrigin,
                         RecentDocument, Printing, InstallerConfig, Library (SavedSignature, SavedStamp, LibraryData, tombstones), ColorValue +
                         MarkupPalette (the document's colours), BusinessException
  Documents/             AppDocument (the shell's base), PdfDocument (the engine's PdfFile + undo/redo by byte snapshots, Edit/Transform/Load,
                         Edited(PdfChange), a structure change refreshes watermark + header/footer, incremental save of signed files, AES-256), DocumentPassword (+ PasswordRequired/WrongPassword)
  Commands/              AppCommand, AppValueCommand, CommandRegistry (+ CommonCommandIds)
  Business/              DocumentService, DocumentFiles, RecentDocuments, SettingsService, AccessPolicy (+ DisableSavedSignatures), CloudService,
                         DriveService, PrintService, InstallService, InstallerOptions, FileAssociations, AutostartService, UpdateService
                         (automatic: installed when the app ends, no restart; "Jetzt installieren": every window closes - the last one
                         does not end the app then - and the update starts it again with "--restart" and the open PDFs, carried over
                         by the marker "reopen-after-update" in the update folder), MacAppBundle; SignatureService, StampService (CRUD, every
                         check, standard stamps with fixed ids), LibrarySyncService (general sync loop), PdfToolService (page ranges, field
                         names, split, certificate), PageDesignService (watermark, header/footer, page numbers, quick fields and field
                         properties – the dialogs' checks), TextFrameEditing (typing, deleting, looks of characters and paragraphs, lists,
                         caret moves on a PdfTextFrame), SamplePdf
  Infrastructure/        AppInfo, AppPaths, AppClock, JsonFileStore, LibraryStore (library.json), TokenStore, Log, ProblemReports, UserRegistry …
  Platform/              printing (GDI / CUPS), shell links, toasts, macOS file associations, SampleCloud (MatCloud in memory)
  MatCloud/              COPY of MatCloud's contract 1.9.0
src/ThixPdf              (Avalonia app)
  App, Program, AppProgram, DocumentApplication (start, single instance, setup modes, tray + autostart = background mode, recovery, exit)
  Shell/                 DocumentWindow (title bar + quick access + search, ribbon, message bar, editor, status bar, backstage), DocumentEditor,
                         RibbonBinding/RibbonItems, DocumentBackstage (+ NewTile), DocumentStatusBar, CommandSearchBox, CommandMenu, FileDialogs
  Editor/                PdfEditor (+ .Input: tools, THE selection (annotation | element | field), drags, keys, overlays; .Actions: stamps,
                         signatures, redact, crop, digital signature; .Elements: text frames written in place, pictures, arrange, nudge; .Fields:
                         designing the form – quick insert, move, resize, properties; .Pages: page tools, watermark, header/footer, page numbers),
                         TextFrameEditor (the text of a frame on the page: caret, selection, looks, lists, clipboard, own undo – ITextField),
                         PdfDesignCommands (+ ids: Schriftart … Anordnen, Felder bearbeiten, Kopf- und Fußzeile), PagesPanel (layout, tiles, overlays; .Input), PageRenderer
                         (ONE worker, tiles of 512 px + previews, LRU), PdfSidebar (Seiten | Lesezeichen | Kommentare), PdfFindBar, PdfCommands
                         (+ PdfCommandIds), PdfRibbon (Einfügen like Word; contextual Kommentar, Text, Bild, Feld; aliases "id@tab"), PdfGalleries, PdfContextMenu, PdfPrinting
  Pages/                 New/Open/SaveAs/Print/Settings/About (shell), DriveBrowser, SignaturePages (list + form), StampPages (list + form)
  Controls/              ListLayout<T> / EditLayout (THE list page and THE create/update page), ListToolbar, Pager, ActionBar, FormFields,
                         FormErrors, InfoBar, IconLabel, StatePill/EmptyState, DataTable, SignatureVisuals (SignaturePad, SignaturePreview,
                         StampPreview, LibraryPictures), SelectionHandles, RibbonFlyoutButton, FindBarBase
  Dialogs/               AppDialog, QuestionDialog, PasswordDialogs, DriveDialogs, PdfDialogs (+ FormDialog), ProblemReportDialog
  Tray/                  AppTray (MatTray: open, new, open …, recent documents, settings, log folder, update, quit)
tests/                   ThixPdf.Pdf.Tests, ThixPdf.Tests, ThixPdf.UiTests
```

## Conventions

- **Microsoft C# coding conventions**, file-scoped namespaces, `_camelCase` fields, human-readable names, early returns, no needless nesting.
- **Business layer = static classes.** The UI never touches files, the registry, HTTP or the engine's bytes directly for a rule: checks **and
  permission checks** (AccessPolicy: LockConfiguration, DisableUpdates, DisableCloud, DisableFileAssociations, DisablePrinting,
  DisableSavedSignatures) live in the core. Errors are `BusinessException(message, field)`; forms show them at the field.
- **Every change of a PDF** goes through `PdfDocument.Edit` / `Transform` (one undo step, `Edited` with the touched pages). The editor reads
  annotations, fields, links and text once per state and forgets them on `Edited`. PDFium is never called on the UI thread for drawing:
  `PageRenderer` renders on its worker (the engine's lock serialises).
- **Elements stay editable** (like objects in Word): everything ThixPdf writes into page content – text frames, pictures, watermark, header/footer
  (page numbers) – is marked with its settings and found again after saving (`PdfFile.GetElements`); moving, changing or removing it rewrites
  only its content. Comments stay annotations, form fields stay fields (moved and changed with PDFsharp, `PdfDocumentTools.SetFormFieldRect` …).
  A text frame is written and drawn from ONE layout (`PdfTextFrameLayout`); the editor (`TextFrameEditor`) draws the standard fonts with their
  screen twins (Arial, Times New Roman, Courier New). Selection: one of annotation, element, field (`PdfEditor.SelectedAnnotation/Element/Field`);
  the tab Formular turns fields into objects to arrange (`IsDesigningForm`).
- **Signed files** are saved incrementally (their signed bytes stay); a digital signature is the last change and is saved at once.
- **Sync rules:** general sync of MatCloud, app `pdf`; last writer wins by UpdateDate; deletions are tombstones; standard stamps have fixed ids;
  another account starts from revision 0 and gets everything of this computer; under DisableSavedSignatures signatures neither stay nor sync.
- **UI rules (the owner's):** CRUD = list page (`ListLayout`) + create/update page with delete (`EditLayout`); toolbar above lists (search, filter,
  sort); actions below, left-aligned, positive to negative, delete with a gap; buttons in one row (Speichern, Zurück … Löschen); icons where they
  help; reusable controls in Controls/ (no static state: several on one page work); hide what does not apply (the signature form shows only the
  fields of Zeichnen/Tippen/Bild); tabs for areas; cards keep their distance; About from the version at the foot of the backstage.
  **Chrome colours only from MatDesktop's theme**; the one literal is the accent `#BE123C`; the document's colours (ink, markers, stamps) are data
  of the core.
- **Platforms:** one code base; differences behind `OperatingSystem.IsWindows()/IsMacOS()`. macOS cannot be checked from Windows: CI builds and
  tests it with the macOS PDFium.
- Edit text files with the editor tools (UTF-8): Windows PowerShell 5.1 `Get-Content`/`Set-Content` double-encode umlauts.

## Versioning, branches, CI

- `Directory.Build.props` holds major/minor. CI sets `Channel`, `BuildNumber` (GitHub run number), `BuildDate`: release `0.1.42-20261126` (main),
  nightly `nightly-43-20261126` (dev), local `local-20261126` (everything else).
- Branches: `main` = release, `dev` = nightly. **Commits are authored by Matthias Schmoldt only – no co-author trailers, no other names (also not in
  branch names), no "generated with" lines.**
- `.github/workflows/desktop.yml` (every branch; publishing only main/dev): Windows (test with blame-hang, publish win-x64 single file, self test,
  `ThixPdfSetup.exe`), macOS (test, publish osx-arm64/osx-x64, `scripts/package-macos.sh`), publish (manifest `thixpdf-update.json` with the
  packages that were built and `installer` from `src/ThixPdf/installer.json`; rolling releases `release-channel` / `nightly-channel`; main also
  `v<version>`). `publish` needs only a green Windows job.
- MatCloud knows the app id `pdf` since contract 1.9.0 (CloudApps.Pdf, a guest of the Drive).
