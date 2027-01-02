using Recordum.Core.Services;

namespace Recordum.Core.Content;

/// <summary>Un elemento, sciolto o dentro un blocco.</summary>
/// <param name="SortOrder">Fra i vicini: gli elementi del suo blocco, o gli elementi sciolti e i blocchi dell'abitudine.</param>
public sealed record ElementSpec(Guid Id, ElementKind Kind, int SortOrder)
{
    public string? Name { get; init; }
    public Guid? UnitId { get; init; }

    /// <summary>Se i valori in quell'unità si sommano o si leggono. Null = non ha unità, e si sommano.</summary>
    public MeasureNature? UnitNature { get; init; }

    public Guid? ScaleId { get; init; }
    public ElementLook? Look { get; init; }

    /// <summary>La quantità si conta («+N») invece di scriverla.</summary>
    public bool IsCounted { get; init; }

    public decimal? Step { get; init; }
    public bool HasDecimals { get; init; }

    /// <summary>L'elemento da cui è stato staccato: dentro l'abitudine si leggono come una misura sola.</summary>
    public Guid? OriginId { get; init; }
}

public sealed record BlockSpec(Guid Id, string Name, BlockRepeat Repeat, int? RepeatCount, int SortOrder, IReadOnlyList<ElementSpec> Elements);

/// <summary>Di che cosa è fatta un'abitudine. Vuota = «Fatto».</summary>
public sealed record HabitContent(IReadOnlyList<ElementSpec> Loose, IReadOnlyList<BlockSpec> Blocks)
{
    public static HabitContent Empty { get; } = new([], []);

    /// <summary>Tutti gli elementi come si vedono nella pagina: elementi sciolti e blocchi hanno un ordine solo.</summary>
    public IEnumerable<ElementSpec> InOrder() => Loose
        .Select(element => (element.SortOrder, Elements: (IEnumerable<ElementSpec>)[element]))
        .Concat(Blocks.Select(block => (block.SortOrder, Elements: (IEnumerable<ElementSpec>)block.Elements.OrderBy(e => e.SortOrder))))
        .OrderBy(place => place.SortOrder)
        .SelectMany(place => place.Elements);

    /// <summary>Ciò che un obiettivo conta c'è ancora? «Quante volte» (nessuno dei due) c'è sempre.</summary>
    public bool Has(Guid? elementId, Guid? blockId) => (elementId is null || InOrder().Any(e => e.Id == elementId)) && (blockId is null || Blocks.Any(b => b.Id == blockId));
}
