using System.Runtime.InteropServices;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

/// <summary>Page tools. Operations that change the page order invalidate all page, annotation and text indices.</summary>
public sealed unsafe partial class PdfFile
{
    private const double MaxPageSize = 14400;

    /// <summary>Adds <paramref name="degrees"/> (a multiple of 90, may be negative) to the /Rotate of the pages.</summary>
    public void RotatePages(IReadOnlyList<int> pageIndices, int degrees)
    {
        ArgumentNullException.ThrowIfNull(pageIndices);
        if (degrees % 90 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(degrees), degrees, "Pages can only be rotated by multiples of 90 degrees.");
        }

        using var scope = Enter();
        var quarterTurns = ((degrees / 90 % 4) + 4) % 4;
        foreach (var pageIndex in pageIndices.Distinct())
        {
            var page = GetPage(pageIndex);
            var rotation = PdfiumNative.FPDFPage_GetRotation(page);
            PdfiumNative.FPDFPage_SetRotation(page, (rotation + quarterTurns) % 4);
            ForgetPage(pageIndex);
        }
    }

    public void DeletePages(IReadOnlyList<int> pageIndices)
    {
        ArgumentNullException.ThrowIfNull(pageIndices);
        using var scope = Enter();
        var indices = ValidatedDistinct(pageIndices);
        InvalidatePages();
        foreach (var pageIndex in indices.OrderDescending())
        {
            PdfiumNative.FPDFPage_Delete(_document, pageIndex);
        }
    }

    /// <summary>
    /// Moves the pages (in the given order, as one block) so that the first of them gets the index
    /// <paramref name="destinationIndex"/> in the resulting document (0 … PageCount − pageIndices.Count).
    /// Example: pages [A, B, C, D], MovePages([3, 2], 1) → [A, D, C, B].
    /// </summary>
    public void MovePages(IReadOnlyList<int> pageIndices, int destinationIndex)
    {
        ArgumentNullException.ThrowIfNull(pageIndices);
        using var scope = Enter();
        var indices = pageIndices.ToArray();
        if (indices.Length == 0)
        {
            return;
        }

        if (ValidatedDistinct(indices).Length != indices.Length)
        {
            throw new ArgumentException("The page indices must not contain duplicates.", nameof(pageIndices));
        }

        var count = PdfiumNative.FPDF_GetPageCount(_document);
        if (destinationIndex < 0 || destinationIndex > count - indices.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(destinationIndex), destinationIndex, "The destination index is out of range.");
        }

        InvalidatePages();
        fixed (int* pointer = indices)
        {
            if (PdfiumNative.FPDF_MovePages(_document, pointer, new CULong((uint)indices.Length), destinationIndex) == 0)
            {
                throw new PdfException(T("Die Seiten konnten nicht verschoben werden.", "The pages couldn’t be moved."));
            }
        }
    }

    /// <summary>Inserts an empty page (size in points) at <paramref name="index"/> (0 … PageCount).</summary>
    public void InsertBlankPage(int index, double width, double height)
    {
        if (!(width > 0 && width <= MaxPageSize) || !(height > 0 && height <= MaxPageSize))
        {
            throw new ArgumentOutOfRangeException(nameof(width), "The page size must be between 0 and 14400 points.");
        }

        using var scope = Enter();
        var count = PdfiumNative.FPDF_GetPageCount(_document);
        if (index < 0 || index > count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"The index must be between 0 and {count}.");
        }

        InvalidatePages();
        var page = PdfiumNative.FPDFPage_New(_document, index, width, height);
        if (page == 0)
        {
            throw new PdfException(T("Die Seite konnte nicht eingefügt werden.", "The page couldn’t be inserted."));
        }

        PdfiumNative.FPDF_ClosePage(page);
    }

    /// <summary>
    /// Copies pages of <paramref name="source"/> (all if <paramref name="sourcePageIndices"/> is null) into this
    /// document at <paramref name="insertAt"/>. Form fields of imported pages are copied as widgets but are not
    /// part of this document's form.
    /// </summary>
    public void ImportPages(PdfFile source, IReadOnlyList<int>? sourcePageIndices, int insertAt)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var scope = Enter();
        if (ReferenceEquals(source, this))
        {
            using var copy = Open(SaveCore(PdfSaveMode.Full));
            ImportPagesCore(copy, sourcePageIndices, insertAt);
            return;
        }

        ObjectDisposedException.ThrowIf(source._disposed, source);
        if (source._formHandle != 0)
        {
            PdfiumNative.FORM_ForceToKillFocus(source._formHandle);
        }

        ImportPagesCore(source, sourcePageIndices, insertAt);
    }

    private void ImportPagesCore(PdfFile source, IReadOnlyList<int>? sourcePageIndices, int insertAt)
    {
        var count = PdfiumNative.FPDF_GetPageCount(_document);
        if (insertAt < 0 || insertAt > count)
        {
            throw new ArgumentOutOfRangeException(nameof(insertAt), insertAt, $"The index must be between 0 and {count}.");
        }

        var indices = sourcePageIndices?.ToArray();
        if (indices is not null)
        {
            var sourceCount = PdfiumNative.FPDF_GetPageCount(source._document);
            if (indices.Any(i => i < 0 || i >= sourceCount))
            {
                throw new ArgumentOutOfRangeException(nameof(sourcePageIndices), "A source page index is out of range.");
            }

            if (indices.Length == 0)
            {
                return;
            }
        }

        InvalidatePages();
        fixed (int* pointer = indices)
        {
            var length = indices?.Length ?? 0;
            if (PdfiumNative.FPDF_ImportPagesByIndex(_document, source._document, pointer, new CULong((uint)length), insertAt) == 0)
            {
                throw new PdfException(T("Die Seiten konnten nicht übernommen werden.", "The pages couldn’t be imported."));
            }
        }
    }

    /// <summary>A new PDF (bytes) with copies of the given pages in the given order.</summary>
    public byte[] ExtractPages(IReadOnlyList<int> pageIndices)
    {
        ArgumentNullException.ThrowIfNull(pageIndices);
        using var scope = Enter();
        var indices = pageIndices.ToArray();
        var count = PdfiumNative.FPDF_GetPageCount(_document);
        if (indices.Length == 0 || indices.Any(i => i < 0 || i >= count))
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndices), "The page indices are empty or out of range.");
        }

        if (_formHandle != 0)
        {
            PdfiumNative.FORM_ForceToKillFocus(_formHandle);
        }

        var target = PdfiumNative.FPDF_CreateNewDocument();
        if (target == 0)
        {
            throw new PdfException(T("Das Dokument konnte nicht erstellt werden.", "The document couldn’t be created."));
        }

        try
        {
            fixed (int* pointer = indices)
            {
                if (PdfiumNative.FPDF_ImportPagesByIndex(target, _document, pointer, new CULong((uint)indices.Length), 0) == 0)
                {
                    throw new PdfException(T("Die Seiten konnten nicht übernommen werden.", "The pages couldn’t be imported."));
                }
            }

            return NativeIo.SaveDocument(target, PdfiumNative.SaveNoIncremental | PdfiumNative.SaveSubsetNewFonts)
                ?? throw new PdfException(T("Das PDF konnte nicht gespeichert werden.", "The PDF couldn’t be saved."));
        }
        finally
        {
            PdfiumNative.FPDF_CloseDocument(target);
        }
    }

    /// <summary>Sets the crop box (visible area) of a page; the rect is given in the current display space.</summary>
    public void SetCropBox(int pageIndex, PdfRect rectInDisplaySpace)
    {
        var rect = rectInDisplaySpace.Normalize();
        if (rect.IsEmpty)
        {
            throw new ArgumentException("The crop box must not be empty.", nameof(rectInDisplaySpace));
        }

        using var scope = Enter();
        var page = GetPage(pageIndex);
        var geometry = GetGeometry(pageIndex);
        var visible = new PdfRect(0, 0, geometry.DisplayWidth, geometry.DisplayHeight).Intersect(rect);
        if (visible.IsEmpty)
        {
            throw new ArgumentException("The crop box lies outside the page.", nameof(rectInDisplaySpace));
        }

        var user = geometry.RectToUser(visible);
        PdfiumNative.FPDFPage_SetCropBox(page, user.Left, user.Bottom, user.Right, user.Top);
        ForgetPage(pageIndex);
    }

    /// <summary>
    /// Burns annotations and form fields into the page content (all pages if <paramref name="pageIndex"/> is null).
    /// Annotation indices of the page are gone afterwards.
    /// </summary>
    public void Flatten(int? pageIndex = null)
    {
        using var scope = Enter();
        if (_formHandle != 0)
        {
            PdfiumNative.FORM_ForceToKillFocus(_formHandle);
        }

        var pages = pageIndex is { } single ? [single] : Enumerable.Range(0, PdfiumNative.FPDF_GetPageCount(_document)).ToArray();
        foreach (var index in pages)
        {
            var page = GetPage(index);
            RefreshAnnotationAppearances(page);
            if (PdfiumNative.FPDFPage_Flatten(page, PdfiumNative.FlattenNormalDisplay) == PdfiumNative.FlattenFail)
            {
                throw new PdfException(T("Die Anmerkungen konnten nicht in die Seite übernommen werden.", "The annotations couldn’t be merged into the page."));
            }

            ForgetPage(index);
        }
    }

    /// <summary>Closes a page so that it is loaded again (after changes of rotation, boxes or flattening).</summary>
    private void ForgetPage(int pageIndex)
    {
        ClosePage(pageIndex);
        _geometryCache.Remove(pageIndex);
    }

    private int[] ValidatedDistinct(IEnumerable<int> pageIndices)
    {
        var count = PdfiumNative.FPDF_GetPageCount(_document);
        var indices = pageIndices.Distinct().ToArray();
        if (indices.Any(i => i < 0 || i >= count))
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndices), "A page index is out of range.");
        }

        return indices;
    }
}
