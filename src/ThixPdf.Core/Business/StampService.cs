using System.Globalization;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;

namespace ThixPdf.Core.Business;

/// <summary>
/// The stamps (Datei › Stempel, Kommentieren › Stempel): the standard stamps every installation starts with (GENEHMIGT, GEPRÜFT …, fixed ids so
/// every device means the same one) and the person's own. List with search, create, change, delete; every check here, refusals at their field.
/// A change waits for the cloud and kicks the sync.
/// </summary>
public static class StampService
{
    public const int MaxTextLength = 30;
    public const int MaxSubtextLength = 80;

    public const string Green = "#1E7B34";
    public const string Red = "#C0262D";
    public const string Blue = "#1F4FA8";
    public const string Grey = "#5B6470";

    /// <summary>The colours the form offers.</summary>
    public static IReadOnlyList<(string Color, string Name)> Palette => [(Green, T("Grün", "Green")), (Red, T("Rot", "Red")), (Blue, T("Blau", "Blue")), (Grey, T("Grau", "Gray"))];

    /// <summary>The standard stamps (fixed ids: the same on every device; deleting one deletes it everywhere).</summary>
    public static IReadOnlyList<SavedStamp> StandardStamps { get; } =
    [
        Standard("2f0a6a1e-6d1b-4c1e-9a5e-000000000001", "GENEHMIGT", "{name}, {date}", Green, 1),
        Standard("2f0a6a1e-6d1b-4c1e-9a5e-000000000002", "GEPRÜFT", "{name}, {date}", Blue, 2),
        Standard("2f0a6a1e-6d1b-4c1e-9a5e-000000000003", "ERLEDIGT", "{date}", Green, 3),
        Standard("2f0a6a1e-6d1b-4c1e-9a5e-000000000004", "ABGELEHNT", "{name}, {date}", Red, 4),
        Standard("2f0a6a1e-6d1b-4c1e-9a5e-000000000005", "ENTWURF", "", Grey, 5),
        Standard("2f0a6a1e-6d1b-4c1e-9a5e-000000000006", "VERTRAULICH", "", Red, 6),
        Standard("2f0a6a1e-6d1b-4c1e-9a5e-000000000007", "EINGEGANGEN", "{date}, {time}", Blue, 7),
        Standard("2f0a6a1e-6d1b-4c1e-9a5e-000000000008", "KOPIE", "", Grey, 8),
    ];

    public static event EventHandler? Changed
    {
        add => LibraryStore.Changed += value;
        remove => LibraryStore.Changed -= value;
    }

    /// <summary>The stamps (the standard ones put in once), filtered by <paramref name="search"/> and in their order.</summary>
    public static IReadOnlyList<SavedStamp> List(string? search = null)
    {
        EnsureStandardStamps();
        IEnumerable<SavedStamp> stamps = LibraryStore.Read().Stamps;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            stamps = stamps.Where(stamp => stamp.Text.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                                           || stamp.Subtext.Contains(text, StringComparison.CurrentCultureIgnoreCase));
        }

