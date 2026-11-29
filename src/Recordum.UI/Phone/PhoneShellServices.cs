using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.UI.Phone;
using Recordum.UI.Services.Null;

namespace Recordum.UI.Bootstrap;

/// <summary>Registrazioni della testa telefono: servizi Avalonia comuni, <see cref="PhoneNavigator"/>
/// e segnaposto Null per ciò che arriva nei task successivi.</summary>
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
        services.AddSingleton<IBackupDialogLauncher, NullBackupDialogLauncher>();
        services.AddSingleton<IBackupSaveFileDialog, NullBackupSaveFileDialog>();
        services.AddSingleton<IOpenFileDialog, NullOpenFileDialog>();
        services.AddSingleton<IFolderPicker, NullFolderPicker>();
        services.AddSingleton<IFolderOpener, NullFolderOpener>();

        return services;
    }
}
