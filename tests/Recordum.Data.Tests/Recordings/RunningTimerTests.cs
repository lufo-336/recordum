using System.IO.Compression;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Recordings;
using Recordum.Data.Services;
using Recordum.Data.Services.Queries;
using Recordum.Data.Sync;
using Recordum.Data.Tests.Fixtures;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Export;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Recordings;

/// <summary>Il cronometro sa quale tempo misura, tiene quelli già presi e, quando si ferma, li registra tutti o nessuno.</summary>
public sealed class RunningTimerTests : IAsyncLifetime
{
    private readonly RecordingDb _db = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _db.DisposeAsync();

    private void Wait(double seconds) => _db.Clock.Advance(TimeSpan.FromSeconds(seconds));

    private Task<Guid> ElementAsync(string? name) => _db.ReadAsync(db => db.Elements.Where(e => e.Name == name && e.Kind == Core.Content.ElementKind.Time).Select(e => e.Id).SingleAsync());

    private async Task<(SeededHabit Habit, Guid Work, Guid Easy)> RunAsync() =>
        (await _db.AddAsync(HabitRecipe.Intervals("Corsa", "Lavoro", "Riposo")), await ElementAsync("Lavoro"), await ElementAsync("Riposo"));

    private Task<int[]> LeftAsync() => _db.ReadAsync(async db => new[] { await db.Completions.CountAsync(), await db.ActiveTimers.CountAsync(), await db.RecordDrafts.CountAsync() });

    private async Task SqlAsync(string sql) => await _db.ReadAsync(db => db.Database.ExecuteSqlRawAsync(sql));

    /// <summary>Cinque minuti di lavoro e uno di riposo già presi; il secondo giro di lavoro corre da due minuti.</summary>
    private async Task<(SeededHabit Habit, Guid Work, Guid Easy)> MidwayAsync()
    {
        var run = await RunAsync();
        await _db.Running.StartAsync(run.Habit.Id, run.Work);
        Wait(300);
        await _db.Running.SwitchToAsync(run.Habit.Id, run.Easy, 0);
        Wait(60);
        await _db.Running.SwitchToAsync(run.Habit.Id, run.Work, 1);
        Wait(120);
        return run;
    }

    private const string Midway = "08-18 10:08:00.000 | Giro 0: Lavoro=300s 10:00:00-10:05:00 pausa 0, Riposo=60s 10:05:00-10:06:00 pausa 0 | Giro 1: Lavoro=120s 10:06:00-10:08:00 pausa 0";

    [Fact]
    public async Task A_session_is_recorded_with_its_real_start_end_and_pause()
    {
        var read = await _db.AddAsync(HabitRecipe.Sessions("Lettura"));
        await _db.Running.StartAsync(read.Id, await ElementAsync(null));
        Wait(600);
        await _db.Running.PauseAsync(read.Id);
        Wait(200);
        await _db.Running.ResumeAsync(read.Id);
        Wait(700);
        await _db.Running.PauseAsync(read.Id);
        Wait(100);
        await _db.Running.ResumeAsync(read.Id);
        Wait(500);

        var stopped = await _db.Running.StopAndRecordAsync(read.Id);

        stopped.Seconds.Should().Be(1800);
        (await _db.Recordings.GetAsync(stopped.RecordId)).Should().NotBeNull();
        (await _db.SavedAsync()).Should().Equal("08-18 10:35:00.000 | Time=1800s 10:00:00-10:35:00 pausa 300");
        (await LeftAsync()).Should().Equal(1, 0, 0);
    }

    [Fact]
    public async Task Every_interval_of_every_round_has_its_time_and_together_they_are_the_total()
    {
        var (run, _, _) = await MidwayAsync();

        var stopped = await _db.Running.StopAndRecordAsync(run.Id);

        (await _db.SavedAsync()).Should().Equal(Midway);
        stopped.Seconds.Should().Be(480);
        (await _db.Completions.GetAsync(stopped.RecordId))!.DurationSeconds.Should().Be(480);
        (await LeftAsync()).Should().Equal(1, 0, 0);
    }

