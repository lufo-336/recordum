using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Backup;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Controls;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.Home;
using Recordum.UI.Views.Settings;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Impostazioni del telefono come elenco e relative pagine di categoria (Task 8a dell'onda 4).</summary>
public class PhoneSettingsPagesTests
{
    private sealed record Shown(Window Window, PhoneShell Shell, PhoneSettingsPage SettingsPage, PhoneNavigator Navigator);

    // La testa del telefono: non unisce, e la sua Home parte compatta.
    private static PrivateDbHost NewDb() => new("phonesettings", s => s.AddRecordumPhoneShell(),
        new FakeAppHead { RunsSync = false, DefaultHomeRows = HomeRows.Compact });

    private static async Task<Shown> ShowAsync(PrivateDbHost db, bool openSettingsTab = true)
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
        if (openSettingsTab) shell.Tabs.SelectedIndex = 3;
        PrivateDbHost.Pump();

        var settingsPage = shell.Settings.Content.Should().BeOfType<PhoneSettingsPage>().Subject;
        await settingsPage.RefreshTask;
        PrivateDbHost.Pump();
        return new Shown(window, shell, settingsPage, navigator);
    }

    private static Button Row(Shown s, SettingsCategoryId id) =>
        s.SettingsPage.GetVisualDescendants().OfType<Button>().Single(b => b.Name == $"Row_{id}");

    private static void Tap(Window window, Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        PrivateDbHost.Pump();
    }

    private static async Task<PhoneSettingsCategoryPage> WaitForCategoryPageAsync(Shown s)
    {
        for (var i = 0; i < 200 && !(s.Shell.Settings.CurrentPage is PhoneSettingsCategoryPage && !s.Shell.Settings.IsNavigating); i++)
        {
            await Task.Delay(10);
            PrivateDbHost.Pump();
        }
        var page = s.Shell.Settings.CurrentPage.Should().BeOfType<PhoneSettingsCategoryPage>().Subject;
        await page.LoadingTask;
        PrivateDbHost.Pump();
        PrivateDbHost.Pump();
        return page;
    }

    private static async Task WaitForSettingsRootAsync(Shown s)
    {
        for (var i = 0; i < 200 && (s.Shell.Settings.StackDepth > 1 || s.Shell.Settings.IsNavigating); i++)
        {
            await Task.Delay(10);
            PrivateDbHost.Pump();
        }
        await s.SettingsPage.RefreshTask;
        PrivateDbHost.Pump();
    }

    private static void AssertPageLayout(Window window, Control root)
    {
        var controls = root.GetVisualDescendants()
            .Where(c => c is TextBlock or Button or TextBox or CheckBox or RadioButton or ItemsControl or RowPreview or DayHeaderView)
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
    }

    [AvaloniaFact]
    public async Task Settings_tab_lists_the_categories_in_order()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var s = await ShowAsync(db);
        try
        {
            List<SettingsCategory> expected;
            using (var scope = db.Provider.CreateScope())
                expected = [.. scope.ServiceProvider.GetRequiredService<SettingsWindowViewModel>().Categories];

            var rows = s.SettingsPage.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Name is not null && b.Name.StartsWith("Row_", StringComparison.Ordinal))
                .ToList();

            rows.Select(r => r.Name).Should().Equal(expected.Select(c => $"Row_{c.Id}"));
            s.SettingsPage.Rows.Select(r => r.Name).Should().Equal(expected.Select(c => c.Name));

            foreach (var category in expected)
            {
                var button = Row(s, category.Id);
                var chevron = button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>()
                    .Single(p => p.Name == "ChevronIcon");
                var status = button.GetVisualDescendants().OfType<TextBlock>()
                    .Single(t => t.Name == "StatusText");

                category.IsEnabled.Should().Be(category.Id != SettingsCategoryId.Sync, "sul telefono manca solo Unisci");
                status.IsVisible.Should().Be(!string.IsNullOrEmpty(status.Text), "una riga vuota sotto il nome lo sposterebbe dal centro");
                if (category.IsEnabled)
                {
                    button.Opacity.Should().Be(1.0);
                    chevron.IsVisible.Should().BeTrue();
                }
                else
                {
                    button.Opacity.Should().BeLessThan(1.0);
                    chevron.IsVisible.Should().BeFalse();
                    status.Text.Should().Be(Strings.Settings_ComingSoon);
                }
            }
        }
        finally { s.Window.Close(); }
    }

    public static TheoryData<SettingsCategoryId, Type> OpenCategories => new()
    {
        { SettingsCategoryId.General, typeof(GeneralPage) },
        { SettingsCategoryId.Appearance, typeof(AppearancePage) },
        { SettingsCategoryId.Diary, typeof(DiaryPhotosPage) },
        { SettingsCategoryId.Backup, typeof(DataAndBackupPage) },
        { SettingsCategoryId.Security, typeof(SecurityPage) },
        { SettingsCategoryId.About, typeof(AboutPage) },
    };

    [AvaloniaTheory]
    [MemberData(nameof(OpenCategories))]
    public async Task Every_open_category_has_its_page_within_the_screen(SettingsCategoryId id, Type page)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        try
        {
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                app.RequestedThemeVariant = variant;
                var s = await ShowAsync(NewDb());
                try
                {
                    Tap(s.Window, Row(s, id));
                    var opened = await WaitForCategoryPageAsync(s);

                    opened.GetVisualDescendants().OfType<Control>().Single(page.IsInstanceOfType).Bounds.Width.Should().BeGreaterThan(300);
                    AssertPageLayout(s.Window, opened);
                    AccessibilityProbe.Problems(opened).Should().BeEmpty("ogni comando ha un nome vero per TalkBack");
                    opened.GetVisualDescendants().OfType<TemplatedControl>().Where(b => b is Button or TextBox)
                        .Where(b => b is not Avalonia.Controls.RepeatButton && b.TemplatedParent is null && b.IsEffectivelyVisible)
                        .Where(b => b.FindAncestorOfType<DayHeaderView>() is null)   // l'anteprima è un disegno, non si tocca
                        .Where(b => b is not ToggleSwitch && b.Bounds.Height < 44)
                        .Select(b => $"{b.Name} {b.Bounds.Height}").Should().BeEmpty("si tocca col pollice");
                    opened.GetVisualDescendants().OfType<DayHeaderView>().Where(h => h.Bounds.Height > 34).Should().BeEmpty("l'anteprima resta com'è nella Home");
                    ScreenshotProbeTests.Capture(s.Window, $"phone-category-{id}-{variant}".ToLowerInvariant());
                }
                finally { s.Window.Close(); }
            }
        }
        finally { app.RequestedThemeVariant = before; }
    }

    [AvaloniaFact]
    public async Task On_the_phone_About_has_no_folder_to_open_and_no_shortcuts()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            Tap(s.Window, Row(s, SettingsCategoryId.About));
            var opened = await WaitForCategoryPageAsync(s);
            var seen = opened.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).Select(c => c.Name).ToList();
            seen.Should().NotContain("OpenDataFolderButton").And.NotContain("ShortcutRows");
            opened.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CopyDetailsButton").IsEffectivelyVisible.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_category_that_cannot_be_read_says_so_instead_of_staying_empty()
    {
        using var _ = TestCulture.Pin();
        var db = new PrivateDbHost("phonesettingsbroken", s =>
        {
            s.AddRecordumPhoneShell();
            s.AddTransient(_ => new SettingsWindowViewModel([new SettingsCategory(SettingsCategoryId.General, "Rotta", "Icon.Settings",
                _ => throw new InvalidOperationException("boom"))]));
        });
        var s = await ShowAsync(db);
        try
        {
            Tap(s.Window, Row(s, SettingsCategoryId.General));
            var opened = await WaitForCategoryPageAsync(s);
            opened.GetVisualDescendants().OfType<TextBlock>().Should().Contain(t => t.IsEffectivelyVisible && t.Text == Strings.Settings_LoadFailed);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Appearance_status_says_theme_and_density()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        await db.Provider.GetRequiredService<HomeRowsPreference>().SetAsync(HomeRows.Compact);
        var s = await ShowAsync(db);
        try
        {
            var status = Row(s, SettingsCategoryId.Appearance)
                .GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "StatusText").Text;

            status.Should().Contain(Strings.Settings_Theme_System);
            status.Should().Contain(Strings.Settings_Appearance_HomeRows_Compact);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Backup_status_says_no_backup_then_the_last_one()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var s = await ShowAsync(db);
        try
        {
            var statusBefore = Row(s, SettingsCategoryId.Backup)
                .GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "StatusText").Text;
            statusBefore.Should().Be(Strings.Phone_Settings_NoBackup);

            // TimestampInterceptor stampiglia CreatedAt con IClock: conta l'ora del FakeClock, non quella assegnata.
            var createdAtUtc = db.Clock.UtcNow.UtcDateTime;
            using (var scope = db.Provider.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<IBackupLogService>().RecordAsync(new BackupLog
                {
                    Id = Guid.NewGuid(),
                    CreatedAt = createdAtUtc,
                    Kind = "Manual",
                    Path = Path.Combine(Path.GetTempPath(), "a.recbak"),
                    SizeBytes = 1024,
                    SchemaVersion = "2.21",
                    AppVersion = "3.10.0",
                });
            }

            // Riapertura della pagina Impostazioni passando da un'altra scheda.
            s.Shell.Tabs.SelectedIndex = 0;
            PrivateDbHost.Pump();
            s.Shell.Tabs.SelectedIndex = 3;
            PrivateDbHost.Pump();
            await s.SettingsPage.RefreshTask;
            PrivateDbHost.Pump();

            var statusAfter = Row(s, SettingsCategoryId.Backup)
                .GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "StatusText").Text;
            var expectedWhen = TimeZoneInfo.ConvertTimeFromUtc(createdAtUtc, db.Clock.LocalTimeZone)
                .ToString("g", CultureInfo.CurrentCulture);
#pragma warning disable CA1863 // la cultura può cambiare nei test
            var expected = string.Format(CultureInfo.CurrentCulture, Strings.Phone_Settings_LastBackup, expectedWhen);
#pragma warning restore CA1863
            statusAfter.Should().Be(expected);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true, "folder", true)]
    [InlineData(true, "failed", true)]
    [InlineData(true, "", false)]
    [InlineData(false, "folder", false)]
    public async Task Backup_status_says_when_the_last_automatic_one_did_not_work(bool enabled, string lastError, bool said)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        using (var scope = db.Provider.CreateScope())
        {
            var settings = scope.ServiceProvider.GetRequiredService<IAppSettingService>();
            await settings.SetAsync("backup.auto.enabled", enabled ? "true" : "false");
            await settings.SetAsync("backup.auto.last_error", lastError);
        }
        var s = await ShowAsync(db);
        try
        {
            var status = Row(s, SettingsCategoryId.Backup).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "StatusText");
            status.Text.Should().Be(said ? Strings.Phone_Settings_LastAutoFailed : Strings.Phone_Settings_NoBackup);
            status.TextLayout.TextLines.Should().ContainSingle().Which.HasCollapsed.Should().BeFalse("a 360 px la frase si legge tutta");
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Tapping_appearance_pushes_its_page_and_back_disposes_the_scope()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var rows = db.Provider.GetRequiredService<HomeRowsPreference>();
        var s = await ShowAsync(db);
        try
        {
            var statusBefore = Row(s, SettingsCategoryId.Appearance)
                .GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "StatusText").Text;
            statusBefore.Should().NotContain(Strings.Settings_Appearance_HomeRows_Marks);

            Tap(s.Window, Row(s, SettingsCategoryId.Appearance));
            var category = await WaitForCategoryPageAsync(s);

            category.Header.Should().Be(Strings.Settings_Category_Appearance);
            var appearance = category.GetVisualDescendants().OfType<AppearancePage>().Should().ContainSingle().Subject;
            appearance.DataContext.Should().BeOfType<SettingsViewModel>();

            appearance.GetVisualDescendants().OfType<RadioButton>().Single(r => r.Name == "RowsMarks").IsChecked = true;
            for (var i = 0; i < 100 && rows.Current != HomeRows.Marks; i++)
            {
                await Task.Delay(10);
                PrivateDbHost.Pump();
            }
            rows.Current.Should().Be(HomeRows.Marks);

            await s.Shell.Settings.PopAsync();
            await WaitForSettingsRootAsync(s);

            s.Shell.Settings.StackDepth.Should().Be(1);
            category.IsDisposed.Should().BeTrue();
            var statusAfter = Row(s, SettingsCategoryId.Appearance)
                .GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "StatusText").Text;
            statusAfter.Should().Contain(Strings.Settings_Appearance_HomeRows_Marks);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Tapping_backup_pushes_its_page_and_back_disposes_the_scope()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            Tap(s.Window, Row(s, SettingsCategoryId.Backup));
            var category = await WaitForCategoryPageAsync(s);

            category.Header.Should().Be(Strings.Settings_Category_Backup);
            category.GetVisualDescendants().OfType<DataAndBackupPage>().Should().ContainSingle()
                .Which.DataContext.Should().BeOfType<DataAndBackupPageViewModel>();

            await s.Shell.Settings.PopAsync();
            await WaitForSettingsRootAsync(s);

            s.Shell.Settings.StackDepth.Should().Be(1);
            category.IsDisposed.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Tapping_a_coming_soon_row_does_nothing()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            Tap(s.Window, Row(s, SettingsCategoryId.Sync));

            s.Shell.Settings.StackDepth.Should().Be(1);
            s.Shell.Settings.CurrentPage.Should().BeSameAs(s.SettingsPage);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Navigator_ShowAsync_opens_the_category()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb(), openSettingsTab: false);
        try
        {
            s.Shell.Tabs.SelectedPage.Should().BeSameAs(s.Shell.Today);

            await s.Navigator.ShowAsync(SettingsCategoryId.Backup);
            var category = await WaitForCategoryPageAsync(s);

            s.Shell.Tabs.SelectedPage.Should().BeSameAs(s.Shell.Settings);
            s.Shell.Settings.StackDepth.Should().Be(2);
            category.CategoryId.Should().Be(SettingsCategoryId.Backup);
            category.GetVisualDescendants().OfType<DataAndBackupPage>().Should().ContainSingle();

            await s.Navigator.ShowAsync(SettingsCategoryId.Backup);
            PrivateDbHost.Pump();

            s.Shell.Settings.StackDepth.Should().Be(2);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Navigator_ShowAsync_switching_category_replaces_stack_and_disposes_previous()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb(), openSettingsTab: false);
        try
        {
            await s.Navigator.ShowAsync(SettingsCategoryId.Appearance);
            var appearance = await WaitForCategoryPageAsync(s);
            appearance.CategoryId.Should().Be(SettingsCategoryId.Appearance);
            s.Shell.Settings.StackDepth.Should().Be(2);

            await s.Navigator.ShowAsync(SettingsCategoryId.Backup);
            var backup = await WaitForCategoryPageAsync(s);

            s.Shell.Settings.StackDepth.Should().Be(2);
            s.Shell.Settings.CurrentPage.Should().BeSameAs(backup);
            s.Shell.Settings.NavigationStack.Should().Contain([s.SettingsPage, backup]);
            backup.CategoryId.Should().Be(SettingsCategoryId.Backup);
            appearance.IsDisposed.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    private sealed class CountingBackupLogService : IBackupLogService
    {
        public int ListCalls { get; private set; }
        public Task RecordAsync(BackupLog row, CancellationToken ct = default) => Task.CompletedTask;
        public Task<IReadOnlyList<BackupLog>> ListAsync(int take = 50, CancellationToken ct = default)
        {
            ListCalls++;
            return Task.FromResult<IReadOnlyList<BackupLog>>([]);
        }
        public Task<BackupLog?> GetAsync(Guid id, CancellationToken ct = default) => Task.FromResult<BackupLog?>(null);
        public Task DeleteAsync(Guid id, CancellationToken ct = default) => Task.CompletedTask;
    }

    [AvaloniaFact]
    public async Task Selecting_settings_tab_refreshes_status_once()
    {
        using var _ = TestCulture.Pin();
        var logs = new CountingBackupLogService();
        var db = new PrivateDbHost("phonesettings-refresh", s => s.AddRecordumPhoneShell().AddSingleton<IBackupLogService>(logs));
        var s = await ShowAsync(db, openSettingsTab: false);
        try
        {
            var before = logs.ListCalls;
            before.Should().Be(1);

            s.Shell.Tabs.SelectedIndex = 3;
            PrivateDbHost.Pump();
            await s.SettingsPage.RefreshTask;
            PrivateDbHost.Pump();

            logs.ListCalls.Should().Be(before + 1);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task No_control_wider_than_the_screen()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        using (var scope = db.Provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IBackupLogService>().RecordAsync(new BackupLog
            {
                Id = Guid.NewGuid(), Kind = "Manual", Path = "recordum-20260315-1200-la-copia-prima-di-cambiare-telefono-a-marzo.recbak",
                SizeBytes = 2_310_144, SchemaVersion = "2.21", AppVersion = "1.0.0",
            });
        }
        var s = await ShowAsync(db);
        try
        {
            AssertPageLayout(s.Window, s.SettingsPage);

            Tap(s.Window, Row(s, SettingsCategoryId.Appearance));
            var appearance = await WaitForCategoryPageAsync(s);
            AssertPageLayout(s.Window, appearance);

            await s.Shell.Settings.PopAsync();
            await WaitForSettingsRootAsync(s);

            Tap(s.Window, Row(s, SettingsCategoryId.Backup));
            var backup = await WaitForCategoryPageAsync(s);
            backup.GetVisualDescendants().OfType<TextBox>().Where(t => t.IsEffectivelyVisible).Select(t => t.Name)
                .Should().Equal(["FrequencyBox"], "cartella e «Backup da tenere» sono del computer");
            backup.GetVisualDescendants().OfType<TextBlock>().Should().ContainSingle(t => t.Name == "PathText" && t.IsEffectivelyVisible);
            AssertPageLayout(s.Window, backup);
            var restore = backup.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RestoreButton");
            restore.Bounds.Height.Should().BeGreaterThanOrEqualTo(44);
            var label = restore.GetVisualDescendants().OfType<TextBlock>().Single();
            // La riga di testo, non il riquadro: quello riempie il pulsante anche quando la scritta è disegnata in alto.
            (label.TranslatePoint(default, restore)!.Value.Y + label.TextLayout.Height / 2).Should().BeApproximately(restore.Bounds.Height / 2, 1.5, "la scritta sta in mezzo");
            ScreenshotProbeTests.Capture(s.Window, "phone-settings-backup-light");
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_settings_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var s = await ShowAsync(NewDb());
        try
        {
            var texts = s.SettingsPage.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            texts.Should().Contain([Strings.Settings_Category_Appearance, Strings.Settings_Category_Backup, Strings.Settings_Category_Sync]);
            ScreenshotProbeTests.Capture(s.Window, $"phone-settings-{theme}");
        }
        finally
        {
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_settings_appearance_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var s = await ShowAsync(NewDb());
        try
        {
            Tap(s.Window, Row(s, SettingsCategoryId.Appearance));
            var page = await WaitForCategoryPageAsync(s);
            var appearance = page.GetVisualDescendants().OfType<AppearancePage>().Should().ContainSingle().Subject;
            appearance.GetVisualDescendants().OfType<RowPreview>().Single(p => p.Name == "PreviewMarks")
                .Bounds.Width.Should().BeGreaterThan(0);
            ScreenshotProbeTests.Capture(s.Window, $"phone-settings-appearance-{theme}");
        }
        finally
        {
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_settings_backup_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var s = await ShowAsync(NewDb());
        try
        {
            Tap(s.Window, Row(s, SettingsCategoryId.Backup));
            var page = await WaitForCategoryPageAsync(s);
            var backup = page.GetVisualDescendants().OfType<DataAndBackupPage>().Should().ContainSingle().Subject;
            backup.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "BackupNowButton")
                .Bounds.Width.Should().BeGreaterThan(0);
            backup.FindControl<Recordum.UI.Controls.SettingRow>("ExportRow")!.IsVisible.Should().BeFalse("sul telefono non si esporta ancora");
            ScreenshotProbeTests.Capture(s.Window, $"phone-settings-backup-{theme}");
        }
        finally
        {
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }
}
