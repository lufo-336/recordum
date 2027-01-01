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
}

/// <summary>Quello che una prova deve sapere di un'abitudine messa nel database: il suo id e quelli dei campi, nell'ordine in cui sono scritti.</summary>
public sealed record SeededHabit(Guid Id, IReadOnlyList<Guid> Fields);

/// <summary>L'unico posto in cui una prova costruisce un'abitudine. Le ricette dicono <b>che cosa si segna</b>, mai il tipo: quando cambiano le
/// tabelle cambia solo l'interno di questa classe.</summary>
public sealed class HabitRecipe
{
    private readonly HabitNode _node;
    private readonly IReadOnlyList<Field> _fields;
    private readonly IReadOnlyList<string> _intervals;
    private HabitConfig? _config;

    private HabitRecipe(string name, HabitType? type, IReadOnlyList<Field>? fields = null, IReadOnlyList<string>? intervals = null)
    {
        _node = new HabitNode { Id = Guid.NewGuid(), NodeType = type is null ? NodeType.Group : NodeType.Habit, HabitType = type, Name = name };
        (_fields, _intervals) = (fields ?? [], intervals ?? []);
    }

    /// <summary>Si segna che è stata fatta.</summary>
    public static HabitRecipe Done(string name = "Fatto") => new(name, HabitType.Action);

    /// <summary>Si conta: +1, senza campi.</summary>
    public static HabitRecipe Tally(string name = "Conta") => new(name, HabitType.Counter);

    /// <summary>Si cronometra una sessione; gli eventuali campi si compilano alla fine.</summary>
    public static HabitRecipe Sessions(string name = "Sessione", params Field[] fields) =>
        new HabitRecipe(name, HabitType.Counter, fields).Configure(c => (c.HasIntegratedTimer, c.TimerMode) = (true, TimerMode.Stopwatch));

    /// <summary>Si cronometra una sequenza di intervalli, per esempio lavoro e riposo.</summary>
    public static HabitRecipe Intervals(string name, params string[] times) =>
        new HabitRecipe(name, HabitType.Counter, intervals: times)
            .Configure(c => (c.HasIntegratedTimer, c.TimerMode, c.SessionBaseTimer) = (true, TimerMode.Session, true));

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
        HabitType.Counter when _intervals.Count > 0 => null,
        HabitType.Counter when _config is { HasIntegratedTimer: true, TimerMode: not null } => Unnamed(ElementKind.Time, order: -1),
        HabitType.Counter when _fields.Count == 0 => Unnamed(ElementKind.Quantity, counted: true),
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
        db.SegmentDefinitions.AddRange(_intervals.Select((name, i) => new SegmentDefinition { Id = Guid.NewGuid(), HabitNodeId = _node.Id, Name = name, SortOrder = i }));
        return new SeededHabit(_node.Id, [.. _fields.Select(f => f.Id)]);
    }
}
