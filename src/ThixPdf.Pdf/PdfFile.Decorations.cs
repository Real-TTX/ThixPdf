using System.Globalization;
using ThixPdf.Pdf.Internal;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

/// <summary>
/// The decorations of a document: one watermark and one header/footer, written into their pages as elements (marked additionally as
/// /Artifact /Pagination /Watermark, /Header, /Footer) and recognised again. Every page carries the full settings, so they survive page operations;
/// <see cref="RefreshDecorations"/> brings them up to date.
/// </summary>
public sealed unsafe partial class PdfFile
{
    private const string WatermarkSubtype = "Watermark";

    /// <summary>What the pages carry (null: not scanned since the last change of pages or decorations).</summary>
    private DecorationState? _decorationState;

    /// <summary>ThixPdf's watermark as it was set (null: none). The settings of the first page that carries it.</summary>
    public PdfWatermark? GetWatermark()
    {
        using var scope = Enter();
        return ScanDecorations().Watermark;
    }

    /// <summary>
    /// True when a page carries a watermark of another program (marked content /Artifact with /Subtype /Watermark, as Acrobat, PDF-XChange and
    /// others write them), which <see cref="RemoveWatermark"/> removes too.
    /// </summary>
    public bool HasOtherWatermark()
    {
        using var scope = Enter();
        return FindForeignWatermarks(stopAtFirst: true).Count > 0;
    }

    /// <summary>
    /// Sets the watermark: the one ThixPdf set before goes from every page, the new one comes onto its pages (centred, turned, see-through; upright
    /// for the reader of each page's current rotation). Behind the content: see <see cref="SetElementOrder"/> for how and when that is possible.
    /// </summary>
    public void SetWatermark(PdfWatermark watermark)
    {
        ArgumentNullException.ThrowIfNull(watermark);
        ArgumentNullException.ThrowIfNull(watermark.Text);
        if (string.IsNullOrWhiteSpace(watermark.Text))
        {
            throw new ArgumentException("The watermark needs a text.", nameof(watermark));
        }

        CheckFontSize(watermark.FontSize);
        if (!double.IsFinite(watermark.Rotation))
        {
            throw new ArgumentOutOfRangeException(nameof(watermark), watermark.Rotation, "The rotation must be a finite number.");
        }

        using var scope = Enter();
        ValidatePages(watermark.Pages);
        SetWatermarkCore(watermark);
    }

    /// <summary>
    /// Removes ThixPdf's watermark and the watermarks of other programs from every page. Returns how many pages had one. Other programs' watermarks
    /// are cut out of the page's content streams as they are (the rest of those streams stays byte for byte; the document is saved and reloaded
    /// internally); in signed or encrypted documents, and where a sequence cannot be cut out cleanly, PDFium removes their objects and writes
    /// that content stream anew.
    /// </summary>
    public int RemoveWatermark()
    {
        using var scope = Enter();
        var state = ScanDecorations();
        var foreignPages = FindForeignWatermarks(stopAtFirst: false).Keys.ToList();
        var pages = new SortedSet<int>(state.WatermarkPages);
        pages.UnionWith(foreignPages);
        try
        {
            foreach (var pageIndex in state.WatermarkPages)
            {
                WithPage(pageIndex, (page, _) =>
                {
                    RemoveObjects(page, ReadPageElements(page).Where(e => e.Kind == PdfElementKind.Watermark).SelectMany(e => e.Objects));
                    GeneratePageContent(page);
                });
            }

            if (foreignPages.Count == 0)
            {
                return pages.Count;
            }

            if (CanRewriteFile() && PageContents.RemoveWatermarkArtifacts(SaveCore(PdfSaveMode.Full), foreignPages) is { } cleaned)
            {
                Reload(cleaned);
            }

            foreach (var (pageIndex, indices) in FindForeignWatermarks(stopAtFirst: false))
            {
                WithPage(pageIndex, (page, _) =>
                {
                    RemoveObjects(page, indices.Select(index => PdfiumNative.FPDFPage_GetObject(page, index)).Where(o => o != 0).ToList());
                    GeneratePageContent(page);
                });
            }
        }
        finally
        {
            _decorationState = null;
        }

        return pages.Count;
    }

