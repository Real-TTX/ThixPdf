using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace ThixPdf.Pdf.Internal;

/// <summary>
/// What PDFium cannot do with a page's content streams, done with PDFsharp on saved bytes: reading the raw content (for the names in marked
/// content) and putting the newest content stream in front of the others (content behind the page's own content).
/// </summary>
internal static partial class PageContents
{
    /// <summary>
    /// Moves the last content stream of each page (the one PDFium appended for new objects) to the front of /Contents, so it is drawn first
    /// (behind everything else). PDFium starts an appended stream with the inverse of the transformation the earlier streams leave behind
    /// ("q a b c d e f cm"); in front that transformation is the identity, so the line is removed. Returns null if a page does not look as expected.
    /// </summary>
    public static byte[]? MoveLastStreamToFront(byte[] pdf, IEnumerable<int> pageIndices)
    {
        using var document = PdfSharpBridge.OpenForModify(pdf);
        foreach (var pageIndex in pageIndices.Distinct())
        {
            if (pageIndex < 0 || pageIndex >= document.Pages.Count)
            {
                return null;
            }

            var page = document.Pages[pageIndex];
            if (Resolve(page.Elements["/Contents"]) is not PdfArray contents || contents.Elements.Count < 2)
            {
                return null;
            }

            var last = contents.Elements[^1];
            if (Resolve(last) is not PdfDictionary { Stream: not null } stream)
            {
                return null;
            }

            var text = Encoding.Latin1.GetString(stream.Stream.UnfilteredValue);
            var match = LeadingInverseMatrix().Match(text);
            if (!text.StartsWith('q') || !text.Contains("/" + ContentMarks.ElementTag, StringComparison.Ordinal))
            {
                // Not the stream PDFium just wrote for a ThixPdf element.
                return null;
            }

            if (match.Success)
            {
                text = "q\n" + text[match.Length..];
            }

            stream.Elements.Remove("/Filter");
            stream.Elements.Remove("/DecodeParms");
            stream.Stream.Value = Encoding.Latin1.GetBytes(text);
            contents.Elements.RemoveAt(contents.Elements.Count - 1);
            contents.Elements.Insert(0, last);
        }

        return PdfSharpBridge.Save(document);
    }

    /// <summary>
    /// Cuts other programs' watermark sequences out of the content streams of the pages (<see cref="ContentArtifactScanner.FindWatermarkRanges"/>);
    /// everything else of the streams stays byte for byte. Returns null when nothing could be cut.
    /// </summary>
    public static byte[]? RemoveWatermarkArtifacts(byte[] pdf, IEnumerable<int> pageIndices)
    {
        using var document = PdfSharpBridge.OpenForModify(pdf);
        var done = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        var changed = false;
        foreach (var pageIndex in pageIndices.Distinct())
        {
            if (pageIndex < 0 || pageIndex >= document.Pages.Count)
            {
                continue;
            }

            var page = document.Pages[pageIndex];
            foreach (var stream in Streams(page.Elements["/Contents"]))
            {
                if (!done.Add(stream))
                {
                    continue;
                }

                var data = stream.Stream.UnfilteredValue;
                var ranges = ContentArtifactScanner.FindWatermarkRanges(data, name => PropertiesSubtype(page, name));
                if (ranges.Count == 0)
                {
                    continue;
                }

                using var output = new MemoryStream();
                var position = 0;
                foreach (var (start, end) in ranges)
                {
                    output.Write(data, position, start - position);
                    output.WriteByte((byte)'\n');
                    position = end;
                }

                output.Write(data, position, data.Length - position);
                stream.Elements.Remove("/Filter");
                stream.Elements.Remove("/DecodeParms");
                stream.Stream.Value = output.ToArray();
                changed = true;
            }
        }

        return changed ? PdfSharpBridge.Save(document) : null;
    }

    private static IEnumerable<PdfDictionary> Streams(PdfItem? contents)
    {
        switch (Resolve(contents))
        {
            case PdfArray array:
                foreach (var element in array.Elements)
                {
                    if (Resolve(element) is PdfDictionary { Stream: not null } stream)
                    {
                        yield return stream;
                    }
                }

                break;
            case PdfDictionary { Stream: not null } single:
                yield return single;
                break;
        }
    }

