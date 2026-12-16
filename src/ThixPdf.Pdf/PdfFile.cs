using System.Runtime.InteropServices;
using System.Text;
using ThixPdf.Pdf.Internal;
using ThixPdf.Pdf.Native;

namespace ThixPdf.Pdf;

/// <summary>
/// An open PDF document (PDFium). Thread-safe: every member takes the global <see cref="PdfiumLibrary.Gate"/>.
/// All coordinates are display space (points, origin top-left of the page as displayed).
/// </summary>
public sealed unsafe partial class PdfFile : IDisposable
{
    private const int PageCacheCapacity = 24;

    private readonly Dictionary<int, CachedPage> _pages = [];
    private readonly TextFontCache _fonts = new();
    private readonly string? _password;
    private nint _document;
    private nint _formHandle;
    private FpdfFormFillInfo* _formInfo;
    private byte* _data;
    private nuint _dataLength;
    private long _operation;
    private bool _disposed;

    private PdfFile(string? password)
    {
        _password = string.IsNullOrEmpty(password) ? null : password;
    }

    ~PdfFile()
    {
        Dispose(false);
    }

    /// <summary>Opens a document from bytes (the bytes are copied).</summary>
    /// <exception cref="PdfPasswordException">A password is required or the given one is wrong.</exception>
    /// <exception cref="PdfFormatException">The data is no valid PDF.</exception>
    public static PdfFile Open(byte[] data, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        PdfiumLibrary.EnsureInitialized();
        if (data.Length < 8)
        {
            throw new PdfFormatException();
        }

        lock (PdfiumLibrary.Gate)
        {
            var file = new PdfFile(password);
            try
            {
                file.Load(data);
                return file;
            }
            catch
            {
                GC.SuppressFinalize(file);
                throw;
            }
        }
    }

    /// <summary>Creates a new document without pages.</summary>
    public static PdfFile CreateEmpty()
    {
        PdfiumLibrary.EnsureInitialized();
        lock (PdfiumLibrary.Gate)
        {
            var file = new PdfFile(null);
            file._document = PdfiumNative.FPDF_CreateNewDocument();
            if (file._document == 0)
            {
                GC.SuppressFinalize(file);
                throw new PdfException(T("Das Dokument konnte nicht erstellt werden.", "The document couldn’t be created."));
            }

            file.InitFormEnvironment();
            return file;
        }
    }

    public int PageCount
    {
        get
        {
            using var scope = Enter();
            return PdfiumNative.FPDF_GetPageCount(_document);
        }
    }

    /// <summary>True if the source had a security handler (password and/or permissions).</summary>
    public bool IsEncrypted
    {
        get
        {
            using var scope = Enter();
            return PdfiumNative.FPDF_GetSecurityHandlerRevision(_document) != -1;
        }
    }

    /// <summary>Permissions granted by the security handler (all if the document is not encrypted).</summary>
    public PdfPermissions Permissions
    {
        get
        {
            using var scope = Enter();
            if (PdfiumNative.FPDF_GetSecurityHandlerRevision(_document) == -1)
            {
                return PdfPermissions.All;
            }

            return PermissionBits.FromPdf((uint)PdfiumNative.FPDF_GetDocPermissions(_document).Value);
        }
    }

    /// <summary>True for AcroForm documents (also XFA forms with AcroForm fallback); see <see cref="FormType"/>.</summary>
    public bool HasForm => FormType is PdfFormType.AcroForm or PdfFormType.XfaForeground;

    public PdfFormType FormType
    {
        get
        {
            using var scope = Enter();
            return PdfiumNative.FPDF_GetFormType(_document) switch
            {
                PdfiumNative.FormTypeAcroForm => PdfFormType.AcroForm,
                PdfiumNative.FormTypeXfaFull => PdfFormType.XfaFull,
                PdfiumNative.FormTypeXfaForeground => PdfFormType.XfaForeground,
                _ => PdfFormType.None,
            };
        }
    }

    /// <summary>
    /// Number of digital signatures in the document: signature fields that carry a signature (PDFium also counts empty signature fields – a form
    /// with a field "Unterschrift" that nobody signed yet is not signed).
    /// </summary>
    public int SignatureCount
    {
        get
        {
            using var scope = Enter();
            var count = Math.Max(0, PdfiumNative.FPDF_GetSignatureCount(_document));
            var signed = 0;
            for (var i = 0; i < count; i++)
            {
                var signature = PdfiumNative.FPDF_GetSignatureObject(_document, i);
                if (signature != 0 && HasSignatureContents(signature))
                {
                    signed++;
                }
            }

            return signed;
        }
    }