    /// <summary>ThixPdf's header and footer as they were set (null: none). The settings of the first page that carries them.</summary>
    public PdfHeaderFooter? GetHeaderFooter()
    {
        using var scope = Enter();
        return ScanDecorations().HeaderFooter;
    }

    /// <summary>
    /// Sets header and footer: the ones ThixPdf set before go from every page, the new ones come onto their pages (in front of the content, upright
    /// for the reader of each page's current rotation). All texts empty: like <see cref="RemoveHeaderFooter"/>.
    /// </summary>
    public void SetHeaderFooter(PdfHeaderFooter headerFooter)
    {
        ArgumentNullException.ThrowIfNull(headerFooter);
        CheckFontSize(headerFooter.FontSize);
        if (!(headerFooter.Margin >= 0) || !double.IsFinite(headerFooter.Margin))
        {
            throw new ArgumentOutOfRangeException(nameof(headerFooter), headerFooter.Margin, "The margin must not be negative.");
        }

        using var scope = Enter();
        ValidatePages(headerFooter.Pages);
        SetHeaderFooterCore(headerFooter);
    }

    /// <summary>Removes ThixPdf's header and footer from every page. Returns how many pages had them.</summary>
    public int RemoveHeaderFooter()
    {
        using var scope = Enter();
        var pages = ScanDecorations().HeaderFooterPages.ToList();
        try
        {
            foreach (var pageIndex in pages)
            {
                WithPage(pageIndex, (page, _) =>
                {
                    RemoveObjects(page, ReadPageElements(page).Where(e => e.Kind == PdfElementKind.HeaderFooter).SelectMany(e => e.Objects));
                    GeneratePageContent(page);
                });
            }
        }
        finally
        {
            _decorationState = null;
        }

        return pages.Count;
    }

    /// <summary>
    /// After pages came, went, moved or turned: the watermark and header/footer are written again where they are out of date – "every page" ones
    /// onto every page (also new ones), page numbers and "{pages}" counted anew, explicit page lists follow the pages that carry them. Does nothing
    /// (and changes nothing) when the document has neither.
    /// </summary>
    public void RefreshDecorations()
    {
        using var scope = Enter();
        var state = ScanDecorations();
        if (state.Watermark is null && state.HeaderFooter is null)
        {
            return;
        }

        var count = PdfiumNative.FPDF_GetPageCount(_document);
        var behind = new List<int>();
        try
        {
            if (state.Watermark is { } watermark)
            {
                var targets = watermark.Pages is null ? new SortedSet<int>(Enumerable.Range(0, count)) : new SortedSet<int>(state.WatermarkPages);
                var settings = watermark with { Pages = watermark.Pages is null ? null : targets.ToList() };
                foreach (var pageIndex in targets.Union(state.WatermarkPages).Order())
                {
                    WithPage(pageIndex, (page, geometry) =>
                    {
                        var existing = ReadPageElements(page).Where(e => e.Kind == PdfElementKind.Watermark).ToList();
                        var json = WatermarkJson(settings, geometry);
                        if (existing.Count == 1 && existing[0].Json == json)
                        {
                            return;
                        }

                        if (WriteWatermark(page, geometry, settings, existing.FirstOrDefault()?.Id))
                        {
                            behind.Add(pageIndex);
                        }

                        RemoveObjects(page, existing.SelectMany(e => e.Objects));
                        GeneratePageContent(page);
                    });
                }

                // Before the header/footer appends its own streams: the newest stream of these pages is the watermark's.
                MoveNewContentBehind(behind);
            }

            if (state.HeaderFooter is { } headerFooter)
            {
                var targets = headerFooter.Pages is null ? new SortedSet<int>(Enumerable.Range(0, count)) : new SortedSet<int>(state.HeaderFooterPages);
                var settings = headerFooter with { Pages = headerFooter.Pages is null ? null : targets.ToList() };
                foreach (var pageIndex in targets.Union(state.HeaderFooterPages).Order())
                {
                    WithPage(pageIndex, (page, geometry) =>
                    {
                        var existing = ReadPageElements(page).Where(e => e.Kind == PdfElementKind.HeaderFooter).ToList();
                        var json = HeaderFooterJson(settings, geometry, pageIndex, count);
                        if (existing.Count == 1 && existing[0].Json == json)
                        {
                            return;
                        }

                        WriteHeaderFooter(page, geometry, settings, pageIndex, count, existing.FirstOrDefault()?.Id);
                        RemoveObjects(page, existing.SelectMany(e => e.Objects));
                        GeneratePageContent(page);
                    });
                }
            }
        }
        finally
        {
            _decorationState = null;
        }
    }

