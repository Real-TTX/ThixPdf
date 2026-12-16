namespace ThixPdf.Core.Models;

/// <summary>How a saved signature was made (Ausfüllen &amp; Signieren › Signatur).</summary>
public enum SignatureKind
{
    /// <summary>Drawn with the mouse, pen or finger: strokes, placed as vector lines (crisp at every zoom).</summary>
    Drawn = 0,

    /// <summary>Typed: the name in a handwriting font, placed as a picture.</summary>
    Typed = 1,

    /// <summary>A picture of a signature (a scan, PNG/JPEG), placed as it is.</summary>
    Image = 2,
}

/// <summary>What a saved signature is for: the full signature or the initials ("Kürzel").</summary>
public enum SignatureUse
{
    Signature = 0,
    Initials = 1,
}

/// <summary>A point of a drawn stroke, in the unit box of the signature (0…1 both ways, the box has <see cref="SavedSignature.AspectRatio"/>).</summary>
public readonly record struct StrokePoint(double X, double Y);

/// <summary>
/// A signature kept for later (Datei › Signaturen): drawn, typed or a picture. Kept on this computer and – when MatCloud is connected – the same
/// on every device of the account (collection "signatures" of the general sync). Only <see cref="Business.SignatureService"/> changes it.
/// </summary>
public sealed record SavedSignature
{
    /// <summary>The key in the cloud and in the library (a GUID, never changes).</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>"Unterschrift", "Kürzel MS" – how the list and the ribbon name it.</summary>
    public string Name { get; init; } = "";

    public SignatureUse Use { get; init; }

    public SignatureKind Kind { get; init; }

    /// <summary>The strokes of a <see cref="SignatureKind.Drawn"/> signature in the unit box.</summary>
    public IReadOnlyList<IReadOnlyList<StrokePoint>> Strokes { get; init; } = [];

    /// <summary>Width : height of the signature's box (3 = three times as wide as high).</summary>
    public double AspectRatio { get; init; } = 3;

    /// <summary>The text of a <see cref="SignatureKind.Typed"/> signature ("Anna Berger").</summary>
    public string Text { get; init; } = "";

    /// <summary>The handwriting style of a typed signature (<see cref="SignatureFonts"/>).</summary>
    public string Font { get; init; } = SignatureFonts.Default;

    /// <summary>The PNG of an <see cref="SignatureKind.Image"/> signature (base64), and the picture a typed one was rendered to.</summary>
    public string? ImageBase64 { get; init; }

    /// <summary>The ink: "#1F3A93" (blue), "#111111" (black) …</summary>
    public string Color { get; init; } = SignatureInks.Blue;

    /// <summary>The width of a drawn stroke in points when the signature is 40 pt high.</summary>
    public double StrokeWidth { get; init; } = 1.6;

    /// <summary>The one signature (of its <see cref="Use"/>) the ribbon places with a single click.</summary>
    public bool IsDefault { get; init; }

    public DateTimeOffset CreateDate { get; init; }

    public DateTimeOffset UpdateDate { get; init; }

    /// <summary>False while a change waits for the cloud (the general sync pushes it).</summary>
    public bool IsSynced { get; init; }
}

/// <summary>The shape of a stamp.</summary>
public enum StampShape
{
    /// <summary>A frame with round corners (GENEHMIGT).</summary>
    Rounded = 0,

    /// <summary>A plain rectangle.</summary>
    Rectangle = 1,

    /// <summary>Text only, no frame.</summary>
    TextOnly = 2,
}

/// <summary>
/// A stamp (Kommentieren › Stempel): a word in a frame, with an optional second line that may name the author and the date ("{name}",
/// "{date}", "{time}"). The standard stamps (GENEHMIGT, GEPRÜFT …) have fixed ids, so every device means the same one. Synced like the
/// signatures (collection "stamps").
/// </summary>
public sealed record SavedStamp
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>The big word: "GENEHMIGT".</summary>
    public string Text { get; init; } = "";

    /// <summary>The second line, a template: "{name}, {date}". Empty: none.</summary>
    public string Subtext { get; init; } = "";

    /// <summary>The colour of text and frame: "#1E7B34" (green), "#C0262D" (red), "#1F4FA8" (blue).</summary>
    public string Color { get; init; } = "#1E7B34";

    public StampShape Shape { get; init; }

    /// <summary>One of the standard stamps every installation has (deleting one hides it everywhere; it can be made again).</summary>
    public bool IsStandard { get; init; }

    /// <summary>The order in the gallery (smaller first).</summary>
    public int Order { get; init; }

    public DateTimeOffset CreateDate { get; init; }

    public DateTimeOffset UpdateDate { get; init; }

    public bool IsSynced { get; init; }
}

/// <summary>An item deleted here whose deletion still has to reach the cloud (or arrived from it: it keeps the standard stamps away).</summary>
public sealed record LibraryTombstone(string Collection, Guid Id, DateTimeOffset DeleteDate, bool IsSynced = false);

/// <summary>
/// library.json in the data folder: the signatures and stamps of this computer, the deletions, and how far the general sync has read
/// (<see cref="Account"/> names the cloud account the revision belongs to: another account starts again from 0).
/// </summary>
public sealed record LibraryData
{
    public IReadOnlyList<SavedSignature> Signatures { get; init; } = [];

    public IReadOnlyList<SavedStamp> Stamps { get; init; } = [];

    public IReadOnlyList<LibraryTombstone> Tombstones { get; init; } = [];

    /// <summary>True once the standard stamps were put into the library (they are not put back after the person deleted them).</summary>
    public bool HasStandardStamps { get; init; }

    /// <summary>"user@https://cloud…" of the last sync; empty: never synced.</summary>
    public string Account { get; init; } = "";

    /// <summary>The last revision of the general sync this computer has applied.</summary>
    public long LastRevision { get; init; }
}

/// <summary>The inks of a signature: the colours a person signs with.</summary>
public static class SignatureInks
{
    public const string Blue = "#1F3A93";
    public const string Black = "#151515";
    public const string Red = "#B3261E";

    public static IReadOnlyList<(string Color, string Name)> All => [(Blue, T("Blau", "Blue")), (Black, T("Schwarz", "Black")), (Red, T("Rot", "Red"))];
}

/// <summary>The handwriting styles of a typed signature: a family per system, the first one installed is used.</summary>
public static class SignatureFonts
{
    public const string Default = "Schreibschrift";

    /// <summary>Style name → font families to try (Windows, macOS), last resort an italic serif.</summary>
    public static IReadOnlyList<(string Name, string[] Families)> All { get; } =
    [
        (Default, ["Segoe Script", "Snell Roundhand", "Apple Chancery", "Brush Script MT"]),
        ("Handschrift", ["Ink Free", "Bradley Hand", "Noteworthy", "Segoe Print"]),
        ("Kursiv", ["Georgia", "Times New Roman", "Baskerville"]),
    ];

    /// <summary>The name of a style as a person reads it (the stored name stays German: it is the key of <see cref="All"/> in the library).</summary>
    public static string DisplayName(string name) => name switch
    {
        Default => T("Schreibschrift", "Script"),
        "Handschrift" => T("Handschrift", "Handwriting"),
        "Kursiv" => T("Kursiv", "Italic"),
        _ => name,
    };
}
