using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Models;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeCompletionService : ICompletionService
{
    public Dictionary<Guid, Completion> Store { get; } = new();
    public Dictionary<Guid, List<CompletionValue>> ValuesByCompletion { get; } = new();
    public Dictionary<Guid, IReadOnlyList<HeatmapCell>> HeatmapByHabit { get; } = new();
    public Dictionary<(Guid HabitId, Guid MetricId), IReadOnlyList<DailyValue>> DailySumByKey { get; } = new();
    public Dictionary<Guid, IReadOnlyList<DailyMagnitude>> MagnitudeByHabit { get; } = new();
    public Exception? NextException { get; set; }

    public Completion? LastRecord { get; private set; }
    public IReadOnlyList<CompletionValue>? LastValues { get; private set; }
    public IReadOnlyList<CompletionSet>? LastSets { get; private set; }

    public List<Guid> DeleteCalls { get; } = [];
    public List<(Guid Id, Action<Completion> Mutator)> UpdateCalls { get; } = [];

    /// <summary>Se impostato, RecordAsync attende questo task prima di registrare (salvataggio in volo).</summary>
    public Task? RecordGate { get; set; }
    public int RecordCalls { get; private set; }

    public async ValueTask<Guid> RecordAsync(
        Completion draft,
        IReadOnlyList<CompletionValue>? values = null,
        int interval = 0,
        CancellationToken ct = default)
    {
        RecordCalls++;
        if (RecordGate is { } gate) await gate.ConfigureAwait(false);
        Throw();
        if (draft.Id == Guid.Empty) draft.Id = Guid.NewGuid();
        Store[draft.Id] = draft;
        LastRecord = draft;
        LastValues = values;
        if (values is not null)
        {
            ValuesByCompletion[draft.Id] = values.ToList();
            // Come il servizio vero: ListByHabitAsync restituisce le registrazioni coi loro valori.
            draft.Values = values.ToList();
        }
        return draft.Id;
    }

    /// <summary>Come il servizio vero: una registrazione per serie, e la nota sulla prima.</summary>
    public async ValueTask<IReadOnlyList<Guid>> RecordSetsAsync(Completion draft, IReadOnlyList<CompletionSet> sets, CancellationToken ct = default)
    {
        RecordCalls++;
        if (RecordGate is { } gate) await gate.ConfigureAwait(false);
        Throw();
        LastSets = sets;
        var ids = new List<Guid>();
        foreach (var (i, set) in sets.Index())
        {
            var record = new Completion
            {
                Id = Guid.NewGuid(), HabitNodeId = draft.HabitNodeId, CompletedAt = draft.CompletedAt.AddMilliseconds(i), CompletedAtMs = draft.CompletedAtMs + i,
                IsRetroactive = draft.IsRetroactive, Label = set.Label, Notes = i == 0 ? draft.Notes : null, Values = [.. set.Values],
            };
            Store[record.Id] = record;
            ValuesByCompletion[record.Id] = [.. set.Values];
            (LastRecord, LastValues) = (i == 0 ? record : LastRecord, set.Values);
            ids.Add(record.Id);
        }
        return ids;
    }

    public ValueTask UpdateAsync(Guid id, Action<Completion> mutate, CancellationToken ct = default)
    {
        Throw();
        UpdateCalls.Add((id, mutate));
        if (Store.TryGetValue(id, out var c)) mutate(c);
        return ValueTask.CompletedTask;
    }

    public List<(Guid Id, int? DurationSeconds, TimeOnly? NewTime)> CorrectSessionCalls { get; } = [];

    /// <summary>Registra la chiamata e aggiorna solo la durata nello Store (l'ora la prova il servizio vero, in Data).</summary>
    public ValueTask CorrectSessionAsync(Guid completionId, int? durationSeconds, TimeOnly? newTime, CancellationToken ct = default)
    {
        Throw();
        CorrectSessionCalls.Add((completionId, durationSeconds, newTime));
        if (durationSeconds is { } d && Store.TryGetValue(completionId, out var c)) c.DurationSeconds = d;
        return ValueTask.CompletedTask;
    }

    /// <summary>Se valorizzato, <see cref="DeleteAsync"/> lo aspetta prima di cancellare (prove di rientro).</summary>
    public Task? DeleteGate { get; set; }

    public async ValueTask DeleteAsync(Guid id, CancellationToken ct = default)
    {
        if (DeleteGate is { } gate) await gate.ConfigureAwait(false);
        Throw();
        DeleteCalls.Add(id);
        Store.Remove(id);
        ValuesByCompletion.Remove(id);
    }

    public ValueTask<Completion?> GetAsync(Guid id, CancellationToken ct = default)
    {
        Throw();
        return new(Store.TryGetValue(id, out var c) ? c : null);
    }

    /// <summary>Se impostato, ListByHabitAsync attende questo task e poi tocca il token (WaitHandle), come un driver che lo usa.</summary>
    public Task? ListGate { get; set; }
    /// <summary>L'eccezione (es. ObjectDisposedException) lanciata toccando il token dopo il gate.</summary>
    public Exception? ListTokenFault { get; private set; }

    public async ValueTask<IReadOnlyList<Completion>> ListByHabitAsync(
        Guid habitNodeId,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null,
        int? take = null,
        CancellationToken ct = default)
    {
        if (ListGate is { } gate)
        {
            await gate.ConfigureAwait(false);
            try { _ = ct.WaitHandle; } // throws ObjectDisposedException on a disposed source
            catch (Exception ex) { ListTokenFault = ex; throw; }
        }
        Throw();
        var q = Store.Values.Where(c => c.HabitNodeId == habitNodeId);
        if (fromUtc is { } f) q = q.Where(c => c.CompletedAtMs >= f.ToUnixTimeMilliseconds());
        if (toUtc is { } t) q = q.Where(c => c.CompletedAtMs <= t.ToUnixTimeMilliseconds());
        var ordered = q.OrderByDescending(c => c.CompletedAtMs);
        IReadOnlyList<Completion> list = take is { } n
            ? ordered.Take(n).ToList()
            : ordered.ToList();
        return list;
    }

    public ValueTask<IReadOnlyList<HeatmapCell>> GetHeatmapAsync(
        Guid habitNodeId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        Throw();
        IReadOnlyList<HeatmapCell> list = HeatmapByHabit.TryGetValue(habitNodeId, out var cells)
            ? cells
            : [];
        return new(list);
    }

    public ValueTask<IReadOnlyList<DailyValue>> GetDailySumAsync(
        Guid habitNodeId,
        Guid metricDefinitionId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        Throw();
        IReadOnlyList<DailyValue> list = DailySumByKey.TryGetValue((habitNodeId, metricDefinitionId), out var rows)
            ? rows
            : [];
        return new(list);
    }

    public ValueTask<IReadOnlyList<DailyMagnitude>> GetDailyMagnitudeAsync(
        Guid habitNodeId,
        int year,
        int month,
        CancellationToken ct = default)
    {
        Throw();
        IReadOnlyList<DailyMagnitude> list = MagnitudeByHabit.TryGetValue(habitNodeId, out var rows)
            ? rows.Where(m => m.Date.Year == year && m.Date.Month == month).ToList()
            : [];
        return new(list);
    }

    private void Throw()
    {
        if (NextException is { } e) { NextException = null; throw e; }
    }
}
