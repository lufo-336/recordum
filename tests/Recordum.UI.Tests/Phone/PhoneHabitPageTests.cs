using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitEditor;
using Recordum.UI.Views.HabitScreen;
using Recordum.UI.Views.HabitScreen.Group;
using Recordum.UI.Views.HabitScreen.Head;
using Recordum.UI.Views.HabitScreen.History;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>La pagina dell'abitudine a sezioni sul telefono (Task 7 dell'onda 4).</summary>
public class PhoneHabitPageTests
{
    private sealed class TrackingScope(IDisposable inner) : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() { Disposed = true; inner.Dispose(); }
    }

    private sealed class TrackingFactory(ISubjectScreenFactory inner) : ISubjectScreenFactory
    {
        public List<TrackingScope> Scopes { get; } = [];
        public SubjectScreen Create()
        {
            var real = inner.Create();
            var scope = new TrackingScope(real.Scope);
            Scopes.Add(scope);
            return real with { Scope = scope };
        }
    }

    private sealed record Shown(Window Window, PhoneShell Shell, HomeViewModel Home, TrackingFactory Factory);

    private static async Task<Shown> ShowAsync(PrivateDbHost db)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var timer = db.Provider.GetRequiredService<TimerStatusBarViewModel>();
        var factory = new TrackingFactory(db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var shell = new PhoneShell(home, timer, factory);
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        await home.LoadCommand.ExecuteAsync(null);
        PrivateDbHost.Pump();
        return new Shown(window, shell, home, factory);
    }

    private static PrivateDbHost NewDb() => new("phonehabit", s => s.AddRecordumPhoneShell());

    private static async Task PumpAsync(int times = 30)
    {
        for (var i = 0; i < times; i++) { await Task.Delay(10); PrivateDbHost.Pump(); }
    }

    private static async Task WaitForPageAsync(Shown s)
    {
        for (var i = 0; i < 200; i++)
        {
            if (s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true } page
                && !s.Shell.Today.IsNavigating
                && (page.Subject.Screen.IsGroupNode || page.Subject.Screen.Case is not null)
                && page.Content is PhoneHabitView view
                && Named<Border>(view, "SectionHost").Child is not null)
            {
                break;
            }
            await Task.Delay(10);
            PrivateDbHost.Pump();
        }
    }

    private static async Task TapAsync(Shown s, Guid id)
    {
        s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == id));
        await WaitForPageAsync(s);
        await PumpAsync();
    }

    private static async Task<Guid> SeedCaseAsync(PrivateDbHost db, HabitCase c)
    {
        using var scope = db.Provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        return await HabitCaseSeeds.SeedAsync(scope.ServiceProvider, c);
    }

    private static PhoneHabitPage Top(Shown s) => s.Shell.Today.CurrentPage.Should().BeOfType<PhoneHabitPage>().Subject;

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);

    private static void AssertPageLayout(PhoneHabitPage page, PhoneHabitView view)
    {
        var vm = page.Subject.Screen;
        Named<Border>(view, "SectionHost").Child.Should().NotBeNull();

        RadioButton[] segments =
        [
            Named<RadioButton>(view, "SegmentPanoramica"),
            Named<RadioButton>(view, "SegmentOggi"),
            Named<RadioButton>(view, "SegmentDiario"),
            Named<RadioButton>(view, "SegmentCronologia"),
            Named<RadioButton>(view, "SegmentNote"),
            Named<RadioButton>(view, "SegmentConfigura"),
        ];
        segments.Count(r => r.IsChecked == true).Should().Be(1);
        segments.Single(r => r.IsChecked == true).IsVisible.Should().BeTrue();

        bool[] flags = [vm.IsPanoramicaOpen, vm.IsDiarioOpen, vm.IsCronologiaOpen, vm.IsNoteOpen, vm.IsConfiguraOpen];
        flags.Count(f => f).Should().Be(1);

        var commandBar = Named<Border>(view, "CommandBar");
        commandBar.IsEffectivelyVisible.Should().BeTrue();
        var bottom = commandBar.TranslatePoint(new Point(0, commandBar.Bounds.Height), page)!.Value.Y;
        Math.Abs(page.Bounds.Height - bottom).Should().BeLessThanOrEqualTo(1.0);

        foreach (var v in page.GetVisualDescendants().OfType<Visual>())
        {
            if (!v.IsEffectivelyVisible || v.Bounds.Width <= 0 || v.Bounds.Height <= 0) continue;
            if (v.TranslatePoint(new Point(0, 0), page) is not { } p0) continue;
            if (v.TranslatePoint(new Point(v.Bounds.Width, v.Bounds.Height), page) is not { } p1) continue;
            var left = Math.Min(p0.X, p1.X);
            var right = Math.Max(p0.X, p1.X);
            left.Should().BeGreaterThanOrEqualTo(-0.5, $"{v.GetType().Name} ({(v as Control)?.Name})");
            right.Should().BeLessThanOrEqualTo(360.5, $"{v.GetType().Name} ({(v as Control)?.Name})");
        }
    }

    [AvaloniaTheory]
    [InlineData(HabitCase.Action)]
    [InlineData(HabitCase.CounterTap)]
    [InlineData(HabitCase.Measured)]
    [InlineData(HabitCase.Series)]
    [InlineData(HabitCase.Session)]
    [InlineData(HabitCase.State)]
    [InlineData(HabitCase.Abstinence)]
    [InlineData(HabitCase.Journal)]
    public async Task Page_shows_one_section_and_the_command_at_the_bottom(HabitCase c)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, c);
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var page = Top(s);
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;
            AssertPageLayout(page, view);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Choosing_a_section_closes_the_others()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var page = Top(s);
            var vm = page.Subject.Screen;
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;
            var allClosed = 0;
            vm.AllColumnsClosed += (_, _) => allClosed++;

            Named<RadioButton>(view, "SegmentNote").IsChecked = true;
            await PumpAsync();
            vm.IsNoteOpen.Should().BeTrue();
            vm.IsPanoramicaOpen.Should().BeFalse();
            vm.IsDiarioOpen.Should().BeFalse();
            vm.IsCronologiaOpen.Should().BeFalse();
            vm.IsConfiguraOpen.Should().BeFalse();
            vm.IsDettaglioOpen.Should().BeFalse();
            Named<Border>(view, "SectionHost").Child.Should().BeOfType<PhoneNotesSectionView>();

            Named<RadioButton>(view, "SegmentConfigura").IsChecked = true;
            await PumpAsync();
            vm.IsConfiguraOpen.Should().BeTrue();
            vm.IsPanoramicaOpen.Should().BeFalse();
            vm.IsDiarioOpen.Should().BeFalse();
            vm.IsCronologiaOpen.Should().BeFalse();
            vm.IsNoteOpen.Should().BeFalse();
            vm.IsDettaglioOpen.Should().BeFalse();
            Named<Border>(view, "SectionHost").Child.Should().BeOfType<EditorPane>();

            vm.IsNoteOpen = true;
            await PumpAsync();
            vm.IsNoteOpen.Should().BeTrue();
            vm.IsConfiguraOpen.Should().BeFalse();
            Named<Border>(view, "SectionHost").Child.Should().BeOfType<PhoneNotesSectionView>();

            allClosed.Should().Be(0);
        }
        finally { s.Window.Close(); }
    }

    /// <summary>Un nome lungo va a capo invece di uscire dallo schermo, per un'abitudine e per un gruppo.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_long_name_wraps_on_the_screen(bool isGroup)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        Guid id;
        using (var scope = db.Provider.CreateScope())
            id = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
            {
                NodeType = isGroup ? NodeType.Group : NodeType.Habit, HabitType = isGroup ? null : HabitType.Action, Color = "#0EA5E9",
                Name = "Allenamento della mattina in palestra con Giulia, prima del lavoro e senza musica nelle orecchie",
            });
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var view = Top(s).Content.Should().BeOfType<PhoneHabitView>().Subject;
            ScreenshotProbeTests.Capture(s.Window, $"phone-long-name-{(isGroup ? "group" : "habit")}");
            var name = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "HabitName" && t.IsEffectivelyVisible);
            name.TranslatePoint(new Point(name.Bounds.Width, 0), s.Window)!.Value.X.Should().BeLessThanOrEqualTo(345);
            name.TextLayout.TextLines.Should().HaveCount(2);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_unit_of_ones_own_is_corrected_from_the_phone_too()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        Guid id;
        using (var scope = db.Provider.CreateScope())
        {
            var sp = scope.ServiceProvider;
            id = await sp.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
            {
                NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Nuoto", Color = "#0EA5E9",
            });
            var unit = await sp.GetRequiredService<IUnitOfMeasureService>().CreateAsync("vashe da cinquanta metri", null);
            await sp.GetRequiredService<IMetricDefinitionService>().CreateAsync(new MetricDefinition
            {
                Id = Guid.NewGuid(), HabitNodeId = id, Name = "Distanza", Type = MetricType.Integer, UnitOfMeasureId = unit.Id,
            });
        }
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var view = Top(s).Content.Should().BeOfType<PhoneHabitView>().Subject;
            Named<RadioButton>(view, "SegmentConfigura").IsChecked = true;
            await PumpAsync();
            var fields = Top(s).Subject.Screen.Editor.Metrics;
            fields.IsExpanded = true;
            await PumpAsync();
            var edit = Named<Button>(view, "EditUnitButton");
            foreach (var target in new Control[] { edit, Named<TextBox>(view, "MetricNameBox"), Named<ComboBox>(view, "MetricTypeBox"), Named<ComboBox>(view, "MetricUnitBox"), Named<Button>(view, "AddMetricButton") })
                target.Bounds.Height.Should().BeGreaterThanOrEqualTo(40, $"{target.Name}: si tocca col dito");
            edit.Command!.Execute(null);
            await PumpAsync();
            var form = Named<Recordum.UI.Controls.UnitForm>(view, "UnitForm");
            form.BringIntoView();
            await PumpAsync();
            ScreenshotProbeTests.Capture(s.Window, "phone-unit-form");

            foreach (var target in form.GetVisualDescendants().OfType<Control>().Where(c => c.Name is "UnitFormName" or "UnitFormSymbol" or "UnitFormCancel" or "UnitFormConfirm"))
            {
                target.Bounds.Height.Should().BeGreaterThanOrEqualTo(40, target.Name);
                target.TranslatePoint(new Point(target.Bounds.Width, 0), s.Window)!.Value.X.Should().BeLessThanOrEqualTo(360);
            }
            Named<TextBox>(form, "UnitFormName").Text = "vasche";
            Named<Button>(form, "UnitFormConfirm").Command!.Execute(null);
            await PumpAsync();
            fields.Metrics[0].EditUnitLabel.Should().Be("Modifica «vasche»…");
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(HabitCase.Measured)]
    [InlineData(HabitCase.Series)]
    [InlineData(HabitCase.State)]
    public async Task Record_button_opens_the_sheet_with_the_type_view(HabitCase c)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, c);
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var page = Top(s);
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;

            var recordButton = Named<Button>(view, "RecordButton");
            recordButton.IsEffectivelyVisible.Should().BeTrue();
            recordButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await PumpAsync();

            s.Shell.Sheet.IsOpen.Should().BeTrue();
            // Onda 5, Task 3–4: valore, serie e Stato hanno il loro foglio (PhoneMeasuredAndStateSheetTests,
            // PhoneSeriesAndRelapseSheetTests).
            if (c == HabitCase.Series)
            {
                s.Shell.Sheet.GetVisualDescendants().OfType<PhoneSeriesSheet>().Should().ContainSingle()
                    .Which.DataContext.Should().BeSameAs(page.Subject.Screen.QuickAdd);
                return;
            }
            if (c == HabitCase.Measured)
            {
                s.Shell.Sheet.GetVisualDescendants().OfType<PhoneMeasuredSheet>().Should().ContainSingle()
                    .Which.DataContext.Should().BeSameAs(page.Subject.Screen.QuickAdd);
                return;
            }
            if (c == HabitCase.State)
            {
                s.Shell.Sheet.GetVisualDescendants().OfType<PhoneStateSheet>().Should().ContainSingle()
                    .Which.DataContext.Should().BeSameAs(page.Subject.Screen.QuickAdd);
                return;
            }
            var sheetScope = s.Shell.Sheet.GetVisualDescendants().OfType<HabitCommandScope>().Should().ContainSingle().Subject;
            sheetScope.DataContext.Should().BeSameAs(page.Subject.Screen);
            var expected = HeadCommandTemplate.Build(page.Subject.Screen);
            expected.Should().NotBeNull();
            sheetScope.Content.Should().NotBeNull();
            sheetScope.Content!.GetType().Should().Be(expected!.GetType());
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Action_command_records_with_one_tap()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        Guid id;
        using (var scope = db.Provider.CreateScope())
        {
            id = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
            {
                NodeType = NodeType.Habit,
                HabitType = HabitType.Action,
                Name = "Meditare",
                Color = "#2563EB",
            });
        }
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var page = Top(s);
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;
            var quickAdd = page.Subject.Screen.QuickAdd.Should().BeOfType<ActionQuickAddViewModel>().Subject;
            quickAdd.IsDone.Should().BeFalse();

            var commandHost = Named<Border>(view, "CommandHost");
            var actionView = commandHost.Child.Should().BeOfType<ActionCommandView>().Subject;
            var visibleLabels = actionView.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => (t.Text == Strings.Head_Action_DoneToday || t.Text == Strings.Head_Action_Done) && t.IsEffectivelyVisible)
                .Select(t => t.Text)
                .ToList();
            visibleLabels.Should().ContainSingle().Which.Should().Be(Strings.Head_Action_DoneToday);

            var toggle = actionView.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "RecordButton");
            toggle.Command!.Execute(toggle.CommandParameter);
            for (var i = 0; i < 100 && !quickAdd.IsDone; i++) await PumpAsync(1);

            s.Shell.Sheet.IsOpen.Should().BeFalse();
            quickAdd.IsDone.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(HabitCase.Action, "light")]
    [InlineData(HabitCase.Action, "dark")]
    [InlineData(HabitCase.CounterTap, "light")]
    [InlineData(HabitCase.CounterTap, "dark")]
    [InlineData(HabitCase.Measured, "light")]
    [InlineData(HabitCase.Measured, "dark")]
    [InlineData(HabitCase.Series, "light")]
    [InlineData(HabitCase.Series, "dark")]
    [InlineData(HabitCase.Session, "light")]
    [InlineData(HabitCase.Session, "dark")]
    [InlineData(HabitCase.State, "light")]
    [InlineData(HabitCase.State, "dark")]
    [InlineData(HabitCase.Abstinence, "light")]
    [InlineData(HabitCase.Abstinence, "dark")]
    [InlineData(HabitCase.Journal, "light")]
    [InlineData(HabitCase.Journal, "dark")]
    public async Task Phone_habit_png(HabitCase c, string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb();
        var id = await SeedCaseAsync(db, c);
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var page = Top(s);
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;
            AssertPageLayout(page, view);
            ScreenshotProbeTests.Capture(s.Window, $"phone-habit-{c.ToString().ToLowerInvariant()}-{theme}");
        }
        finally
        {
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    [AvaloniaTheory]
    [InlineData(HabitCase.Action)]
    [InlineData(HabitCase.Journal)]
    public async Task Command_button_stretches_to_full_width_of_command_host(HabitCase c)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, c);
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var view = Top(s).Content.Should().BeOfType<PhoneHabitView>().Subject;
            var host = Named<Border>(view, "CommandHost");
            Button btn = c == HabitCase.Action
                ? Named<ToggleButton>(host.Child.Should().BeOfType<ActionCommandView>().Subject, "RecordButton")
                : Named<Button>(host.Child.Should().BeOfType<JournalCommandView>().Subject, "PrimaryButton");

            Math.Abs(btn.Bounds.Width - host.Bounds.Width).Should().BeLessThanOrEqualTo(1.0);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Group_hides_column_buttons_and_keeps_active_section_open()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        Guid groupId;
        using (var scope = db.Provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
            groupId = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
            {
                NodeType = NodeType.Group, Name = "Mattina", Color = "#808080",
            });
        }
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, groupId);
            var page = Top(s);
            var vm = page.Subject.Screen;
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;

            var groupHead = view.GetVisualDescendants().OfType<GroupHeadView>().Single();
            var columnButtons = Named<Panel>(groupHead, "ColumnButtons");
            columnButtons.IsVisible.Should().BeFalse();
            columnButtons.IsEffectivelyVisible.Should().BeFalse();
            groupHead.GetVisualDescendants().OfType<Recordum.UI.Views.HabitScreen.Head.HeadMenuButton>().Should()
                .NotContain(m => m.IsEffectivelyVisible, "la sua unica voce è «Esporta…», e sul telefono non esporta niente");

            vm.IsPanoramicaOpen.Should().BeTrue();
            Named<Border>(view, "SectionHost").Child.Should().BeOfType<PanoramicaColumnView>();

            vm.IsPanoramicaOpen = false;
            await PumpAsync();

            vm.IsPanoramicaOpen.Should().BeTrue();
            Named<Border>(view, "SectionHost").Child.Should().BeOfType<PanoramicaColumnView>();
        }
        finally { s.Window.Close(); }
    }

    /// <summary>L'obiettivo di un gruppo a 360 px: le caselle hanno posto per il dito, un nome lungo si taglia e il sottogruppo
    /// resta leggibile, niente esce dallo schermo.</summary>
    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task The_goal_of_a_group_fits_a_phone(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var db = NewDb();
        Guid group;
        using (var scope = db.Provider.CreateScope())
        {
            var nodes = scope.ServiceProvider.GetRequiredService<IHabitNodeService>();
            async Task<Guid> Add(string name, string color, Guid? parent, bool isGroup = false) => await nodes.CreateAsync(new HabitNode
            {
                NodeType = isGroup ? NodeType.Group : NodeType.Habit, HabitType = isGroup ? null : HabitType.Action, Name = name, Color = color, ParentId = parent,
            });
            group = await Add("Mattina", "#E11D48", null, isGroup: true);
            await Add("Bere un bicchiere d'acqua", "#0EA5E9", group);
            await Add("Corsa", "#E11D48", group);
            await Add("Leggere almeno venti pagine di un romanzo", "#7C3AED", await Add("Sera con calma", "#7C3AED", group, isGroup: true));
        }
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, group);
            var view = Top(s).Content.Should().BeOfType<PhoneHabitView>().Subject;
            Named<RadioButton>(view, "SegmentConfigura").IsChecked = true;
            await PumpAsync();
            var goal = Top(s).Subject.Screen.Editor.Goal;
            goal.IsOn = true;
            goal.Habits.HowMany = goal.Habits.HowManyOptions.Single(o => o.AtLeast == 2);
            var row = view.GetVisualDescendants().OfType<ConfigRow>().Single(r => r.Name == "ChildrenGoalRow");
            row.IsOpen = true;
            await PumpAsync();
            var host = Named<ScrollViewer>(view, "SectionsScroll");
            host.Offset = new Vector(0, row.TranslatePoint(default, host)!.Value.Y);
            await PumpAsync();
            ScreenshotProbeTests.Capture(s.Window, $"phone-group-goal-{theme}");

            var boxes = Named<ItemsControl>(view, "GoalHabitsList").GetVisualDescendants().OfType<CheckBox>().ToList();
            boxes.Should().HaveCount(3);
            foreach (var box in boxes.Append(Named<CheckBox>(view, "GroupGoalToggle")))
            {
                box.Bounds.Height.Should().BeGreaterThanOrEqualTo(40, "si tocca col dito");
                box.TranslatePoint(new Point(box.Bounds.Width, 0), s.Window)!.Value.X.Should().BeLessThanOrEqualTo(360);
                double Middle(Visual part) => part.TranslatePoint(new Point(0, part.Bounds.Height / 2), box)!.Value.Y;
                Middle(Named<Border>(box, "NormalRectangle")).Should().BeApproximately(
                    Middle(box.GetVisualDescendants().OfType<TextBlock>().First()), 1.5, "il quadratino sta all'altezza del suo testo");
            }
            var texts = boxes[2].GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
            texts.Select(t => t.Text).Should().Equal("Leggere almeno venti pagine di un romanzo", "Sera con calma");
            texts[0].Bounds.Width.Should().BeGreaterThan(100, "il nome non sparisce per far posto al sottogruppo");
        }
        finally
        {
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    [AvaloniaFact]
    public async Task New_group_created_from_home_opens_on_configura()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var s = await ShowAsync(db);
        try
        {
            await s.Home.CreateGroupCommand.ExecuteAsync(null);
            for (var i = 0; i < 200; i++)
            {
                if (s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen: { HasNode: true, IsConfiguraOpen: true } } p
                    && !s.Shell.Today.IsNavigating
                    && p.Content is PhoneHabitView v
                    && Named<Border>(v, "SectionHost").Child is EditorPane)
                {
                    break;
                }
                await Task.Delay(10);
                PrivateDbHost.Pump();
            }
            await PumpAsync();

            var page = Top(s);
            var vm = page.Subject.Screen;
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;

            vm.IsConfiguraOpen.Should().BeTrue();
            vm.IsPanoramicaOpen.Should().BeFalse();
            vm.IsDiarioOpen.Should().BeFalse();
            vm.IsCronologiaOpen.Should().BeFalse();
            vm.IsNoteOpen.Should().BeFalse();
            vm.IsDettaglioOpen.Should().BeFalse();
            Named<Border>(view, "SectionHost").Child.Should().BeOfType<EditorPane>();
            Named<RadioButton>(view, "SegmentConfigura").IsChecked.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Saved_columns_open_first_in_order_with_single_section_build()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        using (var scope = db.Provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IHabitUiPrefsService>()
                .UpdateAsync(id, p => p with { OpenColumns = ["Note", "Configura"] });
        }
        var s = await ShowAsync(db);
        try
        {
            var assignments = new List<Type>();
            s.Shell.Today.PropertyChanged += (_, e) =>
            {
                if (e.Property.Name == nameof(NavigationPage.CurrentPage)
                    && e.NewValue is PhoneHabitPage { Content: PhoneHabitView v })
                {
                    v.FindControl<Border>("SectionHost")!.PropertyChanged += (_, args) =>
                    {
                        if (args.Property.Name == nameof(Border.Child) && args.NewValue is not null)
                            assignments.Add(args.NewValue.GetType());
                    };
                }
            };

            await TapAsync(s, id);
            var page = Top(s);
            var vm = page.Subject.Screen;
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;

            vm.IsNoteOpen.Should().BeTrue();
            vm.IsConfiguraOpen.Should().BeFalse();
            Named<Border>(view, "SectionHost").Child.Should().BeOfType<PhoneNotesSectionView>();
            Named<RadioButton>(view, "SegmentNote").IsChecked.Should().BeTrue();
            assignments.Should().ContainSingle().Which.Should().Be(typeof(PhoneNotesSectionView));
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Popping_page_closes_open_sheet_and_ignores_second_record_tap()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedCaseAsync(db, HabitCase.Measured);
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var view = Top(s).Content.Should().BeOfType<PhoneHabitView>().Subject;
            var recordButton = Named<Button>(view, "RecordButton");

            recordButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await PumpAsync();
            s.Shell.Sheet.IsOpen.Should().BeTrue();

            recordButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await PumpAsync();
            s.Shell.Sheet.GetVisualDescendants().OfType<PhoneMeasuredSheet>().Should().ContainSingle();

            await s.Shell.Today.PopAsync();
            await PumpAsync();

            s.Shell.Sheet.IsOpen.Should().BeFalse();
            s.Shell.Sheet.GetVisualDescendants().OfType<PhoneMeasuredSheet>().Should().BeEmpty();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public void Section_is_not_applicable_without_node()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        using var scope = db.Provider.CreateScope();
        var vm = scope.ServiceProvider.GetRequiredService<HabitScreenViewModel>();
        var view = new PhoneHabitView { DataContext = vm };
        var window = new Window { Width = 360, Height = 780, Content = view };
        window.Show();
        PrivateDbHost.Pump();
        try
        {
            vm.HasNode.Should().BeFalse();
            Named<RadioButton>(view, "SegmentCronologia").IsChecked = true;
            PrivateDbHost.Pump();

            vm.IsCronologiaOpen.Should().BeFalse();
            Named<Border>(view, "SectionHost").Child.Should().BeNull();
        }
        finally { window.Close(); }
    }

    private static async Task<Guid> SeedSessionCounterAsync(PrivateDbHost db, string name = "Alan Wake 2", bool withSession = false)
    {
        using var scope = db.Provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAppSettingService>().SetAsync("daily_reset_time", "00:00");
        var id = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
        {
            NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = name, Color = "#C2185B",
        });
        await scope.ServiceProvider.GetRequiredService<IHabitConfigService>().UpsertAsync(id, cfg =>
        {
            cfg.HasIntegratedTimer = true;
            cfg.TimerMode = TimerMode.Stopwatch;
        });
        if (withSession)
        {
            await scope.ServiceProvider.GetRequiredService<ICompletionService>().RecordAsync(new Completion
            {
                HabitNodeId = id,
                CompletedAt = db.Clock.Now.AddHours(-1).UtcDateTime,
                CompletedAtMs = db.Clock.Now.AddHours(-1).ToUnixTimeMilliseconds(),
                DurationSeconds = 1200,
            });
        }
        return id;
    }

    private static async Task<(Shown Shown, UndoToastViewModel Undo)> ShowWithUndoAsync(PrivateDbHost db)
    {
        var home = db.Provider.GetRequiredService<HomeViewModel>();
        var timer = db.Provider.GetRequiredService<TimerStatusBarViewModel>();
        var factory = new TrackingFactory(db.Provider.GetRequiredService<ISubjectScreenFactory>());
        var scopes = db.Provider.GetRequiredService<IServiceScopeFactory>();
        var undo = db.Provider.GetRequiredService<UndoToastViewModel>();
        var shell = new PhoneShell(home, timer, factory, scopes, undo);
        var window = new Window { Width = 360, Height = 780, Content = shell };
        window.Show();
        await home.LoadCommand.ExecuteAsync(null);
        PrivateDbHost.Pump();
        return (new Shown(window, shell, home, factory), undo);
    }

    // Copre punto 2 della review: su un contatore a sessioni Note salvata apre Note, Cronologia salvata apre Oggi, e toccare Cronologia resta su Cronologia.
    [AvaloniaFact]
    public async Task Session_counter_opens_saved_Note_or_Oggi_for_Cronologia_and_stays_on_Cronologia_when_tapped()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var noteId = await SeedSessionCounterAsync(db, "Studio");
        var cronoId = await SeedSessionCounterAsync(db, "Lettura");
        using (var scope = db.Provider.CreateScope())
        {
            var prefs = scope.ServiceProvider.GetRequiredService<IHabitUiPrefsService>();
            await prefs.UpdateAsync(noteId, p => p with { OpenColumns = ["Note"] });
            await prefs.UpdateAsync(cronoId, p => p with { OpenColumns = ["Cronologia"] });
        }
        var s = await ShowAsync(db);
        try
        {
            var assignments = new List<Type>();
            s.Shell.Today.PropertyChanged += (_, e) =>
            {
                if (e.Property.Name == nameof(NavigationPage.CurrentPage)
                    && e.NewValue is PhoneHabitPage { Content: PhoneHabitView v })
                {
                    v.FindControl<Border>("SectionHost")!.PropertyChanged += (_, args) =>
                    {
                        if (args.Property.Name == nameof(Border.Child) && args.NewValue is not null)
                            assignments.Add(args.NewValue.GetType());
                    };
                }
            };

            await TapAsync(s, noteId);
            var notePage = Top(s);
            var noteView = notePage.Content.Should().BeOfType<PhoneHabitView>().Subject;
            notePage.Subject.Screen.IsNoteOpen.Should().BeTrue();
            Named<Border>(noteView, "SectionHost").Child.Should().BeOfType<PhoneNotesSectionView>();
            Named<RadioButton>(noteView, "SegmentNote").IsChecked.Should().BeTrue();
            assignments.Should().ContainSingle().Which.Should().Be(typeof(PhoneNotesSectionView));

            await s.Shell.Today.PopAsync();
            await PumpAsync();
            assignments.Clear();

            await TapAsync(s, cronoId);
            var cronoPage = Top(s);
            var cronoVm = cronoPage.Subject.Screen;
            var cronoView = cronoPage.Content.Should().BeOfType<PhoneHabitView>().Subject;
            Named<Border>(cronoView, "SectionHost").Child.Should().BeOfType<PhoneSessionTodayView>();
            Named<RadioButton>(cronoView, "SegmentOggi").IsChecked.Should().BeTrue();
            assignments.Should().ContainSingle().Which.Should().Be(typeof(PhoneSessionTodayView));

            // Tocco su Cronologia: mostra CronologiaColumnView e ci resta anche se arriva un PropertyChanged su IsCronologiaOpen.
            Named<RadioButton>(cronoView, "SegmentCronologia").IsChecked = true;
            await PumpAsync();
            Named<Border>(cronoView, "SectionHost").Child.Should().BeOfType<CronologiaColumnView>();
            Named<RadioButton>(cronoView, "SegmentCronologia").IsChecked.Should().BeTrue();

            cronoVm.IsCronologiaOpen = false;
            await PumpAsync();
            cronoVm.IsCronologiaOpen.Should().BeTrue();
            Named<Border>(cronoView, "SectionHost").Child.Should().BeOfType<CronologiaColumnView>();
            Named<RadioButton>(cronoView, "SegmentCronologia").IsChecked.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Cronologia_period_bar_fits_one_line_at_360px()
    {
        // TEL5-20: a 360 px il selettore del periodo andava a capo («Tutto» da solo sulla seconda riga).
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedSessionCounterAsync(db, "Lettura");
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var view = Top(s).Content.Should().BeOfType<PhoneHabitView>().Subject;
            Named<RadioButton>(view, "SegmentCronologia").IsChecked = true;
            await PumpAsync();

            var bar = view.GetVisualDescendants().OfType<PeriodBarView>().Single();
            var periods = new[] { "WeekPeriod", "MonthPeriod", "ThreeMonthsPeriod", "YearPeriod", "AllPeriod" }
                .Select(n => Named<RadioButton>(bar, n)).ToList();
            var tops = periods.Select(p => p.TranslatePoint(default, s.Window)!.Value.Y).Distinct().ToList();
            tops.Should().ContainSingle("i cinque periodi stanno su una riga");
            foreach (var p in periods)
            {
                var right = p.TranslatePoint(new Point(p.Bounds.Width, 0), s.Window)!.Value.X;
                right.Should().BeLessThanOrEqualTo(360);
                // L'etichetta intera, in grassetto come quando è scelta, sta nel segmento (misurata, non dedotta).
                var probe = new TextBlock { Text = (string)p.Content!, FontSize = p.FontSize, FontFamily = p.FontFamily, FontWeight = Avalonia.Media.FontWeight.SemiBold };
                probe.Measure(Size.Infinity);
                (probe.DesiredSize.Width + p.Padding.Left + p.Padding.Right)
                    .Should().BeLessThanOrEqualTo(p.Bounds.Width, $"«{p.Content}» non va tagliata");
            }

            // «Dal… al…» e «Oggi» interi e dentro lo schermo.
            foreach (var b in new[] { Named<Button>(bar, "CustomButton"), Named<Button>(bar, "TodayButton") })
            {
                var right = b.TranslatePoint(new Point(b.Bounds.Width, 0), s.Window)!.Value.X;
                right.Should().BeLessThanOrEqualTo(360, $"«{b.Content}» sta nello schermo");
                var probe = new TextBlock { Text = (string)b.Content!, FontSize = b.FontSize, FontFamily = b.FontFamily };
                probe.Measure(Size.Infinity);
                (probe.DesiredSize.Width + b.Padding.Left + b.Padding.Right)
                    .Should().BeLessThanOrEqualTo(b.Bounds.Width + 0.5, $"«{b.Content}» non va tagliata");
            }

            // Il riquadro di «Dal… al…» (due date) entra in 360 px meno i margini del riquadro.
            var custom = Named<Button>(bar, "CustomButton");
            custom.Flyout!.ShowAt(custom);
            await PumpAsync();
            var content = (Control)((Flyout)custom.Flyout).Content!;
            content.Measure(Size.Infinity);
            content.DesiredSize.Width.Should().BeGreaterThan(150).And.BeLessThanOrEqualTo(320, "il riquadro delle date non va tagliato a 360 px");
            custom.Flyout.Hide();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task No_control_on_home_or_session_page_exposes_a_type_name_to_accessibility()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedSessionCounterAsync(db, "Lettura", withSession: true);
        var s = await ShowAsync(db);
        try
        {
            var offenders = AccessibilityProbe.Problems(s.Window).Select(o => "Home " + o).ToList();

            await TapAsync(s, id);
            var view = Top(s).Content.Should().BeOfType<PhoneHabitView>().Subject;
            await PumpAsync();
            offenders.AddRange(AccessibilityProbe.Problems(s.Window).Select(o => "Oggi " + o));

            Named<RadioButton>(view, "SegmentCronologia").IsChecked = true;
            await PumpAsync();
            offenders.AddRange(AccessibilityProbe.Problems(s.Window).Select(o => "Cronologia " + o));

            offenders.Distinct().Should().BeEmpty(string.Join(" | ", offenders.Distinct()));
        }
        finally { s.Window.Close(); }
    }

    // Copre punto 5 della review: Detach() chiude sia l'overlay di conferma eliminazione sia PhoneSessionSheet.
    [AvaloniaFact]
    public async Task Popping_session_page_closes_session_sheet_and_delete_confirmation_overlay()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedSessionCounterAsync(db, "Meditazione", withSession: true);
        var s = await ShowAsync(db);
        // La conferma del telefono cerca il foglio tramite PhoneNavigator.Shell (in produzione lo imposta l'avvio).
        db.Provider.GetRequiredService<PhoneNavigator>().Shell = s.Shell;
        try
        {
            await TapAsync(s, id);
            var vm = Top(s).Subject.Screen;
            var row = vm.Sessions!.Rows.Should().ContainSingle().Subject;

            vm.Sessions.OpenEditCommand.Execute(row);
            await PumpAsync();
            s.Shell.Sheet.IsOpen.Should().BeTrue();
            var sheetView = s.Shell.Sheet.GetVisualDescendants().OfType<PhoneSessionSheet>().Should().ContainSingle().Subject;

            var deleteBtn = Named<Button>(sheetView, "DeleteButton");
            deleteBtn.Command!.Execute(deleteBtn.CommandParameter);
            await PumpAsync();
            s.Shell.Sheet.GetVisualDescendants().OfType<Button>()
                .Should().Contain(b => Equals(b.Content, Strings.Confirm_Delete));

            await s.Shell.Today.PopAsync();
            await PumpAsync();

            s.Shell.Sheet.IsOpen.Should().BeFalse();
            s.Shell.Sheet.GetVisualDescendants().OfType<PhoneSessionSheet>().Should().BeEmpty();
            s.Shell.Sheet.GetVisualDescendants().OfType<Button>()
                .Where(b => Equals(b.Content, Strings.Confirm_Delete)).Should().BeEmpty();
        }
        finally { s.Window.Close(); }
    }

    // Copre punto 8 della review: su un giorno passato OtherDayLine resta visibile con HasSessions, Inizia è spento e +1 non mostra il toast oggi.
    [AvaloniaFact]
    public async Task Session_counter_on_past_day_shows_other_day_line_disables_timer_and_keeps_neutral_undo()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = await SeedSessionCounterAsync(db, "Alan Wake 2");
        var (s, undo) = await ShowWithUndoAsync(db);
        try
        {
            await TapAsync(s, id);
            var page = Top(s);
            var vm = page.Subject.Screen;
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;

            Named<Grid>(view, "OtherDayLine").IsEffectivelyVisible.Should().BeFalse();
            Named<Button>(view, "SessionTimerButton").IsEnabled.Should().BeTrue();

            await vm.SelectDayAsync(vm.CurrentDay.AddDays(-1));
            await PumpAsync();

            Named<Grid>(view, "OtherDayLine").IsEffectivelyVisible.Should().BeTrue();
            Named<Button>(view, "BackToTodayButton").IsEffectivelyVisible.Should().BeTrue();
            Named<Button>(view, "SessionTimerButton").IsEnabled.Should().BeFalse();

            await vm.Sessions!.AddQuickCommand.ExecuteAsync(null);
            await PumpAsync();
            undo.IsVisible.Should().BeTrue("l'Annulla resta anche per un +1 su un giorno passato");
            undo.Message.Should().Be(string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Undo_Checked, vm.Name));

            var back = Named<Button>(view, "BackToTodayButton");
            back.Command!.Execute(back.CommandParameter);
            await PumpAsync();
            Named<Grid>(view, "OtherDayLine").IsEffectivelyVisible.Should().BeFalse();
            Named<Button>(view, "SessionTimerButton").IsEnabled.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Configura_saved_open_does_not_become_the_initial_section(bool sessionCounter)
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var id = sessionCounter
            ? await SeedSessionCounterAsync(db, "Alan Wake 2")
            : await SeedCaseAsync(db, HabitCase.Measured);
        using (var scope = db.Provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IHabitUiPrefsService>()
                .UpdateAsync(id, p => p with { OpenColumns = ["Configura"] });
        }
        var s = await ShowAsync(db);
        try
        {
            await TapAsync(s, id);
            var page = Top(s);
            var vm = page.Subject.Screen;
            var view = page.Content.Should().BeOfType<PhoneHabitView>().Subject;

            vm.IsConfiguraOpen.Should().BeFalse();
            vm.IsCronologiaOpen.Should().BeTrue();
            if (sessionCounter)
            {
                Named<Border>(view, "SectionHost").Child.Should().BeOfType<PhoneSessionTodayView>();
                Named<RadioButton>(view, "SegmentOggi").IsChecked.Should().BeTrue();
            }
            else
            {
                Named<Border>(view, "SectionHost").Child.Should().BeOfType<CronologiaColumnView>();
                Named<RadioButton>(view, "SegmentCronologia").IsChecked.Should().BeTrue();
            }
        }
        finally { s.Window.Close(); }
    }
}
