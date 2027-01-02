using Microsoft.EntityFrameworkCore;
using Recordum.Core.Content;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

/// <summary>Le abitudini come le vedono le schermate di oggi (campi, cronometro, intervalli), ricavate dal loro contenuto.</summary>
internal sealed class OldViews(ContentRows rows, IReadOnlyDictionary<Guid, HabitType> types)
{
    /// <param name="ids">Null = tutte le abitudini.</param>
    public static async Task<OldViews> LoadAsync(RecordumDbContext db, IReadOnlyCollection<Guid>? ids, CancellationToken ct)
    {
        var nodes = db.HabitNodes.AsNoTracking().IgnoreQueryFilters().Where(n => n.HabitType != null);
        if (ids is not null) nodes = nodes.Where(n => ids.Contains(n.Id));
        return new OldViews(await ContentRows.LoadAsync(db, ids, ct), await nodes.ToDictionaryAsync(n => n.Id, n => n.HabitType!.Value, ct));
    }

    public ContentRows Rows => rows;

    public IEnumerable<Guid> Habits => rows.Habits.Where(types.ContainsKey);

    /// <summary>A cronometro spento, o semplice, la modalità e gli intervalli sono quelli messi da parte: chi li riaccende li ritrova.</summary>
    public OldView Of(Guid habitNodeId)
    {
        var view = OldComposition.ToOld(habitNodeId, types.GetValueOrDefault(habitNodeId), rows.Now(habitNodeId), repeatable: false);
        if (view.Mode == TimerMode.Session || RoundsOf(rows.Blocks(habitNodeId)) is not { } aside) return view;
        return view with { Mode = view.Mode ?? TimerMode.Session, Segments = [.. aside.ToSpec().Elements.Select(e => new Old.SegmentDefinition { Id = e.Id, HabitNodeId = habitNodeId, Name = e.Name ?? string.Empty, SortOrder = e.SortOrder })] };
    }

    /// <summary>I campi in ordine, con la loro unità.</summary>
    /// <param name="includeRemoved">In coda anche quelli che non si vedono più: servono a leggere le registrazioni di prima.</param>
    public IReadOnlyList<Old.MetricDefinition> Fields(Guid habitNodeId, bool includeRemoved = false)
    {
        var inSets = rows.Blocks(habitNodeId).Where(l => !IsIntervals(l)).SelectMany(l => l.Block.Elements);
        var byId = rows.Loose(habitNodeId).Concat(inSets).ToDictionary(e => e.Id);
        var shown = Of(habitNodeId).Metrics.Select(m => byId[m.Id]).ToList();
        // Il tempo di una sessione, la quantità di «+1» e l'orologio non sono mai stati campi: non hanno un nome.
        if (includeRemoved) shown.AddRange(byId.Values.Except(shown).Where(e => e.Name is not null).OrderBy(e => e.SortOrder).ThenBy(e => e.Id));
        return shown.ConvertAll(e => OldFields.ToField(e, e.UnitOfMeasure, habitNodeId));
    }

    /// <summary>Gli elementi il cui tempo, per le schermate di oggi, è la durata della registrazione: quello senza unità e gli intervalli. Anche se tolti.</summary>
    public HashSet<Guid> SessionTimes(Guid habitNodeId) =>
    [
        .. rows.Loose(habitNodeId).Where(e => e is { Kind: ElementKind.Time, UnitOfMeasureId: null }).Select(e => e.Id),
        .. rows.Blocks(habitNodeId).Where(IsIntervals).SelectMany(l => l.Block.Elements).Select(e => e.Id),
    ];

    /// <summary>I testi che per le schermate di oggi sono il valore di un campo, anche se tolti. Gli altri sono pagine di diario, e si leggono come note.</summary>
    public HashSet<Guid> TextFields(Guid habitNodeId) => types.GetValueOrDefault(habitNodeId) == HabitType.Journal ? [] :
    [
        .. rows.Loose(habitNodeId).Concat(rows.Blocks(habitNodeId).SelectMany(l => l.Block.Elements)).Where(e => e is { Kind: ElementKind.Text, Name: not null }).Select(e => e.Id),
    ];

    /// <summary>I blocchi i cui giri si contano, ognuno una volta. Gli intervalli di una sessione no: la volta è la sessione.</summary>
    public HashSet<Guid> SetBlocks(Guid habitNodeId) => [.. rows.Blocks(habitNodeId).Where(l => !IsIntervals(l)).Select(l => l.BlockId)];

    private static bool IsIntervals(HabitBlock link) => link.Block.Elements.Count > 0 && link.Block.Elements.TrueForAll(e => e.Kind == ElementKind.Time);

    /// <summary>Il blocco degli intervalli del cronometro: quello in uso, o l'ultimo messo da parte.</summary>
    public static HabitBlock? RoundsOf(IEnumerable<HabitBlock> blocks) => blocks.Where(l => OldComposition.IsRounds(l.ToSpec()))
        .OrderBy(l => l.RemovedAt is not null).ThenByDescending(l => l.RemovedAt).ThenBy(l => l.SortOrder).FirstOrDefault();
}
