using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.UI.Services;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Settings;
using Xunit;
using static Recordum.UI.Tests.Settings.SettingsHarness;

namespace Recordum.UI.Tests.Settings;

/// <summary>Le Impostazioni a categorie (spec UX §7.3): elenco a sinistra, pagina a destra.</summary>
public class SettingsWindowTests
{
    private static readonly PrivateDbHost Host = new("set-window");

    public static TheoryData<SettingsCategoryId, Type> Pages => new()
    {
        { SettingsCategoryId.General, typeof(GeneralPage) },
        { SettingsCategoryId.Appearance, typeof(AppearancePage) },
        { SettingsCategoryId.Diary, typeof(DiaryPhotosPage) },
        { SettingsCategoryId.Backup, typeof(DataAndBackupPage) },
        { SettingsCategoryId.Security, typeof(ComputerSecurityPage) },
        { SettingsCategoryId.Sync, typeof(SyncPage) },
        { SettingsCategoryId.About, typeof(AboutPage) },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Pages))]
    public async Task Every_category_has_its_page_under_its_name(SettingsCategoryId id, Type page)
    {
        using var culture = TestCulture.Pin();
        var (window, shown) = await OpenAsync(Host.Provider, id);
        try
        {
            var category = ViewModel(window).Categories.Single(c => c.Id == id);
            Find<ListBox>(window, "CategoryList").SelectedItem.Should().BeSameAs(category);
            Find<TextBlock>(window, "PageTitle").Text.Should().Be(category.Name);
            window.GetVisualDescendants().OfType<Control>().Single(page.IsInstanceOfType).Bounds.Width.Should().BeGreaterThan(300);
            AccessibilityProbe.Problems(window).Should().BeEmpty("ogni comando ha un nome vero per il lettore di schermo");
        }
        finally { await CloseAsync(window, shown); }
    }

    [AvaloniaFact]
    public async Task With_nothing_asked_it_opens_on_the_first_category()
    {
        var (window, shown) = await OpenAsync(Host.Provider);
        try { ViewModel(window).SelectedCategory!.Id.Should().Be(SettingsCategoryId.General); }
        finally { await CloseAsync(window, shown); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_window_does_not_wait_for_a_slow_page_and_says_so_only_after_a_while(bool aWhileHasPassed)
    {
        // Il portachiavi di Linux può aspettare la sua finestra di sblocco: le Impostazioni sono già aperte.
        using var culture = TestCulture.Pin();
        var slow = new TaskCompletionSource<object>();
        var host = new PrivateDbHost("set-slow", s => s.AddTransient(_ => new SettingsWindowViewModel(
            [new SettingsCategory(SettingsCategoryId.Security, "Lenta", "Icon.ShieldCheck", _ => slow.Task)])));
        var launcher = new AvaloniaSettingsWindowLauncher(host.Provider, () => null);
        Window? window = null;
        launcher.WindowCreatedForTests += w =>
        {
            window = w;
            ((SettingsWindow)w).SlowPage = aWhileHasPassed ? TimeSpan.FromMilliseconds(1) : TimeSpan.FromHours(1);
        };
        var shown = launcher.ShowAsync();
        await WaitAsync(() => window is { IsVisible: true });
        try
        {
            var loading = Find<TextBlock>(window!, "LoadingText");
            if (aWhileHasPassed)
            {
                await WaitAsync(() => loading.IsVisible);
                loading.Text.Should().Be("Un momento…");
            }
            else
            {
                loading.IsVisible.Should().BeFalse("una pagina veloce non deve lampeggiare");
            }

            slow.SetResult(ShortcutList.None);
            await WaitAsync(() => window!.DataContext is SettingsWindowViewModel { IsLoading: false });
            loading.IsVisible.Should().BeFalse();
        }
        finally { window!.Close(); await shown; }
    }

    [AvaloniaFact]
    public async Task A_page_that_cannot_be_read_says_so()
    {
        using var culture = TestCulture.Pin();
        var host = new PrivateDbHost("set-broken", s => s.AddTransient(_ => new SettingsWindowViewModel(
            [new SettingsCategory(SettingsCategoryId.Security, "Rotta", "Icon.ShieldCheck", _ => throw new InvalidOperationException("boom"))])));
        var (window, shown) = await OpenAsync(host.Provider);
        try
        {
            var error = Find<TextBlock>(window, "ErrorText");
            error.IsEffectivelyVisible.Should().BeTrue();
            error.Text.Should().Be(Strings.Settings_LoadFailed);
        }
        finally { await CloseAsync(window, shown); }
    }

    [AvaloniaFact]
    public async Task A_choice_that_could_not_be_saved_is_said_on_the_page()
    {
        using var culture = TestCulture.Pin();
        var broken = false;
        var host = new PrivateDbHost("set-unsaved", s => s.AddScoped<IAppSettingService>(sp =>
            new StubbornSettings(ActivatorUtilities.CreateInstance<Recordum.Data.Services.AppSettingService>(sp), () => broken)));
        var (window, shown) = await OpenAsync(host.Provider, SettingsCategoryId.General);
        try
        {
            var error = Find<TextBlock>(window, "SaveFailedText");
            error.IsVisible.Should().BeFalse();
            broken = true;
            Find<RadioButton>(window, "LanguageEnglish").IsChecked = true;
            await WaitAsync(() => error.IsEffectivelyVisible);
            error.Text.Should().Be(Strings.Settings_SaveFailed);
            NothingSticksOut(window);

            broken = false;
            Find<RadioButton>(window, "LanguageItalian").IsChecked = true;
            await WaitAsync(() => !error.IsVisible);
        }
        finally { await CloseAsync(window, shown); }
    }

    private sealed class StubbornSettings(IAppSettingService inner, Func<bool> broken) : IAppSettingService
    {
        public ValueTask<string?> GetAsync(string key, CancellationToken ct = default) => inner.GetAsync(key, ct);
        public ValueTask SetAsync(string key, string value, CancellationToken ct = default)
            => broken() ? throw new InvalidOperationException("database is locked") : inner.SetAsync(key, value, ct);
        public ValueTask<T?> GetEnumAsync<T>(string key, CancellationToken ct = default) where T : struct, Enum => inner.GetEnumAsync<T>(key, ct);
        public ValueTask SetEnumAsync<T>(string key, T value, CancellationToken ct = default) where T : struct, Enum
            => broken() ? throw new InvalidOperationException("database is locked") : inner.SetEnumAsync(key, value, ct);
    }

    [AvaloniaFact]
    public async Task The_arrows_move_between_the_categories()
    {
        var (window, shown) = await OpenAsync(Host.Provider);
        try
        {
            window.GetVisualDescendants().OfType<ListBoxItem>().First().Focus();
            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            await WaitAsync(() => ViewModel(window) is { IsLoading: false, SelectedCategory.Id: SettingsCategoryId.Appearance });
            Page<AppearancePage>(window).IsVisible.Should().BeTrue();
        }
        finally { await CloseAsync(window, shown); }
    }

    [AvaloniaFact]
    public async Task Another_category_starts_from_its_top()
    {
        var (window, shown) = await OpenAsync(Host.Provider, SettingsCategoryId.Appearance, height: 420);
        try
        {
            var scroll = Find<ScrollViewer>(window, "PageScroll");
            scroll.Offset = new Vector(0, 200);
            PrivateDbHost.Pump();
            scroll.Offset.Y.Should().BeGreaterThan(0, "la pagina Aspetto è più alta della finestra");

            await ViewModel(window).SelectAsync(SettingsCategoryId.Sync);
            PrivateDbHost.Pump();
            scroll.Offset.Y.Should().Be(0);
        }
        finally { await CloseAsync(window, shown); }
    }

    [AvaloniaFact]
    public async Task Closing_the_window_keeps_what_was_being_written()
    {
        var host = new PrivateDbHost("set-close");
        var (window, shown) = await OpenAsync(host.Provider, SettingsCategoryId.General);
        var box = Find<TextBox>(window, "DayStartBox");
        box.Focus();
        box.SelectAll();
        window.KeyTextInput("4.30");
        PrivateDbHost.Pump();
        var general = (GeneralSettingsViewModel)ViewModel(window).Page!;

        await CloseAsync(window, shown);
        await general.PendingWrite;

        await using var scope = host.Provider.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<IAppSettingService>().GetAsync("daily_reset_time")).Should().Be("04:30");
    }

    [AvaloniaTheory]
    [InlineData("0", "00:00")]
    [InlineData("0.00", "00:00")]
    [InlineData("25:99", "25:99")]
    public async Task Leaving_a_field_shows_what_was_understood_even_when_nothing_changed(string typed, string shown)
    {
        // Il valore capito è quello che c'era già: per il binding non è cambiato niente, e a schermo restava «0».
        using var culture = TestCulture.Pin();
        var host = new PrivateDbHost("set-understood");
        var (window, closed) = await OpenAsync(host.Provider, SettingsCategoryId.General);
        try
        {
            var box = Find<TextBox>(window, "DayStartBox");
            box.Text.Should().Be("00:00");
            box.Focus();
            box.SelectAll();
            window.KeyTextInput(typed);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            PrivateDbHost.Pump();

            box.IsFocused.Should().BeFalse();
            box.Text.Should().Be(shown);
        }
        finally { await CloseAsync(window, closed); }
    }

    [AvaloniaFact]
    public async Task An_hour_with_AM_reads_whole_in_its_box()
    {
        using var culture = TestCulture.Pin("en-US");
        var (window, closed) = await OpenAsync(Host.Provider, SettingsCategoryId.General);
        try
        {
            var box = Find<TextBox>(window, "DayStartBox");
            box.Text!.Replace('\u202f', ' ').Should().Be("12:00 AM");
            box.MaxLength.Should().BeGreaterThan(8, "«12:00 a. m.» è più lungo");
            var text = box.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Single();
            var room = box.Bounds.Width - box.Padding.Left - box.Padding.Right - box.BorderThickness.Left - box.BorderThickness.Right;
            text.TextLayout.WidthIncludingTrailingWhitespace.Should().BeLessThan(room - 4, "resta un filo per il cursore");
        }
        finally { await CloseAsync(window, closed); }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Pages))]
    public async Task At_its_smallest_nothing_sticks_out(SettingsCategoryId id, Type page)
    {
        using var culture = TestCulture.Pin();
        page.Should().NotBeNull();
        var (window, shown) = await OpenAsync(Host.Provider, id, width: 640, height: 420);
        try
        {
            window.ClientSize.Width.Should().Be(640);
            NothingSticksOut(window);
        }
        finally { await CloseAsync(window, shown); }
    }

    [AvaloniaFact]
    public void The_shortcuts_listed_are_the_ones_the_window_answers()
    {
        using var culture = TestCulture.Pin();
        var listed = Host.Provider.GetRequiredService<ShortcutList>().Rows;
        var keys = string.Join(" ", listed.Select(r => r.Keys));

        var bindings = new Recordum.UI.Views.MainWindow().KeyBindings;
        bindings.Should().NotBeEmpty();
        foreach (var binding in bindings)
        {
            var gesture = binding.Gesture.ToString().Replace("OemComma", ",", StringComparison.Ordinal);
            if (gesture is ['C', 't', 'r', 'l', '+', 'D', var digit]) gesture = "Ctrl+" + digit;
            if (gesture == "Ctrl+Shift+B") gesture = Recordum.Presentation.Resources.Strings.Shortcut_Key_CtrlShiftB;
            keys.Should().Contain(gesture, "una scorciatoia che c'è si deve poter scoprire");
        }

        listed.Select(r => r.Description).Should().OnlyHaveUniqueItems().And.NotContain(string.Empty);
    }

    [AvaloniaFact]
    public async Task About_opens_the_data_folder_copies_the_details_and_lists_the_shortcuts()
    {
        using var culture = TestCulture.Pin();
        var opened = new List<string>();
        var copied = new List<string>();
        var host = new PrivateDbHost("set-about", s =>
        {
            s.AddSingleton<IFolderOpener>(new RecordingOpener(opened));
            s.AddSingleton<IClipboard>(new RecordingClipboard(copied));
        });
        var (window, shown) = await OpenAsync(host.Provider, SettingsCategoryId.About, height: 1200);
        try
        {
            var about = (AboutViewModel)ViewModel(window).Page!;
            Press(window, "OpenDataFolderButton");
            opened.Should().Equal(about.DataFolder);

            Press(window, "CopyDetailsButton");
            copied.Should().ContainSingle().Which.Should().StartWith("Recordum: ");
            Find<TextBlock>(window, "DetailsCopiedText").IsEffectivelyVisible.Should().BeTrue();

            Find<ItemsControl>(window, "ShortcutRows").ItemCount.Should().BeGreaterThan(10);
        }
        finally { await CloseAsync(window, shown); }
    }

    [AvaloniaFact]
    public async Task Lowering_the_protection_asks_for_the_passphrase_inside_the_page()
    {
        using var culture = TestCulture.Pin();
        var keys = new ScriptedKeys(DeviceUnlockMode.PassphraseEachTime);
        var host = new PrivateDbHost("set-confirm", s => s.AddSingleton<IDeviceKeyAccess>(keys));
        var (window, shown) = await OpenAsync(host.Provider, SettingsCategoryId.Security);
        try
        {
            var vm = (SecuritySettingsViewModel)ViewModel(window).Page!;
            Find<Control>(window, "ConfirmPanel").IsEffectivelyVisible.Should().BeFalse();

            var choosing = vm.Opening.SelectCommand.ExecuteAsync(vm.Opening.Choices.Single(c => c.Value == (int)DeviceUnlockMode.Remembered));
            await WaitAsync(() => Find<Control>(window, "ConfirmPanel").IsEffectivelyVisible);
            Find<TextBox>(window, "ConfirmPassphraseBox").IsFocused.Should().BeTrue("si può scrivere subito");
            var confirm = Find<Button>(window, "ConfirmPassphraseButton");
            var cancel = Find<Button>(window, "ConfirmCancelButton");
            confirm.TranslatePoint(default, window)!.Value.Y.Should().BeApproximately(cancel.TranslatePoint(default, window)!.Value.Y, 0.5,
                "sul computer i due comandi stanno affiancati, come nelle altre finestre");
            confirm.TranslatePoint(default, window)!.Value.X.Should().BeGreaterThan(cancel.TranslatePoint(default, window)!.Value.X);
            confirm.Bounds.Height.Should().BeLessThan(40);
            ScreenshotProbeTests.Capture(window, "settings-security-confirm-light");

            // Lasciare la pagina equivale ad annullare: tornando non resta un campo passphrase aperto.
            await ViewModel(window).SelectAsync(SettingsCategoryId.General);
            PrivateDbHost.Pump();
            vm.IsConfirmingPassphrase.Should().BeFalse();
            await choosing;
            keys.Mode.Should().Be(DeviceUnlockMode.PassphraseEachTime, "non è stata data nessuna conferma");
        }
        finally { await CloseAsync(window, shown); }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Pages))]
    public async Task Png_of_every_category(SettingsCategoryId id, Type page)
    {
        using var culture = TestCulture.Pin();
        page.Should().NotBeNull();
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var (window, shown) = await OpenAsync(Host.Provider, id, variant);
            try
            {
                window.ActualThemeVariant.Should().Be(variant);
                ScreenshotProbeTests.Capture(window, $"settings-{id}-{variant}".ToLowerInvariant());
            }
            finally { await CloseAsync(window, shown); }
        }
    }

    private static void Press(Window window, string button)
    {
        var b = Find<Button>(window, button);
        b.IsEffectivelyVisible.Should().BeTrue();
        b.Command!.Execute(b.CommandParameter);
        PrivateDbHost.Pump();
    }

    private sealed class RecordingOpener(List<string> opened) : IFolderOpener
    {
        public bool IsAvailable => true;
        public Task OpenAsync(string folder) { opened.Add(folder); return Task.CompletedTask; }
    }

    private sealed class RecordingClipboard(List<string> copied) : IClipboard
    {
        public void SetText(string text) => copied.Add(text);
    }

    private sealed class ScriptedKeys(DeviceUnlockMode mode) : IDeviceKeyAccess
    {
        public DeviceUnlockMode Mode { get; private set; } = mode;
        public IReadOnlyList<DeviceUnlockMode> SupportedModes => [DeviceUnlockMode.Remembered, DeviceUnlockMode.PassphraseEachTime];
        public DeviceUnlockMode? ProposedMode => DeviceUnlockMode.Remembered;
        public bool CanHideInRecents => false;
        public bool IsConfirmingUser => false;
        public Task<DeviceUnlockMode> GetModeAsync(CancellationToken ct = default) => Task.FromResult(Mode);
        public Task SetModeAsync(DeviceUnlockMode mode, CancellationToken ct = default) { Mode = mode; return Task.CompletedTask; }
        public Task<bool> ConfirmUserAsync(CancellationToken ct = default) => Task.FromResult(false);
    }
}
