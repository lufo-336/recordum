using Recordum.Core.Models;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Templates;

/// <summary>Le voci di un elenco di unità che non sono unità, e che non si salvano mai: la prima toglie quella scelta (un campo
/// a cui arriva il suo id vuoto torna senza unità), l'ultima ne inventa una.</summary>
public static class UnitChoices
{
    public static readonly Guid NewId = new("6e657775-6e69-7400-0000-000000000001");

    public static UnitOfMeasure None() => new() { Id = Guid.Empty, Code = string.Empty, Name = Strings.Unit_None };

    public static UnitOfMeasure New() => new() { Id = NewId, Code = string.Empty, Name = Strings.HabitBuilder_NewUnit };
}