    /// <summary>Registrare, togliere il cronometro e togliere i tempi presi sono una cosa sola: erano due transazioni, e un guasto in mezzo lasciava la sessione
    /// registrata e il cronometro acceso.</summary>
    [Theory]
    [InlineData("INSERT ON completions")]
    [InlineData("INSERT ON completion_values")]
    [InlineData("DELETE ON active_timer")]
    [InlineData("DELETE ON record_drafts")]
    public async Task A_stop_that_breaks_halfway_changes_nothing(string step)
    {
        var (run, _, _) = await MidwayAsync();
        var before = await _db.Running.GetAsync(run.Id);
        await SqlAsync($"CREATE TRIGGER guasto BEFORE {step} BEGIN SELECT RAISE(ABORT, 'guasto'); END");

        await _db.Running.Invoking(r => r.StopAndRecordAsync(run.Id).AsTask()).Should().ThrowAsync<DbUpdateException>();

        (await LeftAsync()).Should().Equal(0, 1, 1);
        (await _db.Running.GetAsync(run.Id)).Should().BeEquivalentTo(before);
        await SqlAsync("DROP TRIGGER guasto");
        await _db.Running.StopAndRecordAsync(run.Id);
        (await _db.SavedAsync()).Should().Equal(Midway);
    }

    [Fact]
    public async Task Undo_brings_back_the_timer_and_the_times_already_taken()
    {
        var (run, _, _) = await MidwayAsync();
        var before = await _db.Running.GetAsync(run.Id);
        var stopped = await _db.Running.StopAndRecordAsync(run.Id);

        await _db.Running.RestoreAsync(stopped.Was);
        await _db.Recordings.DeleteAsync(stopped.RecordId);

        (await LeftAsync()).Should().Equal(0, 1, 1);
        (await _db.Running.GetAsync(run.Id)).Should().BeEquivalentTo(before);
        await _db.Running.StopAndRecordAsync(run.Id);
        (await _db.SavedAsync()).Should().Equal(Midway);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Undo_does_not_take_the_place_of_a_timer_started_meanwhile(bool switched)
    {
        var (run, work, rest) = await MidwayAsync();
        var stopped = await _db.Running.StopAndRecordAsync(run.Id);
        await _db.Running.StartAsync(run.Id, work);
        Wait(5);
        if (switched) await _db.Running.SwitchToAsync(run.Id, rest, 0);
        var now = await _db.Running.GetAsync(run.Id);

        await _db.Running.Invoking(r => r.RestoreAsync(stopped.Was).AsTask()).Should().ThrowAsync<TimerAlreadyActiveException>();

        (await _db.Running.GetAsync(run.Id)).Should().BeEquivalentTo(now);
    }

    /// <summary>L'app è morta: non resta che il database.</summary>
    [Fact]
    public async Task After_a_crash_everything_is_still_there()
    {
        var (run, work, rest) = await MidwayAsync();

        var timers = new RunningTimerService(_db.Fx.Factory, _db.Clock, new RecordingEventBus(), _db.Fx.ResetTimes);

        var found = (await timers.ListAsync()).Should().ContainSingle().Subject;
        long start = RecordingDb.Ten.ToUnixTimeMilliseconds();
        found.Should().BeEquivalentTo(new RunningTimer(run.Id, work, 1, start + 360_000, null, 0,
            [new TakenTime(work, 0, 300, start, start + 300_000), new TakenTime(rest, 0, 60, start + 300_000, start + 360_000)]));
        found.TotalMs(_db.Clock.UtcNowMs).Should().Be(480_000);
        (await _db.HomeAsync(run)).Should().BeEquivalentTo(new { SessionTimerStartedAtMs = start, SessionTimerAccumulatedPausedMs = 0L, SessionTimerPausedAtMs = (long?)null });
    }

    /// <summary>La bozza è un formato: il passo 2 ci aggiunge il resto del modulo.</summary>
    [Fact]
    public async Task What_the_draft_looks_like()
    {
        var (_, work, _) = await MidwayAsync();
        long start = RecordingDb.Ten.ToUnixTimeMilliseconds();

        var payload = JsonNode.Parse(await _db.ReadAsync(db => db.RecordDrafts.Select(d => d.PayloadJson).SingleAsync()))!;

        ((int)payload["v"]!, payload["times"]!.AsArray().Count).Should().Be((1, 2));
        JsonNode.DeepEquals(payload["times"]![0], new JsonObject
        {
            ["element"] = work.ToString("D"), ["round"] = 0, ["seconds"] = 300, ["started_at_ms"] = start, ["ended_at_ms"] = start + 300_000, ["paused_seconds"] = 0,
        }).Should().BeTrue(payload.ToJsonString());
    }

    [Fact]
    public async Task The_first_started_comes_first()
    {
        var (read, run) = (await _db.AddAsync(HabitRecipe.Sessions("Lettura")), await _db.AddAsync(HabitRecipe.Sessions("Corsa")));
        await _db.Running.StartAsync(run.Id, null);
        Wait(1);
        await _db.Running.StartAsync(read.Id, null);

        (await _db.Running.ListAsync()).Select(t => t.HabitId).Should().Equal(run.Id, read.Id);
    }

    [Fact]
    public async Task A_session_stopped_while_paused_ended_when_the_pause_began()
    {
        var read = await _db.AddAsync(HabitRecipe.Sessions("Lettura"));
        await _db.Running.StartAsync(read.Id, null);
        Wait(60);
        await _db.Running.PauseAsync(read.Id);
        Wait(3600);

        var stopped = await _db.Running.StopAndRecordAsync(read.Id);

        (await _db.SavedAsync()).Should().Equal("08-18 10:01:00.000 | Time=60s 10:00:00-10:01:00 pausa 0");
        _db.Bus.Published.OfType<CompletionRecordedPayload>().Should().Equal(new CompletionRecordedPayload(stopped.RecordId, read.Id, RecordingDb.Ten.AddMinutes(1).UtcDateTime));
    }

    [Fact]
    public async Task Fractions_of_a_second_are_carried_over_not_lost()
    {
        var (run, work, rest) = await RunAsync();
        await _db.Running.StartAsync(run.Id, work);
        for (var round = 0; round < 3; round++)
        {
            Wait(1.6);
            await _db.Running.SwitchToAsync(run.Id, rest, round);
            Wait(1.6);
            await _db.Running.SwitchToAsync(run.Id, work, round + 1);
        }

        var stopped = await _db.Running.StopAndRecordAsync(run.Id);

        stopped.Seconds.Should().Be(9, "sei volte 1,6 secondi fanno 9,6");
        (await _db.ReadAsync(db => db.CompletionValues.SumAsync(v => v.ValueSeconds))).Should().Be(9);
    }

    [Fact]
    public async Task Going_back_to_an_interval_of_the_same_round_adds_to_its_time()
    {
        var (run, work, rest) = await RunAsync();
        await _db.Running.StartAsync(run.Id, work);
        Wait(100);
        await _db.Running.SwitchToAsync(run.Id, rest, 0);
        Wait(30);
        await _db.Running.SwitchToAsync(run.Id, work, 0);
        Wait(50);

        (await _db.Running.StopAndRecordAsync(run.Id)).Seconds.Should().Be(180);

        (await _db.SavedAsync()).Should().Equal("08-18 10:03:00.000 | Giro 0: Lavoro=150s 10:00:00-10:03:00 pausa 30, Riposo=30s 10:01:40-10:02:10 pausa 0");
    }

    [Fact]
    public async Task Switching_while_paused_stays_paused()
    {
        var (run, work, rest) = await RunAsync();
        await _db.Running.StartAsync(run.Id, work);
        Wait(100);
        await _db.Running.PauseAsync(run.Id);
        Wait(1000);
        await _db.Running.SwitchToAsync(run.Id, rest, 0);
        Wait(1000);
        (await _db.Running.GetAsync(run.Id))!.TotalMs(_db.Clock.UtcNowMs).Should().Be(100_000);
        await _db.Running.ResumeAsync(run.Id);
        Wait(20);

        (await _db.Running.StopAndRecordAsync(run.Id)).Seconds.Should().Be(120);

        (await _db.SavedAsync()).Should().Equal("08-18 10:35:20.000 | Giro 0: Lavoro=100s 10:00:00-10:01:40 pausa 0, Riposo=20s 10:01:40-10:35:20 pausa 2000");
    }

    [Fact]
    public async Task An_interval_that_was_only_crossed_is_not_recorded_but_an_empty_session_is()
    {
        var (run, work, rest) = await RunAsync();
        await _db.Running.StartAsync(run.Id, work);
        await _db.Running.SwitchToAsync(run.Id, rest, 0);
        Wait(40);
        await _db.Running.SwitchToAsync(run.Id, work, 1);
        await _db.Running.StopAndRecordAsync(run.Id);
        await _db.Running.StartAsync(run.Id, work);
        Wait(0.2);
        await _db.Running.StopAndRecordAsync(run.Id);

        (await _db.SavedAsync()).Should().Equal(
            "08-18 10:00:40.000 | Giro 0: Riposo=40s 10:00:00-10:00:40 pausa 0", "08-18 10:00:40.200 | Giro 0: Lavoro=0s 10:00:40-10:00:40 pausa 0");
    }

    /// <summary>In Configura si possono togliere le sessioni o gli intervalli mentre il cronometro corre: il tempo si registra dove stava andando.</summary>
    [Fact]
    public async Task Intervals_taken_away_while_running_keep_their_times()
    {
        var (run, _, _) = await MidwayAsync();
        await _db.Configs.UpsertAsync(run.Id, c => c.HasIntegratedTimer = false);

        await _db.Running.StopAndRecordAsync(run.Id);

        (await _db.SavedAsync()).Should().Equal(Midway);
    }

    /// <summary>Di riposi il cronometro ne ha già preso uno: cancellato per davvero, quel minuto non avrebbe più un nome.</summary>
    [Fact]
    public async Task An_interval_already_measured_is_kept_when_it_is_taken_away()
    {
        var (run, _, rest) = await MidwayAsync();
        await _db.Configs.RemoveSegmentAsync(rest);

        await _db.Running.StopAndRecordAsync(run.Id);

        (await _db.SavedAsync()).Should().Equal(Midway);
    }

    [Fact]
    public async Task Sessions_taken_away_while_running_keep_their_time()
    {
        var read = await _db.AddAsync(HabitRecipe.Sessions("Lettura"));
        var time = await ElementAsync(null);
        await _db.Running.StartAsync(read.Id, time);
        Wait(60);
        await _db.Configs.UpsertAsync(read.Id, c => c.HasIntegratedTimer = false);

        await _db.Running.StopAndRecordAsync(read.Id);

        (await _db.SavedAsync()).Should().Equal("08-18 10:01:00.000 | Time=60s 10:00:00-10:01:00 pausa 0");
        (await ElementAsync(null)).Should().Be(time, "è lo stesso elemento, tolto dalla pagina: se le sessioni tornano ci si ritrovano");
    }

    /// <summary>Un altro dispositivo ha cancellato l'elemento per davvero: dei tempi presi resta un totale solo, ma resta.</summary>
    [Fact]
    public async Task Times_whose_element_is_gone_are_recorded_together()
    {
        var (run, _, rest) = await MidwayAsync();
        await SqlAsync("DELETE FROM elements WHERE name = 'Lavoro'");

        (await _db.Running.StopAndRecordAsync(run.Id)).Seconds.Should().Be(480);

        (await _db.SavedAsync()).Should().Equal("08-18 10:08:00.000 | Time=420s 10:00:00-10:08:00 pausa 60 | Giro 0: Riposo=60s 10:05:00-10:06:00 pausa 0");
        (await _db.ReadAsync(db => db.Elements.SingleAsync(e => e.Name == null))).RemovedAt.Should().NotBeNull("la pagina dell'abitudine non cambia");
        rest.Should().NotBeEmpty();
    }

    [Fact]
    public async Task What_is_written_beside_goes_into_the_same_recording()
    {
        var km = Field.Number("Km", decimals: true);
        var run = await _db.AddAsync(HabitRecipe.Sessions("Corsa", km));
        await _db.Running.StartAsync(run.Id, await ElementAsync(null));
        Wait(60);

        await _db.Running.StopAndRecordAsync(run.Id, [new RecordingValue(km.Id, 7.5m)]);

        (await _db.SavedAsync()).Should().Equal("08-18 10:01:00.000 | Time=60s 10:00:00-10:01:00 pausa 0, Km=7.5");
    }

    [Fact]
    public async Task Discarding_leaves_nothing_and_says_how_much_it_was()
    {
        var (run, _, _) = await MidwayAsync();

        (await _db.Running.DiscardAsync(run.Id)).Should().Be(480);

        (await LeftAsync()).Should().Equal(0, 0, 0);
        await _db.Running.Invoking(r => r.DiscardAsync(run.Id).AsTask()).Should().ThrowAsync<ActiveTimerNotFoundException>();
        await _db.Running.Invoking(r => r.StopAndRecordAsync(run.Id).AsTask()).Should().ThrowAsync<ActiveTimerNotFoundException>();
    }

    [Fact]
    public async Task Only_a_time_of_the_habit_can_be_measured()
    {
        var (run, work, _) = await RunAsync();
        var (other, km) = (await _db.AddAsync(HabitRecipe.Sessions("Lettura", Field.Number("Pagine"))), Guid.Empty);
        km = other.Fields[0];

        await _db.Running.Invoking(r => r.StartAsync(other.Id, work).AsTask()).Should().ThrowAsync<ArgumentException>("è di un'altra abitudine");
        await _db.Running.Invoking(r => r.StartAsync(other.Id, km).AsTask()).Should().ThrowAsync<ArgumentException>("non è un tempo");
        await _db.Running.StartAsync(run.Id, work);
        await _db.Running.Invoking(r => r.SwitchToAsync(run.Id, km, 0).AsTask()).Should().ThrowAsync<ArgumentException>();

        (await _db.Running.GetAsync(run.Id))!.ElementId.Should().Be(work);
        (await LeftAsync()).Should().Equal(0, 1, 0);
    }

    /// <summary>Due «ferma» insieme, dalla barra e dalla pagina: la sessione la registra chi arriva prima. L'altro non trova più la
    /// riga da togliere, e non registra niente.</summary>
    [Fact]
    public async Task A_stop_that_finds_the_timer_gone_does_not_record_the_session_again()
    {
        var (run, _, _) = await MidwayAsync();
        await SqlAsync("CREATE TRIGGER altro BEFORE DELETE ON active_timer BEGIN SELECT RAISE(IGNORE); END");

        await _db.Running.Invoking(r => r.StopAndRecordAsync(run.Id).AsTask()).Should().ThrowAsync<ActiveTimerNotFoundException>();

        (await _db.SavedAsync()).Should().BeEmpty();
    }

    /// <summary>I tempi presi e non registrati sono di questo dispositivo.</summary>
    [Fact]
    public async Task What_is_not_recorded_yet_is_neither_shared_nor_exported()
    {
        var (run, work, _) = await MidwayAsync();

        using var file = new MemoryStream();
        await _db.ReadAsync(async db =>
        {
            await SyncArchiveWriter.WriteAsync(db, file, new SyncWriteOptions("d", "Mac", "1.0.0", IncludePhotos: true, WrittenAtMs: 1));
            return 0;
        });
        using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
        {
            zip.Entries.Should().NotContain(e => e.FullName.Contains("draft") || e.FullName.Contains("timer"));
            using var records = new StreamReader(zip.GetEntry("data/completion_value.jsonl")?.Open() ?? Stream.Null);
            (await records.ReadToEndAsync()).Should().NotContain(work.ToString("D").ToUpperInvariant());
        }

        var export = await ExportServices.Create(_db.Fx).BuildAsync(new ExportRequest(ExportSubject.SingleHabit, run.Id, null, RecordingDb.Today, new ExportLayout()));
        export.Habits.Should().ContainSingle().Which.Completions.Should().BeEmpty();
    }
}
