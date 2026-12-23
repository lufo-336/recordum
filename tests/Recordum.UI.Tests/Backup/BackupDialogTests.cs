using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Interceptors;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.UI.Services;
using Recordum.UI.Tests.Settings;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Backup;
using Xunit;

namespace Recordum.UI.Tests.Backup;

public class BackupDialogTests
{
    private sealed class FixedSave(string path) : IBackupSaveFileDialog
    {
        public Task<BackupSaveTarget?> PromptAsync(string defaultFileName, string filter) =>
            Task.FromResult<BackupSaveTarget?>(BackupSaveTarget.Local(path));
    }

    private sealed class FixedOpen(string path) : IOpenFileDialog
    {
        public Task<string?> PromptAsync(string filter) => Task.FromResult<string?>(path);
        public Task<string[]> PromptMultipleAsync(string filter) => Task.FromResult<string[]>([path]);
    }

    private const string Pass = "correct horse battery";

    private static string NewTempFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"rec-bk-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "x.recbak");
    }

    [AvaloniaFact]
    public async Task Backup_window_creates_a_recbak_and_the_history_has_the_row()
    {
        var file = NewTempFile();
        var host = new PrivateDbHost("bk-dialog", s => s.AddSingleton<IBackupSaveFileDialog>(new FixedSave(file)));
        await using var scope = host.Provider.CreateAsyncScope();
        var vm = scope.ServiceProvider.GetRequiredService<BackupDialogViewModel>();
        var window = new BackupDialog { DataContext = vm };
        try
        {
            window.Show();
            PrivateDbHost.Pump();
            vm.BrowseCommand.Execute(null);
            await Task.Delay(50);
            window.FindControl<TextBox>("PassphraseBox")!.Text = Pass;
            window.FindControl<TextBox>("ConfirmBox")!.Text = Pass;
            PrivateDbHost.Pump();
            vm.Destination.Should().Be(file);
            await vm.RunCommand.ExecuteAsync(null);
            PrivateDbHost.Pump();
            File.Exists(file).Should().BeTrue();
            var rows = await scope.ServiceProvider.GetRequiredService<IBackupLogService>().ListAsync();
            rows.Should().ContainSingle(r => r.Path == file)
                .Which.AppVersion.Should().Be(AppBuild.Current.Version, "prima portava 3.10.0, una versione mai esistita");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Double_create_runs_only_one_backup()
    {
        var file = NewTempFile();
        var host = new PrivateDbHost("bk-double", s => s.AddSingleton<IBackupSaveFileDialog>(new FixedSave(file)));
        await using var scope = host.Provider.CreateAsyncScope();
        var vm = scope.ServiceProvider.GetRequiredService<BackupDialogViewModel>();
        vm.Destination = file; vm.Passphrase = Pass; vm.ConfirmPassphrase = Pass;
        var first = vm.RunCommand.ExecuteAsync(null);
        var second = vm.RunCommand.ExecuteAsync(null);   // ExecuteAsync non consulta CanExecute: serve la guardia nel metodo
        await Task.WhenAll(first, second);
        var rows = await scope.ServiceProvider.GetRequiredService<IBackupLogService>().ListAsync();
        rows.Should().HaveCount(1);
    }

    [AvaloniaFact]
    public async Task Restore_window_previews_with_the_right_passphrase_and_explains_the_wrong_one()
    {
        var file = NewTempFile();
        var host = new PrivateDbHost("bk-restore", s => s.AddSingleton<IOpenFileDialog>(new FixedOpen(file)));
        await using var scope = host.Provider.CreateAsyncScope();
        var backup = scope.ServiceProvider.GetRequiredService<Recordum.Core.Backup.IBackupService>();
        await backup.CreateAsync(file, Pass, new Recordum.Core.Backup.BackupOptions(Recordum.Core.Backup.BackupKind.Manual));
        var vm = scope.ServiceProvider.GetRequiredService<RestoreDialogViewModel>();
        var window = new RestoreDialog { DataContext = vm };
        try
        {
            window.Show();
            PrivateDbHost.Pump();
            vm.BrowseCommand.Execute(null);
            await Task.Delay(50);
            window.FindControl<TextBox>("PassphraseBox")!.Text = "wrong passphrase!!";
            PrivateDbHost.Pump();
            await vm.PreviewCommand.ExecuteAsync(null);
            PrivateDbHost.Pump();
            vm.IsPreviewLoaded.Should().BeFalse();
            window.FindControl<TextBlock>("ErrorText")!.Text.Should().Be(Recordum.Presentation.Resources.Strings.Restore_Errors_InvalidPassphrase);

            window.FindControl<TextBox>("PassphraseBox")!.Text = Pass;
            PrivateDbHost.Pump();
            await vm.PreviewCommand.ExecuteAsync(null);
            PrivateDbHost.Pump();
            vm.IsPreviewLoaded.Should().BeTrue();
            window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PreviewTitleText").Text.Should().Be(vm.PreviewTitle);
            window.FindControl<TextBlock>("ErrorText")!.IsVisible.Should().BeFalse("la passphrase giusta cancella l'errore di prima");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Passphrase_fields_are_masked_and_have_an_accessible_name()
    {
        foreach (var (window, names) in new (Window, string[])[]
        {
            (new BackupDialog(), ["PassphraseBox", "ConfirmBox"]),
            (new RestoreDialog(), ["PassphraseBox"]),
        })
        {
            try
            {
                window.Show();
                PrivateDbHost.Pump();
                foreach (var n in names)
                {
                    var box = window.FindControl<TextBox>(n)!;
                    box.PasswordChar.Should().NotBe('\0');
                    Avalonia.Automation.AutomationProperties.GetName(box).Should().NotBeNullOrWhiteSpace();
                }
            }
            finally { window.Close(); }
        }
    }

    private sealed class BlockingRestore : Recordum.Core.Backup.IRestoreService
    {
        public TaskCompletionSource Gate { get; } = new();
        public Task<Recordum.Core.Backup.RestorePreview> PreviewAsync(string sourcePath, string passphrase, CancellationToken ct = default) => throw new NotSupportedException();
        public async Task<Recordum.Core.Backup.RestoreResult> RestoreAsync(string sourcePath, string passphrase, Recordum.Core.Backup.RestoreOptions options, CancellationToken ct = default)
        {
            await Gate.Task;
            return new Recordum.Core.Backup.RestoreResult([]);
        }
    }

    private sealed class CountingLifetime : IApplicationLifetime
    {
        public int Shutdowns { get; private set; }
        public void Shutdown() => Shutdowns++;
    }

    [AvaloniaFact]
    public async Task Restore_window_cannot_be_closed_while_running_and_the_launcher_shuts_down_after()
    {
        var restore = new BlockingRestore();
        var lifetime = new CountingLifetime();
        var sc = new ServiceCollection();
        sc.AddSingleton<Recordum.Core.Backup.IRestoreService>(restore);
        sc.AddSingleton<IOpenFileDialog>(new FixedOpen("x.recbak"));
        sc.AddSingleton<IApplicationLifetime>(lifetime);
        sc.AddSingleton<IClock>(new PrivateDbHost.FakeClock());
        sc.AddTransient<RestoreDialogViewModel>();
        using var sp = sc.BuildServiceProvider();
        var launcher = new Recordum.UI.Services.AvaloniaBackupDialogLauncher(sp, () => null);
        Window? window = null;
        launcher.WindowCreatedForTests += w =>
        {
            window = w;
            var vm = (RestoreDialogViewModel)w.DataContext!;
            vm.SourcePath = "x.recbak"; vm.Passphrase = Pass; vm.IsPreviewLoaded = true;
        };

        var shown = launcher.ShowRestoreAsync();
        PrivateDbHost.Pump();
        var vm = (RestoreDialogViewModel)window!.DataContext!;
        var run = vm.RunCommand.ExecuteAsync(null);
        vm.IsRunning.Should().BeTrue();

        window.Close();   // X / Esc durante l'operazione
        PrivateDbHost.Pump();
        window.IsVisible.Should().BeTrue("la finestra non si chiude mentre il restore gira");
        shown.IsCompleted.Should().BeFalse();
        lifetime.Shutdowns.Should().Be(0);

        restore.Gate.SetResult();
        await run;
        PrivateDbHost.Pump();
        shown.IsCompleted.Should().BeFalse("prima si deve poter leggere che è andata bene");
        lifetime.Shutdowns.Should().Be(0);
        window.FindControl<TextBlock>("DoneText")!.IsVisible.Should().BeTrue();
        window.FindControl<StackPanel>("FormPanel")!.IsVisible.Should().BeFalse();

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);   // «Chiudi Recordum»
        (await shown).Should().BeTrue();
        lifetime.Shutdowns.Should().Be(1);
    }

    private static T Named<T>(Window w, string name) where T : Control =>
        w.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaFact]
    public async Task A_real_restore_brings_back_the_saved_data_and_only_then_closes()
    {
        var file = NewTempFile();
        var lifetime = new CountingLifetime();
        var host = new PrivateDbHost("bk-real", s =>
        {
            s.AddSingleton<IBackupSaveFileDialog>(new FixedSave(file));
            s.AddSingleton<IOpenFileDialog>(new FixedOpen(file));
            s.AddSingleton<IApplicationLifetime>(lifetime);
            s.AddSingleton<IBackupDialogLauncher>(sp => new AvaloniaBackupDialogLauncher(sp, () => null));
        });
        var saved = await CreateAsync("Salvata nel backup");
        var launcher = (AvaloniaBackupDialogLauncher)host.Provider.GetRequiredService<IBackupDialogLauncher>();
        Window? window = null;
        launcher.WindowCreatedForTests += w => window = w;

        var backup = launcher.ShowBackupAsync();
        await SettingsHarness.WaitAsync(() => window is { IsVisible: true });
        Named<Button>(window!, "BrowseButton").Command!.Execute(null);
        Named<TextBox>(window!, "PassphraseBox").Text = Pass;
        Named<TextBox>(window!, "ConfirmBox").Text = Pass;
        PrivateDbHost.Pump();
        window!.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await SettingsHarness.WaitAsync(() => backup.IsCompleted);
        (await backup).Should().Be(file, "la pagina dice dove è finito");

        await NodesAsync(n => n.SoftDeleteAsync(saved).AsTask());
        var later = await CreateAsync("Creata dopo");
        var restore = launcher.ShowRestoreAsync();
        await SettingsHarness.WaitAsync(() => window is { IsVisible: true, DataContext: RestoreDialogViewModel });
        Named<Button>(window, "RunButton").IsVisible.Should().BeFalse("prima si guarda che cosa c'è dentro");
        Named<Button>(window, "BrowseButton").Command!.Execute(null);
        Named<TextBox>(window, "PassphraseBox").Text = Pass;
        PrivateDbHost.Pump();
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        var vm = (RestoreDialogViewModel)window.DataContext!;
        await SettingsHarness.WaitAsync(() => vm.IsPreviewLoaded);
        Named<Button>(window, "PreviewButton").IsVisible.Should().BeFalse();

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        PrivateDbHost.Pump();
        vm.IsRunning.Should().BeFalse("un secondo Invio dopo l'anteprima non deve sostituire i dati");

        await vm.RunCommand.ExecuteAsync(null);
        PrivateDbHost.Pump();
        vm.IsCompleted.Should().BeTrue(vm.ErrorMessage);
        lifetime.Shutdowns.Should().Be(0);
        Named<Button>(window, "DoneButton").IsVisible.Should().BeTrue();
        window.Close();
        await SettingsHarness.WaitAsync(() => restore.IsCompleted);
        lifetime.Shutdowns.Should().Be(1);

        host.Provider.GetRequiredService<DatabaseGate>().Reopen();   // l'avvio successivo
        await NodesAsync(async n =>
        {
            (await n.GetAsync(saved)).Should().NotBeNull("era nel backup").And.Subject.As<HabitNode>().Name.Should().Be("Salvata nel backup");
            (await n.GetAsync(later)).Should().BeNull("il backup sostituisce i dati, non li mescola");
        });

        async Task<Guid> CreateAsync(string name)
        {
            var id = Guid.Empty;
            await NodesAsync(async n => id = await n.CreateAsync(new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = name, Color = "#2F6F4F" }));
            return id;
        }

        async Task NodesAsync(Func<IHabitNodeService, Task> act)
        {
            await using var scope = host.Provider.CreateAsyncScope();
            await act(scope.ServiceProvider.GetRequiredService<IHabitNodeService>());
        }
    }

    private sealed class MemoryKeys : IAutoBackupKeyStore
    {
        public string? Key { get; private set; }
        public bool HasKey() => Key is not null;
        public void WriteKey(string passphrase) => Key = passphrase;
        public void DeleteKey() => Key = null;
        public string? ReadKey() => Key;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_passphrase_window_says_that_old_backups_keep_their_own_only_when_there_was_one(bool replacesOne)
    {
        var host = new PrivateDbHost("bk-pass", s => s.AddSingleton<IAutoBackupKeyStore>(new MemoryKeys()));
        var launcher = new AvaloniaBackupDialogLauncher(host.Provider, () => null);
        Window? window = null;
        launcher.WindowCreatedForTests += w => window = w;

        var shown = launcher.ShowAutoBackupPassphraseAsync(replacesOne);
        await SettingsHarness.WaitAsync(() => window is { IsVisible: true });

        Named<TextBlock>(window!, "ChangeNote").IsVisible.Should().Be(replacesOne);
        Named<TextBox>(window!, "PassphraseBox").IsFocused.Should().BeTrue("si comincia subito a scrivere");
        window!.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await SettingsHarness.WaitAsync(() => shown.IsCompleted);
        (await shown).Should().BeFalse("ha annullato");
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Backup_windows_png(string variant)
    {
        using var _ = TestCulture.Pin();
        var file = NewTempFile();
        var host = new PrivateDbHost("bk-png-" + variant);
        await using var scope = host.Provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IBackupService>().CreateAsync(file, Pass, new BackupOptions(BackupKind.Manual));

        var restore = scope.ServiceProvider.GetRequiredService<RestoreDialogViewModel>();
        var backup = scope.ServiceProvider.GetRequiredService<BackupDialogViewModel>();
        Shoot(new BackupDialog { DataContext = backup }, "backup-create-empty");
        (backup.Destination, backup.Passphrase, backup.ConfirmPassphrase) = (file, "undici-cara", "undici");
        await backup.RunCommand.ExecuteAsync(null);
        (backup.Passphrase, backup.ConfirmPassphrase) = (Pass, Pass);
        await backup.RunCommand.ExecuteAsync(null);   // il file c'è già: l'errore sotto il campo
        backup.DestinationError.Should().NotBeNull();
        Shoot(new BackupDialog { DataContext = backup }, "backup-create-exists");

        var passphrase = scope.ServiceProvider.GetRequiredService<AutoBackupPassphraseViewModel>();
        (passphrase.ReplacesOne, passphrase.Passphrase) = (true, "undici-cara");
        Shoot(new AutoBackupPassphraseDialog { DataContext = passphrase }, "backup-passphrase");

        Shoot(new RestoreDialog { DataContext = restore }, "restore-empty");
        (restore.SourcePath, restore.Passphrase) = (file, "wrong passphrase!!");
        await restore.PreviewCommand.ExecuteAsync(null);
        Shoot(new RestoreDialog { DataContext = restore }, "restore-wrong");
        restore.Passphrase = Pass;
        await restore.PreviewCommand.ExecuteAsync(null);
        Shoot(new RestoreDialog { DataContext = restore }, "restore-preview");
        restore.IsRunning = true;
        Shoot(new RestoreDialog { DataContext = restore }, "restore-running", close: false);
        (restore.IsRunning, restore.IsCompleted) = (false, true);
        Shoot(new RestoreDialog { DataContext = restore }, "restore-done");

        void Shoot(Window window, string name, bool close = true)
        {
            window.RequestedThemeVariant = variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            window.Show();
            PrivateDbHost.Pump();
            SettingsHarness.NothingSticksOut(window);
            window.GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible && b.Classes.Contains("primary"))
                .Should().Be(1, "un solo pulsante principale per volta");
            ScreenshotProbeTests.Capture(window, $"{name}-{variant.ToLowerInvariant()}");
            if (!close) restore.IsRunning = false;
            window.Close();
        }
    }
}
