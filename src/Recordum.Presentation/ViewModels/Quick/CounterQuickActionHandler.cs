using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Quick;

/// <summary>Il tocco sulla riga di un contatore. In quest'ordine: con campi apre il foglio (anche con un timer, come
/// Allenamento: il foglio a serie); una sessione, se la testa lo chiede (<see cref="QuickActionOptions"/>), avvia o ferma
/// il timer di oggi e da un altro giorno apre il foglio; altrimenti conta uno.</summary>
public sealed class CounterQuickActionHandler(
    ICompletionService completions,
    IMetricDefinitionService metrics,
    IClock clock,
    IResetTimeResolver resetTimes,
    IHabitConfigService configs,
    IActiveTimerService timers,
    QuickActionOptions? options = null) : IQuickActionHandler
{
    private readonly QuickActionOptions _options = options ?? new QuickActionOptions();

    public HabitType HabitType => HabitType.Counter;

    public async ValueTask<QuickActionResult> ExecuteAsync(Guid habitNodeId, DateOnly? day, CancellationToken ct = default)
    {
        var list = await metrics.ListByHabitAsync(habitNodeId, ct).ConfigureAwait(false);
        if (list.Count > 0) return QuickActionResult.OpenSheetOrScreen; // con campi il +1 cieco non ha senso

        var boundary = await resetTimes.GetDayBoundaryAsync(habitNodeId, ct).ConfigureAwait(false);
        var today = boundary.Today(clock);
        var target = day ?? today;

        if (_options.SessionTimerFromHome)
        {
            var cfg = await configs.GetAsync(habitNodeId, ct).ConfigureAwait(false);
            if (cfg is { HasIntegratedTimer: true, TimerMode: { } mode })
                return target == today
                    ? await ToggleTimerAsync(habitNodeId, mode, ct).ConfigureAwait(false)
                    : QuickActionResult.OpenSheetOrScreen; // da un altro giorno non si tocca il timer di oggi
        }

        var stamp = CompletionStamp.For(boundary, clock, target);
        // Bare counter: one tap = one occurrence (no CompletionValue). Spec multivalue §4.1.
        var id = await completions.RecordAsync(new Completion
        {
            HabitNodeId = habitNodeId,
            CompletedAt = stamp.Timestamp,
            CompletedAtMs = stamp.Ms,
            IsRetroactive = stamp.IsRetroactive,
        }, ct: ct).ConfigureAwait(false);
        var count = (await CompletionDay.ListAsync(completions, habitNodeId, boundary, target, ct).ConfigureAwait(false)).Count;
        return new QuickActionResult(
            QuickActionOutcomeKind.CounterIncremented, new CompletionUndoToken(habitNodeId, id), TodayCount: count);
    }

    private async Task<QuickActionResult> ToggleTimerAsync(Guid habitNodeId, TimerMode mode, CancellationToken ct)
    {
        if (await timers.GetActiveAsync(habitNodeId, ct).ConfigureAwait(false) is null)
        {
            await timers.StartAsync(habitNodeId, mode, ct).ConfigureAwait(false);
            return new QuickActionResult(QuickActionOutcomeKind.SessionStarted); // ▶ non registra: niente da annullare
        }

        var stop = await timers.StopWithSnapshotAsync(habitNodeId, ct).ConfigureAwait(false);
        return new QuickActionResult(
            QuickActionOutcomeKind.SessionStopped,
            new CompletionUndoToken(habitNodeId, stop.Completion.Id, stop.PreviousTimer),
            DurationSeconds: stop.DurationSeconds);
    }
}
