using System.Text.RegularExpressions;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;

namespace ThixPdf.Core.Business;

/// <summary>How the list of signatures is sorted.</summary>
public enum SignatureSort
{
    Name = 0,
    Newest = 1,
    Kind = 2,
}

/// <summary>
/// The saved signatures (Datei › Signaturen, Ausfüllen &amp; Signieren › Signatur): list with search and sort, create, change, delete, the
/// default of each use. Every check is here – the policy <see cref="AccessPolicy.DisableSavedSignatures"/>, the name, the strokes, the text,
/// the picture, the ink – and refusals name their field (<see cref="BusinessException.Field"/>). A change waits for the cloud (IsSynced false)
/// and kicks the sync.
/// </summary>
public static partial class SignatureService
{
    public const int MaxNameLength = 60;
    public const int MaxTextLength = 80;
    public const int MaxPoints = 20_000;

    /// <summary>The largest picture of a signature (bytes of the PNG/JPEG).</summary>
    public const int MaxImageBytes = 1_500_000;

    /// <summary>Raised after every change of the library (also from the sync, on a worker thread).</summary>
    public static event EventHandler? Changed
    {
        add => LibraryStore.Changed += value;
        remove => LibraryStore.Changed -= value;
    }

    /// <summary>True when signatures may be kept (the policy DisableSavedSignatures is not set).</summary>
    public static bool IsAllowed => !AccessPolicy.AreSavedSignaturesDisabled;

    /// <summary>The signatures, filtered by <paramref name="search"/> (name, text) and sorted; empty under the policy.</summary>
    public static IReadOnlyList<SavedSignature> List(string? search = null, SignatureSort sort = SignatureSort.Name, SignatureUse? use = null)
    {
        if (!IsAllowed)
        {
            return [];
        }

        IEnumerable<SavedSignature> signatures = LibraryStore.Read().Signatures;
        if (use is { } wanted)
        {
            signatures = signatures.Where(signature => signature.Use == wanted);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            signatures = signatures.Where(signature => signature.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                                                       || signature.Text.Contains(text, StringComparison.CurrentCultureIgnoreCase));
        }

        return sort switch
        {
            SignatureSort.Newest => [.. signatures.OrderByDescending(signature => signature.UpdateDate)],
            SignatureSort.Kind => [.. signatures.OrderBy(signature => signature.Use).ThenBy(signature => signature.Kind).ThenBy(signature => signature.Name, StringComparer.CurrentCultureIgnoreCase)],
            _ => [.. signatures.OrderBy(signature => signature.Name, StringComparer.CurrentCultureIgnoreCase)],
        };
    }

    public static SavedSignature? Find(Guid id) => IsAllowed ? LibraryStore.Read().Signatures.FirstOrDefault(signature => signature.Id == id) : null;

    /// <summary>The signature the ribbon places with one click: the default of <paramref name="use"/>, else the newest of that use.</summary>
    public static SavedSignature? DefaultOf(SignatureUse use)
    {
        var candidates = List(use: use);
        return candidates.FirstOrDefault(signature => signature.IsDefault) ?? candidates.OrderByDescending(signature => signature.UpdateDate).FirstOrDefault();
    }

    /// <summary>A new signature with a suggested name ("Unterschrift", "Kürzel"), not saved yet.</summary>
    public static SavedSignature CreateNew(SignatureUse use, SignatureKind kind) => new()
    {
        Use = use,
        Kind = kind,
        Name = SuggestName(use),
        Text = use == SignatureUse.Initials ? Initials(SettingsService.AuthorName) : SettingsService.AuthorName,
        AspectRatio = use == SignatureUse.Initials ? 1.6 : 3,
    };

