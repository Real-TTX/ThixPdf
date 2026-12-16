using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;
using ThixPdf.Pdf;

namespace ThixPdf.Core.Documents;

/// <summary>What an edit changed: the pages to draw again (null: all) and whether pages came, went or moved.</summary>
public sealed record PdfChange(IReadOnlyList<int>? Pages, bool Structure)
{
    public static PdfChange All { get; } = new(null, true);

    public bool Touches(int pageIndex) => Pages is null || Pages.Contains(pageIndex);
}

/// <summary>
/// The PDF of one window: the live document of the engine (<see cref="File"/>), undo and redo, the unsaved state and how it is written.
/// Every change goes through <see cref="Edit"/> (or <see cref="Transform"/> for the operations on the bytes: form fields, password): a snapshot
/// of the bytes before it is kept for undo (at most <see cref="MaxUndoSteps"/> steps and <see cref="MaxUndoBytes"/>), the change runs, the views
/// hear <see cref="Edited"/>. A file that carries digital signatures is written incrementally, so the signed bytes stay valid; a password is put
/// on with AES-256 at every save (<see cref="AppDocument.HasPassword"/>).
/// </summary>
public sealed class PdfDocument : AppDocument, IDisposable
{
    /// <summary>The most undo steps kept.</summary>
    public const int MaxUndoSteps = 40;

    /// <summary>The most bytes the undo and redo snapshots keep together.</summary>
    public const long MaxUndoBytes = 256L * 1024 * 1024;

    /// <summary>A new PDF: one empty A4 page.</summary>
    public const double A4Width = 595.28;
    public const double A4Height = 841.89;

    private readonly LinkedList<Snapshot> _undo = new();
    private readonly Stack<Snapshot> _redo = new();
    private PdfFile _file;
    private List<PdfPageInfo>? _pages;
    private bool _wasSigned;
    private string? _sourcePassword;
    private bool _isDisposed;

    public PdfDocument(string untitledName)
        : base(untitledName)
    {
        _file = PdfFile.CreateEmpty();
        _file.InsertBlankPage(0, A4Width, A4Height);
    }

    /// <summary>The views draw again (pages) or lay out again (structure). Raised on the thread of the edit (the UI thread).</summary>
    public event EventHandler<PdfChange>? Edited;

    /// <summary>The live document of the engine. Read freely (the engine locks); change only through <see cref="Edit"/>.</summary>
    public PdfFile File => _file;

    /// <summary>The number of pages (0 once the window let go of the document: a late refresh must not fail).</summary>
    public int PageCount => _isDisposed ? 0 : _file.PageCount;

    /// <summary>True once the window let go of the document (its native resources are gone).</summary>
    public bool IsDisposed => _isDisposed;

    /// <summary>The size and rotation of a page (cached until the structure changes).</summary>
    public PdfPageInfo PageInfo(int pageIndex)
    {
        _pages ??= [.. Enumerable.Range(0, _file.PageCount).Select(_file.GetPageInfo)];
        return _pages[pageIndex];
    }

    /// <summary>True when the file carries digital signatures: it is saved incrementally, so they stay valid as long as nothing signed is changed.</summary>
    public bool HasDigitalSignatures => _wasSigned || _file.SignatureCount > 0;

    /// <summary>What "Rückgängig" would undo ("Hervorheben"), or null.</summary>
    public string? UndoDescription => _undo.Last?.Value.Description;

    /// <summary>What "Wiederholen" would redo, or null.</summary>
    public string? RedoDescription => _redo.TryPeek(out var next) ? next.Description : null;

    /// <summary>The words when a change would rewrite a digitally signed file (its signature would no longer be valid).</summary>
    public static string SignedRefusal => T("Dieses PDF ist digital signiert. Formularfelder anlegen, erneut digital signieren oder das PDF ersetzen würde die Datei neu schreiben und die Signatur ungültig machen. Kommentare, Ausfüllen und Seitenwerkzeuge gehen weiter – sie werden angehängt.", "This PDF is digitally signed. Creating form fields, signing it digitally again or replacing the PDF would rewrite the file and invalidate the signature. Comments, filling in and the page tools still work – they are appended.");

    /// <summary>How undo keeps the state: a signed file incrementally (its signed bytes stay the start of the file), every other one in full.</summary>
    private PdfSaveMode SnapshotMode => HasDigitalSignatures ? PdfSaveMode.Incremental : PdfSaveMode.Full;

    public override bool CanUndo => _undo.Count > 0;

    public override bool CanRedo => _redo.Count > 0;

