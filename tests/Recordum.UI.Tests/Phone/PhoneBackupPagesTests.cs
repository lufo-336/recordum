using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Core.Models;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Settings;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Pagine "Backup ora" e "Ripristina…", visibilità desktop/telefono e blocco dell'indietro durante il backup (Task 9b).</summary>
public class PhoneBackupPagesTests
{
    private sealed record Shown(Window Window, PhoneShell Shell, PhoneNavigator Navigator);

    private static PrivateDbHost NewDb(Action<IServiceCollection>? extra = null) =>
        new("phonebackup", s =>
        {
            s.AddRecordumPhoneShell();
            extra?.Invoke(s);
        });

    private static async Task<Shown> ShowAsync(PrivateDbHost db)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var timer = db.Provider.GetRequiredService<TimerStatusBarViewModel>();
        var factory = db.Provider.GetRequiredService<ISubjectScreenFactory>();
        var scopes = db.Provider.GetRequiredService<IServiceScopeFactory>();
        var shell = new PhoneShell(home, timer, factory, scopes);
        var navigator = db.Provider.GetRequiredService<PhoneNavigator>();
        navigator.Shell = shell;

        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        await home.LoadCommand.ExecuteAsync(null);
        shell.Tabs.SelectedIndex = 3;
        PrivateDbHost.Pump();