        return [.. stamps.OrderBy(stamp => stamp.Order).ThenBy(stamp => stamp.Text, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static SavedStamp? Find(Guid id) => LibraryStore.Read().Stamps.FirstOrDefault(stamp => stamp.Id == id);

    /// <summary>A new stamp (not saved yet): green, with name and date, after the others.</summary>
    public static SavedStamp CreateNew() => new()
    {
        Text = "",
        Subtext = "{name}, {date}",
        Color = Green,
        Order = (LibraryStore.Read().Stamps.Select(stamp => stamp.Order).DefaultIfEmpty(0).Max()) + 1,
    };

    /// <summary>Checks and saves a stamp (new or changed); returns it as saved.</summary>
    public static SavedStamp Save(SavedStamp stamp)
    {
        var text = (stamp.Text ?? "").Trim();
        if (text.Length == 0)
        {
            throw new BusinessException(T("Bitte geben Sie den Text des Stempels ein.", "Please enter the text of the stamp."), "Text");
        }

        if (text.Length > MaxTextLength)
        {
            throw new BusinessException(F("Der Text darf höchstens {0} Zeichen lang sein.", "The text can be at most {0} characters long.", MaxTextLength), "Text");
        }

        var subtext = (stamp.Subtext ?? "").Trim();
        if (subtext.Length > MaxSubtextLength)
        {
            throw new BusinessException(F("Die zweite Zeile darf höchstens {0} Zeichen lang sein.", "The second line can be at most {0} characters long.", MaxSubtextLength), "Subtext");
        }

        if (!SignatureService.IsColor(stamp.Color))
        {
            throw new BusinessException(T("Bitte wählen Sie eine Farbe.", "Please choose a color."), "Color");
        }

        EnsureStandardStamps();
        var now = AppClock.Now;
        SavedStamp? saved = null;
        LibraryStore.Update(library =>
        {
            var existing = library.Stamps.FirstOrDefault(item => item.Id == stamp.Id);
            saved = stamp with { Text = text, Subtext = subtext, CreateDate = existing?.CreateDate ?? now, UpdateDate = now, IsSynced = false };
            return library with { Stamps = [.. library.Stamps.Where(item => item.Id != stamp.Id), saved] };
        });

        Log.Info("A stamp was saved");
        LibrarySyncService.Kick();
        return saved!;
    }

    /// <summary>Deletes a stamp here and – through the sync – everywhere (a standard stamp too; it is not put back).</summary>
    public static void Delete(Guid id)
    {
        var now = AppClock.Now;
        var found = false;
        LibraryStore.Update(library =>
        {
            if (!library.Stamps.Any(item => item.Id == id))
            {
                return library;
            }

            found = true;
            return library with
            {
                Stamps = [.. library.Stamps.Where(item => item.Id != id)],
                Tombstones = [.. library.Tombstones.Where(tombstone => tombstone.Id != id), new LibraryTombstone(LibrarySyncService.StampsCollection, id, now)],
            };
        });

        if (!found)
        {
            throw new BusinessException(T("Diesen Stempel gibt es nicht mehr.", "This stamp no longer exists."));
        }

        Log.Info("A stamp was deleted");
        LibrarySyncService.Kick();
    }

    /// <summary>
    /// The second line as it is stamped: "{name}" the author (Einstellungen › Benutzername), "{date}" 26.11.2026, "{time}" 14:32 (German formats).
    /// </summary>
    public static string FormatSubtext(string template, string author, DateTimeOffset moment)
    {
        var german = CultureInfo.GetCultureInfo("de-DE");
        return template
            .Replace("{name}", author, StringComparison.OrdinalIgnoreCase)
            .Replace("{date}", moment.ToString("dd.MM.yyyy", german), StringComparison.OrdinalIgnoreCase)
            .Replace("{time}", moment.ToString("HH:mm", german), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Puts the standard stamps into the library once (as synced: every device has the same, nothing to push).</summary>
    internal static void EnsureStandardStamps()
    {
        if (LibraryStore.Read().HasStandardStamps)
        {
            return;
        }

        LibraryStore.Update(library =>
        {
            if (library.HasStandardStamps)
            {
                return library;
            }

            var deleted = library.Tombstones.Select(tombstone => tombstone.Id).ToHashSet();
            var missing = StandardStamps.Where(stamp => !deleted.Contains(stamp.Id) && library.Stamps.All(item => item.Id != stamp.Id));
            return library with { Stamps = [.. library.Stamps, .. missing], HasStandardStamps = true };
        });
    }

    private static SavedStamp Standard(string id, string text, string subtext, string color, int order) => new()
    {
        Id = Guid.Parse(id),
        Text = text,
        Subtext = subtext,
        Color = color,
        Order = order,
        IsStandard = true,
        CreateDate = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
        UpdateDate = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
        IsSynced = true,
    };
}