    /// <summary>
    /// Saves the document. <see cref="PdfSaveMode.Full"/> writes a complete, always unencrypted file;
    /// <see cref="PdfSaveMode.Incremental"/> appends the changes to the original bytes (encryption and existing
    /// digital signatures stay valid; for a document created in memory it falls back to a full save).
    /// </summary>
    public byte[] Save(PdfSaveMode mode = PdfSaveMode.Full)
    {
        using var scope = Enter();
        return SaveCore(mode);
    }

    private byte[] SaveCore(PdfSaveMode mode)
    {
        if (_formHandle != 0)
        {
            PdfiumNative.FORM_ForceToKillFocus(_formHandle);
        }

        var incremental = mode == PdfSaveMode.Incremental && _data != null;
        var flags = incremental
            ? PdfiumNative.SaveIncremental | PdfiumNative.SaveSubsetNewFonts
            : PdfiumNative.SaveNoIncremental | PdfiumNative.SaveRemoveSecurity | PdfiumNative.SaveSubsetNewFonts;
        return NativeIo.SaveDocument(_document, flags)
            ?? throw new PdfException(T("Das PDF konnte nicht gespeichert werden.", "The PDF couldn’t be saved."));
    }

    public PdfMetadata GetMetadata()
    {
        using var scope = Enter();
        string? Read(string tag)
        {
            var value = NativeStrings.ReadUtf16((buffer, length) => PdfiumNative.FPDF_GetMetaText(_document, tag, buffer, length));
            return value.Length == 0 ? null : value;
        }

        return new PdfMetadata
        {
            Title = Read("Title"),
            Author = Read("Author"),
            Subject = Read("Subject"),
            Keywords = Read("Keywords"),
            Creator = Read("Creator"),
            Producer = Read("Producer"),
            CreationDate = PdfDateFormat.Parse(Read("CreationDate")),
            ModDate = PdfDateFormat.Parse(Read("ModDate")),
        };
    }

    /// <summary>
    /// Replaces the document information dictionary (all eight entries; null removes one). PDFium has no API for
    /// this: the document is saved, a new information dictionary is appended as an incremental update, and the
    /// document is re-opened from those bytes. A signed, unencrypted document is saved incrementally first, so its
    /// signatures stay valid; otherwise the result is unencrypted (like <see cref="Save"/> in full mode).
    /// The XMP metadata stream (if any) is not changed. Page and annotation indices stay the same.
    /// </summary>
    public void SetMetadata(PdfMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        using var scope = Enter();
        var keepSignatures = _data != null
            && PdfiumNative.FPDF_GetSignatureCount(_document) > 0
            && PdfiumNative.FPDF_GetSecurityHandlerRevision(_document) == -1;
        var bytes = SaveCore(keepSignatures ? PdfSaveMode.Incremental : PdfSaveMode.Full);
        var updated = InfoUpdateWriter.Append(bytes, metadata)
            ?? PdfSharpBridge.SetMetadata(keepSignatures ? SaveCore(PdfSaveMode.Full) : bytes, metadata);
        Reload(updated);
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    private void Dispose(bool disposing)
    {
        lock (PdfiumLibrary.Gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CloseNativeDocument();
        }
    }

    // Loading / closing -------------------------------------------------------------------

    private void Load(byte[] data)
    {
        _dataLength = (nuint)data.Length;
        _data = (byte*)NativeMemory.Alloc(_dataLength);
        data.AsSpan().CopyTo(new Span<byte>(_data, data.Length));
        _document = PdfiumNative.FPDF_LoadMemDocument64(_data, _dataLength, _password);
        if (_document == 0)
        {
            var error = (int)PdfiumNative.FPDF_GetLastError().Value;
            NativeMemory.Free(_data);
            _data = null;
            _dataLength = 0;
            throw error switch
            {
                PdfiumNative.ErrPassword => new PdfPasswordException(_password is not null),
                PdfiumNative.ErrSecurity => new PdfException(T("Das Sicherheitsverfahren dieses PDFs wird nicht unterstützt.", "The security method of this PDF is not supported.")),
                _ => new PdfFormatException(),
            };
        }

        InitFormEnvironment();
    }

    /// <summary>Replaces the native document by one loaded from <paramref name="data"/> (unencrypted bytes).</summary>
    private void Reload(byte[] data)
    {
        CloseNativeDocument();
        try
        {
            Load(data);
        }
        catch
        {
            _disposed = true;
            throw;
        }
    }

    private void InitFormEnvironment()
    {
        _formInfo = FormFillCallbacks.Create(this);
        _formHandle = PdfiumNative.FPDFDOC_InitFormFillEnvironment(_document, _formInfo);
    }

    private void CloseNativeDocument()
    {
        InvalidatePages();
        _fonts.Clear();
        if (_formHandle != 0)
        {
            PdfiumNative.FPDFDOC_ExitFormFillEnvironment(_formHandle);
            _formHandle = 0;
        }

        if (_document != 0)
        {
            PdfiumNative.FPDF_CloseDocument(_document);
            _document = 0;
        }

        if (_formInfo != null)
        {
            FormFillCallbacks.Free(_formInfo);
            _formInfo = null;
        }

        if (_data != null)
        {
            NativeMemory.Free(_data);
            _data = null;
            _dataLength = 0;
        }
    }

    // Operation scope ---------------------------------------------------------------------

    /// <summary>Takes the global lock and checks that the document is open.</summary>
    private OperationScope Enter()
    {
        Monitor.Enter(PdfiumLibrary.Gate);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _operation++;
            return default;
        }
        catch
        {
            Monitor.Exit(PdfiumLibrary.Gate);
            throw;
        }
    }