    /// <summary>
    /// One change of the document, one undo step: <paramref name="change"/> runs on the live document; <paramref name="pages"/> are the pages it
    /// touched (null: all), <paramref name="structure"/> whether pages came, went, moved or turned. After a change of the structure the watermark
    /// and header/footer follow the pages (page numbers counted anew, "every page" ones onto new pages) in the same step, like in Word. A failing
    /// change leaves the document as it was.
    /// </summary>
    public void Edit(string description, Action<PdfFile> change, IReadOnlyList<int>? pages = null, bool structure = false)
    {
        var before = _file.Save(SnapshotMode);
        try
        {
            change(_file);
            if (structure)
            {
                _file.RefreshDecorations();
                pages = null;
            }
        }
        catch
        {
            Restore(before);
            throw;
        }

        Remember(new Snapshot(description, before));
        Notify(new PdfChange(pages, structure));
    }

    /// <summary>
    /// A change of the bytes (the PDFsharp side of the engine: new form fields, a digital signature): the document is saved, transformed and opened
    /// again; one undo step.
    /// </summary>
    public void Transform(string description, Func<byte[], byte[]> transform)
    {
        if (HasDigitalSignatures)
        {
            throw new BusinessException(SignedRefusal);
        }

        var before = _file.Save(SnapshotMode);
        var after = transform(before);
        Restore(after);
        Remember(new Snapshot(description, before));
        Notify(PdfChange.All);
    }

    /// <summary>Loads <paramref name="pdf"/> as the content without an undo step or unsaved changes (the sample of the snapshots, tests).</summary>
    public void Load(byte[] pdf)
    {
        _sourcePassword = null;
        Restore(pdf);
        _undo.Clear();
        _redo.Clear();
        _wasSigned = _file.SignatureCount > 0;
        Edited?.Invoke(this, PdfChange.All);
    }

    /// <summary>Puts a whole other PDF in place of this one (Neu › aus Bildern, Zusammenführen into a new document): one undo step.</summary>
    public void Replace(string description, byte[] pdf) => Transform(description, _ => pdf);

    public override void Undo()
    {
        if (_undo.Last is not { } last)
        {
            return;
        }

        _undo.RemoveLast();
        _redo.Push(new Snapshot(last.Value.Description, _file.Save(SnapshotMode)));
        Restore(last.Value.Bytes);
        Notify(PdfChange.All);
    }

    public override void Redo()
    {
        if (!_redo.TryPop(out var next))
        {
            return;
        }

        _undo.AddLast(new Snapshot(next.Description, _file.Save(SnapshotMode)));
        Restore(next.Bytes);
        Notify(PdfChange.All);
    }

    public void Dispose()
    {
        _isDisposed = true;
        _file.Dispose();
    }

    protected override bool Read(Stream stream, string fileName, string? password)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        PdfFile opened;
        try
        {
            opened = PdfFile.Open(bytes, string.IsNullOrEmpty(password) ? null : password);
        }
        catch (PdfPasswordException)
        {
            throw string.IsNullOrEmpty(password) ? new PasswordRequiredException(fileName) : new WrongPasswordException();
        }
        catch (PdfException exception)
        {
            throw new BusinessException(F("„{0}“ lässt sich nicht öffnen: {1}", "“{0}” can’t be opened: {1}", fileName, exception.Message));
        }

        var old = _file;
        _file = opened;
        old.Dispose();
        _pages = null;
        _undo.Clear();
        _redo.Clear();
        _wasSigned = opened.SignatureCount > 0;
        _sourcePassword = string.IsNullOrEmpty(password) ? null : password;
        Edited?.Invoke(this, PdfChange.All);
        return opened.IsEncrypted && !string.IsNullOrEmpty(password);
    }

    protected override void Write(Stream stream, string? password)
    {
        // A signed file is appended to (incremental): its signed bytes stay as they were. A new password needs a full write.
        var incremental = HasDigitalSignatures && password == _sourcePassword;
        var bytes = _file.Save(incremental ? PdfSaveMode.Incremental : PdfSaveMode.Full);
        if (password is not null && !incremental)
        {
            bytes = PdfDocumentTools.Encrypt(bytes, password, null, PdfPermissions.All);
        }

        stream.Write(bytes);
    }

    private void Notify(PdfChange change)
    {
        if (change.Structure)
        {
            _pages = null;
        }

        OnContentChanged();
        Edited?.Invoke(this, change);
    }

    private void Restore(byte[] bytes)
    {
        var restored = PdfFile.Open(bytes, _sourcePassword); // an incremental snapshot of a protected file keeps its protection
        var old = _file;
        _file = restored;
        old.Dispose();
        _pages = null;
    }

    private void Remember(Snapshot snapshot)
    {
        _redo.Clear();
        _undo.AddLast(snapshot);
        var total = _undo.Sum(item => (long)item.Bytes.Length);
        while (_undo.Count > MaxUndoSteps || (total > MaxUndoBytes && _undo.Count > 1))
        {
            total -= _undo.First!.Value.Bytes.Length;
            _undo.RemoveFirst();
        }

        Log.Info($"Edit: {snapshot.Description} ({_undo.Count} undo steps)");
    }

    private sealed record Snapshot(string Description, byte[] Bytes);
}
