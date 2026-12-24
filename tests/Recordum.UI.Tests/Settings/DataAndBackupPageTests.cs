using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Core.Models;
using Recordum.Data.Backup;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.UI.Services;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Settings;
using Xunit;

namespace Recordum.UI.Tests.Settings;

public class DataAndBackupPageTests
{
    private sealed class FakeSecrets(bool dbKey) : ISecretStore
    {
        public bool DbKeyPresent { get; private set; } = dbKey;
        public bool IsAvailable => true;
        public string? TryRead(SecretKind kind) => kind == SecretKind.DbKey && DbKeyPresent ? "k" : null;
        public void Write(SecretKind kind, string value) { }
        public void Delete(SecretKind kind) { if (kind == SecretKind.DbKey) DbKeyPresent = false; }
    }

    private sealed class YesDialog(bool answer) : IConfirmationDialog
    {
        public Task<bool> ConfirmAsync(string title, string message, string confirmLabel) => Task.FromResult(answer);
    }

    private sealed class FixedFolder(string? path) : IFolderPicker
    {
        public bool IsAvailable => true;
        public Task<string?> PickFolderAsync(string? initialFolder) => Task.FromResult(path);
    }

    private sealed class RecordingOpener : IFolderOpener
    {
        public bool IsAvailable => true;
        public readonly List<string> Opened = [];
        public Task OpenAsync(string folder) { Opened.Add(folder); return Task.CompletedTask; }
    }

    private sealed class MemoryKeys(string? key = null) : IAutoBackupKeyStore
    {
        public string? Key { get; private set; } = key;
        public bool HasKey() => Key is not null;
        public void WriteKey(string passphrase) => Key = passphrase;
        public void DeleteKey() => Key = null;
        public string? ReadKey() => Key;
    }

    /// <summary>La cartella dei backup, ma lenta a rispondere (disco di rete): aspetta <see cref="Ready"/>.</summary>
    private sealed class SlowFolder(IAutoBackupDestination folder) : IAutoBackupDestination
    {
        public TaskCompletionSource Asked { get; } = new();
        public TaskCompletionSource Ready { get; } = new();

        public async Task<AutoBackupPlace?> NextAsync(CancellationToken ct = default)
        {
            Asked.TrySetResult();
            await Ready.Task.ConfigureAwait(false);
            return await folder.NextAsync(ct).ConfigureAwait(false);
        }
    }

    private sealed class RecordingLauncher : ISettingsWindowLauncher
    {
        public int Shown;
        public Task ShowAsync(SettingsCategoryId? initialCategory = null) { Shown++; return Task.CompletedTask; }
    }

    private static PrivateDbHost NewHost(string name, FakeSecrets? secrets = null, Action<IServiceCollection>? more = null) =>
        new(name, s =>
        {
            if (secrets is not null) s.AddSingleton<ISecretStore>(secrets);
            s.AddSingleton<IConfirmationDialog>(new YesDialog(true));
            more?.Invoke(s);
        });

    private static async Task<(SettingsWindow Window, DataAndBackupPageViewModel Vm)> OpenAsync(
        IServiceProvider services, ThemeVariant? variant = null, double width = 640)
    {
        var (window, _) = await SettingsHarness.OpenAsync(services, SettingsCategoryId.Backup, variant, width);
        return (window, (DataAndBackupPageViewModel)SettingsHarness.ViewModel(window).Page!);
    }

