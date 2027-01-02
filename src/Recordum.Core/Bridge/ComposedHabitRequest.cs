using Recordum.Core.Content;
using Recordum.Core.Models;

namespace Recordum.Core.Bridge;

/// <summary>Una composizione pronta da creare: l'abitudine, le sue regole, di che cosa è fatta (con gli id già assegnati) e, se ci sono, l'obiettivo, le unità e
/// le scale inventate nel creatore e la riga di Home. <see cref="IComposedHabitService"/> la scrive tutta insieme.</summary>
/// <param name="Content">Un blocco che c'è già si usa com'è adesso.</param>
public sealed record ComposedHabitRequest(
    HabitNode Node,
    HabitConfig? Config,
    HabitContent Content,
    Goal? Goal = null,
    IReadOnlyList<UnitOfMeasure>? NewUnits = null,
    IReadOnlyList<ScaleTemplate>? NewScales = null,
    HabitUiPrefs? UiPrefs = null);
