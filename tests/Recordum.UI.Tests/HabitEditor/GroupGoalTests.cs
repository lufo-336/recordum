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
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Presentation.ViewModels.Goals;
using Recordum.Presentation.ViewModels.HabitEditor;
using Recordum.UI.Tests.Fixtures;
using Recordum.UI.Views.HabitEditor;
using Recordum.UI.Views.HabitEditor.Sections;
using Xunit;
using static Recordum.UI.Tests.HabitEditor.EditorPaneTests;

namespace Recordum.UI.Tests.HabitEditor;

/// <summary>L'obiettivo di un gruppo si compone in Configura (richiesta dell'autore, 2026-12-22): quali abitudini, quante, in quanto
/// tempo. Coi controlli veri, fino al database e alla testa del gruppo.</summary>
public class GroupGoalTests
{
    private static async Task<T> InScope<T>(Func<IServiceProvider, Task<T>> f)
    {
        using var scope = Host.Provider.CreateScope();
        return await f(scope.ServiceProvider);
    }

    /// <summary>«Mattina»: acqua e corsa, e la lettura nel sottogruppo «Sera». Oggi è fatta l'acqua.</summary>
    private static async Task<(Guid Group, Guid Water, Guid Reading, Guid Run)> CreateMorningAsync()
    {
        var group = await CreateAsync("Mattina", NodeType.Group);
        return await InScope(async sp =>
        {
            var nodes = sp.GetRequiredService<IHabitNodeService>();
            async Task<Guid> Add(string name, string color, Guid parent, NodeType kind = NodeType.Habit) => await nodes.CreateAsync(new HabitNode
            {
                NodeType = kind, HabitType = kind == NodeType.Group ? null : HabitType.Action, Name = name, Color = color, ParentId = parent,
            });
            var water = await Add("Bere un bicchiere d'acqua", "#0EA5E9", group);
            var evening = await Add("Sera", "#7C3AED", group, NodeType.Group);
            var reading = await Add("Lettura", "#7C3AED", evening);
            var run = await Add("Corsa", "#E11D48", group);
            var now = sp.GetRequiredService<IClock>().UtcNow;
            await sp.GetRequiredService<ICompletionService>().RecordAsync(new Completion
            {
                HabitNodeId = water, CompletedAt = now.UtcDateTime, CompletedAtMs = now.ToUnixTimeMilliseconds(),
            });
            return (group, water, reading, run);
        });
    }

    private static Task<Goal?> GoalAsync(Guid id) => InScope(sp => sp.GetRequiredService<IGoalService>().GetActiveAsync(id).AsTask());

    private static CheckBox Habit(Control view, string name) => Named<ItemsControl>(view, "GoalHabitsList").GetVisualDescendants().OfType<CheckBox>()
        .Single(c => AutomationProperties.GetName(c) == name);

    private static void Click(Opened o, Control c)
    {
        c.BringIntoView();
        PrivateDbHost.Pump();
        var p = c.TranslatePoint(new Point(12, c.Bounds.Height / 2), o.Window)!.Value;
        o.Window.MouseDown(p, MouseButton.Left);
        o.Window.MouseUp(p, MouseButton.Left);
        PrivateDbHost.Pump();
    }

    /// <summary>Aspetta che la testa del gruppo dica <paramref name="figure"/>; se non lo dice, il rosso mostra che cosa dice.</summary>
    private static async Task HeadSaysAsync(Opened o, string figure)
    {
        for (var i = 0; i < 150 && !Head(o).Contains(figure); i++) { await Task.Delay(20); PrivateDbHost.Pump(); }
        Head(o).Should().Contain(figure);
    }

    private static string[] Head(Opened o) => [.. o.Vm.Workspace.ActiveSubjectTab!.Screen.GroupFigures!.Items.Select(f => $"{f.Value} {f.Caption}")];

    private static async Task<(Opened O, EditorPane Pane, HabitEditorViewModel Editor, GoalSectionView View)> OpenGoalAsync(Guid group)
    {
        var o = await OpenAsync(group);
        o.Window.Height = 1100;
        var pane = await OpenConfiguraAsync(o);
        var editor = o.Vm.Workspace.ActiveSubjectTab!.Screen.Editor;
        var row = pane.GetVisualDescendants().OfType<ConfigRow>().Single(r => r.Name == "ChildrenGoalRow");
        row.IsOpen = true;
        PrivateDbHost.Pump();
        return (o, pane, editor, row.GetVisualDescendants().OfType<GoalSectionView>().Single());
    }

