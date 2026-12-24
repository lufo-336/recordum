// TestCulture.Pin() fissa it-IT: le etichette attese sono in italiano.
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Data.Services;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.Presentation.ViewModels.Startup;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Settings;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Impostazioni › Sicurezza sul telefono (schermi 2a e 2b), il velo di "Blocca di nuovo" e il ripasso della
/// passphrase (piano onda 4, Task 11).</summary>
public class SecurityPageTests
{
    private sealed class FakeKeys(params DeviceUnlockMode[] supported) : IDeviceKeyAccess
    {
        public DeviceUnlockMode Mode { get; set; } = DeviceUnlockMode.ScreenLock;
        public IReadOnlyList<DeviceUnlockMode> SupportedModes { get; } = supported;
        public DeviceUnlockMode? ProposedMode => null;
        public Task<DeviceUnlockMode> GetModeAsync(CancellationToken ct = default) => Task.FromResult(Mode);
        public Task SetModeAsync(DeviceUnlockMode mode, CancellationToken ct = default) { Mode = mode; return Task.CompletedTask; }
        public bool ConfirmAnswer { get; set; }
        public bool CanHideInRecents { get; set; } = true;
        public bool IsConfirmingUser => false;
        public Task<bool> ConfirmUserAsync(CancellationToken ct = default) => Task.FromResult(ConfirmAnswer);
    }

    private sealed class FakeCheck : IPassphraseCheck
    {
        public Task<bool> MatchesAsync(string passphrase, CancellationToken ct = default) =>
            Task.FromResult(passphrase == "correct horse battery staple");
    }

    private sealed record Shown(Window Window, PhoneShell Shell, PrivateDbHost Db);

    private static readonly DeviceUnlockMode[] AuthorPhone =
        [DeviceUnlockMode.ScreenLock, DeviceUnlockMode.Remembered, DeviceUnlockMode.PassphraseEachTime];

    private static PrivateDbHost NewDb(FakeKeys keys) => new("phonesecurity", s =>
    {
        s.AddRecordumPhoneShell();
        s.AddSingleton<IDeviceKeyAccess>(keys);
        s.AddSingleton<IPassphraseCheck, FakeCheck>();
    });

