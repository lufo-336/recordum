using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Recordings;
using Recordum.Data.Bridge;
using Recordum.Data.Services;
using Recordum.Data.Sync;

namespace Recordum.Data.Tests.Fixtures.Sync;

/// <summary>Quello che fa chi usa un <see cref="SyncDevice"/>, coi servizi dell'app, e come due o più si scambiano i file.</summary>
internal static class SyncDeviceSteps
{
    public static readonly DateTimeOffset Noon = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Le cose che seguono succedono a quest'ora.</summary>
    public static SyncDevice At(this SyncDevice d, long ms)
    {
        d.Clock.Set(DateTimeOffset.FromUnixTimeMilliseconds(ms));
        return d;
    }

    public static RecordingService Recordings(this SyncDevice d) => new(d.Fixture.Factory, new RecordingEventBus(), d.Fixture.ResetTimes);

    public static HabitContentService Content(this SyncDevice d) => new(d.Fixture.Factory, d.Clock, new RecordingEventBus());

    public static BlockService Library(this SyncDevice d) => new(d.Fixture.Factory, d.Clock, new RecordingEventBus());

    public static PurgeService Trash(this SyncDevice d) => new(d.Fixture.Factory, d.Clock, NullLogger<PurgeService>.Instance);

    public static NoteService Notes(this SyncDevice d) => new(d.Fixture.Factory, NullLogger<NoteService>.Instance, new RecordingEventBus(), d.Fixture.ResetTimes);

    public static DiaryService Diary(this SyncDevice d) => new(d.Fixture.Factory, d.Clock, NullLogger<DiaryService>.Instance, new RecordingEventBus(), d.Fixture.ResetTimes);

    /// <summary>Riscrive una registrazione com'è adesso, cambiata da <paramref name="change"/>.</summary>
    public static async Task CorrectAsync(this SyncDevice d, Guid id, Func<Recording, Recording> change) =>
        await d.Recordings().CorrectAsync(id, change((await d.Recordings().GetAsync(id))!.What));

    /// <summary>Il file di <paramref name="from"/> arriva agli altri.</summary>
    public static async Task SendAsync(this SyncDevice from, params SyncDevice[] to)
    {
        var file = await from.WriteFileAsync();
        foreach (var d in to) await d.MergeAsync(file);
    }

    /// <summary>Ognuno scrive prima di aver letto gli altri, poi li legge.</summary>
    public static async Task CrossAsync(params SyncDevice[] all)
    {
        var files = new List<(SyncDevice From, byte[] File)>();
        foreach (var d in all) files.Add((d, await d.WriteFileAsync()));
        foreach (var d in all)
            foreach (var (from, file) in files.Where(f => f.From != d)) await d.MergeAsync(file);
    }

    /// <summary>Si scambiano i file finché hanno gli stessi dati, e da lì un altro giro non cambia niente.</summary>
    public static async Task SettleAsync(params SyncDevice[] all)
    {
        for (var i = 0; i < 3; i++) await CrossAsync(all);
        var dump = await all[0].CanonicalDumpAsync();
        foreach (var d in all.Skip(1)) (await d.CanonicalDumpAsync()).Should().Be(dump, $"{d.Name} e {all[0].Name}");
        foreach (var d in all)
            foreach (var other in all.Where(o => o != d)) (await d.MergeAsync(await other.WriteFileAsync())).Should().Be(new SyncMergeReport(0, 0, 0, 0, 0), $"{d.Name} ha già tutto di {other.Name}");
    }
}
