using Recordum.Core.Content;

namespace Recordum.Core.Models;

/// <summary>Una cosa da segnare di un'abitudine. Che cosa può dire ogni <see cref="Kind"/> lo decide <see cref="ContentRules"/>, e lo ripete il database.</summary>
public sealed class Element
{
    public Guid Id { get; set; }
    /// <summary>Di chi è: di un'abitudine, o di un blocco. Sempre uno solo dei due.</summary>
    public Guid? HabitNodeId { get; set; }

    public Guid? BlockId { get; set; }

    /// <summary>Null per ciò che non ha un nome suo: il tempo di una sessione, la quantità di «+1», «Da quanto va avanti».</summary>
    public string? Name { get; set; }

    public ElementKind Kind { get; set; }
    public Guid? UnitOfMeasureId { get; set; }
    public Guid? ScaleTemplateId { get; set; }
    public ElementLook? Look { get; set; }
    public bool IsCounted { get; set; }
    public decimal? Step { get; set; }
    public bool HasDecimals { get; set; }
    public int SortOrder { get; set; }

    /// <summary>L'elemento da cui è stato staccato: dentro l'abitudine si leggono come una misura sola.</summary>
    public Guid? OriginElementId { get; set; }

    /// <summary>Quando è stato tolto. Non si vede più nella pagina; i suoi valori restano in cronologia ed export.</summary>
    public DateTime? RemovedAt { get; set; }

    public long UpdatedAtMs { get; set; }

    public HabitNode? HabitNode { get; set; }
    public Block? Block { get; set; }
    public UnitOfMeasure? UnitOfMeasure { get; set; }
    public ScaleTemplate? ScaleTemplate { get; set; }
}
