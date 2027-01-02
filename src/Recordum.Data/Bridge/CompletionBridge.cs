using Recordum.Core.Abstractions;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Data.Services;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

/// <summary>Le registrazioni di un'abitudine nei due versi: le schermate di oggi vedono una durata, dei valori numerati per serie e niente di quello che non è
/// un campo; nel database ogni cosa è il valore di un elemento.</summary>
internal sealed class CompletionBridge
{
    private readonly Guid _habitNodeId;
    private readonly Dictionary<Guid, Element> _elements;
    private readonly HashSet<Guid> _times;
    private readonly HashSet<Guid> _sets;
    private readonly HashSet<Guid> _texts;

    public CompletionBridge(OldViews views, Guid habitNodeId)
    {
        _habitNodeId = habitNodeId;
        Content = views.Rows;
        View = views.Of(habitNodeId);
        _elements = Content.Loose(habitNodeId).Concat(Content.Blocks(habitNodeId).SelectMany(l => l.Block.Elements)).ToDictionary(e => e.Id);
        _times = views.SessionTimes(habitNodeId);
        _sets = views.SetBlocks(habitNodeId);
        _texts = views.TextFields(habitNodeId);
    }

    public ContentRows Content { get; }

    public OldView View { get; }

    /// <summary>I testi che una registrazione di oggi si porta dietro: la sua nota e quelli dei campi. Le pagine no: si leggono dal diario.</summary>
    public IQueryable<Note> Carried(IQueryable<Note> notes) => notes.Where(n => n.ElementId == null || _texts.Contains(n.ElementId.Value));

    /// <param name="row">Coi suoi valori, i suoi giri e i suoi testi.</param>
    public Old.Completion ToOld(Completion row)
    {
        var old = row.CopyTo(new Old.Completion());
        old.Notes = row.Texts.Find(n => n.ElementId is null)?.BodyMd;
        if (TimesOf(row) is { Count: > 0 } times)
        {
            old.DurationSeconds = times.Sum(v => v.ValueSeconds ?? 0);
            (old.StartedAt, old.StartedAtMs) = Instant(times.Min(v => v.StartedAtMs));
            (old.EndedAt, old.EndedAtMs) = Instant(times.Max(v => v.EndedAtMs));
        }

        var series = InOrder(row).Where(r => _sets.Contains(r.BlockId)).Index().ToDictionary(r => r.Item.Id, r => r.Index);
        old.Values.AddRange(row.Values
            // Il tempo della sessione è la durata; «+1», che non ha un nome, è la registrazione stessa.
            .Where(v => !_times.Contains(v.ElementId) && _elements.GetValueOrDefault(v.ElementId)?.Name is not null)
            .Select(v => ToOld(v, _elements[v.ElementId], SeriesOf(v.CompletionRoundId)))
            .Concat(row.Texts.Where(n => n.ElementId is { } id && _texts.Contains(id)).Select(n => ToOld(n, SeriesOf(n.CompletionRoundId))))
            .OrderBy(v => v.SeriesIndex).ThenBy(v => _elements[v.MetricDefinitionId].SortOrder).ThenBy(v => v.MetricDefinitionId));
        return old;

        int SeriesOf(Guid? round) => round is { } id ? series.GetValueOrDefault(id) : 0;
    }

    private static Old.CompletionValue ToOld(Note text, int series) => new()
    {
        Id = text.Id, CompletionId = text.CompletionId!.Value, MetricDefinitionId = text.ElementId!.Value, SeriesIndex = series, ValueText = text.BodyMd, UpdatedAtMs = text.UpdatedAtMs,
    };

