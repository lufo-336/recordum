using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;

namespace Recordum.Core.Bridge;

/// <summary>Il ponte fra le abitudini di oggi (tipo, campi, cronometro) e il contenuto nuovo: due funzioni pure, una per verso. Tutto ciò che il creatore di oggi
/// sa comporre fa il giro e torna uguale; quello che si perde sta nel §7 del piano.</summary>
public static class OldComposition
{
    /// <summary>L'unità ufficiale «minuti». Il tempo di una sessione si riconosce perché non ha unità: un campo Tempo che non ce l'ha prende questa.</summary>
    public static readonly Guid MinutesId = Guid.Parse("00000001-0000-0000-0000-000000000010");

    /// <param name="fields">Con la loro unità caricata: serve a sapere se i valori si sommano.</param>
    /// <param name="roundName">Come si chiama il blocco degli intervalli.</param>
    public static HabitContent ToContent(
        HabitType type,
        HabitConfig? config,
        IReadOnlyList<MetricDefinition> fields,
        IReadOnlyList<SegmentDefinition> segments,
        string roundName,
        Func<Guid> newId)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(newId);
        switch (type)
        {
            case HabitType.Action: return HabitContent.Empty;
            case HabitType.Resistance: return new([new ElementSpec(newId(), ElementKind.Elapsed, 0)], []);
            case HabitType.Journal: return new([new ElementSpec(newId(), ElementKind.Text, 0)], []);
        }

        var elements = fields.Select(ToElement).ToList();
        if (type == HabitType.State) return new(elements, []);

        var beforeTheFields = elements.Count == 0 ? 0 : elements.Min(e => e.SortOrder) - 1;
        if (config is { HasIntegratedTimer: true, TimerMode: { } mode })
        {
            if (mode == TimerMode.Session && segments.Count > 0)
                return new(elements, [new BlockSpec(newId(), roundName, BlockRepeat.Free, null, beforeTheFields,
                    [.. segments.Select(s => new ElementSpec(s.Id, ElementKind.Time, s.SortOrder) { Name = s.Name })])]);
            return new([new ElementSpec(newId(), ElementKind.Time, beforeTheFields), .. elements], []);
        }

