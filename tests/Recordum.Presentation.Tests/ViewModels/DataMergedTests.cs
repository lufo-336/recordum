using System.Collections.Immutable;
using FluentAssertions;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Events;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels;

/// <summary>«Unisci» lavora in sottofondo mentre l'app è aperta: ciò che portano gli altri dispositivi si vede subito nelle
/// schermate aperte, senza spostare il giorno scelto né toccare ciò che si sta scrivendo.</summary>
public class DataMergedTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Yesterday = new(2026, 12, 21);

    private static async Task Eventually(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < until) await Task.Delay(10);
    }

    private static HomeTreeRow Row(Guid id, string name, Guid? parent = null) => new(id, parent, name, "#000000", HabitType.Action, null, 0, false,
        PinScope.None, 0, false, ImmutableArray.Create(new int[7]), ImmutableArray<Guid>.Empty);

    private static HabitNode Node(Guid id, string name, HabitType? type = HabitType.Action) => new()
    {
        Id = id, Name = name, Color = "#3f9fe0", HabitType = type, NodeType = type is null ? NodeType.Group : NodeType.Habit,
        CreatedAt = Now.UtcDateTime.AddDays(-30),
    };

    private static async Task<(HabitScreenRig Rig, Guid Id)> OpenAsync(HabitType? type = HabitType.Action, FakeResetTimeResolver? resets = null)
    {
        var rig = HabitScreenViewModelFactory.CreateRig(Now, resetTimes: resets);
        var id = Guid.NewGuid();
        rig.Nodes.Store[id] = Node(id, "Corsa", type);
        await rig.Vm.LoadAsync(id);
        return (rig, id);
    }

    [Fact]
    public async Task The_home_shows_what_arrived()
    {
        var bus = new FakeEventBus();
        var tree = new FakeHabitTreeQueryService();
        var home = new HomeViewModel(tree, new FakeHabitNodeService(), new FakePurgeService(),
            events: bus, clock: new FakeClock(Now), resetTimes: new FakeResetTimeResolver());
        await home.LoadCommand.ExecuteAsync(null);
        home.Rows.Should().BeEmpty();

        tree.HomeRows.Add(Row(Guid.NewGuid(), "Arrivata"));
        bus.Publish(new AppDataMergedPayload());
        await Eventually(() => home.Rows.Count > 0);

        home.Rows.Select(r => r.Name).Should().Contain("Arrivata");
    }

    [Fact]
    public async Task An_open_habit_is_read_again_and_stays_on_its_day()
    {
        var (rig, id) = await OpenAsync();
        await rig.Vm.SelectDayAsync(Yesterday);
        rig.Vm.CanUndoLast.Should().BeFalse();

        rig.Nodes.Store[id] = Node(id, "Corsa lunga");
        var done = new Completion
        {
            Id = Guid.NewGuid(), HabitNodeId = id, CompletedAt = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc),
            CompletedAtMs = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
        };
        rig.Completions.Store[done.Id] = done;
        rig.Bus.Publish(new AppDataMergedPayload());
        await Eventually(() => rig.Vm.CanUndoLast);

        rig.Vm.Name.Should().Be("Corsa lunga");
        rig.Vm.CanUndoLast.Should().BeTrue("la registrazione di ieri è arrivata");
        rig.Vm.SelectedDay.Should().Be(Yesterday);
    }

    [Fact]
    public async Task A_text_being_written_stays_and_the_notes_that_arrived_are_listed()
    {
        var (rig, id) = await OpenAsync();
        rig.Vm.DayNote.Text = "a metà";

        var note = new Note { Id = Guid.NewGuid(), HabitNodeId = id, BodyMd = "dall'altro computer", TargetDate = new DateOnly(2026, 12, 22) };
        rig.Notes.Store[note.Id] = note;
        rig.Bus.Publish(new AppDataMergedPayload());
        await Eventually(() => rig.Vm.Notes.Notes.Count > 0);

        rig.Vm.Notes.Notes.Should().ContainSingle();
        rig.Vm.DayNote.Text.Should().Be("a metà");
    }

    [Fact]
    public async Task A_note_of_the_day_that_arrived_is_in_the_day()
    {
        var (rig, id) = await OpenAsync();

        var note = new Note { Id = Guid.NewGuid(), HabitNodeId = id, BodyMd = "dall'altro computer", TargetDate = new DateOnly(2026, 12, 22) };
        rig.Notes.Store[note.Id] = note;
        rig.Bus.Publish(new AppDataMergedPayload());
        await Eventually(() => rig.Vm.DayNote.Text.Length > 0);

        rig.Vm.DayNote.Text.Should().Be("dall'altro computer");
    }

    [Fact]
    public async Task An_abstinence_started_on_another_device_is_running_here()
    {
        var (rig, id) = await OpenAsync(HabitType.Resistance);
        var panel = (AbstinenceQuickAddViewModel)rig.Vm.QuickAdd!;
        panel.CanStart.Should().BeTrue();

        await rig.Abstinence.StartAsync(id);
        rig.Bus.Publish(new AppDataMergedPayload());
        await Eventually(() => !panel.CanStart);

        ((AbstinenceQuickAddViewModel)rig.Vm.QuickAdd!).CanLapse.Should().BeTrue();
    }

    [Fact]
    public async Task An_open_group_shows_the_habits_that_arrived()
    {
        var (rig, id) = await OpenAsync(type: null);
        rig.Vm.Panoramica.Children.Should().BeEmpty();

        rig.Tree.HomeRows.Add(Row(Guid.NewGuid(), "Arrivata", id));
        rig.Bus.Publish(new AppDataMergedPayload());
        await Eventually(() => rig.Vm.Panoramica.Children.Any());

        rig.Vm.Panoramica.Children.Select(c => c.Name).Should().Equal("Arrivata");
    }

    [Fact]
    public async Task A_habit_deleted_on_another_device_closes()
    {
        var (rig, id) = await OpenAsync();
        var gone = 0;
        rig.Vm.SubjectGone += (_, _) => gone++;

        rig.Nodes.Store.Remove(id);
        rig.Bus.Publish(new AppDataMergedPayload());
        await Eventually(() => gone > 0);

        gone.Should().Be(1);
    }

    [Theory]
    [InlineData(false, 21)]
    [InlineData(true, 22)]
    public async Task A_start_of_the_day_that_arrived_moves_today_unless_something_is_being_written(bool writing, int day)
    {
        var resets = new FakeResetTimeResolver();
        var (rig, _) = await OpenAsync(resets: resets);
        if (writing) rig.Vm.DayNote.Text = "a metà";

        resets.Boundary = new DayBoundary(TimeZoneInfo.Utc, new TimeOnly(16, 0));
        rig.Bus.Publish(new AppDataMergedPayload());
        if (writing) await Task.Delay(50); else await Eventually(() => rig.Vm.SelectedDay.Day == day);

        rig.Vm.SelectedDay.Should().Be(new DateOnly(2026, 12, day));
    }

    [Fact]
    public void With_nothing_open_nothing_happens()
    {
        var rig = HabitScreenViewModelFactory.CreateRig(Now);

        var act = () => rig.Bus.Publish(new AppDataMergedPayload());

        act.Should().NotThrow();
        rig.Vm.HasNode.Should().BeFalse();
    }
}
