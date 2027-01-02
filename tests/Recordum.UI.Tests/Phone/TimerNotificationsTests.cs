using Recordum.Core.Recordings;
using System.Diagnostics;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Onda 5, Task 8 (spec §10.4): una notifica per ogni timer che corre. Quando e quale si decide qui; la testa Android sa solo metterle
/// e toglierle.</summary>
public class TimerNotificationsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 3, 15, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Un'ora avanti rispetto a UTC: con un orologio in UTC un'ora sbagliata sembrerebbe giusta.</summary>
    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = Noon;
        public long UtcNowMs => UtcNow.ToUnixTimeMilliseconds();
        public TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(1), "t", "t");
    }

    private static ActiveTimer Timer(DateTimeOffset started, long pausedForMs = 0, DateTimeOffset? pausedAt = null) => new()
    {
        HabitNodeId = Guid.NewGuid(),
        StartedAtMs = started.ToUnixTimeMilliseconds(),
        AccumulatedPausedMs = pausedForMs,
        PausedAtMs = pausedAt?.ToUnixTimeMilliseconds(),
    };

    // ---------- che cosa dice

    [Fact]
    public void A_running_timer_counts_from_its_start_plus_the_pauses()
    {
        using var _ = TestCulture.Pin();
        var timer = Timer(Noon.AddMinutes(-40), pausedForMs: 180_000);

        var seen = TimerNotification.Of(timer, "Allenamento", "#D0603A", new Clock());

        seen.HabitNodeId.Should().Be(timer.HabitNodeId);
        seen.Title.Should().Be("Allenamento");
        seen.ColorHex.Should().Be("#D0603A");
        seen.RunsFromMs.Should().Be(Noon.AddMinutes(-37).ToUnixTimeMilliseconds(), "tre minuti di pausa non si contano");
        seen.Text.Should().Be("dalle 12:20", "l'inizio, nell'ora di chi guarda");
    }

    [Fact]
    public void A_paused_timer_is_frozen_and_has_no_chronometer()
    {
        using var _ = TestCulture.Pin();
        var clock = new Clock { UtcNow = Noon.AddHours(3) };
        var timer = Timer(Noon.AddMinutes(-20), pausedForMs: 60_000, pausedAt: Noon.AddMinutes(-6).AddSeconds(-20));

        var seen = TimerNotification.Of(timer, "Allenamento", "#D0603A", clock);

        seen.RunsFromMs.Should().BeNull("Android continuerebbe a contare");
        seen.Text.Should().Be("12:40 · in pausa", "13:40 dall'inizio alla pausa, meno un minuto già fatto");

        TimerNotification.Of(Timer(Noon.AddSeconds(-3909), pausedAt: Noon), "x", "#808080", clock).Text.Should().Be("1:05:09 · in pausa");
        TimerNotification.Of(Timer(Noon, pausedAt: Noon.AddMinutes(-5)), "x", "#808080", clock).Text
            .Should().Be("0:00 · in pausa", "l'orologio del telefono può essere stato spostato");
    }

    [Fact]
    public void The_link_brings_back_the_habit_and_nothing_else()
    {
        var habit = Guid.NewGuid();
        TimerNotification.LinkTo(habit).Should().StartWith("recordum://timer/");
        TimerNotification.HabitIn(TimerNotification.LinkTo(habit)).Should().Be(habit);

        foreach (var other in new[] { null, "", "recordum://timer/", "recordum://timer/abc", $"recordum://habit/{habit}", $"https://timer/{habit}" })
            TimerNotification.HabitIn(other).Should().BeNull("«{0}» non è un nostro indirizzo", other);
    }

    // ---------- quando

    /// <summary>La tendina delle notifiche.</summary>
    internal sealed class Tray : ITimerNotifier
    {
        private readonly Dictionary<Guid, TimerNotification> _shown = [];
        public int Asked { get; private set; }
        public bool Broken { get; set; }

        public IReadOnlyDictionary<Guid, TimerNotification> Now { get { lock (_shown) return _shown.ToDictionary(); } }

        public IReadOnlyCollection<Guid> Shown() { lock (_shown) return [.. _shown.Keys]; }

        public void Show(TimerNotification notification)
        {
            if (Broken) throw new InvalidOperationException("Android ha detto di no");
            lock (_shown) _shown[notification.HabitNodeId] = notification;
        }

        public void Remove(Guid habitNodeId) { lock (_shown) _shown.Remove(habitNodeId); }

        public void AskPermissionOnce() => Asked++;

        public void Clear() { lock (_shown) _shown.Clear(); }
    }

    /// <summary>Il servizio vero, che si può rompere o rallentare.</summary>
    private sealed class Timers(IActiveTimerService inner, Weather weather) : IActiveTimerService
    {
        public async ValueTask<IReadOnlyList<ActiveTimer>> ListActiveAsync(CancellationToken ct = default)
        {
            if (weather.Broken) throw new IOException("il database non risponde");
            var read = await inner.ListActiveAsync(ct);
            if (weather.HoldNext is { } hold) { weather.HoldNext = null; await hold.Task; }
            return read;
        }

        public ValueTask<ActiveTimer> StartAsync(Guid habitNodeId, TimerMode mode, CancellationToken ct = default) => inner.StartAsync(habitNodeId, mode, ct);
        public ValueTask PauseAsync(Guid habitNodeId, CancellationToken ct = default) => inner.PauseAsync(habitNodeId, ct);
        public ValueTask ResumeAsync(Guid habitNodeId, CancellationToken ct = default) => inner.ResumeAsync(habitNodeId, ct);
        public ValueTask<Completion> StopAsync(Guid habitNodeId, CancellationToken ct = default) => inner.StopAsync(habitNodeId, ct);
        public ValueTask<TimerStopResult> StopWithSnapshotAsync(Guid habitNodeId, CancellationToken ct = default) => inner.StopWithSnapshotAsync(habitNodeId, ct);
        public ValueTask RestoreAsync(RunningTimer snapshot, CancellationToken ct = default) => inner.RestoreAsync(snapshot, ct);
        public ValueTask<int> StopWithoutRecordingAsync(Guid habitNodeId, CancellationToken ct = default) => inner.StopWithoutRecordingAsync(habitNodeId, ct);
        public ValueTask NextSegmentAsync(Guid habitNodeId, CancellationToken ct = default) => inner.NextSegmentAsync(habitNodeId, ct);
        public ValueTask<ActiveTimer?> GetActiveAsync(Guid habitNodeId, CancellationToken ct = default) => inner.GetActiveAsync(habitNodeId, ct);
    }

    private sealed class Weather
    {
        public bool Broken { get; set; }
        public TaskCompletionSource? HoldNext { get; set; }
    }

    private sealed record Phone(PrivateDbHost Db, Tray Tray, Weather Weather, TimerNotifications Notifications)
    {
        public async Task OnTimers(Func<IActiveTimerService, ValueTask> what)
        {
            await using var scope = Db.Provider.CreateAsyncScope();
            await what(scope.ServiceProvider.GetRequiredService<IActiveTimerService>());
        }

        public async Task OnHabits(Func<IHabitNodeService, ValueTask> what)
        {
            await using var scope = Db.Provider.CreateAsyncScope();
            await what(scope.ServiceProvider.GetRequiredService<IHabitNodeService>());
        }

        public Task StartTimer(Guid habit) => OnTimers(async t => await t.StartAsync(habit, TimerMode.Session));
    }

    private static Phone NewPhone()
    {
        var tray = new Tray();
        var weather = new Weather();
        var db = new PrivateDbHost("phonetimers", s =>
        {
            s.AddRecordumPhoneShell();
            s.AddSingleton<ITimerNotifier>(tray);
            s.AddSingleton<TimerNotifications>();
            var real = s.Last(d => d.ServiceType == typeof(IActiveTimerService)).ImplementationType!;
            s.AddScoped<IActiveTimerService>(sp => new Timers((IActiveTimerService)ActivatorUtilities.CreateInstance(sp, real), weather));
        });
        return new Phone(db, tray, weather, db.Provider.GetRequiredService<TimerNotifications>());
    }

    internal static async Task<Guid> HabitAsync(PrivateDbHost db, string name)
    {
        await using var scope = db.Provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit,
            HabitType = HabitType.Counter,
            Name = name,
            Color = "#D0603A",
        });
    }

    internal static async Task UntilAsync(Func<bool> done, string what)
    {
        for (var waited = Stopwatch.StartNew(); !done() && waited.Elapsed < TimeSpan.FromSeconds(30);)
        {
            await Task.Delay(10);
            PrivateDbHost.Pump();
        }
        done().Should().BeTrue("entro 30 secondi: {0}", what);
    }

    [AvaloniaFact]
    public async Task At_the_start_the_tray_agrees_with_the_database()
    {
        var phone = NewPhone();
        var running = await HabitAsync(phone.Db, "Allenamento");
        await phone.StartTimer(running);
        var ghost = Guid.NewGuid();   // lasciata da un processo ucciso, il cui timer non c'è più
        phone.Tray.Show(new TimerNotification(ghost, "Vecchia", "", null, "#808080"));

        await phone.Notifications.StartAsync();

        phone.Tray.Now.Should().ContainSingle().Which.Value.Title.Should().Be("Allenamento");
        phone.Tray.Now[running].RunsFromMs.Should().Be(phone.Db.Clock.UtcNowMs);
    }

    [AvaloniaFact]
    public async Task It_follows_a_timer_from_start_to_stop()
    {
        using var _ = TestCulture.Pin();
        var phone = NewPhone();
        var training = await HabitAsync(phone.Db, "Allenamento");
        var reading = await HabitAsync(phone.Db, "Lettura");
        await phone.Notifications.StartAsync();
        phone.Tray.Now.Should().BeEmpty();

        await phone.StartTimer(training);
        await UntilAsync(() => phone.Tray.Now.ContainsKey(training), "partito il timer, la notifica c'è");
        await phone.StartTimer(reading);
        await UntilAsync(() => phone.Tray.Now.Count == 2, "due timer, due notifiche");

        phone.Db.Clock.Now += TimeSpan.FromMinutes(10);
        await phone.OnTimers(t => t.PauseAsync(training));
        await UntilAsync(() => phone.Tray.Now[training].RunsFromMs is null, "in pausa si ferma");
        phone.Tray.Now[training].Text.Should().Be("10:00 · in pausa");

        phone.Db.Clock.Now += TimeSpan.FromMinutes(5);
        await phone.OnTimers(t => t.ResumeAsync(training));
        await UntilAsync(() => phone.Tray.Now[training].RunsFromMs is not null, "ripresa, conta ancora");
        phone.Tray.Now[training].RunsFromMs.Should().Be(phone.Db.Clock.Now.AddMinutes(-10).ToUnixTimeMilliseconds());

        await phone.OnTimers(async t => await t.StopAsync(training));
        await UntilAsync(() => !phone.Tray.Now.ContainsKey(training), "fermato, sparisce");
        phone.Tray.Now.Should().ContainKey(reading, "l'altro corre ancora");
    }

    [AvaloniaFact]
    public async Task It_follows_the_habit_too()
    {
        var phone = NewPhone();
        var habit = await HabitAsync(phone.Db, "Allenamento");
        await phone.Notifications.StartAsync();
        await phone.StartTimer(habit);
        await UntilAsync(() => phone.Tray.Now.ContainsKey(habit), "la notifica c'è");

        await phone.OnHabits(h => h.UpdateAsync(habit, n => n.Name = "Palestra"));
        await UntilAsync(() => phone.Tray.Now[habit].Title == "Palestra", "rinominata, dice il nome nuovo");

        await phone.OnHabits(h => h.SoftDeleteAsync(habit));
        await UntilAsync(() => phone.Tray.Now.Count == 0, "nel cestino, la notifica non porterebbe da nessuna parte");

        await phone.OnHabits(h => h.RestoreAsync(habit));
        await UntilAsync(() => phone.Tray.Now.ContainsKey(habit), "ripescata, il suo timer corre ancora");
    }

    [AvaloniaFact]
    public async Task A_read_that_fails_leaves_the_tray_as_it_is()
    {
        var phone = NewPhone();
        var habit = await HabitAsync(phone.Db, "Allenamento");
        await phone.StartTimer(habit);
        await phone.Notifications.StartAsync();
        phone.Tray.Now.Should().ContainKey(habit);

        phone.Weather.Broken = true;
        await phone.Notifications.RealignAsync();
        phone.Tray.Now.Should().ContainKey(habit, "un guasto passeggero non è un timer finito");

        phone.Weather.Broken = false;
        await phone.OnTimers(async t => await t.StopAsync(habit));
        await phone.Notifications.RealignAsync();
        phone.Tray.Now.Should().BeEmpty("al giro dopo si riallinea");
    }

    [AvaloniaFact]
    public async Task A_phone_that_refuses_a_notification_does_not_stop_the_timers()
    {
        var phone = NewPhone();
        var (first, second) = (await HabitAsync(phone.Db, "Allenamento"), await HabitAsync(phone.Db, "Lettura"));
        await phone.Notifications.StartAsync();
        phone.Tray.Broken = true;
        await phone.StartTimer(first);
        await phone.StartTimer(second);
        await phone.Notifications.RealignAsync();

        phone.Tray.Broken = false;
        await phone.Notifications.RealignAsync();
        phone.Tray.Now.Keys.Should().BeEquivalentTo([first, second]);
    }

    [AvaloniaFact]
    public async Task An_older_read_never_wins_over_a_newer_one()
    {
        var phone = NewPhone();
        var habit = await HabitAsync(phone.Db, "Allenamento");
        await phone.StartTimer(habit);
        await phone.Notifications.StartAsync();

        // Il primo giro legge «corre» e si attarda; intanto il timer si ferma e parte il secondo.
        var hold = phone.Weather.HoldNext = new TaskCompletionSource();
        var slow = phone.Notifications.RealignAsync();
        await UntilAsync(() => phone.Weather.HoldNext is null, "il primo giro ha letto");
        await phone.OnTimers(async t => await t.StopAsync(habit));
        var last = phone.Notifications.RealignAsync();
        hold.SetResult();
        await Task.WhenAll(slow, last).WaitAsync(TimeSpan.FromSeconds(30));

        phone.Tray.Now.Should().BeEmpty("resterebbe la notifica di un timer fermo, fino alla prossima apertura");
    }

    [AvaloniaFact]
    public async Task The_permission_is_asked_at_the_first_timer_not_when_the_app_opens()
    {
        var phone = NewPhone();
        var (old, habit) = (await HabitAsync(phone.Db, "Vecchia"), await HabitAsync(phone.Db, "Allenamento"));
        await phone.StartTimer(old);

        await phone.Notifications.StartAsync();
        await phone.Notifications.RealignAsync();
        phone.Tray.Asked.Should().Be(0, "chi apre l'app non sta chiedendo notifiche, nemmeno con un timer di ieri");

        await phone.OnTimers(t => t.PauseAsync(old));
        phone.Tray.Asked.Should().Be(0);
        await phone.StartTimer(habit);
        await UntilAsync(() => phone.Tray.Asked == 1, "partito un timer, si chiede");
    }

    [AvaloniaFact]
    public async Task Once_let_go_it_stops_listening()
    {
        var phone = NewPhone();
        var habit = await HabitAsync(phone.Db, "Allenamento");
        await phone.Notifications.StartAsync();
        phone.Notifications.Dispose();

        await phone.StartTimer(habit);
        await Task.Delay(200);
        PrivateDbHost.Pump();
        phone.Tray.Now.Should().BeEmpty();
    }
}