    private static async Task<Shown> ShowAsync(PrivateDbHost db)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var shell = new PhoneShell(home, db.Provider.GetRequiredService<TimerStatusBarViewModel>(),
            db.Provider.GetRequiredService<ISubjectScreenFactory>(), db.Provider.GetRequiredService<IServiceScopeFactory>());
        db.Provider.GetRequiredService<PhoneNavigator>().Shell = shell;
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        await home.LoadCommand.ExecuteAsync(null);
        PrivateDbHost.Pump();
        return new Shown(window, shell, db);
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var waited = Stopwatch.StartNew(); !done() && waited.Elapsed < TimeSpan.FromSeconds(30);)   // in secondi: in CI la macchina può rallentare
        {
            await Task.Delay(10);
            PrivateDbHost.Pump();
        }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Tap(Window window, Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        PrivateDbHost.Pump();
    }

    private static async Task<SecurityPage> OpenSecurityAsync(Shown s)
    {
        var page = await s.Shell.PushSettingsCategoryAsync(SettingsCategoryId.Security);
        page.Should().NotBeNull("Sicurezza si apre sul telefono");
        await page!.LoadingTask;
        await UntilAsync(() => !s.Shell.Settings.IsNavigating);
        PrivateDbHost.Pump();
        return page.GetVisualDescendants().OfType<SecurityPage>().Should().ContainSingle().Subject;
    }

    private static void AssertInside(Window window, Control c)
    {
        c.IsEffectivelyVisible.Should().BeTrue(c.Name);
        c.Bounds.Width.Should().BeGreaterThan(0, c.Name);
        var origin = c.TranslatePoint(default, window)!.Value;
        origin.X.Should().BeGreaterThanOrEqualTo(-0.5, c.Name);
        (origin.X + c.Bounds.Width).Should().BeLessThanOrEqualTo(360.5, c.Name);
    }

    [AvaloniaFact]
    public void The_phone_has_the_whole_Security_page_and_the_computer_only_how_it_opens()
    {
        // Il blocco al rientro, le app recenti e il ripasso li applica solo la testa del telefono.
        var phoneDb = NewDb(new FakeKeys(AuthorPhone));
        using (var scope = phoneDb.Provider.CreateScope())
            scope.ServiceProvider.GetRequiredService<SecuritySettingsViewModel>().ShowsWhileUsing.Should().BeTrue();

        var desktopDb = new PrivateDbHost("desktopsecurity");
        using (var scope = desktopDb.Provider.CreateScope())
            scope.ServiceProvider.GetRequiredService<SecuritySettingsViewModel>().ShowsWhileUsing.Should().BeFalse();
    }

    [AvaloniaFact]
    public void Phone_shell_registers_the_security_services()
    {
        var db = NewDb(new FakeKeys(AuthorPhone));

        db.Provider.GetRequiredService<SecurityPreferences>()
            .Should().BeSameAs(db.Provider.GetRequiredService<SecurityPreferences>(), "una sola per processo, come HomeRowsPreference");
        db.Provider.GetRequiredService<AppLockViewModel>()
            .Should().BeSameAs(db.Provider.GetRequiredService<AppLockViewModel>(), "il velo sopravvive alle activity ricreate");
        db.Provider.GetRequiredService<PassphraseReminderViewModel>().Should().NotBeNull();
        new ServiceCollection().AddRecordumPhoneShell()
            .Should().Contain(d => d.ServiceType == typeof(IPassphraseCheck));
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Security_page_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var s = await ShowAsync(NewDb(new FakeKeys(AuthorPhone)));
        try
        {
            var page = await OpenSecurityAsync(s);

            // Apertura: un'opzione per modo del telefono, quella attiva scelta.
            var options = page.GetVisualDescendants().OfType<RadioButton>()
                .Where(r => r.Name is not null && r.Name.StartsWith("Opening_", StringComparison.Ordinal)).ToList();
            options.Select(o => o.Name).Should().Equal("Opening_ScreenLock", "Opening_Remembered", "Opening_PassphraseEachTime");
            options.Single(o => o.IsChecked == true).Name.Should().Be("Opening_ScreenLock");

            // Le tre righe di "Mentre la usi"; "Cambia passphrase" compare quando si potrà cambiare.
            var relock = Named<Button>(page, "RelockRow");
            var recents = Named<ToggleSwitch>(page, "HideInRecentsToggle");
            var reminder = Named<Button>(page, "ReminderRow");
            foreach (var c in new Control[] { relock, recents, reminder })
                AssertInside(s.Window, c);
            relock.Bounds.Width.Should().BeGreaterThanOrEqualTo(300, "le righe vanno da bordo a bordo");
            relock.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Contain("Dopo 5 minuti");
            recents.IsChecked.Should().BeTrue();
            reminder.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Contain("Mai");
            Named<Control>(page, "ChangePassphraseRow").IsEffectivelyVisible.Should().BeFalse();

            // Le righe in ordine verticale: Blocca di nuovo, recenti, ripasso.
            double Top(Control c) => c.TranslatePoint(default, s.Window)!.Value.Y;
            new[] { Top(relock), Top(recents), Top(reminder) }.Should().BeInAscendingOrder();
            Top(options[^1]).Should().BeLessThan(Top(relock), "Apertura sta sopra Mentre la usi");

            ScreenshotProbeTests.Capture(s.Window, $"phone-security-{theme}");
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    [AvaloniaFact]
    public async Task Without_asking_hides_the_relock_row()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb(new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.Remembered }));
        try
        {
            var page = await OpenSecurityAsync(s);

            Named<Button>(page, "RelockRow").IsEffectivelyVisible.Should().BeFalse();
            Named<Button>(page, "ReminderRow").IsEffectivelyVisible.Should().BeTrue();
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Relock_row_opens_a_page_of_choices_and_a_choice_comes_back()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb(new FakeKeys(AuthorPhone));
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenSecurityAsync(s);
            var depth = s.Shell.Settings.StackDepth;

            Tap(s.Window, Named<Button>(page, "RelockRow"));
            await UntilAsync(() => s.Shell.Settings.StackDepth == depth + 1 && !s.Shell.Settings.IsNavigating);

            var choices = s.Shell.Settings.CurrentPage!.GetVisualDescendants().OfType<RadioButton>().ToList();
            choices.Select(c => c.Content as string ?? c.GetVisualDescendants().OfType<TextBlock>().First().Text)
                .Should().Equal("Subito", "Dopo 1 minuto", "Dopo 5 minuti", "Dopo 30 minuti", "Solo quando l'app si chiude");
            ScreenshotProbeTests.Capture(s.Window, "phone-security-relock-light");

            Tap(s.Window, choices[1]);
            await UntilAsync(() => s.Shell.Settings.StackDepth == depth && !s.Shell.Settings.IsNavigating);

            (await db.Provider.GetRequiredService<IAppSettingService>().GetAsync("inactivity_timeout_minutes")).Should().Be("1");
            Named<Button>(page, "RelockRow").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)
                .Should().Contain("Dopo 1 minuto");
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Back_from_a_choice_page_returns_to_Security()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb(new FakeKeys(AuthorPhone)));
        try
        {
            var page = await OpenSecurityAsync(s);
            var depth = s.Shell.Settings.StackDepth;
            Tap(s.Window, Named<Button>(page, "ReminderRow"));
            await UntilAsync(() => s.Shell.Settings.StackDepth == depth + 1 && !s.Shell.Settings.IsNavigating);

            s.Shell.HandleBack().Should().BeTrue();
            await UntilAsync(() => s.Shell.Settings.StackDepth == depth && !s.Shell.Settings.IsNavigating);

            s.Shell.Settings.CurrentPage.Should().BeOfType<PhoneSettingsCategoryPage>();
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
        }
    }

    private sealed class FakeSingleView
    {
        public Control? MainView { get; set; }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Coming_back_after_the_timeout_covers_everything_with_the_lock(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb(new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.PassphraseEachTime });
        await db.Provider.GetRequiredService<IAppSettingService>().SetAsync("inactivity_timeout_minutes", "1");
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            PrivateDbHost.Pump();
            window.GetVisualDescendants().OfType<LockOverlay>().Should().ContainSingle()
                .Which.IsEffectivelyVisible.Should().BeFalse("appena aperta l'app non è bloccata");

            host.NotifyPaused();
            db.Clock.Now = db.Clock.Now.AddMinutes(2);
            await host.NotifyResumedAsync();
            PrivateDbHost.Pump();

            var overlay = window.GetVisualDescendants().OfType<LockOverlay>().Should().ContainSingle().Subject;
            overlay.IsEffectivelyVisible.Should().BeTrue();
            overlay.Bounds.Width.Should().BeApproximately(360, 0.5);
            overlay.Bounds.Height.Should().BeApproximately(780, 0.5);
            Named<TextBox>(overlay, "LockPassphraseBox").IsEffectivelyVisible.Should().BeTrue();
            overlay.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Contain("Recordum è bloccato");
            ScreenshotProbeTests.Capture(window, $"phone-lock-{theme}");

            // Il velo sta sopra la cornice: il tasto Indietro non naviga la cornice sotto.
            host.Shell!.HandleBack().Should().BeFalse("bloccata, Indietro manda l'app in secondo piano");

            var vm = db.Provider.GetRequiredService<AppLockViewModel>();
            vm.Passphrase = "correct horse battery staple";
            await vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
            PrivateDbHost.Pump();
            overlay.IsEffectivelyVisible.Should().BeFalse();
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    private sealed class CountingScheduler : IBackupScheduler
    {
        private int _checks;
        public int Checks => Volatile.Read(ref _checks);
        public DateTime? NextRunUtc => null;
        public bool IsEnabled => true;

        public Task<BackupRunOutcome> RunDueAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref _checks);
            return Task.FromResult(BackupRunOutcome.NotDue);
        }

        public Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData(DeviceUnlockMode.PassphraseEachTime)]
    [InlineData(DeviceUnlockMode.ScreenLock)]
    public async Task Coming_back_checks_the_automatic_backup_once_as_soon_as_the_app_is_open(DeviceUnlockMode? locks)
    {
        // In secondo piano Android congela l'app: il controllo ogni mezz'ora non passa, quello al ritorno sì.
        using var _ = TestCulture.Pin();
        var scheduler = new CountingScheduler();
        var db = new PrivateDbHost("phoneresume", s =>
        {
            s.AddRecordumPhoneShell();
            s.AddSingleton<IDeviceKeyAccess>(new FakeKeys(AuthorPhone) { Mode = locks ?? DeviceUnlockMode.PassphraseEachTime, ConfirmAnswer = true });
            s.AddSingleton<IPassphraseCheck, FakeCheck>();
            s.AddSingleton<IBackupScheduler>(scheduler);
            s.AddSingleton(new BackupSchedulerOptions { InitialDelay = TimeSpan.FromHours(1) });   // qui si conta solo il ritorno
        });
        await db.Provider.GetRequiredService<IAppSettingService>().SetAsync("inactivity_timeout_minutes", "1");
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            AppComposition.StartBackupScheduler(db.Provider);

            host.NotifyPaused();
            db.Clock.Now = db.Clock.Now.Add(locks is null ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(2));
            await host.NotifyResumedAsync();
            if (locks == DeviceUnlockMode.PassphraseEachTime)
            {
                await Task.Delay(200);
                PrivateDbHost.Pump();
                scheduler.Checks.Should().Be(0, "prima si sblocca");
                var vm = db.Provider.GetRequiredService<AppLockViewModel>();
                vm.Passphrase = "correct horse battery staple";
                await vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
            }

            await UntilAsync(() => scheduler.Checks > 0);
            await Task.Delay(100);
            scheduler.Checks.Should().Be(1, "un backup che non riesce non si rifà due volte di fila");
        }
        finally
        {
            db.Provider.GetRequiredService<BackupSchedulerHost>().Dispose();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_lock_survives_a_rebuilt_shell()
    {
        // Review Focus 1: activity ricreata mentre il velo è su (rotazione, tema di sistema).
        using var _ = TestCulture.Pin();
        var db = NewDb(new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.PassphraseEachTime });
        await db.Provider.GetRequiredService<IAppSettingService>().SetAsync("inactivity_timeout_minutes", "0");
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            host.NotifyPaused();
            await host.NotifyResumedAsync();

            host.RebuildShell();
            PrivateDbHost.Pump();

            window.GetVisualDescendants().OfType<LockOverlay>().Should().ContainSingle()
                .Which.IsEffectivelyVisible.Should().BeTrue();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task A_due_reminder_shows_after_the_home(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb(new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.ScreenLock });
        var settings = db.Provider.GetRequiredService<IAppSettingService>();
        await settings.SetAsync("security.passphrase_reminder_days", "7");
        await settings.SetAsync("security.passphrase_reminder_last_utc",
            db.Clock.Now.AddDays(-8).ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            PrivateDbHost.Pump();

            var reminder = window.GetVisualDescendants().OfType<PassphraseReminderPage>().Should().ContainSingle().Subject;
            reminder.IsEffectivelyVisible.Should().BeTrue();
            reminder.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)
                .Should().Contain("Ti ricordi la passphrase?");
            AssertInside(window, Named<Button>(reminder, "CheckButton"));
            AssertInside(window, Named<Button>(reminder, "NotNowButton"));
            ScreenshotProbeTests.Capture(window, $"phone-reminder-{theme}");

            Tap(window, Named<Button>(reminder, "NotNowButton"));
            await UntilAsync(() => !window.GetVisualDescendants().OfType<PassphraseReminderPage>().Any(p => p.IsEffectivelyVisible));
            (await settings.GetAsync("security.passphrase_reminder_last_utc")).Should().Be(
                db.Clock.Now.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    [AvaloniaFact]
    public async Task Hide_in_recents_reaches_the_activity_at_start_and_on_change()
    {
        var db = NewDb(new FakeKeys(AuthorPhone));
        await db.Provider.GetRequiredService<IAppSettingService>().SetAsync("security.hide_in_recents", "false");
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        host.HideInRecents.Should().BeTrue("prima di aprire i dati vale la predefinita: coperte");
        var seen = new List<bool>();
        host.HideInRecentsChanged += (_, _) => seen.Add(host.HideInRecents);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            host.HideInRecents.Should().BeFalse("il valore salvato arriva dopo lo sblocco");

            await db.Provider.GetRequiredService<SecurityPreferences>().SetHideInRecentsAsync(true);

            host.HideInRecents.Should().BeTrue();
            seen.Should().Equal(false, true);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task No_reminder_when_it_is_off()
    {
        // Il parametro muto: spento (predefinito) non mostra niente anche con un ultimo controllo lontano.
        using var _ = TestCulture.Pin();
        var db = NewDb(new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.ScreenLock });
        await db.Provider.GetRequiredService<IAppSettingService>().SetAsync("security.passphrase_reminder_last_utc",
            db.Clock.Now.AddDays(-400).ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            PrivateDbHost.Pump();

            window.GetVisualDescendants().OfType<PassphraseReminderPage>().Where(p => p.IsEffectivelyVisible).Should().BeEmpty();
        }
        finally
        {
            window.Close();
        }
    }
    // ---- Correzioni del Task 11: revisione di sicurezza e review Argon, decisioni dell'autore (2026-11-30) ----

    /// <summary>Il servizio dei timer vero, tranne <c>ListActiveAsync</c> che fallisce: il caricamento della barra dei
    /// timer all'avvio della Home si rompe come in un guasto vero.</summary>
    public class FailingTimerList : System.Reflection.DispatchProxy
    {
        public IActiveTimerService? Inner { get; set; }

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name == nameof(IActiveTimerService.ListActiveAsync))
                throw new InvalidOperationException("timer list broken on purpose");
            return targetMethod.Invoke(Inner, args);
        }
    }

    [AvaloniaFact]
    public async Task The_lock_is_armed_even_when_the_home_fails_to_load()
    {
        // Revisione di sicurezza, punto 1: il velo si armava solo dopo Home e timer; un guasto lì lo lasciava spento.
        using var _ = TestCulture.Pin();
        var db = new PrivateDbHost("phonesecurity", s =>
        {
            s.AddRecordumPhoneShell();
            s.AddSingleton<IDeviceKeyAccess>(new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.PassphraseEachTime });
            s.AddSingleton<IPassphraseCheck, FakeCheck>();
            s.AddScoped<IActiveTimerService>(sp =>
            {
                var proxy = System.Reflection.DispatchProxy.Create<IActiveTimerService, FailingTimerList>();
                ((FailingTimerList)(object)proxy).Inner = ActivatorUtilities.CreateInstance<ActiveTimerService>(sp);
                return proxy;
            });
        });
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            PrivateDbHost.Pump();

            host.NotifyPaused();
            db.Clock.Now = db.Clock.Now.AddMinutes(30);
            await host.NotifyResumedAsync();

            db.Provider.GetRequiredService<AppLockViewModel>().IsLocked.Should().BeTrue("il velo non si spegne per un guasto della Home");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_veil_takes_the_focus_and_disables_what_is_under_it()
    {
        // Review Argon (MEDIA 2): sotto il velo la cornice teneva il fuoco e riceveva tastiera e Tab.
        using var _ = TestCulture.Pin();
        var db = NewDb(new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.PassphraseEachTime });
        await db.Provider.GetRequiredService<IAppSettingService>().SetAsync("inactivity_timeout_minutes", "1");
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            PrivateDbHost.Pump();
            host.Shell!.IsEffectivelyEnabled.Should().BeTrue();

            host.NotifyPaused();
            db.Clock.Now = db.Clock.Now.AddMinutes(2);
            await host.NotifyResumedAsync();
            PrivateDbHost.Pump();

            host.Shell!.IsEffectivelyEnabled.Should().BeFalse("sotto il velo niente riceve tocchi né tasti");
            var overlay = window.GetVisualDescendants().OfType<LockOverlay>().Single();
            var box = Named<TextBox>(overlay, "LockPassphraseBox");
            window.FocusManager!.GetFocusedElement().Should().BeSameAs(box, "il fuoco va al campo del velo");

            var vm = db.Provider.GetRequiredService<AppLockViewModel>();
            vm.Passphrase = "correct horse battery staple";
            await vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
            PrivateDbHost.Pump();
            host.Shell!.IsEffectivelyEnabled.Should().BeTrue();

            // Anche dopo una cornice ricostruita col velo su.
            host.NotifyPaused();
            db.Clock.Now = db.Clock.Now.AddMinutes(2);
            await host.NotifyResumedAsync();
            host.RebuildShell();
            PrivateDbHost.Pump();
            host.Shell!.IsEffectivelyEnabled.Should().BeFalse();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_refused_lowering_leaves_the_old_radio_checked()
    {
        // Review Argon (MEDIA 3) + decisione dell'autore: Senza chiedere è più debole del blocco schermo, il riquadro
        // viene annullato e la pagina deve tornare sul modo di prima.
        using var _ = TestCulture.Pin();
        var keys = new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.ScreenLock, ConfirmAnswer = false };
        var s = await ShowAsync(NewDb(keys));
        try
        {
            var page = await OpenSecurityAsync(s);
            var screenLock = Named<RadioButton>(page, "Opening_ScreenLock");
            var remembered = Named<RadioButton>(page, "Opening_Remembered");
            screenLock.IsChecked.Should().BeTrue();

            Tap(s.Window, remembered);
            await UntilAsync(() => !((SecuritySettingsViewModel)page.DataContext!).Opening.SelectCommand.IsRunning);
            PrivateDbHost.Pump();

            keys.Mode.Should().Be(DeviceUnlockMode.ScreenLock);
            screenLock.IsChecked.Should().BeTrue();
            remembered.IsChecked.Should().BeFalse();
        }
        finally
        {
            s.Window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_recents_row_follows_what_the_phone_can_do(bool can)
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb(new FakeKeys(AuthorPhone) { CanHideInRecents = can }));
        try
        {
            var page = await OpenSecurityAsync(s);

            Named<Control>(page, "HideInRecentsRow").IsEffectivelyVisible.Should().Be(can);
            Named<ToggleSwitch>(page, "HideInRecentsToggle").IsEffectivelyVisible.Should().Be(can);
        }
        finally
        {
            s.Window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Lowering_from_passphrase_every_time_opens_a_passphrase_sheet(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var keys = new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.PassphraseEachTime };
        var s = await ShowAsync(NewDb(keys));
        try
        {
            var page = await OpenSecurityAsync(s);

            Tap(s.Window, Named<RadioButton>(page, "Opening_ScreenLock"));
            await UntilAsync(() => s.Shell.Sheet.IsOpen);
            PrivateDbHost.Pump();

            var box = Named<TextBox>(s.Shell.Sheet, "ConfirmPassphraseBox");
            var submit = Named<Button>(s.Shell.Sheet, "ConfirmPassphraseButton");
            var cancel = Named<Button>(s.Shell.Sheet, "ConfirmCancelButton");
            AssertInside(s.Window, box);
            AssertInside(s.Window, submit);
            AssertInside(s.Window, cancel);
            s.Shell.Sheet.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)
                .Should().Contain("Conferma che sei tu");
            ScreenshotProbeTests.Capture(s.Window, $"phone-security-confirm-{theme}");

            box.Text = "non è questa davvero";
            Tap(s.Window, submit);
            await UntilAsync(() => Named<TextBlock>(s.Shell.Sheet, "ConfirmErrorText").IsEffectivelyVisible);
            s.Shell.Sheet.IsOpen.Should().BeTrue("sbagliata, il foglio resta");
            keys.Mode.Should().Be(DeviceUnlockMode.PassphraseEachTime);

            Named<TextBox>(s.Shell.Sheet, "ConfirmPassphraseBox").Text = "correct horse battery staple";
            Tap(s.Window, Named<Button>(s.Shell.Sheet, "ConfirmPassphraseButton"));
            await UntilAsync(() => !s.Shell.Sheet.IsOpen);

            keys.Mode.Should().Be(DeviceUnlockMode.ScreenLock);
            Named<RadioButton>(page, "Opening_ScreenLock").IsChecked.Should().BeTrue();
        }
        finally
        {
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    [AvaloniaFact]
    public async Task Closing_the_passphrase_sheet_cancels_the_change()
    {
        using var _ = TestCulture.Pin();
        var keys = new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.PassphraseEachTime };
        var s = await ShowAsync(NewDb(keys));
        try
        {
            var page = await OpenSecurityAsync(s);
            var vm = (SecuritySettingsViewModel)page.DataContext!;

            Tap(s.Window, Named<RadioButton>(page, "Opening_Remembered"));
            await UntilAsync(() => s.Shell.Sheet.IsOpen);

            s.Shell.HandleBack().Should().BeTrue("Indietro chiude il foglio");
            await UntilAsync(() => !vm.IsConfirmingPassphrase && !vm.Opening.SelectCommand.IsRunning);
            PrivateDbHost.Pump();

            keys.Mode.Should().Be(DeviceUnlockMode.PassphraseEachTime);
            Named<RadioButton>(page, "Opening_PassphraseEachTime").IsChecked.Should().BeTrue();
            Named<RadioButton>(page, "Opening_Remembered").IsChecked.Should().BeFalse();
        }
        finally
        {
            s.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_veil_cancels_an_open_passphrase_sheet()
    {
        // Review Sonnet (BASSA): il foglio della conferma restava aperto sotto il velo, col testo dentro, e un
        // controllo già partito poteva abbassare il modo a velo alzato.
        using var _ = TestCulture.Pin();
        var keys = new FakeKeys(AuthorPhone) { Mode = DeviceUnlockMode.PassphraseEachTime };
        var db = NewDb(keys);
        await db.Provider.GetRequiredService<IAppSettingService>().SetAsync("inactivity_timeout_minutes", "1");
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            PrivateDbHost.Pump();
            var page = await OpenSecurityAsync(new Shown(window, host.Shell!, db));
            var vm = (SecuritySettingsViewModel)page.DataContext!;
            Tap(window, Named<RadioButton>(page, "Opening_Remembered"));
            await UntilAsync(() => host.Shell!.Sheet.IsOpen);
            vm.ConfirmPassphrase = "half typed";

            host.NotifyPaused();
            db.Clock.Now = db.Clock.Now.AddMinutes(2);
            await host.NotifyResumedAsync();
            await UntilAsync(() => !vm.Opening.SelectCommand.IsRunning);
            PrivateDbHost.Pump();

            db.Provider.GetRequiredService<AppLockViewModel>().IsLocked.Should().BeTrue();
            host.Shell!.Sheet.IsOpen.Should().BeFalse();
            vm.IsConfirmingPassphrase.Should().BeFalse();
            vm.ConfirmPassphrase.Should().BeEmpty();
            keys.Mode.Should().Be(DeviceUnlockMode.PassphraseEachTime);
        }
        finally
        {
            window.Close();
        }
    }
}
