using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

/// <summary>Tiene il contenuto in pari con quello che dicono il tipo, il cronometro e i campi di oggi (piano, D1). Si apre <b>prima</b> di cambiare qualcosa,
/// così sa che cosa non era un campo; <see cref="SettleAsync"/> si chiama prima di salvare.</summary>
internal sealed class ContentSettler
{
    private readonly RecordumDbContext _db;
    private readonly IClock _clock;
    private readonly Guid _habitNodeId;

    /// <summary>Gli elementi che le schermate di oggi non mostrano come campi: il tempo della sessione, «+1», il testo, l'orologio.</summary>
    private readonly HashSet<Guid> _unseen;

    /// <summary>I blocchi che avevano qualcosa dentro: se restano vuoti escono dall'abitudine.</summary>
    private readonly List<HabitBlock> _filled;

    /// <summary>Il blocco degli intervalli, anche messo da parte.</summary>
    private HabitBlock? _rounds;

    private ContentSettler(RecordumDbContext db, IClock clock, Guid habitNodeId)
    {
        (_db, _clock, _habitNodeId) = (db, clock, habitNodeId);
        var blocks = db.HabitBlocks.Local.Where(l => l.HabitNodeId == habitNodeId).ToList();
        var types = Node?.HabitType is { } type ? new Dictionary<Guid, HabitType> { [habitNodeId] = type } : [];
        View = new OldViews(new ContentRows(Own, blocks), types).Of(habitNodeId);
        var fields = View.Metrics.Select(m => m.Id).ToHashSet();
        _unseen = [.. Active.Select(e => e.Id).Where(id => !fields.Contains(id))];
        _filled = [.. blocks.Where(l => l.RemovedAt is null && l.ToSpec().Elements.Count > 0)];
        _rounds = OldViews.RoundsOf(blocks);
        Timer = (View.HasTimer, View.Mode);
    }

    /// <summary>L'abitudine com'era all'apertura, nelle parole di oggi.</summary>
    public OldView View { get; }

    /// <summary>Il cronometro che l'abitudine deve avere; parte da quello che ha.</summary>
    public (bool On, TimerMode? Mode) Timer { get; set; }

    public static async Task<ContentSettler> OpenAsync(RecordumDbContext db, IClock clock, Guid habitNodeId, CancellationToken ct)
    {
        await db.HabitNodes.IgnoreQueryFilters().Where(n => n.Id == habitNodeId).LoadAsync(ct);
        await db.Elements.Where(e => e.HabitNodeId == habitNodeId).LoadAsync(ct);
        await db.HabitBlocks.Include(l => l.Block).ThenInclude(b => b.Elements).Where(l => l.HabitNodeId == habitNodeId).LoadAsync(ct);
        return new ContentSettler(db, clock, habitNodeId);
    }

    /// <summary>Toglie un campo o un intervallo e rimette in pari le abitudini in cui stava, che restituisce.</summary>
    public static async Task<IReadOnlyList<Guid>> RemoveAsync(RecordumDbContext db, IClock clock, Element element, CancellationToken ct)
    {
        var habits = await db.HabitsOf(db.Elements.Where(e => e.Id == element.Id)).ToListAsync(ct);
        var contents = new List<ContentSettler>();
        foreach (var habit in habits) contents.Add(await OpenAsync(db, clock, habit, ct));
        await ElementRemoval.RemoveAsync(db, clock, element, ct);
        foreach (var content in contents) await content.SettleAsync(ct);
        return habits;
    }

    /// <summary>Il posto di un campo nuovo. Le schermate di oggi lo numerano contando quelli che vedono: se ne manca uno in mezzo il numero è già preso, e fra
    /// due uguali deciderebbe il caso.</summary>
    public int PlaceFor(Old.MetricDefinition field) => Free(field.SortOrder,
        Active.Where(e => !_unseen.Contains(e.Id)).Select(e => e.SortOrder).Concat(_filled.Where(l => l != _rounds).Select(l => l.SortOrder)));

    private static int Free(int wanted, IEnumerable<int> taken)
    {
        List<int> places = [.. taken];
        return places.Contains(wanted) ? places.Max() + 1 : wanted;
    }

