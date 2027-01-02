using Recordum.Core.Models;
using Recordum.Data.Services;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

/// <summary>Fra un elemento e il campo che ne vedono le schermate di oggi.</summary>
internal static class OldFields
{
    /// <param name="type">Il nome di un <see cref="MetricType"/>, come sta scritto in un modello; se non si capisce è un numero intero.</param>
    public static Element NewElement(Guid habitNodeId, string name, string? type, Guid? unitId, Guid? scaleId, int sortOrder) => OldComposition.ToElement(new Old.MetricDefinition
    {
        Id = Guid.NewGuid(), Name = name, Type = Enum.TryParse<MetricType>(type, ignoreCase: true, out var found) ? found : MetricType.Integer,
        UnitOfMeasureId = unitId, ScaleTemplateId = scaleId, SortOrder = sortOrder,
    }).ToRow(habitNodeId);

    /// <param name="habitNodeId">L'abitudine che lo mostra: un elemento di un blocco non ne ha una sua.</param>
    public static Old.MetricDefinition ToField(Element element, UnitOfMeasure? unit, Guid? habitNodeId = null)
    {
        var field = OldComposition.ToField(habitNodeId ?? element.HabitNodeId ?? Guid.Empty, element.ToSpec(unit));
        field.UnitOfMeasure = unit;
        field.UpdatedAtMs = element.UpdatedAtMs;
        return field;
    }
}