    /// <summary>Checks and saves <paramref name="signature"/> (new or changed). The first of its use becomes the default. Returns it as saved.</summary>
    public static SavedSignature Save(SavedSignature signature)
    {
        AccessPolicy.EnsureSavedSignaturesAllowed();
        var checkedSignature = Check(signature);
        var now = AppClock.Now;
        SavedSignature? saved = null;
        LibraryStore.Update(library =>
        {
            var existing = library.Signatures.FirstOrDefault(item => item.Id == checkedSignature.Id);
            var isFirstOfUse = !library.Signatures.Any(item => item.Use == checkedSignature.Use && item.Id != checkedSignature.Id);
            saved = checkedSignature with
            {
                CreateDate = existing?.CreateDate ?? now,
                UpdateDate = now,
                IsSynced = false,
                IsDefault = checkedSignature.IsDefault || isFirstOfUse,
            };
            var others = library.Signatures.Where(item => item.Id != saved.Id).Select(item => saved.IsDefault && item.Use == saved.Use && item.IsDefault
                ? item with { IsDefault = false, UpdateDate = now, IsSynced = false }
                : item);
            return library with { Signatures = [.. others, saved] };
        });

        Log.Info($"A signature was saved ({saved!.Kind}, {saved.Use})");
        LibrarySyncService.Kick();
        return saved;
    }

    /// <summary>Makes <paramref name="id"/> the default of its use.</summary>
    public static SavedSignature SetDefault(Guid id)
    {
        var signature = Find(id) ?? throw new BusinessException(T("Diese Signatur gibt es nicht mehr.", "This signature no longer exists."));
        return Save(signature with { IsDefault = true });
    }

    /// <summary>Deletes a signature here and – through the sync – on every device. The default passes to the newest one of the same use.</summary>
    public static void Delete(Guid id)
    {
        AccessPolicy.EnsureSavedSignaturesAllowed();
        var now = AppClock.Now;
        var found = false;
        LibraryStore.Update(library =>
        {
            var signature = library.Signatures.FirstOrDefault(item => item.Id == id);
            if (signature is null)
            {
                return library;
            }

            found = true;
            var rest = library.Signatures.Where(item => item.Id != id).ToList();
            if (signature.IsDefault && rest.Where(item => item.Use == signature.Use).OrderByDescending(item => item.UpdateDate).FirstOrDefault() is { } next)
            {
                rest[rest.IndexOf(next)] = next with { IsDefault = true, UpdateDate = now, IsSynced = false };
            }

            return library with
            {
                Signatures = rest,
                Tombstones = [.. library.Tombstones.Where(tombstone => tombstone.Id != id), new LibraryTombstone(LibrarySyncService.SignaturesCollection, id, now)],
            };
        });

        if (!found)
        {
            throw new BusinessException(T("Diese Signatur gibt es nicht mehr.", "This signature no longer exists."));
        }

        Log.Info("A signature was deleted");
        LibrarySyncService.Kick();
    }

    /// <summary>"Unterschrift", "Unterschrift 2" … / "Kürzel", "Kürzel 2" … – a name not taken yet.</summary>
    public static string SuggestName(SignatureUse use)
    {
        var baseName = use == SignatureUse.Initials ? T("Kürzel", "Initials") : T("Unterschrift", "Signature");
        var taken = LibraryStore.Read().Signatures.Select(signature => signature.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        if (!taken.Contains(baseName))
        {
            return baseName;
        }

        var number = 2;
        while (taken.Contains($"{baseName} {number}"))
        {
            number++;
        }

        return $"{baseName} {number}";
    }

    /// <summary>"Anna Berger" → "AB".</summary>
    public static string Initials(string name) =>
        string.Concat(name.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries).Take(3).Select(part => char.ToUpper(part[0], System.Globalization.CultureInfo.CurrentCulture)));

    /// <summary>The checks of every save; returns the signature cleaned up (trimmed name, points held in the unit box).</summary>
    internal static SavedSignature Check(SavedSignature signature)
    {
        var name = (signature.Name ?? "").Trim();
        if (name.Length == 0)
        {
            throw new BusinessException(T("Bitte geben Sie der Signatur einen Namen.", "Please give the signature a name."), "Name");
        }

        if (name.Length > MaxNameLength)
        {
            throw new BusinessException(F("Der Name darf höchstens {0} Zeichen lang sein.", "The name can be at most {0} characters long.", MaxNameLength), "Name");
        }

        if (!IsColor(signature.Color))
        {
            throw new BusinessException(T("Bitte wählen Sie eine Farbe.", "Please choose a color."), "Color");
        }

        var aspect = double.IsFinite(signature.AspectRatio) ? Math.Clamp(signature.AspectRatio, 0.5, 12) : 3;
        var cleaned = signature with { Name = name, AspectRatio = aspect, Text = (signature.Text ?? "").Trim() };
        return signature.Kind switch
        {
            SignatureKind.Drawn => CheckDrawn(cleaned),
            SignatureKind.Typed => CheckTyped(cleaned),
            SignatureKind.Image => CheckImage(cleaned),
            _ => throw new BusinessException(T("Unbekannte Art der Signatur.", "Unknown kind of signature."), "Kind"),
        };
    }

