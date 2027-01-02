using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Services.Queries;
using Recordum.Data.Tests.Fixtures;
using Recordum.Plugins.Contracts.Export;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Integration;

/// <summary>Che cosa finisce davvero in un export: tutto quello che l'utente ha scritto, nel giorno e all'ora in cui
/// l'ha vissuto (UTC+2 qui), dentro il periodo scelto e niente fuori.</summary>
public sealed class ExportContentTests
{
    private static readonly Guid Kg = Guid.Parse("00000001-0000-0000-0000-000000000003");
    private static readonly Guid Hours = Guid.Parse("00000001-0000-0000-0000-000000000009");
    private static readonly TimeZoneInfo Plus2 = TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 22);

    private static DbFixture NewDb() => new(new FakeClock(Now, Plus2));

    /// <summary>Aggiunge righe come se fosse quel momento: CreatedAt lo scrive l'interceptor dall'orologio.</summary>
    private static async Task AddAsync(DbFixture fx, DateTimeOffset at, params object[] rows)
    {
        var clock = (FakeClock)fx.Clock;
        clock.Set(at);
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.AddRange(rows);
            await db.SaveChangesAsync();
        }
        clock.Set(Now);
    }

    private static HabitNode Habit(string name, HabitType type, HabitNode? parent = null, int order = 0) => new()
    {
        Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = type, Name = name, ParentId = parent?.Id, SortOrder = order,
    };

    private static HabitNode Group(string name, HabitNode? parent = null, int order = 0) => new()
    {
        Id = Guid.NewGuid(), NodeType = NodeType.Group, Name = name, ParentId = parent?.Id, SortOrder = order,
    };

    private static Completion Record(HabitNode habit, DateTimeOffset at, params CompletionValue[] values) => new()
    {
        Id = Guid.NewGuid(), HabitNodeId = habit.Id, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds(), Values = [.. values],
    };

    private static Element Metric(HabitNode habit, string name, ElementKind kind, int order = 0, Guid? unit = null, bool decimals = false) => new()
    {
        Id = Guid.NewGuid(), HabitNodeId = habit.Id, Name = name, Kind = kind, SortOrder = order, UnitOfMeasureId = unit, HasDecimals = decimals,
    };

    private static DateTimeOffset At(int month, int day, int hour = 9, int minute = 0) => new(2026, month, day, hour, minute, 0, TimeSpan.Zero);

    private static async Task<ExportModel> ExportAsync(DbFixture fx, HabitNode? subject, DateOnly? from = null, DateOnly? to = null,
        ExportLayout? layout = null, bool realStreaks = false)
        => await ExportServices.Create(fx, realStreaks ? ExportServices.Aggregator(fx) : null).BuildAsync(new ExportRequest(
            subject is null ? ExportSubject.Library : subject.NodeType == NodeType.Group ? ExportSubject.Group : ExportSubject.SingleHabit,
            subject?.Id, from, to ?? Today, layout ?? new ExportLayout()));

    private static async Task<ExportHabitModel> ExportOneAsync(DbFixture fx, HabitNode habit, DateOnly? from = null, DateOnly? to = null,
        ExportLayout? layout = null, bool realStreaks = false)
        => (await ExportAsync(fx, habit, from, to, layout, realStreaks)).Habits.Should().ContainSingle().Subject;

    // ---- registrazioni ----

    [Fact]
    public async Task Every_field_of_every_set_is_exported_in_order()
    {
        // Prima usciva solo il primo valore: delle serie restavano le ripetizioni, i chili sparivano.
        await using var fx = NewDb();
        var bench = Habit("Panca", HabitType.Counter);
        var kg = Metric(bench, "Carico", ElementKind.Quantity, 1, Kg, decimals: true);
        var reps = Metric(bench, "Ripetizioni", ElementKind.Quantity);
        await AddAsync(fx, At(12, 1), bench, reps, kg,
            new HabitConfig { Id = Guid.NewGuid(), HabitNodeId = bench.Id, Repeatable = true, SeriesLabelsJson = "[\"Riscaldamento\",\"\"]" });
        var warmUp = Record(bench, At(12, 20),
            new CompletionValue { Id = Guid.NewGuid(), ElementId = kg.Id, ValueDecimal = 40m }, new CompletionValue { Id = Guid.NewGuid(), ElementId = reps.Id, ValueDecimal = 12 });
        warmUp.Label = "Riscaldamento";
        await AddAsync(fx, At(12, 20), warmUp, Record(bench, At(12, 20).AddMilliseconds(1),
            new CompletionValue { Id = Guid.NewGuid(), ElementId = kg.Id, ValueDecimal = 62.5m }, new CompletionValue { Id = Guid.NewGuid(), ElementId = reps.Id, ValueDecimal = 8 }));

        var rows = (await ExportOneAsync(fx, bench)).Completions;

        rows.SelectMany(r => r.Values).Select(v => (v.Series, v.SeriesName, v.Measure, v.Value, v.Unit)).Should().Equal(
            (0, "Riscaldamento", "Ripetizioni", 12m, null),
            (0, "Riscaldamento", "Carico", 40m, "kg"),
            (0, null, "Ripetizioni", 8m, null),
            (0, null, "Carico", 62.5m, "kg"));
    }

    [Fact]
    public async Task The_values_of_a_field_taken_away_are_exported_and_one_without_values_is_not()
    {
        await using var fx = NewDb();
        var run = Habit("Corsa", HabitType.Counter);
        var km = Metric(run, "Distanza", ElementKind.Quantity);
        var (beats, never) = (Metric(run, "Battiti", ElementKind.Quantity, 1), Metric(run, "Mai", ElementKind.Quantity, 2));
        (beats.RemovedAt, never.RemovedAt) = (At(12, 21).UtcDateTime, At(12, 21).UtcDateTime);
        await AddAsync(fx, At(12, 1), run, km, beats, never);
        await AddAsync(fx, At(12, 20), Record(run, At(12, 20),
            new CompletionValue { Id = Guid.NewGuid(), ElementId = beats.Id, ValueDecimal = 150 },
            new CompletionValue { Id = Guid.NewGuid(), ElementId = km.Id, ValueDecimal = 5 }));

        var model = await ExportOneAsync(fx, run);

        model.Completions.Single().Values.Select(v => (v.Measure, v.Value)).Should().Equal(("Distanza", 5m), ("Battiti", 150m));
        model.Measures.Select(m => (m.Name, m.Count)).Should().Equal(("Distanza", 1), ("Battiti", 1));
    }

    [Fact]
    public async Task A_text_value_is_exported()
    {
        await using var fx = NewDb();
        var meal = Habit("Pranzo", HabitType.Counter);
        var what = Metric(meal, "Che cosa", ElementKind.Text);
        await AddAsync(fx, At(12, 1), meal, what);
        var record = Record(meal, At(12, 20));
        record.Texts.Add(new Note { Id = Guid.NewGuid(), HabitNodeId = meal.Id, ElementId = what.Id, BodyMd = "riso" });
        await AddAsync(fx, At(12, 20), record);

        var value = (await ExportOneAsync(fx, meal)).Completions.Single().Values.Should().ContainSingle().Subject;

        value.Text.Should().Be("riso");
        value.Value.Should().BeNull();
    }

    [Fact]
    public async Task A_record_carries_the_day_and_the_time_the_user_lived()
    {
        // 22:30 UTC del 18 = le 00:30 del 19 per l'utente. Prima il documento diceva "2026-12-18".
        await using var fx = NewDb();
        var run = Habit("Corsa", HabitType.Action);
        await AddAsync(fx, At(12, 1), run);
        await AddAsync(fx, At(12, 18, 22, 30), Record(run, At(12, 18, 22, 30)));

        var row = (await ExportOneAsync(fx, run)).Completions.Should().ContainSingle().Subject;

        row.Day.Should().Be(new DateOnly(2026, 12, 19));
        row.CompletedAt.Offset.Should().Be(TimeSpan.FromHours(2));
        row.CompletedAt.TimeOfDay.Should().Be(new TimeSpan(0, 30, 0));
    }

    [Fact]
    public async Task A_record_belongs_to_the_day_its_own_day_start_gives_it()
    {
        // La giornata dell'abitudine comincia alle 4: l'una e mezza di notte è ancora il giorno prima.
        await using var fx = NewDb();
        var run = Habit("Corsa", HabitType.Action);
        run.ResetTime = new TimeOnly(4, 0);
        await AddAsync(fx, At(12, 1), run);
        await AddAsync(fx, At(12, 18, 23, 30), Record(run, At(12, 18, 23, 30)));

        var row = (await ExportOneAsync(fx, run)).Completions.Should().ContainSingle().Subject;

        row.Day.Should().Be(new DateOnly(2026, 12, 18));
        row.CompletedAt.TimeOfDay.Should().Be(new TimeSpan(1, 30, 0));
    }

    [Fact]
    public async Task What_the_user_wrote_on_a_record_is_exported()
    {
        await using var fx = NewDb();
        var pill = Habit("Pastiglia", HabitType.Action);
        await AddAsync(fx, At(12, 1), pill);
        var record = Record(pill, At(12, 20));
        record.Texts.Add(new Note { Id = Guid.NewGuid(), HabitNodeId = record.HabitNodeId, BodyMd = "a stomaco vuoto" });
        await AddAsync(fx, At(12, 20), record);

        (await ExportOneAsync(fx, pill)).Completions.Single().Note.Should().Be("a stomaco vuoto");
    }

    [Fact]
    public async Task A_timed_session_carries_start_end_and_duration()
    {
        await using var fx = NewDb();
        var study = Habit("Studio", HabitType.Counter);
        await AddAsync(fx, At(12, 1), study);
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.AddSession(study.Id, At(12, 20, 14, 45), At(12, 20, 15, 30));
            await db.SaveChangesAsync();
        }

        var row = (await ExportOneAsync(fx, study)).Completions.Should().ContainSingle().Subject;

        row.StartedAt!.Value.TimeOfDay.Should().Be(new TimeSpan(16, 45, 0));
        row.EndedAt!.Value.TimeOfDay.Should().Be(new TimeSpan(17, 30, 0));
        row.DurationSeconds.Should().Be(2700);
    }

    [Fact]
    public async Task Records_read_from_the_first_to_the_last()
    {
        await using var fx = NewDb();
        var run = Habit("Corsa", HabitType.Action);
        await AddAsync(fx, At(12, 1), run);
        await AddAsync(fx, At(12, 20), Record(run, At(12, 20)), Record(run, At(12, 18)), Record(run, At(12, 19)));

        (await ExportOneAsync(fx, run)).Completions.Select(c => c.Day.Day).Should().Equal(18, 19, 20);
    }

    [Fact]
    public async Task A_field_carries_its_figures_in_the_unit_of_its_values()
    {
        await using var fx = NewDb();
        var sleep = Habit("Sonno", HabitType.Counter);
        var hours = Metric(sleep, "Ore dormite", ElementKind.Time, 0, Hours);
        await AddAsync(fx, At(12, 1), sleep, hours);
        await AddAsync(fx, At(12, 20),
            Record(sleep, At(12, 19), new CompletionValue { Id = Guid.NewGuid(), ElementId = hours.Id, ValueSeconds = 6 * 3600 }),
            Record(sleep, At(12, 20), new CompletionValue { Id = Guid.NewGuid(), ElementId = hours.Id, ValueSeconds = 9 * 3600 }));

        var habit = await ExportOneAsync(fx, sleep);

        var m = habit.Measures.Should().ContainSingle().Subject;
        (m.Name, m.Unit, m.Count, m.Total, m.Average, m.Minimum, m.Maximum).Should().Be(("Ore dormite", "hours", 2, 15m, 7.5m, 6m, 9m));
        habit.Completions[0].Values.Single().Seconds.Should().Be(6 * 3600);
    }

    // ---- note e voci ----

    [Fact]
    public async Task Notes_outside_the_range_stay_out()
    {
        // Prima il periodo valeva solo per le registrazioni: «ultimi 30 giorni» portava tutte le note di sempre.
        await using var fx = NewDb();
        var run = Habit("Corsa", HabitType.Action);
        await AddAsync(fx, At(1, 1), run);
        await AddAsync(fx, At(12, 20),
            new Note { Id = Guid.NewGuid(), HabitNodeId = run.Id, BodyMd = "vecchia", TargetDate = new DateOnly(2026, 3, 1) },
            new Note { Id = Guid.NewGuid(), HabitNodeId = run.Id, BodyMd = "nuova", TargetDate = new DateOnly(2026, 12, 10) });

        var habit = await ExportOneAsync(fx, run, from: new DateOnly(2026, 11, 23));

        habit.Notes.Should().ContainSingle().Which.BodyMd.Should().Be("nuova");
    }

    [Fact]
    public async Task A_note_carries_the_day_it_was_written_for_not_the_one_of_its_last_edit()
    {
        await using var fx = NewDb();
        var run = Habit("Corsa", HabitType.Action);
        var note = new Note { Id = Guid.NewGuid(), HabitNodeId = run.Id, BodyMd = "prima", TargetDate = new DateOnly(2026, 12, 3) };
        var free = new Note { Id = Guid.NewGuid(), HabitNodeId = run.Id, BodyMd = "senza giorno" };
        await AddAsync(fx, At(12, 4, 22, 30), run, note, free);
        ((FakeClock)fx.Clock).Set(At(12, 15));
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            (await db.Notes.FindAsync(note.Id))!.BodyMd = "corretta";
            await db.SaveChangesAsync();
        }
        ((FakeClock)fx.Clock).Set(Now);

        var rows = (await ExportOneAsync(fx, run)).Notes;

        rows.Select(n => (n.BodyMd, n.Day, n.IsEntry)).Should().Equal(
            ("corretta", new DateOnly(2026, 12, 3), false),
            ("senza giorno", new DateOnly(2026, 12, 5), false));   // creata alle 00:30 del 5, ora dell'utente
    }

    [Fact]
    public async Task A_diary_entry_carries_its_time_and_its_tags()
    {
        await using var fx = NewDb();
        var diary = Habit("Diario", HabitType.Journal);
        await AddAsync(fx, At(12, 1), diary);
        var clock = (FakeClock)fx.Clock;
        var service = new DiaryService(fx.Factory, clock, NullLogger<DiaryService>.Instance, new RecordingEventBus(), fx.ResetTimes);
        clock.Set(At(12, 20, 20, 15));
        await service.SaveEntryAsync(diary.Id, new DateOnly(2026, 12, 20), new DiaryEntryDraft("Oggi #lago con Anna", ["amici", "lago"], []));
        await service.SaveEntryAsync(diary.Id, new DateOnly(2026, 12, 18), new DiaryEntryDraft("aggiunta dopo", [], []));
        clock.Set(Now);

        var rows = (await ExportOneAsync(fx, diary)).Notes;

        rows.Should().HaveCount(2).And.OnlyContain(n => n.IsEntry);
        rows[0].BodyMd.Should().Be("aggiunta dopo");
        rows[0].Day.Should().Be(new DateOnly(2026, 12, 18));
        rows[0].At.Should().BeNull("l'ora di una voce aggiunta dopo è un segnaposto");
        rows[1].At!.Value.TimeOfDay.Should().Be(new TimeSpan(22, 15, 0));
        rows[1].Tags.Should().Equal("amici", "lago");
    }

    [Fact]
    public async Task Photos_are_not_read_when_they_were_not_asked_for()
    {
        await using var fx = NewDb();
        var diary = Habit("Diario", HabitType.Journal);
        var note = new Note { Id = Guid.NewGuid(), HabitNodeId = diary.Id, BodyMd = "lago" };
        await AddAsync(fx, At(12, 1), diary, note);
        await new AttachmentService(fx.Factory, fx.Clock, fx.PluginContext).AddAsync(note.Id,
            new ImportedPhoto(Guid.NewGuid(), "lago.jpg", "image/jpeg", [1, 2, 3], [1]), default);

        fx.Sql.Clear();
        var without = await ExportOneAsync(fx, diary, layout: new ExportLayout(Photos: false));

        var photo = without.Notes.Single().Attachments.Should().ContainSingle().Subject;
        photo.Filename.Should().Be("lago.jpg");
        photo.Content.Should().BeNull();
        fx.Sql.Should().NotContain(s => s.StartsWith("SELECT \"a\".\"content\"", StringComparison.Ordinal));
        (await ExportOneAsync(fx, diary)).Notes.Single().Attachments.Single().Content.Should().Equal(1, 2, 3);
        fx.Sql.Should().Contain(s => s.StartsWith("SELECT \"a\".\"content\"", StringComparison.Ordinal));
    }

    // ---- cifre ----

    [Fact]
    public async Task The_streak_is_not_cut_by_the_range()
    {
        // Dieci giorni di fila, export degli ultimi tre: prima la serie attuale diventava 3.
        await using var fx = NewDb();
        var run = Habit("Corsa", HabitType.Action);
        await AddAsync(fx, At(12, 13), run, new HabitConfig { Id = Guid.NewGuid(), HabitNodeId = run.Id, ScheduleType = ScheduleType.Daily });
        await AddAsync(fx, At(12, 22), [.. Enumerable.Range(13, 10).Select(d => Record(run, At(12, d)))]);

        var habit = await ExportOneAsync(fx, run, from: new DateOnly(2026, 12, 20), realStreaks: true);

        habit.Summary.CurrentStreak.Should().Be(10);
        habit.Summary.LongestStreak.Should().Be(10);
        habit.Summary.TotalCompletions.Should().Be(3);
    }

    [Fact]
    public async Task Expected_and_done_days_are_counted_inside_the_range_and_since_the_habit_began()
    {
        await using var fx = NewDb();
        var gym = Habit("Palestra", HabitType.Action);
        await AddAsync(fx, At(12, 14), gym, new HabitConfig
        {
            Id = Guid.NewGuid(), HabitNodeId = gym.Id, ScheduleType = ScheduleType.SpecificDays, ScheduleDaysJson = "[\"Mon\",\"Wed\",\"Fri\"]",
        });
        await AddAsync(fx, At(12, 20), Record(gym, At(12, 14)), Record(gym, At(12, 18)), Record(gym, At(12, 18, 17)), Record(gym, At(12, 20)));

        var s = (await ExportOneAsync(fx, gym, from: new DateOnly(2026, 12, 1), to: new DateOnly(2026, 12, 20))).Summary;

        // Dal 14 (lunedì) al 20: previsti 14, 16, 18; fatti 14, 18 e in più domenica 20.
        (s.DaysExpected, s.ExpectedDaysDone, s.DaysDone, s.TotalCompletions).Should().Be((3, 2, 3, 4));
    }

    [Fact]
    public async Task A_habit_without_a_schedule_has_no_expected_days()
    {
        await using var fx = NewDb();
        var walk = Habit("Passeggiata", HabitType.Action);
        await AddAsync(fx, At(12, 1), walk, new HabitConfig { Id = Guid.NewGuid(), HabitNodeId = walk.Id, ScheduleType = ScheduleType.Free });
        await AddAsync(fx, At(12, 20), Record(walk, At(12, 20)));

        var s = (await ExportOneAsync(fx, walk)).Summary;

        s.DaysExpected.Should().BeNull();
        s.DaysDone.Should().Be(1);
    }

    [Fact]
    public async Task The_goal_is_measured_over_its_own_period()
    {
        // Un obiettivo di 7 giorni in un export di un anno: conta gli ultimi 7, non l'anno.
        await using var fx = NewDb();
        var read = Habit("Lettura", HabitType.Counter);
        var pages = Metric(read, "Pagine", ElementKind.Quantity);
        await AddAsync(fx, At(1, 1), read, pages, new Goal
        {
            Id = Guid.NewGuid(), HabitNodeId = read.Id, Name = "Settimana di lettura", ElementId = pages.Id,
            TargetValue = 100, PeriodType = GoalPeriodType.Rolling, RollingDays = 7,
        });
        await AddAsync(fx, At(12, 20),
            Record(read, At(6, 1), new CompletionValue { Id = Guid.NewGuid(), ElementId = pages.Id, ValueDecimal = 500 }),
            Record(read, At(12, 20), new CompletionValue { Id = Guid.NewGuid(), ElementId = pages.Id, ValueDecimal = 40 }));

        var s = (await ExportOneAsync(fx, read)).Summary;

        (s.GoalName, s.GoalActual, s.GoalTarget).Should().Be(("Settimana di lettura", 40m, 100m));
    }

    [Fact]
    public async Task Abstinence_days_free_are_counted_inside_the_range()
    {
        await using var fx = NewDb();
        var smoke = Habit("Niente fumo", HabitType.Resistance);
        await AddAsync(fx, At(12, 1), smoke,
            new AbstinencePeriod { Id = Guid.NewGuid(), HabitNodeId = smoke.Id, StartedAtMs = At(12, 1).ToUnixTimeMilliseconds(), EndedAtMs = At(12, 15, 20).ToUnixTimeMilliseconds() },
            new AbstinencePeriod { Id = Guid.NewGuid(), HabitNodeId = smoke.Id, StartedAtMs = At(12, 16).ToUnixTimeMilliseconds() });

        var habit = await ExportOneAsync(fx, smoke, from: new DateOnly(2026, 12, 10));

        // Liberi: 10–14 (il 15 è la ricaduta) e 16–22.
        habit.Summary.DaysDone.Should().Be(12);
        habit.Periods.Select(p => p.IsOpen).Should().Equal(false, true);
        habit.Periods[0].StartedAt.Offset.Should().Be(TimeSpan.FromHours(2));
    }

    [Fact]
    public async Task Without_notes_no_text_of_the_user_leaves()
    {
        // Chi toglie le note prima di dare il file al medico non deve trovarle accanto alle registrazioni.
        await using var fx = NewDb();
        var run = Habit("Corsa", HabitType.Action);
        var record = Record(run, At(12, 20));
        record.Texts.Add(new Note { Id = Guid.NewGuid(), HabitNodeId = record.HabitNodeId, BodyMd = "litigato con Anna" });
        await AddAsync(fx, At(12, 1), run);
        await AddAsync(fx, At(12, 20), record);

        (await ExportOneAsync(fx, run)).Completions.Single().Note.Should().Be("litigato con Anna");
        (await ExportOneAsync(fx, run, layout: new ExportLayout(Notes: false))).Completions.Single().Note.Should().BeNull();
    }

    // ---- mappa dei giorni ----

    [Fact]
    public async Task The_map_shows_only_the_days_of_the_range()
    {
        // Un export di 30 giorni dato al medico non deve portarsi dietro la mappa di tutto l'anno.
        await using var fx = NewDb();
        var run = Habit("Corsa", HabitType.Action);
        await AddAsync(fx, At(1, 1), run);
        await AddAsync(fx, At(12, 20), Record(run, At(6, 1)), Record(run, At(12, 20)));

        var map = (await ExportOneAsync(fx, run, from: new DateOnly(2026, 11, 23))).Heatmap!;

        map.FirstMonday.Should().Be(new DateOnly(2026, 11, 23));
        map.Weeks.Should().Be(5);
        map.Cells.Should().Equal(new ExportHeatmapCell(3, 6, 4));   // domenica 20 dicembre
        (await ExportOneAsync(fx, run)).Heatmap!.Weeks.Should().Be(52, "dal primo gennaio a oggi");
    }

    [Fact]
    public async Task A_state_at_zero_is_a_record_on_the_map()
    {
        // «Nessun dolore» = 0 sulla scala: prima il giorno restava vuoto, come se nessuno avesse segnato niente.
        await using var fx = NewDb();
        var pain = Habit("Dolore", HabitType.State);
        var scale = Recordum.Data.SeedData.ScaleTemplateSeed.All.Single(s => s.Code == "nrs-pain");
        var level = Metric(pain, "Livello", ElementKind.Rating);
        level.ScaleTemplateId = scale.Id;
        await AddAsync(fx, At(12, 14), pain, level);
        await AddAsync(fx, At(12, 20),
            Record(pain, At(12, 14), new CompletionValue { Id = Guid.NewGuid(), ElementId = level.Id, ValueDecimal = 0 }),
            Record(pain, At(12, 15, 8), new CompletionValue { Id = Guid.NewGuid(), ElementId = level.Id, ValueDecimal = 10 }),
            Record(pain, At(12, 15, 18), new CompletionValue { Id = Guid.NewGuid(), ElementId = level.Id, ValueDecimal = 5 }));

        // Il 15 vale la sua ultima lettura (5 su 10), non la somma.
        (await ExportOneAsync(fx, pain)).Heatmap!.Cells.Should().Equal(new ExportHeatmapCell(0, 0, 1), new ExportHeatmapCell(0, 1, 2));
    }

    // ---- che cosa si esporta ----

    [Fact]
    public async Task A_group_exports_its_habits_in_the_order_of_the_home()
    {
        await using var fx = NewDb();
        var health = Group("Salute");
        var symptoms = Group("Sintomi", health, 1);
        var pill = Habit("Pastiglia", HabitType.Action, health, 0);
        var pain = Habit("Dolore", HabitType.State, symptoms, 1);
        var fever = Habit("Febbre", HabitType.Counter, symptoms, 0);
        var old = Habit("Vecchia", HabitType.Action, health, 2);
        old.IsArchived = true;
        await AddAsync(fx, At(12, 1), health, symptoms, pill, pain, fever, old, Habit("Altro", HabitType.Action));

        var model = await ExportAsync(fx, health);

        model.Subject.Should().Be(ExportSubject.Group);
        model.Title.Should().Be("Salute");
        model.Habits.Select(h => h.Name).Should().Equal("Pastiglia", "Febbre", "Dolore");
        model.Habits[2].Groups.Should().Equal("Salute", "Sintomi");
    }

    [Fact]
    public async Task Everything_means_archived_habits_too_and_nothing_from_the_trash()
    {
        await using var fx = NewDb();
        var health = Group("Salute", order: 1);
        var pill = Habit("Pastiglia", HabitType.Action, health);
        var walk = Habit("Passeggiata", HabitType.Action, order: 0);
        var old = Habit("Vecchia", HabitType.Action, order: 2);
        old.IsArchived = true;
        var gone = Habit("Buttata", HabitType.Action, order: 3);
        gone.DeletedAt = Now.UtcDateTime;
        await AddAsync(fx, At(12, 1), health, pill, walk, old, gone);

        var model = await ExportAsync(fx, null);

        model.Habits.Select(h => (h.Name, h.Archived)).Should().Equal(("Passeggiata", false), ("Pastiglia", false), ("Vecchia", true));
    }

    [Fact]
    public async Task Without_a_start_the_export_begins_with_the_first_thing_ever_recorded()
    {
        await using var fx = NewDb();
        var run = Habit("Corsa", HabitType.Action);
        var walk = Habit("Passeggiata", HabitType.Action);
        await AddAsync(fx, At(12, 1), run, walk);
        await AddAsync(fx, At(12, 2), Record(run, At(11, 20)));   // aggiunta a mano a un giorno prima della nascita

        var model = await ExportAsync(fx, null);

        model.From.Should().Be(new DateOnly(2026, 11, 20));
        model.To.Should().Be(Today);
        model.Habits.Single(h => h.Name == "Passeggiata").From.Should().Be(new DateOnly(2026, 12, 1));
    }

    [Fact]
    public async Task An_empty_library_exports_an_empty_model_that_ends_today()
    {
        await using var fx = NewDb();
        var model = await ExportAsync(fx, null);
        model.Habits.Should().BeEmpty();
        model.From.Should().Be(Today);
    }

    [Fact]
    public async Task The_generation_time_is_the_users()
    {
        await using var fx = NewDb();
        var model = await ExportAsync(fx, null);
        model.GeneratedAt.Should().Be(Now);
        model.GeneratedAt.Offset.Should().Be(TimeSpan.FromHours(2));
    }
}
