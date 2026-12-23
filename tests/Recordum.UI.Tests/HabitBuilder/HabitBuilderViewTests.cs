using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Microsoft.EntityFrameworkCore;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.UI.Controls;
using Recordum.UI.Services;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitBuilder;
using Xunit;

namespace Recordum.UI.Tests.HabitBuilder;

/// <summary>Il builder su Avalonia (F2b Task 2): compone, crea, si annulla senza lasciare traccia, regge il doppio
/// "Lancia" e accende i ToggleButton nel colore d'accento (W2V-9). Dati su DB privato.</summary>
public class HabitBuilderViewTests
{
    private static readonly PrivateDbHost Host = new("recordum-ui-hb");
    private static void Pump() => PrivateDbHost.Pump();

    private sealed record Opened(IServiceScope Scope, HabitBuilderViewModel Vm, HabitBuilderView View, Window Window);

    private static async Task<Opened> OpenAsync()
    {
        var scope = Host.Provider.CreateScope();
        var vm = scope.ServiceProvider.GetRequiredService<HabitBuilderViewModel>();
        await vm.InitializeAsync();
        var view = new HabitBuilderView { DataContext = vm };
        var w = new Window { Width = 1100, Height = 1400, Content = view };
        w.Show();
        Pump();
        return new Opened(scope, vm, view, w);
    }

