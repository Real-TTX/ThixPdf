using System.Text.Json;
using MatCloud.Contract;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;

namespace ThixPdf.Core.Business;

/// <summary>
/// Keeps the signatures and stamps the same on every device of the MatCloud account: its general sync (app <c>pdf</c>, collections
/// <see cref="SignaturesCollection"/> and <see cref="StampsCollection"/>). A loop on a worker: push what changed here → pull what changed
/// elsewhere → long poll; a change here (<see cref="Kick"/>) or a new sign-in starts the next round at once. Rules: the last writer wins by
/// UpdateDate, deletions travel as tombstones, another account starts from revision 0 and gets everything of this computer. Signatures are
/// not synced at all under the policy DisableSavedSignatures, nothing under DisableCloud. Never logs the content.
/// </summary>
public static class LibrarySyncService
{
    public const string SignaturesCollection = "signatures";
    public const string StampsCollection = "stamps";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly object Gate = new();
    private static CancellationTokenSource? _stop;
    private static CancellationTokenSource _kick = new();
    private static Task? _loop;
    private static bool _subscribed;

    /// <summary>When the last round ended without an error (null: none yet).</summary>
    public static DateTimeOffset? LastSync { get; private set; }

    /// <summary>Starts the loop (it waits while the app is not signed in). Called once at start-up.</summary>
    public static void Start()
    {
        lock (Gate)
        {
            if (!_subscribed)
            {
                CloudService.StatusChanged += (_, status) =>
                {
                    if (status.State == CloudState.Online)
                    {
                        Kick();
                    }
                };
                _subscribed = true;
            }

            if (_loop is { IsCompleted: false })
            {
                return;
            }

            _stop = new CancellationTokenSource();
            var token = _stop.Token;
            _loop = Task.Run(() => RunAsync(token), token);
        }
    }

    public static void Stop()
    {
        Task? loop;
        lock (Gate)
        {
            _stop?.Cancel();
            _stop = null;
            _kick.Cancel();
            loop = _loop;
            _loop = null;
        }

        try
        {
            loop?.Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException)
        {
        }
    }

    /// <summary>Something changed here (or the cloud is back): the next round starts now.</summary>
    public static void Kick()
    {
        lock (Gate)
        {
            _kick.Cancel();
        }
    }

    /// <summary>One round without the long poll (tests, "Jetzt abgleichen").</summary>
    public static async Task SyncOnceAsync(CancellationToken cancellationToken = default)
    {
        using var client = await CloudService.CreateClientAsync(cancellationToken);
        await RoundAsync(client, cancellationToken);
        LastSync = AppClock.Now;
    }

    private static async Task RunAsync(CancellationToken stop)
    {
        var delay = TimeSpan.Zero;
        while (!stop.IsCancellationRequested)
        {
            CancellationToken kicked;
            lock (Gate)
            {
                if (_kick.IsCancellationRequested)
                {
                    _kick = new CancellationTokenSource();
                    delay = TimeSpan.Zero;
                }

                kicked = _kick.Token;
            }

            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop, kicked);
            try
            {
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, wait.Token);
                }

                if (!CloudService.IsConnected || AccessPolicy.IsCloudDisabled)
                {
                    await Task.Delay(Timeout.Infinite, wait.Token); // until a sign-in kicks
                    continue;
                }

