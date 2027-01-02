using System.Collections.Immutable;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Plugins.Contracts.Charts;
using Recordum.Presentation.Charts;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Charts;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Charts;

/// <summary>Il modulo di un grafico: scelte che si vedono subito, nomi e colori che l'app propone e l'utente può cambiare.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class ChartBuilderViewModelTests : IDisposable
{
    private readonly CultureScope _italian = new("it-IT");
    private readonly ChartRig _rig = new();
    private ChartBuilderViewModel Vm => _rig.Builder;

    public void Dispose() => _italian.Dispose();

    private async Task<ChartBuilderViewModel> NewAsync(params HomeTreeRow[] chosen)
    {
        await Vm.LoadNewAsync();
        for (var i = 0; i < chosen.Length; i++)
        {
            if (i > 0) Vm.AddSeriesCommand.Execute(null);
            Vm.Series[i].SelectedHabit = chosen[i];
            await Vm.Series[i].WhenMeasuresLoaded;
        }
        return Vm;
    }

    // ---- le righe ----

    [Fact]
    public async Task A_new_chart_starts_with_one_row_to_fill()
    {
        _rig.Habit("Corsa");
        await NewAsync();
        Vm.Series.Should().ContainSingle().Which.SelectedHabit.Should().BeNull();
        Vm.Series[0].AvailableHabits.Should().ContainSingle();
        await NewAsync();
        Vm.Series.Should().ContainSingle("si riparte da capo");
    }

    [Fact]
    public async Task The_groups_are_not_offered()
    {
        _rig.Habit("Corsa");
        _rig.Tree.HomeRows.Add(_rig.Tree.HomeRows[0] with { HabitNodeId = Guid.NewGuid(), Name = "Sport", HabitType = null });
        await NewAsync();
        Vm.Habits!.Select(h => h.Name).Should().Equal("Corsa");
    }

    [Fact]
    public async Task Choosing_a_habit_offers_what_it_can_show_and_takes_the_first()
    {
        var run = _rig.Habit("Corsa", HabitType.Counter, "#DC2626");
        _rig.Field(run, "Distanza", "km");
        var row = (await NewAsync(run)).Series[0];
        row.Measures.Select(m => m.Name).Should().Equal("Distanza", "Volte");
        row.SelectedMeasure!.Name.Should().Be("Distanza");
        row.AutoName.Should().Be("Corsa · Distanza");
        row.ColorHex.Should().Be("#DC2626");
        row.Label.Should().BeNullOrEmpty("il nome suggerito è un suggerimento, non un valore");
    }

    [Fact]
    public async Task A_second_line_on_the_same_habit_takes_the_next_thing()
    {
        var run = _rig.Habit("Corsa", HabitType.Counter);
        _rig.Field(run, "Distanza", "km");
        await NewAsync(run, run);
        Vm.Series.Select(r => r.SelectedMeasure!.Name).Should().Equal("Distanza", "Volte");
    }

    [Fact]
    public async Task Habits_that_arrive_late_reach_the_rows_already_there()
    {
        _rig.Habit("Corsa");
        _rig.Tree.HomeGate = new TaskCompletionSource<bool>();
        var loading = Vm.LoadNewAsync();
        Vm.AddSeriesCommand.Execute(null);
        Vm.Series[1].AvailableHabits.Should().BeEmpty();
        _rig.Tree.HomeGate.SetResult(true);
        await loading;
        Vm.Series.Should().OnlyContain(r => r.AvailableHabits.Count == 1);
    }

    // ---- ciò che l'app propone ----

    [Fact]
    public async Task The_type_follows_what_is_shown_until_the_user_picks_one()
    {
        var (weight, run) = (_rig.Habit("Peso", HabitType.Counter), _rig.Habit("Corsa"));
        _rig.Field(weight, "Peso", "kg");
        await NewAsync(weight);
        Vm.Kind.Should().Be(ChartKind.Line, "un peso è un punto su una linea");
        Vm.Series[0].SelectedHabit = run;
        await Vm.Series[0].WhenMeasuresLoaded;
        Vm.Kind.Should().Be(ChartKind.Bar);
        Vm.Kind = ChartKind.Area;
        Vm.Series[0].SelectedHabit = weight;
        await Vm.Series[0].WhenMeasuresLoaded;
        Vm.Kind.Should().Be(ChartKind.Area, "l'ha scelto l'utente");
    }

    [Fact]
    public async Task How_it_is_grouped_follows_the_period_until_the_user_picks()
    {
        await NewAsync();
        (Vm.Period, Vm.Span).Should().Be((ChartPeriod.Days90, SeriesSpan.Week));
        Vm.Period = ChartPeriod.Days30;
        Vm.Span.Should().Be(SeriesSpan.Day);
        Vm.Period = ChartPeriod.All;
        Vm.Span.Should().Be(SeriesSpan.Month);
        Vm.Span = SeriesSpan.Day;
        Vm.Period = ChartPeriod.Year;
        Vm.Span.Should().Be(SeriesSpan.Day);
    }

    [Fact]
    public async Task Picking_the_dates_starts_from_the_period_on_screen()
    {
        await NewAsync();
        Vm.Period = ChartPeriod.Custom;
        (Vm.From, Vm.To).Should().Be((new DateOnly(2026, 9, 24), new DateOnly(2026, 12, 22)));
        Vm.IsCustom.Should().BeTrue();
    }

    /// <summary>Il nome di una linea è una cosa rara: sta dietro un pulsante, finché l'utente non gliene ha dato uno.</summary>
    [Fact]
    public async Task The_name_of_a_line_is_asked_for_or_shown_when_there_is_one()
    {
        await NewAsync(_rig.Habit("Corsa"));
        var row = Vm.Series.Single();
        row.ShowsLabel.Should().BeFalse();
        row.RenameCommand.Execute(null);
        row.ShowsLabel.Should().BeTrue();
        row.Label = "La mia corsa";
        await Vm.SaveCommand.ExecuteAsync(null);

        await Vm.LoadAsync(_rig.Charts.Store.Single().Key);
        Vm.Series.Single().ShowsLabel.Should().BeTrue();
        // Richiuso, il nome scritto non resta di nascosto.
        Vm.Series.Single().RenameCommand.Execute(null);
        Vm.Series.Single().ShowsLabel.Should().BeFalse();
        Vm.Series.Single().Label.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task The_preview_carries_the_name_the_chart_will_have()
    {
        await NewAsync(_rig.Habit("Corsa"), _rig.Habit("Umore"));
        var told = new List<string?>();
        Vm.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        Vm.Title.Should().Be("Corsa, Umore");
        Vm.Name = "  Settimana  ";
        Vm.Title.Should().Be("Settimana");
        told.Should().Contain(nameof(Vm.Title));
        told.Clear();
        Vm.Name = "";
        Vm.Series[0].Label = "Chilometri";
        Vm.Title.Should().Be("Chilometri, Umore");
        told.Count(t => t == nameof(Vm.Title)).Should().BeGreaterThan(1, "anche quando cambia una linea");
    }

    [Fact]
    public async Task A_pie_is_one_total_and_is_not_split_by_day_or_week()
    {
        await NewAsync(_rig.Habit("Corsa"));
        Vm.UsesSpan.Should().BeTrue();
        var told = new List<string?>();
        Vm.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        Vm.Kind = ChartKind.Pie;
        Vm.UsesSpan.Should().BeFalse();
        told.Should().Contain(nameof(Vm.UsesSpan));
    }

    [Fact]
    public async Task Without_habits_it_says_so_and_only_when_it_knows()
    {
        Vm.HasNoHabits.Should().BeFalse("ancora non si sa");
        await NewAsync();
        Vm.HasNoHabits.Should().BeTrue();
        _rig.Habit("Corsa");
        await NewAsync();
        Vm.HasNoHabits.Should().BeFalse();
        _rig.Tree.HomeRows.Clear();
        _rig.Tree.NextException = new InvalidOperationException("disco");
        await NewAsync();
        Vm.HasNoHabits.Should().BeFalse("non è riuscito a leggerle: lo dice l'errore");
    }

    // ---- salvare ----

    [Fact]
    public async Task Saving_needs_one_habit_and_not_a_name()
    {
        var run = _rig.Habit("Corsa");
        await NewAsync();
        Vm.CanSave.Should().BeFalse();
        Vm.SaveCommand.CanExecute(null).Should().BeFalse();
        Vm.Series[0].SelectedHabit = run;
        await Vm.Series[0].WhenMeasuresLoaded;
        Vm.CanSave.Should().BeTrue();
        Vm.AutoName.Should().Be("Corsa");
        Guid? saved = null;
        Vm.Saved += (_, id) => saved = id;
        await Vm.SaveCommand.ExecuteAsync(null);
        var chart = _rig.Charts.Store[saved!.Value];
        chart.Name.Should().Be("Corsa");
        chart.ChartType.Should().Be("bar");
        ChartConfig.Parse(chart.ConfigJson).Should().Match<ChartConfig>(c => c.Range == "90d" && c.Bucket == "weekly");
    }

    [Fact]
    public async Task What_the_user_did_not_touch_is_not_written_so_it_keeps_following_the_habit()
    {
        var run = _rig.Habit("Corsa", color: "#DC2626");
        await NewAsync(run, run);
        Vm.AddSeriesCommand.Execute(null);   // una riga lasciata vuota non si salva
        Vm.Series[1].Label = "La mia";
        Vm.Series[1].ColorHex = "#0F766E";
        await Vm.SaveCommand.ExecuteAsync(null);
        var series = _rig.Charts.Created.Single().series;
        series.Select(s => (s.HabitNodeId, s.Label, s.Color, s.SortOrder)).Should().Equal((run.HabitNodeId, null, null, 0), (run.HabitNodeId, "La mia", "#0F766E", 1));
    }

    [Fact]
    public async Task Everything_chosen_comes_back_when_the_chart_is_opened_again()
    {
        var run = _rig.Habit("Corsa", HabitType.Counter);
        var km = _rig.Field(run, "Distanza", "km");
        await NewAsync(run, run);
        Vm.Name = "Corsa quest'estate";
        Vm.Kind = ChartKind.Area;
        Vm.Period = ChartPeriod.Custom;
        (Vm.From, Vm.To) = (new DateOnly(2026, 6, 1), new DateOnly(2026, 8, 31));
        Vm.Span = SeriesSpan.Month;
        Vm.Series[1].Label = "Quante";
        await Vm.SaveCommand.ExecuteAsync(null);
        var id = _rig.Charts.Store.Single().Key;

        await Vm.LoadNewAsync();
        await Vm.LoadAsync(id);

        (Vm.Name, Vm.Kind, Vm.Period, Vm.From, Vm.To, Vm.Span).Should().Be(
            ("Corsa quest'estate", ChartKind.Area, ChartPeriod.Custom, new DateOnly(2026, 6, 1), new DateOnly(2026, 8, 31), SeriesSpan.Month));
        Vm.Series.Select(r => (r.SelectedHabit!.Name, r.SelectedMeasure!.Key, r.SelectedMeasure!.FieldId, r.Label)).Should().Equal(
            ("Corsa", "sum", km.Id, null), ("Corsa", "times", null, "Quante"));
        Vm.IsNew.Should().BeFalse();
    }

    [Fact]
    public async Task A_line_on_a_field_taken_away_opens_and_is_saved_as_it_was()
    {
        var run = _rig.Habit("Corsa", HabitType.Counter);
        var km = _rig.Field(run, "Distanza", "km");
        await NewAsync(run);
        await Vm.SaveCommand.ExecuteAsync(null);
        var id = _rig.Charts.Store.Single().Key;
        _rig.Metrics.Store.Remove(km.Id);
        _rig.Metrics.Removed.Add(km);

        await Vm.LoadNewAsync();
        await Vm.LoadAsync(id);
        Vm.Series.Single().SelectedMeasure!.FieldId.Should().Be(km.Id);
        await Vm.SaveCommand.ExecuteAsync(null);

        _rig.Charts.Store[id].Series.Should().ContainSingle().Which.ElementId.Should().Be(km.Id);
    }

    [Fact]
    public async Task Saving_an_existing_chart_changes_that_one()
    {
        var run = _rig.Habit("Corsa");
        var id = _rig.Saved("Vecchio", run);
        await Vm.LoadAsync(id);
        Vm.Name = "Nuovo";
        await Vm.SaveCommand.ExecuteAsync(null);
        _rig.Charts.Store.Should().ContainSingle();
        _rig.Charts.Store[id].Name.Should().Be("Nuovo");
        _rig.Charts.SeriesReplaced.Should().Equal(id);
    }

    [Fact]
    public async Task A_line_whose_habit_is_in_the_trash_stays_until_the_user_removes_it()
    {
        var (run, bike) = (_rig.Habit("Corsa"), _rig.Habit("Bici"));
        var id = _rig.Saved("Sport", run, bike);
        _rig.Trash(bike);
        await Vm.LoadAsync(id);
        Vm.Series[1].IsGone.Should().BeTrue();
        await Vm.SaveCommand.ExecuteAsync(null);
        _rig.Charts.Store[id].Series.Select(s => s.HabitNodeId).Should().Equal(run.HabitNodeId, bike.HabitNodeId);

        await Vm.LoadAsync(id);
        Vm.RemoveSeriesCommand.Execute(Vm.Series[1]);
        await Vm.SaveCommand.ExecuteAsync(null);
        _rig.Charts.Store[id].Series.Select(s => s.HabitNodeId).Should().Equal(run.HabitNodeId);
    }

    [Fact]
    public async Task A_line_this_form_cannot_write_is_saved_as_it_was()
    {
        var run = _rig.Habit("Corsa");
        var id = _rig.Saved("Sport", run, run, run);
        var (rounds, everywhere, lines) = (Guid.NewGuid(), Guid.NewGuid(), _rig.Charts.Store[id].Series.OrderBy(s => s.SortOrder).ToList());
        lines[1].BlockId = rounds;
        (lines[2].HabitNodeId, lines[2].ElementId) = (null, everywhere);

        await Vm.LoadAsync(id);
        await Vm.SaveCommand.ExecuteAsync(null);

        _rig.Charts.Store[id].Series.OrderBy(s => s.SortOrder).Select(s => (s.HabitNodeId, s.ElementId, s.BlockId)).Should()
            .Equal((run.HabitNodeId, null, null), (run.HabitNodeId, null, rounds), (null, everywhere, null));
    }

    [Fact]
    public async Task A_chart_that_lost_a_line_opens_with_the_others_as_they_were()
    {
        var (run, study) = (_rig.Habit("Corsa"), _rig.Habit("Studio", HabitType.Counter));
        _rig.Configs.Store[study.HabitNodeId] = new HabitConfig { HabitNodeId = study.HabitNodeId, HasIntegratedTimer = true, TimerMode = TimerMode.Stopwatch };
        await NewAsync(run, study);
        Vm.Series[1].SelectedMeasure = Vm.Series[1].Measures.Single(m => m.Name == "Sessioni");
        await Vm.SaveCommand.ExecuteAsync(null);
        var chart = _rig.Charts.Store.Single().Value;
        chart.Series = [.. chart.Series.Skip(1)];

        await Vm.LoadAsync(chart.Id);
        Vm.Series.Select(r => r.SelectedMeasure!.Name).Should().Equal("Sessioni");
    }

    [Fact]
    public async Task A_save_that_fails_is_said_and_nothing_is_lost()
    {
        await NewAsync(_rig.Habit("Corsa"));
        Vm.Name = "Mio";
        _rig.Charts.NextException = new InvalidOperationException("disco");
        await Vm.SaveCommand.ExecuteAsync(null);
        Vm.ErrorMessage.Should().NotBeNullOrEmpty();
        Vm.Name.Should().Be("Mio");
        await Vm.SaveCommand.ExecuteAsync(null);
        Vm.ErrorMessage.Should().BeNull();
        _rig.Charts.Store.Should().ContainSingle();
    }

    [Fact]
    public async Task Cancel_writes_nothing()
    {
        await NewAsync(_rig.Habit("Corsa"));
        var cancelled = 0;
        Vm.Cancelled += (_, _) => cancelled++;
        Vm.CancelCommand.Execute(null);
        cancelled.Should().Be(1);
        _rig.Charts.Store.Should().BeEmpty();
    }

    // ---- l'anteprima ----

    [Fact]
    public async Task The_preview_is_the_chart_that_will_be_saved()
    {
        var run = _rig.Habit("Corsa");
        _rig.Series.Add(run.HabitNodeId, SeriesWhat.Days, new DateOnly(2026, 12, 22), 1);
        await NewAsync(run);
        await Vm.RefreshPreviewAsync();
        Vm.Preview!.Panels.Single().Kind.Should().Be(ChartKind.Bar);
        Vm.Preview.Lines.Single().Name.Should().Be("Corsa");
        Vm.RemoveSeriesCommand.Execute(Vm.Series[0]);
        await Vm.RefreshPreviewAsync();
        Vm.Preview.Should().BeNull("senza un'abitudine non c'è niente da mostrare");
    }

    [Fact]
    public async Task A_burst_of_changes_draws_once()
    {
        await NewAsync(_rig.Habit("Corsa"));
        _rig.Ticks.FireAll();
        await Vm.Pending;
        var asked = _rig.Series.Asked.Count;
        Vm.Kind = ChartKind.Line;
        Vm.Period = ChartPeriod.Year;
        Vm.Span = SeriesSpan.Month;
        Vm.Name = "Corsa";
        _rig.Series.Asked.Should().HaveCount(asked);
        _rig.Ticks.FireAll();
        await Vm.Pending;
        _rig.Series.Asked.Should().HaveCount(asked + 1);
        _rig.Ticks.FireAll();
        _rig.Series.Asked.Should().HaveCount(asked + 1, "il battito è uno solo");
    }

    [Fact]
    public async Task A_preview_that_fails_never_brings_the_form_down()
    {
        await NewAsync(_rig.Habit("Corsa"));
        _rig.Series.Gate = () => throw new InvalidOperationException("disco");
        await Vm.RefreshPreviewAsync();
        Vm.Preview.Should().BeNull();
        Vm.CanSave.Should().BeTrue();
    }

    [Fact]
    public async Task Habits_that_cannot_be_read_are_said()
    {
        _rig.Tree.NextException = new InvalidOperationException("disco");
        await Vm.LoadNewAsync();
        Vm.ErrorMessage.Should().NotBeNullOrEmpty();
    }
}

/// <summary>Le Statistiche coi loro finti: abitudini, grafici salvati, dati. Oggi è martedì 22 dicembre 2026.</summary>
internal sealed class ChartRig
{
    public FakeHabitTreeQueryService Tree { get; } = new();
    public FakeHabitNodeService Nodes { get; } = new();
    public FakeMetricDefinitionService Metrics { get; } = new();
    public FakeHabitConfigService Configs { get; } = new();
    public FakeChartService Charts { get; } = new();
    public FakeHabitSeriesQueryService Series { get; } = new();
    public FakeConfirmationDialog Confirm { get; } = new();
    public ManualTickSourceFactory Ticks { get; } = new();
    public ChartBuilderViewModel Builder { get; }
    public ChartsWorkspaceViewModel Workspace { get; }

    public ChartRig()
    {
        var refData = new FakeReferenceData();
        refData.Units.Clear();
        refData.Units.AddRange(Recordum.Data.SeedData.UnitOfMeasureSeed.All);
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
        var composer = new ChartComposer(Nodes, Configs, Metrics, refData, Series,
            new FakeHabitStartQueryService { Start = new DateOnly(2026, 1, 1) }, new FakeResetTimeResolver(), clock);
        Builder = new ChartBuilderViewModel(Charts, Tree, composer, new FakeResetTimeResolver(), clock, Ticks);
        Workspace = new ChartsWorkspaceViewModel(Charts, composer, Builder, Confirm);
    }

    public HomeTreeRow Habit(string name, HabitType type = HabitType.Action, string color = "#3B82F6")
    {
        var id = Guid.NewGuid();
        Nodes.Store[id] = new HabitNode { Id = id, Name = name, NodeType = NodeType.Habit, HabitType = type, Color = color };
        var row = new HomeTreeRow(id, null, name, color, type, null, 0, false, PinScope.None, 0, false, ImmutableArray<int>.Empty, ImmutableArray<Guid>.Empty);
        Tree.HomeRows.Add(row);
        return row;
    }

    public MetricDefinition Field(HomeTreeRow habit, string name, string unit)
    {
        var field = new MetricDefinition
        {
            Id = Guid.NewGuid(), HabitNodeId = habit.HabitNodeId, Name = name, Type = MetricType.Decimal, SortOrder = Metrics.Store.Count,
            UnitOfMeasureId = Recordum.Data.SeedData.UnitOfMeasureSeed.All.First(u => u.Code == unit).Id,
        };
        Metrics.Store[field.Id] = field;
        return field;
    }

    public void Trash(HomeTreeRow habit)
    {
        Nodes.Store.Remove(habit.HabitNodeId);
        Tree.HomeRows.Remove(habit);
    }

    public Guid Saved(string name, params HomeTreeRow[] habits)
    {
        var chart = new Chart { Id = Guid.NewGuid(), Name = name, ChartType = "bar", ConfigJson = new ChartConfig(Bucket: "weekly").ToJson() };
        chart.Series.AddRange(habits.Select((h, i) => new ChartSeries { Id = Guid.NewGuid(), ChartId = chart.Id, HabitNodeId = h.HabitNodeId, SortOrder = i }));
        Charts.Store[chart.Id] = chart;
        return chart.Id;
    }
}
