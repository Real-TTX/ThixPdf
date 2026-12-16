using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;

namespace ThixPdf.Core.Documents;

/// <summary>
/// The document of one window, UI-free: ThixPdf derives its PDF model from it. The base knows where the document lives, whether it
/// has unsaved changes and what undo can do; reading and writing the bytes is the model's, reading and writing the FILE is
/// <see cref="Business.DocumentService"/>'s (atomic save, recent list, recovery). The shell comes from ThixOffice's OfficeDocument.
/// </summary>
public abstract class AppDocument
{
    /// <summary>A new, empty document named <paramref name="untitledName"/> ("PDF1") until it is saved.</summary>
    protected AppDocument(string untitledName) => UntitledName = untitledName;

    /// <summary>Raised when the content, the unsaved state, the file or the undo state changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Names the recovery file of this document (it outlives a crash, never the document).</summary>
    public Guid RecoveryId { get; } = Guid.NewGuid();

    /// <summary>The file, or null while the document was never saved.</summary>
    public string? FilePath { get; private set; }

    /// <summary>The type the file has (null while never saved).</summary>
    public DocumentType? FileType { get; private set; }

    /// <summary>"PDF1" – the name while there is no file.</summary>
    public string UntitledName { get; }

    /// <summary>What the title bar shows: the file name with its extension, or the untitled name.</summary>
    public virtual string Title => FilePath is null ? UntitledName : Path.GetFileName(FilePath);

    /// <summary>True while there are changes that are not in the file.</summary>
    public bool IsDirty { get; private set; }

    /// <summary>True for a document brought back from a recovery file after a crash (it has no file of its own until saved).</summary>
    public bool IsRecovered { get; internal set; }

    /// <summary>True for a new document nobody touched: a file opened in its place replaces it.</summary>
    public bool IsPristine => FilePath is null && !IsDirty && !IsRecovered;

    /// <summary>
    /// The MatDrive item this document belongs to, or null for a local file. A Drive document's <see cref="FilePath"/> is its local
    /// working copy (<see cref="Business.DriveService"/>); saving writes it, then uploads a new version.
    /// </summary>
    public DriveOrigin? Drive { get; private set; }

    /// <summary>Where the upload of a MatDrive document stands (<see cref="DriveSyncState.Uploaded"/> for a local file).</summary>
    public DriveSyncState DriveState { get; private set; }

    /// <summary>True for a document of MatDrive.</summary>
    public bool IsInDrive => Drive is not null;

    /// <summary>Where the document lives, for people: the file path, "MatDrive: /Verträge/Mietvertrag.pdf" or "Noch nicht gespeichert".</summary>
    public string LocationText => Drive is { } drive ? $"MatDrive: {drive.DisplayPath}" : FilePath ?? T("Noch nicht gespeichert", "Not saved yet");

    /// <summary>
    /// True for a document protected with a password (Schützen › Kennwort): its saves (and recovery files) are encrypted. The password
    /// lives in memory only – never in settings, logs or the recent list.
    /// </summary>
    public bool HasPassword => Password is not null;

    /// <summary>The password of the document (null: none); only the business layer and the model read it.</summary>
    protected internal string? Password { get; private set; }

    /// <summary>
    /// Protects the document with <paramref name="password"/> (null or empty removes the protection). A change of the protection is a
    /// change that needs a save; a password that is too long is refused at the field "Password".
    /// </summary>
    public void SetPassword(string? password)
    {
        password = string.IsNullOrEmpty(password) ? null : password;
        if (password is not null)
        {
            DocumentPassword.CheckLength(password);
        }

        if (password == Password)
        {
            return;
        }

        Password = password;
        MarkUnsaved();
    }

    public abstract bool CanUndo { get; }

    public abstract bool CanRedo { get; }

    public abstract void Undo();

    public abstract void Redo();

    /// <summary>
    /// Loads the content (the file is opened by the business layer; <paramref name="stream"/> is the whole file and seekable). A protected
    /// file without <paramref name="password"/> throws <see cref="PasswordRequiredException"/> naming <paramref name="fileName"/>, a wrong
    /// one <see cref="WrongPasswordException"/>. Returns true when the file was protected (and <paramref name="password"/> opened it).
    /// </summary>
    protected abstract bool Read(Stream stream, string fileName, string? password);

    /// <summary>
    /// Writes the content (into a temporary file that replaces the document once it is complete), protected with
    /// <paramref name="password"/> when it is not null.
    /// </summary>
    protected abstract void Write(Stream stream, string? password);

    /// <summary>The document was saved as a file of <paramref name="type"/>.</summary>
    protected virtual void OnSaved(DocumentType type)
    {
    }

    /// <summary>
    /// The business layer reads a file into the model through this. A protected file needs <paramref name="password"/>: without it a
    /// <see cref="PasswordRequiredException"/> naming <paramref name="fileName"/>, a wrong one a <see cref="WrongPasswordException"/>;
    /// the password is kept for the next save.
    /// </summary>
    internal void ReadContent(Stream stream, string fileName, string? password = null)
    {
        var isProtected = Read(stream, fileName, password);
        Password = isProtected ? password : null;
    }

    /// <summary>The business layer writes the model (its file, the recovery file) through this: protected with the document's password when it has one.</summary>
    internal void WriteContent(Stream stream) => Write(stream, Password);

    /// <summary>The business layer writes the model into a file of <paramref name="type"/> through this (PDF is the only type).</summary>
    internal void WriteContentAs(Stream stream, DocumentType type) => Write(stream, Password);

    /// <summary>The model calls this after every change of its content.</summary>
    protected void OnContentChanged()
    {
        IsDirty = true;
        RaiseChanged();
    }

    /// <summary>Tells the views that something changed without a new unsaved state (undo stack, selection).</summary>
    protected void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    internal void MarkSaved(string path, DocumentType type)
    {
        FilePath = path;
        FileType = type;
        IsDirty = false;
        IsRecovered = false;
        OnSaved(type);
        RaiseChanged();
    }

    /// <summary>The business layer ties the document to a MatDrive item (null: a local file again) and sets its upload state.</summary>
    internal void SetDrive(DriveOrigin? origin, DriveSyncState state)
    {
        Drive = origin;
        DriveState = origin is null ? DriveSyncState.Uploaded : state;
        RaiseChanged();
    }

    internal void MarkUnsaved()
    {
        IsDirty = true;
        RaiseChanged();
    }
}
