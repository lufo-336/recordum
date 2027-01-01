using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Composition;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.ViewModels.Quick;

/// <summary>I due gesti rapidi sulla riga di un contatore: <see cref="ExecuteAsync"/> registra sempre +1
/// (aprendo il foglio/schermata se ci sono campi e non è un contatore a sessioni), mentre
/// <see cref="ToggleSessionTimerAsync"/> gestisce il ▶/■ del contatore a sessioni su oggi.</summary>
public sealed class CounterQuickActionHandler(
    ICompletionService completions,
    IMetricDefinitionService metrics,
    IClock clock,
    IResetTimeResolver resetTimes,
    IHabitConfigService configs,
    IActiveTimerService timers,
    QuickActionOptions? options = null) : IQuickActionHandler
{
    public HabitType HabitType => HabitType.Counter;

    public async ValueTask<QuickActionResult> ExecuteAsync(Guid habitNodeId, DateOnly? day, CancellationToken ct = default)
    {
        var list = await metrics.ListByHabitAsync(habitNodeId, ct: ct).ConfigureAwait(false);
        var cfg = await configs.GetAsync(habitNodeId, ct).ConfigureAwait(false);
        var isSession = SessionCounterRules.IsSessionCounter(HabitType.Counter, cfg, list);
        if (!isSession && list.Count > 0) return QuickActionResult.OpenSheetOrScreen; // con campi (non a sessioni) il +1 cieco non ha senso

        var boundary = await resetTimes.GetDayBoundaryAsync(habitNodeId, ct).ConfigureAwait(false);
        var today = boundary.Today(clock);
        var target = day ?? today;

        var stamp = CompletionStamp.For(boundary, clock, target);
        // Bare counter (or session counter +1): one tap = one occurrence (no CompletionValue, no DurationSeconds).
        var id = await completions.RecordAsync(new Completion
        {
            HabitNodeId = habitNodeId,
            CompletedAt = stamp.Timestamp,
            CompletedAtMs = stamp.Ms,
            IsRetroactive = stamp.IsRetroactive,
        }, ct: ct).ConfigureAwait(false);
        var count = (await CompletionDay.ListAsync(completions, habitNodeId, boundary, target, ct).ConfigureAwait(false)).Count;
        return new QuickActionResult(
            QuickActionOutcomeKind.CounterIncremented,
            new CompletionUndoToken(habitNodeId, id),
            TodayCount: count,
            IsRetroactive: stamp.IsRetroactive,
            Day: target);
    }

    /// <summary>▶/■ del contatore a sessioni dalla riga (TEL5-1): avvia, o ferma registrando la sessione con la sua durata.
    /// Da un giorno diverso da oggi non tocca il timer di oggi.</summary>
    public async ValueTask<QuickActionResult> ToggleSessionTimerAsync(Guid habitNodeId, DateOnly? day, CancellationToken ct = default)
    {
        _ = options; // mantenuto per compatibilità DI (telefono/desktop); ormai ▶/■ e +1 sono separati su entrambe le teste.
        var list = await metrics.ListByHabitAsync(habitNodeId, ct: ct).ConfigureAwait(false);
        var cfg = await configs.GetAsync(habitNodeId, ct).ConfigureAwait(false);
        if (!SessionCounterRules.IsSessionCounter(HabitType.Counter, cfg, list) || cfg?.TimerMode is not { } mode)
            return QuickActionResult.OpenSheetOrScreen;

        var boundary = await resetTimes.GetDayBoundaryAsync(habitNodeId, ct).ConfigureAwait(false);
        var today = boundary.Today(clock);
        var target = day ?? today;
        if (target != today) return QuickActionResult.OpenSheetOrScreen; // da un altro giorno non si tocca il timer di oggi

        return await ToggleTimerAsync(habitNodeId, mode, ct).ConfigureAwait(false);
    }

    private async Task<QuickActionResult> ToggleTimerAsync(Guid habitNodeId, TimerMode mode, CancellationToken ct)
    {
        try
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
        catch (Exception ex) when (ex is TimerAlreadyActiveException or ActiveTimerNotFoundException)
        {
            var synced = await timers.GetActiveAsync(habitNodeId, ct).ConfigureAwait(false);
            return synced is not null
                ? new QuickActionResult(QuickActionOutcomeKind.SessionStarted)
                : new QuickActionResult(QuickActionOutcomeKind.SessionStopped);
        }
    }
}