    /// <summary>Un intervallo nuovo. Il blocco nasce col primo; da quel momento il cronometro va a intervalli.</summary>
    public Element AddInterval(Old.SegmentDefinition interval)
    {
        if (_rounds is null)
        {
            var block = new Block { Id = Guid.NewGuid(), Name = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "it" ? "Giro" : "Round", RepeatKind = BlockRepeat.Free };
            _rounds = new HabitBlock { HabitNodeId = _habitNodeId, BlockId = block.Id, Block = block };
            _db.HabitBlocks.Add(_rounds);
        }
        Timer = (true, TimerMode.Session);
        var element = new Element { Id = interval.Id, BlockId = _rounds.BlockId, Name = interval.Name, Kind = ElementKind.Time, SortOrder = Free(interval.SortOrder, Within(_rounds).Select(e => e.SortOrder)) };
        _db.Elements.Add(element);
        return element;
    }

    public async Task SettleAsync(CancellationToken ct)
    {
        if (Node is not { NodeType: NodeType.Habit, HabitType: { } type }) return;
        var active = Active.ToList();
        var fields = active.Where(e => !_unseen.Contains(e.Id)).ToList();
        var wanted = OldComposition.ToContent(type, new Old.HabitConfig { HasIntegratedTimer = Timer.On, TimerMode = Timer.Mode },
            [.. fields.Select(e => OldFields.ToField(e, null))], [.. Within(_rounds).Select(e => new Old.SegmentDefinition { Id = e.Id, SortOrder = e.SortOrder })], string.Empty, Guid.NewGuid);

        if (_rounds is not null && wanted.Blocks is [{ } rounds]) (_rounds.RemovedAt, _rounds.SortOrder) = (null, rounds.SortOrder);
        else if (_rounds is { RemovedAt: null }) await ElementRemoval.RemoveAsync(_db, _clock, _rounds, ct);
        foreach (var emptied in _filled.Where(l => l != _rounds && !Within(l).Any())) await ElementRemoval.RemoveAsync(_db, _clock, emptied, ct);

        // «+1» c'è solo quando non c'è altro: un blocco di serie basta a un contatore.
        var hasSets = _filled.Exists(l => l != _rounds && Within(l).Any());
        var kept = wanted.Loose.Select(e => e.Id).ToHashSet();
        foreach (var spec in wanted.Loose.Where(w => fields.TrueForAll(f => f.Id != w.Id) && !(hasSets && w.IsCounted))) kept.Add(Find(spec, active).Id);
        foreach (var element in active.Where(e => !kept.Contains(e.Id))) await ElementRemoval.RemoveAsync(_db, _clock, element, ct);
    }

    /// <summary>L'elemento che c'è già, o quello tolto per ultimo, che torna coi suoi valori; se no uno nuovo.</summary>
    private Element Find(ElementSpec spec, List<Element> active)
    {
        if (active.Find(e => _unseen.Contains(e.Id) && IsLike(e, spec)) is { } here)
        {
            here.SortOrder = spec.SortOrder;   // il tempo della sessione viene prima dei campi, anche di quello appena aggiunto
            return here;
        }
        if (Own.Where(e => e.RemovedAt is not null && IsLike(e, spec)).MaxBy(e => e.RemovedAt) is { } gone)
        {
            (gone.RemovedAt, gone.SortOrder) = (null, spec.SortOrder);
            return gone;
        }
        var born = spec.ToRow(_habitNodeId);
        _db.Elements.Add(born);
        return born;
    }

    private static bool IsLike(Element element, ElementSpec spec) =>
        element.Kind == spec.Kind && element.Kind switch
        {
            ElementKind.Time => element.UnitOfMeasureId is null,
            ElementKind.Quantity => OldComposition.IsTally(element.ToSpec()),   // «Acqua» tolta non torna al posto di «+1»
            _ => true,
        };

    private HabitNode? Node => _db.HabitNodes.Local.FirstOrDefault(n => n.Id == _habitNodeId);

    private IEnumerable<Element> Own => _db.Elements.Local.Where(e => e.HabitNodeId == _habitNodeId);

    private IEnumerable<Element> Active => Own.Where(e => e.RemovedAt is null);

    /// <summary>Quello che c'è adesso in un blocco. Dal contesto, non dalla sua lista: lì un elemento appena cancellato c'è ancora.</summary>
    private IEnumerable<Element> Within(HabitBlock? block) => block is null ? [] : _db.Elements.Local.Where(e => e.BlockId == block.BlockId && e.RemovedAt is null);
}
