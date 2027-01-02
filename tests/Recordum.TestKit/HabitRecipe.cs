using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data;

namespace Recordum.TestKit;

/// <summary>Un campo da compilare di un'abitudine di prova.</summary>
public sealed record Field
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required string Name { get; init; }

    internal ElementKind Kind { get; init; }

    internal bool HasDecimals { get; init; }

    internal Guid? UnitId { get; init; }

    internal Guid? ScaleId { get; init; }

    public static Field Number(string name, Guid? unitId = null, bool decimals = false) =>
        new() { Name = name, Kind = ElementKind.Quantity, HasDecimals = decimals, UnitId = unitId };

    /// <summary>Senza unità si scrive in minuti: un tempo senza unità è quello della sessione.</summary>
    public static Field Duration(string name, Guid? unitId = null) => new() { Name = name, Kind = ElementKind.Time, UnitId = unitId ?? OldComposition.MinutesId };

    public static Field Rating(string name, Guid scaleId) => new() { Name = name, Kind = ElementKind.Rating, ScaleId = scaleId };

    public static Field Text(string name) => new() { Name = name, Kind = ElementKind.Text };

    internal Element ToElement(int order, Guid? habitId = null, Guid? blockId = null) => new()
    {
        Id = Id, HabitNodeId = habitId, BlockId = blockId, Name = Name, Kind = Kind, UnitOfMeasureId = UnitId, ScaleTemplateId = ScaleId, HasDecimals = HasDecimals, SortOrder = order,
    };
}

/// <summary>Quello che una prova deve sapere di un'abitudine messa nel database: il suo id, quelli dei campi sciolti e quelli dei blocchi, nell'ordine in cui
/// sono scritti. Un elemento di un blocco ha l'id del suo <see cref="Field"/>.</summary>
public sealed record SeededHabit(Guid Id, IReadOnlyList<Guid> Fields, IReadOnlyList<Guid> Blocks);

/// <summary>L'unico posto in cui una prova costruisce un'abitudine. Le ricette dicono <b>che cosa si segna</b>, mai il tipo: quando cambiano le
/// tabelle cambia solo l'interno di questa classe.</summary>
public sealed class HabitRecipe
{
    private readonly HabitNode _node;
    private readonly IReadOnlyList<Field> _fields;
    private readonly List<(Block Block, int Order, IReadOnlyList<Field> Fields)> _blocks = [];
    private bool _isTimed;
    private HabitConfig? _config;

    private HabitRecipe(string name, HabitType? type, IReadOnlyList<Field>? fields = null)
    {
        _node = new HabitNode { Id = Guid.NewGuid(), NodeType = type is null ? NodeType.Group : NodeType.Habit, HabitType = type, Name = name };
        _fields = fields ?? [];
    }

    /// <summary>Si segna che è stata fatta.</summary>
    public static HabitRecipe Done(string name = "Fatto") => new(name, HabitType.Action);

    /// <summary>Si conta: +1, senza campi.</summary>
    public static HabitRecipe Tally(string name = "Conta") => new(name, HabitType.Counter);

    /// <summary>Si cronometra una sessione; gli eventuali campi si compilano alla fine.</summary>
    public static HabitRecipe Sessions(string name = "Sessione", params Field[] fields) =>
        new HabitRecipe(name, HabitType.Counter, fields) { _isTimed = true }.Configure(_ => { });

    /// <summary>Si cronometra una sequenza di intervalli, per esempio lavoro e riposo.</summary>
    public static HabitRecipe Intervals(string name, params string[] times) => new HabitRecipe(name, HabitType.Counter).WithIntervals(times);

    /// <summary>Si compilano uno o più campi, una volta al giorno.</summary>
    public static HabitRecipe Measures(string name, params Field[] fields) => new(name, HabitType.Counter, fields);

    /// <summary>Si compilano gli stessi campi più volte di fila: le serie di un allenamento.</summary>
    public static HabitRecipe Sets(string name, params Field[] fields) => new HabitRecipe(name, HabitType.Counter, fields).Configure(c => c.Repeatable = true);

