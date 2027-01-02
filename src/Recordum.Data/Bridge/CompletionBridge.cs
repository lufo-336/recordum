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

    public CompletionBridge(OldViews views, Guid habitNodeId)
    {
        _habitNodeId = habitNodeId;
        Content = views.Rows;
        View = views.Of(habitNodeId);
        _elements = Content.Loose(habitNodeId).Concat(Content.Blocks(habitNodeId).SelectMany(l => l.Block.Elements)).ToDictionary(e => e.Id);
        _times = views.SessionTimes(habitNodeId);
        _sets = views.SetBlocks(habitNodeId);
    }

    public ContentRows Content { get; }

    public OldView View { get; }

    /// <param name="row">Coi suoi valori e i suoi giri.</param>
    public Old.Completion ToOld(Completion row)
    {
        var old = row.CopyTo(new Old.Completion());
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
            .Select(v => (Value: v, Element: _elements[v.ElementId], Series: v.CompletionRoundId is { } round ? series.GetValueOrDefault(round) : 0))
            .OrderBy(v => v.Series).ThenBy(v => v.Element.SortOrder).ThenBy(v => v.Value.ElementId)
            .Select(v => ToOld(v.Value, v.Element, v.Series)));
        return old;
    }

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
            ValueText = row.ValueText,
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

    private static IEnumerable<CompletionRound> InOrder(Completion row) => row.Rounds.OrderBy(r => r.RoundIndex).ThenBy(r => r.Id);

    private static (DateTime?, long?) Instant(long? ms) => ms is { } at ? (DateTimeOffset.FromUnixTimeMilliseconds(at).UtcDateTime, at) : (null, null);
}
