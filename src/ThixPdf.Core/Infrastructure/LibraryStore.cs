using ThixPdf.Core.Models;

namespace ThixPdf.Core.Infrastructure;

/// <summary>
/// library.json: the signatures and stamps of this computer (<see cref="LibraryData"/>). One lock, atomic writes (JsonFileStore); the business
/// layer (SignatureService, StampService, LibrarySyncService) is the only user. <see cref="Changed"/> tells the views after every write.
/// </summary>
internal static class LibraryStore
{
    private static readonly JsonFileStore<LibraryData> Store = new(() => AppPaths.LibraryFile, () => new LibraryData());

    /// <summary>Raised after every change (from any thread: the sync writes on a worker).</summary>
    public static event EventHandler? Changed;

    public static LibraryData Read() => Store.Read();

    /// <summary>Changes the library in one step under the lock and saves it.</summary>
    public static LibraryData Update(Func<LibraryData, LibraryData> change)
    {
        var before = Store.Read();
        var after = Store.Update(change);
        if (!ReferenceEquals(before, after))
        {
            Changed?.Invoke(null, EventArgs.Empty);
        }

        return after;
    }

    /// <summary>Drops the cache (tests switch the data folder).</summary>
    public static void Reset() => Store.Reset();
}
