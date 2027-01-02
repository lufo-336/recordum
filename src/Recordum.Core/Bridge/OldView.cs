using Recordum.Core.Enums;
using Recordum.Core.Models;

namespace Recordum.Core.Bridge;

/// <summary>Un'abitudine fatta di elementi, come la vedono le schermate di oggi. Serve finché ci sono quelle: se ne va col ponte, al passo 5.</summary>
/// <param name="Mode">Null se non c'è il cronometro.</param>
/// <param name="Metrics">Gli elementi sciolti che le schermate di oggi sanno mostrare. L'id è quello dell'elemento.</param>
/// <param name="Segments">I tempi del blocco dei giri, se il cronometro è a intervalli.</param>
/// <param name="SessionElementId">Il tempo della sessione, che oggi non è un campo.</param>
/// <param name="CountedElementId">La quantità che «+1» fa crescere, quando è sola e non ha né nome né unità.</param>
public sealed record OldView(
    HabitType Type,
    bool HasTimer,
    TimerMode? Mode,
    bool Repeatable,
    IReadOnlyList<MetricDefinition> Metrics,
    IReadOnlyList<SegmentDefinition> Segments,
    Guid? SessionElementId,
    Guid? CountedElementId);