                using var client = await CloudService.CreateClientAsync(stop);
                await RoundAsync(client, stop);
                LastSync = AppClock.Now;
                delay = TimeSpan.Zero;
                await client.WaitAsync(LibraryStore.Read().LastRevision, CloudContract.MaxWaitSeconds, wait.Token);
            }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested)
            {
                // kicked: next round now
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                // the cloud's state (offline, signed out, switched off) is CloudService's; the loop waits and tries again
                var explained = CloudService.Explain(exception);
                Log.Warning($"Library sync: {exception.GetType().Name} – {explained.Message}");
                delay = delay == TimeSpan.Zero ? TimeSpan.FromSeconds(15) : TimeSpan.FromSeconds(Math.Min(300, delay.TotalSeconds * 2));
            }
        }
    }

    private static async Task RoundAsync(MatCloudClient client, CancellationToken cancellationToken)
    {
        StampService.EnsureStandardStamps();
        AdoptAccount();
        await PushAsync(client, cancellationToken);
        await PullAsync(client, cancellationToken);
    }

    /// <summary>A sync with another account than the last: start from revision 0 and push everything of this computer.</summary>
    private static void AdoptAccount()
    {
        var cloud = CloudService.Settings;
        var account = $"{cloud.UserName}@{cloud.ServerUrl}";
        if (LibraryStore.Read().Account == account)
        {
            return;
        }

        LibraryStore.Update(library => library.Account == account ? library : library with
        {
            Account = account,
            LastRevision = 0,
            Signatures = [.. library.Signatures.Select(item => item with { IsSynced = false })],
            Stamps = [.. library.Stamps.Select(item => item.IsStandard && item.UpdateDate == StandardDate(item.Id) ? item : item with { IsSynced = false })],
            Tombstones = [.. library.Tombstones.Select(tombstone => tombstone with { IsSynced = false })],
        });
    }

    private static async Task PushAsync(MatCloudClient client, CancellationToken cancellationToken)
    {
        for (var round = 0; round < 50; round++)
        {
            var pending = Pending().Take(SyncContract.MaxBatchSize).ToList();
            if (pending.Count == 0)
            {
                return;
            }

            var response = await client.PushAsync(new SyncPushRequest(pending), cancellationToken);
            foreach (var result in response.Results)
            {
                var item = pending.FirstOrDefault(candidate => candidate.Collection == result.Collection && candidate.Key == result.Key);
                if (item is null)
                {
                    continue;
                }

                if (result.Applied || result.Current is null)
                {
                    MarkSynced(item);
                }
                else
                {
                    Apply(result.Current); // a newer change was there already: it wins here too
                }
            }
        }
    }

    private static async Task PullAsync(MatCloudClient client, CancellationToken cancellationToken)
    {
        while (true)
        {
            var since = LibraryStore.Read().LastRevision;
            var changes = await client.GetChangesAsync(since, SyncContract.MaxBatchSize, cancellationToken);
            foreach (var item in changes.Items.OrderBy(item => item.Revision))
            {
                Apply(item);
            }

            var reached = changes.HasMore && changes.Items.Count > 0 ? changes.Items.Max(item => item.Revision) : Math.Max(changes.Latest, since);
            LibraryStore.Update(library => library with { LastRevision = Math.Max(library.LastRevision, reached) });
            if (!changes.HasMore || changes.Items.Count == 0)
            {
                return;
            }
        }
    }

    /// <summary>What waits for the cloud: changed items and deletions (signatures only when the policy allows them).</summary>
    internal static IEnumerable<SyncItemDto> Pending()
    {
        var library = LibraryStore.Read();
        var withSignatures = !AccessPolicy.AreSavedSignaturesDisabled;
        if (withSignatures)
        {
            foreach (var signature in library.Signatures.Where(item => !item.IsSynced))
            {
                yield return ToItem(SignaturesCollection, signature.Id, signature.UpdateDate, JsonSerializer.Serialize(signature with { IsSynced = true }, Json));
            }
        }

        foreach (var stamp in library.Stamps.Where(item => !item.IsSynced))
        {
            yield return ToItem(StampsCollection, stamp.Id, stamp.UpdateDate, JsonSerializer.Serialize(stamp with { IsSynced = true }, Json));
        }

        foreach (var tombstone in library.Tombstones.Where(item => !item.IsSynced && (withSignatures || item.Collection != SignaturesCollection)))
        {
            yield return new SyncItemDto { Collection = tombstone.Collection, Key = tombstone.Id.ToString(), IsDeleted = true, UpdatedAt = tombstone.DeleteDate };
        }
    }

    /// <summary>Applies an item of the cloud: newer than the local state wins; a deletion removes the item and keeps a tombstone.</summary>
    internal static void Apply(SyncItemDto item)
    {
        if (!Guid.TryParse(item.Key, out var id))
        {
            return;
        }

        if (item.Collection == SignaturesCollection && AccessPolicy.AreSavedSignaturesDisabled)
        {
            return;
        }

        LibraryStore.Update(library =>
        {
            var local = LocalDate(library, item.Collection, id);
            if (local is { } date && date > item.UpdatedAt)
            {
                return library; // the change here is newer: it is pushed next
            }

            if (item.IsDeleted || item.Data is null)
            {
                return library with
                {
                    Signatures = [.. library.Signatures.Where(signature => signature.Id != id)],
                    Stamps = [.. library.Stamps.Where(stamp => stamp.Id != id)],
                    Tombstones = [.. library.Tombstones.Where(tombstone => tombstone.Id != id), new LibraryTombstone(item.Collection, id, item.UpdatedAt, IsSynced: true)],
                };
            }

            try
            {
                return item.Collection switch
                {
                    SignaturesCollection when JsonSerializer.Deserialize<SavedSignature>(item.Data, Json) is { } signature => library with
                    {
                        Signatures = [.. library.Signatures.Where(existing => existing.Id != id), signature with { Id = id, IsSynced = true }],
                        Tombstones = [.. library.Tombstones.Where(tombstone => tombstone.Id != id)],
                    },
                    StampsCollection when JsonSerializer.Deserialize<SavedStamp>(item.Data, Json) is { } stamp => library with
                    {
                        Stamps = [.. library.Stamps.Where(existing => existing.Id != id), stamp with { Id = id, IsSynced = true }],
                        Tombstones = [.. library.Tombstones.Where(tombstone => tombstone.Id != id)],
                    },
                    _ => library,
                };
            }
            catch (JsonException)
            {
                Log.Warning($"Library sync: an item of {item.Collection} could not be read");
                return library;
            }
        });
    }

    private static void MarkSynced(SyncItemDto item)
    {
        if (!Guid.TryParse(item.Key, out var id))
        {
            return;
        }

        LibraryStore.Update(library => library with
        {
            Signatures = [.. library.Signatures.Select(signature => signature.Id == id && signature.UpdateDate == item.UpdatedAt ? signature with { IsSynced = true } : signature)],
            Stamps = [.. library.Stamps.Select(stamp => stamp.Id == id && stamp.UpdateDate == item.UpdatedAt ? stamp with { IsSynced = true } : stamp)],
            Tombstones = [.. library.Tombstones.Select(tombstone => tombstone.Id == id && tombstone.DeleteDate == item.UpdatedAt ? tombstone with { IsSynced = true } : tombstone)],
        });
    }

    private static DateTimeOffset? LocalDate(LibraryData library, string collection, Guid id) => collection switch
    {
        SignaturesCollection => library.Signatures.FirstOrDefault(item => item.Id == id)?.UpdateDate ?? library.Tombstones.FirstOrDefault(item => item.Id == id)?.DeleteDate,
        StampsCollection => library.Stamps.FirstOrDefault(item => item.Id == id)?.UpdateDate ?? library.Tombstones.FirstOrDefault(item => item.Id == id)?.DeleteDate,
        _ => null,
    };

    private static DateTimeOffset StandardDate(Guid id) => StampService.StandardStamps.FirstOrDefault(stamp => stamp.Id == id)?.UpdateDate ?? DateTimeOffset.MinValue;

    private static SyncItemDto ToItem(string collection, Guid id, DateTimeOffset updated, string data) =>
        new() { Collection = collection, Key = id.ToString(), Data = data, UpdatedAt = updated };

    internal static void ResetForTests()
    {
        Stop();
        LastSync = null;
        lock (Gate)
        {
            _kick = new CancellationTokenSource();
        }
    }
}
