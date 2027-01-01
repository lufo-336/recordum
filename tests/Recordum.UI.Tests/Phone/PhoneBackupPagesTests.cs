using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Core.Models;
using Recordum.Data.Backup;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Controls;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Settings;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Pagine "Backup ora", "Ripristina…" e della passphrase, il backup automatico messo su dalla sua pagina, visibilità
/// desktop/telefono e blocco dell'indietro durante il backup (Task 9b).</summary>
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

    /// <summary>Un limite in secondi, non in giri: qui si aspettano backup veri, e in CI la macchina intera può rallentare per dieci
    /// secondi. Se scade dice che cosa si vede (<paramref name="seen"/>): lento e guasto non sono la stessa cosa.</summary>
    private static async Task UntilAsync(Func<bool> done, Func<string?>? seen = null)
    {
        for (var waited = Stopwatch.StartNew(); !done() && waited.Elapsed < TimeSpan.FromSeconds(30);)
        {
            await Task.Delay(10);
            PrivateDbHost.Pump();
        }
        done().Should().BeTrue("la condizione doveva avverarsi entro 30 secondi; si vede «{0}»", seen?.Invoke());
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
        controls.OfType<TemplatedControl>().Where(c => c is Button or TextBox && c is not (ToggleSwitch or RepeatButton) && c.TemplatedParent is null)
            .Where(c => c.Bounds.Height < 44).Select(c => $"{c.Name} {c.Bounds.Height}").Should().BeEmpty("si tocca col pollice");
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

            autoPanel.IsEffectivelyVisible.Should().BeTrue();
            // Il computer scrive in una cartella e ne tiene quanti si vuole, il telefono in due file scelti.
            Named<SettingRow>(view, "FolderRow").IsEffectivelyVisible.Should().Be(!phone);
            Named<SettingRow>(view, "RetentionRow").IsEffectivelyVisible.Should().Be(!phone);
            Named<SettingRow>(view, "FilesRow").IsEffectivelyVisible.Should().Be(phone);
            Named<TextBox>(view, "FrequencyBox").Text.Should().Be(phone ? "1" : "7");
            openFolder.IsVisible.Should().Be(!phone);
            openFolder.IsEffectivelyVisible.Should().Be(!phone);
        }
        finally { window.Close(); }
    }

    private sealed class MemoryKeys(string? key = null, ManualResetEventSlim? answers = null) : IAutoBackupKeyStore
    {
        public string? Key { get; private set; } = key;
        public bool HasKey() => Key is not null;
        public void WriteKey(string passphrase)
        {
            answers?.Wait(TimeSpan.FromSeconds(20));
            Key = passphrase;
        }

        public void DeleteKey() => Key = null;
        public string? ReadKey() => Key;
    }

    private const string Secret = "passphrase-1234567890";

    /// <summary>Un telefono col selettore di sistema finto e il portachiavi in memoria.</summary>
    private static PrivateDbHost NewDb(FakeDocumentStore store, IAutoBackupKeyStore keys) => NewDb(services =>
    {
        services.AddSingleton(keys);
        services.AddSingleton(sp => new PhoneBackupDocuments(store.PickSaveAsync, store.ReopenAsync,
            sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<AutoBackupGate>(),
            sp.GetRequiredService<RecordumOptions>().TempDirectory));
    });

    private static void Tap(Window window, Control control)
    {
        control.BringIntoView();
        PrivateDbHost.Pump();
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        PrivateDbHost.Pump();
    }

    /// <summary>La pagina intera, non solo quello che sta in uno schermo.</summary>
    private static void CaptureWhole(Window window, Visual page, string name)
    {
        var scroll = page.GetVisualDescendants().OfType<ScrollViewer>().First();
        window.Height = 780 + Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height);
        PrivateDbHost.Pump();
        ScreenshotProbeTests.Capture(window, name);
        window.Height = 780;
        PrivateDbHost.Pump();
    }

    private static async Task<PhoneBackupPassphrasePage> WaitForPassphrasePageAsync(Shown s)
    {
        await UntilAsync(() => s.Shell.Settings.CurrentPage is PhoneBackupPassphrasePage && !s.Shell.Settings.IsNavigating);
        PrivateDbHost.Pump();
        return (PhoneBackupPassphrasePage)s.Shell.Settings.CurrentPage!;
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task The_automatic_backup_is_set_up_and_tried_from_its_page(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var store = new FakeDocumentStore();
        var keys = new MemoryKeys();
        var db = NewDb(store, keys);
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenBackupCategoryAsync(s);
            var warning = Named<TextBlock>(page, "OffWarningText");
            var files = Named<SettingRow>(page, "FilesRow");
            var tryRow = Named<SettingRow>(page, "TryRow");
            warning.IsEffectivelyVisible.Should().BeTrue();
            warning.Text.Should().Be(Strings.Backup_Settings_InertWarning_Both);
            tryRow.IsEffectivelyVisible.Should().BeFalse("senza un posto e una passphrase non può riuscire");
            AssertPageLayout(s.Window, page);
            CaptureWhole(s.Window, page, $"phone-auto-backup-empty-{theme}");

            Tap(s.Window, Named<Button>(page, "PickFilesButton"));
            await UntilAsync(() => warning.Text == Strings.Backup_Settings_InertWarning);
            store.Asked.Should().Equal("Recordum telefono 1.recbak", "Recordum telefono 2.recbak");
            files.Hint.Should().StartWith("Google Drive: Recordum telefono 1 e Recordum telefono 2.");
            AutomationProperties.GetHelpText(Named<Button>(page, "PickFilesButton")).Should().Be(files.Hint, "TalkBack legge la spiegazione di adesso");
            tryRow.IsEffectivelyVisible.Should().BeFalse();

            Tap(s.Window, Named<Button>(page, "PassphraseButton"));
            var secret = await WaitForPassphrasePageAsync(s);
            var save = Named<Button>(secret, "SaveButton");
            save.IsEffectivelyEnabled.Should().BeFalse();
            Named<TextBlock>(secret, "ChangeNote").IsEffectivelyVisible.Should().BeFalse("non ce n'era una prima");
            Named<TextBox>(secret, "PassphraseBox").Text = Secret;
            Named<TextBox>(secret, "ConfirmBox").Text = Secret;
            PrivateDbHost.Pump();
            save.IsEffectivelyEnabled.Should().BeTrue();
            save.Bounds.Height.Should().BeGreaterThanOrEqualTo(44);
            save.Bounds.Width.Should().BeGreaterThanOrEqualTo(300);
            AssertPageLayout(s.Window, secret);
            ScreenshotProbeTests.Capture(s.Window, $"phone-backup-passphrase-{theme}");
            Tap(s.Window, save);
            await UntilAsync(() => ReferenceEquals(s.Shell.Settings.CurrentPage, page) && !s.Shell.Settings.IsNavigating && tryRow.IsEffectivelyVisible);
            keys.Key.Should().Be(Secret);
            secret.IsDisposed.Should().BeTrue();
            warning.IsEffectivelyVisible.Should().BeFalse("non manca più niente");

            var tryButton = Named<Button>(page, "TryButton");
            Tap(s.Window, tryButton);
            await UntilAsync(() => tryRow.Hint == Strings.Backup_Settings_TestCreated, () => $"{tryRow.Hint} {warning.Text}");
            Tap(s.Window, tryButton);
            await UntilAsync(() => page.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Name == "PathText") == 2,
                () => $"{tryRow.Hint} {warning.Text}");
            store.Files.Should().HaveCount(2).And.OnlyContain(f => f.Content.Length > 0);
            page.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "PathText").Select(t => t.Text)
                .Should().BeEquivalentTo("Recordum telefono 1.recbak", "Recordum telefono 2.recbak");
            AssertPageLayout(s.Window, page);
            CaptureWhole(s.Window, page, $"phone-auto-backup-ready-{theme}");

            using var scope = db.Provider.CreateScope();
            (await scope.ServiceProvider.GetRequiredService<IAppSettingService>().GetAsync("backup.auto.frequency_days")).Should().Be("1");
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    [AvaloniaFact]
    public async Task Leaving_the_page_while_it_tries_does_not_spoil_the_backup()
    {
        // Un backup su Drive dura qualche secondo e la pagina non trattiene nessuno: quello che ha avviato deve finire senza di lei.
        using var _ = TestCulture.Pin();
        var store = new FakeDocumentStore();
        var db = NewDb(store, new MemoryKeys(Secret));
        (await db.Provider.GetRequiredService<IAutoBackupDocuments>().PickAsync()).Should().Be(AutoBackupFilesPick.Chosen);
        var ready = new TaskCompletionSource();
        store.Files[0].Ready = ready.Task;
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenBackupCategoryAsync(s);
            Tap(s.Window, Named<Button>(page, "TryButton"));
            await UntilAsync(() => store.Files[0].Writes == 1);

            s.Shell.HandleBack().Should().BeTrue();
            await UntilAsync(() => s.Shell.Settings.StackDepth == 1 && !s.Shell.Settings.IsNavigating);
            ready.SetResult();
            using (await db.Provider.GetRequiredService<AutoBackupGate>().EnterAsync()) { }   // il giro è finito
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(10);
                PrivateDbHost.Pump();   // un'eccezione della pagina già chiusa uscirebbe qui, e sul telefono chiuderebbe l'app
            }

            using var scope = db.Provider.CreateScope();
            var settings = scope.ServiceProvider.GetRequiredService<IAppSettingService>();
            (await settings.GetAsync(BackupScheduler.LastErrorKey)).Should().BeNullOrEmpty("il backup è riuscito");
            (await settings.GetAsync("backup.auto.last_run_utc")).Should().NotBeNullOrEmpty();
            (await scope.ServiceProvider.GetRequiredService<IBackupLogService>().ListAsync()).Should().ContainSingle()
                .Which.Path.Should().Be("Recordum telefono 1.recbak");
        }
        finally
        {
            ready.TrySetResult();
            s.Shell.Dispose();
            s.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_system_picker_is_asked_on_the_interface_thread_and_the_files_are_written_off_it()
    {
        var db = NewDb();
        var s = await ShowAsync(db);
        try
        {
            async Task<(bool Asked, bool After)> AskAsync()
            {
                var asked = false;
                await PhoneShellServices.OnStorageAsync(db.Provider, _ =>
                {
                    asked = Dispatcher.UIThread.CheckAccess();
                    return Task.FromResult<IPickedDocument?>(null);
                }).ConfigureAwait(false);
                return (asked, Dispatcher.UIThread.CheckAccess());
            }

            (await AskAsync()).Should().Be((true, false), "chiesto dalla pagina");
            (await Task.Run(AskAsync)).Should().Be((true, false), "chiesto dal giro automatico");
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Leaving_the_passphrase_page_keeps_the_passphrase_there_was()
    {
        using var _ = TestCulture.Pin();
        var keys = new MemoryKeys("quella di prima");
        var db = NewDb(new FakeDocumentStore(), keys);
        var s = await ShowAsync(db);
        try
        {
            var shown = db.Provider.GetRequiredService<IBackupDialogLauncher>().ShowAutoBackupPassphraseAsync(replacesOne: true);
            var page = await WaitForPassphrasePageAsync(s);
            Named<TextBlock>(page, "ChangeNote").IsEffectivelyVisible.Should().BeTrue("i backup già fatti si aprono con quella di prima");
            page.ViewModel.Passphrase = Secret;

            s.Shell.HandleBack().Should().BeTrue();

            (await shown.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeFalse();
            await UntilAsync(() => s.Shell.Settings.StackDepth == 1 && !s.Shell.Settings.IsNavigating);
            page.IsDisposed.Should().BeTrue();
            keys.Key.Should().Be("quella di prima");
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Back_waits_while_the_passphrase_is_being_saved()
    {
        // Togliere la pagina adesso direbbe «non impostata» di una passphrase che un attimo dopo c'è.
        using var _ = TestCulture.Pin();
        using var answers = new ManualResetEventSlim();
        var keys = new MemoryKeys(answers: answers);
        var db = NewDb(new FakeDocumentStore(), keys);
        var s = await ShowAsync(db);
        try
        {
            var shown = db.Provider.GetRequiredService<IBackupDialogLauncher>().ShowAutoBackupPassphraseAsync(replacesOne: false);
            var page = await WaitForPassphrasePageAsync(s);
            (page.ViewModel.Passphrase, page.ViewModel.ConfirmPassphrase) = (Secret, Secret);
            NavigationPage.GetIsBackButtonEnabled(page).Should().BeTrue();

            var saving = page.ViewModel.SaveCommand.ExecuteAsync(null);
            NavigationPage.GetIsBackButtonEnabled(page).Should().BeFalse();
            s.Shell.HandleBack().Should().BeTrue();
            PrivateDbHost.Pump();
            s.Shell.Settings.CurrentPage.Should().BeSameAs(page);
            shown.IsCompleted.Should().BeFalse();

            answers.Set();
            await saving;
            (await shown.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
            keys.Key.Should().Be(Secret);
        }
        finally
        {
            answers.Set();
            s.Shell.Dispose();
            s.Window.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_number_typed_and_left_with_back_is_saved()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var s = await ShowAsync(db);
        try
        {
            var page = await OpenBackupCategoryAsync(s);
            var days = Named<TextBox>(page, "FrequencyBox");
            Tap(s.Window, days);
            days.IsFocused.Should().BeTrue();
            days.SelectAll();
            s.Window.KeyTextInput("3");
            days.Text.Should().Be("3");

            s.Shell.HandleBack().Should().BeTrue();
            await UntilAsync(() => s.Shell.Settings.StackDepth == 1 && !s.Shell.Settings.IsNavigating);

            async Task<string?> SavedAsync()
            {
                using var scope = db.Provider.CreateScope();
                return await scope.ServiceProvider.GetRequiredService<IAppSettingService>().GetAsync("backup.auto.frequency_days");
            }
            for (var waited = Stopwatch.StartNew(); await SavedAsync() != "3" && waited.Elapsed < TimeSpan.FromSeconds(30);) await Task.Delay(10);
            (await SavedAsync()).Should().Be("3", "sul telefono si esce con Indietro, senza toccare altro");
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
        }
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

    /// <summary>A ogni giro un backup è dovuto e riesce: qui conta che cosa ne vede chi ha la pagina aperta.</summary>
    private sealed class AlwaysDue(IBackupLogService log) : IBackupScheduler
    {
        public const string FileName = "Recordum telefono 1.recbak";

        public async Task<BackupRunOutcome> RunDueAsync(CancellationToken ct = default)
        {
            await log.RecordAsync(new BackupLog
            {
                Id = Guid.NewGuid(), CreatedAt = new DateTime(2026, 3, 15, 12, 0, 0, DateTimeKind.Utc), Kind = "Auto", Path = FileName, SizeBytes = 1,
                SchemaVersion = "2.23", AppVersion = "1.0.0",
            }, ct);
            return BackupRunOutcome.Created;
        }

        public Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public DateTime? NextRunUtc => null;
        public bool IsEnabled => true;
    }

    [AvaloniaFact]
    public async Task The_open_page_shows_a_backup_that_starts_by_itself_and_a_closed_one_does_not_follow()
    {
        // TEL5-32: l'app può ripartire proprio su questa pagina, ed è allora che il backup parte da solo.
        var db = NewDb(services => services.AddScoped<IBackupScheduler, AlwaysDue>());
        var s = await ShowAsync(db);
        try
        {
            var page = (await OpenBackupCategoryAsync(s)).GetVisualDescendants().OfType<DataAndBackupPage>().Single();
            var rows = ((DataAndBackupPageViewModel)page.DataContext!).History.Rows;
            int Shown() => page.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text == AlwaysDue.FileName);
            Shown().Should().Be(0);
            var scheduler = db.Provider.GetRequiredService<BackupSchedulerHost>();
            scheduler.Initialize();

            await scheduler.CheckNowAsync();   // come fa PhoneStartupHost a ogni rientro
            await UntilAsync(() => Shown() == 1);

            await s.Shell.Settings.PopAsync();
            await UntilAsync(() => s.Shell.Settings.StackDepth == 1 && !s.Shell.Settings.IsNavigating);
            await scheduler.CheckNowAsync();
            for (var i = 0; i < 20; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
            rows.Should().ContainSingle("la pagina non c'è più");
        }
        finally
        {
            s.Shell.Dispose();
            s.Window.Close();
        }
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
        (await launcher.ShowAutoBackupPassphraseAsync(replacesOne: false)).Should().BeFalse();

        var documents = db.Provider.GetRequiredService<PhoneBackupDocuments>();
        (await documents.PickAsync()).Should().Be(AutoBackupFilesPick.Cancelled);

        // Con i file già scelti, invece, non poterli raggiungere è un backup non riuscito: non deve passare per fatto.
        await db.Provider.GetRequiredService<IAppSettingService>().SetAsync(PhoneBackupDocuments.SettingKey,
            """{"files":[{"bookmark":"a","name":"1.recbak"},{"bookmark":"b","name":"2.recbak"}],"place":"GoogleDrive"}""");
        var place = (await documents.NextAsync())!;
        await File.WriteAllBytesAsync(place.Path, [1, 2, 3]);
        await FluentActions.Awaiting(() => place.Options.DeliverAsync!(default)).Should().ThrowAsync<IOException>();
        File.Exists(place.Path).Should().BeFalse();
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

    // TEL5-38 (scelta A): dopo un ripristino sbagliato, «Torna a prima del ripristino» compare sotto «Ripristina» e permette
    // di rimettere i dati di prima chiedendo solo la passphrase di quel ripristino (anche se i ripristini sbagliati sono due).
    [AvaloniaFact]
    public async Task After_restoring_wrong_backups_the_user_can_return_to_the_original_data_from_settings()
    {
        using var _ = TestCulture.Pin();
        var backupsOut = Path.Combine(Path.GetTempPath(), $"phonebackup-wrong-{Guid.NewGuid():N}");
        Directory.CreateDirectory(backupsOut);
        var wrong1Path = Path.Combine(backupsOut, "wrong1.recbak");
        var wrong2Path = Path.Combine(backupsOut, "wrong2.recbak");

        try
        {
            // Costruiamo due backup «sbagliati» da altri host.
            foreach (var (wrongName, targetPath) in new[] { ("Sbagliata Uno", wrong1Path), ("Sbagliata Due", wrong2Path) })
            {
                var wrongHost = NewDb();
                using var scope = wrongHost.Provider.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
                    { NodeType = Recordum.Core.Enums.NodeType.Habit, HabitType = Recordum.Core.Bridge.HabitType.Action, Name = wrongName, Color = "#2F8FB0" });
                await scope.ServiceProvider.GetRequiredService<IBackupService>()
                    .CreateAsync(targetPath, Secret, new BackupOptions(BackupKind.Manual));
            }

            // 1. Dati buoni sul telefono; prima del ripristino la voce «Torna a prima del ripristino» non c'è.
            var first = NewDb();
            var dataDir = first.Provider.GetRequiredService<RecordumOptions>().DataDirectory;
            first.Clock.Now = new DateTimeOffset(2026, 12, 24, 20, 5, 0, TimeSpan.Zero);
            using (var scope = first.Provider.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
                    { NodeType = Recordum.Core.Enums.NodeType.Habit, HabitType = Recordum.Core.Bridge.HabitType.Action, Name = "Abitudine Buona", Color = "#5F9A3C" });
            }
            var s0 = await ShowAsync(first);
            try
            {
                var page0 = await OpenBackupCategoryAsync(s0);
                Named<SettingRow>(page0, "UndoRestoreRow").IsEffectivelyVisible.Should().BeFalse();
            }
            finally { s0.Shell.Dispose(); s0.Window.Close(); }

            using (var scope = first.Provider.CreateScope())
                await scope.ServiceProvider.GetRequiredService<IRestoreService>()
                    .RestoreAsync(wrong1Path, Secret, new RestoreOptions(SkipSafetySnapshot: false));

            // 2. Riavvio: l'utente vede «Sbagliata Uno», prova un secondo backup anch'esso sbagliato («Sbagliata Due»).
            var second = new PrivateDbHost("phonebackup-2", s => s.AddRecordumPhoneShell(), dataDirectory: dataDir);
            second.Clock.Now = new DateTimeOffset(2026, 12, 24, 20, 12, 0, TimeSpan.Zero);
            using (var scope = second.Provider.CreateScope())
                await scope.ServiceProvider.GetRequiredService<IRestoreService>()
                    .RestoreAsync(wrong2Path, Secret, new RestoreOptions(SkipSafetySnapshot: false));

            // 3. Riavvio con due copie pre-restore: da «Dati e backup» sceglie la prima (20:05) e torna a «Abitudine Buona».
            var lifetime = new CountingLifetime();
            var third = new PrivateDbHost("phonebackup-3", s =>
            {
                s.AddRecordumPhoneShell();
                s.AddSingleton<IApplicationLifetime>(lifetime);
            }, dataDirectory: dataDir);
            third.Clock.Now = new DateTimeOffset(2026, 12, 24, 20, 15, 0, TimeSpan.Zero);
            var s = await ShowAsync(third);
            try
            {
                var checkHome = third.Provider.GetRequiredService<HomeViewModel>();
                await checkHome.LoadCommand.ExecuteAsync(null);
                checkHome.Rows.Select(r => r.Name).Should().Equal("Sbagliata Due");

                var category = await OpenBackupCategoryAsync(s);
                var undoRow = Named<SettingRow>(category, "UndoRestoreRow");
                undoRow.IsEffectivelyVisible.Should().BeTrue();
                undoRow.Hint.Should().Contain("24/12/2026").And.Contain("20:12").And.Contain("23/01/2027");
                AssertPageLayout(s.Window, category);

                Tap(s.Window, Named<Button>(category, "UndoRestoreButton"));
                var undoPage = await WaitForRestorePageAsync(s);
                undoPage.Header.Should().Be(Strings.Restore_Undo_Title);
                Named<Button>(undoPage, "ChooseFileButton").IsEffectivelyVisible.Should().BeFalse();
                var choice = Named<ChoiceBox>(undoPage, "UndoSourceChoice");
                choice.IsEffectivelyVisible.Should().BeTrue("ci sono due copie di sicurezza fra cui scegliere");
                AssertPageLayout(s.Window, undoPage);

                var olderChoice = undoPage.ViewModel.UndoChoices.Last();
                olderChoice.Label.Should().Contain("20:05");
                choice.Value = olderChoice.Path;
                PrivateDbHost.Pump();

                Named<TextBox>(undoPage, "PassphraseBox").Text = Secret;
                PrivateDbHost.Pump();
                Tap(s.Window, Named<Button>(undoPage, "PreviewButton"));
                await UntilAsync(() => undoPage.ViewModel.IsPreviewLoaded, () => undoPage.ViewModel.ErrorMessage);
                AssertPageLayout(s.Window, undoPage);

                Tap(s.Window, Named<Button>(undoPage, "RunButton"));
                await UntilAsync(() => lifetime.Shutdowns == 1, () => undoPage.ViewModel.ErrorMessage);
            }
            finally
            {
                s.Shell.Dispose();
                s.Window.Close();
            }

            // 4. Quarto avvio: i dati buoni sono tornati.
            var fourth = new PrivateDbHost("phonebackup-4", s => s.AddRecordumPhoneShell(), dataDirectory: dataDir);
            var home = fourth.Provider.GetRequiredService<HomeViewModel>();
            await home.LoadCommand.ExecuteAsync(null);
            home.Rows.Select(r => r.Name).Should().Equal("Abitudine Buona");
        }
        finally
        {
            if (Directory.Exists(backupsOut)) Directory.Delete(backupsOut, recursive: true);
        }
    }
}