    // Writing ---------------------------------------------------------------------------------

    private void SetWatermarkCore(PdfWatermark watermark)
    {
        var count = PdfiumNative.FPDF_GetPageCount(_document);
        var state = ScanDecorations();
        var targets = watermark.Pages is null ? new SortedSet<int>(Enumerable.Range(0, count)) : new SortedSet<int>(watermark.Pages);
        var settings = watermark with { Pages = watermark.Pages is null ? null : targets.ToList() };
        var behind = new List<int>();
        try
        {
            foreach (var pageIndex in targets.Union(state.WatermarkPages).Order())
            {
                WithPage(pageIndex, (page, geometry) =>
                {
                    var existing = ReadPageElements(page).Where(e => e.Kind == PdfElementKind.Watermark).ToList();
                    if (targets.Contains(pageIndex) && WriteWatermark(page, geometry, settings, existing.FirstOrDefault()?.Id))
                    {
                        behind.Add(pageIndex);
                    }

                    RemoveObjects(page, existing.SelectMany(e => e.Objects));
                    GeneratePageContent(page);
                });
            }
        }
        finally
        {
            _decorationState = null;
        }

        MoveNewContentBehind(behind);
    }

    private void SetHeaderFooterCore(PdfHeaderFooter headerFooter)
    {
        var count = PdfiumNative.FPDF_GetPageCount(_document);
        var state = ScanDecorations();
        var targets = headerFooter.IsEmpty
            ? []
            : headerFooter.Pages is null ? new SortedSet<int>(Enumerable.Range(0, count)) : new SortedSet<int>(headerFooter.Pages);
        var settings = headerFooter with { Pages = headerFooter.Pages is null ? null : targets.ToList() };
        try
        {
            foreach (var pageIndex in targets.Union(state.HeaderFooterPages).Order())
            {
                WithPage(pageIndex, (page, geometry) =>
                {
                    var existing = ReadPageElements(page).Where(e => e.Kind == PdfElementKind.HeaderFooter).ToList();
                    if (targets.Contains(pageIndex))
                    {
                        WriteHeaderFooter(page, geometry, settings, pageIndex, count, existing.FirstOrDefault()?.Id);
                    }

                    RemoveObjects(page, existing.SelectMany(e => e.Objects));
                    GeneratePageContent(page);
                });
            }
        }
        finally
        {
            _decorationState = null;
        }
    }

    /// <summary>Writes the watermark into a page (the caller removes the old one). Returns true if it still has to go behind the content.</summary>
    private bool WriteWatermark(nint page, PageGeometry geometry, PdfWatermark settings, string? id)
    {
        var objects = CreateWatermarkObjects(geometry, settings);
        if (objects.Count == 0)
        {
            return false;
        }

        return AddElementObjects(page, objects, id ?? NewElementId(), PdfElementKind.Watermark, WatermarkJson(settings, geometry),
            [(0, objects.Count, WatermarkSubtype)], settings.BehindContent ? Placement.Back : Placement.Front, 0);
    }

    private void WriteHeaderFooter(nint page, PageGeometry geometry, PdfHeaderFooter settings, int pageIndex, int pageCount, string? id)
    {
        var (objects, artifacts) = CreateHeaderFooterObjects(geometry, settings, pageIndex, pageCount);
        if (objects.Count == 0)
        {
            return;
        }

        AddElementObjects(page, objects, id ?? NewElementId(), PdfElementKind.HeaderFooter, HeaderFooterJson(settings, geometry, pageIndex, pageCount),
            artifacts, Placement.Front, 0);
    }

