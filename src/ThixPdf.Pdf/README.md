# ThixPdf.Pdf – the PDF engine

A class library (`net10.0`, no UI, no app concerns) that opens, renders, searches, annotates, fills, edits, protects and signs
PDF documents. The app calls it; the engine never touches settings or files of the app – it works on `byte[]`.

## Libraries and why

| Library | Version | Used for |
|---|---|---|
| PDFium (`bblanchon.PDFium.Win32/.macOS/.Linux`) | 160.0.8179 | everything at runtime: parsing, rendering, text, search, annotations, form filling, page tools, content editing, saving (full / incremental), removing encryption, reading signatures. Own `[LibraryImport("pdfium")]` bindings in `Native/` (one file per PDFium header), callbacks as `[UnmanagedCallersOnly]` function pointers. |
| PDFsharp | **6.2.4 exactly** | only what PDFium cannot do: creating / removing AcroForm fields, AES-256 encryption, digital signatures. **PDFsharp 6.5.0 and later are AGPL-3.0 – never update the pinned reference.** |
| SkiaSharp | 2.88.9 (the version Avalonia 11.3.22 uses) | decoding images (PNG, JPEG, WebP, BMP, GIF, EXIF orientation), encoding PNG/JPEG exports (`PdfBitmap.EncodePng/EncodeJpeg`), measuring TrueType text, drawing the visible part of digital signatures. |
| System.Security.Cryptography.Pkcs | 10.0.x | lifts PDFsharp's vulnerable 8.0.1 dependency; also used to verify signatures. |

PDFium and PDFsharp meet only through bytes: PDFium saves (fully, which also removes encryption and repairs what PDFium
tolerates) → PDFsharp opens the bytes, changes them, saves → the app opens the result with PDFium again (`PdfFile.Open`).

## Rules

- **Threading.** PDFium is not thread-safe. Every native call runs inside `lock (PdfiumLibrary.Gate)` (re-entrant, one per process);
  every public member of `PdfFile` takes it. Rendering on worker threads and editing on the UI thread is safe – they are serialised.
  `PdfiumLibrary.EnsureInitialized()` initialises PDFium once (`FPDF_InitLibraryWithConfig`); the engine calls it itself.
  `PdfPageText`, `PdfBitmap` and all info records are immutable snapshots without native resources.
- **Coordinates.** All public coordinates are *display space*: points (1/72 in), origin top-left of the page **as displayed**
  (crop box and `/Rotate` applied). `GetPageInfo(i).Width/Height` is the displayed size. The engine converts to PDF user space with
  its own matrix (crop box ∩ media box, rotation; verified against `FPDF_PageToDevice` for 0/90/180/270° and offset crop boxes).
  Text, stamps and form fields placed on rotated pages read upright.
- **Errors.** One base `PdfException` with German messages; `PdfPasswordException` (`IsWrongPassword`), `PdfFormatException`
  ("Die Datei ist kein gültiges PDF oder beschädigt."). Programming errors (bad index, empty rect) throw the usual `Argument…Exception`s.
- **Resources.** `PdfFile` is `IDisposable` with a finalizer. Pages are loaded lazily into an LRU cache (24 pages) and registered with
  the form module (`FORM_OnAfterLoadPage` / `FORM_OnBeforeClosePage`). The input bytes are copied into native memory for the lifetime
  of the document.

## API by area

- **Open / create / save:** `PdfFile.Open(bytes, password)`, `CreateEmpty()`, `FromImages(images, FitImage | A4 | Letter)`,
  `Save(Full | Incremental)`, `PageCount`, `IsEncrypted`, `Permissions`, `HasForm`, `FormType`, `SignatureCount`, `GetSignatures()`,
  `GetMetadata()` / `SetMetadata()`.
  - `Save(Full)` writes the whole file and is **always unencrypted** (`FPDF_REMOVE_SECURITY`); re-encrypt with `PdfDocumentTools.Encrypt`.
  - `Save(Incremental)` appends the changes to the bytes the document was opened from: existing digital signatures stay valid and an
    encrypted document stays encrypted with its original security handler (same passwords). A document created in memory falls back to a full save.
- **View:** `GetPageInfo` (loads the page), `GetPageSize` (cheap, no parsing – use it for the initial layout),
  `Render(page, scale[, clip], options)` → BGRA premultiplied (`PdfRenderOptions`: annotations, form fields via `FPDF_FFLDraw`,
  Acrobat-like field tint, grayscale, background, LCD text), `GetOutline`, `GetLinks`.
- **Text:** `GetText(page)` → `PdfPageText` (`Text` with one char per character index, `CharBox`, `HitTest`, `GetRects` merged per line,
  `GetString` for copying: ligatures expanded, soft hyphens removed, line breaks as `Environment.NewLine`), `Search` (all pages, lock
  released between pages, cancellable) and `SearchPage`.
- **Annotations:** `GetAnnotations` (no widgets, links, popups), `AddMarkup`, `AddNote`, `AddInk`, `AddShape` (rectangle, ellipse,
  line, arrow), `AddTextBox`, `AddImageStamp`, `AddVectorStamp`, `SetAnnotationRect`, `SetAnnotationContents`, `SetAnnotationColor`,
  `RemoveAnnotation`, `Flatten`. Indices are positions in `/Annots`: `Add*` returns the new index; later indices shift after
  `RemoveAnnotation`, `Redact` and `Flatten`. Re-read `GetAnnotations` after every change.
