using System.Globalization;
using System.Text.Json;

namespace Recordum.Data.Sync;

/// <summary>Un vincolo del database su più campi della stessa riga.</summary>
/// <param name="Constraint">Il suo nome nello schema.</param>
/// <param name="Decides">I campi che possono avere l'ultima parola; a parità di ora, il primo.</param>
/// <param name="Broken">Data la riga, i campi che non stanno insieme; nessuno = va bene.</param>
internal sealed record RowRule(string Entity, string Constraint, string[] Decides, Func<Func<string, string?>, IEnumerable<string>> Broken);

/// <summary>L'unione è campo per campo, e due righe buone ne possono dare una che il database rifiuta: uno fa di un tempo un testo, l'altro gli cambia unità. L'ultima
/// parola sul campo che decide porta con sé anche gli altri: il loro valore, e quell'ora (formato §6, regola 2).</summary>
internal static class RowRules
{
    private static readonly string[] GoalTarget = ["element_id", "block_id"];
    private static readonly string[] LineTarget = ["habit_node_id", "element_id", "block_id"];
    private static readonly string[] Recorded = ["value_decimal", "value_seconds"];
    private static readonly string[] Pause = ["pause_from", "pause_to"];

    public static IReadOnlyList<RowRule> All { get; } =
    [
        new("element", "ck_element_kind_fields", ["kind"], row => new[]
        {
            (Field: "scale_template_id", Holds: (row("kind") == "Rating") == row("scale_template_id") is not null),
            (Field: "look", Holds: row("kind") == "Rating" || row("look") is null),
            (Field: "unit_of_measure_id", Holds: row("kind") is "Time" or "Quantity" || row("unit_of_measure_id") is null),
            (Field: "is_counted", Holds: row("kind") == "Quantity" || row("is_counted") == "false"),
            (Field: "step", Holds: row("kind") == "Quantity" || row("step") is null),
            (Field: "has_decimals", Holds: row("kind") == "Quantity" || row("has_decimals") == "false"),
        }.Where(f => !f.Holds).Select(f => f.Field)),
        new("block", "ck_block_repeat", ["repeat_kind"], row => (row("repeat_kind") == "Usual") == row("repeat_count") is null ? ["repeat_count"] : []),
        new("goal", "ck_goal_target", GoalTarget, row => GoalTarget.All(f => row(f) is not null) ? GoalTarget : []),
        new("goal", "ck_goal_period_consistency", ["period_type"], row => (row("period_type") switch
        {
            "Fixed" => new[] { "period_start", "period_end" },
            "Rolling" => ["rolling_days"],
            _ => [],
        }).Where(f => row(f) is null)),
        new("chart_series", "ck_chart_series_target", GoalTarget, row => GoalTarget.All(f => row(f) is not null) ? GoalTarget : []),
        new("chart_series", "ck_chart_series_everywhere", LineTarget, row => LineTarget.All(f => row(f) is null) ? LineTarget : []),
        new("completion_value", "ck_completion_value_one", Recorded, row => Recorded.Count(f => row(f) is not null) != 1 ? Recorded : []),
        new("streak_pause", "ck_streak_pause_to_gte_from", Pause, row => string.CompareOrdinal(row("pause_to"), row("pause_from")) < 0 ? Pause : []),
    ];

    private static readonly ILookup<string, RowRule> ByEntity = All.ToLookup(r => r.Entity, StringComparer.Ordinal);

    /// <param name="local">La riga di qui, buona.</param>
    /// <param name="remote">Quella del pari, buona anche lei.</param>
    /// <param name="changes">Che cosa cambia di quella di qui; qui si corregge.</param>
    /// <param name="ms">L'ora di ogni campo dopo l'unione; qui si corregge.</param>
    public static void Settle(
        string entity, IReadOnlyDictionary<string, JsonElement> local, IReadOnlyDictionary<string, JsonElement> remote,
        Dictionary<string, JsonElement> changes, Dictionary<string, long> ms)
    {
        JsonElement Now(string field) => changes.TryGetValue(field, out var changed) ? changed : local[field];
        foreach (var rule in ByEntity[entity])
        {
            var broken = rule.Broken(field => Text(Now(field))).ToList();
            if (broken.Count == 0) continue;
            // Decide un campo su cui le due righe non sono d'accordo: è lui che dice da quale viene.
            var decides = rule.Decides.Where(f => remote.TryGetValue(f, out var theirs) && !JsonElement.DeepEquals(local[f], theirs)).MaxBy(f => ms[f]);
            if (decides is null) continue;
            var from = JsonElement.DeepEquals(Now(decides), local[decides]) ? local : remote;
            foreach (var field in broken.Where(f => f != decides && from.ContainsKey(f)))
            {
                ms[field] = ms[decides];
                if (JsonElement.DeepEquals(from[field], local[field])) changes.Remove(field);
                else changes[field] = from[field];
            }
        }
    }

    private static string? Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => value.ToString().ToString(CultureInfo.InvariantCulture),
    };
}
