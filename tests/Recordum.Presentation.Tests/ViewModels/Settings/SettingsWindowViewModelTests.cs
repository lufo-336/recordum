using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Settings;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Settings;

/// <summary>Impostazioni a categorie (spec 7.3): l'elenco a sinistra, e a destra solo la categoria aperta.</summary>
public class SettingsWindowViewModelTests
{
    private static SettingsCategory Category(SettingsCategoryId id, Func<CancellationToken, Task<object>>? open) =>
        new(id, id.ToString(), "Icon.Info", open);

    private static SettingsCategory Ready(SettingsCategoryId id, object content) =>
        Category(id, _ => Task.FromResult(content));

    // I contenuti si risolvono solo aprendo la categoria: elencarle non chiede niente al contenitore.
    private static IReadOnlyList<SettingsCategory> RealCategories(bool runsSync) =>
        SettingsCategories.Create(new ServiceCollection().BuildServiceProvider(), runsSync);

    [Fact]
    public void Categories_come_in_the_order_people_look_for_them_and_none_is_coming_soon()
    {
        var categories = RealCategories(runsSync: true);

        categories.Select(c => c.Id).Should().Equal(
            SettingsCategoryId.General,
            SettingsCategoryId.Appearance,
            SettingsCategoryId.Diary,
            SettingsCategoryId.Backup,
            SettingsCategoryId.Security,
            SettingsCategoryId.Sync,
            SettingsCategoryId.About);
        categories.Should().OnlyContain(c => c.IsEnabled);
        categories.Select(c => c.Name).Should().OnlyHaveUniqueItems().And.NotContain(string.Empty);
    }

    [Fact]
    public void Where_the_head_does_not_merge_Sync_is_listed_but_closed()
    {
        var categories = RealCategories(runsSync: false);

        categories.Where(c => !c.IsEnabled).Select(c => c.Id).Should().Equal(SettingsCategoryId.Sync);
    }

    [Theory]
    [InlineData(null, SettingsCategoryId.General)]
    [InlineData(SettingsCategoryId.Backup, SettingsCategoryId.Backup)]
    [InlineData(SettingsCategoryId.Sync, SettingsCategoryId.General)]      // chiusa: si apre la prima
    [InlineData(SettingsCategoryId.Security, SettingsCategoryId.General)]  // non c'è: la prima
    public async Task Opening_lands_on_the_category_asked_for_or_on_the_first(SettingsCategoryId? asked, SettingsCategoryId landed)
    {
        var vm = new SettingsWindowViewModel(
        [
            Ready(SettingsCategoryId.General, "general"),
            Ready(SettingsCategoryId.Backup, "backup"),
            Category(SettingsCategoryId.Sync, open: null),
        ]);

        await vm.SelectAsync(asked);

        vm.SelectedCategory!.Id.Should().Be(landed);
        vm.Page.Should().Be(landed == SettingsCategoryId.Backup ? "backup" : "general");
    }

    [Fact]
    public async Task Only_the_category_shown_is_read_and_only_once()
    {
        int general = 0, backup = 0, about = 0;
        var vm = new SettingsWindowViewModel(
        [
            Category(SettingsCategoryId.General, _ => { general++; return Task.FromResult<object>("general"); }),
            Category(SettingsCategoryId.Backup, _ => { backup++; return Task.FromResult<object>("backup"); }),
            Category(SettingsCategoryId.About, _ => { about++; return Task.FromResult<object>("about"); }),
        ]);

        await vm.SelectAsync(SettingsCategoryId.Backup);
        (general, backup, about).Should().Be((0, 1, 0));

        await vm.SelectAsync(SettingsCategoryId.General);
        await vm.SelectAsync(SettingsCategoryId.Backup);
        (general, backup, about).Should().Be((1, 1, 0));
        vm.Page.Should().Be("backup");
    }

    [Fact]
    public async Task Choosing_a_category_in_the_list_opens_it()
    {
        var vm = new SettingsWindowViewModel([Ready(SettingsCategoryId.General, "general"), Ready(SettingsCategoryId.About, "about")]);
        await vm.SelectAsync(null);

        vm.SelectedCategory = vm.Categories[1];   // il ListBox scrive la proprietà, non chiama SelectAsync
        await vm.Opening;

        vm.Page.Should().Be("about");
    }

    [Fact]
    public async Task While_a_category_is_being_read_the_window_says_so_and_shows_no_page()
    {
        var keyring = new TaskCompletionSource<object>();
        var vm = new SettingsWindowViewModel([Category(SettingsCategoryId.Security, _ => keyring.Task)]);

        var opening = vm.SelectAsync(null);
        vm.IsLoading.Should().BeTrue();
        vm.Page.Should().BeNull();

        keyring.SetResult("security");
        await opening;
        vm.IsLoading.Should().BeFalse();
        vm.Page.Should().Be("security");
    }

    [Fact]
    public async Task A_slow_category_left_behind_never_covers_the_one_shown_now()
    {
        var keyring = new TaskCompletionSource<object>();
        var vm = new SettingsWindowViewModel(
            [Category(SettingsCategoryId.Security, _ => keyring.Task), Ready(SettingsCategoryId.About, "about")]);

        var slow = vm.SelectAsync(SettingsCategoryId.Security);
        await vm.SelectAsync(SettingsCategoryId.About);
        keyring.SetResult("security");
        await slow;

        vm.Page.Should().Be("about");
        vm.IsLoading.Should().BeFalse();
    }

    [Fact]
    public async Task A_category_that_cannot_be_read_says_so_and_is_tried_again_when_reopened()
    {
        var attempts = 0;
        var vm = new SettingsWindowViewModel(
        [
            Category(SettingsCategoryId.Security, _ => ++attempts == 1
                ? Task.FromException<object>(new InvalidOperationException("keyring"))
                : Task.FromResult<object>("security")),
            Ready(SettingsCategoryId.About, "about"),
        ]);

        await vm.SelectAsync(SettingsCategoryId.Security);
        vm.ErrorMessage.Should().Be(Strings.Settings_LoadFailed);
        vm.Page.Should().BeNull();
        vm.IsLoading.Should().BeFalse();

        await vm.SelectAsync(SettingsCategoryId.About);
        vm.ErrorMessage.Should().BeNull();

        await vm.SelectAsync(SettingsCategoryId.Security);
        vm.ErrorMessage.Should().BeNull();
        vm.Page.Should().Be("security");
    }
}
