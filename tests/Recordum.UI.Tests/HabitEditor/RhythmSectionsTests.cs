using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.HomeRow;
using Recordum.Core.Models;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.Goals;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.Presentation.ViewModels.HabitEditor.Sections;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitEditor;
using Recordum.UI.Views.HabitEditor.Sections;
using Xunit;
using static Recordum.UI.Tests.HabitEditor.EditorPaneTests;

namespace Recordum.UI.Tests.HabitEditor;

/// <summary>F2b Task 7: le sei sezioni del ritmo di Configura, su DB privato (stesso host di EditorPaneTests).</summary>
public class RhythmSectionsTests
{
    private static async Task<T> InScope<T>(Func<IServiceProvider, Task<T>> f)
    {
        using var scope = Host.Provider.CreateScope();
        return await f(scope.ServiceProvider);
    }

    private static Task<HabitConfig?> ConfigAsync(Guid id) =>
        InScope(sp => sp.GetRequiredService<IHabitConfigService>().GetAsync(id).AsTask());

    private static Task<HabitUiPrefs> PrefsAsync(Guid id) =>
        InScope(sp => sp.GetRequiredService<IHabitUiPrefsService>().GetAsync(id).AsTask());

    private static Task<Goal?> GoalAsync(Guid id) =>
        InScope(sp => sp.GetRequiredService<IGoalService>().GetActiveAsync(id).AsTask());

    private static async Task<(Opened O, EditorPane Pane, TSection Section, TView View)> OpenSectionAsync<TSection, TView>(
        Func<HabitEditorViewModel, TSection> pick, string name, HabitType type = HabitType.Action)
        where TSection : SectionViewModelBase where TView : Control
    {
        var id = await CreateAsync($"{name}-{Guid.NewGuid():N}", NodeType.Habit, type);
        var o = await OpenAsync(id);
        var pane = await OpenConfiguraAsync(o);
        var section = pick(o.Vm.Workspace.ActiveSubjectTab!.Screen.Editor);
        section.IsVisible.Should().BeTrue("la sezione si applica a questo tipo");
        section.IsExpanded = true;
        PrivateDbHost.Pump();
        return (o, pane, section, pane.GetVisualDescendants().OfType<TView>().Single());
    }

