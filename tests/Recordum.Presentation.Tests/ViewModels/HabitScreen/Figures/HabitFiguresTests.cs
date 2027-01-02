using System.Globalization;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.Figures;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Figures;

/// <summary>I quattro numeri della testa (spec §6.2). Orologio al 28/10/2026 alle 10:00 UTC, reset alle 05:00,
/// cultura it-IT.</summary>
public sealed class HabitFiguresTests : IDisposable
{
    private static readonly DayBoundary Boundary = new(TimeZoneInfo.Utc, new TimeOnly(5, 0));
    private static readonly DateOnly Today = new(2026, 10, 28);
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture, _uiCulture = CultureInfo.CurrentUICulture;

    private readonly FakeCompletionService _completions = new();
    private readonly FakeStreakAggregator _streaks = new();
    private readonly FakeAbstinenceService _abstinence = new();
    private readonly FakeMetricDefinitionService _metrics = new();
    private readonly FakeReferenceData _refData = new();
    private readonly FakeGoalService _goals = new();
    private readonly FakeHourlyDistributionQueryService _hourly = new();
    private readonly FakeHabitSeriesQueryService _series = new();
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 10, 28, 10, 0, 0, TimeSpan.Zero));
    private readonly Guid _id = Guid.NewGuid();

    public HabitFiguresTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("it-IT");
        _goals.Records = _completions;
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
    }

    private HabitFiguresViewModel Vm() => new(_completions, _streaks, _abstinence, _metrics, _refData, _goals, _hourly, _series, _clock);

    private HabitNode Node(HabitType type, DateTime? created = null) => new()
    {
        Id = _id, NodeType = NodeType.Habit, HabitType = type, Name = "h",
        CreatedAt = created ?? new DateTime(2025, 1, 1, 12, 0, 0, DateTimeKind.Utc),
    };

    private static HabitConfig Daily() => new() { ScheduleType = ScheduleType.Daily };
    private static HabitConfig Workout() => new() { ScheduleType = ScheduleType.Daily, Repeatable = true };

    /// <summary>Le serie di un giorno, come le conta il servizio: ogni riga di una registrazione è una serie.</summary>
    private void Sets(params (DateOnly Day, int Count)[] days)
    {
        foreach (var (day, count) in days) _series.Add(_id, SeriesWhat.Times, day, [.. Enumerable.Repeat(1m, count)]);
    }

    private void Heat(params (DateOnly Day, int Count)[] cells)
        => _completions.HeatmapByHabit[_id] = cells.Select(c => new HeatmapCell(c.Day, c.Count)).ToList();

    private static IEnumerable<(DateOnly, int)> Days(DateOnly from, DateOnly to, int count = 1)
    {
        for (var d = from; d <= to; d = d.AddDays(1)) yield return (d, count);
    }

    private static string[] Values(HabitFiguresViewModel vm) => vm.Items.Select(f => f.Value).ToArray();

    [Fact]
    public async Task A_superseded_load_does_not_overwrite_the_newer_figures()
    {
        // Review dell'onda 2a: un ricaricamento partito per l'abitudine di prima e finito dopo mostrava i suoi numeri.
        Heat(Days(Today.AddDays(-2), Today).ToArray());
        var vm = Vm();
        var gate = new TaskCompletionSource();
        _completions.ListGate = gate.Task;
        var older = vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Session, Boundary);
        _completions.ListGate = null;
        await vm.LoadAsync(Node(HabitType.Action), Daily(), HabitCase.Action, Boundary);
        var newer = Values(vm);
        gate.SetResult();
        await older;

        Values(vm).Should().Equal(newer);
        vm.Items.Select(f => f.Caption).Should().Contain("30 giorni", "restano i numeri dell'azione");
    }

    [Fact]
    public async Task Action_figures()
    {
        // 19 dei 30 giorni fatti → 63%; 148 giorni in tutto; serie attuale 4, migliore 12.
        var done = Days(Today.AddDays(-18), Today).ToList();
        done.AddRange(Days(new DateOnly(2025, 3, 1), new DateOnly(2025, 3, 1).AddDays(128)));
        Heat(done.ToArray());
        _streaks.Runs.Add(new StreakRun(Today.AddDays(-3), Today, 4, IsCurrent: true));
        _streaks.Runs.Add(new StreakRun(new DateOnly(2025, 3, 1), new DateOnly(2025, 3, 12), 12));

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Action), Daily(), HabitCase.Action, Boundary);

        Values(vm).Should().Equal("4", "12", "63%", "148");
        vm.Items.Select(f => f.Caption).Should().Equal("giorni di fila", "record, giorni", "30 giorni", "in tutto");
    }

    [Fact]
    public async Task Total_counts_records_before_creation()
    {
        // UX2A-1: creata il 3/1/2026, ma registrata dal 28/12/2025: l'inizio e' il piu' vecchio dei due.
        Heat(Days(new DateOnly(2025, 12, 28), new DateOnly(2025, 12, 30)).ToArray());
        var node = Node(HabitType.Action, new DateTime(2026, 1, 3, 12, 0, 0, DateTimeKind.Utc));

        var vm = Vm();
        await vm.LoadAsync(node, Daily(), HabitCase.Action, Boundary, new DateOnly(2025, 12, 28));

        vm.Items[3].Value.Should().Be("3");
    }

    [Fact]
    public async Task Pct30_window_starts_at_the_first_record()
    {
        // Creata 2 giorni fa, ma la prima registrazione e' di 10 giorni fa: la finestra e' di 11 giorni, 6 fatti = 55%.
        Heat(Days(Today.AddDays(-10), Today.AddDays(-6)).Append((Today, 1)).ToArray());
        var node = Node(HabitType.Action, new DateTime(2026, 10, 26, 12, 0, 0, DateTimeKind.Utc));

        var vm = Vm();
        await vm.LoadAsync(node, Daily(), HabitCase.Action, Boundary, Today.AddDays(-10));

        vm.Items[2].Value.Should().Be("55%");
    }

    [Fact]
    public async Task Three_times_a_week_kept_is_a_hundred_percent()
    {
        // «3 volte a settimana» rispettato per un mese: prima la testa diceva 43%, come se chiedesse tutti i giorni.
        Heat(Days(Today.AddDays(-35), Today).Where(d => d.Item1.DayOfWeek is DayOfWeek.Tuesday or DayOfWeek.Thursday or DayOfWeek.Saturday).ToArray());

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Action), new HabitConfig { ScheduleType = ScheduleType.WeeklyX, ScheduleWeeklyTarget = 3 }, HabitCase.Action, Boundary);

        vm.Items[2].Value.Should().Be("100%");
    }

    [Fact]
    public async Task A_day_still_open_does_not_lower_the_percentage()
    {
        // Ventinove giorni su ventinove, oggi non ancora: la mattina la testa non deve dire 97%.
        Heat(Days(Today.AddDays(-29), Today.AddDays(-1)).ToArray());

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Action), Daily(), HabitCase.Action, Boundary);

        vm.Items[2].Value.Should().Be("100%");
    }

    [Fact]
    public async Task Action_pct_counts_only_scheduled_days()
    {
        Heat(Days(Today.AddDays(-29), Today).Where(d => d.Item1.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Wednesday or DayOfWeek.Friday).ToArray());
        var mwf = new HabitConfig { ScheduleType = ScheduleType.SpecificDays, ScheduleDaysJson = "[\"Mon\",\"Wed\",\"Fri\"]" };

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Action), mwf, HabitCase.Action, Boundary);
        vm.Items[2].Value.Should().Be("100%");

        await vm.LoadAsync(Node(HabitType.Action), Daily(), HabitCase.Action, Boundary);
        vm.Items[2].Value.Should().NotBe("100%");
    }

    [Fact]
    public async Task CounterTap_figures()
    {
        // oggi 5; 30 giorni da 6 + oggi 5 = (29*6+5)/30 = 5,97 → "6"; somma in tutto 1.932.
        var cells = Days(Today.AddDays(-29), Today.AddDays(-1), 6).ToList();
        cells.Add((Today, 5));
        cells.Add((new DateOnly(2025, 6, 1), 1932 - 29 * 6 - 5));
        Heat(cells.ToArray());
        _streaks.Runs.Add(new StreakRun(Today.AddDays(-8), Today, 9, IsCurrent: true));
        _goals.Store[Guid.NewGuid()] = new Goal { HabitNodeId = _id, TargetValue = 6, PeriodType = GoalPeriodType.Rolling, RollingDays = 1 };

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.CounterTap, Boundary);

        Values(vm).Should().Equal("5", "6", "29", "1.932");
        vm.Items[2].Caption.Should().Be("giorni a obiettivo");
        vm.DailyTarget.Should().Be(6);
    }

    /// <summary>«9 giorni a obiettivo» con sei bicchieri su otto: contava i giorni con almeno un tocco. Sono quelli in cui
    /// l'obiettivo è stato raggiunto; oggi, finché non c'è arrivato, non interrompe, e i giorni liberi si saltano.</summary>
    [Fact]
    public async Task Days_on_goal_are_the_days_that_reached_it()
    {
        // Oggi mercoledì 28: 26, 27 e 28 da otto in su, il 25 (domenica) sei.
        Heat((Today.AddDays(-5), 9), (Today.AddDays(-3), 6), (Today.AddDays(-2), 8), (Today.AddDays(-1), 10), (Today, 3));
        _streaks.Runs.Add(new StreakRun(Today.AddDays(-3), Today, 4, IsCurrent: true));
        var goal = _goals.Store[Guid.NewGuid()] = new Goal { HabitNodeId = _id, TargetValue = 8, PeriodType = GoalPeriodType.Rolling, RollingDays = 1 };
        async Task<(string, string)> RunAsync(HabitConfig config)
        {
            var vm = Vm();
            await vm.LoadAsync(Node(HabitType.Counter), config, HabitCase.CounterTap, Boundary);
            return (vm.Items[2].Value, vm.Items[2].Caption);
        }

        (await RunAsync(Daily())).Should().Be(("2", "giorni a obiettivo"));
        (await RunAsync(new HabitConfig { ScheduleType = ScheduleType.SpecificDays, ScheduleDaysJson = """["Mon","Tue","Wed","Fri"]""" }))
            .Should().Be(("3", "giorni a obiettivo"), "sabato e domenica non erano previsti: prima viene venerdì, con nove");
        goal.TargetValue = 10;
        (await RunAsync(Daily())).Should().Be(("1", "giorno a obiettivo"));

        // Senza un obiettivo del giorno non c'è niente «a obiettivo»: sono i giorni di fila.
        goal.RollingDays = 7;
        (await RunAsync(Daily())).Should().Be(("4", "giorni di fila"));
        _goals.Store.Clear();
        (await RunAsync(Daily())).Should().Be(("4", "giorni di fila"));
        (await RunAsync(new HabitConfig { ScheduleType = ScheduleType.WeeklyX, ScheduleWeeklyTarget = 3, StreakMode = StreakMode.Weekly }))
            .Should().Be(("4", "settimane di fila"));
    }

    /// <summary>Il primo giorno di chiunque: «1 giorni di fila».</summary>
    [Theory]
    [InlineData(StreakMode.Daily, 1, "giorno di fila")]
    [InlineData(StreakMode.Weekly, 1, "settimana di fila")]
    [InlineData(StreakMode.Daily, 0, "giorni di fila")]
    [InlineData(StreakMode.Daily, 2, "giorni di fila")]
    public async Task One_day_in_a_row_is_one_day(StreakMode mode, int length, string caption)
    {
        if (length > 0) _streaks.Runs.Add(new StreakRun(Today.AddDays(1 - length), Today, length, IsCurrent: true));
        var config = new HabitConfig { ScheduleType = ScheduleType.Daily, StreakMode = mode };
        foreach (var (type, @case, at) in new[] { (HabitType.Action, HabitCase.Action, 0), (HabitType.Counter, HabitCase.Measured, 1), (HabitType.Counter, HabitCase.Session, 1), (HabitType.Journal, HabitCase.Journal, 1), (HabitType.Counter, HabitCase.CounterTap, 2) })
        {
            var vm = Vm();
            await vm.LoadAsync(Node(type), config, @case, Boundary);
            (vm.Items[at].Value, vm.Items[at].Caption).Should().Be((length.ToString(CultureInfo.CurrentCulture), caption), "{0}", @case);
        }
    }

    [Fact]
    public async Task Without_a_daily_goal_there_is_no_target()
    {
        _goals.Store[Guid.NewGuid()] = new Goal { HabitNodeId = _id, TargetValue = 50, PeriodType = GoalPeriodType.Rolling, RollingDays = 7 };

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.CounterTap, Boundary);

        vm.DailyTarget.Should().BeNull();
    }

    private Guid ScaleMetric(params string[] names)
    {
        if (names.Length == 0) names = ["male", "così così", "ok", "bene", "molto bene"];
        var scale = _refData.Scales[0];
        scale.MinValue = 1; scale.MaxValue = names.Length; scale.Anchors = TestScales.Anchors(1, names);
        var m = new MetricDefinition
        {
            Id = Guid.NewGuid(), HabitNodeId = _id, Name = "umore", Type = MetricType.Integer,
            ScaleTemplateId = _refData.Scales[0].Id,
        };
        _metrics.Store[m.Id] = m;
        return m.Id;
    }

    [Fact]
    public async Task State_figures()
    {
        var metric = ScaleMetric();
        // 27 giorni segnati su 30, tutti a 4 ("bene") tranne oggi a 4 → media 4; oggi "bene".
        var rows = Days(Today.AddDays(-26), Today).Select(d => new DailyMagnitude(d.Item1, 4)).ToList();
        _completions.MagnitudeByHabit[_id] = rows;

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.State), Daily(), HabitCase.State, Boundary);

        vm.Items[0].Value.Should().Be("bene");
        vm.Items[1].Value.Should().Be("4");
        vm.Items[3].Value.Should().Be("27/30");
        vm.Items.Select(f => f.Caption).Should().Equal("oggi", "media 30 g", "andamento", "giorni segnati");
    }

    // GIO-23 review finale: uno Stato e' una lettura, non una quantita': "oggi" e la media leggono l'ultima del giorno.
    [Fact]
    public async Task State_today_and_mean_read_the_last_reading_of_the_day_not_the_sum()
    {
        var metric = ScaleMetric();
        var scale = _refData.Scales[0];
        scale.MinValue = 1; scale.MaxValue = 100; scale.Anchors = [];
        // Due letture oggi, 80 e poi 50: la somma del giorno e' 130, l'ultima lettura e' 50.
        _completions.DailySumByKey[(_id, metric)] = [new DailyValue(Today, 130)];
        _completions.MagnitudeByHabit[_id] = [new DailyMagnitude(Today, 50)];

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.State), Daily(), HabitCase.State, Boundary);

        vm.Items[0].Value.Should().Be("50");
        vm.Items[1].Value.Should().Be("50");
    }

    [Fact]
    public async Task State_today_figure_on_an_unnamed_step_reads_the_nearest_name_and_the_number()
    {
        var metric = ScaleMetric("male", "", "ok");
        _completions.MagnitudeByHabit[_id] = [new DailyMagnitude(Today, 2)];

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.State), Daily(), HabitCase.State, Boundary);

        vm.Items[0].Value.Should().Be("male · 2");
    }

    [Theory]
    [InlineData(2, 4, "↗")]
    [InlineData(4, 2, "↘")]
    [InlineData(3, 3, "→")]
    public async Task State_trend_arrows(int before, int lastWeek, string arrow)
    {
        var metric = ScaleMetric();
        var rows = Days(Today.AddDays(-29), Today.AddDays(-7)).Select(d => new DailyMagnitude(d.Item1, before))
            .Concat(Days(Today.AddDays(-6), Today).Select(d => new DailyMagnitude(d.Item1, lastWeek))).ToList();
        _completions.MagnitudeByHabit[_id] = rows;

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.State), Daily(), HabitCase.State, Boundary);

        vm.Items[2].Value.Should().Be(arrow);
    }

    [Fact]
    public async Task State_trend_without_one_side_is_a_dash()
    {
        var metric = ScaleMetric();
        _completions.MagnitudeByHabit[_id] = [new DailyMagnitude(Today, 3)];

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.State), Daily(), HabitCase.State, Boundary);

        vm.Items[2].Value.Should().Be("—");
        vm.Items[0].Value.Should().Be("ok");
    }

    /// <summary>Il primo giorno di un diario era «1 voci», quello di una corsa «1 volte oggi»: una cosa sola si dice al singolare.</summary>
    [Theory]
    [InlineData("it-IT", "voce della settimana, voce", "serie oggi, serie in tutto, giorno a settimana, seduta", "volta oggi, volta in tutto", "ricaduta in 90 g")]
    [InlineData("en-US", "entry this week, entry", "set today, set in total, day a week, session", "time today, time in total", "relapse in 90 days")]
    public async Task One_of_something_is_said_as_one(string culture, string diary, string sets, string times, string lapses)
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
        async Task<IReadOnlyList<HabitFigure>> Of(HabitType type, HabitCase @case, HabitConfig config, DateTime? created = null)
        {
            var vm = Vm();
            await vm.LoadAsync(Node(type, created), config, @case, Boundary);
            return vm.Items;
        }

        Heat((Today, 1));
        Sets((Today, 1));
        Metric("note", MetricType.Text);
        var week = Today.AddDays(-6).ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);   // una settimana sola: un giorno a settimana
        var ended = _clock.UtcNow.AddDays(-2);
        _abstinence.Periods[_id] = [new AbstinencePeriod { HabitNodeId = _id, StartedAtMs = Ms(ended.AddDays(-1)), EndedAtMs = Ms(ended) }];

        var journal = await Of(HabitType.Journal, HabitCase.Journal, Daily());
        string.Join(", ", journal[0].Caption, journal[2].Caption).Should().Be(diary);
        (await Of(HabitType.Counter, HabitCase.Series, Workout(), week)).Should().OnlyContain(f => f.Value == "1")
            .And.Subject.Select(f => f.Caption).Should().Equal(sets.Split(", "));
        var run = await Of(HabitType.Counter, HabitCase.Series, Daily());
        string.Join(", ", run[0].Caption, run[3].Caption).Should().Be(times);
        (await Of(HabitType.Resistance, HabitCase.Abstinence, Daily()))[2].Should().Be(new HabitFigure("1", lapses));
    }

    [Fact]
    public async Task Journal_has_three_figures()
    {
        // mercoledì 28: la settimana parte lunedì 26 → 3 voci in settimana (26, 27, 28), 10 in tutto.
        Heat(Days(Today.AddDays(-2), Today).Concat(Days(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 7))).ToArray());
        _streaks.Runs.Add(new StreakRun(Today.AddDays(-2), Today, 3, IsCurrent: true));

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Journal), Daily(), HabitCase.Journal, Boundary);

        Values(vm).Should().Equal("3", "3", "10");
        vm.Items.Select(f => f.Caption).Should().Equal("voci della settimana", "giorni di fila", "voci");
    }

    [Fact]
    public async Task Before_the_reset_today_is_yesterday()
    {
        _clock.Set(new DateTimeOffset(2026, 10, 28, 4, 30, 0, TimeSpan.Zero));
        Heat((Today.AddDays(-1), 7), (Today, 2));

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.CounterTap, Boundary);

        vm.Items[0].Value.Should().Be("7");
    }

    [Fact]
    public async Task New_habit_has_sane_figures()
    {
        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Action, new DateTime(2026, 10, 28, 8, 0, 0, DateTimeKind.Utc)), Daily(), HabitCase.Action, Boundary);
        Values(vm).Should().Equal(new[] { "0", "0", "—", "0" }, "il primo giorno è ancora aperto: non c'è niente da giudicare");

        Heat(Days(Today.AddDays(-4), Today).ToArray());
        await vm.LoadAsync(Node(HabitType.Action, new DateTime(2026, 10, 24, 8, 0, 0, DateTimeKind.Utc)), Daily(), HabitCase.Action, Boundary);
        vm.Items[2].Value.Should().Be("100%");

        await vm.LoadAsync(Node(HabitType.Counter, new DateTime(2026, 10, 24, 8, 0, 0, DateTimeKind.Utc)), Daily(), HabitCase.CounterTap, Boundary);
        vm.Items[1].Value.Should().Be("1");
        vm.Items.Should().OnlyContain(f => !f.Value.Contains("NaN") && !f.Value.Contains('∞') && !f.Value.StartsWith('-'));
    }

    [Fact]
    public async Task Usual_hour_is_the_peak_hour()
    {
        _hourly.Buckets[7] = 3;
        _hourly.Buckets[19] = 9;

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Action), Daily(), HabitCase.Action, Boundary);

        vm.UsualHour.Should().Be("19:00");
    }

    [Fact]
    public async Task One_record_is_not_a_usual_hour()
    {
        _hourly.Minutes = [21 * 60 + 50];
        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Action), Daily(), HabitCase.Action, Boundary);
        vm.UsualHour.Should().BeNull("una volta non è «di solito»");

        _hourly.Minutes = [.. Enumerable.Repeat(21 * 60 + 50, 5)];
        await vm.LoadAsync(Node(HabitType.Action), Daily(), HabitCase.Action, Boundary);
        vm.UsualHour.Should().Be("22:00", "le 21:50 sono verso le 22, non verso le 21");
    }

    [Fact]
    public async Task No_hourly_data_means_no_usual_hour()
    {
        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Action), Daily(), HabitCase.Action, Boundary);

        vm.UsualHour.Should().BeNull();
    }

    // ---- Task 3: misurato, serie, sessione, astinenza ----

    private MetricDefinition Metric(string name, MetricType type, int sort = 0)
    {
        var m = new MetricDefinition { Id = Guid.NewGuid(), HabitNodeId = _id, Name = name, Type = type, SortOrder = sort };
        _metrics.Store[m.Id] = m;
        return m;
    }

    private void Record(DateTimeOffset at, int? durationSeconds = null, params (MetricDefinition Metric, decimal Value)[] values)
    {
        var c = new Completion
        {
            Id = Guid.NewGuid(), HabitNodeId = _id, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds(),
            DurationSeconds = durationSeconds,
        };
        foreach (var (m, v) in values)
            c.Values.Add(new CompletionValue
            {
                MetricDefinitionId = m.Id,
                ValueInteger = m.Type == MetricType.Integer ? (long)v : null,
                ValueDecimal = m.Type == MetricType.Decimal ? v : null,
                ValueSeconds = m.Type == MetricType.Seconds ? (int)v : null,
            });
        _completions.Store[c.Id] = c;
    }

    [Fact]
    public async Task Measured_with_goal()
    {
        var pages = Metric("pagine", MetricType.Integer);
        Record(new DateTimeOffset(2026, 10, 27, 20, 0, 0, TimeSpan.Zero), null, (pages, 60));
        Record(new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero), null, (pages, 36));
        _completions.DailySumByKey[(_id, pages.Id)] = [new DailyValue(Today.AddDays(-1), 60), new DailyValue(Today, 36)];
        _goals.Store[Guid.NewGuid()] = new Goal
        {
            HabitNodeId = _id, TargetValue = 150, ElementId = pages.Id, PeriodType = GoalPeriodType.Rolling, RollingDays = 7,
        };

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Measured, Boundary);

        vm.Items[0].Value.Should().Be("96");
        vm.Items[0].Caption.Should().Be("ultimi 7 giorni");
        vm.Items[1].Value.Should().Be("64%");
        vm.Items[1].Caption.Should().Be("obiettivo");
        vm.Items[2].Caption.Should().Be("media al giorno");
        vm.Items[3].Value.Should().Be("96");
    }

    /// <summary>Un tempo con un obiettivo diceva «1,5» e basta: uno e mezzo che cosa? Le cifre accanto dicono «90 min».</summary>
    [Fact]
    public async Task Measured_time_with_a_goal_says_minutes_like_the_figures_next_to_it()
    {
        var hours = new UnitOfMeasure { Id = Guid.NewGuid(), Code = "hours", Name = "Hours", Symbol = "h", IsOfficial = true };
        _refData.Units.Add(hours);
        var time = Metric("tempo", MetricType.Seconds);
        time.UnitOfMeasureId = hours.Id;
        Record(new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero), null, (time, 5400));
        _completions.DailySumByKey[(_id, time.Id)] = [new DailyValue(Today, 5400)];
        _goals.Store[Guid.NewGuid()] = new Goal
        {
            HabitNodeId = _id, TargetValue = 3, ElementId = time.Id, PeriodType = GoalPeriodType.Rolling, RollingDays = 7,
        };

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Measured, Boundary);

        vm.Items[0].Value.Should().Be("90 min");
        vm.Items[1].Value.Should().Be("50%");
        vm.Items[3].Value.Should().Be("90 min");
    }

    [Fact]
    public async Task A_goal_since_always_counts_what_was_recorded_before_the_habit_was_made()
    {
        var pages = Metric("pagine", MetricType.Integer);
        Record(new DateTimeOffset(2024, 12, 20, 12, 0, 0, TimeSpan.Zero), null, (pages, 60));
        Record(new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero), null, (pages, 36));
        _completions.DailySumByKey[(_id, pages.Id)] = [new DailyValue(new DateOnly(2024, 12, 20), 60), new DailyValue(Today, 36)];
        _goals.Store[Guid.NewGuid()] = new Goal { HabitNodeId = _id, TargetValue = 192, ElementId = pages.Id, PeriodType = GoalPeriodType.Open };

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Measured, Boundary, start: new DateOnly(2024, 12, 20));

        vm.Items[0].Value.Should().Be("96", "«in tutto», accanto, dice 96");
        vm.Items[1].Value.Should().Be("50%");
        vm.Items[3].Value.Should().Be("96");
    }

    [Fact]
    public async Task Measured_without_goal()
    {
        var pages = Metric("pagine", MetricType.Integer);
        _completions.DailySumByKey[(_id, pages.Id)] = [new DailyValue(Today, 20)];
        _streaks.Runs.Add(new StreakRun(Today, Today, 1, IsCurrent: true));

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Measured, Boundary);

        vm.Items.Select(f => f.Caption).Should().Equal("oggi", "giorno di fila", "media al giorno", "in tutto");
        vm.Items.Select(f => f.Value).Should().Equal("20", "1", "0,7", "20");
    }

    [Fact]
    public async Task Measured_time_field_is_written_in_minutes()
    {
        var time = Metric("tempo", MetricType.Seconds);
        _completions.DailySumByKey[(_id, time.Id)] = [new DailyValue(Today, 1500)];

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Measured, Boundary);

        vm.Items[0].Value.Should().Be("25 min");
    }

    /// <summary>Quattro serie in una registrazione sola sono quattro serie: prima la testa diceva «1».</summary>
    [Fact]
    public async Task Sets_are_counted_even_when_they_are_in_one_record()
    {
        var reps = Metric("ripetizioni", MetricType.Integer, 0);
        Metric("kg", MetricType.Decimal, 1);
        Heat((Today, 1), (Today.AddDays(-2), 1), (new DateOnly(2026, 9, 1), 1));
        Sets((Today, 4), (Today.AddDays(-2), 3), (new DateOnly(2026, 9, 1), 2));
        _completions.DailySumByKey[(_id, reps.Id)] = [new DailyValue(Today, 40)];

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Workout(), HabitCase.Series, Boundary);

        vm.Items.Select(f => (f.Value, f.Caption)).Should().Equal(
            ("4", "serie oggi"), ("40", "ripetizioni oggi"),
            ("0,5", "giorni a settimana"),   // 2 giorni negli ultimi 28
            ("3", "sedute"));                // giorni con registrazioni
    }

    [Fact]
    public async Task Sets_without_a_quantity_say_how_many_in_all()
    {
        Metric("note", MetricType.Text);
        Sets((Today, 2), (Today.AddDays(-1), 3));

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Workout(), HabitCase.Series, Boundary);

        (vm.Items[1].Value, vm.Items[1].Caption).Should().Be(("5", "serie in tutto"));
    }

    /// <summary>Una corsa con distanza e durata non si fa a serie: si fa una volta, o due.</summary>
    [Fact]
    public async Task Two_measures_together_are_not_sets()
    {
        var km = Metric("Distanza", MetricType.Decimal, 0);
        Metric("Durata", MetricType.Seconds, 1);
        Sets((Today, 1), (Today.AddDays(-2), 2));
        _completions.DailySumByKey[(_id, km.Id)] = [new DailyValue(Today, 8.5m)];

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Series, Boundary);
        vm.Items.Select(f => (f.Value, f.Caption)).Should().Equal(("1", "volta oggi"), ("8,5", "Distanza oggi"), ("0,5", "giorni a settimana"), ("3", "volte in tutto"));

        _metrics.Store.Clear();
        Metric("note", MetricType.Text);
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Series, Boundary);
        (vm.Items[1].Value, vm.Items[1].Caption).Should().Be(("oggi", "Ultima volta"));
    }

    /// <summary>Con «conta le settimane» il motore dà settimane: «3 giorni di fila» sarebbe falso.</summary>
    [Theory]
    [InlineData(HabitType.Action, HabitCase.Action, 0)]
    [InlineData(HabitType.Journal, HabitCase.Journal, 1)]
    [InlineData(HabitType.Counter, HabitCase.Measured, 1)]
    [InlineData(HabitType.Counter, HabitCase.Session, 1)]
    public async Task A_streak_counted_in_weeks_says_weeks(HabitType type, HabitCase c, int at)
    {
        _streaks.Runs.Add(new StreakRun(Today.AddDays(-20), Today, 3, IsCurrent: true));
        var config = new HabitConfig { ScheduleType = ScheduleType.WeeklyX, ScheduleWeeklyTarget = 3, StreakMode = StreakMode.Weekly };
        var vm = Vm();
        await vm.LoadAsync(Node(type), config, c, Boundary);
        (vm.Items[at].Value, vm.Items[at].Caption).Should().Be(("3", "settimane di fila"));
        if (c == HabitCase.Action) vm.Items[1].Caption.Should().Be("record, settimane");

        config.StreakMode = StreakMode.Daily;
        await vm.LoadAsync(Node(type), config, c, Boundary);
        vm.Items[at].Caption.Should().Be("giorni di fila");
    }

    [Fact]
    public async Task Session_figures_in_minutes_and_hours()
    {
        var time = Metric("tempo", MetricType.Seconds);
        // oggi: 10 min dal timer + 2 min a mano; ieri 600 min a mano.
        Record(new DateTimeOffset(2026, 10, 28, 8, 0, 0, TimeSpan.Zero), 600);
        Record(new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero), null, (time, 120));
        Record(new DateTimeOffset(2026, 10, 27, 9, 0, 0, TimeSpan.Zero), null, (time, 36000));
        _streaks.Runs.Add(new StreakRun(Today.AddDays(-1), Today, 2, IsCurrent: true));

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Session, Boundary);

        vm.Items.Select(f => f.Value).Should().Equal("12 min", "2", "20 min", "10 h");
        vm.Items.Select(f => f.Caption).Should().Equal("oggi", "giorni di fila", "media 30 g", "in tutto");
    }

    private static long Ms(DateTimeOffset t) => t.ToUnixTimeMilliseconds();

    [Fact]
    public async Task Abstinence_figures()
    {
        var open = new DateTimeOffset(2026, 10, 16, 10, 0, 0, TimeSpan.Zero);
        _abstinence.Periods[_id] =
        [
            new AbstinencePeriod { HabitNodeId = _id, StartedAtMs = Ms(new(2026, 5, 1, 10, 0, 0, TimeSpan.Zero)), EndedAtMs = Ms(new(2026, 5, 11, 10, 0, 0, TimeSpan.Zero)) },
            new AbstinencePeriod { HabitNodeId = _id, StartedAtMs = Ms(new(2026, 9, 4, 10, 0, 0, TimeSpan.Zero)), EndedAtMs = Ms(new(2026, 10, 15, 10, 0, 0, TimeSpan.Zero)) },
            new AbstinencePeriod { HabitNodeId = _id, StartedAtMs = Ms(open) },
        ];
        _abstinence.States[_id] = new AbstinenceState(AbstinenceStatus.Abstaining, Ms(open), null);

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Resistance), Daily(), HabitCase.Abstinence, Boundary);

        vm.Items[0].Value.Should().StartWith("12");
        vm.Items[1].Value.Should().Be("41 g");
        vm.Items[2].Value.Should().Be("1");
        vm.Items[3].Value.Should().Be("63 g");
        vm.Items.Select(f => f.Caption).Should().Equal("adesso", "il più lungo", "ricaduta in 90 g", "giorni liberi in tutto");
        vm.UsualHour.Should().BeNull();
    }

    [Fact]
    public async Task Abstinence_not_started()
    {
        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Resistance), Daily(), HabitCase.Abstinence, Boundary);

        vm.Items[0].Value.Should().Be(Recordum.Presentation.Resources.Strings.Abstinence_NotStarted);
        vm.Items.Skip(1).Select(f => f.Value).Should().Equal("0 g", "0", "0 g");
    }

    [Fact]
    public async Task Abstinence_zero_duration_period_does_not_count_as_lapse()
    {
        var day1 = new DateTimeOffset(2026, 10, 20, 10, 0, 0, TimeSpan.Zero);
        var day3 = new DateTimeOffset(2026, 10, 22, 14, 0, 0, TimeSpan.Zero);
        _abstinence.Periods[_id] =
        [
            new AbstinencePeriod { HabitNodeId = _id, StartedAtMs = Ms(day1), EndedAtMs = null },
            new AbstinencePeriod { HabitNodeId = _id, StartedAtMs = Ms(day3), EndedAtMs = Ms(day3) },
        ];
        _abstinence.States[_id] = new AbstinenceState(AbstinenceStatus.Abstaining, Ms(day1), null);

        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Resistance), Daily(), HabitCase.Abstinence, Boundary);

        vm.Items[2].Value.Should().Be("0", "un periodo a durata zero non è una ricaduta");
        vm.Items[3].Value.Should().Be("8 g");
    }

    [Fact]
    public async Task Free_habit_shows_last_seen_and_this_week_instead_of_streak()
    {
        // Today = mercoledì 2026-10-28 → lunedì della settimana corrente = 2026-10-26.
        // Due registrazioni in settimana (26 e 28), una più vecchia (18).
        Heat((Today.AddDays(-10), 1), (Today.AddDays(-2), 1), (Today, 1));
        var free = new HabitConfig { ScheduleType = ScheduleType.Free };
        var vm = Vm();

        // Action Libera: Ultima volta + Questa settimana + in tutto (niente serie né Pct30).
        await vm.LoadAsync(Node(HabitType.Action), free, HabitCase.Action, Boundary);
        Values(vm).Should().Equal("oggi", "2", "3");
        vm.Items.Select(f => f.Caption).Should().Equal("Ultima volta", "Questa settimana", "in tutto");

        // CounterTap Libero con un Goal salvato: niente DailyTarget, Ultima volta al posto di GoalStreak.
        _goals.Store[Guid.NewGuid()] = new Goal { HabitNodeId = _id, TargetValue = 8, PeriodType = GoalPeriodType.Rolling, RollingDays = 1 };
        await vm.LoadAsync(Node(HabitType.Counter), free, HabitCase.CounterTap, Boundary);
        vm.DailyTarget.Should().BeNull();
        vm.Items[2].Caption.Should().Be("Ultima volta");
        vm.Items[2].Value.Should().Be("oggi");

        // Measured Libero con un Goal salvato: niente obiettivo, Ultima volta al posto della serie.
        var pages = Metric("pagine", MetricType.Integer);
        _completions.DailySumByKey[(_id, pages.Id)] = [new DailyValue(Today, 20)];
        await vm.LoadAsync(Node(HabitType.Counter), free, HabitCase.Measured, Boundary);
        vm.Items.Select(f => f.Caption).Should().Equal("oggi", "Ultima volta", "media al giorno", "in tutto");
        vm.Items[1].Value.Should().Be("oggi");

        // Journal Libero: Ultima volta al posto di Serie.
        await vm.LoadAsync(Node(HabitType.Journal), free, HabitCase.Journal, Boundary);
        vm.Items[1].Caption.Should().Be("Ultima volta");

        // Session Libero: Ultima volta al posto di Serie.
        Record(new DateTimeOffset(2026, 10, 27, 9, 0, 0, TimeSpan.Zero), 600);
        await vm.LoadAsync(Node(HabitType.Counter), free, HabitCase.Session, Boundary);
        vm.Items[1].Caption.Should().Be("Ultima volta");
        vm.Items[1].Value.Should().Be("ieri");
    }

    /// <summary>Dopo la prima mezz'ora di studio «0,5 h in tutto» accanto a «30 min oggi», e dopo due minuti «0 h»: sotto l'ora il
    /// totale parla in minuti come le altre cifre.</summary>
    [Fact]
    public async Task A_session_total_under_an_hour_is_in_minutes()
    {
        async Task<string> TotalOfAsync(int seconds)
        {
            _completions.Store.Clear();
            Record(new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero), seconds);
            var vm = Vm();
            await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Session, Boundary);
            return vm.Items[3].Value;
        }

        (await TotalOfAsync(3)).Should().Be("3 s");
        (await TotalOfAsync(1800)).Should().Be("30 min");
        (await TotalOfAsync(3599)).Should().Be("1 h", "59 minuti e 59 secondi non sono 60 minuti");
        (await TotalOfAsync(5400)).Should().Be("1,5 h");
    }

    [Fact]
    public async Task Session_under_one_minute_shows_seconds_and_zero_stays_minutes()
    {
        var vm = Vm();
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Session, Boundary);
        vm.Items[0].Value.Should().Be("0 min");

        Record(new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero), 9);
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Session, Boundary);
        vm.Items[0].Value.Should().Be("9 s");

        _completions.Store.Clear();
        Record(new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero), 90);
        await vm.LoadAsync(Node(HabitType.Counter), Daily(), HabitCase.Session, Boundary);
        vm.Items[0].Value.Should().Be("2 min");
    }
}