    /// <summary>Si dà un voto.</summary>
    public static HabitRecipe Rated(string name, params Field[] ratings) => new(name, HabitType.State, ratings);

    /// <summary>Si scrive un testo.</summary>
    public static HabitRecipe Written(string name = "Diario") => new(name, HabitType.Journal);

    /// <summary>Si guarda da quanto va avanti.</summary>
    public static HabitRecipe Abstaining(string name = "Astinenza") => new(name, HabitType.Resistance);

    /// <summary>Contiene altre abitudini.</summary>
    public static HabitRecipe Group(string name = "Gruppo") => new(name, null);

    /// <summary>Un blocco che si ripete quante volte si vuole, dopo i campi: le serie di un allenamento come le fa il creatore nuovo.</summary>
    public HabitRecipe WithBlock(string name, params Field[] fields) => WithBlock(name, _fields.Count + _blocks.Count(b => b.Order >= 0), fields);

    /// <summary>Gli intervalli del cronometro, prima dei campi.</summary>
    public HabitRecipe WithIntervals(params string[] times) =>
        WithBlock("Giro", -1, [.. times.Select(t => new Field { Name = t, Kind = ElementKind.Time })]).Configure(_ => { });

    private HabitRecipe WithBlock(string name, int order, IReadOnlyList<Field> fields)
    {
        _blocks.Add((new Block { Id = Guid.NewGuid(), Name = name, RepeatKind = BlockRepeat.Free }, order, fields));
        return this;
    }

    public HabitRecipe WithId(Guid id) => With(n => n.Id = id);

    public HabitRecipe Under(Guid? groupId) => With(n => n.ParentId = groupId);

    /// <summary>Colore, ordine, archivio, cestino e le altre cose che valgono per ogni abitudine.</summary>
    public HabitRecipe With(Action<HabitNode> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        change(_node);
        return this;
    }

    /// <summary>Le regole: programma, giorni di fila. Senza, la riga di configurazione non si scrive, tranne dove la ricetta ne ha bisogno.</summary>
    public HabitRecipe Configure(Action<HabitConfig> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        change(_config ??= new HabitConfig { Id = Guid.NewGuid() });
        return this;
    }

    /// <summary>L'elemento che non è un campo: l'orologio, il testo, il tempo della sessione, «+1».</summary>
    private Element? Unnamed() => _node.HabitType switch
    {
        HabitType.Resistance => Unnamed(ElementKind.Elapsed),
        HabitType.Journal => Unnamed(ElementKind.Text),
        HabitType.Counter when _isTimed => Unnamed(ElementKind.Time, order: -1),
        HabitType.Counter when _fields.Count + _blocks.Count == 0 => Unnamed(ElementKind.Quantity, counted: true),
        _ => null,
    };

    private Element Unnamed(ElementKind kind, int order = 0, bool counted = false) =>
        new() { Id = Guid.NewGuid(), HabitNodeId = _node.Id, Kind = kind, SortOrder = order, IsCounted = counted, Step = counted ? 1 : null };

    /// <summary>Aggiunge tutto al contesto. Non salva: lo fa la prova.</summary>
    public SeededHabit AddTo(RecordumDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.HabitNodes.Add(_node);
        if (_config is not null)
        {
            _config.HabitNodeId = _node.Id;
            db.HabitConfigs.Add(_config);
        }

        if (Unnamed() is { } element) db.Elements.Add(element);
        for (var i = 0; i < _fields.Count; i++) db.AddField(_node.Id, _fields[i], i);
        foreach (var (block, order, fields) in _blocks)
        {
            db.HabitBlocks.Add(new HabitBlock { HabitNodeId = _node.Id, BlockId = block.Id, Block = block, SortOrder = order });
            db.Elements.AddRange(fields.Select((field, i) => field.ToElement(i, blockId: block.Id)));
        }
        return new SeededHabit(_node.Id, [.. _fields.Select(f => f.Id)], [.. _blocks.Select(b => b.Block.Id)]);
    }
}
