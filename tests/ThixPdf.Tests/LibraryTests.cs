using System.Text.Json;
using ThixPdf.Core.Business;
using ThixPdf.Core.Infrastructure;
using ThixPdf.Core.Models;
using ThixPdf.Core.Platform;

namespace ThixPdf.Tests;

/// <summary>The signatures and stamps: every check at its field, the defaults, the policy, the standard stamps and the sync of two computers.</summary>
public sealed class LibraryTests
{
    private static readonly IReadOnlyList<IReadOnlyList<StrokePoint>> Scribble =
    [
        [new(0.05, 0.6), new(0.2, 0.3), new(0.35, 0.7), new(0.5, 0.35)],
        [new(0.55, 0.5), new(0.95, 0.45)],
    ];

    [Fact]
    public void A_signature_is_refused_at_the_field_that_is_wrong()
    {
        using var data = new TestData();
        var drawn = SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Drawn);

        Assert.Equal("Name", Assert.Throws<BusinessException>(() => SignatureService.Save(drawn with { Name = "  ", Strokes = Scribble })).Field);
        Assert.Equal("Name", Assert.Throws<BusinessException>(() => SignatureService.Save(drawn with { Name = new string('x', 61), Strokes = Scribble })).Field);
        Assert.Equal("Strokes", Assert.Throws<BusinessException>(() => SignatureService.Save(drawn)).Field);
        Assert.Equal("Strokes", Assert.Throws<BusinessException>(() => SignatureService.Save(drawn with { Strokes = [[new(0.1, 0.1)]] })).Field);
        Assert.Equal("Color", Assert.Throws<BusinessException>(() => SignatureService.Save(drawn with { Strokes = Scribble, Color = "blau" })).Field);