        return elements.Count > 0
            ? new(elements, [])
            : new([new ElementSpec(newId(), ElementKind.Quantity, 0) { IsCounted = true, Step = 1 }], []);
    }

    /// <summary>Un campo di oggi come elemento. Una scala fa un Voto; un tempo senza unità prende «minuti».</summary>
    public static ElementSpec ToElement(MetricDefinition field)
    {
        ArgumentNullException.ThrowIfNull(field);
        var element = new ElementSpec(field.Id, KindOf(field), field.SortOrder) { Name = field.Name };
        return element.Kind switch
        {
            ElementKind.Rating => element with { ScaleId = field.ScaleTemplateId },
            ElementKind.Text => element,
            ElementKind.Time => WithUnit(element, field) with { UnitId = field.UnitOfMeasureId ?? MinutesId },
            _ => WithUnit(element, field) with { HasDecimals = field.Type == MetricType.Decimal },
        };
    }

    private static ElementSpec WithUnit(ElementSpec element, MetricDefinition field) => element with
    {
        UnitId = field.UnitOfMeasureId,
        UnitNature = field.UnitOfMeasure is { } unit ? MeasureRules.Of(field.Type, hasScale: false, unit) : null,
    };

    private static ElementKind KindOf(MetricDefinition field) => field switch
    {
        { ScaleTemplateId: not null } => ElementKind.Rating,
        { Type: MetricType.Seconds } => ElementKind.Time,
        { Type: MetricType.Text } => ElementKind.Text,
        _ => ElementKind.Quantity,
    };

    /// <summary>Un contenuto che oggi non si può comporre si vede come un contatore, coi campi che le schermate di oggi sanno mostrare.</summary>
    public static OldView ToOld(Guid habitNodeId, HabitContent content, bool repeatable) => ToOld(habitNodeId, TypeOf(content), content, repeatable);

    /// <param name="type">Quello scritto nel database, finché c'è (Task 14).</param>
    public static OldView ToOld(Guid habitNodeId, HabitType type, HabitContent content, bool repeatable)
    {
        ArgumentNullException.ThrowIfNull(content);
        var plain = new OldView(type, HasTimer: false, Mode: null, repeatable, [], [], null, null);
        if (type is not (HabitType.Counter or HabitType.State)) return plain;

        var seen = plain with
        {
            Metrics = [.. FieldsOf(type, content).Select(e => ToField(habitNodeId, e))],
            Repeatable = repeatable || SetsOf(content) is { Repeat: not BlockRepeat.Once },
        };
        if (SessionOf(type, content) is { } session) return seen with { HasTimer = true, Mode = TimerMode.Stopwatch, SessionElementId = session.Id };
        if (RoundsOf(content) is { } rounds) return seen with { HasTimer = true, Mode = TimerMode.Session, Segments = ToSegments(habitNodeId, rounds) };
        return seen.Metrics.Count == 0 && content.Loose is [{ } counted] && IsTally(counted) ? seen with { CountedElementId = counted.Id } : seen;
    }

    /// <summary>Gli elementi che le schermate di oggi mostrano come campi, nell'ordine della pagina: quelli sciolti e quelli del blocco delle serie. Non lo sono
    /// il tempo della sessione e la quantità di «+1».</summary>
    public static IReadOnlyList<ElementSpec> FieldsOf(HabitType type, HabitContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (type is not (HabitType.Counter or HabitType.State)) return [];
        if (content is { Blocks.Count: 0, Loose: [{ } only] } && IsTally(only)) return [];
        var session = SessionOf(type, content);
        var shown = content.Loose.Concat(SetsOf(content)?.Elements ?? []).Where(e => e != session && e.Kind != ElementKind.Elapsed).Select(e => e.Id).ToHashSet();
        return [.. content.InOrder().Where(e => shown.Contains(e.Id))];
    }

    /// <summary>«+1»: si conta e basta. Con un nome o un'unità è un campo, perché di un tocco le schermate di oggi contano le volte: «Acqua» a un quarto di litro
    /// per tocco direbbe 4 su un obiettivo di 2 litri dopo averne bevuto uno.</summary>
    public static bool IsTally(ElementSpec element) => element is { IsCounted: true, Name: null, UnitId: null };

    private static ElementSpec? SessionOf(HabitType type, HabitContent content) => type != HabitType.Counter ? null
        : content.Loose.OrderBy(e => e.SortOrder).FirstOrDefault(e => e is { Kind: ElementKind.Time, UnitId: null });

    /// <summary>Gli intervalli del cronometro: il primo blocco che ha solo tempi.</summary>
    private static BlockSpec? RoundsOf(HabitContent content) => content.Blocks.OrderBy(b => b.SortOrder).FirstOrDefault(IsRounds);

    /// <summary>Le serie: il primo blocco con altro che tempi. Un secondo, nelle schermate di oggi, non si vede.</summary>
    private static BlockSpec? SetsOf(HabitContent content) => content.Blocks.OrderBy(b => b.SortOrder).FirstOrDefault(b => b.Elements.Count > 0 && !IsRounds(b));

    public static bool IsRounds(BlockSpec block)
    {
        ArgumentNullException.ThrowIfNull(block);
        return block.Elements.Count > 0 && block.Elements.All(e => e.Kind == ElementKind.Time);
    }

    /// <summary>Il tipo che le schermate di oggi darebbero a questo contenuto.</summary>
    public static HabitType TypeOf(HabitContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Loose.Any(e => e.Kind == ElementKind.Elapsed)) return HabitType.Resistance;
        if (content.Blocks.Count > 0) return HabitType.Counter;
        if (content.Loose.Count == 0) return HabitType.Action;
        if (content.Loose.All(e => e.Kind == ElementKind.Text)) return HabitType.Journal;
        return content.Loose.All(e => e.Kind == ElementKind.Rating) ? HabitType.State : HabitType.Counter;
    }

    /// <summary>Un elemento come campo di oggi. L'id è lo stesso.</summary>
    public static MetricDefinition ToField(Guid habitNodeId, ElementSpec element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return new MetricDefinition
        {
            Id = element.Id,
            HabitNodeId = habitNodeId,
            Name = element.Name ?? string.Empty,
            Type = element.Kind switch
            {
                ElementKind.Time => MetricType.Seconds,
                ElementKind.Text => MetricType.Text,
                ElementKind.Rating => MetricType.Decimal,
                _ => element.HasDecimals ? MetricType.Decimal : MetricType.Integer,
            },
            UnitOfMeasureId = element.UnitId,
            ScaleTemplateId = element.ScaleId,
            SortOrder = element.SortOrder,
        };
    }

    private static List<SegmentDefinition> ToSegments(Guid habitNodeId, BlockSpec rounds) =>
    [
        .. rounds.Elements.OrderBy(e => e.SortOrder)
            .Select(e => new SegmentDefinition { Id = e.Id, HabitNodeId = habitNodeId, Name = e.Name ?? string.Empty, SortOrder = e.SortOrder }),
    ];
}
