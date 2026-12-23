using System.Collections.Immutable;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Time;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen.Detail;

namespace Recordum.Presentation.ViewModels.HabitScreen.Figures;

/// <summary>I numeri della testa di un gruppo: giorni completi di fila, % a 30 giorni, l'obiettivo del gruppo e la figlia
/// più saltata. Un giorno è completo quando ogni figlia prevista quel giorno è fatta; un giorno senza figlie previste non
/// conta. Con un obiettivo di ogni giorno il giorno buono è quello dell'obiettivo (<see cref="GroupGoalRule"/>), e i giorni di
/// fila e la percentuale contano quello. I giorni previsti e fatti li dà <see cref="IGroupHistoryQueryService"/> (già nel
/// confine di ciascuna figlia).</summary>
public sealed partial class GroupFiguresViewModel(IGroupHistoryQueryService history, IClock clock) : ObservableObject
{
    private const int Window = 30;
    private int _generation;

    [ObservableProperty] private ImmutableArray<HabitFigure> _items = [];

    /// <summary>L'inizio del gruppo (Ruling 4) dell'ultimo caricamento: il più vecchio fra la creazione del gruppo e
    /// l'inizio delle figlie con giorni previsti. La schermata lo usa per "Tutto".</summary>
    public DateOnly? StartDay { get; private set; }

    public async Task LoadAsync(HabitNode group, DayBoundary day, GoalProgressCardViewModel goal, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(goal);
        var generation = ++_generation;
        var today = day.Today(clock);
        var created = day.DayOf(group.CreatedAt);
        if (created > today) created = today;

        var children = await history.GetAsync(group.Id, created, today, ct).ConfigureAwait(true);
        if (children.Count == 0)   // niente da contare: uno «0%» giudicherebbe un gruppo appena nato
        {
            if (generation != _generation) return;
            (StartDay, Items) = (created, []);
            return;
        }
        var active = goal.Active;
        var rule = active is null ? null : GroupGoalRule.Of(active, children);
        // Una figlia nata prima del gruppo (spostata dentro): i suoi giorni vecchi non erano nella finestra, si rilegge, anche se
        // nella finestra non era prevista. Una libera porta indietro l'inizio solo se conta per l'obiettivo; un'astinenza solo cominciata.
        var begin = children.Where(c => c.IsFree ? rule?.Counted.Contains(c) == true : c.Type != HabitType.Resistance || c.Scheduled.Count > 0)
            .Select(c => c.StartsOn).DefaultIfEmpty(created).Min();
        if (begin < created)
        {
            created = begin;
            children = await history.GetAsync(group.Id, created, today, ct).ConfigureAwait(true);
            if (active is not null) rule = GroupGoalRule.Of(active, children);
        }

        var isDaily = active is { PeriodType: GoalPeriodType.Rolling, RollingDays: null or <= 1 };
        var goodDay = isDaily && rule is { Counted.Count: > 0 } ? rule : GroupGoalRule.Whole(children);
        var runs = new List<(DateOnly Day, bool Complete)>();   // solo i giorni in cui c'era qualcosa da fare
        for (var d = created; d <= today; d = d.AddDays(1))
            if (goodDay.On(d) is { Counts: true } kept) runs.Add((d, kept.Met));

        var run = 0;
        for (var i = runs.Count - 1; i >= 0; i--)
        {
            if (runs[i].Complete) run++;
            else if (runs[i].Day != today) break;   // la giornata è aperta: oggi incompleto non interrompe
        }

        var start = Max(today.AddDays(-(Window - 1)), created);
        var inWindow = runs.Where(r => r.Day >= start && (r.Complete || r.Day != today)).ToList();   // e nemmeno abbassa la percentuale
        var pct = inWindow.Count == 0 ? null
            : (int?)Math.Round(100.0 * inWindow.Count(r => r.Complete) / inWindow.Count, MidpointRounding.AwayFromZero);

        var figures = new List<HabitFigure>
        {
            new(Int(run), goodDay == rule ? StreakLabels.OnGoal(run) : run == 1 ? Strings.Group_Figures_CompleteRun_One : Strings.Group_Figures_CompleteRun),
            new(HabitFigure.Percent(pct), Strings.Figures_Pct30),
        };
        if (active is not null && rule is not null) figures.Add(GoalFigure(goal, active, rule, isDaily, created, today));

        // Oggi escluso: la giornata è aperta, non è ancora "saltata".
        var skipped = children
            .Select(c => (Child: c, Misses: c.Scheduled.Count(d => d >= start && d < today && !c.Done.Contains(d))))
            .Where(x => x.Misses > 0).OrderByDescending(x => x.Misses).FirstOrDefault();
        if (skipped.Child is { } worst) figures.Add(new(worst.Name, Strings.Group_Figures_MostSkipped));

        if (generation != _generation) return;
        StartDay = created;
        Items = [.. figures];
    }

    // Un gruppo non si registra: il suo obiettivo guarda oggi, o conta i giorni del periodo che valgono.
    private static HabitFigure GoalFigure(GoalProgressCardViewModel goal, Goal active, GroupGoalRule rule, bool isDaily, DateOnly created, DateOnly today)
    {
        if (rule.IsChosen && rule.Counted.Count == 0) return new("—", Strings.Group_Figures_GoalNoHabits);
        if (isDaily)
        {
            var now = rule.On(today);
            return !now.Counts ? new(Int(0), Strings.Group_Figures_NothingToday)
                : new(Of(Int(now.Done), Int(now.Needed)), goal.Name.Length > 0 ? $"{goal.Name} · {Strings.Figures_Today}" : Strings.Group_Figures_GoalToday);
        }
        var (from, to) = GoalWindow.Of(active, created, today);
        var reached = 0;
        for (var d = Max(from, created); d <= to; d = d.AddDays(1))
            if (rule.On(d).Met) reached++;
        var what = goal.Name.Length > 0 ? goal.Name : WhatCounts(rule);
        return new(Of(Int(reached), Dec(goal.Target)), $"{what} · {char.ToLower(goal.PeriodLabel[0], CultureInfo.CurrentCulture)}{goal.PeriodLabel[1..]}");
    }

    /// <summary>I giorni che contano, a parole: «giorni con almeno 2 fatte».</summary>
    private static string WhatCounts(GroupGoalRule rule) => rule switch
    {
        { Required: { } n } when n < rule.Counted.Count => n == 1 ? Strings.Group_Figures_DaysWithOne : Format(Strings.Group_Figures_DaysWithSome, Int(n)),
        { IsChosen: false } => Strings.Editor_Goal_CompleteDay_Many,
        { Counted: [var only] } => Format(Strings.Group_Figures_DaysWith, only.Name),
        _ => Format(Strings.Group_Figures_DaysWithChosen, Int(rule.Counted.Count)),
    };

    private static string Of(string a, string b) => Format(Strings.Home_Group_Progress, a, b);

#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for low-frequency UI strings
    private static string Format(string format, params object[] args) => string.Format(CultureInfo.CurrentCulture, format, args);
#pragma warning restore CA1863

    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
    private static string Int(int n) => n.ToString("N0", CultureInfo.CurrentCulture);
    private static string Dec(decimal d) => Math.Round(d, 1, MidpointRounding.AwayFromZero).ToString("#,0.#", CultureInfo.CurrentCulture);
}
