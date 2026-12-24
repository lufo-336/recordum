using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Recordum.Data.Security;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Export;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.Presentation.ViewModels.Startup;
using Recordum.Presentation.ViewModels.Quick;
using Recordum.UI.Phone;
using Recordum.UI.Services.Null;

namespace Recordum.UI.Bootstrap;

/// <summary>Registrazioni della testa telefono: servizi Avalonia comuni, <see cref="PhoneNavigator"/>,
/// selettori di sistema, pagine di backup/ripristino e i due file dei backup automatici; restano Null i selettori di cartelle e
/// l'esportazione.</summary>
public static class PhoneShellServices
{
    public static IServiceCollection AddRecordumPhoneShell(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddRecordumAvaloniaCommon();

        // Sul telefono il tocco su una sessione avvia e ferma il timer (spec §10.1; risposta 7: solo qui).
        services.AddSingleton(new QuickActionOptions(SessionTimerFromHome: true));
        services.AddSingleton<UndoToastViewModel>();

        services.AddSingleton<PhoneNavigator>();
        services.AddSingleton<IHabitNavigator>(sp => sp.GetRequiredService<PhoneNavigator>());
        services.AddSingleton<IHabitTemplatePickerLauncher>(sp => sp.GetRequiredService<PhoneNavigator>());
        services.AddSingleton<IHabitBuilderLauncher>(sp => sp.GetRequiredService<PhoneNavigator>());
        services.AddSingleton<ISettingsWindowLauncher>(sp => sp.GetRequiredService<PhoneNavigator>());

        services.AddSingleton<IConfirmationDialog>(sp => new PhoneConfirmationDialog(() =>
            sp.GetRequiredService<PhoneNavigator>().Shell?.Sheet));
        services.AddSingleton<IBackupDialogLauncher>(sp => new PhoneBackupLauncher(
            sp,
            () => sp.GetRequiredService<PhoneNavigator>().Shell));
        services.AddSingleton<IBackupSaveFileDialog>(sp => new PhoneBackupSaveFileDialog(
            options => TopLevel.GetTopLevel(sp.GetRequiredService<PhoneNavigator>().Shell)?.StorageProvider is { } provider
                ? SaveAsync(provider, options)
                : Task.FromResult<IPickedDocument?>(null),
            sp.GetRequiredService<RecordumOptions>().TempDirectory));
        services.AddSingleton<IOpenFileDialog>(sp => new PhoneOpenFileDialog(
            options => TopLevel.GetTopLevel(sp.GetRequiredService<PhoneNavigator>().Shell)?.StorageProvider is { } provider
                ? OpenAsync(provider, options)
                : Task.FromResult<IReadOnlyList<IPickedDocument>>([]),
            sp.GetRequiredService<RecordumOptions>().TempDirectory));
        // I backup automatici del telefono: due file scelti una volta, riscritti a turno.
        services.AddSingleton(sp => new PhoneBackupDocuments(
            options => OnStorageAsync(sp, provider => SaveAsync(provider, options)),
            bookmark => OnStorageAsync(sp, provider => ReopenAsync(provider, bookmark), needed: true),
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<AutoBackupGate>(),
            sp.GetRequiredService<RecordumOptions>().TempDirectory));
        // Il telefono si apre per pochi secondi: il primo controllo non può aspettare i due minuti del computer.
        services.AddSingleton(new BackupSchedulerOptions { InitialDelay = TimeSpan.FromSeconds(10) });
        services.AddSingleton<IAutoBackupDocuments>(sp => sp.GetRequiredService<PhoneBackupDocuments>());
        services.AddSingleton<IAutoBackupDestination>(sp => sp.GetRequiredService<PhoneBackupDocuments>());
        services.AddSingleton<IExportDialogLauncher, NullExportDialogLauncher>();
        services.AddSingleton<ISaveFileDialog, NullSaveFileDialog>();
        services.AddSingleton<IFolderPicker, NullFolderPicker>();
        services.AddSingleton<IFolderOpener, NullFolderOpener>();
        services.AddSingleton(ShortcutList.None);

        services.AddSingleton<SecurityPreferences>();
        services.AddSingleton<IPassphraseCheck, PassphraseCheck>();
        services.AddSingleton<PassphraseAttempts>();
        services.AddSingleton<AppLockViewModel>();
        services.AddTransient<PassphraseReminderViewModel>();
        services.AddTransient<SecuritySettingsViewModel>();

        return services;
    }

    /// <summary>Lo scheduler gira sul pool, ma il selettore si prende dalla finestra: sul thread dell'interfaccia. Senza una finestra
    /// un selettore e' annullato, mentre un file da riscrivere (<paramref name="needed"/>) e' un guasto da dire.</summary>
    internal static Task<IPickedDocument?> OnStorageAsync(
        IServiceProvider services, Func<IStorageProvider, Task<IPickedDocument?>> use, bool needed = false) =>
        Dispatcher.UIThread.InvokeAsync(() =>
            TopLevel.GetTopLevel(services.GetRequiredService<PhoneNavigator>().Shell)?.StorageProvider is { } provider ? use(provider)
            : needed ? throw new IOException("The app has no window: its documents cannot be reached now.")
            : Task.FromResult<IPickedDocument?>(null));

    private static async Task<IPickedDocument?> ReopenAsync(IStorageProvider provider, string bookmark) =>
        await provider.OpenFileBookmarkAsync(bookmark).ConfigureAwait(false) is { } file ? new StorageFileDocument(file) : null;

    private static async Task<IPickedDocument?> SaveAsync(IStorageProvider provider, FilePickerSaveOptions options) =>
        await provider.SaveFilePickerAsync(options).ConfigureAwait(false) is { } file ? new StorageFileDocument(file) : null;

    private static async Task<IReadOnlyList<IPickedDocument>> OpenAsync(IStorageProvider provider, FilePickerOpenOptions options) =>
        [.. (await provider.OpenFilePickerAsync(options).ConfigureAwait(false)).Select(f => new StorageFileDocument(f))];

}
