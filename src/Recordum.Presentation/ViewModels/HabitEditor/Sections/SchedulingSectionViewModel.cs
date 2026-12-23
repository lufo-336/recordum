using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.ViewModels.HabitScreen;

namespace Recordum.Presentation.ViewModels.HabitEditor.Sections;

public sealed partial class SchedulingSectionViewModel(IHabitConfigService configs) : SectionViewModelBase
{
    public override string Title => Strings.Editor_Section_Scheduling;

    public override string Summary => ScheduleText.Describe(new HabitConfig
    {
        ScheduleType = ScheduleType, ScheduleDaysJson = ScheduleDaysJson, ScheduleMonthlyDaysJson = ScheduleMonthlyDaysJson,
        ScheduleWeeklyTarget = ScheduleWeeklyTarget, ScheduleEveryXDays = ScheduleEveryXDays,
    }, CultureInfo.CurrentCulture);

    private readonly IHabitConfigService _configs = configs;
    private bool _loading;
    internal Guid NodeId { get; private set; }

    public IReadOnlyList<ScheduleType> AvailableScheduleTypes { get; } = ScheduleChoices.All;
    public bool IsFree => ScheduleType == ScheduleType.Free;
    public string? HelpText => IsFree ? Strings.Schedule_Free_Help : null;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(IsFree), nameof(HelpText))] private ScheduleType _scheduleType = ScheduleType.Daily;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private string? _scheduleDaysJson;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private int? _scheduleWeeklyTarget;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary))] private int? _scheduleEveryXDays;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Summary), nameof(MonthDaysHelp))] private string? _scheduleMonthlyDaysJson;

    /// <summary>
    /// Seven day toggles (Mon..Sun) bound by the view when ScheduleType == SpecificDays.
    /// Each toggle's IsSelected change re-serialises ScheduleDaysJson and persists.
    /// </summary>
    public IReadOnlyList<DayToggleViewModel> DayOptions { get; } =
        ScheduleChoices.WeekDays.Select(d => new DayToggleViewModel(d.Key, d.Label)).ToList();

    /// <summary>I giorni del mese, da spuntare con «Giorni del mese»: senza, l'abitudine non sarebbe mai prevista.</summary>
    public IReadOnlyList<DayToggleViewModel> MonthDayOptions { get; } =
        ScheduleChoices.MonthDays.Select(d => new DayToggleViewModel(d, d)).ToList();

    public string? MonthDaysHelp => ScheduleChoices.MonthDaysHelp(ScheduleChoices.ReadMonthDays(ScheduleMonthlyDaysJson));

    public Task LoadAsync(HabitNode node, HabitConfig? cfg)
    {
        _loading = true;
        try
        {
            NodeId = node.Id;
            ScheduleType = ScheduleChoices.Read(cfg?.ScheduleType ?? ScheduleType.Daily);
            ScheduleDaysJson = cfg?.ScheduleDaysJson;
            ScheduleWeeklyTarget = cfg?.ScheduleWeeklyTarget;
            ScheduleEveryXDays = cfg?.ScheduleEveryXDays;
            ScheduleMonthlyDaysJson = cfg?.ScheduleMonthlyDaysJson;

            Tick(DayOptions, ParseDays(cfg?.ScheduleDaysJson), OnDayIsSelectedChanged);
            Tick(MonthDayOptions, ScheduleChoices.ReadMonthDays(cfg?.ScheduleMonthlyDaysJson).Select(d => ScheduleChoices.MonthDays[d - 1]).ToHashSet(), OnMonthDayIsSelectedChanged);
        }
        finally { _loading = false; }
        return Task.CompletedTask;
    }

    // Abstinence ignores scheduling — the streak is "time since last lapse" (spec 2026-06-14).
    public override bool IsApplicable(NodeType node, HabitType? habit)
        => node == NodeType.Habit && habit != HabitType.Resistance;

    private static void Tick(IReadOnlyList<DayToggleViewModel> days, HashSet<string> chosen, EventHandler changed)
    {
        foreach (var day in days)
        {
            day.IsSelectedChanged -= changed;
            day.IsSelected = chosen.Contains(day.DayKey);
            day.IsSelectedChanged += changed;
        }
    }

    partial void OnScheduleTypeChanged(ScheduleType value) => Save();
    partial void OnScheduleWeeklyTargetChanged(int? value) => Save();
    partial void OnScheduleEveryXDaysChanged(int? value) => Save();

    private void OnDayIsSelectedChanged(object? sender, EventArgs e)
    {
        string[] chosen = [.. DayOptions.Where(d => d.IsSelected).Select(d => d.DayKey)];
        ScheduleDaysJson = chosen.Length > 0 ? JsonSerializer.Serialize(chosen) : null;
        Save();
    }

    private void OnMonthDayIsSelectedChanged(object? sender, EventArgs e)
    {
        ScheduleMonthlyDaysJson = ScheduleChoices.WriteMonthDays(MonthDayOptions.Where(d => d.IsSelected).Select(d => int.Parse(d.DayKey, CultureInfo.InvariantCulture)));
        Save();
    }

    // Il programma si salva solo con quello che gli serve per voler dire qualcosa: senza, si dice che cosa manca e resta quello
    // di prima; quando arriva, vanno insieme, così il database e la schermata non divergono.
    private void Save()
    {
        if (_loading || NodeId == Guid.Empty) return;
        if (Missing() is { } missing)
        {
            ErrorMessage = missing;
            Status = EditorStatus.Error;
            return;
        }
        var (type, days, weekly, everyX, monthly) = (ScheduleType, ScheduleDaysJson, ScheduleWeeklyTarget, ScheduleEveryXDays, ScheduleMonthlyDaysJson);
        _ = ApplyAsync(() => _configs.UpsertAsync(NodeId, c =>
        {
            c.ScheduleType = type;
            switch (type)
            {
                case ScheduleType.SpecificDays: c.ScheduleDaysJson = days; break;
                case ScheduleType.WeeklyX: c.ScheduleWeeklyTarget = weekly; break;
                case ScheduleType.EveryXDays: c.ScheduleEveryXDays = everyX; break;
                case ScheduleType.Monthly: c.ScheduleMonthlyDaysJson = monthly; break;
            }
        }).AsTask());
    }

    private string? Missing() => ScheduleType switch
    {
        ScheduleType.WeeklyX when ScheduleWeeklyTarget is null or <= 0 => Strings.Editor_Error_WeeklyTargetPositive,
        ScheduleType.EveryXDays when ScheduleEveryXDays is null or <= 0 => Strings.Editor_Error_EveryXDaysPositive,
        ScheduleType.SpecificDays when ScheduleDaysJson is null => Strings.Editor_Error_ScheduleDays,
        ScheduleType.Monthly when ScheduleMonthlyDaysJson is null => Strings.Editor_Error_ScheduleDays,
        _ => null,
    };

    private static HashSet<string> ParseDays(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var arr = JsonSerializer.Deserialize<string[]>(json);
            return arr is null ? [] : new HashSet<string>(arr, StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException) { return []; }
    }
}