    [AvaloniaFact]
    public async Task The_goal_is_made_by_choosing_habits_and_how_many()
    {
        using var _ = TestCulture.Pin();
        var (group, water, reading, run) = await CreateMorningAsync();
        var (o, _, editor, view) = await OpenGoalAsync(group);
        try
        {
            var toggle = Named<CheckBox>(view, "GroupGoalToggle");
            toggle.IsEffectivelyVisible.Should().BeTrue();
            Named<Control>(view, "GoalFields").IsEffectivelyVisible.Should().BeFalse("senza obiettivo non c'è niente da scegliere");
            Head(o).Should().Contain("0 giorni completi di fila").And.NotContain(s => s.Contains("obiettivo"));

            Click(o, toggle);
            await HeadSaysAsync(o, "1 di 3 obiettivo di oggi");
            Named<TextBox>(view, "TargetBox").IsEffectivelyVisible.Should().BeFalse("quel traguardo è delle abitudini");
            Named<Button>(view, "RemoveGoalButton").IsEffectivelyVisible.Should().BeFalse("si toglie dalla stessa casella");

            Click(o, Habit(view, "Lettura, Sera"));
            await HeadSaysAsync(o, "1 di 2 obiettivo di oggi");
            Click(o, Habit(view, "Lettura, Sera"));
            await HeadSaysAsync(o, "1 di 3 obiettivo di oggi");

            var howMany = Named<ComboBox>(view, "HowManyBox");
            howMany.SelectedItem = howMany.Items.OfType<GoalHowMany>().Single(x => x.AtLeast == 1);
            await HeadSaysAsync(o, "1 di 1 obiettivo di oggi");
            Head(o).Should().Contain("1 giorno a obiettivo");
            editor.Goal.Summary.Should().Be("Ogni giorno · almeno 1 di 3");

            var saved = (await GoalAsync(group))!;
            (saved.RequiredCount, saved.CountedHabitsJson, saved.RollingDays).Should().Be((1, null, 1));

            Click(o, Habit(view, "Corsa"));
            await UntilAsync(() => editor.Goal.Status == EditorStatus.Saved && !editor.Goal.Habits.TakesNewOnes);
            GroupGoalRule.ReadHabits((await GoalAsync(group))!.CountedHabitsJson).Should().BeEquivalentTo([water, reading]);

            // Una nuova abitudine del gruppo compare nell'elenco aperto, da spuntare.
            await InScope(async sp => await sp.GetRequiredService<IHabitNodeService>().CreateAsync(
                new HabitNode { NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "Yoga", Color = "#16A34A", ParentId = group }));
            await UntilAsync(() => editor.Goal.Habits.Items.Any(h => h.Name == "Yoga"));
            Habit(view, "Yoga").IsChecked.Should().BeFalse();
            Habit(view, "Corsa").IsChecked.Should().BeFalse();
            run.Should().NotBeEmpty();

            Click(o, toggle);
            await UntilAsync(() => !Head(o).Any(s => s.Contains("obiettivo")));
            (await GoalAsync(group)).Should().BeNull();
        }
        finally { o.Window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task Group_goal_screenshots(string variant)
    {
        using var _ = TestCulture.Pin();
        var (group, _, _, _) = await CreateMorningAsync();
        var (o, pane, editor, view) = await OpenGoalAsync(group);
        try
        {
            o.Window.Width = 1400;
            o.Window.RequestedThemeVariant = variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            editor.Goal.IsOn = true;
            editor.Goal.Habits.Items.Single(h => h.Name == "Corsa").Counts = false;
            await HeadSaysAsync(o, "1 di 2 obiettivo di oggi");
            ScreenshotProbeTests.Capture(o.Window, $"group-goal-daily-{variant.ToLowerInvariant()}");

            // Tutto dentro la colonna, e una riga per abitudine.
            var boxes = Named<ItemsControl>(view, "GoalHabitsList").GetVisualDescendants().OfType<CheckBox>().ToList();
            boxes.Should().HaveCount(3).And.OnlyContain(b => b.IsEffectivelyVisible && b.Bounds.Height >= 24);
            boxes.Select(b => b.TranslatePoint(default, view)!.Value.Y).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
            foreach (var c in new[] { "GoalHabitsList", "HowManyBox", "PeriodBox", "GoalNameBox" }.Select(n => Named<Control>(view, n)))
                c.TranslatePoint(new Point(c.Bounds.Width, 0), pane)!.Value.X.Should().BeLessThanOrEqualTo(pane.Bounds.Width, c.Name);

            editor.Goal.Habits.Items.Single(h => h.Name == "Corsa").Counts = true;
            editor.Goal.Habits.HowMany = editor.Goal.Habits.HowManyOptions.Single(x => x.AtLeast == 2);
            editor.Goal.Period = GoalPeriodChoice.LastDays;
            editor.Goal.RollingDays = 30;
            editor.Goal.TargetValue = 20m;
            await HeadSaysAsync(o, "0 di 20 giorni con almeno 2 fatte · ultimi 30 giorni");
            ScreenshotProbeTests.Capture(o.Window, $"group-goal-window-{variant.ToLowerInvariant()}");
            Named<TextBox>(view, "TargetDaysBox").Text.Should().Be("20");
            Named<TextBlock>(view, "TargetDaysUnit").Text.Should().Be("giorni");
        }
        finally { o.Window.Close(); }
    }
}
