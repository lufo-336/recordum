using System.Collections.Immutable;
using FluentAssertions;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Events;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Presentation.ViewModels.Workspace;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Workspace;

/// <summary>Una scheda aperta segue la sua abitudine: il nome, i gruppi in cui sta, il cestino.</summary>
public class OpenTabsFollowTheHabitTests
{
    /// <summary>Un'app finta: le stesse abitudini in ogni schermata, e un bus solo per volta (quello della schermata).</summary>
    private sealed class App : ISubjectScreenFactory
    {
        public Dictionary<Guid, HabitNode> Nodes { get; } = [];
        public List<MetricDefinition> Metrics { get; } = [];
        public List<(HabitScreenRig Rig, TrackingDisposable Scope)> Screens { get; } = [];
        public FakeResetTimeResolver ResetTimes { get; } = new();
        public WorkspaceViewModel Workspace { get; }
        public FakeAppSettingService Settings { get; }

        public App(FakeAppSettingService? settings = null)
        {
            Settings = settings ?? new FakeAppSettingService();
            Workspace = new WorkspaceViewModel(this, Settings);
        }

        public Guid Add(string name, HabitType? type = HabitType.Action, Guid? parent = null)
        {
            var id = Guid.NewGuid();
            Nodes[id] = new HabitNode
            {
                Id = id, Name = name, ParentId = parent, HabitType = type, NodeType = type is null ? NodeType.Group : NodeType.Habit,
                CreatedAt = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc),
            };
            return id;
        }

        public SubjectScreen Create()
        {
            var rig = HabitScreenViewModelFactory.CreateRig(new DateTimeOffset(2026, 5, 21, 12, 0, 0, TimeSpan.Zero), resetTimes: ResetTimes, webEditor: false);
            foreach (var (id, node) in Nodes) rig.Nodes.Store[id] = node;
            foreach (var m in Metrics) rig.Metrics.Store[m.Id] = m;
            foreach (var n in Nodes.Values)
                rig.Tree.HomeRows.Add(new HomeTreeRow(n.Id, n.ParentId, n.Name, "#000000", n.HabitType, null, 0, false, PinScope.None, 0, false,
                    ImmutableArray.Create(new int[7]), ImmutableArray<Guid>.Empty));
            var scope = new TrackingDisposable();
            Screens.Add((rig, scope));
            return new SubjectScreen(rig.Vm, scope);
        }

        public void Publish(IEventPayload payload)
        {
            foreach (var (rig, scope) in Screens.Where(s => !s.Scope.Disposed).ToList()) rig.Bus.Publish(payload);
        }

