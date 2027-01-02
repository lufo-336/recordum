using Recordum.Core.Models;
using Recordum.Data.Services;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

/// <summary>Fra un elemento e il campo che ne vedono le schermate di oggi.</summary>
internal static class OldFields
{
    /// <param name="habitNodeId">L'abitudine che lo mostra: un elemento di un blocco non ne ha una sua.</param>
    public static Old.MetricDefinition ToField(Element element, UnitOfMeasure? unit, Guid? habitNodeId = null)
    {
        var field = OldComposition.ToField(habitNodeId ?? element.HabitNodeId ?? Guid.Empty, element.ToSpec(unit));
        field.UnitOfMeasure = unit;
        field.UpdatedAtMs = element.UpdatedAtMs;
        return field;
    }
}
