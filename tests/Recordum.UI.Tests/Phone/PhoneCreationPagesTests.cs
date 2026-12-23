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
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.Timer;
using Recordum.Presentation.ViewModels.Workspace;
using Recordum.UI.Bootstrap;
using Recordum.UI.Controls;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views;
using Recordum.UI.Views.HabitBuilder;
using Recordum.UI.Views.Home;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Selettore dei modelli e creatore di abitudini come pagine del telefono (Task 8b dell'onda 4).</summary>
public class PhoneCreationPagesTests
{
    private static readonly Guid SleepId = Guid.Parse("00000003-0000-0000-0000-000000000005");

    private sealed record Shown(Window Window, PhoneShell Shell, HomeViewModel Home, PhoneNavigator Navigator);

    private static PrivateDbHost NewDb() => new("phonecreation", s => s.AddRecordumPhoneShell());

    private static async Task<Shown> ShowAsync(PrivateDbHost db)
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
        PrivateDbHost.Pump();
        return new Shown(window, shell, home, navigator);
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(10);
            PrivateDbHost.Pump();
        }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    private static async Task<PhoneTemplatePickerPage> WaitForPickerPageAsync(Shown s)
    {
        await UntilAsync(() =>
            s.Shell.Today.CurrentPage is PhoneTemplatePickerPage { Content: HabitTemplatePickerView }
            && !s.Shell.Today.IsNavigating);
        var page = (PhoneTemplatePickerPage)s.Shell.Today.CurrentPage!;
        await page.LoadingTask;
        PrivateDbHost.Pump();
        PrivateDbHost.Pump();
        return page;
    }

    private static async Task<PhoneCreatorPage> WaitForCreatorPageAsync(Shown s)
    {
        await UntilAsync(() =>
            s.Shell.Today.CurrentPage is PhoneCreatorPage { Content: HabitBuilderView }
            && !s.Shell.Today.IsNavigating);
        var page = (PhoneCreatorPage)s.Shell.Today.CurrentPage!;
        await page.LoadingTask;
        PrivateDbHost.Pump();
        PrivateDbHost.Pump();
        return page;
    }

    private static async Task<Button> SheetButtonAsync(Shown s, string label)
    {
        Button? Find() => s.Shell.Sheet.IsOpen
            ? s.Shell.Sheet.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => Equals(b.Content, label) && b.IsEffectivelyVisible)
            : null;
        await UntilAsync(() => Find() is not null);
        return Find()!;
    }

    private static async Task WaitForRootAsync(Shown s)
    {
        await UntilAsync(() => s.Shell.Today.StackDepth == 1 && !s.Shell.Today.IsNavigating);
        PrivateDbHost.Pump();
    }

    private static void Tap(Window window, Control control)
    {
        control.BringIntoView();
        PrivateDbHost.Pump();
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        PrivateDbHost.Pump();
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static ListBoxItem Card(HabitTemplatePickerView view, Guid? id = null)
    {
        var vm = (HabitTemplatePickerViewModel)view.DataContext!;
        vm.VisibleOfficial.Should().NotBeEmpty();
        var option = vm.VisibleOfficial.Concat(vm.VisibleCustom).First(o => id is null || o.TemplateId == id);
        return view.GetVisualDescendants().OfType<ListBoxItem>().Single(i => Equals(i.DataContext, option));
    }

    private static async Task<int> CountNodesAsync(PrivateDbHost db)
    {
        using var scope = db.Provider.CreateScope();
        var nodes = await scope.ServiceProvider.GetRequiredService<IHabitTreeQueryService>().GetHomeTreeAsync();
        return nodes.Count;
    }

    private static void AssertPageLayout(Window window, Control root)
    {
        var controls = root.GetVisualDescendants()
            .Where(c => c is TextBlock or Button or TextBox or CheckBox or RadioButton or ComboBox or ToggleButton or ItemsControl or RowPreview or DayHeaderView)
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
    public async Task Plus_on_home_opens_the_template_picker()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            s.Home.OpenNewHabitCommand.Execute(null);
            var pickerPage = await WaitForPickerPageAsync(s);

            s.Shell.Today.StackDepth.Should().Be(2);
            s.Shell.Today.CurrentPage.Should().BeSameAs(pickerPage);
            pickerPage.Content.Should().BeOfType<HabitTemplatePickerView>()
                .Which.DetailDockedAtBottom.Should().BeTrue();

            await s.Shell.Today.PopAsync();
            await WaitForRootAsync(s);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Use_this_template_creates_one_habit_and_returns_home()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var countBefore = await CountNodesAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var openTask = s.Home.OpenNewHabitCommand.ExecuteAsync(null);
            var pickerPage = await WaitForPickerPageAsync(s);
            var view = (HabitTemplatePickerView)pickerPage.Content!;
            var vm = (HabitTemplatePickerViewModel)view.DataContext!;

            var card = Card(view, SleepId);
            var option = (PickerOption)card.DataContext!;
            Tap(s.Window, card);
            await UntilAsync(() => vm.Detail is not null);
            Tap(s.Window, Named<Button>(view, "UseButton"));

            await openTask.WaitAsync(TimeSpan.FromSeconds(5));
            await WaitForRootAsync(s);

            pickerPage.IsDisposed.Should().BeTrue();
            s.Shell.Today.StackDepth.Should().Be(1);
            (await CountNodesAsync(db)).Should().Be(countBefore + 1);
            var row = s.Home.Rows.Should().ContainSingle(r => r.Name == option.Name).Subject;
            using var scope = db.Provider.CreateScope();
            (await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().GetAsync(row.HabitNodeId)).Should().NotBeNull();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_page_of_an_empty_group_creates_inside_it_and_shows_what_was_created()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        Guid group;
        using (var scope = db.Provider.CreateScope())
            group = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
            {
                NodeType = NodeType.Group, Name = "Mattina", Color = "#0EA5E9",
            });
        var s = await ShowAsync(db);
        try
        {
            s.Home.SelectRowCommand.Execute(s.Home.Rows.Single(r => r.HabitNodeId == group));
            await UntilAsync(() => s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen.HasNode: true } && !s.Shell.Today.IsNavigating
                && s.Shell.Today.CurrentPage.GetVisualDescendants().OfType<Button>().Any(b => b is { Name: "AddHabitButton", IsEffectivelyVisible: true }));
            var page = (PhoneHabitPage)s.Shell.Today.CurrentPage!;
            var add = Named<Button>(page, "AddHabitButton");
            add.Bounds.Height.Should().BeGreaterThanOrEqualTo(40, "si tocca col dito");
            ScreenshotProbeTests.Capture(s.Window, "phone-group-empty");
            Tap(s.Window, add);

            var pickerPage = await WaitForPickerPageAsync(s);
            var view = (HabitTemplatePickerView)pickerPage.Content!;
            var card = Card(view, SleepId);
            var name = ((PickerOption)card.DataContext!).Name;
            Tap(s.Window, card);
            await UntilAsync(() => ((HabitTemplatePickerViewModel)view.DataContext!).Detail is not null);
            Tap(s.Window, Named<Button>(view, "UseButton"));

            await UntilAsync(() => ReferenceEquals(s.Shell.Today.CurrentPage, page) && page.Subject.Screen.Panoramica.TotalChildren == 1);
            page.Subject.Screen.Panoramica.Children.Single().Name.Should().Be(name);
            Named<Button>(page, "AddHabitButton").IsEffectivelyVisible.Should().BeFalse();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task From_scratch_replaces_the_picker_with_the_creator()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            var pickTask = s.Navigator.PickAsync();
            var pickerPage = await WaitForPickerPageAsync(s);
            var pickerView = (HabitTemplatePickerView)pickerPage.Content!;

            Tap(s.Window, Named<Button>(pickerView, "ScratchTile"));

            var creatorPage = await WaitForCreatorPageAsync(s);
            s.Shell.Today.CurrentPage.Should().BeSameAs(creatorPage);
            s.Shell.Today.StackDepth.Should().Be(2);
            pickerPage.IsDisposed.Should().BeTrue();

            var creatorView = creatorPage.Content.Should().BeOfType<HabitBuilderView>().Subject;
            Tap(s.Window, Named<Button>(creatorView, "CancelButton"));
            (await pickTask.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
            await WaitForRootAsync(s);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Creator_creates_and_returns_home()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var countBefore = await CountNodesAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var launchTask = s.Navigator.LaunchAsync();
            var creatorPage = await WaitForCreatorPageAsync(s);
            var creatorView = (HabitBuilderView)creatorPage.Content!;

            Named<TextBox>(creatorView, "NameBox").Text = "Lettura";
            PrivateDbHost.Pump();
            Tap(s.Window, Named<Button>(creatorView, "LaunchButton"));

            var createdId = await launchTask.WaitAsync(TimeSpan.FromSeconds(5));
            await WaitForRootAsync(s);

            createdId.Should().NotBeNull();
            creatorPage.IsDisposed.Should().BeTrue();
            s.Shell.Today.StackDepth.Should().Be(1);
            (await CountNodesAsync(db)).Should().Be(countBefore + 1);
            using var scope = db.Provider.CreateScope();
            var node = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().GetAsync(createdId!.Value);
            node.Should().NotBeNull();
            node!.Name.Should().Be("Lettura");
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_from_the_creator_returns_null_and_disposes_the_scope()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var countBefore = await CountNodesAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var launchTask = s.Navigator.LaunchAsync();
            var creatorPage = await WaitForCreatorPageAsync(s);

            await s.Shell.Today.PopAsync();
            var result = await launchTask.WaitAsync(TimeSpan.FromSeconds(5));
            await WaitForRootAsync(s);

            result.Should().BeNull();
            creatorPage.IsDisposed.Should().BeTrue();
            s.Shell.Today.StackDepth.Should().Be(1);
            (await CountNodesAsync(db)).Should().Be(countBefore);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_from_the_creator_with_a_name_asks_before_discarding()
    {
        // TEL5-21: col nome scritto, l'Indietro di sistema usciva e buttava via tutto.
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var countBefore = await CountNodesAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var launchTask = s.Navigator.LaunchAsync();
            var creatorPage = await WaitForCreatorPageAsync(s);
            var vm = (HabitBuilderViewModel)((HabitBuilderView)creatorPage.Content!).DataContext!;
            vm.Name = "Corsa";
            PrivateDbHost.Pump();

            // 1. Indietro -> conferma; Annulla lascia il creatore aperto e il nome intatto
            s.Shell.HandleBack().Should().BeTrue();
            Tap(s.Window, await SheetButtonAsync(s, Recordum.Presentation.Resources.Strings.Dialog_Cancel));
            await UntilAsync(() => !s.Shell.Sheet.IsOpen);
            PrivateDbHost.Pump();
            s.Shell.Today.CurrentPage.Should().BeSameAs(creatorPage);
            launchTask.IsCompleted.Should().BeFalse();
            vm.Name.Should().Be("Corsa");

            // 2. Indietro -> conferma; Scarta chiude senza creare
            s.Shell.HandleBack().Should().BeTrue();
            Tap(s.Window, await SheetButtonAsync(s, Recordum.Presentation.Resources.Strings.Confirm_Discard));
            var result = await launchTask.WaitAsync(TimeSpan.FromSeconds(5));
            await WaitForRootAsync(s);

            result.Should().BeNull();
            creatorPage.IsDisposed.Should().BeTrue();
            (await CountNodesAsync(db)).Should().Be(countBefore);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Back_from_an_untouched_creator_closes_without_asking()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var s = await ShowAsync(db);
        try
        {
            var launchTask = s.Navigator.LaunchAsync();
            var creatorPage = await WaitForCreatorPageAsync(s);

            s.Shell.HandleBack().Should().BeTrue();
            var result = await launchTask.WaitAsync(TimeSpan.FromSeconds(5));
            await WaitForRootAsync(s);

            s.Shell.Sheet.IsOpen.Should().BeFalse();
            result.Should().BeNull();
            creatorPage.IsDisposed.Should().BeTrue();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task No_control_in_the_picker_or_creator_exposes_a_type_name_to_accessibility()
    {
        // TEL5-22: le schede del creatore si leggevano «Avalonia.Controls.StackPanel».
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var s = await ShowAsync(db);
        try
        {
            var launchTask = s.Navigator.LaunchAsync();
            await WaitForCreatorPageAsync(s);
            var offenders = AccessibilityProbe.Problems(s.Window).Select(o => "Creatore " + o).ToList();
            offenders.Distinct().Should().BeEmpty(string.Join(" | ", offenders.Distinct()));
            s.Shell.HandleBack();
            await launchTask.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Customize_opens_the_creator_filled_from_the_template()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var countBefore = await CountNodesAsync(db);
        var s = await ShowAsync(db);
        try
        {
            var pickTask = s.Navigator.PickAsync();
            var pickerPage = await WaitForPickerPageAsync(s);
            var pickerView = (HabitTemplatePickerView)pickerPage.Content!;
            var pickerVm = (HabitTemplatePickerViewModel)pickerView.DataContext!;

            Tap(s.Window, Card(pickerView, SleepId));
            await UntilAsync(() => pickerVm.Detail is not null);
            Tap(s.Window, Named<Button>(pickerView, "CustomizeButton"));

            var creatorPage = await WaitForCreatorPageAsync(s);
            pickerPage.IsDisposed.Should().BeTrue();
            s.Shell.Today.StackDepth.Should().Be(2);

            var creatorView = (HabitBuilderView)creatorPage.Content!;
            var creatorVm = (HabitBuilderViewModel)creatorView.DataContext!;
            creatorVm.Name.Should().Be("Monitor del sonno");

            Tap(s.Window, Named<Button>(creatorView, "LaunchButton"));
            var createdId = await pickTask.WaitAsync(TimeSpan.FromSeconds(5));
            await WaitForRootAsync(s);

            createdId.Should().NotBeNull();
            creatorPage.IsDisposed.Should().BeTrue();
            s.Shell.Today.StackDepth.Should().Be(1);
            (await CountNodesAsync(db)).Should().Be(countBefore + 1);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task No_control_wider_than_the_screen()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            var pickTask = s.Navigator.PickAsync();
            var pickerPage = await WaitForPickerPageAsync(s);
            var pickerView = (HabitTemplatePickerView)pickerPage.Content!;
            var pickerVm = (HabitTemplatePickerViewModel)pickerView.DataContext!;

            AssertPageLayout(s.Window, pickerPage);

            Tap(s.Window, Card(pickerView, SleepId));
            await UntilAsync(() => pickerVm.Detail is not null);
            PrivateDbHost.Pump();
            AssertPageLayout(s.Window, pickerPage);

            Tap(s.Window, Named<Button>(pickerView, "CustomizeButton"));
            var creatorPage = await WaitForCreatorPageAsync(s);
            AssertPageLayout(s.Window, creatorPage);

            await s.Shell.Today.PopAsync();
            (await pickTask.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
            await WaitForRootAsync(s);

            var blankTask = s.Navigator.LaunchAsync();
            var blankCreator = await WaitForCreatorPageAsync(s);
            var blankView = (HabitBuilderView)blankCreator.Content!;
            Tap(s.Window, Named<Button>(blankView, "AddQuantityButton"));
            PrivateDbHost.Pump();
            AssertPageLayout(s.Window, blankCreator);

            await s.Shell.Today.PopAsync();
            (await blankTask.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
            await WaitForRootAsync(s);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Creator_preview_is_on_top_when_narrow()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            var launchTask = s.Navigator.LaunchAsync();
            var creatorPage = await WaitForCreatorPageAsync(s);
            var creatorView = (HabitBuilderView)creatorPage.Content!;

            var blocksStack = Named<StackPanel>(creatorView, "BlocksStack");
            var previewHost = Named<Border>(creatorView, "PreviewHost");
            blocksStack.Children[0].Should().BeSameAs(previewHost);

            await s.Shell.Today.PopAsync();
            (await launchTask.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
            await WaitForRootAsync(s);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Creator_name_box_is_visible_above_the_action_bar_without_scrolling()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            var launchTask = s.Navigator.LaunchAsync();
            var creatorPage = await WaitForCreatorPageAsync(s);
            var creatorView = (HabitBuilderView)creatorPage.Content!;

            var previewPane = Named<BuilderPreviewPane>(creatorView, "PreviewPane");
            previewPane.RowOnly.Should().BeTrue();
            Named<StackPanel>(previewPane, "ExtendedSections").IsVisible.Should().BeFalse();

            var nameBox = Named<TextBox>(creatorView, "NameBox");
            var actionBar = Named<Border>(creatorView, "ActionBar");
            var blocksScroll = Named<ScrollViewer>(creatorView, "BlocksScroll");

            blocksScroll.Offset.Y.Should().Be(0);
            nameBox.IsEffectivelyVisible.Should().BeTrue();
            var nameBottom = nameBox.TranslatePoint(new Point(0, nameBox.Bounds.Height), creatorPage)!.Value.Y;
            var actionTop = actionBar.TranslatePoint(default, creatorPage)!.Value.Y;
            nameBottom.Should().BeLessThan(actionTop);
            nameBottom.Should().BeLessThan(creatorPage.Bounds.Height - actionBar.Bounds.Height);

            await s.Shell.Today.PopAsync();
            (await launchTask.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
            await WaitForRootAsync(s);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Blank_group_from_picker_opens_on_configura_and_next_plus_creates_at_root()
    {
        using var _ = TestCulture.Pin();
        var db = NewDb();
        var s = await ShowAsync(db);
        try
        {
            var openGroupTask = s.Home.OpenNewHabitCommand.ExecuteAsync(null);
            var pickerPage = await WaitForPickerPageAsync(s);
            var pickerView = (HabitTemplatePickerView)pickerPage.Content!;

            Tap(s.Window, Named<Button>(pickerView, "GroupTile"));
            await openGroupTask.WaitAsync(TimeSpan.FromSeconds(5));

            await UntilAsync(() =>
                s.Shell.Today.CurrentPage is PhoneHabitPage { Subject.Screen: { HasNode: true, IsConfiguraOpen: true } }
                && !s.Shell.Today.IsNavigating);
            var groupPage = (PhoneHabitPage)s.Shell.Today.CurrentPage!;
            groupPage.Subject.Screen.Node!.NodeType.Should().Be(NodeType.Group);
            var groupId = groupPage.HabitNodeId;

            await s.Shell.Today.PopAsync();
            await WaitForRootAsync(s);
            groupPage.IsDisposed.Should().BeTrue();
            s.Home.SelectedRow.Should().BeNull();

            var openHabitTask = s.Home.OpenNewHabitCommand.ExecuteAsync(null);
            var pickerPage2 = await WaitForPickerPageAsync(s);
            var pickerView2 = (HabitTemplatePickerView)pickerPage2.Content!;
            var pickerVm2 = (HabitTemplatePickerViewModel)pickerView2.DataContext!;

            Tap(s.Window, Card(pickerView2, SleepId));
            await UntilAsync(() => pickerVm2.Detail is not null);
            Tap(s.Window, Named<Button>(pickerView2, "UseButton"));

            await openHabitTask.WaitAsync(TimeSpan.FromSeconds(5));
            await WaitForRootAsync(s);

            var createdRow = s.Home.Rows.Should().ContainSingle(r => r.HabitNodeId != groupId).Subject;
            createdRow.ParentId.Should().BeNull();
            using var scope = db.Provider.CreateScope();
            var createdNode = await scope.ServiceProvider.GetRequiredService<IHabitNodeService>().GetAsync(createdRow.HabitNodeId);
            createdNode.Should().NotBeNull();
            createdNode!.ParentId.Should().BeNull();
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Narrow_quantity_and_text_fields_lay_out_cleanly()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            var launchTask = s.Navigator.LaunchAsync();
            var creatorPage = await WaitForCreatorPageAsync(s);
            var creatorView = (HabitBuilderView)creatorPage.Content!;

            Tap(s.Window, Named<Button>(creatorView, "AddQuantityButton"));
            PrivateDbHost.Pump();

            var nameBox = Named<TextBox>(creatorView, "FieldNameBox");
            var removeButton = Named<Button>(creatorView, "RemoveFieldButton");
            var nameRight = nameBox.TranslatePoint(new Point(nameBox.Bounds.Width, 0), s.Window)!.Value.X;
            var removeLeft = removeButton.TranslatePoint(default, s.Window)!.Value.X;
            removeLeft.Should().BeGreaterThanOrEqualTo(nameRight - 0.5);
            nameBox.Bounds.Width.Should().BeGreaterThan(140);

            Tap(s.Window, removeButton);
            PrivateDbHost.Pump();
            Tap(s.Window, Named<Button>(creatorView, "AddTextButton"));
            PrivateDbHost.Pump();

            Named<TextBlock>(creatorView, "FieldPickerCaption").IsEffectivelyVisible.Should().BeFalse();
            Named<Panel>(creatorView, "FieldPickerPanel").IsEffectivelyVisible.Should().BeFalse();

            await s.Shell.Today.PopAsync();
            (await launchTask.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
            await WaitForRootAsync(s);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Second_creation_while_picker_is_open_returns_null()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            var first = s.Navigator.PickAsync();
            var pickerPage = await WaitForPickerPageAsync(s);

            (await s.Navigator.PickAsync()).Should().BeNull();
            (await s.Navigator.LaunchAsync()).Should().BeNull();
            s.Shell.Today.StackDepth.Should().Be(2);
            s.Shell.Today.CurrentPage.Should().BeSameAs(pickerPage);

            await s.Shell.Today.PopAsync();
            (await first.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
            await WaitForRootAsync(s);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Cancelling_while_pop_is_navigating_waits_for_navigation_and_cleans_up()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        try
        {
            using var cts = new CancellationTokenSource();
            var pickTask = s.Navigator.PickAsync(ct: cts.Token);
            var pickerPage = await WaitForPickerPageAsync(s);

            var popTask = s.Shell.Today.PopAsync();
            cts.Cancel();

            await popTask;
            (await pickTask.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
            await WaitForRootAsync(s);

            pickerPage.IsDisposed.Should().BeTrue();
            s.Shell.Today.StackDepth.Should().Be(1);
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_picker_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var s = await ShowAsync(NewDb());
        try
        {
            var pickTask = s.Navigator.PickAsync();
            var pickerPage = await WaitForPickerPageAsync(s);
            var pickerView = (HabitTemplatePickerView)pickerPage.Content!;
            var pickerVm = (HabitTemplatePickerViewModel)pickerView.DataContext!;

            Tap(s.Window, Card(pickerView, SleepId));
            await UntilAsync(() => pickerVm.Detail is not null);
            PrivateDbHost.Pump();

            var detailHost = Named<Border>(pickerView, "DetailHost");
            var rootDock = Named<DockPanel>(pickerView, "RootDock");
            var actionBar = Named<Border>(pickerView, "ActionBar");
            var cards = Named<ListBox>(pickerView, "OfficialList")
                .GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.IsEffectivelyVisible).ToList();

            cards.Should().HaveCountGreaterThanOrEqualTo(2);
            cards[0].Bounds.Y.Should().Be(cards[1].Bounds.Y, "le schede restano in due colonne");
            detailHost.IsEffectivelyVisible.Should().BeTrue();
            detailHost.Parent.Should().BeSameAs(rootDock, "sul telefono il dettaglio sta fisso in basso fuori dallo ScrollViewer");
            var detailTop = detailHost.TranslatePoint(default, s.Window)!.Value.Y;
            var actionTop = actionBar.TranslatePoint(default, s.Window)!.Value.Y;
            detailTop.Should().BeLessThan(actionTop);

            ScreenshotProbeTests.Capture(s.Window, $"phone-picker-{theme}");

            await s.Shell.Today.PopAsync();
            (await pickTask.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
        }
        finally
        {
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }

    /// <summary>Trentuno giorni sotto il dito: sette per riga, alti 40, dentro i 360 px.</summary>
    [AvaloniaFact]
    public async Task The_days_of_the_month_fit_a_phone()
    {
        using var _ = TestCulture.Pin();
        var s = await ShowAsync(NewDb());
        HomeRowsMetrics.SetTouch(s.Shell, true);
        try
        {
            var launchTask = s.Navigator.LaunchAsync();
            var page = await WaitForCreatorPageAsync(s);
            var view = (HabitBuilderView)page.Content!;
            var vm = (HabitBuilderViewModel)view.DataContext!;
            vm.Name = "Affitto";
            Named<ComboBox>(view, "ScheduleTypeBox").SelectedItem = ScheduleType.Monthly;
            PrivateDbHost.Pump();
            Named<Button>(view, "LaunchButton").IsEffectivelyEnabled.Should().BeFalse("manca il giorno");

            var list = Named<ItemsControl>(view, "MonthDaysList");
            var days = list.GetVisualDescendants().OfType<ToggleButton>().ToList();
            days.Should().HaveCount(31).And.OnlyContain(d => d.Bounds.Height >= HomeRowsMetrics.TouchTarget);
            var last = days[6].TranslatePoint(new Point(days[6].Bounds.Width, 0), s.Window)!.Value.X;
            last.Should().BeLessThanOrEqualTo(360 - 8);
            AssertPageLayout(s.Window, page);

            days[0].IsChecked = true;
            PrivateDbHost.Pump();
            Named<Button>(view, "LaunchButton").IsEffectivelyEnabled.Should().BeTrue();
            list.BringIntoView();
            PrivateDbHost.Pump();
            ScreenshotProbeTests.Capture(s.Window, "phone-creator-month-days");

            await s.Shell.Today.PopAsync();
            launchTask.IsCompleted.Should().BeFalse("c'è qualcosa di composto: prima si chiede");
        }
        finally { s.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Phone_creator_png(string theme)
    {
        using var _ = TestCulture.Pin();
        var app = Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var s = await ShowAsync(NewDb());
        try
        {
            var launchTask = s.Navigator.LaunchAsync();
            var creatorPage = await WaitForCreatorPageAsync(s);
            var creatorView = (HabitBuilderView)creatorPage.Content!;

            var blocksStack = Named<StackPanel>(creatorView, "BlocksStack");
            var previewHost = Named<Border>(creatorView, "PreviewHost");
            var blocksScroll = Named<ScrollViewer>(creatorView, "BlocksScroll");
            var launchButton = Named<Button>(creatorView, "LaunchButton");
            var cancelButton = Named<Button>(creatorView, "CancelButton");

            blocksStack.Children[0].Should().BeSameAs(previewHost);
            launchButton.IsEffectivelyVisible.Should().BeTrue();
            cancelButton.IsEffectivelyVisible.Should().BeTrue();
            var scrollBottom = blocksScroll.TranslatePoint(new Point(0, blocksScroll.Bounds.Height), s.Window)!.Value.Y;
            var launchTop = launchButton.TranslatePoint(default, s.Window)!.Value.Y;
            launchTop.Should().BeGreaterThanOrEqualTo(scrollBottom - 1, "la barra delle azioni resta fissa sotto lo scorrimento");

            ScreenshotProbeTests.Capture(s.Window, $"phone-creator-{theme}");

            await s.Shell.Today.PopAsync();
            (await launchTask.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
        }
        finally
        {
            s.Window.Close();
            app.RequestedThemeVariant = before;
        }
    }
}