        public Task OpenAsync(Guid id, bool pin = true) => Workspace.OpenSubjectAsync(id, WorkspaceTabKind.Habit, "", pin);
        public SubjectTabViewModel Tab(Guid id) => Workspace.Tabs.Single(t => t.SubjectId == id);
    }

    private static Task Settle() => Task.Delay(30);

    /// <summary>Il thread dell'interfaccia: ciò che si rimanda va in coda e gira dopo, uno alla volta.</summary>
    private sealed class UiThread : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<(SendOrPostCallback Do, object? State)> _queue = new();
        public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));

        public async Task RunAsync(Action what)
        {
            var before = Current;
            for (var i = 0; i < 10; i++)
            {
                SetSynchronizationContext(this);
                if (i == 0) what();
                while (_queue.TryDequeue(out var next)) next.Do(next.State);
                SetSynchronizationContext(before);
                await Task.Delay(3).ConfigureAwait(false);
            }
        }
    }

    [Fact]
    public async Task The_tab_has_the_name_of_the_habit_even_if_who_opened_it_did_not_know_it()
    {
        // Al riavvio l'elenco non ha le figlie dei gruppi chiusi: la scheda restava senza nome.
        var app = new App();
        var id = app.Add("Corsa");
        await app.OpenAsync(id);
        app.Tab(id).Title.Should().Be("Corsa");

        app.Nodes[id] = new HabitNode { Id = id, Name = "Corsa lenta", NodeType = NodeType.Habit, HabitType = HabitType.Action };
        app.Screens[0].Rig.Nodes.Store[id] = app.Nodes[id];
        app.Publish(new HabitUpdatedPayload(id));
        await Settle();

        app.Tab(id).Title.Should().Be("Corsa lenta", "rinominata in Configura");
    }

    [Fact]
    public async Task What_a_tab_is_comes_from_the_habit()
    {
        var app = new App();
        var group = app.Add("Mattina", type: null);
        await app.OpenAsync(group);   // chi l'ha aperta credeva fosse un'abitudine
        app.Tab(group).Kind.Should().Be(WorkspaceTabKind.Group);
    }

    [Theory]
    [InlineData("Corsa", WorkspaceTabKind.Habit)]
    [InlineData("Stretching", WorkspaceTabKind.Group)]
    public async Task A_child_opens_from_the_overview_whatever_the_list_shows(string name, WorkspaceTabKind kind)
    {
        var app = new App();
        var group = app.Add("Mattina", type: null);
        var child = app.Add(name, kind == WorkspaceTabKind.Group ? null : HabitType.Action, group);
        await app.OpenAsync(group);

        var overview = app.Tab(group).Screen.Panoramica;
        overview.SelectChildCommand.Execute(overview.Children.Single());
        await Settle();

        app.Workspace.ActiveSubjectTab!.SubjectId.Should().Be(child);
        app.Workspace.ActiveSubjectTab.Title.Should().Be(name);
        app.Workspace.ActiveSubjectTab.Kind.Should().Be(kind);
    }

    [Fact]
    public async Task A_habit_in_the_trash_closes_its_tab_and_only_that()
    {
        var app = new App();
        var gone = app.Add("Corsa");
        var stays = app.Add("Peso");
        await app.OpenAsync(gone);
        await app.OpenAsync(stays);

        app.Publish(new HabitDeletedPayload(gone));
        await Settle();

        app.Workspace.Tabs.Select(t => t.SubjectId).Should().Equal(stays);
        app.Screens[0].Scope.Disposed.Should().BeTrue();
        app.Screens[1].Scope.Disposed.Should().BeFalse();
    }

    [Fact]
    public async Task A_tab_whose_habit_no_longer_exists_does_not_come_back()
    {
        var first = new App();
        var kept = first.Add("Peso");
        var gone = first.Add("Corsa");
        await first.OpenAsync(kept);
        await first.OpenAsync(gone);
        await first.Workspace.SaveStateAsync();

        // Intanto è sparita da un'altra parte: «Unisci» l'ha portata via, o un backup ripristinato non ce l'ha.
        var second = new App(first.Settings);
        second.Nodes[kept] = first.Nodes[kept];
        await second.Workspace.RestoreStateAsync((_, _) => "");

        second.Workspace.Tabs.Select(t => t.SubjectId).Should().Equal(kept);
        second.Workspace.ActiveSubjectTab.Should().BeNull("era davanti quella che non c'è più: si torna all'elenco, non a una schermata vuota");
    }

    [Fact]
    public async Task Values_typed_and_not_recorded_keep_their_tab()
    {
        var app = new App();
        var bench = app.Add("Panca", HabitType.Counter);
        app.Metrics.Add(new MetricDefinition { Id = Guid.NewGuid(), HabitNodeId = bench, Name = "Ripetizioni", Type = MetricType.Integer });
        var other = app.Add("Peso");
        await app.OpenAsync(bench, pin: false);
        var sets = (CounterSeriesQuickAddViewModel)app.Tab(bench).Screen.QuickAdd!;
        sets.Series[0].Cells[0].IntegerValue = 8;

        await app.OpenAsync(other, pin: false);   // va a guardare un'altra cosa fra una serie e l'altra

        app.Workspace.Tabs.Select(t => (t.SubjectId, t.IsPreview)).Should().Equal((bench, false), (other, true));
        ((CounterSeriesQuickAddViewModel)app.Tab(bench).Screen.QuickAdd!).Series[0].Cells[0].IntegerValue.Should().Be(8);
    }

    [Fact]
    public async Task Once_recorded_the_tab_is_a_preview_like_the_others()
    {
        var app = new App();
        var bench = app.Add("Panca", HabitType.Counter);
        app.Metrics.Add(new MetricDefinition { Id = Guid.NewGuid(), HabitNodeId = bench, Name = "Ripetizioni", Type = MetricType.Integer });
        var other = app.Add("Peso");
        await app.OpenAsync(bench, pin: false);
        var sets = (CounterSeriesQuickAddViewModel)app.Tab(bench).Screen.QuickAdd!;
        sets.Series[0].Cells[0].IntegerValue = 8;
        await sets.SaveAsync();

        await app.OpenAsync(other, pin: false);

        app.Workspace.Tabs.Select(t => t.SubjectId).Should().Equal(other);
    }

    /// <summary>La schermata si rilegge da sola quando l'abitudine cambia gruppo o cambia l'inizio della giornata: le serie
    /// già scritte e non ancora registrate restano dove sono.</summary>
    [Theory]
    [InlineData("moved")]
    [InlineData("day start")]
    public async Task Values_typed_and_not_recorded_survive_a_reload_nobody_asked_for_here(string what)
    {
        var app = new App();
        var bench = app.Add("Panca", HabitType.Counter);
        app.Metrics.Add(new MetricDefinition { Id = Guid.NewGuid(), HabitNodeId = bench, Name = "Ripetizioni", Type = MetricType.Integer });
        await app.OpenAsync(bench);
        var screen = app.Tab(bench).Screen;
        ((CounterSeriesQuickAddViewModel)screen.QuickAdd!).Series[0].Cells[0].IntegerValue = 8;

        app.Publish(what == "moved" ? new HabitMovedPayload(bench) : new AppDayStartChangedPayload("04:00"));
        await Settle();

        ((CounterSeriesQuickAddViewModel)screen.QuickAdd!).Series[0].Cells[0].IntegerValue.Should().Be(8);
    }

    [Theory]
    [InlineData("created")]
    [InlineData("moved")]
    [InlineData("deleted")]
    public async Task An_open_group_follows_who_enters_and_leaves(string what)
    {
        var app = new App();
        var group = app.Add("Mattina", type: null);
        await app.OpenAsync(group);
        var rig = app.Screens[0].Rig;
        var before = rig.Tree.HomeCallCount;
        var child = Guid.NewGuid();
        rig.Tree.HomeRows.Add(new HomeTreeRow(child, group, "Nuova", "#000000", HabitType.Action, null, 0, false, PinScope.None, 0, false,
            ImmutableArray.Create(new int[7]), ImmutableArray<Guid>.Empty));

        await new UiThread().RunAsync(() =>
        {
            for (var i = 0; i < 20; i++)   // venti figlie spostate insieme
                app.Publish(what switch
                {
                    "created" => new HabitCreatedPayload(child),
                    "moved" => new HabitMovedPayload(child),
                    _ => new HabitDeletedPayload(Guid.NewGuid()),
                });
        });

        app.Tab(group).Screen.Panoramica.Children.Select(c => c.Name).Should().Equal("Nuova");
        (rig.Tree.HomeCallCount - before).Should().Be(1, "un giro solo, non venti");
    }

    [Fact]
    public async Task A_habit_moved_into_a_group_takes_the_day_of_that_group()
    {
        var app = new App();
        var id = app.Add("Corsa");
        await app.OpenAsync(id);
        var screen = app.Tab(id).Screen;
        screen.SelectedDay.Should().Be(new DateOnly(2026, 5, 21));

        // Il gruppo di chi fa i turni di notte: la giornata comincia alle 18, e a mezzogiorno è ancora ieri.
        app.ResetTimes.PerHabit[id] = new DayBoundary(TimeZoneInfo.Utc, new TimeOnly(18, 0));
        app.Publish(new HabitMovedPayload(id));
        await Settle();

        screen.SelectedDay.Should().Be(new DateOnly(2026, 5, 20));
    }
}