    private static Old.CompletionValue ToOld(CompletionValue row, Element element, int series)
    {
        var whole = element is { Kind: ElementKind.Quantity, HasDecimals: false } && row.ValueDecimal is { } number && number == decimal.Truncate(number) && Math.Abs(number) <= long.MaxValue;
        return new Old.CompletionValue
        {
            Id = row.Id,
            CompletionId = row.CompletionId,
            MetricDefinitionId = row.ElementId,
            SeriesIndex = series,
            ValueInteger = whole ? (long)row.ValueDecimal!.Value : null,
            ValueDecimal = whole ? null : row.ValueDecimal,
            ValueSeconds = row.ValueSeconds,
            UpdatedAtMs = row.UpdatedAtMs,
        };
    }

    /// <summary>I tempi che oggi fanno la durata, nell'ordine in cui si sono fatti.</summary>
    public IReadOnlyList<CompletionValue> TimesOf(Completion row)
    {
        var rounds = InOrder(row).Index().ToDictionary(r => r.Item.Id, r => r.Index);
        return [.. row.Values.Where(v => _times.Contains(v.ElementId))
            .OrderBy(v => v.CompletionRoundId is { } round ? rounds.GetValueOrDefault(round) : -1)
            .ThenBy(v => _elements[v.ElementId].SortOrder).ThenBy(v => v.ElementId)];
    }

    /// <summary>I valori di una serie, ognuno dove sta il suo elemento.</summary>
    public (List<RecordingValue> Loose, List<RecordingRound> Rounds) ToNew(IEnumerable<Old.CompletionValue> values)
    {
        var placed = values.Select(v => (Value: new RecordingValue(v.MetricDefinitionId, v.ValueDecimal ?? v.ValueInteger, v.ValueSeconds) { Text = v.ValueText },
            Block: (_elements.GetValueOrDefault(v.MetricDefinitionId) ?? throw new ArgumentException($"Il campo {v.MetricDefinitionId} non è dell'abitudine {_habitNodeId}.", nameof(values))).BlockId)).ToList();
        return ([.. placed.Where(v => v.Block is null).Select(v => v.Value)],
            [.. placed.Where(v => v.Block is not null).GroupBy(v => v.Block!.Value).Select(b => new RecordingRound(null, b.Key, [.. b.Select(v => v.Value)]))]);
    }

    /// <summary>Dove va la durata di una sessione: il suo tempo, o un intervallo. Se le sessioni sono state tolte, dove andava prima. Null se non ne ha mai avute.</summary>
    public Element? TimePlace(int interval)
    {
        if (View.SessionElementId is { } session) return _elements[session];
        if (View is { Mode: TimerMode.Session, Segments.Count: > 0 }) return _elements[View.Segments[interval % View.Segments.Count].Id];
        return Content.Loose(_habitNodeId).Where(e => _times.Contains(e.Id)).OrderByDescending(e => e.RemovedAt).FirstOrDefault();
    }

    /// <summary>Dove va la pagina di un diario. Se l'abitudine non è più un diario, dove andava prima. Null se non lo è mai stata.</summary>
    public Element? PagePlace() => Content.Loose(_habitNodeId).Where(e => e.Kind == ElementKind.Text && !_texts.Contains(e.Id))
        .OrderBy(e => e.RemovedAt is not null).ThenByDescending(e => e.RemovedAt).ThenBy(e => e.SortOrder).FirstOrDefault();

    /// <summary>Quello in cui si stava scrivendo è stato tolto nel frattempo: ciò che è scritto si tiene, la pagina dell'abitudine non cambia.</summary>
    public Element AddAside(RecordumDbContext db, IClock clock, ElementKind kind)
    {
        var element = new Element { Id = Guid.NewGuid(), HabitNodeId = _habitNodeId, Kind = kind, RemovedAt = clock.UtcNow.UtcDateTime };
        db.Elements.Add(element);
        return element;
    }

    private static IEnumerable<CompletionRound> InOrder(Completion row) => row.Rounds.OrderBy(r => r.RoundIndex).ThenBy(r => r.Id);

    private static (DateTime?, long?) Instant(long? ms) => ms is { } at ? (DateTimeOffset.FromUnixTimeMilliseconds(at).UtcDateTime, at) : (null, null);
}