    /// <summary>The decoded content of a page (all streams, separated by line breaks).</summary>
    public static byte[] Read(PdfPage page)
    {
        using var output = new MemoryStream();
        void Append(PdfItem? item, int depth)
        {
            switch (Resolve(item))
            {
                case PdfArray array when depth == 0:
                    foreach (var element in array.Elements)
                    {
                        Append(element, depth + 1);
                    }

                    break;
                case PdfDictionary { Stream: not null } stream:
                    output.Write(stream.Stream.UnfilteredValue);
                    output.WriteByte((byte)'\n');
                    break;
            }
        }

        Append(page.Elements["/Contents"], 0);
        return output.ToArray();
    }

    /// <summary>The /Subtype of a properties resource of the page (<c>/Artifact /MC0 BDC</c>).</summary>
    public static (string? Value, bool IsName)? PropertiesSubtype(PdfPage page, string name)
    {
        var resources = Resolve(page.Elements["/Resources"]) as PdfDictionary;
        var properties = Resolve(resources?.Elements["/Properties"]) as PdfDictionary;
        if (Resolve(properties?.Elements["/" + name]) is not PdfDictionary dictionary)
        {
            return null;
        }

        return Resolve(dictionary.Elements["/Subtype"]) switch
        {
            PdfName subtype => (subtype.Value.TrimStart('/'), true),
            PdfString text => (text.Value, false),
            _ => null,
        };
    }

    private static PdfItem? Resolve(PdfItem? item) => item is PdfReference reference ? reference.Value : item;

    [GeneratedRegex(@"^q\s+(?:[-+]?[0-9.eE+-]+\s+){6}cm\s*")]
    private static partial Regex LeadingInverseMatrix();
}

/// <summary>An artifact sequence of a page as PDFium sees it: the page objects (indices) inside one /Artifact BDC with a /Subtype.</summary>
internal sealed class ArtifactGroup(nint mark, string? subtype, bool isName)
{
    public nint Mark { get; } = mark;

    /// <summary>The subtype; null while a name value is not resolved (PDFium cannot read names).</summary>
    public string? Subtype { get; set; } = subtype;

    public bool IsName { get; } = isName;

    /// <summary>True if the objects belong to a ThixPdf element.</summary>
    public bool IsOurs { get; set; }

    public List<int> Indices { get; } = [];
}

/// <summary>
/// Resolves the name values of /Artifact subtypes by reading the page's content with PDFsharp (the document is saved once, on first need) and
/// matching the artifact sequences in stream order with PDFium's groups in object order.
/// </summary>
internal sealed class ArtifactResolver(Func<byte[]> save) : IDisposable
{
    private PdfSharp.Pdf.PdfDocument? _document;
    private bool _failed;

    public void Resolve(int pageIndex, IReadOnlyList<ArtifactGroup> groups)
    {
        var page = GetPage(pageIndex);
        if (page is null)
        {
            return;
        }

        var blocks = ContentArtifactScanner.Scan(PageContents.Read(page), name => PageContents.PropertiesSubtype(page, name))
            .Where(block => block.HasPaint)
            .ToList();
        var matches = blocks.Count == groups.Count
            && blocks.Zip(groups).All(pair => pair.Second.IsName == pair.First.IsName && (pair.Second.IsName || pair.Second.Subtype == pair.First.Subtype));
        if (matches)
        {
            for (var i = 0; i < groups.Count; i++)
            {
                if (groups[i].IsName)
                {
                    groups[i].Subtype = blocks[i].Subtype;
                }
            }

            return;
        }

        // The sequences do not line up (empty or unusual content): decide only when all named subtypes of the page agree.
        var names = blocks.Where(block => block.IsName).Select(block => block.Subtype).Distinct(StringComparer.Ordinal).ToList();
        if (names.Count == 1)
        {
            foreach (var group in groups.Where(group => group.IsName))
            {
                group.Subtype = names[0];
            }
        }
    }

    public void Dispose()
    {
        _document?.Dispose();
    }

    private PdfPage? GetPage(int pageIndex)
    {
        if (_document is null && !_failed)
        {
            try
            {
                _document = PdfReader.Open(new MemoryStream(save(), writable: false), PdfDocumentOpenMode.Import);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _failed = true;
            }
        }

        return _document is not null && pageIndex < _document.Pages.Count ? _document.Pages[pageIndex] : null;
    }
}