- **Forms:** `GetFormFields`, `SetFieldText`, `SetFieldChecked`, `SetFieldSelection` – all through PDFium's form fill module (focus,
  select all, replace, kill focus / space key / `FORM_SetIndexSelected`), so PDFium regenerates the appearances.
- **Pages:** `RotatePages`, `DeletePages`, `MovePages` (destination = index of the first moved page afterwards), `InsertBlankPage`,
  `ImportPages`, `ExtractPages`, `SetCropBox`.
- **Content:** `AddText`, `AddImage`, `AddWatermark`, `AddPageNumbers`, `Redact`, `MeasureTextHeight`.
- **`PdfDocumentTools` (PDFsharp, bytes in → bytes out):** `AddFormField`, `RemoveFormField`, `Encrypt` (AES-256, revision 6),
  `Decrypt` (via PDFium), `SignDigitally` (PKCS#12 certificate, SHA-256, `adbe.pkcs7.detached`, optional time stamp server),
  `RequiresPassword`. The input may be encrypted (pass the password); the result is never encrypted.

## How things are stored

- Every annotation the engine creates has `/NM` (GUID), `/T` (author), `/M` and `/CreationDate`, `/F` = Print and `/ThixPdf` = the
  kind name (`Highlight`, `Note`, `Ink`, `Rectangle`, `Ellipse`, `Line`, `Arrow`, `TextBox`, `Signature`, `Stamp`, `Image`), plus
  `/ThixPdfColor` (`#RRGGBBAA`), `/ThixPdfName`, `/ThixPdfWidth`, `/ThixPdfFontSize`, `/ThixPdfBackground` where needed.
- Markup, notes, ink, lines/arrows (ink annotations) and rectangles/ellipses (Square/Circle) get their appearance from PDFium.
  Text boxes, image stamps and vector stamps are Stamp annotations whose appearance consists of real page objects
  (`FPDFAnnot_AppendObject`) built in a private canvas far outside the page, so that the appearance box never equals the rect and every
  viewer scales the appearance with the rect. Text boxes are laid out again when their rect, text or colour changes.
- **Fonts for new text** (text boxes, `AddText`, watermarks, page numbers): text that WinAnsiEncoding can represent – all of German
  incl. äöüß, €, „“, – – uses the standard Helvetica font (not embedded). Other text embeds a TrueType font of the system (Windows: Arial,
  Segoe UI, Tahoma …; macOS: Arial / Arial Unicode in `/System/Library/Fonts/Supplemental`; Linux: DejaVu, Liberation, Noto) as CID font
  with ToUnicode, so it stays extractable. If no such font exists, Helvetica is used and unsupported characters become "?".
- New form fields get complete appearance streams (`/On`/`/Off` states for check boxes and radio buttons, `/MK /R` and a rotated
  appearance on rotated pages), `/DA` with `/Helv` (`/ZaDb` for check marks) from the form's `/DR`; `/NeedAppearances` is not set.

## PDFium vs. PDFsharp

| Task | Engine |
|---|---|
| open, render, text, search, outline, links, annotations, form filling, page tools, content, flatten, redaction, save, decrypt, metadata (as an appended incremental update), read signatures | PDFium |
| create / remove form fields, encrypt (AES-256), digital signature | PDFsharp 6.2.4 |
| image decoding, PNG/JPEG export, text measuring, signature appearance picture | SkiaSharp |

## Known limits

- XFA-only forms (`FormType == XfaFull`) cannot be shown or filled (PDFium is built without XFA). JavaScript is not run.
- `SetAnnotationColor` throws for annotation kinds whose appearance PDFium cannot redraw (e.g. FreeText or Stamps of other programs).
  Moving / resizing such annotations works (their appearance is scaled to the new rect).
- Annotation opacity is one value per annotation (`/CA` = the stroke colour's alpha); the fill of rectangles/ellipses uses the same opacity.
- Redaction removes whole text objects (no splitting): neighbouring words of the same text object disappear too; a form XObject shared by
  several pages is changed everywhere; form fields (widgets) in the area are not removed – flatten first if their values must go.
  Images whose pixels are blackened are re-encoded losslessly and may lose a soft mask (transparency).
- Text boxes (annotation appearances) with non-WinAnsi characters embed the complete system font (≈0.5–1 MB, once per document):
  PDFium subsets embedded fonts only for page content (`AddText` is subset to a few KB).
- Digital signatures: PDFsharp 6.2.4 cannot sign incrementally – signing rewrites the file, so earlier signatures become invalid; the
  field is always named "Signature1"; `ContactInfo` is not written by PDFsharp. `GetSignatures().IsIntact` checks the integrity of the
  signed bytes, not the certificate's trust chain.
- Pages imported with `ImportPages`/`ExtractPages` keep their widgets but these are not part of the target's AcroForm.
- `SetMetadata` does not update an XMP metadata stream.
- `PdfPageText.Text` maps characters outside the BMP to U+FFFD (one char per index); `GetString` returns them correctly.
- Trimmed publishing: PDFsharp uses reflection – root its assemblies (`PdfSharp`, `PdfSharp.Cryptography`, …) in the app.
