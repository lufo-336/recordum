using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Startup;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Xunit;
using static Recordum.UI.Tests.Phone.TimerNotificationsTests;

namespace Recordum.UI.Tests.Phone;

/// <summary>Il tocco sulla notifica di un timer apre la sua abitudine: anche ad app chiusa, e mai prima che chi ha in mano il telefono abbia
/// detto chi è (onda 5, Task 8; Review Focus 3).</summary>
public class PhoneOpenFromNotificationTests
{
    /// <summary>Il portachiavi con l'impronta: risponde ciò che dice la prova.</summary>
    private sealed class Keys : IDeviceKeyAccess
    {
        public bool Recognised { get; set; }
        public TaskCompletionSource<DeviceUnlockMode>? SlowMode { get; set; }
        public IReadOnlyList<DeviceUnlockMode> SupportedModes { get; } = [DeviceUnlockMode.Biometric];
        public DeviceUnlockMode? ProposedMode => DeviceUnlockMode.Biometric;
        public bool CanHideInRecents => true;
        public bool IsConfirmingUser => false;
        public Task<DeviceUnlockMode> GetModeAsync(CancellationToken ct = default) => SlowMode?.Task ?? Task.FromResult(DeviceUnlockMode.Biometric);
        public Task SetModeAsync(DeviceUnlockMode mode, CancellationToken ct = default) => Task.CompletedTask;
        public Task<bool> ConfirmUserAsync(CancellationToken ct = default) => Task.FromResult(Recognised);
    }

    private sealed class App : IDisposable
    {
        private readonly Window _window;
        public Tray Tray { get; } = new();
        public Keys Keys { get; } = new();
        public PrivateDbHost Db { get; }
        public PhoneStartupHost Host { get; }

        public App()
        {
            Control? root = null;
            Host = new PhoneStartupHost(r => root = r);
            Db = new PrivateDbHost("phonetap", s =>
            {
                s.AddRecordumPhoneShell();
                s.AddSingleton<IDeviceKeyAccess>(Keys);
                s.AddSingleton<ITimerNotifier>(Tray);
                s.AddSingleton<TimerNotifications>();
            });
            _window = new Window { Width = 360, Height = 780, Content = root };
            _window.Show();
        }

        public AppLockViewModel Lock => Db.Provider.GetRequiredService<AppLockViewModel>();

        public async Task OpenAsync()
        {
            Host.ShowMain(Db.Provider);
            await UntilAsync(() => Host.MainReady.IsCompleted, "la Home è pronta");
            PrivateDbHost.Pump();   // disegnata: una pagina che non lo è non ha animazioni
        }

        public Guid? Open => (Host.Shell?.Today.CurrentPage as PhoneHabitPage)?.HabitNodeId;

        public int Depth => Host.Shell!.Today.StackDepth;

        /// <summary>Si dà tempo a ciò che non deve succedere.</summary>
        public static async Task SettleAsync()
        {
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(10);
                PrivateDbHost.Pump();
            }
        }