    private static string WatermarkJson(PdfWatermark settings, PageGeometry geometry)
    {
        return new ElementData { Watermark = WatermarkData.From(settings), PageGeometry = GeometryKey(geometry) }.ToJson();
    }

    private static string HeaderFooterJson(PdfHeaderFooter settings, PageGeometry geometry, int pageIndex, int pageCount)
    {
        return new ElementData
        {
            HeaderFooter = HeaderFooterData.From(settings),
            PageNumber = pageIndex + settings.FirstNumber,
            PageCount = pageCount,
            PageGeometry = GeometryKey(geometry),
        }.ToJson();
    }

    private static double[] GeometryKey(PageGeometry geometry) =>
        [geometry.QuarterTurns, Math.Round(geometry.DisplayWidth, 3), Math.Round(geometry.DisplayHeight, 3)];

    /// <summary>A frame for the text of a decoration: plain lines, single spacing, no padding.</summary>
    private static PdfTextFrame DecorationFrame(string text, PdfTextStyle style, PdfTextAlign align)
    {
        var frame = PdfTextFrame.FromPlainText(text, style, align);
        return frame with { Padding = 0, Paragraphs = frame.Paragraphs.Select(p => p with { LineSpacing = 1, SpaceAfter = 0 }).ToList() };
    }

    /// <summary>The watermark's lines, centred on each other and on the page, turned counter-clockwise as the reader sees the page.</summary>
    private List<nint> CreateWatermarkObjects(PageGeometry geometry, PdfWatermark settings)
    {
        var style = new PdfTextStyle { Family = settings.Family, Bold = settings.Bold, Size = settings.FontSize, Color = settings.Color };
        var lines = settings.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n').Select(line => line.TrimEnd());
        var text = string.Join("\n", lines);
        var probe = PdfTextFrameLayout.Create(DecorationFrame(text, style, PdfTextAlign.Left), 1e6);
        var width = probe.Lines.Select(line => line.Segments.Count == 0 ? 0 : line.Segments[^1].Right).DefaultIfEmpty(0).Max() + 0.01;
        var layout = PdfTextFrameLayout.Create(DecorationFrame(text, style, PdfTextAlign.Center), width);
        var height = layout.ContentHeight;
        var flip = Matrix2D.Scale(1, -1);
        var localToUser = Matrix2D.Translation(-width / 2, -height / 2)
            .Then(flip)
            .Then(Matrix2D.Rotation(settings.Rotation * Math.PI / 180))
            .Then(flip)
            .Then(Matrix2D.Translation(geometry.DisplayWidth / 2, geometry.DisplayHeight / 2))
            .Then(geometry.DisplayToUser);
        return CreateLayoutObjects(layout, width, height, localToUser, placeholder: false);
    }