        var settingsPage = shell.Settings.Content.Should().BeOfType<PhoneSettingsPage>().Subject;
        await settingsPage.RefreshTask;
        PrivateDbHost.Pump();
        return new Shown(window, shell, navigator);
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(10);
            PrivateDbHost.Pump();
        }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static async Task<PhoneSettingsCategoryPage> OpenBackupCategoryAsync(Shown s)
    {
        await s.Navigator.ShowAsync(SettingsCategoryId.Backup);
        await UntilAsync(() => s.Shell.Settings.CurrentPage is PhoneSettingsCategoryPage && !s.Shell.Settings.IsNavigating);
        var category = (PhoneSettingsCategoryPage)s.Shell.Settings.CurrentPage!;
        await category.LoadingTask;
        PrivateDbHost.Pump();
        PrivateDbHost.Pump();
        return category;
    }

    private static async Task<PhoneBackupPage> WaitForBackupPageAsync(Shown s)
    {
        await UntilAsync(() => s.Shell.Settings.CurrentPage is PhoneBackupPage && !s.Shell.Settings.IsNavigating);
        PrivateDbHost.Pump();
        return (PhoneBackupPage)s.Shell.Settings.CurrentPage!;
    }

    private static async Task<PhoneRestorePage> WaitForRestorePageAsync(Shown s)
    {
        await UntilAsync(() => s.Shell.Settings.CurrentPage is PhoneRestorePage && !s.Shell.Settings.IsNavigating);
        PrivateDbHost.Pump();
        return (PhoneRestorePage)s.Shell.Settings.CurrentPage!;
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void AssertPageLayout(Window window, Control root)
    {
        var controls = root.GetVisualDescendants()
            .Where(c => c is TextBlock or Button or TextBox or CheckBox or RadioButton or ItemsControl)
            .Cast<Control>()
            .Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0)
            .ToList();
        controls.Should().NotBeEmpty();
        foreach (var c in controls)
        {
            var origin = c.TranslatePoint(default, window)!.Value;
            origin.X.Should().BeGreaterThanOrEqualTo(-0.5, $"{c.GetType().Name} {c.Name}");
            (origin.X + c.Bounds.Width).Should().BeLessThanOrEqualTo(360.5, $"{c.GetType().Name} {c.Name}");
        }
    }

    [AvaloniaFact]
    public void Phone_shell_registers_phone_backup_launcher_and_file_dialogs()
    {
        var db = NewDb();
        db.Provider.GetRequiredService<IBackupDialogLauncher>().Should().BeOfType<PhoneBackupLauncher>();
        db.Provider.GetRequiredService<IBackupSaveFileDialog>().Should().BeOfType<PhoneBackupSaveFileDialog>();
        db.Provider.GetRequiredService<IOpenFileDialog>().Should().BeOfType<PhoneOpenFileDialog>();
        db.Provider.GetRequiredService<IFolderPicker>().IsAvailable.Should().BeFalse();
        db.Provider.GetRequiredService<IFolderOpener>().IsAvailable.Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task BackupNowCommand_pushes_PhoneBackupPage_and_back_pops_with_false_completion()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            var category = await OpenBackupCategoryAsync(s);
            var dataView = category.GetVisualDescendants().OfType<DataAndBackupPage>().Should().ContainSingle().Subject;
            var vm = (DataAndBackupPageViewModel)dataView.DataContext!;

            var backupNowTask = vm.BackupNowCommand.ExecuteAsync(null);
            var backupPage = await WaitForBackupPageAsync(s);
            var completion = backupPage.Completion;

            s.Shell.Settings.StackDepth.Should().Be(3);

            s.Shell.HandleBack().Should().BeTrue();
            await UntilAsync(() => s.Shell.Settings.StackDepth == 2 && !s.Shell.Settings.IsNavigating);
            await backupNowTask.WaitAsync(TimeSpan.FromSeconds(5));

            (await completion).Should().BeFalse();
            backupPage.IsDisposed.Should().BeTrue();
            s.Shell.Settings.CurrentPage.Should().BeSameAs(category);
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AutoBackupPanel_and_OpenFolderButton_visibility_follows_head_services(bool phone)
    {
        using var _ = TestCulture.Pin();
        var db = phone
            ? NewDb()
            : new PrivateDbHost("phonebackup-desktop");

        using (var seedScope = db.Provider.CreateScope())
        {
            await seedScope.ServiceProvider.GetRequiredService<IBackupLogService>().RecordAsync(new BackupLog
            {
                Id = Guid.NewGuid(),
                CreatedAt = db.Clock.UtcNow.UtcDateTime,
                Kind = "Manual",
                Path = Path.Combine(Path.GetTempPath(), "a.recbak"),
                SizeBytes = 1024,
                SchemaVersion = "2.21",
                AppVersion = "3.10.0",
            });
        }

        await using var scope = db.Provider.CreateAsyncScope();
        var vm = scope.ServiceProvider.GetRequiredService<DataAndBackupPageViewModel>();
        await vm.LoadAsync();
        var view = new DataAndBackupPage { DataContext = vm };
        var window = new Window { Width = 360, Height = 780, Content = view };
        window.Show();
        PrivateDbHost.Pump();
        try
        {
            var autoPanel = Named<StackPanel>(view, "AutoBackupPanel");
            var openFolder = Named<Button>(view, "OpenFolderButton");

            autoPanel.IsVisible.Should().Be(!phone);
            autoPanel.IsEffectivelyVisible.Should().Be(!phone);
            openFolder.IsVisible.Should().Be(!phone);
            openFolder.IsEffectivelyVisible.Should().Be(!phone);
        }
        finally { window.Close(); }
    }

    private sealed class BlockingBackupService : IBackupService
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<BackupResult> CreateAsync(string destinationPath, string passphrase, BackupOptions options, CancellationToken ct = default)
        {
            Entered.TrySetResult();
            await Gate.Task.WaitAsync(ct);
            return new BackupResult(
                Guid.NewGuid(),
                destinationPath,
                1,
                new BackupManifest("2.21", "3.10.0", DateTime.UtcNow, options.Kind, 1,
                    new BackupCounts(0, 0, 0, 0),
                    Array.Empty<PluginManifestSnapshot>(),
                    new PermissionState(new Dictionary<string, IReadOnlyList<string>>())));
        }
    }

    [AvaloniaFact]
    public async Task HandleBack_while_backup_is_running_does_not_pop_the_page()
    {
        using var _ = TestCulture.Pin();
        var backup = new BlockingBackupService();
        var s = await ShowAsync(NewDb(services => services.AddSingleton<IBackupService>(backup)));
        try
        {
            var category = await OpenBackupCategoryAsync(s);
            var dataView = category.GetVisualDescendants().OfType<DataAndBackupPage>().Should().ContainSingle().Subject;
            var dataVm = (DataAndBackupPageViewModel)dataView.DataContext!;

            var backupNowTask = dataVm.BackupNowCommand.ExecuteAsync(null);
            var page = await WaitForBackupPageAsync(s);
            NavigationPage.GetIsBackButtonEnabled(page).Should().BeTrue();
            page.ViewModel.Destination = Path.Combine(Path.GetTempPath(), "running.recbak");
            page.ViewModel.Passphrase = "passphrase-1234567890";
            page.ViewModel.ConfirmPassphrase = "passphrase-1234567890";

            var runTask = page.ViewModel.RunCommand.ExecuteAsync(null);
            await backup.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            page.ViewModel.IsRunning.Should().BeTrue();
            NavigationPage.GetIsBackButtonEnabled(page).Should().BeFalse();

            s.Shell.HandleBack().Should().BeTrue();
            for (var i = 0; i < 10; i++)
            {
                await Task.Delay(10);
                PrivateDbHost.Pump();
            }

            s.Shell.Settings.StackDepth.Should().Be(3, "mentre il backup gira la pagina non si toglie");
            s.Shell.Settings.CurrentPage.Should().BeSameAs(page);
            page.IsDisposed.Should().BeFalse();

            backup.Gate.SetResult();
            await runTask;
            NavigationPage.GetIsBackButtonEnabled(page).Should().BeTrue();
            await backupNowTask.WaitAsync(TimeSpan.FromSeconds(5));
            await UntilAsync(() => s.Shell.Settings.StackDepth == 2 && !s.Shell.Settings.IsNavigating);
            page.IsDisposed.Should().BeTrue();
        }
        finally
        {
            backup.Gate.TrySetResult();
            s.Shell.Dispose();
            s.Window.Close();
        }
    }

    private sealed class BlockingRestoreService : IRestoreService
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<RestorePreview> PreviewAsync(string sourcePath, string passphrase, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public async Task<RestoreResult> RestoreAsync(string sourcePath, string passphrase, RestoreOptions options, CancellationToken ct = default)
        {
            Entered.TrySetResult();
            await Gate.Task.WaitAsync(ct);
            return new RestoreResult([]);
        }
    }

    private sealed class PreviewOnlyRestoreService : IRestoreService
    {
        public Task<RestorePreview> PreviewAsync(string sourcePath, string passphrase, CancellationToken ct = default) =>
            Task.FromResult(new RestorePreview(
                new BackupManifest("2.21", "1.0.0", new DateTime(2026, 3, 15, 12, 0, 0, DateTimeKind.Utc), BackupKind.Manual, 0,
                    new BackupCounts(12, 3456, 7, 41), Array.Empty<PluginManifestSnapshot>(),
                    new PermissionState(new Dictionary<string, IReadOnlyList<string>>())), []));

        public Task<RestoreResult> RestoreAsync(string sourcePath, string passphrase, RestoreOptions options, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class CountingLifetime : IApplicationLifetime
    {
        public int Shutdowns { get; private set; }
        public void Shutdown() => Shutdowns++;
    }

    [AvaloniaFact]
    public async Task Restore_blocks_back_and_back_button_while_running_and_launcher_shuts_down_after()
    {
        using var _ = TestCulture.Pin();
        var restore = new BlockingRestoreService();
        var lifetime = new CountingLifetime();
        var db = NewDb(services =>
        {
            services.AddSingleton<IRestoreService>(restore);
            services.AddSingleton<IApplicationLifetime>(lifetime);
        });
        var s = await ShowAsync(db);
        try
        {
            var launcher = db.Provider.GetRequiredService<IBackupDialogLauncher>();
            var showTask = launcher.ShowRestoreAsync();
            var page = await WaitForRestorePageAsync(s);
            NavigationPage.GetIsBackButtonEnabled(page).Should().BeTrue();

            page.ViewModel.SourcePath = "x.recbak";
            page.ViewModel.Passphrase = "passphrase-1234567890";
            page.ViewModel.IsPreviewLoaded = true;

            var runTask = page.ViewModel.RunCommand.ExecuteAsync(null);
            await restore.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            page.ViewModel.IsRunning.Should().BeTrue();
            NavigationPage.GetIsBackButtonEnabled(page).Should().BeFalse();

            s.Shell.HandleBack().Should().BeTrue();
            for (var i = 0; i < 10; i++)
            {
                await Task.Delay(10);
                PrivateDbHost.Pump();
            }

            s.Shell.Settings.StackDepth.Should().Be(2, "mentre il ripristino gira la pagina non si toglie");
            s.Shell.Settings.CurrentPage.Should().BeSameAs(page);
            page.IsDisposed.Should().BeFalse();
            showTask.IsCompleted.Should().BeFalse();
            lifetime.Shutdowns.Should().Be(0);

            restore.Gate.SetResult();
            await runTask;
            (await showTask.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
            NavigationPage.GetIsBackButtonEnabled(page).Should().BeTrue();
            lifetime.Shutdowns.Should().Be(1);
        }
        finally
        {
            restore.Gate.TrySetResult();
            s.Shell.Dispose();
            s.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Dialogs_and_launcher_without_a_shell_cancel_without_throwing()
    {
        var db = NewDb();
        db.Provider.GetRequiredService<PhoneNavigator>().Shell.Should().BeNull();

        var save = db.Provider.GetRequiredService<IBackupSaveFileDialog>();
        var open = db.Provider.GetRequiredService<IOpenFileDialog>();
        var launcher = db.Provider.GetRequiredService<IBackupDialogLauncher>();

        (await save.PromptAsync("a.recbak", "*.recbak")).Should().BeNull();
        (await open.PromptAsync("*.recbak")).Should().BeNull();
        (await open.PromptMultipleAsync("*.recbak")).Should().BeEmpty();
        await launcher.Invoking(l => l.ShowBackupAsync()).Should().NotThrowAsync();
        (await launcher.ShowRestoreAsync()).Should().BeFalse();
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_backup_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var s = await ShowAsync(NewDb());
        try
        {
            var page = await s.Shell.PushBackupPageAsync();
            page.Should().NotBeNull();
            await UntilAsync(() => !s.Shell.Settings.IsNavigating);
            PrivateDbHost.Pump();

            AssertPageLayout(s.Window, page!);
            Named<Button>(page!, "RunButton").Bounds.Width.Should().BeGreaterThanOrEqualTo(300);
            ScreenshotProbeTests.Capture(s.Window, $"phone-backup-{theme}");
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_restore_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var s = await ShowAsync(NewDb(services => services.AddSingleton<IRestoreService>(new PreviewOnlyRestoreService())));
        try
        {
            var page = await s.Shell.PushRestorePageAsync();
            page.Should().NotBeNull();
            await UntilAsync(() => !s.Shell.Settings.IsNavigating);
            PrivateDbHost.Pump();

            AssertPageLayout(s.Window, page!);
            Named<Button>(page!, "PreviewButton").Bounds.Width.Should().BeGreaterThanOrEqualTo(300);
            Named<Button>(page!, "RunButton").IsEffectivelyVisible.Should().BeFalse("prima si guarda che cosa c'è dentro");
            ScreenshotProbeTests.Capture(s.Window, $"phone-restore-{theme}");

            page!.ViewModel.SourcePath = "/storage/recordum-20260315-1200.recbak";
            page.ViewModel.Passphrase = "correct horse battery";
            await page.ViewModel.PreviewCommand.ExecuteAsync(null);
            PrivateDbHost.Pump();
            AssertPageLayout(s.Window, page);
            Named<Button>(page, "PreviewButton").IsEffectivelyVisible.Should().BeFalse();
            Named<Button>(page, "RunButton").Bounds.Width.Should().BeGreaterThanOrEqualTo(300);
            page.GetVisualDescendants().OfType<Recordum.UI.Views.Backup.RestorePreviewView>().Single().IsEffectivelyVisible.Should().BeTrue();
            ScreenshotProbeTests.Capture(s.Window, $"phone-restore-preview-{theme}");
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }
}