    private static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static T VisibleNamed<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);

    private static void Click(Window w, Control c)
    {
        c.BringIntoView();   // la colonna scorre: un pulsante sotto la piega sta dietro la barra delle azioni
        Pump();
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Pump();
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 150 && !done(); i++) { await Task.Delay(20); Pump(); }
        done().Should().BeTrue("la condizione doveva avverarsi entro il tempo");
    }

    /// <summary>Il testo che la casella chiusa mostra davvero (il TextBlock della selezione), non l'oggetto scelto.</summary>
    private static string? Shown(ComboBox box) =>
        box.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).FirstOrDefault(t => !string.IsNullOrEmpty(t));

    private static string Unique(string stem) => $"{stem}-{Guid.NewGuid():N}";

    private static async Task<(HabitNode? Node, IReadOnlyList<MetricDefinition> Metrics)> LoadAsync(IServiceProvider sp, Guid id)
    {
        var node = await sp.GetRequiredService<IHabitNodeService>().GetAsync(id);
        var metrics = await sp.GetRequiredService<IMetricDefinitionService>().ListByHabitAsync(id);
        return (node, metrics);
    }

    /// <summary>Un'abitudine regolata in Configura, salvata come modello, personalizzata e creata: nel database arriva tutto, e il
    /// creatore dice quello che non mostra.</summary>
    [AvaloniaFact]
    public async Task A_saved_habit_customized_reaches_the_database_with_all_its_settings()
    {
        using var _ = TestCulture.Pin();
        Guid source, template;
        using (var scope = Host.Provider.CreateScope())
        {
            var sp = scope.ServiceProvider;
            source = await sp.GetRequiredService<IHabitNodeService>().CreateAsync(new HabitNode
            {
                Name = Unique("Craving"), NodeType = NodeType.Habit, HabitType = HabitType.Resistance, Color = "#27ae60", ResetTime = new TimeOnly(4, 30),
            });
            var configs = sp.GetRequiredService<IHabitConfigService>();
            await configs.AddSegmentAsync(source, new SegmentDefinition { Id = Guid.NewGuid(), HabitNodeId = source, Name = "Respira" });
            await configs.UpsertAsync(source, c =>
            {
                (c.HasIntegratedTimer, c.TimerMode, c.SessionBaseTimer, c.NoteMarkerColor) = (true, TimerMode.Session, true, "#00aa55");
            });
            await sp.GetRequiredService<IHabitUiPrefsService>().UpdateAsync(source, p => p with { Strip = HomeStrip.None });
            template = await sp.GetRequiredService<IHabitTemplateService>().CreateFromNodeAsync(source);
        }
        var o = await OpenAsync();
        try
        {
            await o.Vm.LoadTemplateAsync(template);
            Pump();
            var line = Named<TextBlock>(o.View, "BroughtByTemplate");
            line.IsEffectivelyVisible.Should().BeTrue();
            line.Text.Should().Be("Dal modello arrivano anche: Inizio della giornata, Timer, Riga Home, Note. Si cambiano in Configura.");
            var when = Named<StackPanel>(o.View, "WhenBlock");
            when.IsEffectivelyVisible.Should().BeFalse("un'astinenza conta il tempo da sola: programma e giorni di fila non la riguardano");
            Recordum.UI.Tests.ScreenshotProbeTests.Capture(o.Window, "builder-brought-by-template");

            var name = Unique("Copia");
            Named<TextBox>(o.View, "NameBox").Text = name;
            Pump();
            Click(o.Window, Named<Button>(o.View, "LaunchButton"));
            await UntilAsync(() => o.Vm.CreatedHabitNodeId is not null);

            using var scope = Host.Provider.CreateScope();
            var sp = scope.ServiceProvider;
            var id = o.Vm.CreatedHabitNodeId!.Value;
            var node = await sp.GetRequiredService<IHabitNodeService>().GetAsync(id);
            (node!.Name, node.HabitType, node.ResetTime).Should().Be((name, HabitType.Resistance, new TimeOnly(4, 30)));
            var config = await sp.GetRequiredService<IHabitConfigService>().GetAsync(id);
            (config!.HasIntegratedTimer, config.TimerMode, config.NoteMarkerColor).Should().Be((true, TimerMode.Session, "#00aa55"));
            (await sp.GetRequiredService<IHabitConfigService>().ListSegmentsAsync(id)).Select(s => s.Name).Should().Equal("Respira");
            (await sp.GetRequiredService<IHabitUiPrefsService>().GetAsync(id)).Strip.Should().Be(HomeStrip.None);
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    [AvaloniaFact]
    public async Task A_new_creator_has_nothing_hidden_to_declare()
    {
        var o = await OpenAsync();
        try
        {
            Named<TextBlock>(o.View, "BroughtByTemplate").IsEffectivelyVisible.Should().BeFalse();
            Named<StackPanel>(o.View, "WhenBlock").IsEffectivelyVisible.Should().BeTrue();
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    // ---- 2.1 ----------------------------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task A_simple_action_is_launched_through_the_launcher_which_returns_its_id()
    {
        var launcher = new AvaloniaHabitBuilderLauncher(Host.Provider, () => null);
        Window? window = null;
        launcher.WindowCreatedForTests += created => window = created;
        var task = launcher.LaunchAsync();
        try
        {
            await UntilAsync(() => window is { IsVisible: true } && window.Content is HabitBuilderView);
            var view = (HabitBuilderView)window!.Content!;
            var name = Unique("Stretch");
            Named<TextBox>(view, "NameBox").Text = name;
            Pump();
            Click(window, Named<Button>(view, "LaunchButton"));

            var id = await task.WaitAsync(TimeSpan.FromSeconds(5));
            id.Should().NotBeNull();
            using var scope = Host.Provider.CreateScope();
            var (node, _) = await LoadAsync(scope.ServiceProvider, id!.Value);
            node!.Name.Should().Be(name);
            node.HabitType.Should().Be(HabitType.Action);
        }
        finally { window?.Close(); }
    }

    [AvaloniaFact]
    public async Task A_counter_with_a_quantity_field_and_a_unit_is_created()
    {
        var o = await OpenAsync();
        try
        {
            var name = Unique("Water");
            Named<TextBox>(o.View, "NameBox").Text = name;
            Click(o.Window, Named<Button>(o.View, "AddQuantityButton"));
            var picker = VisibleNamed<ComboBox>(o.View, "UnitPicker");
            picker.SelectedIndex = 1;
            Pump();
            o.Vm.DerivedType.Should().Be(HabitType.Counter);
            Click(o.Window, Named<Button>(o.View, "LaunchButton"));
            await UntilAsync(() => o.Vm.CreatedHabitNodeId is not null);

            var (node, metrics) = await LoadAsync(o.Scope.ServiceProvider, o.Vm.CreatedHabitNodeId!.Value);
            node!.HabitType.Should().Be(HabitType.Counter);
            metrics.Should().ContainSingle().Which.UnitOfMeasureId.Should().NotBeNull();
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    [AvaloniaFact]
    public async Task A_state_on_a_scale_is_created()
    {
        var o = await OpenAsync();
        try
        {
            Named<TextBox>(o.View, "NameBox").Text = Unique("Mood");
            Click(o.Window, Named<Button>(o.View, "AddScaleButton"));
            VisibleNamed<ComboBox>(o.View, "ScalePicker").SelectedIndex = 0;
            Pump();
            Click(o.Window, Named<Button>(o.View, "LaunchButton"));
            await UntilAsync(() => o.Vm.CreatedHabitNodeId is not null);

            var (node, metrics) = await LoadAsync(o.Scope.ServiceProvider, o.Vm.CreatedHabitNodeId!.Value);
            node!.HabitType.Should().Be(HabitType.State);
            metrics.Should().ContainSingle().Which.ScaleTemplateId.Should().NotBeNull();
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Official_units_and_scales_show_in_the_interface_language()
    {
        using var culture = TestCulture.Pin();
        var o = await OpenAsync();
        try
        {
            Click(o.Window, Named<Button>(o.View, "AddQuantityButton"));
            var units = VisibleNamed<ComboBox>(o.View, "UnitPicker");
            units.SelectedItem = o.Vm.AvailableUnits.Single(u => u.Code == "l");
            Pump();
            ShownTexts(units).Should().Contain("Litro").And.NotContain("Litre");

            Click(o.Window, Named<Button>(o.View, "AddScaleButton"));
            var scales = VisibleNamed<ComboBox>(o.View, "ScalePicker");
            scales.SelectedItem = o.Vm.AvailableScales.Single(s => s.Code == "mood-5");
            Pump();
            ShownTexts(scales).Should().Contain("Scala dell'umore (1–5)");
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    [Fact]
    public void A_user_unit_keeps_the_name_it_was_given()
    {
        using var culture = TestCulture.Pin();
        var mine = new UnitOfMeasure { Code = "l", Name = "Bicchieri", IsOfficial = false };

        Recordum.UI.Converters.OfficialNameConverter.Instance
            .Convert(mine, typeof(string), null, System.Globalization.CultureInfo.CurrentCulture).Should().Be("Bicchieri");
    }

    private static IEnumerable<string?> ShownTexts(ComboBox box) => box.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);

    [AvaloniaFact]
    public async Task An_abstinence_is_created()
    {
        var o = await OpenAsync();
        try
        {
            Named<TextBox>(o.View, "NameBox").Text = Unique("NoSugar");
            Named<CheckBox>(o.View, "AbstinenceCheck").IsChecked = true;
            Pump();
            Click(o.Window, Named<Button>(o.View, "LaunchButton"));
            await UntilAsync(() => o.Vm.CreatedHabitNodeId is not null);

            var (node, _) = await LoadAsync(o.Scope.ServiceProvider, o.Vm.CreatedHabitNodeId!.Value);
            node!.HabitType.Should().Be(HabitType.Resistance);
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    [AvaloniaFact]
    public async Task The_preview_host_holds_the_live_preview_pane()
    {
        var o = await OpenAsync();
        try { Named<Border>(o.View, "PreviewHost").Child.Should().BeOfType<BuilderPreviewPane>(); }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    // ---- 2.2 ----------------------------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task Cancel_closes_the_window_and_returns_null()
    {
        var launcher = new AvaloniaHabitBuilderLauncher(Host.Provider, () => null);
        Window? window = null;
        launcher.WindowCreatedForTests += created => window = created;
        var task = launcher.LaunchAsync();
        try
        {
            await UntilAsync(() => window is { IsVisible: true } && window.Content is HabitBuilderView);
            var view = (HabitBuilderView)window!.Content!;
            Named<TextBox>(view, "NameBox").Text = Unique("Never");
            Pump();
            Click(window, Named<Button>(view, "CancelButton"));
            (await task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
            window.IsVisible.Should().BeFalse();
        }
        finally { window?.Close(); }
    }

    [AvaloniaFact]
    public async Task Customize_then_cancel_creates_nothing()
    {
        using var english = TestCulture.Pin("en-US");
        // "Personalizza…": il creatore si apre gia' riempito dal modello; Annulla non lascia ne' abitudine ne' modello.
        var sleep = Guid.Parse("00000003-0000-0000-0000-000000000005");   // Sleep tracker, ufficiale
        var launcher = new AvaloniaHabitBuilderLauncher(Host.Provider, () => null);
        Window? window = null;
        launcher.WindowCreatedForTests += created => window = created;
        var (nodesBefore, templatesBefore) = await CountsAsync();
        var task = launcher.LaunchFromTemplateAsync(sleep);
        try
        {
            await UntilAsync(() => window is { IsVisible: true } && window.Content is HabitBuilderView);
            var view = (HabitBuilderView)window!.Content!;
            Named<TextBox>(view, "NameBox").Text.Should().Be("Sleep tracker", "il creatore e' gia' riempito dal modello");
            ((HabitBuilderViewModel)view.DataContext!).Fields.Should().HaveCount(2);

            Click(window, Named<Button>(view, "CancelButton"));
            (await task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
            (await CountsAsync()).Should().Be((nodesBefore, templatesBefore));
        }
        finally { window?.Close(); }
    }

    private static async Task<(int Nodes, int Templates)> CountsAsync()
    {
        using var scope = Host.Provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Recordum.Data.RecordumDbContext>();
        return (await db.HabitNodes.IgnoreQueryFilters().CountAsync(), await db.HabitTemplates.CountAsync());
    }

    [AvaloniaFact]
    public async Task Closing_with_the_system_button_returns_null_too()
    {
        var launcher = new AvaloniaHabitBuilderLauncher(Host.Provider, () => null);
        Window? window = null;
        launcher.WindowCreatedForTests += created => window = created;
        var task = launcher.LaunchAsync();
        await UntilAsync(() => window is { IsVisible: true });
        window!.Close();
        (await task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
    }

    // ---- 2.3 (Review Focus 3) -----------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task Launching_twice_creates_a_single_habit()
    {
        var o = await OpenAsync();
        try
        {
            var name = Unique("Once");
            o.Vm.Name = name;
            var a = o.Vm.LaunchCommand.ExecuteAsync(null);
            var b = o.Vm.LaunchCommand.ExecuteAsync(null);
            await Task.WhenAll(a, b);
            await o.Vm.LaunchCommand.ExecuteAsync(null);   // e un terzo, a cosa fatta

            o.Vm.CreatedHabitNodeId.Should().NotBeNull();
            using var scope = Host.Provider.CreateScope();
            var count = await CountByNameAsync(scope.ServiceProvider, name);
            count.Should().Be(1);
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    private static async Task<int> CountByNameAsync(IServiceProvider sp, string name)
    {
        var db = sp.GetRequiredService<Recordum.Data.RecordumDbContext>();
        return await db.HabitNodes.IgnoreQueryFilters().CountAsync(n => n.Name == name);
    }

    // ---- 2.4 (Review Focus 2) -----------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task A_custom_unit_and_scale_staged_and_then_cancelled_leave_no_rows()
    {
        var launcher = new AvaloniaHabitBuilderLauncher(Host.Provider, () => null);
        Window? window = null;
        launcher.WindowCreatedForTests += created => window = created;
        var task = launcher.LaunchAsync();
        var unit = Unique("Glass");
        var scale = Unique("Intensity");
        try
        {
            await UntilAsync(() => window is { IsVisible: true } && window.Content is HabitBuilderView);
            var view = (HabitBuilderView)window!.Content!;
            var vm = (HabitBuilderViewModel)view.DataContext!;
            Named<TextBox>(view, "NameBox").Text = Unique("Staged");

            Click(window, Named<Button>(view, "AddQuantityButton"));
            Click(window, VisibleNamed<Button>(view, "NewUnitButton"));
            Named<TextBox>(view, "UnitFormName").Text = unit;
            Pump();
            Click(window, Named<Button>(view, "UnitFormConfirm"));
            vm.StagedUnits.Should().ContainSingle(u => u.Name == unit);

            Click(window, Named<Button>(view, "AddScaleButton"));
            Click(window, VisibleNamed<Button>(view, "NewScaleButton"));
            Named<TextBox>(Named<ScaleEditor>(view, "ScaleFormEditor"), "NameBox").Text = scale;
            var labels = () => Named<ScaleEditor>(view, "ScaleFormEditor");
            Click(window, labels().GetVisualDescendants().OfType<Button>().First(b => b.Name == "AddButton"));
            Click(window, labels().GetVisualDescendants().OfType<Button>().First(b => b.Name == "AddButton"));
            var steps = labels().GetVisualDescendants().OfType<TextBox>().Where(b => b.Name == "LabelBox").ToList();
            steps.Should().HaveCount(2);
            steps[0].Text = "low";
            steps[1].Text = "high";
            Pump();
            vm.ScaleForm!.ToDraft().Anchors.Select(x => x.Label).Should().Equal("low", "high");

            // Aggiungi / togli (provvisorio: l'editor completo e' il Task 7).
            Click(window, labels().GetVisualDescendants().OfType<Button>().First(b => b.Name == "AddButton"));
            labels().GetVisualDescendants().OfType<TextBox>().Where(b => b.Name == "LabelBox").Should().HaveCount(3);
            ScreenshotProbeTests.Capture(window, "scale-labels-editor-creator");
            Click(window, labels().GetVisualDescendants().OfType<Button>().Last(b => b.Name == "RemoveButton"));
            labels().GetVisualDescendants().OfType<TextBox>().Where(b => b.Name == "LabelBox").Should().HaveCount(2);
            Click(window, Named<Button>(view, "ScaleFormConfirm"));
            vm.StagedScales.Should().ContainSingle(s => s.Name == scale);

            Click(window, Named<Button>(view, "CancelButton"));
            (await task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();

            using var scope = Host.Provider.CreateScope();
            var refData = scope.ServiceProvider.GetRequiredService<IReferenceDataQueryService>();
            (await refData.ListUnitsAsync()).Should().NotContain(u => u.Name == unit);
            (await refData.ListScalesAsync()).Should().NotContain(s => s.Name == scale);
        }
        finally { window?.Close(); }
    }

    // ---- 2.5 (W2V-9) --------------------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task Checked_toggle_buttons_are_painted_in_the_accent_colour()
    {
        var o = await OpenAsync();
        try
        {
            o.Vm.Name = Unique("Toggles");
            Click(o.Window, Named<Button>(o.View, "AddQuantityButton"));
            o.Vm.Schedule.IsExpanded = true;
            o.Vm.Schedule.ScheduleType = ScheduleType.SpecificDays;
            o.Vm.Schedule.Days[0].IsSelected = true;
            Pump();

            o.Window.TryFindResource("Brush.Accent", o.Window.ActualThemeVariant, out var res).Should().BeTrue();
            var accent = ((ISolidColorBrush)res!).Color;
            var day = o.View.GetVisualDescendants().OfType<ToggleButton>().First(t => t.Name == "DayToggle");
            Pump();
            var frame = o.Window.CaptureRenderedFrame()!;
            day.IsChecked.Should().BeTrue();
            var at = day.TranslatePoint(new Point(3, day.Bounds.Height / 2), o.Window)!.Value;
            Pixel(frame, at).Should().Match<Color>(c => Near(c, accent), "un giorno scelto è nel colore d'accento, non nel blu di sistema");
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    private static bool Near(Color a, Color b) =>
        Math.Abs(a.R - b.R) <= 4 && Math.Abs(a.G - b.G) <= 4 && Math.Abs(a.B - b.B) <= 4;

    private static Color Pixel(Bitmap frame, Point at)
    {
        var buffer = new byte[4];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try { frame.CopyPixels(new PixelRect((int)at.X, (int)at.Y, 1, 1), handle.AddrOfPinnedObject(), 4, 4); }
        finally { handle.Free(); }
        return frame.Format == Avalonia.Platform.PixelFormats.Bgra8888
            ? Color.FromRgb(buffer[2], buffer[1], buffer[0])
            : Color.FromRgb(buffer[0], buffer[1], buffer[2]);
    }

    // ---- picker bindings (compiled): displayed text and SelectedValue path ---------------------------------

    [AvaloniaFact]
    public async Task Pickers_show_the_item_name_and_write_the_selected_id_to_the_field()
    {
        using var english = TestCulture.Pin("en-US");
        var o = await OpenAsync();
        try
        {
            Click(o.Window, Named<Button>(o.View, "AddQuantityButton"));
            var unit = VisibleNamed<ComboBox>(o.View, "UnitPicker");
            unit.SelectedIndex = 1;
            Pump();
            Shown(unit).Should().Be(o.Vm.AvailableUnits[1].Name);
            o.Vm.Fields[0].UnitOfMeasureId.Should().Be(o.Vm.AvailableUnits[1].Id);
            // «Nessuna unità» in cima toglie la scelta, e la casella lo dice.
            unit.SelectedIndex = 0;
            Pump();
            o.Vm.Fields[0].UnitOfMeasureId.Should().BeNull();
            Shown(unit).Should().Be(Strings.Unit_None);
            unit.PlaceholderText.Should().Be(Strings.HabitBuilder_Field_Unit, "finché non si sceglie, dice che cosa vi si sceglie");

            Click(o.Window, Named<Button>(o.View, "AddTimeButton"));
            var time = o.View.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "UnitPicker" && c.DataContext == o.Vm.Fields[1]);
            time.SelectedIndex = 1;
            Pump();
            Shown(time).Should().Be(o.Vm.AvailableTimeUnits[1].Name);
            o.Vm.Fields[1].UnitOfMeasureId.Should().Be(o.Vm.AvailableTimeUnits[1].Id);
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    [AvaloniaFact]
    public async Task The_journal_gesture_picker_shows_the_label_and_writes_the_gesture()
    {
        var o = await OpenAsync();
        try
        {
            Click(o.Window, Named<Button>(o.View, "AddTextButton"));
            o.Vm.ShowJournalGesture.Should().BeTrue();
            var box = VisibleNamed<ComboBox>(o.View, "JournalGestureBox");
            var other = o.Vm.JournalGestureOptions.First(g => g.Gesture != o.Vm.JournalGesture);
            box.SelectedIndex = o.Vm.JournalGestureOptions.ToList().IndexOf(other);
            Pump();
            Shown(box).Should().Be(other.Label);
            o.Vm.JournalGesture.Should().Be(other.Gesture);
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    // ---- window tokens (font and background), light and dark ------------------------------------------------

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Code_built_windows_take_the_font_and_background_tokens(string variant)
    {
        var theme = variant == "Dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        var launcher = new AvaloniaHabitBuilderLauncher(Host.Provider, () => null);
        var windows = new List<Window> { new Recordum.UI.Views.Startup.ConfirmationWindow("t", "m") };
        launcher.WindowCreatedForTests += windows.Add;
        var task = launcher.LaunchAsync();
        await UntilAsync(() => windows.Count == 2);
        foreach (var w in windows)
        {
            w.RequestedThemeVariant = theme;
            w.Show();
            Pump();
            try
            {
                w.TryFindResource("Brush.Background", theme, out var bg).Should().BeTrue();
                w.TryFindResource("Font.Default", theme, out var font).Should().BeTrue();
                ((ISolidColorBrush)w.Background!).Color.Should().Be(((ISolidColorBrush)bg!).Color, $"{w.GetType().Name} {variant}");
                w.FontFamily.Should().Be((FontFamily)font!, w.GetType().Name);
            }
            finally { w.Close(); }
        }
        (await task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeNull();
    }

    // ---- numeric inputs: what is saved is what is shown --------------------------------------------------

    /// <summary>La regola delle caselle con cui si registra (decisione dell'autore del 2026-12-09) vale anche qui: il tasto decimale del
    /// tastierino scrive il punto anche su una tastiera italiana, e il creatore rispondeva con la casella rossa.</summary>
    [AvaloniaTheory]
    [InlineData("it-IT", "2,5", 2.5, false)]
    [InlineData("it-IT", "2.5", 2.5, false)]
    [InlineData("it-IT", "1.500", 1.5, false)]
    [InlineData("it-IT", "1.234.567", null, true)]
    [InlineData("en-US", "2.5", 2.5, false)]
    [InlineData("en-US", "2,5", 2.5, false)]
    [InlineData("en-US", "1,234.5", null, true)]
    public async Task The_goal_target_reads_both_separators_and_never_multiplies(string culture, string text, double? expected, bool rejected)
    {
        var old = (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.CurrentUICulture);
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);
        var o = await OpenAsync();
        try
        {
            Click(o.Window, Named<Button>(o.View, "AddQuantityButton"));
            o.Vm.GoalBrick.HasGoal = true;
            o.Vm.GoalBrick.Target = 7m;
            Pump();
            var box = Named<TextBox>(o.View, "GoalTargetBox");
            box.Text = text;
            Pump();
            if (rejected)
            {
                DataValidationErrors.GetHasErrors(box).Should().BeTrue();
                o.Vm.GoalBrick.Target.Should().BeNull("un rifiuto svuota il valore: Lancia non salva il vecchio mentre la casella mostra un altro testo");
                box.Text.Should().Be(text);
            }
            else o.Vm.GoalBrick.Target.Should().Be((decimal)expected!.Value);
            o.Vm.GoalBrick.Target.Should().NotBe(7m).And.NotBe(25m).And.NotBe(1500m);
        }
        finally
        {
            o.Window.Close(); o.Scope.Dispose();
            System.Globalization.CultureInfo.CurrentCulture = old.CurrentCulture;
            System.Globalization.CultureInfo.CurrentUICulture = old.CurrentUICulture;
        }
    }

    [AvaloniaTheory]
    [InlineData("it-IT", "2.5")]
    [InlineData("en-US", "2,5")]
    public async Task The_weekly_target_rejects_what_is_not_an_integer(string culture, string text)
    {
        var old = (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.CurrentUICulture);
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);
        var o = await OpenAsync();
        try
        {
            o.Vm.Schedule.IsExpanded = true;
            o.Vm.Schedule.ScheduleType = ScheduleType.WeeklyX;
            o.Vm.Schedule.WeeklyTarget = 3;
            Pump();
            var box = Named<TextBox>(o.View, "WeeklyTargetBox");
            box.Text = text;
            Pump();
            DataValidationErrors.GetHasErrors(box).Should().BeTrue();
            o.Vm.Schedule.WeeklyTarget.Should().BeNull();
        }
        finally
        {
            o.Window.Close(); o.Scope.Dispose();
            System.Globalization.CultureInfo.CurrentCulture = old.CurrentCulture;
            System.Globalization.CultureInfo.CurrentUICulture = old.CurrentUICulture;
        }
    }

    [AvaloniaFact]
    public async Task The_schedule_number_boxes_have_a_visible_caption_and_an_accessible_name()
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync();
        try
        {
            o.Vm.Schedule.IsExpanded = true;
            o.Vm.Schedule.ScheduleType = ScheduleType.WeeklyX;
            Pump();
            var weekly = Named<TextBox>(o.View, "WeeklyTargetBox");
            Avalonia.Automation.AutomationProperties.GetName(weekly).Should().Be(Recordum.Presentation.Resources.Strings.Editor_Field_TimesPerWeek);
            ((Avalonia.Controls.Panel)weekly.Parent!).Children.OfType<TextBlock>().Should()
                .Contain(t => t.Text == Recordum.Presentation.Resources.Strings.Editor_Field_TimesPerWeek && t.IsEffectivelyVisible);

            o.Vm.Schedule.ScheduleType = ScheduleType.EveryXDays;
            Pump();
            var every = Named<TextBox>(o.View, "EveryXDaysBox");
            Avalonia.Automation.AutomationProperties.GetName(every).Should().Be(Recordum.Presentation.Resources.Strings.Editor_Field_EveryXDays);
            ((Avalonia.Controls.Panel)every.Parent!).Children.OfType<TextBlock>().Should()
                .Contain(t => t.Text == Recordum.Presentation.Resources.Strings.Editor_Field_EveryXDays && t.IsEffectivelyVisible);
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Free_schedule_hides_goal_and_streak_and_shows_free_help()
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync();
        try
        {
            Click(o.Window, Named<Button>(o.View, "AddQuantityButton"));
            var scheduleBox = Named<ComboBox>(o.View, "ScheduleTypeBox");
            var streakPanel = Named<WrapPanel>(o.View, "StreakControlsPanel");
            var goalPanel = Named<StackPanel>(o.View, "GoalSectionPanel");
            var freeHelp = Named<TextBlock>(o.View, "ScheduleFreeHelp");

            streakPanel.IsEffectivelyVisible.Should().BeTrue();
            goalPanel.IsEffectivelyVisible.Should().BeTrue();
            freeHelp.IsEffectivelyVisible.Should().BeFalse();

            scheduleBox.SelectedItem = ScheduleType.Free;
            Pump();

            o.Vm.Schedule.IsFree.Should().BeTrue();
            Shown(scheduleBox).Should().Be(Recordum.Presentation.Resources.Strings.Schedule_Free);
            freeHelp.IsEffectivelyVisible.Should().BeTrue();
            freeHelp.Text.Should().Be(Recordum.Presentation.Resources.Strings.Schedule_Free_Help);
            streakPanel.IsEffectivelyVisible.Should().BeFalse();
            goalPanel.IsEffectivelyVisible.Should().BeFalse();

            scheduleBox.SelectedItem = ScheduleType.Daily;
            Pump();

            streakPanel.IsEffectivelyVisible.Should().BeTrue();
            goalPanel.IsEffectivelyVisible.Should().BeTrue();
            freeHelp.IsEffectivelyVisible.Should().BeFalse();
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Count_how_appears_only_for_counter_and_sessions_disables_time_field()
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync();
        try
        {
            var countHow = Named<StackPanel>(o.View, "CountHowPanel");
            countHow.IsEffectivelyVisible.Should().BeTrue("Action può diventare un contatore");
            Named<RadioButton>(o.View, "CountHowTimes").IsChecked.Should().NotBeTrue();
            Named<RadioButton>(o.View, "CountHowSessions").IsChecked.Should().NotBeTrue();
            Named<RadioButton>(o.View, "CountHowValues").IsChecked.Should().NotBeTrue();

            // State (solo Scala) → nascosto
            Click(o.Window, Named<Button>(o.View, "AddScaleButton"));
            o.Vm.DerivedType.Should().Be(HabitType.State);
            countHow.IsEffectivelyVisible.Should().BeFalse();
            Click(o.Window, VisibleNamed<Button>(o.View, "RemoveFieldButton"));

            // Resistance → nascosto
            Named<CheckBox>(o.View, "AbstinenceCheck").IsChecked = true;
            Pump();
            o.Vm.DerivedType.Should().Be(HabitType.Resistance);
            countHow.IsEffectivelyVisible.Should().BeFalse();
            Named<CheckBox>(o.View, "AbstinenceCheck").IsChecked = false;
            Pump();

            // Journal (solo Testo) → nascosto
            Click(o.Window, Named<Button>(o.View, "AddTextButton"));
            o.Vm.DerivedType.Should().Be(HabitType.Journal);
            countHow.IsEffectivelyVisible.Should().BeFalse();
            Click(o.Window, VisibleNamed<Button>(o.View, "RemoveFieldButton"));

            // Volte → Counter (+1), aiuto di Volte visibile
            Named<RadioButton>(o.View, "CountHowTimes").IsChecked = true;
            Pump();
            o.Vm.DerivedType.Should().Be(HabitType.Counter);
            countHow.IsEffectivelyVisible.Should().BeTrue();
            Named<RadioButton>(o.View, "CountHowTimes").IsChecked.Should().BeTrue();
            Named<TextBlock>(o.View, "CountHowTimesHelp").IsEffectivelyVisible.Should().BeTrue();

            // Passa a Sessioni con durata: tessera Tempo spenta con il suo suggerimento, A intervalli nascosto
            Named<RadioButton>(o.View, "CountHowSessions").IsChecked = true;
            Pump();
            o.Vm.CounterMode.Should().Be(CounterCountingMode.Sessions);
            o.Vm.Sessions.Should().BeTrue();
            Named<Button>(o.View, "AddTimeButton").IsEnabled.Should().BeFalse();
            Named<TextBlock>(o.View, "TimeHint").Text.Should().Be(Recordum.Presentation.Resources.Strings.HabitBuilder_Field_TimeInSessions_Hint);
            Named<ToggleButton>(o.View, "SessionToggle").IsEffectivelyVisible.Should().BeFalse();

            // Aggiungere un campo Tempo in Valori e poi tornare a Sessioni con durata rimuove il campo Tempo
            Named<RadioButton>(o.View, "CountHowValues").IsChecked = true;
            Pump();
            Click(o.Window, Named<Button>(o.View, "AddTimeButton"));
            o.Vm.DerivedType.Should().Be(HabitType.Counter);
            o.Vm.Fields.Should().ContainSingle(f => f.Nature == FieldNature.Time);
            countHow.IsEffectivelyVisible.Should().BeTrue();

            Named<RadioButton>(o.View, "CountHowSessions").IsChecked = true;
            Pump();
            o.Vm.Fields.Should().NotContain(f => f.Nature == FieldNature.Time);
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    // Copre punto 10 della review: CountHowTimes.IsEnabled segue CanEnableCounter quando ci sono campi.
    [AvaloniaFact]
    public async Task Count_how_times_is_disabled_when_counter_has_fields()
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync();
        try
        {
            Click(o.Window, Named<Button>(o.View, "AddQuantityButton"));
            var times = Named<RadioButton>(o.View, "CountHowTimes");
            var sessions = Named<RadioButton>(o.View, "CountHowSessions");
            var values = Named<RadioButton>(o.View, "CountHowValues");

            o.Vm.DerivedType.Should().Be(HabitType.Counter);
            values.IsChecked.Should().BeTrue();
            times.IsEnabled.Should().BeFalse();

            sessions.IsChecked = true;
            Pump();
            times.IsEnabled.Should().BeFalse();

            Click(o.Window, VisibleNamed<Button>(o.View, "RemoveFieldButton"));
            times.IsEnabled.Should().BeTrue();
            times.IsChecked = true;
            Pump();
            o.Vm.CountsOccurrences.Should().BeTrue();
            times.IsChecked.Should().BeTrue();
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }

    [AvaloniaFact]
    public async Task Counter_checkbox_is_gone_and_count_how_is_visible_on_open()
    {
        using var _ = TestCulture.Pin();
        var o = await OpenAsync();
        try
        {
            o.View.GetVisualDescendants().OfType<Control>().Should().NotContain(c => c.Name == "CounterCheck");
            Named<StackPanel>(o.View, "CountHowPanel").IsEffectivelyVisible.Should().BeTrue();
            var times = Named<RadioButton>(o.View, "CountHowTimes");
            var sessions = Named<RadioButton>(o.View, "CountHowSessions");
            var values = Named<RadioButton>(o.View, "CountHowValues");
            times.IsChecked.Should().NotBeTrue();
            sessions.IsChecked.Should().NotBeTrue();
            values.IsChecked.Should().NotBeTrue();

            var valuesHint = Named<TextBlock>(o.View, "CountHowValuesHint");
            valuesHint.IsEffectivelyVisible.Should().BeFalse();
            Named<TextBlock>(o.View, "CountHowTimesHelp").IsEffectivelyVisible.Should().BeFalse();
            Named<TextBlock>(o.View, "CountHowHelp").IsEffectivelyVisible.Should().BeFalse();

            // Scegliere Valori senza campi mostra il suggerimento senza accendere il segmento.
            Click(o.Window, values);
            o.Vm.DerivedType.Should().Be(HabitType.Action);
            values.IsChecked.Should().NotBeTrue();
            valuesHint.IsEffectivelyVisible.Should().BeTrue();
            valuesHint.Text.Should().Be(Recordum.Presentation.Resources.Strings.HabitBuilder_CountHow_Values_Hint);

            // Aggiungere Quantità accende Valori e nasconde il suggerimento.
            Click(o.Window, Named<Button>(o.View, "AddQuantityButton"));
            o.Vm.DerivedType.Should().Be(HabitType.Counter);
            values.IsChecked.Should().BeTrue();
            valuesHint.IsEffectivelyVisible.Should().BeFalse();
        }
        finally { o.Window.Close(); o.Scope.Dispose(); }
    }
}