        var typed = SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Typed) with { Text = "" };
        Assert.Equal("Text", Assert.Throws<BusinessException>(() => SignatureService.Save(typed)).Field);

        var picture = SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Image);
        Assert.Equal("Image", Assert.Throws<BusinessException>(() => SignatureService.Save(picture)).Field);
        Assert.Equal("Image", Assert.Throws<BusinessException>(() => SignatureService.Save(picture with { ImageBase64 = "kein bild" })).Field);
        Assert.Equal("Image", Assert.Throws<BusinessException>(() => SignatureService.Save(picture with { ImageBase64 = Convert.ToBase64String("GIF89a"u8.ToArray()) })).Field);
        Assert.Empty(SignatureService.List());
    }

    [Fact]
    public void Points_are_held_in_the_box_and_the_first_signature_of_a_use_is_the_default()
    {
        using var data = new TestData();
        var first = SignatureService.Save(SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Drawn) with { Strokes = [[new(-1, 0.5), new(2, double.NaN), new(0.5, 1.5)]] });
        Assert.Equal([new StrokePoint(0, 0.5), new StrokePoint(0.5, 1)], first.Strokes.Single());
        Assert.True(first.IsDefault);
        Assert.False(first.IsSynced);

        var second = SignatureService.Save(SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Typed) with { Text = "Anna Berger" });
        Assert.Equal("Unterschrift 2", second.Name);
        Assert.False(second.IsDefault);
        var initials = SignatureService.Save(SignatureService.CreateNew(SignatureUse.Initials, SignatureKind.Typed) with { Text = "AB" });
        Assert.True(initials.IsDefault);
        Assert.Equal(first.Id, SignatureService.DefaultOf(SignatureUse.Signature)!.Id);

        SignatureService.SetDefault(second.Id);
        Assert.Equal(second.Id, SignatureService.DefaultOf(SignatureUse.Signature)!.Id);
        Assert.False(SignatureService.Find(first.Id)!.IsDefault);

        SignatureService.Delete(second.Id);
        Assert.True(SignatureService.Find(first.Id)!.IsDefault);
        Assert.Contains(LibraryStore.Read().Tombstones, tombstone => tombstone.Id == second.Id && !tombstone.IsSynced);
        Assert.Throws<BusinessException>(() => SignatureService.Delete(second.Id));

        Assert.Equal([initials.Id], SignatureService.List("ab").Select(signature => signature.Id));
        Assert.Equal(2, SignatureService.List(sort: SignatureSort.Newest).Count);
    }

    [Fact]
    public void A_picture_signature_takes_png_and_jpeg()
    {
        using var data = new TestData();
        var png = Convert.ToBase64String([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0]);
        var saved = SignatureService.Save(SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Image) with { ImageBase64 = png });
        Assert.Equal(png, saved.ImageBase64);
        Assert.Empty(saved.Strokes);
    }

    [Fact]
    public void The_policy_keeps_signatures_off_the_computer()
    {
        using var data = new TestData();
        SignatureService.Save(SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Drawn) with { Strokes = Scribble });
        data.Policies.Add(AccessPolicy.DisableSavedSignatures);

        Assert.False(SignatureService.IsAllowed);
        Assert.Empty(SignatureService.List());
        Assert.Null(SignatureService.DefaultOf(SignatureUse.Signature));
        Assert.Contains("DisableSavedSignatures", Assert.Throws<BusinessException>(() => SignatureService.Save(SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Drawn) with { Strokes = Scribble })).Message, StringComparison.Ordinal);
        Assert.DoesNotContain(LibrarySyncService.Pending(), item => item.Collection == LibrarySyncService.SignaturesCollection);
    }

    [Fact]
    public void The_standard_stamps_come_once_and_stay_deleted()
    {
        using var data = new TestData();
        var stamps = StampService.List();
        Assert.Equal(StampService.StandardStamps.Select(stamp => stamp.Text), stamps.Select(stamp => stamp.Text));
        Assert.All(stamps, stamp => Assert.True(stamp.IsSynced));

        var draft = stamps.Single(stamp => stamp.Text == "ENTWURF");
        StampService.Delete(draft.Id);
        LibraryStore.Reset();
        Assert.DoesNotContain(StampService.List(), stamp => stamp.Text == "ENTWURF");

        Assert.Equal("Text", Assert.Throws<BusinessException>(() => StampService.Save(StampService.CreateNew())).Field);
        Assert.Equal("Text", Assert.Throws<BusinessException>(() => StampService.Save(StampService.CreateNew() with { Text = new string('X', 31) })).Field);
        Assert.Equal("Color", Assert.Throws<BusinessException>(() => StampService.Save(StampService.CreateNew() with { Text = "BEZAHLT", Color = "" })).Field);
        var paid = StampService.Save(StampService.CreateNew() with { Text = " BEZAHLT " });
        Assert.Equal("BEZAHLT", paid.Text);
        Assert.Equal(paid.Id, StampService.List().Last().Id);
        Assert.Equal([paid.Id], StampService.List("bezahlt").Select(stamp => stamp.Id));
    }

    [Fact]
    public void The_second_line_of_a_stamp_names_the_author_and_the_moment()
    {
        var moment = new DateTimeOffset(2026, 11, 26, 9, 5, 0, TimeSpan.FromHours(1));
        Assert.Equal("Anna Berger, 26.11.2026 09:05", StampService.FormatSubtext("{name}, {date} {time}", "Anna Berger", moment));
        Assert.Equal("", StampService.FormatSubtext("", "Anna", moment));
    }

    [Fact]
    public async Task Two_computers_keep_the_same_signatures_and_stamps()
    {
        using var data = new TestData();
        var cloud = CloudTests.Use(new SampleCloud());
        await CloudService.ConnectAsync(SampleCloud.ServerUrl, SampleCloud.UserName, SampleCloud.Password, "BÜRO-PC");

        var signature = SignatureService.Save(SignatureService.CreateNew(SignatureUse.Signature, SignatureKind.Drawn) with { Strokes = Scribble });
        var confidential = StampService.List().Single(stamp => stamp.Text == "VERTRAULICH");
        StampService.Delete(confidential.Id);
        await LibrarySyncService.SyncOnceAsync();

        Assert.True(SignatureService.Find(signature.Id)!.IsSynced);
        Assert.Empty(LibrarySyncService.Pending());
        var pushed = Assert.Single(cloud.SyncItems(cloud.App, LibrarySyncService.SignaturesCollection));
        Assert.Equal(signature.Strokes.Count, JsonSerializer.Deserialize<SavedSignature>(pushed.Data!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Strokes.Count);

        // the laptop: its own data folder, the same account
        SwitchComputer(data, cloud, "laptop");
        await CloudService.ConnectAsync(SampleCloud.ServerUrl, SampleCloud.UserName, SampleCloud.Password, "LAPTOP");
        await LibrarySyncService.SyncOnceAsync();
        Assert.Equal(signature.Id, Assert.Single(SignatureService.List()).Id);
        Assert.DoesNotContain(StampService.List(), stamp => stamp.Id == confidential.Id);

        // a newer change elsewhere wins, an older one does not
        var renamed = SignatureService.Find(signature.Id)! with { Name = "Unterschrift Büro", UpdateDate = AppClock.Now.AddMinutes(5) };
        cloud.PushElsewhere(cloud.App, LibrarySyncService.SignaturesCollection, signature.Id.ToString(), JsonSerializer.Serialize(renamed, new JsonSerializerOptions(JsonSerializerDefaults.Web)), renamed.UpdateDate);
        await LibrarySyncService.SyncOnceAsync();
        Assert.Equal("Unterschrift Büro", SignatureService.Find(signature.Id)!.Name);

        AppClock.Pin(renamed.UpdateDate.AddMinutes(10));
        SignatureService.Save(SignatureService.Find(signature.Id)! with { Name = "Hier geändert" });
        var stale = renamed with { Name = "Alt" };
        cloud.PushElsewhere(cloud.App, LibrarySyncService.SignaturesCollection, signature.Id.ToString(), JsonSerializer.Serialize(stale, new JsonSerializerOptions(JsonSerializerDefaults.Web)), renamed.UpdateDate.AddMinutes(1));
        await LibrarySyncService.SyncOnceAsync();
        Assert.Equal("Hier geändert", SignatureService.Find(signature.Id)!.Name);
        var inCloud = cloud.SyncItem(cloud.App, LibrarySyncService.SignaturesCollection, signature.Id.ToString())!.Data!;
        Assert.Equal("Hier geändert", JsonSerializer.Deserialize<SavedSignature>(inCloud, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Name);

        // deleted on the laptop: gone in the cloud
        SignatureService.Delete(signature.Id);
        await LibrarySyncService.SyncOnceAsync();
        Assert.Empty(cloud.SyncItems(cloud.App, LibrarySyncService.SignaturesCollection));
    }

    /// <summary>Another computer: a data folder of its own (settings, library), the same cloud and token store.</summary>
    private static void SwitchComputer(TestData data, SampleCloud cloud, string name)
    {
        AppPaths.UseDirectoryForTests(Path.Combine(data.Folder, name));
        SettingsService.ResetCache();
        LibraryStore.Reset();
        CloudService.ResetForTests();
        CloudTests.Use(cloud);
    }
}
