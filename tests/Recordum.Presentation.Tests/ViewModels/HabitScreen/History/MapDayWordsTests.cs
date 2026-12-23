using System.Globalization;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Events;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.History;

/// <summary>Un giorno della mappa dice quello che si è registrato, come lo direbbe un grafico: «12 l», non «1» perché la registrazione
/// è una. È quello che si legge passandoci sopra e che dice il lettore di schermo.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public class MapDayWordsTests
{
    private static readonly DateOnly Day = new(2026, 5, 10);

    private static async Task<string?> SaidAsync(HabitType type, decimal times, Action<HabitScreenRig, Guid>? seed = null)
    {
        using var _ = new CultureScope("it-IT");
        var rig = HabitScreenViewModelFactory.CreateRig(new DateTimeOffset(2026, 5, 21, 12, 0, 0, TimeSpan.Zero));
        var id = Guid.NewGuid();
        rig.Nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Habit, HabitType = type, Name = "Prova", Color = "#3366cc" };
        rig.Completions.MagnitudeByHabit[id] = [new DailyMagnitude(Day, times)];
        seed?.Invoke(rig, id);
        await rig.Vm.LoadAsync(id);
        return rig.Vm.Map.Cells.Single(c => c.Date == Day).Tip;
    }

    private static Guid Field(HabitScreenRig rig, Guid habit, MetricType type, string? unit = null, Guid? scale = null)
    {
        var id = Guid.NewGuid();
        rig.Metrics.Store[id] = new MetricDefinition
        {
            Id = id, HabitNodeId = habit, Name = "Campo", Type = type, ScaleTemplateId = scale,
            UnitOfMeasureId = unit is null ? null : rig.RefData.Units.Single(u => u.Code == unit).Id,
        };
        return id;
    }

    [Fact]
    public async Task A_quantity_says_its_total_not_how_many_times_it_was_recorded()
        => (await SaidAsync(HabitType.Counter, 1, (rig, id) => rig.Series.Add(id, SeriesWhat.Measure, Field(rig, id, MetricType.Integer, "l"), Day, 5, 7)))
            .Should().Be("10 maggio · 12 l");

    /// <summary>Zero è una misura: chi oggi segna 0 sigarette non si sente dire che ne ha fumata una volta.</summary>
    [Fact]
    public async Task A_zero_is_said_as_it_was_written()
        => (await SaidAsync(HabitType.Counter, 1, (rig, id) => rig.Series.Add(id, SeriesWhat.Measure, Field(rig, id, MetricType.Integer, "l"), Day, 0)))
            .Should().Be("10 maggio · 0 l");

    /// <summary>Cambiata in Configura, la mappa usa subito le parole nuove: rileggeva i giorni prima di sapere che cosa era cambiato.</summary>
    [Fact]
    public async Task What_changes_in_configure_changes_the_words_at_once()
    {
        using var _ = new CultureScope("it-IT");
        var rig = HabitScreenViewModelFactory.CreateRig(new DateTimeOffset(2026, 5, 21, 12, 0, 0, TimeSpan.Zero));
        var id = Guid.NewGuid();
        rig.Nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Prova", Color = "#3366cc" };
        rig.Completions.MagnitudeByHabit[id] = [new DailyMagnitude(Day, 3)];
        await rig.Vm.LoadAsync(id);
        string? Said() => rig.Vm.Map.Cells.Single(c => c.Date == Day).Tip;
        Said().Should().Be("10 maggio · 3 volte");

        rig.Configs.Store[id] = new HabitConfig { HabitNodeId = id, HasIntegratedTimer = true, TimerMode = TimerMode.Stopwatch };
        rig.Bus.Publish(new HabitUpdatedPayload(id));
        for (var i = 0; i < 50 && Said() != "10 maggio · 3 sessioni"; i++) await Task.Delay(10);

        Said().Should().Be("10 maggio · 3 sessioni");
    }

    [Fact]
    public async Task A_time_says_hours_and_minutes()
        => (await SaidAsync(HabitType.Counter, 1, (rig, id) => rig.Series.Add(id, SeriesWhat.Measure, Field(rig, id, MetricType.Seconds, "hours"), Day, 5400)))
            .Should().Be("10 maggio · 1 h 30 min");

    /// <summary>Due pesate nello stesso giorno non fanno un peso doppio.</summary>
    [Fact]
    public async Task What_is_read_is_never_added_up()
        => (await SaidAsync(HabitType.Counter, 2, (rig, id) => rig.Series.Add(id, SeriesWhat.Measure, Field(rig, id, MetricType.Decimal, "kg"), Day, 72, 73)))
            .Should().Be("10 maggio · 72,5 kg");

    [Fact]
    public async Task Sessions_say_how_long_and_without_a_duration_how_many()
    {
        static void Sessions(HabitScreenRig rig, Guid id) => rig.Configs.Store[id] = new HabitConfig { HabitNodeId = id, HasIntegratedTimer = true, TimerMode = TimerMode.Stopwatch };
        (await SaidAsync(HabitType.Counter, 2, (rig, id) => { Sessions(rig, id); rig.Series.Add(id, SeriesWhat.Duration, Day, 3600, 1800); }))
            .Should().Be("10 maggio · 1 h 30 min");
        (await SaidAsync(HabitType.Counter, 1, Sessions)).Should().Be("10 maggio · 1 sessione");
        (await SaidAsync(HabitType.Counter, 3, Sessions)).Should().Be("10 maggio · 3 sessioni");
    }

    [Theory]
    [InlineData(HabitType.Counter, 1, "1 volta")]
    [InlineData(HabitType.Counter, 3, "3 volte")]
    [InlineData(HabitType.Action, 1, "registrato")]
    [InlineData(HabitType.Action, 2, "2 volte")]
    [InlineData(HabitType.Journal, 2, "2 volte")]
    public async Task Without_a_quantity_it_says_how_many_times(HabitType type, int times, string words)
        => (await SaidAsync(type, times)).Should().Be("10 maggio · " + words);

    [Fact]
    public async Task A_state_says_the_name_of_its_level()
        => (await SaidAsync(HabitType.State, 3, (rig, id) =>
            {
                var scale = rig.RefData.Scales[0];
                (scale.MinValue, scale.MaxValue) = (1, 5);
                scale.Anchors.Add(new ScaleAnchor { Id = Guid.NewGuid(), ScaleTemplateId = scale.Id, Value = 3, Label = "Così così" });
                rig.Series.Add(id, SeriesWhat.Measure, Field(rig, id, MetricType.Integer, scale: scale.Id), Day, 3);
            }))
            .Should().StartWith("10 maggio · ").And.Contain("Così così");
}
