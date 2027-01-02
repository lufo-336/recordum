using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Enums;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.Goals;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitBuilder;
using Xunit;

namespace Recordum.UI.Tests.HabitBuilder;

/// <summary>Onda 3a Task 5: il creatore nei blocchi di spec §6.4 — Chi e', Cosa registri, Quando conta a sinistra, "Come appare
/// in Home" nella colonna di destra; in fondo Annulla · Salva come modello · Crea abitudine.</summary>
public class BuilderBlocksTests
{
    private static readonly PrivateDbHost Host = new("recordum-ui-hbblocks");
    private static void Pump() => PrivateDbHost.Pump();

    internal sealed record Opened(IServiceScope Scope, HabitBuilderViewModel Vm, HabitBuilderView View, Window Window) : IDisposable
    {
        public void Dispose() { Window.Close(); Scope.Dispose(); }
    }

    internal static async Task<Opened> OpenAsync(double width = 1100, double height = 1400)
    {
        var scope = Host.Provider.CreateScope();
        var vm = scope.ServiceProvider.GetRequiredService<HabitBuilderViewModel>();
        await vm.InitializeAsync();
        var view = new HabitBuilderView { DataContext = vm };
        var w = new Window { Width = width, Height = height, Content = view };
        w.Show();
        Pump();
        return new Opened(scope, vm, view, w);
    }