        public void Dispose() => _window.Close();
    }

    [AvaloniaFact]
    public async Task With_the_app_closed_it_waits_for_the_Home_and_opens_the_habit_once()
    {
        using var app = new App();
        var habit = await HabitAsync(app.Db, "Allenamento");
        app.Host.OpenHabitWhenReady(habit);
        app.Host.OpenHabitWhenReady(habit);   // Android può consegnare lo stesso tocco due volte

        await app.OpenAsync();

        await UntilAsync(() => app.Open == habit, "si apre l'abitudine della notifica");
        await App.SettleAsync();
        app.Depth.Should().Be(2, "la Home e una pagina sola");

        await app.Host.Shell!.Today.PopAsync();
        await app.Host.NotifyResumedAsync();
        await App.SettleAsync();
        app.Open.Should().BeNull("tornati alla Home, il tocco di prima non vale più");
        app.Host.RebuildShell();
        await app.Host.NotifyResumedAsync();
        await App.SettleAsync();
        app.Open.Should().BeNull("nemmeno con una cornice nuova");
    }

    [AvaloniaFact]
    public async Task From_another_tab_it_goes_to_Today()
    {
        using var app = new App();
        var habit = await HabitAsync(app.Db, "Allenamento");
        await app.OpenAsync();
        app.Host.Shell!.Tabs.SelectedIndex = 3;
        await UntilAsync(() => ReferenceEquals(app.Host.Shell.Tabs.SelectedPage, app.Host.Shell.Settings), "si è in Impostazioni");

        app.Host.OpenHabitWhenReady(habit);

        await UntilAsync(() => app.Open == habit, "si apre l'abitudine della notifica");
        app.Host.Shell!.Tabs.SelectedPage.Should().BeSameAs(app.Host.Shell.Today);
    }

    [AvaloniaFact]
    public async Task Behind_the_lock_it_waits_until_the_person_is_recognised()
    {
        using var app = new App();
        var habit = await HabitAsync(app.Db, "Allenamento");
        await app.OpenAsync();
        await app.Db.Provider.GetRequiredService<SecurityPreferences>().SetRelockMinutesAsync(0);

        // Android consegna il tocco prima di dire all'app che è tornata davanti: a quel punto non si è ancora bloccata.
        app.Host.NotifyPaused();
        app.Host.OpenHabitWhenReady(habit);
        await App.SettleAsync();
        app.Open.Should().BeNull("se debba bloccarsi non è ancora deciso");

        await app.Host.NotifyResumedAsync();
        await App.SettleAsync();
        app.Lock.IsLocked.Should().BeTrue();
        app.Open.Should().BeNull("dietro il blocco non si apre niente");

        app.Keys.Recognised = true;
        await app.Lock.UnlockWithDeviceCommand.ExecuteAsync(null);
        await UntilAsync(() => app.Open == habit, "riconosciuta la persona, si apre l'abitudine");
        app.Depth.Should().Be(2);
    }

    [AvaloniaFact]
    public async Task Leaving_again_before_the_lock_has_decided_keeps_it_waiting()
    {
        using var app = new App();
        var habit = await HabitAsync(app.Db, "Allenamento");
        await app.OpenAsync();

        var mode = app.Keys.SlowMode = new TaskCompletionSource<DeviceUnlockMode>();
        app.Host.NotifyPaused();
        var back = app.Host.NotifyResumedAsync();
        app.Host.NotifyPaused();
        mode.SetResult(DeviceUnlockMode.Biometric);
        await back;
        app.Host.OpenHabitWhenReady(habit);
        await App.SettleAsync();
        app.Open.Should().BeNull("si è di nuovo fuori: decide il prossimo rientro");

        await app.Host.NotifyResumedAsync();
        await UntilAsync(() => app.Open == habit, "si apre l'abitudine della notifica");
    }

    [AvaloniaFact]
    public async Task While_a_page_is_moving_the_tap_is_not_lost()
    {
        using var app = new App();
        var (habit, other) = (await HabitAsync(app.Db, "Allenamento"), await HabitAsync(app.Db, "Lettura"));
        await app.OpenAsync();
        var today = app.Host.Shell!.Today;
        var arrived = new TaskCompletionSource();
        today.PageTransition = new Slide(arrived.Task);
        var opening = app.Host.Shell.PushHabitAsync(other, "Lettura", null);
        await UntilAsync(() => today.IsNavigating, "la prima pagina sta entrando");

        app.Host.OpenHabitWhenReady(habit);
        await App.SettleAsync();
        arrived.SetResult();

        await UntilAsync(() => app.Open == habit, "arrivata la prima, si apre la seconda");
        await opening;
        app.Depth.Should().Be(3);
    }

    private sealed class Slide(Task arrived) : IPageTransition
    {
        public Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken) => arrived;
    }

    [AvaloniaFact]
    public async Task Back_within_the_time_it_opens_without_asking()
    {
        using var app = new App();
        var habit = await HabitAsync(app.Db, "Allenamento");
        await app.OpenAsync();

        app.Host.NotifyPaused();
        app.Host.OpenHabitWhenReady(habit);
        await app.Host.NotifyResumedAsync();

        await UntilAsync(() => app.Open == habit, "si apre l'abitudine della notifica");
        app.Lock.IsLocked.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task It_survives_a_new_activity()
    {
        using var app = new App();
        var habit = await HabitAsync(app.Db, "Allenamento");
        await app.OpenAsync();

        app.Host.NotifyPaused();
        app.Host.RebuildShell();
        app.Host.OpenHabitWhenReady(habit);
        await app.Host.NotifyResumedAsync();

        await UntilAsync(() => app.Open == habit, "si apre nella cornice nuova");
    }

    [AvaloniaFact]
    public async Task An_open_sheet_is_closed_so_the_habit_is_not_hidden_behind_it()
    {
        using var app = new App();
        var habit = await HabitAsync(app.Db, "Allenamento");
        await app.OpenAsync();

        _ = app.Host.Shell!.Sheet.ShowAsync(new Border { Height = 120 });
        PrivateDbHost.Pump();
        app.Host.Shell.Sheet.IsOpen.Should().BeTrue();

        app.Host.OpenHabitWhenReady(habit);
        await UntilAsync(() => app.Open == habit, "si apre l'abitudine della notifica");
        app.Host.Shell.Sheet.IsOpen.Should().BeFalse("il foglio non resta davanti all'abitudine appena aperta");
    }

    [AvaloniaFact]
    public async Task Rebuilding_the_shell_while_waiting_for_a_moving_page_does_not_lose_the_tap()
    {
        using var app = new App();
        var (habit, other) = (await HabitAsync(app.Db, "Allenamento"), await HabitAsync(app.Db, "Lettura"));
        await app.OpenAsync();

        var arrived = new TaskCompletionSource();
        app.Host.Shell!.Today.PageTransition = new Slide(arrived.Task);
        _ = app.Host.Shell.PushHabitAsync(other, "Lettura", null);
        await UntilAsync(() => app.Host.Shell.Today.IsNavigating, "una pagina sta entrando nella cornice vecchia");

        app.Host.OpenHabitWhenReady(habit);
        await App.SettleAsync();
        app.Host.RebuildShell();   // dispone la cornice vecchia mentre OpenHabitAsync aspettava WaitForTodayIdleAsync
        arrived.TrySetResult();

        await UntilAsync(() => app.Open == habit, "la cornice nuova apre comunque l'abitudine toccata");
    }

    [AvaloniaFact]
    public async Task A_habit_that_is_gone_leaves_the_Home()
    {
        using var app = new App();
        var habit = await HabitAsync(app.Db, "Allenamento");
        await using (var scope = app.Db.Provider.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().SoftDeleteAsync(habit);
        await app.OpenAsync();

        app.Host.OpenHabitWhenReady(habit);
        app.Host.OpenHabitWhenReady(Guid.NewGuid());
        await App.SettleAsync();

        app.Open.Should().BeNull();
        app.Depth.Should().Be(1);
    }

    [AvaloniaFact]
    public async Task The_tray_is_put_right_when_the_Home_is_ready_and_at_every_return()
    {
        using var app = new App();
        var habit = await HabitAsync(app.Db, "Allenamento");
        await using (var scope = app.Db.Provider.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IActiveTimerService>().StartAsync(habit, TimerMode.Session);

        await app.OpenAsync();
        await UntilAsync(() => app.Tray.Now.ContainsKey(habit), "un timer di prima ha la sua notifica");

        app.Tray.Clear();   // tolta a mano, o dal telefono
        app.Host.NotifyPaused();
        await app.Host.NotifyResumedAsync();
        await UntilAsync(() => app.Tray.Now.ContainsKey(habit), "tornati nell'app, torna");
        app.Tray.Asked.Should().Be(0);
    }

    [AvaloniaFact]
    public async Task A_phone_without_notifications_opens_the_same()
    {
        Control? root = null;
        var host = new PhoneStartupHost(r => root = r);
        var db = new PrivateDbHost("phonetap-none", s => s.AddRecordumPhoneShell());
        var window = new Window { Width = 360, Height = 780, Content = root };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await UntilAsync(() => host.MainReady.IsCompleted, "la Home è pronta");
            await host.NotifyResumedAsync();
        }
        finally { window.Close(); }
    }
}
