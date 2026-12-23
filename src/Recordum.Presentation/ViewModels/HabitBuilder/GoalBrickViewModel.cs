using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.ViewModels.Goals;

namespace Recordum.Presentation.ViewModels.HabitBuilder;

/// <summary>Mattone Obiettivo (Onda 2.5 T4): goal opzionale del draft, offerto solo quando la
/// composizione deriva Counter (metrica numerica o tap counter — il goal di Water intake e' il
/// precedente). Vista sul draft, non chiama servizi (spec §1: host-agnostico); <see cref="Build"/>
/// produce il <see cref="Goal"/> solo con un target valido, altrimenti null (mai un goal a meta').</summary>
public sealed partial class GoalBrickViewModel : ObservableObject
{
    /// <summary>I periodi che il creatore offre: le due date restano a Configura.</summary>
    public static IReadOnlyList<GoalPeriodChoice> Periods { get; } = [GoalPeriodChoice.EachDay, GoalPeriodChoice.LastDays, GoalPeriodChoice.AllTime];

    [ObservableProperty] private bool _hasGoal;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TargetUnit))] private decimal? _target;

    /// <summary>Nome proprio dell'obiettivo; vuoto = quello dell'abitudine (CR9).</summary>
    [ObservableProperty] private string? _name;

    /// <summary>In quanto tempo. È una scelta sua, non dedotta dai giorni: scrivendo «14» si passa da «1», che da solo vorrebbe
    /// dire «ogni giorno».</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AsksDays))] private GoalPeriodChoice _period = GoalPeriodChoice.EachDay;

    /// <summary>I giorni di «Negli ultimi giorni»: richiesti e positivi solo lì.</summary>
    [ObservableProperty] private int? _days = GoalPeriods.DefaultWindow;

    /// <summary>Che cosa conta: il primo campo che si somma, o le volte. Lo dice l'host in <c>Recompute()</c>.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TargetUnit))] private GoalMeasure _measure = GoalMeasure.Times;

    /// <summary>Impostato dall'host in <c>Recompute()</c>: true quando <c>DerivedType == Counter</c>.
    /// Non e' un input utente — quando l'host lo spegne, forziamo <see cref="HasGoal"/> a false cosi'
    /// il draft non porta mai un goal orfano se la composizione smette di supportarlo.</summary>
    [ObservableProperty] private bool _isAvailable;

    public event EventHandler? Changed;

    public bool AsksDays => Period == GoalPeriodChoice.LastDays;

    /// <summary>Accanto al traguardo: l'unità, o il nome del campo che non ne ha («20 Pagine»).</summary>
    public string TargetUnit => Measure.Many is null ? Measure.Name : Measure.UnitFor(Target);

    partial void OnHasGoalChanged(bool value) => Raise();
    partial void OnTargetChanged(decimal? value) => Raise();
    partial void OnNameChanged(string? value) => Raise();
    partial void OnPeriodChanged(GoalPeriodChoice value) => Raise();
    partial void OnDaysChanged(int? value) => Raise();

    /// <summary>False when the goal is on but cannot be written: no positive target, "over the last days" without the days, or
    /// two dates (there is nowhere to write them here) — all would violate <c>ck_goal_period_consistency</c> or mean nothing.</summary>
    public bool IsComplete => !HasGoal || Target is > 0 && Period switch
    {
        GoalPeriodChoice.LastDays => Days is > 0,
        GoalPeriodChoice.Dates => false,
        _ => true,
    };

    partial void OnIsAvailableChanged(bool value)
    {
        if (!value) HasGoal = false; // il setter sopra rilancia Changed se il valore cambia davvero
    }

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>L'obiettivo di un modello. Le due date, che qui non si possono scrivere, si caricano come «da sempre» tenendo
    /// traguardo e nome: Configura le rimette.</summary>
    public void Load(decimal target, string? name, GoalPeriodType period, int? rollingDays)
    {
        HasGoal = true;
        (Target, Name) = (target, name);
        var choice = GoalPeriods.Read(period, rollingDays);
        Period = choice == GoalPeriodChoice.Dates ? GoalPeriodChoice.AllTime : choice;
        Days = AsksDays ? rollingDays : GoalPeriods.DefaultWindow;
    }

    /// <summary>Torna null se il mattone e' spento o il target manca/non e' positivo — mai un Goal a
    /// meta' composto nella request. <paramref name="habitName"/> e' sempre il nome dell'abitudine
    /// (CR9: mai un literal hardcoded).</summary>
    public Goal? Build(Guid nodeId, string habitName)
    {
        if (!HasGoal || Target is null or <= 0) return null;
        var (type, rolling) = GoalPeriods.Write(Period, Days);
        return new Goal
        {
            Id = Guid.NewGuid(),
            HabitNodeId = nodeId,
            Name = string.IsNullOrWhiteSpace(Name) ? habitName : Name.Trim(),
            MetricDefinitionId = Measure.MetricId,
            TargetValue = Target.Value,
            // Un periodo senza i campi che lo reggono viola ck_goal_period_consistency e fa fallire l'insert: per questo
            // IsComplete li pretende.
            PeriodType = type,
            RollingDays = rolling,
        };
    }
}