    private readonly struct OperationScope : IDisposable
    {
        public void Dispose() => Monitor.Exit(PdfiumLibrary.Gate);
    }

    // Page cache --------------------------------------------------------------------------

    private sealed class CachedPage(nint handle)
    {
        public nint Handle { get; } = handle;

        public long LastUsed { get; set; }

        public PageGeometry? Geometry { get; set; }
    }

    private void ValidatePageIndex(int pageIndex)
    {
        var count = PdfiumNative.FPDF_GetPageCount(_document);
        if (pageIndex < 0 || pageIndex >= count)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex), pageIndex, $"The document has {count} page(s).");
        }
    }

    /// <summary>Returns the loaded page (loads it and registers it with the form module if needed).</summary>
    private nint GetPage(int pageIndex)
    {
        return GetCachedPage(pageIndex).Handle;
    }

    private CachedPage GetCachedPage(int pageIndex, bool mayEvict = true)
    {
        if (_pages.TryGetValue(pageIndex, out var cached))
        {
            cached.LastUsed = _operation;
            return cached;
        }

        ValidatePageIndex(pageIndex);
        if (mayEvict)
        {
            TrimPageCache();
        }

        var handle = PdfiumNative.FPDF_LoadPage(_document, pageIndex);
        if (handle == 0)
        {
            throw new PdfFormatException(F("Die Seite {0} ist beschädigt und kann nicht geladen werden.", "Page {0} is damaged and can’t be loaded.", pageIndex + 1));
        }

        if (_formHandle != 0)
        {
            PdfiumNative.FORM_OnAfterLoadPage(handle, _formHandle);
        }

        cached = new CachedPage(handle) { LastUsed = _operation };
        _pages[pageIndex] = cached;
        return cached;
    }

    private PageGeometry GetGeometry(int pageIndex)
    {
        var cached = GetCachedPage(pageIndex);
        return cached.Geometry ??= PageGeometry.FromPage(cached.Handle);
    }

    internal nint GetPageForFormCallback(int pageIndex)
    {
        if (_disposed || _document == 0 || pageIndex < 0 || pageIndex >= PdfiumNative.FPDF_GetPageCount(_document))
        {
            return 0;
        }

        try
        {
            // Never close other pages from inside a PDFium callback: PDFium may still use them.
            return GetCachedPage(pageIndex, mayEvict: false).Handle;
        }
        catch (PdfException)
        {
            return 0;
        }
    }

    /// <summary>Closes least recently used pages that are not used by the current operation.</summary>
    private void TrimPageCache()
    {
        while (_pages.Count >= PageCacheCapacity)
        {
            var victim = _pages.Where(entry => entry.Value.LastUsed < _operation).OrderBy(entry => entry.Value.LastUsed).Select(entry => (int?)entry.Key).FirstOrDefault();
            if (victim is null)
            {
                return;
            }

            ClosePage(victim.Value);
        }
    }

    private void ClosePage(int pageIndex)
    {
        if (!_pages.Remove(pageIndex, out var cached))
        {
            return;
        }

        if (_formHandle != 0)
        {
            PdfiumNative.FORM_OnBeforeClosePage(cached.Handle, _formHandle);
        }

        PdfiumNative.FPDF_ClosePage(cached.Handle);
    }

    private void CloseAllPages()
    {
        if (_formHandle != 0 && _pages.Count > 0)
        {
            PdfiumNative.FORM_ForceToKillFocus(_formHandle);
        }

        foreach (var pageIndex in _pages.Keys.ToList())
        {
            ClosePage(pageIndex);
        }
    }

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    private static string ReadAscii(NativeStrings.ByteGetter getter) => NativeStrings.ReadBytes(getter, Encoding.Latin1);
}