    internal static T Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Click(Window w, Control c)
    {
        c.BringIntoView();
        Pump();
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w)!.Value;
        w.MouseDown(p, MouseButton.Left);
        w.MouseUp(p, MouseButton.Left);
        Pump();
    }

    internal static IReadOnlyList<TextBlock> BlockTitles(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("block") && t.IsEffectivelyVisible).ToList();

    internal static double Top(Visual v, Visual root) => v.TranslatePoint(new Point(0, 0), root)!.Value.Y;
    internal static double Left(Visual v, Visual root) => v.TranslatePoint(new Point(0, 0), root)!.Value.X;

    internal static string Shown(TextBlock t) =>
        t.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Run>().Select(r => r.Text)) : t.Text ?? string.Empty;

    [AvaloniaFact]
    public async Task Blocks_follow_the_spec_order()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();

        var stack = Named<StackPanel>(o.View, "BlocksStack");
        BlockTitles(stack).OrderBy(t => Top(t, o.View)).Select(t => t.Text).Should().Equal(
            Strings.Editor_Block_Identity, Strings.Editor_Block_Record, Strings.Editor_Block_When);

        var host = Named<Border>(o.View, "PreviewHost");
        BlockTitles(host).Select(t => t.Text).Should().Equal(Strings.Editor_Block_Home);
        Left(host, o.View).Should().BeGreaterThanOrEqualTo(stack.Bounds.Width, "la Home e' la colonna di destra");
        host.GetVisualDescendants().OfType<BuilderPreviewPane>().Should().ContainSingle();
    }

    /// <summary>Quello che una scelta chiede sta sotto quella scelta: i segmenti erano in fondo, dentro «Avanzate», che per
    /// un'azione si apriva sul vuoto.</summary>
    [AvaloniaFact]
    public async Task The_segments_are_written_under_the_choice_that_asks_for_them()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        o.Vm.Name = "Corsa";
        Named<Button>(o.View, "AddQuantityButton").Command!.Execute(FieldNature.Quantity);
        Pump();

        var record = Named<StackPanel>(o.View, "RecordBlock");
        var toggle = Named<ToggleButton>(record, "SessionToggle");
        Named<StackPanel>(record, "SegmentsPanel").IsEffectivelyVisible.Should().BeFalse("prima si sceglie «A intervalli»");
        Click(o.Window, toggle);
        var segments = Named<ItemsControl>(record, "SegmentsList");
        segments.IsEffectivelyVisible.Should().BeTrue();
        segments.ItemCount.Should().Be(2, "nasce con Lavoro e Riposo");
        Top(segments, o.View).Should().BeGreaterThan(Top(toggle, o.View));

        // Senza un segmento non c'e' niente da scorrere: lo si dice, e aggiungerne uno basta.
        while (o.Vm.SessionBrick.Segments.Count > 0) o.Vm.SessionBrick.RemoveSegmentCommand.Execute(o.Vm.SessionBrick.Segments[0]);
        Pump();
        Named<TextBlock>(o.View, "LaunchBlockedText").Text.Should().Be(Strings.Editor_Error_SessionRequiresSegment);
        Click(o.Window, Named<Button>(record, "AddSegmentButton"));
        o.Vm.SessionBrick.Segments.Single().Name = "Scatto";
        Pump();
        Named<Button>(o.View, "LaunchButton").IsEffectivelyEnabled.Should().BeTrue();
    }

    /// <summary>«+ A intervalli» acceso era un bottone nero col «+», vicino a due caselle da spuntare: la stessa scelta, tre
    /// aspetti. Ogni cosa che si aggiunge o si toglie è una casella con la sua spiegazione sotto.</summary>
    [AvaloniaFact]
    public async Task What_can_be_turned_on_is_a_box_to_tick_with_its_reason_below()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        Named<Button>(o.View, "AddQuantityButton").Command!.Execute(FieldNature.Quantity);
        Pump();

        var left = Left(Named<CheckBox>(o.View, "AbstinenceCheck"), o.View);
        foreach (var (name, word, help) in new[]
        {
            ("SessionToggle", "A intervalli", Strings.HabitBuilder_Session_Help), ("GoalToggle", "Obiettivo", Strings.HabitBuilder_Goal_Help),
        })
        {
            var box = Named<ToggleButton>(o.View, name);
            box.Should().BeOfType<CheckBox>(name);
            box.Content.Should().Be(word);
            Left(box, o.View).Should().BeApproximately(left, .5, name);
            var reason = o.View.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == help && t.IsEffectivelyVisible);
            Top(reason, o.View).Should().BeGreaterThan(Top(box, o.View));
            Left(reason, o.View).Should().BeApproximately(left + 28, .5, "allineata alla parola, come le altre due");
        }
    }

    [AvaloniaFact]
    public async Task Nothing_without_effect_is_offered_and_there_is_no_advanced_block()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        Named<Button>(o.View, "AddQuantityButton").Command!.Execute(FieldNature.Quantity);
        Named<ToggleButton>(o.View, "SessionToggle").IsChecked = true;
        Named<ToggleButton>(o.View, "GoalToggle").IsChecked = true;
        Pump();
        // GIO-21: tolleranza, timer di riposo e richiesta automatica si salvano ma niente li legge.
        foreach (var n in new[] { "ToleranceBox", "RestBox", "AutoPromptBox" })
            Named<Control>(o.View, n).IsEffectivelyVisible.Should().BeFalse(n + " non ha effetto: nascosta");
        BlockTitles(o.View).Select(t => t.Text).Should().NotContain(Strings.Editor_Block_Advanced);
    }

    /// <summary>«Giorni previsti», «Un giorno di grazia»: una parola non basta a sapere che cosa succede.</summary>
    [AvaloniaFact]
    public async Task Each_streak_choice_says_what_it_does()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        var when = Named<StackPanel>(o.View, "WhenBlock");
        var (mode, recovery) = (Named<TextBlock>(when, "StreakModeHelp"), Named<TextBlock>(when, "StreakRecoveryHelp"));
        foreach (var m in Enum.GetValues<StreakMode>())
        {
            o.Vm.Schedule.StreakMode = m;
            Pump();
            mode.Text.Should().Be(StreakLabels.Help(m)).And.NotBeNullOrWhiteSpace();
        }
        foreach (var r in Enum.GetValues<StreakRecovery>())
        {
            o.Vm.Schedule.StreakRecovery = r;
            Pump();
            recovery.Text.Should().Be(StreakLabels.Help(r)).And.NotBeNullOrWhiteSpace();
        }
        Top(mode, o.View).Should().BeGreaterThan(Top(Named<ComboBox>(when, "StreakModeBox"), o.View));
        mode.IsEffectivelyVisible.Should().BeTrue();
        o.Vm.Schedule.ScheduleType = ScheduleType.Free;
        Pump();
        mode.IsEffectivelyVisible.Should().BeFalse("libera: di giorni di fila non si parla");
    }

    [AvaloniaFact]
    public async Task Field_tile_disabled_says_why()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        var quantity = Named<Button>(o.View, "AddQuantityButton");
        quantity.IsEnabled.Should().BeTrue();
        quantity.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Should().Contain(Strings.HabitBuilder_Tile_Quantity_Hint);

        Click(o.Window, Named<RadioButton>(o.View, "CountHowTimes"));
        o.Vm.CountsOccurrences.Should().BeTrue();

        quantity.IsEnabled.Should().BeFalse();
        var hint = quantity.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "QuantityHint");
        hint.Text.Should().Be(Strings.HabitBuilder_Tile_Disabled_Counter).And.Be("Non con il contatore a tocco: il tocco è già la registrazione");
        hint.IsEffectivelyVisible.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task Footer_is_cancel_save_create()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        var cancel = Named<Button>(o.View, "CancelButton");
        var save = Named<Button>(o.View, "SaveAsTemplateButton");
        var create = Named<Button>(o.View, "LaunchButton");

        cancel.Classes.Should().Contain("ghost");
        save.Classes.Should().NotContain("primary").And.NotContain("ghost");
        create.Classes.Should().Contain("primary");
        create.Content.Should().Be("Crea abitudine");
        Left(cancel, o.View).Should().BeLessThan(Left(save, o.View));
        Left(save, o.View).Should().BeLessThan(Left(create, o.View));

        // Spento, e dice perche'.
        var reason = Named<TextBlock>(o.View, "LaunchBlockedText");
        create.IsEffectivelyEnabled.Should().BeFalse();
        reason.IsEffectivelyVisible.Should().BeTrue();
        reason.Text.Should().Be(Strings.HabitBuilder_Blocked_Name);
        o.Vm.Name = "Acqua";
        Pump();
        create.IsEffectivelyEnabled.Should().BeTrue();
        reason.IsEffectivelyVisible.Should().BeFalse();

        // Un solo inchiostro per finestra, anche col modulo di un'unita' nuova aperto.
        Named<Button>(o.View, "AddQuantityButton").Command!.Execute(FieldNature.Quantity);
        Pump();
        o.View.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "NewUnitButton" && b.IsEffectivelyVisible).Command!
            .Execute(o.Vm.Fields[0]);
        Pump();
        Named<Button>(o.View, "UnitFormConfirm").IsEffectivelyVisible.Should().BeTrue();
        o.View.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("primary"))
            .Should().ContainSingle().Which.Should().BeSameAs(create);
    }

    [AvaloniaFact]
    public async Task No_hex_field_no_sample_data()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        o.Vm.Name = "Acqua";
        o.Vm.Color = "#2F7FC1";
        Pump();

        var hex = new Regex("^#?[0-9A-Fa-f]{6}$");
        o.View.GetVisualDescendants().OfType<TextBox>().Should().NotContain(t => t.Text != null && hex.IsMatch(t.Text));
        var texts = o.View.GetVisualDescendants().OfType<TextBlock>().Select(Shown).ToList();
        texts.Should().NotContain(Strings.HabitBuilder_Preview_Sample).And.NotContain("Dati d'esempio").And.NotContain("Colore (hex)");
    }

    [AvaloniaFact]
    public async Task Derived_type_line_follows_the_composition()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        var line = Named<TextBlock>(o.View, "DerivedTypeLine");
        Shown(line).Should().Be("Si comporta come azione · cambia da solo con quello che registri");
        line.Inlines!.OfType<Run>().Single(r => r.FontWeight >= Avalonia.Media.FontWeight.SemiBold).Text.Should().Be("azione");

        Click(o.Window, Named<Button>(o.View, "AddTextButton"));
        Shown(line).Should().Contain(Strings.Home_HabitType_Journal);
        line.Inlines!.OfType<Run>().Single(r => r.FontWeight >= Avalonia.Media.FontWeight.SemiBold).Text.Should().Be(Strings.Home_HabitType_Journal);
    }

    // ---- Fix round 1 -------------------------------------------------------------------------------------

    [AvaloniaFact]
    public async Task The_goal_says_how_much_of_what_and_in_how_long()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        o.Vm.Name = "Acqua";
        Named<Button>(o.View, "AddQuantityButton").Command!.Execute(FieldNature.Quantity);
        o.Vm.Fields[0].UnitOfMeasureId = o.Vm.AvailableUnits.Single(u => u.Code == "l").Id;
        var when = Named<StackPanel>(o.View, "WhenBlock");
        Click(o.Window, Named<ToggleButton>(when, "GoalToggle"));

        var target = Named<TextBox>(when, "GoalTargetBox");
        target.Text = "2";
        Pump();
        Named<TextBlock>(when, "GoalTargetUnit").Text.Should().Be("l", "2 di che cosa");
        Named<TextBox>(when, "GoalNameBox").IsEffectivelyVisible.Should().BeTrue();

        var period = Named<ComboBox>(when, "GoalPeriodBox");
        period.IsEffectivelyVisible.Should().BeTrue();
        period.SelectedItem.Should().Be(GoalPeriodChoice.EachDay);
        period.ItemsSource!.Cast<GoalPeriodChoice>().Should().Equal(GoalPeriodChoice.EachDay, GoalPeriodChoice.LastDays, GoalPeriodChoice.AllTime);
        var days = Named<TextBox>(when, "RollingDaysBox");
        days.IsEffectivelyVisible.Should().BeFalse("«ogni giorno» non chiede altro");
        Named<Button>(o.View, "LaunchButton").IsEffectivelyEnabled.Should().BeTrue();

        period.SelectedItem = GoalPeriodChoice.LastDays;
        Pump();
        days.IsEffectivelyVisible.Should().BeTrue();
        days.Text.Should().Be("7");
        // Si scrive un tasto alla volta: passando da «1» la casella resta dov'e'.
        foreach (var text in new[] { "1", "14" })
        {
            days.Text = text;
            Pump();
            days.IsEffectivelyVisible.Should().BeTrue();
        }
        (o.Vm.GoalBrick.Period, o.Vm.GoalBrick.Days).Should().Be((GoalPeriodChoice.LastDays, 14));

        foreach (var wrong in new[] { "", "dieci" })
        {
            days.Text = wrong;
            Pump();
            Named<Button>(o.View, "LaunchButton").IsEffectivelyEnabled.Should().BeFalse(wrong);
            Named<TextBlock>(o.View, "LaunchBlockedText").Text.Should().StartWith("Quanti giorni: ");
        }

        // Un numero sbagliato di una casella che non serve piu' non blocca niente.
        period.SelectedItem = GoalPeriodChoice.AllTime;
        Pump();
        days.IsEffectivelyVisible.Should().BeFalse();
        Named<Button>(o.View, "LaunchButton").IsEffectivelyEnabled.Should().BeTrue();
    }

    [AvaloniaFact]
    public async Task A_loaded_goal_without_its_days_says_what_is_missing()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        o.Vm.Name = "Acqua";
        Named<Button>(o.View, "AddQuantityButton").Command!.Execute(FieldNature.Quantity);
        o.Vm.GoalBrick.Load(2m, null, GoalPeriodType.Rolling, null);   // come fa LoadTemplateAsync
        Pump();
        var days = Named<TextBox>(o.View, "RollingDaysBox");
        days.IsEffectivelyVisible.Should().BeTrue();
        days.Text.Should().BeNullOrEmpty();
        Named<TextBlock>(o.View, "LaunchBlockedText").Text.Should().Be("Quanti giorni: serve un numero sopra lo zero.");
    }

    /// <summary>La finestra, apparendo, cancellava l'unità di un modello: due caselle — tutte le unità, e solo i tempi —
    /// scrivevano lo stesso valore, e quella nascosta non trovava i litri fra i suoi. «Acqua» nasceva senza unità e a numeri interi.</summary>
    [AvaloniaTheory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(8)]
    public async Task Showing_a_loaded_template_changes_nothing_of_it(int official)
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        await o.Vm.LoadTemplateAsync(Guid.Parse($"00000003-0000-0000-0000-{official:D12}"));
        var loaded = Composition(o.Vm);
        Pump();
        Pump();
        Composition(o.Vm).Should().Equal(loaded);
        foreach (var picker in o.View.GetVisualDescendants().OfType<ComboBox>().Where(c => c.Name == "UnitPicker" && c.IsEffectivelyVisible))
        {
            Guid? shown = (picker.SelectedItem as Recordum.Core.Models.UnitOfMeasure)?.Id;
            shown.Should().Be(((FieldBlockViewModel)picker.DataContext!).UnitOfMeasureId, "la casella mostra l'unità del modello");
        }
    }

    // Tutto quello che il creatore salverebbe, una voce per riga.
    private static List<string> Composition(HabitBuilderViewModel vm) =>
    [
        $"{vm.Name} {vm.Color} {vm.Icon} {vm.DerivedType} ripetibile={vm.Repeatable} gesto={vm.JournalGesture} conta={vm.CountsOccurrences}",
        .. vm.Fields.Select(f => $"campo {f.Name} {f.MetricType} unità={f.UnitOfMeasureId} scala={f.ScaleTemplateId}"),
        .. vm.SeriesLabels.Select(l => $"serie {l.Name}"),
        $"programma {vm.Schedule.ScheduleType} {vm.Schedule.WeeklyTarget} {vm.Schedule.EveryXDays} {vm.Schedule.StreakMode} {vm.Schedule.StreakRecovery}",
        $"obiettivo {vm.GoalBrick.HasGoal} {vm.GoalBrick.Target} {vm.GoalBrick.TargetUnit} {vm.GoalBrick.Period} {vm.GoalBrick.Days}",
        .. vm.SessionBrick.Segments.Select(x => $"segmento {x.Name} {x.IsRest}"),
        $"si crea={vm.CanLaunch}",
    ];

    [AvaloniaFact]
    public async Task Rejected_text_in_tolerance_blocks_creation()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        o.Vm.Name = "Acqua";
        var create = Named<Button>(o.View, "LaunchButton");
        create.IsEffectivelyEnabled.Should().BeTrue();

        var box = Named<TextBox>(o.View, "ToleranceBox");
        box.Text = "dieci";
        Pump();
        DataValidationErrors.GetHasErrors(box).Should().BeTrue();
        create.IsEffectivelyEnabled.Should().BeFalse("la casella rossa non sparisce in silenzio");
        Named<TextBlock>(o.View, "LaunchBlockedText").Text.Should().Be("Tolleranza (minuti): non è un numero intero.");

        box.Text = "30";
        Pump();
        create.IsEffectivelyEnabled.Should().BeTrue();
        o.Vm.Schedule.StreakToleranceMinutes.Should().Be(30);

        // Vuoto e' "nessuna tolleranza", non un testo rifiutato.
        box.Text = "";
        Pump();
        DataValidationErrors.GetHasErrors(box).Should().BeFalse();
        o.Vm.Schedule.StreakToleranceMinutes.Should().BeNull();
        create.IsEffectivelyEnabled.Should().BeTrue();
    }

    /// <summary>«È una pausa» si salvava e non lo leggeva nessuno: un intervallo è un tempo col suo nome.</summary>
    [AvaloniaFact]
    public async Task An_interval_asks_only_for_its_name()
    {
        using var culture = TestCulture.Pin();
        using var o = await OpenAsync();
        Named<Button>(o.View, "AddQuantityButton").Command!.Execute(FieldNature.Quantity);
        o.Vm.SessionBrick.HasSession = true;
        Pump();
        var list = Named<ItemsControl>(o.View, "SegmentsList");
        list.GetVisualDescendants().OfType<TextBox>().Select(t => t.Text).Should().Equal("Lavoro", "Riposo");
        list.GetVisualDescendants().OfType<CheckBox>().Should().BeEmpty();
    }
}
