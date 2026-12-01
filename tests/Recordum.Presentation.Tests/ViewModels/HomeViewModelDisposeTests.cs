using System.Collections.Immutable;
using FluentAssertions;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Events;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels;

/// <summary>GIO-11, onda 4 Task 12: sul telefono le pagine si aprono e chiudono, quindi la Home deve lasciare il bus
/// quando la si butta, e le righe sostituite da un ricaricamento non devono più toccarla.</summary>
public class HomeViewModelDisposeTests
{
    private readonly FakeHabitTreeQueryService _query = new();
    private readonly FakeEventBus _bus = new();

    private HomeViewModel CreateSut() =>
        new(_query, new FakeHabitNodeService(), new FakePurgeService(), events: _bus);

    private static HomeTreeRow Row(Guid id, string name, HabitType? type = HabitType.Action, Guid? parent = null) =>
        new(id, parent, name, "#000000", type, null, 0, false, PinScope.None, 0, false,
            ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0), ImmutableArray<Guid>.Empty);

    [Fact]
    public async Task After_dispose_no_bus_event_reaches_the_home()
    {
        var id = Guid.NewGuid();
        _query.HomeRows.Add(Row(id, "A"));
        var sut = CreateSut();
        await sut.LoadCommand.ExecuteAsync(null);
        _bus.HasSubscribers.Should().BeTrue();
        var calls = _query.HomeCallCount;

        sut.Dispose();

        _bus.HasSubscribers.Should().BeFalse("le sette sottoscrizioni sono rilasciate");
        _bus.Publish(new CompletionRecordedPayload(Guid.NewGuid(), id, DateTime.UtcNow));
        _query.HomeCallCount.Should().Be(calls);
    }

    [Fact]
    public async Task Dispose_twice_is_harmless()
    {
        var sut = CreateSut();
        await sut.LoadCommand.ExecuteAsync(null);

        sut.Dispose();
        var again = () => sut.Dispose();

        again.Should().NotThrow();
    }

    [Fact]
    public async Task A_row_replaced_by_a_reload_no_longer_toggles_the_home()
    {
        var group = Guid.NewGuid();
        _query.HomeRows.Add(Row(group, "G", type: null));
        _query.HomeRows.Add(Row(Guid.NewGuid(), "child", parent: group));
        var sut = CreateSut();
        await sut.LoadCommand.ExecuteAsync(null);
        var stale = sut.Rows.Single(r => r.IsGroup);

        await sut.LoadCommand.ExecuteAsync(null);     // le righe vengono ricostruite
        sut.Rows.Should().NotContain(stale);
        sut.Rows.Should().HaveCount(2);

        stale.IsExpanded = false;                     // una vista vecchia ancora legata alla riga buttata

        sut.Rows.Should().HaveCount(2, "la riga sostituita non deve chiudere il gruppo della Home");
        sut.Rows.Single(r => r.IsGroup).IsExpanded.Should().BeTrue();
    }

    [Fact]
    public async Task A_load_in_flight_when_disposed_builds_no_rows()
    {
        // Review Sonnet (BASSA): un caricamento partito prima di Dispose non deve ricostruire righe iscritte alla Home.
        _query.HomeRows.Add(Row(Guid.NewGuid(), "A"));
        var sut = CreateSut();
        var gate = new TaskCompletionSource<bool>();
        _query.HomeGate = gate;
        var loading = sut.LoadCommand.ExecuteAsync(null);

        sut.Dispose();
        gate.SetResult(true);
        await loading;

        sut.Rows.Should().BeEmpty();
    }
}
