using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Charts;

namespace Recordum.Presentation.ViewModels.HabitScreen.Detail;

/// <summary>L'abitudine di cui il Dettaglio parla: letta una volta, la usano tutti i pannelli.</summary>
/// <param name="Start">Da quando conta: il giorno di creazione, o la prima registrazione se è di prima.</param>
public sealed record DetailSubject(
    HabitNode Node, HabitConfig? Config, DayBoundary Day, DateOnly Start, DateOnly Today, IReadOnlyList<ChartMeasure> Measures, Goal? Goal);
