using FluentAssertions;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Manifest;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Settings;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Settings;

/// <summary>Impostazioni › Informazioni: versione, dove stanno i dati, scorciatoie, dettagli per chi segnala un problema.</summary>
public class AboutViewModelTests
{
    private sealed record Sut(AboutViewModel Vm, FakeClipboardDiag Clipboard, FakeFolderOpener Folders);

    private static Sut Create(
        FakeBackupLogService? backups = null, FakePluginManagerDiag? plugins = null, FakeFolderOpener? folders = null,
        ShortcutList? shortcuts = null, FakeBackupStoragePaths? paths = null)
    {
        var clipboard = new FakeClipboardDiag();
        folders ??= new FakeFolderOpener();
        var settings = new FakeAppSettingService { Store = { ["schema_version"] = "2.21" } };
        return new Sut(new AboutViewModel(settings, new FakeThemeService(), paths ?? new FakeBackupStoragePaths(),
            backups ?? new FakeBackupLogService(), plugins ?? new FakePluginManagerDiag(), clipboard, folders, shortcuts ?? ShortcutList.None), clipboard, folders);
    }

    [Theory]
    [InlineData("1.2.0+8f86b45f8ac489364d8a67bb559d2db56e09d0fe", "1.2.0", "8f86b45f")]
    [InlineData("1.2.0-beta.1+8f86b45f", "1.2.0-beta.1", "8f86b45f")]
    [InlineData("1.2.0", "1.2.0", null)]
    [InlineData(null, "0.0.0", null)]
    public void Version_and_commit_are_read_from_the_build(string? informational, string version, string? commit)
    {
        AppBuild.Parse(informational).Should().Be(new AppBuild(version, commit));
    }

    [Fact]
    public void This_build_knows_its_version()
    {
        AppBuild.Current.Version.Should().MatchRegex(@"^\d+\.\d+\.\d+");
    }

    [Fact]
    public async Task The_data_folder_is_named_and_opens()
    {
        var s = Create();
        await s.Vm.LoadAsync();

        s.Vm.DataFolder.Replace('\\', '/').Should().Be("C:/fake");
        s.Vm.CanOpenDataFolder.Should().BeTrue();
        await s.Vm.OpenDataFolderCommand.ExecuteAsync(null);
        s.Folders.Opened.Should().Equal(s.Vm.DataFolder);
    }

    [Fact]
    public void Where_no_file_manager_can_open_it_the_folder_is_not_offered()
    {
        Create(folders: new FakeFolderOpener { IsAvailable = false }).Vm.CanOpenDataFolder.Should().BeFalse();
    }

    [Fact]
    public void Shortcuts_are_listed_only_where_there_is_a_keyboard()
    {
        Create().Vm.HasShortcuts.Should().BeFalse();

        var vm = Create(shortcuts: new ShortcutList([new ShortcutRow("Ctrl+N", "New habit")])).Vm;
        vm.HasShortcuts.Should().BeTrue();
        vm.Shortcuts.Should().Equal(new ShortcutRow("Ctrl+N", "New habit"));
    }

    [Fact]
    public async Task Details_hold_what_a_report_needs_and_stay_in_English()
    {
        var backups = new FakeBackupLogService();
        backups.Rows.Add(new BackupLog { Id = Guid.NewGuid(), CreatedAt = new DateTime(2026, 5, 28, 10, 30, 0, DateTimeKind.Utc), Kind = "Manual" });
        var plugins = new FakePluginManagerDiag();
        plugins.Manifests.Add(Manifest("io.recordum.chart-engine", "3.10.0"));
        var s = Create(backups, plugins);
        await s.Vm.LoadAsync();

        s.Vm.Details.Select(r => r.Label).Should().Equal(
            "Recordum", "Database schema", "System", ".NET", "Theme", "Language and format", "Data folder", "Last backup", "Plugins");
        Value(s.Vm, "Database schema").Should().Be("2.21");
        Value(s.Vm, "Last backup").Should().Be("2026-05-28 10:30 UTC (Manual)");
        Value(s.Vm, "Plugins").Should().Be("io.recordum.chart-engine 3.10.0");
    }

    [Fact]
    public async Task Without_backups_or_plugins_the_details_say_none()
    {
        var s = Create();
        await s.Vm.LoadAsync();

        Value(s.Vm, "Last backup").Should().Be("none");
        Value(s.Vm, "Plugins").Should().Be("none");
    }

    [Fact]
    public async Task Copied_details_do_not_carry_the_name_of_the_account()
    {
        // La cartella personale porta il nome dell'utente: chi incolla i dettagli in una segnalazione pubblica non lo sa.
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var s = Create(paths: new FakeBackupStoragePaths { Root = Path.Combine(home, "recordum-data") });
        await s.Vm.LoadAsync();

        s.Vm.CopyDetailsCommand.Execute(null);

        s.Clipboard.LastText.Should().NotContain(home).And.Contain("~");
        s.Vm.DataFolder.Should().StartWith(home, "sulla pagina il percorso è quello vero");
    }

    [Fact]
    public async Task Copying_takes_every_line_and_says_it_did()
    {
        var s = Create();
        await s.Vm.LoadAsync();
        s.Vm.DetailsCopied.Should().BeFalse();

        s.Vm.CopyDetailsCommand.Execute(null);

        s.Clipboard.LastText!.Split('\n').Should().HaveCount(s.Vm.Details.Count).And.Contain(l => l.StartsWith("Database schema: ", StringComparison.Ordinal));
        s.Vm.DetailsCopied.Should().BeTrue();
    }

    [Fact]
    public async Task Opening_the_page_twice_does_not_repeat_the_details()
    {
        var s = Create();
        await s.Vm.LoadAsync();
        await s.Vm.LoadAsync();

        s.Vm.Details.Select(r => r.Label).Should().OnlyHaveUniqueItems();
    }

    private static string Value(AboutViewModel vm, string label) => vm.Details.Single(r => r.Label == label).Value;

    private static PluginManifest Manifest(string id, string version) => new()
    {
        SchemaVersion = "1",
        Id = id,
        Name = id,
        Version = version,
        Publisher = new ManifestPublisher { Id = "recordum", DisplayName = "Recordum" },
        MinRecordumVersion = "3.10.0",
        Entry = "entry.dll",
    };
}
