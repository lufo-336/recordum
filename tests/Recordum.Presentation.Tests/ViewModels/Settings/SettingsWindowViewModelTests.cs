using FluentAssertions;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.DiagnosticInfo;
using Recordum.Presentation.ViewModels.Settings;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Settings;

public class SettingsWindowViewModelTests
{
    private static SettingsWindowViewModel BuildVm(SecuritySettingsViewModel? security = null)
    {
        var settings = new FakeAppSettingService();
        var theme = new FakeThemeService();
        var appearance = new SettingsViewModel(theme, new FakeAppFontService());
        var general = new GeneralSettingsViewModel(settings, new CultureService(settings), new FakeClock());
        var backup = new BackupSettingsViewModel(
            settings,
            new FakeAutoBackupKeyStore(),
            new FakeBackupSchedulerRunner(),
            new FakeFolderPicker(),
            new FakeBackupStoragePaths());
        var diagnostics = new DiagnosticInfoViewModel(
            settings,
            theme,
            new FakeEditorAvailability(available: false),
            new FakeBackupStoragePaths(),
            new FakeBackupLogService(),
            new FakePluginManagerDiag(),
            new FakeClipboardDiag());

        return new SettingsWindowViewModel(appearance, general, backup, diagnostics, security);
    }

    [Fact]
    public void Security_category_is_absent_by_default()
    {
        var vm = BuildVm();

        vm.Categories.Select(c => c.Id).Should().NotContain(SettingsCategoryId.Security);
        vm.Categories.Select(c => c.Id).Should().Equal(
            SettingsCategoryId.Appearance,
            SettingsCategoryId.General,
            SettingsCategoryId.Backup,
            SettingsCategoryId.Diagnostics,
            SettingsCategoryId.Sync,
            SettingsCategoryId.Plugins,
            SettingsCategoryId.Ai);
    }

    [Fact]
    public void Security_category_is_present_when_the_head_provides_it()
    {
        var security = new SecuritySettingsViewModel(
            new FakeDeviceKeyAccess(DeviceUnlockMode.PassphraseEachTime),
            new SecurityPreferences(new FakeAppSettingService(), new FakeClock()),
            new FakePassphraseCheck("unused"),
            new PassphraseAttempts(new FakeClock()));
        var vm = BuildVm(security);

        vm.Categories.Select(c => c.Id).Should().Equal(
            SettingsCategoryId.Appearance,
            SettingsCategoryId.General,
            SettingsCategoryId.Backup,
            SettingsCategoryId.Diagnostics,
            SettingsCategoryId.Sync,
            SettingsCategoryId.Security,
            SettingsCategoryId.Plugins,
            SettingsCategoryId.Ai);

        var entry = vm.Categories.Single(c => c.Id == SettingsCategoryId.Security);
        entry.IsEnabled.Should().BeTrue();
        entry.Content.Should().BeSameAs(security);
    }
}
