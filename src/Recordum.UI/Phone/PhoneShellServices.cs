using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.UI.Phone;
using Recordum.UI.Services.Null;

namespace Recordum.UI.Bootstrap;

/// <summary>Registrazioni della testa telefono: servizi Avalonia comuni, <see cref="PhoneNavigator"/>,
/// selettori di sistema e pagine di backup/ripristino; restano Null i selettori di cartelle (onda 5).</summary>
public static class PhoneShellServices
{
    public static IServiceCollection AddRecordumPhoneShell(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddRecordumAvaloniaCommon();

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
        services.AddSingleton<IFolderPicker, NullFolderPicker>();
        services.AddSingleton<IFolderOpener, NullFolderOpener>();

        return services;
    }

    private static async Task<IPickedDocument?> SaveAsync(IStorageProvider provider, FilePickerSaveOptions options) =>
        await provider.SaveFilePickerAsync(options).ConfigureAwait(false) is { } file ? new StorageFileDocument(file) : null;

    private static async Task<IReadOnlyList<IPickedDocument>> OpenAsync(IStorageProvider provider, FilePickerOpenOptions options) =>
        [.. (await provider.OpenFilePickerAsync(options).ConfigureAwait(false)).Select(f => new StorageFileDocument(f))];

}
