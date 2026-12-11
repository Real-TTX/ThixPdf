# ThixPdf.Pdf – the PDF engine

A class library (`net10.0`, no UI, no app concerns) that opens, renders, searches, annotates, fills, edits, protects and signs
PDF documents. The app calls it; the engine never touches settings or files of the app – it works on `byte[]`.

## Libraries and why

| Library | Version | Used for |
|---|---|---|
| PDFium (`bblanchon.PDFium.Win32/.macOS/.Linux`) | 160.0.8179 | everything at runtime: parsing, rendering, text, search, annotations, form filling, page tools, content editing, saving (full / incremental), removing encryption, reading signatures. Own `[LibraryImport("pdfium")]` bindings in `Native/` (one file per PDFium header), callbacks as `[UnmanagedCallersOnly]` function pointers. |
| PDFsharp | **6.2.4 exactly** | only what PDFium cannot do: creating / changing / removing AcroForm fields, AES-256 encryption, digital signatures, reading the raw content of a page (names in marked content) and reordering its content streams. **PDFsharp 6.5.0 and later are AGPL-3.0 – never update the pinned reference.** |
| SkiaSharp | 2.88.9 (the version Avalonia 11.3.22 uses) | decoding images (PNG, JPEG, WebP, BMP, GIF, EXIF orientation), encoding PNG/JPEG exports (`PdfBitmap.EncodePng/EncodeJpeg`), measuring TrueType text (fallback fonts of text frames), drawing the visible part of digital signatures. |
| System.Security.Cryptography.Pkcs | 10.0.x | lifts PDFsharp's vulnerable 8.0.1 dependency; also used to verify signatures. |
| System.Text.Json (framework) | – | the settings of elements, **source-generated** (`ElementJsonContext`): the Windows build is trimmed, reflection-based serialization is off there. |
| Font widths from pdf.js | `src/core/metrics.js` | the advance widths of the standard fonts (see "Fonts" below); generated into `Internal/StandardFontMetrics.Widths.cs`. |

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
- **Content:** `AddText`, `AddImage` (a picture element, returns its id), `AddWatermark` and `AddPageNumbers` (plain content, kept for
  existing callers; `AddWatermark` is marked `/Artifact /Watermark`), `Redact`, `MeasureTextHeight`.
- **Elements** (see "Elemente"): `GetElements`, `AddTextFrame`, `GetTextFrame`, `SetTextFrame`, `SetElementRect`, `RemoveElement`,
  `DuplicateElement`, `SetElementOrder`; decorations `Get/Set/RemoveWatermark`, `HasOtherWatermark`, `Get/Set/RemoveHeaderFooter`,
  `RefreshDecorations` (call it after inserting, deleting, moving or rotating pages). `PdfTextFrameLayout.Create(frame, width)` is THE
  layout of text frames (pure C#, any thread): the editor draws text, caret and selection from it, the page content is written from it.
- **`PdfDocumentTools` (PDFsharp, bytes in → bytes out):** `AddFormField`, `RemoveFormField`, `SetFormFieldRect`, `UpdateFormField`,
  `DuplicateFormField`, `Encrypt` (AES-256, revision 6), `Decrypt` (via PDFium), `SignDigitally` (PKCS#12 certificate, SHA-256,
  `adbe.pkcs7.detached`, optional time stamp server), `RequiresPassword`. The input may be encrypted (pass the password); the result is
  never encrypted. Widgets are addressed by `PdfFormField.AnnotationIndex` = the position in the page's `/Annots` (PDFium's index; the PDFium
  save every tool starts with keeps the order).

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
  Moved, changed and copied fields are drawn by the same code (`NormalAppearance`, `FieldAppearances`); a moved widget keeps its `/MK /R`.

## Elemente

Text frames, pictures, the watermark and header/footer are **real page content** that ThixPdf recognises again – also after saving and
opening in any program that keeps the content (it is plain PDF). Every page object of an element carries a content mark (marked content):

```
/ThixPdf << /Id (3f2a…) /Kind (TextFrame) /Data ({"v":1,"box":[…],"turns":0,"frame":{…}}) >> BDC
  … the objects of the element …
EMC
```

- **One mark per element.** The objects share one PDFium mark item (`FPDFPageObj_AddMark` on the first, `FPDFPageObj_AddExistingMark` on the
  others), so PDFium writes one `BDC … EMC` around consecutive objects: the settings are stored once, not per line. Verified with PDFium
  160.0.8179: marks are written by `FPDFPage_GenerateContent`, survive `FPDF_SaveAsCopy` (full and incremental) and reopening, are read back
  (`FPDFPageObj_CountMarks/GetMark`, `FPDFPageObjMark_GetName/GetParamStringValue`; the objects of one `BDC` share one mark handle), and
  unchanged objects keep their marks when a page's content is generated again.
- **Settings** (`/Data`): JSON of `Internal/ElementData` (System.Text.Json, source-generated), **ASCII only** – every other character as
  `\uXXXX` – so the string survives every PDF string encoding (PDFium writes `SetStringParam` bytes as a literal string; this build decodes
  them as UTF-8, older ones as PDFDocEncoding). Text frames: the requested box (user space, `[left, bottom, right, top]`), the covered bounds,
  the page's quarter turns when placed, the frame (paragraphs, runs, a table of styles). Pictures: box, turns, name. Watermark and
  header/footer: their settings (every page carries all of them) plus the page geometry and, for header/footer, the page number and count
  they were written with – `RefreshDecorations` writes a page again only when that differs.
- **Orientation.** Elements live in PDF user space: they keep their place and orientation on the paper when the page is rotated later;
  `GetElements` reports display-space rectangles of the current rotation and `PdfElementInfo.Rotation` (how far the element is turned on the
  screen). Text frames and pictures are written upright for the reader of the page's rotation at the time they are placed; moving/resizing
  keeps that orientation.