    private static void TypeInto(Opened o, TextBox box, string text)
    {
        box.Focus();
        PrivateDbHost.Pump();
        box.SelectAll();
        o.Window.KeyTextInput(text);
        PrivateDbHost.Pump();
        box.Text.Should().Be(text, "il testo e' arrivato nella casella (fuoco: {0})", box.IsFocused);
        o.Window.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "NameBox").Focus();   // perdita del fuoco: il binding e' LostFocus
        PrivateDbHost.Pump();
    }

    [AvaloniaFact]
    public async Task Scheduling_specific_days_and_weekly_target_reach_the_db()
    {
        var (o, _, s, v) = await OpenSectionAsync<SchedulingSectionViewModel, SchedulingSectionView>(e => e.Scheduling, "Sch");
        try
        {
            Named<ComboBox>(v, "ScheduleTypeBox").SelectedItem = ScheduleType.SpecificDays;
            PrivateDbHost.Pump();
            var toggles = v.GetVisualDescendants().OfType<ToggleButton>().Where(t => t.Classes.Contains("pill")).ToList();
            toggles.Should().HaveCount(7).And.OnlyContain(t => t.IsEffectivelyVisible);
            toggles[0].IsChecked = true;   // Mon
            toggles[2].IsChecked = true;   // Wed
            await UntilAsync(() => ConfigAsync(o.Id).GetAwaiter().GetResult() is { ScheduleType: ScheduleType.SpecificDays, ScheduleDaysJson: not null } c
                && c.ScheduleDaysJson.Contains("Mon") && c.ScheduleDaysJson.Contains("Wed") && !c.ScheduleDaysJson.Contains("Tue"));

            Named<ComboBox>(v, "ScheduleTypeBox").SelectedItem = ScheduleType.WeeklyX;
            PrivateDbHost.Pump();
            TypeInto(o, Named<TextBox>(v, "WeeklyTargetBox"), "3");
            await UntilAsync(() => ConfigAsync(o.Id).GetAwaiter().GetResult() is { ScheduleType: ScheduleType.WeeklyX, ScheduleWeeklyTarget: 3 });
        }
        finally { o.Window.Close(); }
    }

    /// <summary>«Mensile» non chiedeva quali giorni: l'abitudine non era più prevista, senza dirlo.</summary>
    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Days_of_the_month_are_ticked_as_on_a_calendar(string variant)
    {
        using var _ = TestCulture.Pin();
        var app = Avalonia.Application.Current!;
        var before = app.RequestedThemeVariant;
        app.RequestedThemeVariant = variant == "Dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        var (o, pane, s, v) = await OpenSectionAsync<SchedulingSectionViewModel, SchedulingSectionView>(e => e.Scheduling, "Affitto");
        try
        {
            var row = pane.GetVisualDescendants().OfType<ConfigRow>().Single(r => r.Section == s);
            var type = Named<ComboBox>(v, "ScheduleTypeBox");
            type.Items.Cast<ScheduleType>().Should().NotContain(ScheduleType.Custom);
            type.SelectedItem = ScheduleType.Monthly;
            PrivateDbHost.Pump();
            Named<TextBlock>(row, "ErrorText").Text.Should().Be("Scegli almeno un giorno.");
            Named<TextBlock>(row, "SummaryText").Text.Should().Be("Nessun giorno scelto");

            var days = Named<ItemsControl>(v, "MonthDaysList").GetVisualDescendants().OfType<ToggleButton>().ToList();
            days.Select(d => d.Content).Should().Equal(Enumerable.Range(1, 31).Select(d => $"{d}"));
            days.Should().OnlyContain(d => d.IsEffectivelyVisible);
            Point At(int day) => days[day - 1].TranslatePoint(default, v)!.Value;
            (At(8).X, At(8).Y > At(1).Y, At(7).Y).Should().Be((At(1).X, true, At(1).Y), "sette per riga");
            (At(7).X + days[6].Bounds.Width).Should().BeLessThanOrEqualTo(v.Bounds.Width);
            Named<TextBlock>(v, "MonthDaysHelp").IsEffectivelyVisible.Should().BeFalse();

            days[0].IsChecked = true;
            days[30].IsChecked = true;
            await UntilAsync(() => ConfigAsync(o.Id).GetAwaiter().GetResult() is { ScheduleType: ScheduleType.Monthly, ScheduleMonthlyDaysJson: "[1,31]" });
            PrivateDbHost.Pump();
            Named<TextBlock>(row, "ErrorText").IsEffectivelyVisible.Should().BeFalse();
            Named<TextBlock>(row, "SummaryText").Text.Should().Be("Ogni mese, giorni 1, 31");
            Named<TextBlock>(v, "MonthDaysHelp").IsEffectivelyVisible.Should().BeTrue("febbraio non ha il 31");
            ScreenshotProbeTests.Capture(o.Window, $"configura-month-days-{variant.ToLowerInvariant()}");
        }
        finally { o.Window.Close(); app.RequestedThemeVariant = before; }
    }

    [AvaloniaFact]
    public async Task Streak_mode_reaches_the_db()
    {
        var (o, _, _, v) = await OpenSectionAsync<StreakSectionViewModel, StreakSectionView>(e => e.Streak, "Str");
        try
        {
            Named<ComboBox>(v, "StreakModeBox").SelectedItem = StreakMode.Weekly;
            Named<ComboBox>(v, "StreakRecoveryBox").SelectedItem = StreakRecovery.GraceDay;
            PrivateDbHost.Pump();
            // Sotto ogni scelta, che cosa succede davvero.
            Named<TextBlock>(v, "StreakModeHelp").Text.Should().Be(StreakLabels.Help(StreakMode.Weekly));
            Named<TextBlock>(v, "StreakRecoveryHelp").Text.Should().Be(StreakLabels.Help(StreakRecovery.GraceDay));
            await UntilAsync(() => ConfigAsync(o.Id).GetAwaiter().GetResult() is { StreakMode: StreakMode.Weekly, StreakRecovery: StreakRecovery.GraceDay });
        }
        finally { o.Window.Close(); }
    }

    /// <summary>«Date fisse» era sempre un errore: nessuna schermata faceva scrivere le due date (F2b-2). I giorni mobili si
    /// scrivevano in fondo alla colonna, e un obiettivo non si poteva togliere.</summary>
    [AvaloniaFact]
    public async Task A_goal_goes_through_every_period_and_can_be_taken_away()
    {
        using var _ = TestCulture.Pin();
        var (o, pane, s, v) = await OpenSectionAsync<GoalSectionViewModel, GoalSectionView>(e => e.Goal, "Goal");
        try
        {
            var row = pane.GetVisualDescendants().OfType<ConfigRow>().Single(r => r.Section == s);
            var error = Named<TextBlock>(row, "ErrorText");
            Goal? Saved() => GoalAsync(o.Id).GetAwaiter().GetResult();
            Named<Button>(v, "RemoveGoalButton").IsEffectivelyVisible.Should().BeFalse("non c'è ancora niente da togliere");
            Named<Control>(v, "MeasurePanel").IsEffectivelyVisible.Should().BeFalse("un'azione conta solo le volte");
            Shown(v, "TargetUnit").Should().Be("volte");

            TypeInto(o, Named<TextBox>(v, "TargetBox"), "7");
            await UntilAsync(() => Saved() is { TargetValue: 7m, PeriodType: GoalPeriodType.Rolling, RollingDays: 1 });
            Named<TextBlock>(row, "SummaryText").Text.Should().Be("7 volte al giorno");

            var period = Named<ComboBox>(v, "PeriodBox");
            period.SelectedItem = GoalPeriodChoice.LastDays;
            await UntilAsync(() => Saved() is { RollingDays: 7 });
            var days = Named<TextBox>(v, "RollingDaysBox");
            days.IsEffectivelyVisible.Should().BeTrue("il numero si scrive dove lo si chiede");
            TypeInto(o, days, "10");
            await UntilAsync(() => Saved() is { RollingDays: 10 });

            period.SelectedItem = GoalPeriodChoice.Dates;
            PrivateDbHost.Pump();
            days.IsEffectivelyVisible.Should().BeFalse();
            error.IsEffectivelyVisible.Should().BeTrue("accanto ai campi, non solo in fondo alla colonna");
            error.Text.Should().Be("Scegli sia il primo sia l'ultimo giorno.");
            Saved()!.PeriodType.Should().Be(GoalPeriodType.Rolling, "a metà non si salva");
            foreach (var n in new[] { "StartPicker", "EndPicker" }) Named<CalendarDatePicker>(v, n).IsEffectivelyVisible.Should().BeTrue(n);
            Named<CalendarDatePicker>(v, "StartPicker").SelectedDate = new DateTime(2026, 1, 1);
            Named<CalendarDatePicker>(v, "EndPicker").SelectedDate = new DateTime(2026, 12, 31);
            await UntilAsync(() => Saved() is { PeriodType: GoalPeriodType.Fixed } g && g.PeriodStart == new DateOnly(2026, 1, 1) && g.PeriodEnd == new DateOnly(2026, 12, 31));
            PrivateDbHost.Pump();
            error.IsEffectivelyVisible.Should().BeFalse();

            period.SelectedItem = GoalPeriodChoice.AllTime;
            await UntilAsync(() => Saved() is { PeriodType: GoalPeriodType.Open, PeriodStart: null });

            var remove = Named<Button>(v, "RemoveGoalButton");
            remove.IsEffectivelyVisible.Should().BeTrue();
            remove.Command!.Execute(null);
            await UntilAsync(() => Saved() is null);
            PrivateDbHost.Pump();
            Named<TextBox>(v, "TargetBox").Text.Should().BeNullOrEmpty();
            period.SelectedItem.Should().Be(GoalPeriodChoice.EachDay);
            Named<TextBlock>(row, "SummaryText").Text.Should().Be("Nessun obiettivo");
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_goal_can_count_the_field_or_the_times_and_follows_the_fields()
    {
        using var _ = TestCulture.Pin();
        var (o, _, s, v) = await OpenSectionAsync<GoalSectionViewModel, GoalSectionView>(e => e.Goal, "GoalField", HabitType.Counter);
        try
        {
            var editor = o.Vm.Workspace.ActiveSubjectTab!.Screen.Editor;
            var measure = Named<ComboBox>(v, "MeasureBox");
            measure.IsEffectivelyVisible.Should().BeFalse("senza campi si contano le volte");

            await editor.Metrics.AddMetricCommand.ExecuteAsync(null);
            await UntilAsync(() => measure.IsEffectivelyVisible);
            editor.Metrics.Metrics[0].Name = "Distanza";
            await UntilAsync(() => measure.Items.Cast<GoalMeasure>().Select(m => m.Name).SequenceEqual(["Distanza", "Volte"]));
            PrivateDbHost.Pump();
            measure.SelectedItem.Should().Be(s.Measures[0], "un obiettivo nuovo conta ciò che l'abitudine misura");

            TypeInto(o, Named<TextBox>(v, "TargetBox"), "2,5");
            await UntilAsync(() => GoalAsync(o.Id).GetAwaiter().GetResult() is { TargetValue: 2.5m } g && g.MetricDefinitionId == editor.Metrics.Metrics[0].Id);
            measure.SelectedItem = s.Measures[1];
            await UntilAsync(() => GoalAsync(o.Id).GetAwaiter().GetResult() is { MetricDefinitionId: null });
            Shown(v, "TargetUnit").Should().Be("volte");
        }
        finally { o.Window.Close(); }
    }

    private static string? Shown(Control root, string name) => Named<TextBlock>(root, name).Text;

    [AvaloniaFact]
    public async Task Goal_target_text_the_binding_rejects_leaves_the_stored_value()
    {
        using var _ = TestCulture.Pin();
        var (o, _, s, v) = await OpenSectionAsync<GoalSectionViewModel, GoalSectionView>(e => e.Goal, "GoalRej");
        try
        {
            TypeInto(o, Named<TextBox>(v, "TargetBox"), "7");
            await UntilAsync(() => GoalAsync(o.Id).GetAwaiter().GetResult() is { TargetValue: 7m });
            TypeInto(o, Named<TextBox>(v, "TargetBox"), "abc");
            PrivateDbHost.Pump();
            await Task.Delay(300);   // un'eventuale scrittura sbagliata e' fire-and-forget: le si da' il tempo di arrivare
            (await GoalAsync(o.Id))!.TargetValue.Should().Be(7m, "un refuso non sovrascrive il valore salvato (R6)");
            s.TargetValue.Should().Be(7m);
            DataValidationErrors.GetHasErrors(Named<TextBox>(v, "TargetBox")).Should().BeTrue("la casella lo segna");
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task ResetTime_reaches_the_db_and_the_warning_is_visible()
    {
        var (o, _, _, v) = await OpenSectionAsync<ResetTimeSectionViewModel, ResetTimeSectionView>(e => e.ResetTime, "Rst");
        try
        {
            var warning = Named<TextBlock>(v, "ResetWarning");
            warning.IsEffectivelyVisible.Should().BeTrue("decisione 8: il cambio reinterpreta lo storico");
            warning.Text.Should().Be(Recordum.Presentation.Resources.Strings.Editor_ResetTime_Warning);
            TypeInto(o, Named<TextBox>(v, "ResetTimeBox"), "04:00");
            await UntilAsync(() => ReadAsync(o.Id).GetAwaiter().GetResult().ResetTime == new TimeOnly(4, 0));
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task Changing_the_reset_time_with_the_screen_open_moves_the_calendar_today()
    {
        var clock = Host.Clock.Now;
        Host.Clock.Now = new DateTimeOffset(2026, 3, 15, 2, 30, 0, TimeSpan.Zero);   // 02:30: col reset 04:00 e' ancora il 14
        var (o, _, _, v) = await OpenSectionAsync<ResetTimeSectionViewModel, ResetTimeSectionView>(e => e.ResetTime, "RstCal");
        try
        {
            var calendar = o.Vm.Workspace.ActiveSubjectTab!.Screen.Calendar;
            DateOnly? Today() => calendar.Cells.SingleOrDefault(c => c.IsToday)?.Date;
            Today().Should().Be(new DateOnly(2026, 3, 15), "reset predefinito: il 15 e' gia' iniziato");

            TypeInto(o, Named<TextBox>(v, "ResetTimeBox"), "04:00");
            await UntilAsync(() => Today() == new DateOnly(2026, 3, 14));
            Named<TextBlock>(v, "ResetWarning").IsEffectivelyVisible.Should().BeTrue();
        }
        finally { o.Window.Close(); Host.Clock.Now = clock; }
    }

    [AvaloniaFact]
    public async Task Registration_repeatable_and_the_journal_gesture_reach_the_db()
    {
        var (o, _, _, v) = await OpenSectionAsync<RegistrationSectionViewModel, RegistrationSectionView>(e => e.Registration, "Reg", HabitType.Counter);
        try
        {
            Named<CheckBox>(v, "RepeatableBox").IsChecked = true;
            await UntilAsync(() => ConfigAsync(o.Id).GetAwaiter().GetResult() is { Repeatable: true });
        }
        finally { o.Window.Close(); }

        var (o2, _, s2, v2) = await OpenSectionAsync<RegistrationSectionViewModel, RegistrationSectionView>(e => e.Registration, "RegJ", HabitType.Journal);
        try
        {
            Named<ComboBox>(v2, "GestureBox").SelectedItem = s2.GestureOptions.Single(g => g.Gesture == JournalPrimaryGesture.QuickNote);
            await UntilAsync(() => PrefsAsync(o2.Id).GetAwaiter().GetResult()
                .JournalGesture == JournalPrimaryGesture.QuickNote);
        }
        finally { o2.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task HomeRow_strip_reaches_the_db_and_changes_the_real_home_row()
    {
        var (o, _, s, v) = await OpenSectionAsync<HomeRowSectionViewModel, HomeRowSectionView>(e => e.HomeRow, "Hrw");
        try
        {
            var row = () => o.Vm.Home.Rows.Single(r => r.HabitNodeId == o.Id);
            row().StripLength.Should().Be(HomeStrip.Days14, "ogni tipo ha la striscia (GIO-3)");
            row().StripCounts.Length.Should().Be(14);
            Named<ComboBox>(v, "StripBox").SelectedItem = s.StripOptions.Single(x => x.Strip == HomeStrip.None);
            await UntilAsync(() => PrefsAsync(o.Id).GetAwaiter().GetResult().Strip == HomeStrip.None);
            await UntilAsync(() => row().StripLength == HomeStrip.None && row().StripCounts.Length == 0);
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_rhythm_sections_have_a_branch_and_only_for_their_own_types()
    {
        var (o, pane, _, _) = await OpenSectionAsync<SchedulingSectionViewModel, SchedulingSectionView>(e => e.Scheduling, "Brn");
        try
        {
            var editor = o.Vm.Workspace.ActiveSubjectTab!.Screen.Editor;
            foreach (SectionViewModelBase sec in new SectionViewModelBase[] { editor.Scheduling, editor.Streak, editor.Goal, editor.ResetTime, editor.Registration, editor.HomeRow })
                SectionContent.Has(sec, SectionPart.Main).Should().BeTrue(sec.Title);
            editor.Registration.IsVisible.Should().BeFalse("un'azione non ha registrazione");
            pane.GetVisualDescendants().OfType<ConfigRow>().Where(r => r.IsVisible)
                .Select(r => r.Section).Should().NotContain(editor.Registration);
        }
        finally { o.Window.Close(); }
    }
}
