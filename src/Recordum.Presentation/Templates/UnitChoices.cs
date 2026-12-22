using Recordum.Core.Models;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Templates;

/// <summary>La prima voce di un elenco di unità: toglie quella scelta. Non è un'unità e non si salva mai — un campo a cui
/// arriva il suo id vuoto torna senza unità.</summary>
public static class UnitChoices
{
    public static UnitOfMeasure None() => new() { Id = Guid.Empty, Code = string.Empty, Name = Strings.Unit_None };
}
