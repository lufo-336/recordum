using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.Presentation.ViewModels.Settings;

/// <summary>Le categorie delle Impostazioni, nell'ordine in cui si cercano (spec 7.3). Le stesse sul computer e sul
/// telefono: cambia solo ciò che la testa sa fare.</summary>
public static class SettingsCategories
{
    /// <summary><paramref name="services"/> è lo scope della finestra aperta; <paramref name="runsSync"/> lo decide la
    /// testa: dove non si unisce la voce resta visibile ma chiusa.</summary>
    public static IReadOnlyList<SettingsCategory> Create(IServiceProvider services, bool runsSync)
    {
        ArgumentNullException.ThrowIfNull(services);
        return
        [
            Of<GeneralSettingsViewModel>(SettingsCategoryId.General, Strings.Settings_Category_General,
                "Icon.SlidersHorizontal", (vm, ct) => vm.LoadAsync(ct)),
            Of<SettingsViewModel>(SettingsCategoryId.Appearance, Strings.Settings_Category_Appearance,
                "Icon.Palette", (vm, ct) => vm.InitializeAsync(ct).AsTask()),
            Of<PhotoImportSettingsViewModel>(SettingsCategoryId.Diary, Strings.Settings_Category_Diary,
                "Icon.BookOpen", (vm, ct) => vm.LoadAsync(ct)),
            Of<DataAndBackupPageViewModel>(SettingsCategoryId.Backup, Strings.Settings_Category_Backup,
                "Icon.Archive", (vm, ct) => vm.LoadAsync(ct)),
            Of<SecuritySettingsViewModel>(SettingsCategoryId.Security, Strings.Settings_Category_Security,
                "Icon.ShieldCheck", (vm, _) => vm.InitializeAsync()),
            runsSync
                ? Of<SyncSettingsViewModel>(SettingsCategoryId.Sync, Strings.Settings_Category_Sync,
                    "Icon.RefreshCw", (vm, ct) => vm.LoadAsync(ct))
                : new SettingsCategory(SettingsCategoryId.Sync, Strings.Settings_Category_Sync, "Icon.RefreshCw", open: null),
            Of<AboutViewModel>(SettingsCategoryId.About, Strings.Settings_Category_About,
                "Icon.Info", (vm, ct) => vm.LoadAsync(ct)),
        ];

        SettingsCategory Of<TViewModel>(SettingsCategoryId id, string name, string icon, Func<TViewModel, CancellationToken, Task> load)
            where TViewModel : class =>
            new(id, name, icon, async ct =>
            {
                var vm = services.GetRequiredService<TViewModel>();
                await load(vm, ct).ConfigureAwait(true);
                return vm;
            });
    }
}