    private static SavedSignature CheckDrawn(SavedSignature signature)
    {
        var strokes = signature.Strokes
            .Where(stroke => stroke.Count >= 2)
            .Select(stroke => (IReadOnlyList<StrokePoint>)[.. stroke.Where(point => double.IsFinite(point.X) && double.IsFinite(point.Y))
                .Select(point => new StrokePoint(Math.Round(Math.Clamp(point.X, 0, 1), 4), Math.Round(Math.Clamp(point.Y, 0, 1), 4)))])
            .Where(stroke => stroke.Count >= 2)
            .ToList();
        if (strokes.Count == 0)
        {
            throw new BusinessException(T("Bitte zeichnen Sie Ihre Unterschrift in das Feld.", "Please draw your signature in the field."), "Strokes");
        }

        if (strokes.Sum(stroke => stroke.Count) > MaxPoints)
        {
            throw new BusinessException(T("Die Zeichnung hat zu viele Punkte. Bitte zeichnen Sie sie etwas ruhiger noch einmal.", "The drawing has too many points. Please draw it again a little more steadily."), "Strokes");
        }

        var width = double.IsFinite(signature.StrokeWidth) ? Math.Clamp(signature.StrokeWidth, 0.5, 6) : 1.6;
        return signature with { Strokes = strokes, StrokeWidth = width, Text = "", ImageBase64 = null };
    }

    private static SavedSignature CheckTyped(SavedSignature signature)
    {
        if (signature.Text.Length == 0)
        {
            throw new BusinessException(T("Bitte geben Sie den Text der Signatur ein (z. B. Ihren Namen).", "Please enter the text of the signature (e.g. your name)."), "Text");
        }

        if (signature.Text.Length > MaxTextLength)
        {
            throw new BusinessException(F("Der Text darf höchstens {0} Zeichen lang sein.", "The text can be at most {0} characters long.", MaxTextLength), "Text");
        }

        if (!SignatureFonts.All.Any(font => font.Name == signature.Font))
        {
            signature = signature with { Font = SignatureFonts.Default };
        }

        // the picture of a typed signature is made by the UI from text and font; it is optional here (null: drawn when placed)
        if (signature.ImageBase64 is { } image)
        {
            _ = DecodeImage(image);
        }

        return signature with { Strokes = [] };
    }

    private static SavedSignature CheckImage(SavedSignature signature)
    {
        if (string.IsNullOrEmpty(signature.ImageBase64))
        {
            throw new BusinessException(T("Bitte wählen Sie ein Bild Ihrer Unterschrift (PNG oder JPEG).", "Please choose an image of your signature (PNG or JPEG)."), "Image");
        }

        _ = DecodeImage(signature.ImageBase64);
        return signature with { Strokes = [], Text = "" };
    }

    /// <summary>The bytes of a stored picture: a PNG or JPEG, at most <see cref="MaxImageBytes"/>; else refused at the field "Image".</summary>
    public static byte[] DecodeImage(string base64)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            throw new BusinessException(T("Das Bild der Signatur ist beschädigt.", "The image of the signature is damaged."), "Image");
        }

        if (bytes.Length > MaxImageBytes)
        {
            throw new BusinessException(F("Das Bild ist zu groß (höchstens {0:0.#} MB). Bitte verkleinern Sie es.", "The image is too large (at most {0:0.#} MB). Please make it smaller.", MaxImageBytes / 1_000_000.0), "Image");
        }

        var isPng = bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == (byte)'P' && bytes[2] == (byte)'N' && bytes[3] == (byte)'G';
        var isJpeg = bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8;
        if (!isPng && !isJpeg)
        {
            throw new BusinessException(T("Bitte wählen Sie ein PNG- oder JPEG-Bild.", "Please choose a PNG or JPEG image."), "Image");
        }

        return bytes;
    }

    /// <summary>"#RRGGBB".</summary>
    public static bool IsColor(string? color) => color is not null && ColorRegex().IsMatch(color);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex ColorRegex();
}
