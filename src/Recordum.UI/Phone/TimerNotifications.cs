using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.UI.Phone;

/// <summary>Una notifica per ogni timer che corre (spec 2026-11-24, §10.4). Quando e quale lo decide questa classe; a metterle e toglierle è
/// la testa Android (<see cref="ITimerNotifier"/>).</summary>
public sealed partial class TimerNotifications(
    IServiceScopeFactory scopes,
    IEventBus events,
    IClock clock,
    ITimerNotifier notifier,
    ILogger<TimerNotifications> log) : IDisposable
{
    /// <summary>Ciò che cambia un timer, il nome o il colore della sua abitudine, o la toglie e la rimette (dal cestino: <c>habit.moved</c>).</summary>
    private static readonly EventName[] Changes =
    [
        WellKnownEvents.TimerPaused, WellKnownEvents.TimerResumed, WellKnownEvents.TimerStopped,
        WellKnownEvents.HabitUpdated, WellKnownEvents.HabitDeleted, WellKnownEvents.HabitMoved, WellKnownEvents.AppDataMerged,
    ];

    private readonly Lock _gate = new();
    private readonly List<IDisposable> _subscriptions = [];
    private Task _last = Task.CompletedTask;
    private Task? _next;
    private int _started;
    private bool _disposed;

    /// <summary>Da qui segue i timer. Riallinea anche ciò che un processo ucciso ha lasciato nella tendina.</summary>
    public Task StartAsync()
    {
        if (Interlocked.Exchange(ref _started, 1) == 0)
        {
            _subscriptions.Add(events.Subscribe(WellKnownEvents.TimerStarted, e =>
            {
                Try(notifier.AskPermissionOnce);
                _ = RealignAsync();
            }));
            foreach (var change in Changes)
                _subscriptions.Add(events.Subscribe(change, e => _ = RealignAsync()));
        }
        return RealignAsync();
    }

    /// <summary>Rilegge i timer e mette a posto la tendina. Non lancia: se la lettura non riesce, la tendina resta com'è.</summary>
    public Task RealignAsync()
    {
        lock (_gate)
        {
            if (_disposed) return Task.CompletedTask;
            // Uno alla volta e in ordine, o una lettura vecchia vincerebbe su una nuova. Un giro che non ha ancora cominciato a leggere vedrà
            // anche questo cambiamento: non se ne accoda un altro.
            if (_next is null)
            {
                var before = _last;
                _last = _next = Task.Run(() => RealignAfterAsync(before));   // SQLite è sincrono: mai sul thread dell'interfaccia
            }
            return _next;
        }
    }

    private async Task RealignAfterAsync(Task before)
    {
        await before.ConfigureAwait(false);
        lock (_gate) _next = null;
        try
        {
            var running = await ReadAsync().ConfigureAwait(false);
            foreach (var habit in notifier.Shown().Except(running.Select(r => r.HabitNodeId)))
                Try(() => notifier.Remove(habit));
            foreach (var notification in running)
                Try(() => notifier.Show(notification));
        }
#pragma warning disable CA1031 // nessuno aspetta l'esito: la notifica è un di più, il timer corre lo stesso
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailed(ex);
        }
    }

    private async Task<List<TimerNotification>> ReadAsync()
    {
        var scope = scopes.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        var timers = scope.ServiceProvider.GetRequiredService<IActiveTimerService>();
        var habits = scope.ServiceProvider.GetRequiredService<IHabitNodeService>();
        var running = new List<TimerNotification>();
        foreach (var timer in await timers.ListActiveAsync().ConfigureAwait(false))
        {
            // Nel cestino non si trova: la notifica non porterebbe da nessuna parte.
            if (await habits.GetAsync(timer.HabitNodeId).ConfigureAwait(false) is { } habit)
                running.Add(TimerNotification.Of(timer, habit.Name, habit.Color, clock));
        }
        return running;
    }

    /// <summary>Una notifica che Android rifiuta non ferma le altre.</summary>
    private void Try(Action what)
    {
        try { what(); }
#pragma warning disable CA1031 // come sopra
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailed(ex);
        }
    }

    public void Dispose()
    {
        lock (_gate) _disposed = true;
        foreach (var subscription in _subscriptions) subscription.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The timer notifications could not be updated")]
    private partial void LogFailed(Exception error);
}