    private static T Find<T>(Window w, string name) where T : Control =>
        w.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaFact]
    public async Task Page_shows_the_automatic_backup_the_three_commands_and_the_history()
    {
        var host = NewHost("set-parts", new FakeSecrets(true));
        await using var scope = host.Provider.CreateAsyncScope();
        var (window, _) = await OpenAsync(scope.ServiceProvider);
        try
        {
            Find<ToggleSwitch>(window, "EnabledBox").IsVisible.Should().BeTrue();
            Find<Button>(window, "BackupNowButton").IsVisible.Should().BeTrue();
            Find<Button>(window, "RestoreButton").IsVisible.Should().BeTrue();
            Find<Button>(window, "ExportAllButton").IsEffectivelyVisible.Should().BeTrue();
            Find<ItemsControl>(window, "HistoryList").IsVisible.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Switched_off_it_hides_its_choices_and_on_without_a_passphrase_it_warns()
    {
        var host = NewHost("set-warn", more: s => s.AddSingleton<IAutoBackupKeyStore>(new MemoryKeys()));
        await using var scope = host.Provider.CreateAsyncScope();
        var (window, vm) = await OpenAsync(scope.ServiceProvider);
        try
        {
            var toggle = Find<ToggleSwitch>(window, "EnabledBox");
            toggle.IsChecked = false;
            PrivateDbHost.Pump();
            Find<Border>(window, "OffWarning").IsEffectivelyVisible.Should().BeFalse();
            Find<TextBox>(window, "FrequencyBox").IsEffectivelyVisible.Should().BeFalse();

            toggle.IsChecked = true;
            PrivateDbHost.Pump();
            Find<Border>(window, "OffWarning").IsEffectivelyVisible.Should().BeTrue();
            Find<TextBlock>(window, "OffWarningText").Text.Should().Be(Recordum.Presentation.Resources.Strings.Backup_Settings_InertWarning);
            Find<TextBox>(window, "FrequencyBox").IsEffectivelyVisible.Should().BeTrue();
            Find<Recordum.UI.Controls.SettingRow>(window, "TryRow").IsEffectivelyVisible.Should().BeFalse("senza passphrase non può riuscire");

            await vm.Settings.PendingWrite;
            (await scope.ServiceProvider.GetRequiredService<IAppSettingService>().GetAsync("backup.auto.enabled")).Should().Be("true");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_number_is_saved_when_leaving_its_field_and_an_empty_one_goes_back()
    {
        var host = NewHost("set-numbers");
        await using var scope = host.Provider.CreateAsyncScope();
        var (window, vm) = await OpenAsync(scope.ServiceProvider);
        try
        {
            var settings = scope.ServiceProvider.GetRequiredService<IAppSettingService>();
            var days = Find<TextBox>(window, "FrequencyBox");
            var keep = Find<TextBox>(window, "RetentionBox");
            days.Focus();
            days.Text = "14";
            (await settings.GetAsync("backup.auto.frequency_days")).Should().Be("7", "sta ancora scrivendo");
            keep.Focus();
            PrivateDbHost.Pump();
            await vm.Settings.PendingWrite;
            (await settings.GetAsync("backup.auto.frequency_days")).Should().Be("14");

            keep.Text = string.Empty;
            days.Focus();
            PrivateDbHost.Pump();
            keep.Text.Should().Be("8", "vuoto non è una scelta");
            days.Text = "9999";
            keep.Focus();
            PrivateDbHost.Pump();
            days.Text.Should().Be("365");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Setting_the_passphrase_happens_in_its_own_window_and_the_page_follows()
    {
        var keys = new MemoryKeys();
        var host = NewHost("set-pass", more: s => s.AddSingleton<IAutoBackupKeyStore>(keys));
        await using var scope = host.Provider.CreateAsyncScope();
        var (window, vm) = await OpenAsync(scope.ServiceProvider);
        Window? dialog = null;
        ((AvaloniaBackupDialogLauncher)scope.ServiceProvider.GetRequiredService<IBackupDialogLauncher>()).WindowCreatedForTests += w => dialog = w;
        try
        {
            var button = Find<Button>(window, "PassphraseButton");
            button.Content.Should().Be(Recordum.Presentation.Resources.Strings.Backup_Settings_Passphrase_Set);
            var setting = vm.Settings.SetPassphraseCommand.ExecuteAsync(null);
            await SettingsHarness.WaitAsync(() => dialog is { IsVisible: true });

            Find<TextBox>(dialog!, "PassphraseBox").Text = "correct horse battery";
            Find<TextBox>(dialog!, "ConfirmBox").Text = "correct horse battery";
            PrivateDbHost.Pump();
            var save = Find<Button>(dialog!, "SaveButton");
            save.IsEffectivelyEnabled.Should().BeTrue();
            save.Command!.Execute(null);
            await SettingsHarness.WaitAsync(() => setting.IsCompleted);

            dialog!.IsVisible.Should().BeFalse("salvata: la finestrella si chiude da sola");
            keys.Key.Should().Be("correct horse battery");
            button.Content.Should().Be(Recordum.Presentation.Resources.Strings.Backup_Settings_Passphrase_Change);
            Find<Border>(window, "OffWarning").IsEffectivelyVisible.Should().BeFalse();
            Find<Button>(window, "TryButton").IsEffectivelyVisible.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Trying_makes_a_real_backup_that_shows_up_in_the_history()
    {
        var host = NewHost("set-try", more: s => s.AddSingleton<IAutoBackupKeyStore>(new MemoryKeys("correct horse battery")));
        await using var scope = host.Provider.CreateAsyncScope();
        var (window, vm) = await OpenAsync(scope.ServiceProvider);
        try
        {
            Find<TextBlock>(window, "HistoryEmpty").IsEffectivelyVisible.Should().BeTrue();
            Find<Button>(window, "TryButton").Command!.Execute(null);
            await SettingsHarness.WaitAsync(() => vm.History.Rows.Count == 1);

            var row = vm.History.Rows[0];
            File.Exists(row.Path).Should().BeTrue();
            row.Kind.Should().Be("Auto");
            Find<TextBlock>(window, "HistoryEmpty").IsEffectivelyVisible.Should().BeFalse();
            Find<Recordum.UI.Controls.SettingRow>(window, "TryRow").Hint.Should().Be(Recordum.Presentation.Resources.Strings.Backup_Settings_TestCreated);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Closing_the_window_while_it_tries_does_not_spoil_the_backup()
    {
        var host = NewHost("set-try-close", more: s =>
        {
            s.AddSingleton<IAutoBackupKeyStore>(new MemoryKeys("correct horse battery"));
            s.AddSingleton<IAutoBackupDestination>(sp => new SlowFolder(ActivatorUtilities.CreateInstance<FolderBackupDestination>(sp)));
        });
        var folder = (SlowFolder)host.Provider.GetRequiredService<IAutoBackupDestination>();
        var (window, shown) = await SettingsHarness.OpenAsync(host.Provider, SettingsCategoryId.Backup);
        try
        {
            Find<Button>(window, "TryButton").Command!.Execute(null);
            await SettingsHarness.WaitAsync(() => folder.Asked.Task.IsCompleted);

            await SettingsHarness.CloseAsync(window, shown);
            folder.Ready.SetResult();
            using (await host.Provider.GetRequiredService<AutoBackupGate>().EnterAsync()) { }   // il giro è finito
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(10);
                PrivateDbHost.Pump();   // un'eccezione della finestra già chiusa uscirebbe qui, e chiuderebbe l'app
            }

            await using var scope = host.Provider.CreateAsyncScope();
            var settings = scope.ServiceProvider.GetRequiredService<IAppSettingService>();
            (await settings.GetAsync(BackupScheduler.LastErrorKey)).Should().BeNullOrEmpty("il backup è riuscito");
            File.Exists((await scope.ServiceProvider.GetRequiredService<IBackupLogService>().ListAsync()).Should().ContainSingle().Which.Path)
                .Should().BeTrue();
        }
        finally
        {
            folder.Ready.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Folder_row_has_a_named_browse_button_that_fills_the_field_and_a_default_folder_hint()
    {
        var host = NewHost("set-browse", new FakeSecrets(false), s => s.AddSingleton<IFolderPicker>(new FixedFolder("/data/mine")));
        await using var scope = host.Provider.CreateAsyncScope();
        var (window, vm) = await OpenAsync(scope.ServiceProvider);
        try
        {
            var button = Find<Button>(window, "BrowseFolderButton");
            button.IsEffectivelyVisible.Should().BeTrue();
            AutomationProperties.GetName(button).Should().Be(Recordum.Presentation.Resources.Strings.Backup_Settings_Browse);
            var box = Find<TextBox>(window, "FolderBox");
            box.PlaceholderText.Should().NotBeNullOrEmpty().And.Be(vm.Settings.DefaultFolder);
            box.IsReadOnly.Should().BeFalse();

            button.Command!.Execute(null);
            PrivateDbHost.Pump();
            box.Text.Should().Be("/data/mine");
            vm.Settings.Folder.Should().Be("/data/mine");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task History_row_has_a_named_open_folder_button_that_opens_the_backup_folder()
    {
        var opener = new RecordingOpener();
        var host = NewHost("set-open", new FakeSecrets(false), s => s.AddSingleton<IFolderOpener>(opener));
        await using var scope = host.Provider.CreateAsyncScope();
        var dir = scope.ServiceProvider.GetRequiredService<IBackupStoragePaths>().BackupsDirectory;
        Directory.CreateDirectory(dir);
        await scope.ServiceProvider.GetRequiredService<IBackupLogService>().RecordAsync(new BackupLog
        {
            Id = Guid.NewGuid(), CreatedAt = new DateTime(2026, 10, 19, 12, 0, 0, DateTimeKind.Utc), Kind = "Manual",
            Path = Path.Combine(dir, "a.recbak"), SizeBytes = 1, SchemaVersion = "2.19", AppVersion = "1.0.0",
        });
        var (window, vm) = await OpenAsync(scope.ServiceProvider);
        try
        {
            var button = Find<Button>(window, "OpenFolderButton");
            button.IsEffectivelyVisible.Should().BeTrue();
            AutomationProperties.GetName(button).Should().Be(Recordum.Presentation.Resources.Strings.Backup_History_OpenFolder);

            button.Command!.Execute(button.CommandParameter);
            PrivateDbHost.Pump();
            opener.Opened.Should().ContainSingle().Which.Should().Be(dir);

            // Il binding cercava i comandi su BackupHistoryViewModel, ma il DataContext dell'ItemsControl è la pagina:
            // anche "Elimina" aveva un comando null e non faceva niente.
            var delete = Find<Button>(window, "DeleteBackupButton");
            delete.Command!.Execute(delete.CommandParameter);
            PrivateDbHost.Pump();
            vm.History.Rows.Should().BeEmpty();
        }
        finally { window.Close(); }
    }

    /// <summary>Con un backup al giorno l'elenco è lungo: chi preme in fondo non vedeva la risposta, che sta in cima all'elenco.</summary>
    [AvaloniaFact]
    public async Task What_did_not_work_at_the_end_of_a_long_history_is_brought_into_sight()
    {
        using var _ = TestCulture.Pin();
        var host = NewHost("set-long", more: s => s.AddSingleton<IFolderOpener>(new RecordingOpener()));
        await using var scope = host.Provider.CreateAsyncScope();
        var gone = Path.Combine(scope.ServiceProvider.GetRequiredService<IBackupStoragePaths>().BackupsDirectory, "tolta");
        for (var i = 0; i < 25; i++)
            await scope.ServiceProvider.GetRequiredService<IBackupLogService>().RecordAsync(new BackupLog
            {
                Id = Guid.NewGuid(), Kind = "Auto", Path = Path.Combine(gone, $"auto-{i}.recbak"), SizeBytes = 1, SchemaVersion = "2.23", AppVersion = "1.0.0",
            });
        var (window, vm) = await OpenAsync(scope.ServiceProvider);
        try
        {
            await SettingsHarness.WaitAsync(() => vm.History.Rows.Count == 25);
            window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "PageScroll").ScrollToEnd();
            PrivateDbHost.Pump();
            var message = Find<TextBlock>(window, "HistoryMessage");

            for (var again = 0; again < 2; again++)
            {
                await vm.History.OpenFolderCommand.ExecuteAsync(vm.History.Rows[^1]);
                for (var i = 0; i < 3; i++) PrivateDbHost.Pump();
                message.IsEffectivelyVisible.Should().BeTrue();
                message.TranslatePoint(default, window)!.Value.Y.Should().BeInRange(1, window.ClientSize.Height - message.Bounds.Height, "volta {0}", again + 1);
                window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "PageScroll").ScrollToEnd();
                PrivateDbHost.Pump();
            }
        }
        finally { window.Close(); }
    }

    private static async Task SeedHistoryAsync(IServiceProvider services, PrivateDbHost host)
    {
        // TimestampInterceptor stampiglia CreatedAt con l'orologio: la data si dà spostandolo.
        var folder = services.GetRequiredService<IBackupStoragePaths>().BackupsDirectory;
        Directory.CreateDirectory(folder);
        foreach (var (day, kind, bytes) in new[] { (1, "Auto", 2_310_144L), (8, "Auto", 2_416_640L), (11, "Manual", 2_466_000L) })
        {
            host.Clock.Now = new DateTimeOffset(2026, 3, day, 20, 15, 0, TimeSpan.Zero);
            await services.GetRequiredService<IBackupLogService>().RecordAsync(new BackupLog
            {
                Id = Guid.NewGuid(), Kind = kind, Path = Path.Combine(folder, $"{kind.ToLowerInvariant()}-202603{day:00}-201500.recbak"),
                SizeBytes = bytes, SchemaVersion = "2.21", AppVersion = "1.0.0",
            });
        }
        host.Clock.Now = new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero);
    }

    [AvaloniaTheory]
    [InlineData("Light", false)]
    [InlineData("Dark", false)]
    [InlineData("Light", true)]
    public async Task At_the_smallest_size_no_visible_control_leaves_the_window(string variant, bool full)
    {
        using var _ = TestCulture.Pin();
        var host = NewHost("set-fit-" + variant, more: s => s.AddSingleton<IAutoBackupKeyStore>(new MemoryKeys(full ? "x" : null)));
        await using var scope = host.Provider.CreateAsyncScope();
        if (full) await SeedHistoryAsync(scope.ServiceProvider, host);
        var (window, _) = await OpenAsync(scope.ServiceProvider,
            variant: variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        try
        {
            window.ClientSize.Width.Should().Be(640);
            // La cartella di default è il placeholder: su Windows il percorso è lungo e usciva dalla finestra (CI
            // 39260061925), su Linux il percorso del test è corto. Lo si fissa lungo per provarlo ovunque.
            Find<TextBox>(window, "FolderBox").PlaceholderText = @"C:\Users\runneradmin\AppData\Local\Temp\recordum-ui-set-fit-3f2a9c1e7b4d4e0f9a8b6c5d4e3f2a1b\Backups";
            PrivateDbHost.Pump();
            SettingsHarness.NothingSticksOut(window);
            ScreenshotProbeTests.Capture(window, $"settings-data-backup-small-{(full ? "full-" : "")}{variant.ToLowerInvariant()}");
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Data_and_backup_png(string variant)
    {
        using var _ = TestCulture.Pin();
        var host = NewHost("set-bk-png-" + variant, more: s => s.AddSingleton<IAutoBackupKeyStore>(new MemoryKeys("x")));
        await using var scope = host.Provider.CreateAsyncScope();
        await SeedHistoryAsync(scope.ServiceProvider, host);
        var (window, _) = await SettingsHarness.OpenAsync(scope.ServiceProvider, SettingsCategoryId.Backup,
            variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light, height: 980);
        try
        {
            SettingsHarness.NothingSticksOut(window);
            // Un campo e un pulsante stanno accanto al loro titolo, non sotto, quando lo spazio c'è.
            var box = Find<TextBox>(window, "FrequencyBox");
            var title = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Recordum.Presentation.Resources.Strings.Backup_Settings_Frequency);
            box.TranslatePoint(default, window)!.Value.X.Should().BeGreaterThan(title.TranslatePoint(default, window)!.Value.X + title.Bounds.Width);
            // L'interruttore finisce dove finiscono gli altri comandi: Fluent gli lasciava accanto il posto della scritta.
            var track = Find<ToggleSwitch>(window, "EnabledBox").GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SwitchKnobBounds");
            (track.TranslatePoint(default, window)!.Value.X + track.Bounds.Width).Should().BeApproximately(
                box.TranslatePoint(default, window)!.Value.X + box.Bounds.Width, 1);
            window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "PathText").Should().HaveCount(3)
                .And.OnlyContain(t => t.Bounds.Height < 24, "il percorso sta su una riga sola");
            ScreenshotProbeTests.Capture(window, "settings-data-backup-" + variant.ToLowerInvariant());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Rail_settings_button_is_visible_named_with_a_tooltip_and_opens_the_settings()
    {
        var launcher = new RecordingLauncher();
        var host = NewHost("set-rail", more: s => s.AddSingleton<ISettingsWindowLauncher>(launcher));
        var (window, _) = await ShellFixture.OpenMainWindowAsync(host.Provider.GetRequiredService<MainWindowViewModel>());
        try
        {
            var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SettingsButton");
            button.IsVisible.Should().BeTrue();
            AutomationProperties.GetName(button).Should().Be(Recordum.Presentation.Resources.Strings.Settings_Title);
            ToolTip.GetTip(button).Should().Be(Recordum.Presentation.Resources.Strings.Settings_Title);
            button.Command!.Execute(null);
            launcher.Shown.Should().Be(1);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_real_launcher_opens_the_settings_window_with_the_page_loaded()
    {
        var host = NewHost("set-launcher", new FakeSecrets(true));
        var launcher = new AvaloniaSettingsWindowLauncher(host.Provider, () => null);
        Window? created = null;
        launcher.WindowCreatedForTests += w => created = w;
        var shown = launcher.ShowAsync();
        for (var i = 0; i < 200 && created is null; i++) { await Task.Delay(25); PrivateDbHost.Pump(); }
        created.Should().BeOfType<SettingsWindow>();
        created!.Close();
        await shown;
    }

    [AvaloniaFact]
    public async Task Backup_now_from_the_modal_settings_window_opens_its_dialog_owned_by_the_settings_window()
    {
        var host = NewHost("set-owner", new FakeSecrets(true));
        var main = new Window { Width = 800, Height = 600 };
        main.Show();
        PrivateDbHost.Pump();
        var settings = new AvaloniaSettingsWindowLauncher(host.Provider, () => main);
        Window? settingsWindow = null;
        settings.WindowCreatedForTests += w => settingsWindow = w;
        var backup = new AvaloniaBackupDialogLauncher(host.Provider, () => Recordum.UI.Bootstrap.AvaloniaShellServices.Topmost(main));
        Window? dialog = null;
        backup.WindowCreatedForTests += w => dialog = w;
        Task? settingsShown = null, backupShown = null;
        try
        {
            settingsShown = settings.ShowAsync();
            for (var i = 0; i < 200 && settingsWindow is null; i++) { await Task.Delay(25); PrivateDbHost.Pump(); }
            settingsWindow.Should().NotBeNull();
            settingsWindow!.Owner.Should().BeSameAs(main);

            backupShown = backup.ShowBackupAsync();
            for (var i = 0; i < 200 && dialog is null; i++) { await Task.Delay(25); PrivateDbHost.Pump(); }
            dialog.Should().NotBeNull();
            dialog!.Owner.Should().BeSameAs(settingsWindow, "la dialog sta davanti alla finestra in cui l'utente si trova");
        }
        finally
        {
            dialog?.Close();
            if (backupShown is not null) await backupShown;
            settingsWindow?.Close();
            if (settingsShown is not null) await settingsShown;
            main.Close();
        }
    }
}
