using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Startup;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Recordum.UI.Views.Startup;
using Xunit;

namespace Recordum.UI.Tests.Phone;

public class PhoneStartupHostTests
{
    private sealed class FakeSingleView
    {
        public Control? MainView { get; set; }
    }

    [AvaloniaFact]
    public void The_constructor_puts_a_root_in_the_main_view()
    {
        var fake = new FakeSingleView();
        _ = new PhoneStartupHost(root => fake.MainView = root);
        fake.MainView.Should().NotBeNull();
    }

    [AvaloniaFact]
    public void Waiting_then_fatal_shows_the_message_and_the_log_path()
    {
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowWaiting("x");
            host.ShowFatal("boom", "/tmp/log.txt");
            Dispatcher.UIThread.RunJobs();

            var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            texts.Should().Contain("boom");
            texts.Should().Contain("/tmp/log.txt");
            window.GetVisualDescendants().OfType<SelectableTextBlock>().Should().ContainSingle(t => t.Text == "/tmp/log.txt");
            window.GetVisualDescendants().OfType<WaitingView>().Should().BeEmpty();
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Le scritte dell'aggiornamento, in italiano che è più lungo, su 360 × 780.</summary>
    [AvaloniaFact]
    public void The_update_texts_are_read_whole_on_a_phone()
    {
        using var _ = TestCulture.Pin();
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        const string log = "/data/user/0/io.github.lufo336.recordum/files/recordum.log";
        try
        {
            host.ShowWaiting(Strings.Startup_Waiting_Updating);
            Check("phone-startup-updating", Strings.Startup_Waiting_Updating);
            host.StartupFailed.Should().BeFalse("chi esce durante l'attesa non deve interrompere l'aggiornamento");

            var noSpace = string.Format(CultureInfo.CurrentCulture, Strings.Startup_Update_NoSpace, "1228,8\u00A0MB");
            host.ShowFatal(noSpace, log);
            Check("phone-startup-no-space", noSpace);
            host.StartupFailed.Should().BeTrue("chi libera spazio e riapre l'app deve poterla far ripartire");

            host.ShowFatal(Strings.Startup_Update_DiskFull, log);
            Check("phone-startup-disk-full", Strings.Startup_Update_DiskFull);

            host.ShowFatal(Strings.Startup_Update_Failed, log);
            Check("phone-startup-update-failed", Strings.Startup_Update_Failed);

            host.ShowFatal(Strings.Startup_Update_DataIsNewer, log);
            Check("phone-startup-data-is-newer", Strings.Startup_Update_DataIsNewer);
        }
        finally
        {
            window.Close();
        }

        void Check(string name, string text)
        {
            PrivateDbHost.Pump();
            ScreenshotProbeTests.Capture(window, name);
            var block = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == text);
            var bounds = new Rect(block.TranslatePoint(default, window)!.Value, block.Bounds.Size);
            bounds.Width.Should().BeGreaterThan(0);
            new Rect(0, 0, 360, 780).Contains(bounds).Should().BeTrue("{0} esce dallo schermo: {1}", name, bounds);
            block.TextLayout.TextLines.Should().OnlyContain(line => !line.HasCollapsed && line.Width <= bounds.Width + 1);
        }
    }