    /// <summary>The six texts of header and footer on one page ("{page}", "{pages}" filled in); the header and the footer form one artifact each.</summary>
    private (List<nint> Objects, List<(int Start, int Count, string Subtype)> Artifacts) CreateHeaderFooterObjects(
        PageGeometry geometry, PdfHeaderFooter settings, int pageIndex, int pageCount)
    {
        var objects = new List<nint>();
        var artifacts = new List<(int, int, string)>();
        var style = new PdfTextStyle { Family = settings.Family, Size = settings.FontSize, Color = settings.Color };
        var margin = Math.Max(0, settings.Margin);
        var width = Math.Max(1, geometry.DisplayWidth - 2 * margin);
        (bool IsHeader, (string? Text, PdfTextAlign Align)[] Texts)[] groups =
        [
            (true, [(settings.HeaderLeft, PdfTextAlign.Left), (settings.HeaderCenter, PdfTextAlign.Center), (settings.HeaderRight, PdfTextAlign.Right)]),
            (false, [(settings.FooterLeft, PdfTextAlign.Left), (settings.FooterCenter, PdfTextAlign.Center), (settings.FooterRight, PdfTextAlign.Right)]),
        ];
        try
        {
            foreach (var (isHeader, texts) in groups)
            {
                var start = objects.Count;
                foreach (var (text, align) in texts)
                {
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        continue;
                    }

                    var expanded = text
                        .Replace("{page}", (pageIndex + settings.FirstNumber).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                        .Replace("{pages}", pageCount.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
                    var layout = PdfTextFrameLayout.Create(DecorationFrame(expanded, style, align), width);
                    var top = isHeader ? margin : geometry.DisplayHeight - margin - layout.ContentHeight;
                    var localToUser = Matrix2D.Translation(margin, top).Then(geometry.DisplayToUser);
                    objects.AddRange(CreateLayoutObjects(layout, width, layout.ContentHeight, localToUser, placeholder: false));
                }

                if (objects.Count > start)
                {
                    artifacts.Add((start, objects.Count - start, isHeader ? "Header" : "Footer"));
                }
            }

            return (objects, artifacts);
        }
        catch
        {
            foreach (var pageObject in objects)
            {
                PdfiumNative.FPDFPageObj_Destroy(pageObject);
            }

            throw;
        }
    }

    /// <summary>
    /// RemoveElement of a watermark or header/footer: it goes from this page only; the settings on the other pages list the pages that keep it.
    /// </summary>
    private void RemoveDecorationFromPage(int pageIndex, PdfElementKind kind)
    {
        var state = ScanDecorations();
        var carrying = kind == PdfElementKind.Watermark ? state.WatermarkPages : state.HeaderFooterPages;
        var remaining = carrying.Where(index => index != pageIndex).Order().ToList();
        try
        {
            WithPage(pageIndex, (page, _) =>
            {
                RemoveObjects(page, ReadPageElements(page).Where(e => e.Kind == kind).SelectMany(e => e.Objects));
                GeneratePageContent(page);
            });
            foreach (var other in remaining)
            {
                WithPage(other, (page, _) =>
                {
                    foreach (var element in ReadPageElements(page).Where(e => e.Kind == kind))
                    {
                        if (element.Data is not { } data)
                        {
                            continue;
                        }

                        if (data.Watermark is not null)
                        {
                            data.Watermark.Pages = remaining;
                        }

                        if (data.HeaderFooter is not null)
                        {
                            data.HeaderFooter.Pages = remaining;
                        }

                        ContentMarks.SetString(_document, element.Objects[0], element.Mark, ContentMarks.DataKey, data.ToJson());
                    }

                    GeneratePageContent(page);
                });
            }
        }
        finally
        {
            _decorationState = null;
        }
    }

    // Scanning ------------------------------------------------------------------------------

    private sealed class DecorationState
    {
        public PdfWatermark? Watermark { get; set; }

        public PdfHeaderFooter? HeaderFooter { get; set; }

        public SortedSet<int> WatermarkPages { get; } = [];

        public SortedSet<int> HeaderFooterPages { get; } = [];
    }

    /// <summary>Which pages carry ThixPdf's decorations, with the settings of the first one (cached until pages or decorations change).</summary>
    private DecorationState ScanDecorations()
    {
        if (_decorationState is { } cached)
        {
            return cached;
        }

        var state = new DecorationState();
        var count = PdfiumNative.FPDF_GetPageCount(_document);
        for (var pageIndex = 0; pageIndex < count; pageIndex++)
        {
            var index = pageIndex;
            WithPage(pageIndex, (page, _) =>
            {
                foreach (var element in ReadPageElements(page))
                {
                    switch (element.Kind)
                    {
                        case PdfElementKind.Watermark:
                            state.WatermarkPages.Add(index);
                            state.Watermark ??= element.Data?.Watermark?.ToWatermark();
                            break;
                        case PdfElementKind.HeaderFooter:
                            state.HeaderFooterPages.Add(index);
                            state.HeaderFooter ??= element.Data?.HeaderFooter?.ToHeaderFooter();
                            break;
                    }
                }
            });
        }

        _decorationState = state;
        return state;
    }

    /// <summary>
    /// Other programs' watermarks: per page the indices of the page objects inside /Artifact sequences with /Subtype Watermark that are not
    /// ThixPdf's. Name values (which PDFium cannot read) are resolved from the saved content (<see cref="ArtifactResolver"/>).
    /// </summary>
    private Dictionary<int, List<int>> FindForeignWatermarks(bool stopAtFirst)
    {
        var result = new Dictionary<int, List<int>>();

        // A snapshot for reading only: unlike Save it does not commit a form field that is being edited.
        using var resolver = new ArtifactResolver(() => NativeIo.SaveDocument(_document, PdfiumNative.SaveNoIncremental | PdfiumNative.SaveRemoveSecurity)
            ?? throw new PdfException(T("Das PDF konnte nicht gespeichert werden.", "The PDF couldn’t be saved.")));
        var count = PdfiumNative.FPDF_GetPageCount(_document);
        for (var pageIndex = 0; pageIndex < count; pageIndex++)
        {
            var index = pageIndex;
            List<int> indices = [];
            WithPage(pageIndex, (page, _) => indices = ForeignWatermarkIndices(page, index, resolver));
            if (indices.Count > 0)
            {
                result[pageIndex] = indices;
                if (stopAtFirst)
                {
                    break;
                }
            }
        }

        return result;
    }

    private static List<int> ForeignWatermarkIndices(nint page, int pageIndex, ArtifactResolver resolver)
    {
        var groups = new List<ArtifactGroup>();
        var byMark = new Dictionary<nint, ArtifactGroup>();
        var count = PdfiumNative.FPDFPage_CountObjects(page);
        for (var i = 0; i < count; i++)
        {
            var pageObject = PdfiumNative.FPDFPage_GetObject(page, i);
            if (pageObject == 0)
            {
                continue;
            }

            var (mark, type) = ContentMarks.FindWithParameter(pageObject, ContentMarks.ArtifactTag, ContentMarks.SubtypeKey);
            if (mark == 0)
            {
                continue;
            }

            if (!byMark.TryGetValue(mark, out var group))
            {
                var isName = type == PdfiumNative.ObjectTypeName;
                group = new ArtifactGroup(mark, isName ? null : ContentMarks.ReadString(mark, ContentMarks.SubtypeKey), isName);
                byMark[mark] = group;
                groups.Add(group);
            }

            group.Indices.Add(i);
            group.IsOurs |= ContentMarks.Find(pageObject, ContentMarks.ElementTag) != 0;
        }

        if (groups.Count == 0)
        {
            return [];
        }

        if (groups.Any(group => group.IsName))
        {
            resolver.Resolve(pageIndex, groups);
        }

        return groups.Where(group => !group.IsOurs && group.Subtype == WatermarkSubtype).SelectMany(group => group.Indices).ToList();
    }

    /// <summary>Runs <paramref name="action"/> on a page: the cached one, or one loaded just for it (not registered with the form module).</summary>
    private void WithPage(int pageIndex, Action<nint, PageGeometry> action)
    {
        if (_pages.TryGetValue(pageIndex, out var cached))
        {
            cached.LastUsed = _operation;
            action(cached.Handle, cached.Geometry ??= PageGeometry.FromPage(cached.Handle));
            return;
        }

        var page = PdfiumNative.FPDF_LoadPage(_document, pageIndex);
        if (page == 0)
        {
            throw new PdfFormatException(F("Die Seite {0} ist beschädigt und kann nicht geladen werden.", "Page {0} is damaged and can’t be loaded.", pageIndex + 1));
        }

        try
        {
            action(page, PageGeometry.FromPage(page));
        }
        finally
        {
            PdfiumNative.FPDF_ClosePage(page);
        }
    }

    private void ValidatePages(IReadOnlyList<int>? pages)
    {
        if (pages is null)
        {
            return;
        }

        var count = PdfiumNative.FPDF_GetPageCount(_document);
        if (pages.Any(index => index < 0 || index >= count))
        {
            throw new ArgumentOutOfRangeException(nameof(pages), "A page index is out of range.");
        }
    }
}