- **Text frames** are laid out by `PdfTextFrameLayout` (rules in its XML docs) and written from that very layout: one text object per
  segment (style + font), on justified lines one per word (each at its `CharX`), fill and border (a rectangle behind the text, the border
  inside the frame), underlines as filled rectangles; an empty frame gets an invisible rectangle so it stays findable. Moving, resizing and
  new text write the frame again in place (same id, same stacking position).
- **Pictures** are image objects; moving/resizing changes their matrix. Copies and re-stacking create a new image object: a JPEG is
  taken over as it is (`DCTDecode`), other pictures are rendered at their pixel size with their soft mask (`FPDFImageObj_GetRenderedBitmap`).
- **Watermark and header/footer** are elements too (one per page; kinds `Watermark`, `HeaderFooter`), additionally marked for accessibility
  as `/Artifact << /Type (Pagination) /Subtype (Watermark | Header | Footer) >>` inside the `/ThixPdf` mark. `null` pages = every page, also
  pages added later (`RefreshDecorations`); explicit page lists follow their pages when pages move. `RemoveElement` of a decoration removes it
  from that page only (the others then list their pages).
- **Other programs' watermarks**: page objects inside `/Artifact` marked content whose `/Subtype` is `Watermark` (as Acrobat, PDF-XChange
  and others write them; also via a `/Properties` resource) and that are no ThixPdf element. PDFium cannot read **name** values of mark
  parameters, so for pages that have such marks the engine saves the document once, reads the page's content with PDFsharp and a small
  content lexer (`ContentArtifactScanner`) and matches the artifact sequences in stream order with PDFium's mark groups in object order.
  `RemoveWatermark` cuts these sequences out of the content streams byte by byte (PDFsharp, document reloaded; only sequences that leave
  q/Q and BT/ET balanced); in signed or encrypted documents, or for sequences that cannot be cut cleanly, PDFium removes their objects
  (and writes that stream anew).
- **Redaction** turns every element the area touches into plain content (its marks and stored settings go – a text frame's stored text would
  otherwise keep what was redacted).
- **Stacking order and the page's own content.** PDFium's content generator rewrites a whole content stream when one of its objects
  changes – and loses what it cannot write (inline images, shadings, …). So the engine **never makes the page's own streams dirty**: new
  elements are appended (a new stream), changes are inserted next to the element's own objects (their stream). *Behind* the page's own
  content: when the first object of the page is not ThixPdf's, the new objects are appended, the document is saved, PDFsharp moves that new
  stream to the front of `/Contents` (dropping PDFium's compensating `cm`) and the document is reloaded – not in signed or encrypted
  documents (that would break signatures/encryption): there "behind" means behind ThixPdf's other elements (before the page's first
  element object; in front of everything when the page has no other element).

## Fonts of text frames, watermark and header/footer

- **Standard fonts** (not embedded, tiny files): Helvetica, Times and Courier with bold/italic (`Helvetica`, `Helvetica-Bold`,
  `Helvetica-Oblique`, `Helvetica-BoldOblique`, `Times-Roman`, `Times-Bold`, `Times-Italic`, `Times-BoldItalic`, `Courier`, …), loaded
  with `FPDFText_LoadStandardFont`, for every character of WinAnsiEncoding (all of German, €, „“, –, •). The screen draws them with their
  metric twins Arial, Times New Roman, Courier New (`PdfTextSegment.FontName`).
- **Widths**: the advance widths every reader uses for these fonts (Adobe's Core14 AFM metrics; PDFium's own widths for them are the same,
  checked), as tables by WinAnsi code in `Internal/StandardFontMetrics.Widths.cs`, **generated from pdf.js `src/core/metrics.js` and
  `src/core/encodings.js` (Copyright 2012 Mozilla Foundation, Apache License 2.0)**; the notice is in the generated file. Line heights use
  the vertical metrics of the screen twins (1.15 em for Sans and Serif, 1.13 em for Mono). No kerning.
- **Other characters** (Greek, Cyrillic, Polish …) go segment by segment to the first system font that has them (`SystemFonts`), measured with
  SkiaSharp the way PDFium writes them (whole 1/1000 em, no hinting) and embedded as CID font when written (subset on save); `IsEmbeddedFont`
  and `FontName` (its family name) tell the UI. Regular weight only. Without such a font they become "?".

## PDFium vs. PDFsharp

| Task | Engine |
|---|---|
| open, render, text, search, outline, links, annotations, form filling, page tools, content, elements (marked content), flatten, redaction, save, decrypt, metadata (as an appended incremental update), read signatures | PDFium |
| create / change / copy / remove form fields, encrypt (AES-256), digital signature, name values in marked content, content stream order | PDFsharp 6.2.4 |
| image decoding, PNG/JPEG export, text measuring (fallback fonts), signature appearance picture | SkiaSharp |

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
- Elements: PDFium can only write **string** parameters, so the artifact marks say `/Type (Pagination) /Subtype (Watermark)` (strings, not
  names). Moving an element *behind* the page's own content saves and reloads the document (see "Elemente"; not in signed or encrypted
  documents). A program that rewrites the page content without keeping marked content turns elements into plain content (they stay visible,
  ThixPdf no longer finds them). Fallback characters (non-WinAnsi) are written in the regular weight of the system font; characters outside
  the BMP are laid out as one character, two code units ("??" when no font has them). The watermark and header/footer elements report the
  bounds of their text (header and footer together). `GetWatermark`, `GetHeaderFooter` and `RefreshDecorations` look at every page once
  (cached until pages or decorations change); `HasOtherWatermark` and `RemoveWatermark` look at every page each time.