    /// <summary>Sul telefono la cartella dei backup non si apre: si dice di tenere il backup salvato fuori. «Chiudi» lascia l'app, e riaprendola si rifà la domanda.</summary>
    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task The_question_about_trial_data_is_read_whole_and_both_answers_arrive(string theme)
    {
        using var _ = TestCulture.Pin();
        foreach (var setAside in new[] { true, false })
        {
            var fake = new FakeSingleView();
            var host = new PhoneStartupHost(root => fake.MainView = root);
            var closed = 0;
            host.CloseRequested += (_, _) => closed++;
            var window = new Window { Width = 360, Height = 780, Content = fake.MainView, RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light };
            window.Show();
            try
            {
                var answer = host.AskAboutTrialArchiveAsync(new TrialArchiveViewModel("/data/user/0/io.github.lufo336.recordum/files/backups"));
                PrivateDbHost.Pump();
                if (setAside) ScreenshotProbeTests.Capture(window, $"phone-startup-trial-{theme.ToLowerInvariant()}");
                window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should()
                    .Contain([Strings.Startup_Trial_Message, Strings.Startup_Trial_WherePhone]);
                var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.Name is "SetAsideButton" or "CloseButton").ToList();
                buttons.Should().HaveCount(2).And.OnlyContain(b => new Rect(0, 0, 360, 780).Contains(new Rect(b.TranslatePoint(default, window)!.Value, b.Bounds.Size)));

                buttons.Single(b => b.Name == (setAside ? "SetAsideButton" : "CloseButton")).Command!.Execute(null);

                (await answer.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).Should().Be(setAside);
                (closed, host.StartupFailed).Should().Be(setAside ? (0, false) : (1, true));
            }
            finally { window.Close(); }
        }
    }

    [AvaloniaFact]
    public void Fatal_copy_details_invokes_head_callback_even_without_a_DI_container()
    {
        var fake = new FakeSingleView();
        var head = new FakeAppHead { CopyToClipboardHandler = _ => Task.FromResult(true) };
        var host = new PhoneStartupHost(root => fake.MainView = root, head.CopyToClipboardAsync);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowFatal("boom", "/tmp/log.txt");
            Dispatcher.UIThread.RunJobs();

            var copyButton = window.GetVisualDescendants().OfType<Button>()
                .Single(b => Equals(b.Content, Strings.Startup_CopyDetails));
            copyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PrivateDbHost.Pump();

            head.CopiedToClipboard.Should().ContainSingle().Which.Should().Be($"boom{Environment.NewLine}/tmp/log.txt");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Fatal_copy_details_falls_back_cleanly_when_head_callback_returns_false()
    {
        var fake = new FakeSingleView();
        var head = new FakeAppHead();
        var host = new PhoneStartupHost(root => fake.MainView = root, head.CopyToClipboardAsync);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowFatal("boom", null);
            Dispatcher.UIThread.RunJobs();

            var copyButton = window.GetVisualDescendants().OfType<Button>()
                .Single(b => Equals(b.Content, Strings.Startup_CopyDetails));
            copyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PrivateDbHost.Pump();

            head.CopiedToClipboard.Should().ContainSingle().Which.Should().Be("boom");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ShowMain_puts_the_home_view_in_the_main_view()
    {
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var db = new PrivateDbHost("phonehost", s => s.AddRecordumPhoneShell());
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            PrivateDbHost.Pump();

            var home = window.GetVisualDescendants().OfType<HomeView>().Should().ContainSingle().Subject;
            home.DataContext.Should().BeOfType<HomeViewModel>();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ShowMain_exposes_Services_and_raises_MainServicesReady_once_with_the_same_provider()
    {
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        host.Services.Should().BeNull();

        var received = new List<IServiceProvider>();
        host.MainServicesReady += (_, sp) => received.Add(sp);

        var db = new PrivateDbHost("phonehost-services", s => s.AddRecordumPhoneShell());
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            PrivateDbHost.Pump();

            host.Services.Should().BeSameAs(db.Provider);
            received.Should().ContainSingle().Which.Should().BeSameAs(db.Provider);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RebuildShell_after_home_gives_a_new_shell_on_Today_with_the_same_HomeViewModel()
    {
        // Review Focus 1 / sonda 1: un'activity nuova vuole una cornice nuova (la vecchia riattaccata non disegna),
        // costruita dagli stessi servizi e dallo stesso ViewModel, senza una seconda inizializzazione.
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var db = new PrivateDbHost("phonehost", s => s.AddRecordumPhoneShell());
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            PrivateDbHost.Pump();
            var first = host.Shell.Should().NotBeNull().And.Subject.As<PhoneShell>();
            first.Tabs.SelectedIndex = 3;
            var home = first.DataContext;

            host.RebuildShell();
            PrivateDbHost.Pump();

            var second = host.Shell!;
            second.Should().NotBeSameAs(first);
            second.Tabs.SelectedPage.Should().BeSameAs(second.Today);
            second.DataContext.Should().BeOfType<HomeViewModel>().And.BeSameAs(home);
            first.DataContext.Should().BeNull("la cornice vecchia non tiene viva la Home");
            window.GetVisualDescendants().OfType<PhoneShell>().Should().ContainSingle().Which.Should().BeSameAs(second);
            db.Provider.GetRequiredService<PhoneNavigator>().Shell.Should().BeSameAs(second);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RebuildShell_before_home_does_nothing()
    {
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowWaiting("x");
            host.RebuildShell();
            Dispatcher.UIThread.RunJobs();

            host.Shell.Should().BeNull();
            window.GetVisualDescendants().OfType<WaitingView>().Should().ContainSingle();
        }
        finally
        {
            window.Close();
        }
    }

    [Theory]
    [InlineData(780, true, 497, 283, 283)]
    [InlineData(780, false, 497, 283, 0)]
    [InlineData(780, true, 780, 0, 0)]
    [InlineData(780, true, 820, 100, 0)]
    public void Keyboard_inset_computes_covered_height_from_window_coordinates(
        double viewHeight, bool open, double top, double height, double expected)
    {
        var state = open ? InputPaneState.Open : InputPaneState.Closed;
        KeyboardInsetTracker.ComputeInset(viewHeight, state, new Rect(0, top, 360, height)).Should().Be(expected);
    }

    [AvaloniaFact]
    public async Task UnlockAsync_puts_UnlockView_in_a_ScrollViewer_and_applies_keyboard_margin()
    {
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var vm = new UnlockViewModel(new StubUnlockService(), DbUnlockState.NeedsCreation, canRememberOnDevice: false, storedKeyRejected: false);
        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        var unlockTask = host.UnlockAsync(vm);
        try
        {
            PrivateDbHost.Pump();
            var navHost = window.GetVisualDescendants().OfType<PageNavigationHost>().Should().ContainSingle().Subject;
            var view = window.GetVisualDescendants().OfType<UnlockView>().Should().ContainSingle().Subject;
            var scroll = view.Content.Should().BeOfType<ScrollViewer>().Subject;
            scroll.HorizontalScrollBarVisibility.Should().Be(ScrollBarVisibility.Disabled);
            scroll.VerticalScrollBarVisibility.Should().Be(ScrollBarVisibility.Auto);

            host.ApplyKeyboardInsetForTest(InputPaneState.Open, new Rect(0, 497, 360, 283));
            PrivateDbHost.Pump();

            navHost.Margin.Bottom.Should().Be(283);
            scroll.Viewport.Height.Should().BeLessThanOrEqualTo(497);

            host.ApplyKeyboardInsetForTest(InputPaneState.Closed, default);
            PrivateDbHost.Pump();
            navHost.Margin.Bottom.Should().Be(0);

            // Cambio di contenuto: l'iscrizione sullo sblocco si sgancia e non tocca più il vecchio controllo.
            host.ShowWaiting("x");
            host.ApplyKeyboardInsetForTest(InputPaneState.Open, new Rect(0, 497, 360, 283));
            PrivateDbHost.Pump();
            navHost.Margin.Bottom.Should().Be(0);
        }
        finally
        {
            vm.Cancel();
            try { await unlockTask; } catch (OperationCanceledException) { }
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ShowMain_applies_keyboard_margin_to_LockOverlay_and_PassphraseReminderPage_and_detaches_on_rebuild()
    {
        var fake = new FakeSingleView();
        var host = new PhoneStartupHost(root => fake.MainView = root);
        var db = new PrivateDbHost("phonehost-kb", s =>
        {
            s.AddRecordumPhoneShell();
            s.AddSingleton<IDeviceKeyAccess>(new StubDeviceKeyAccess());
        });
        var prefs = db.Provider.GetRequiredService<SecurityPreferences>();
        await prefs.SetReminderDaysAsync(7);
        db.Clock.Now += TimeSpan.FromDays(8);

        var window = new Window { Width = 360, Height = 780, Content = fake.MainView };
        window.Show();
        try
        {
            host.ShowMain(db.Provider);
            await host.MainReady;
            db.Provider.GetRequiredService<AppLockViewModel>().IsLocked = true;
            PrivateDbHost.Pump();

            var overlay = window.GetVisualDescendants().OfType<LockOverlay>().Should().ContainSingle().Subject;
            var reminder = window.GetVisualDescendants().OfType<PassphraseReminderPage>().Should().ContainSingle().Subject;

            host.ApplyKeyboardInsetForTest(InputPaneState.Open, new Rect(0, 497, 360, 283));
            PrivateDbHost.Pump();
            overlay.Padding.Bottom.Should().Be(283);
            reminder.Padding.Bottom.Should().Be(283);

            host.ApplyKeyboardInsetForTest(InputPaneState.Closed, default);
            PrivateDbHost.Pump();
            overlay.Padding.Bottom.Should().Be(0);
            reminder.Padding.Bottom.Should().Be(0);

            // RebuildShell sgancia i vecchi controlli e aggancia quelli nuovi.
            host.RebuildShell();
            PrivateDbHost.Pump();
            host.ApplyKeyboardInsetForTest(InputPaneState.Open, new Rect(0, 497, 360, 283));
            PrivateDbHost.Pump();

            overlay.Padding.Bottom.Should().Be(0);
            reminder.Padding.Bottom.Should().Be(0);
            var newOverlay = window.GetVisualDescendants().OfType<LockOverlay>().Should().ContainSingle().Subject;
            var newReminder = window.GetVisualDescendants().OfType<PassphraseReminderPage>().Should().ContainSingle().Subject;
            newOverlay.Should().NotBeSameAs(overlay);
            newReminder.Should().NotBeSameAs(reminder);
            newOverlay.Padding.Bottom.Should().Be(283);
            newReminder.Padding.Bottom.Should().Be(283);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void UnlockView_in_UnlockWindow_sizes_to_content_without_vertical_overflow()
    {
        var vm = new UnlockViewModel(new StubUnlockService(), DbUnlockState.NeedsCreation, canRememberOnDevice: false, storedKeyRejected: false);
        var window = new UnlockWindow(vm);
        window.Show();
        try
        {
            PrivateDbHost.Pump();
            var view = window.GetVisualDescendants().OfType<UnlockView>().Should().ContainSingle().Subject;
            var scroll = view.Content.Should().BeOfType<ScrollViewer>().Subject;
            scroll.Extent.Height.Should().BeLessThanOrEqualTo(scroll.Viewport.Height + 1);
        }
        finally
        {
            vm.Cancel();
            window.Close();
        }
    }

    private sealed class StubUnlockService : IDbUnlockService
    {
        public bool CanRememberOnDevice => false;
        public OrphanReconciliation ReconcileOrphans() => OrphanReconciliation.None;
        public DbUnlockState DetectState() => DbUnlockState.NeedsCreation;
        public Task<UnlockResult> UnlockAsync(DbUnlockState state, string passphrase, RememberChoice remember, CancellationToken ct = default) =>
            Task.FromResult(new UnlockResult(UnlockOutcome.Failed, null));
        public Task<StoredKeyResult> TryUnlockWithStoredKeyAsync(CancellationToken ct = default) =>
            Task.FromResult(new StoredKeyResult(StoredKeyOutcome.NoStoredKey, null));
    }

    private sealed class StubDeviceKeyAccess : IDeviceKeyAccess
    {
        public IReadOnlyList<DeviceUnlockMode> SupportedModes { get; } = [DeviceUnlockMode.Biometric, DeviceUnlockMode.PassphraseEachTime];
        public DeviceUnlockMode? ProposedMode => DeviceUnlockMode.Biometric;
        public bool CanHideInRecents => true;
        public bool IsConfirmingUser => false;
        public Task<DeviceUnlockMode> GetModeAsync(CancellationToken ct = default) => Task.FromResult(DeviceUnlockMode.Biometric);
        public Task SetModeAsync(DeviceUnlockMode mode, CancellationToken ct = default) => Task.CompletedTask;
        public Task<bool> ConfirmUserAsync(CancellationToken ct = default) => Task.FromResult(false);
    }
}
