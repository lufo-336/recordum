using System.Data.Common;
using System.Globalization;

namespace Recordum.Data.Sync;

/// <summary>Dopo un'unione, ciò di cui è fatta un'abitudine torna come lo terrebbero i servizi da soli (formato §6, regola 7). L'ora di ogni riparazione si calcola
/// dalle righe, non dall'orologio: chi ha le stesse righe fa la stessa riparazione, e non c'è niente da rimandarsi.</summary>
internal sealed class ContentRepair(DbConnection conn, DbTransaction? tx, CancellationToken ct)
{
    private static readonly SyncEntity Element = SyncCatalog.Get("element");
    private static readonly SyncEntity Block = SyncCatalog.Get("block");
    private static readonly SyncEntity HabitBlock = SyncCatalog.Get("habit_block");

    private sealed record Part(string Habit, SyncEntity Entity, string Id, bool IsElapsed, long Ms);

    /// <param name="Element">Quello di cui parla, se non parla di un blocco.</param>
    private sealed record Pointer(SyncEntity Entity, string Id, long Ms, string Habit, string? Element, string? Block, long GoneMs);

    public async Task<int> RunAsync() =>
        await KeepElapsedAloneAsync().ConfigureAwait(false) + await PutUsedBlocksBackAsync().ConfigureAwait(false) + await FollowDetachedAsync().ConfigureAwait(false);

    /// <summary>«Da quanto va avanti» sta da solo: se due dispositivi hanno aggiunto uno lui e l'altro dell'altro, resta chi c'era prima. L'ora in cui una cosa è entrata
    /// nell'abitudine è quella del suo <c>removed_at</c>: cambiarle nome non la sposta.</summary>
    private async Task<int> KeepElapsedAloneAsync()
    {
        const string habits = "(SELECT habit_node_id FROM elements WHERE kind = 'Elapsed' AND habit_node_id IS NOT NULL)";
        var parts = await ReadAsync(
            "SELECT e.habit_node_id, 'element', e.id, e.kind = 'Elapsed', e.updated_at_ms, COALESCE(f.ms, e.updated_at_ms) AS since FROM elements AS e " +
            "LEFT JOIN sync_field_ms AS f ON f.entity = 'element' AND f.entity_id = e.id AND f.field = 'removed_at' " +
            $"WHERE e.removed_at IS NULL AND e.habit_node_id IN {habits} UNION ALL " +
            "SELECT l.habit_node_id, 'habit_block', l.habit_node_id || '|' || l.block_id, 0, l.updated_at_ms, COALESCE(f.ms, l.updated_at_ms) FROM habit_blocks AS l " +
            "LEFT JOIN sync_field_ms AS f ON f.entity = 'habit_block' AND f.entity_id = l.habit_node_id || '|' || l.block_id AND f.field = 'removed_at' " +
            $"WHERE l.removed_at IS NULL AND l.habit_node_id IN {habits} ORDER BY since, 3",
            r => new Part(r.GetString(0), SyncCatalog.Get(r.GetString(1)), r.GetString(2), r.GetBoolean(3), r.GetInt64(4))).ConfigureAwait(false);

        var repaired = 0;
        foreach (var habit in parts.GroupBy(p => p.Habit).Where(h => h.Count() > 1))
        {
            var at = habit.Max(p => p.Ms) + 1;
            foreach (var part in habit.First().IsElapsed ? habit.Skip(1) : habit.Where(p => p.IsElapsed))
                repaired += await ChangeAsync(part.Entity, part.Id, part.Ms, at, ("removed_at", Instant(at))).ConfigureAwait(false);
        }
        return repaired;
    }

    /// <summary>Uno ha tolto un blocco dalla libreria, l'altro intanto l'ha messo in un'abitudine: è in uso, quindi in libreria.</summary>
    private async Task<int> PutUsedBlocksBackAsync()
    {
        var used = await ReadAsync(
            "SELECT b.id, b.updated_at_ms FROM blocks AS b WHERE b.removed_at IS NOT NULL AND EXISTS (SELECT 1 FROM habit_blocks AS l " +
            "JOIN habit_nodes AS n ON n.id = l.habit_node_id WHERE l.block_id = b.id AND l.removed_at IS NULL AND n.deleted_at IS NULL)",
            r => (Id: r.GetString(0), Ms: r.GetInt64(1))).ConfigureAwait(false);
        foreach (var (id, ms) in used) await ChangeAsync(Block, id, ms, ms + 1, ("removed_at", null)).ConfigureAwait(false);
        return used.Count;
    }

    /// <summary>Un obiettivo aperto, o la linea di un grafico, fatti altrove su ciò che qui era già uscito dall'abitudine. Se era stato staccato si continua sulla copia,
    /// come fa chi stacca; se no l'obiettivo si chiude, come fa chi toglie, e la linea resta sui valori di prima.</summary>
    private async Task<int> FollowDetachedAsync()
    {
        static string Query(string table, string entity, string open) =>
            $"SELECT '{entity}', g.id, g.updated_at_ms, g.habit_node_id, g.element_id, g.block_id, COALESCE(l.updated_at_ms, e.updated_at_ms) FROM {table} AS g " +
            "LEFT JOIN elements AS e ON e.id = g.element_id " +
            "LEFT JOIN habit_blocks AS l ON l.habit_node_id = g.habit_node_id AND l.block_id = COALESCE(g.block_id, e.block_id) " +
            $"WHERE {open} AND (e.removed_at IS NOT NULL OR l.removed_at IS NOT NULL)";
        var lost = await ReadAsync(
            Query("goals", "goal", "g.is_closed = 0") + " UNION ALL " + Query("chart_series", "chart_series", "g.habit_node_id IS NOT NULL"),
            r => new Pointer(SyncCatalog.Get(r.GetString(0)), r.GetString(1), r.GetInt64(2), r.GetString(3), Text(r, 4), Text(r, 5), r.GetInt64(6))).ConfigureAwait(false);

        var repaired = 0;
        foreach (var pointer in lost)
        {
            var at = Math.Max(pointer.Ms, pointer.GoneMs) + 1;
            if (await CopyOfAsync(pointer).ConfigureAwait(false) is { } copy)
                repaired += await ChangeAsync(pointer.Entity, pointer.Id, pointer.Ms, at, (pointer.Block is null ? "element_id" : "block_id", copy)).ConfigureAwait(false);
            else if (pointer.Entity.PublicName == "goal")
                repaired += await ChangeAsync(pointer.Entity, pointer.Id, pointer.Ms, at, ("is_closed", 1L), ("closed_at", Instant(at))).ConfigureAwait(false);
        }
        return repaired;
    }

    /// <summary>La copia che nell'abitudine ha preso il posto del blocco, o dell'elemento del blocco; <c>null</c> se non c'è.</summary>
    private async Task<string?> CopyOfAsync(Pointer pointer)
    {
        var (element, seen) = (pointer.Element, new HashSet<string>(StringComparer.Ordinal));
        var block = pointer.Block ?? (await ReadAsync("SELECT block_id FROM elements WHERE id = @id", r => Text(r, 0), ("@id", element)).ConfigureAwait(false)).Single();
        while (block is not null && seen.Add(block))
        {
            var next = (await ReadAsync(
                "SELECT b.id, l.removed_at IS NULL FROM blocks AS b JOIN habit_blocks AS l ON l.block_id = b.id AND l.habit_node_id = @habit " +
                "WHERE b.origin_block_id = @block ORDER BY l.removed_at IS NULL DESC, b.id LIMIT 1",
                r => (Id: r.GetString(0), IsThere: r.GetBoolean(1)), ("@habit", pointer.Habit), ("@block", block)).ConfigureAwait(false)).FirstOrDefault();
            block = next.Id;
            if (block is null) return null;
            if (element is not null)
            {
                element = (await ReadAsync("SELECT id FROM elements WHERE origin_element_id = @element AND block_id = @block AND removed_at IS NULL ORDER BY id LIMIT 1",
                    r => r.GetString(0), ("@element", element), ("@block", block)).ConfigureAwait(false)).FirstOrDefault();
                if (element is null) return null;
            }
            if (next.IsThere) return element ?? block;
        }
        return null;
    }

#pragma warning disable CA2100 // SQL su tabelle e colonne del catalogo; i valori sono parametri
    private async Task<int> ChangeAsync(SyncEntity entity, string id, long oldMs, long newMs, params (string Column, object? Value)[] changes)
    {
        await SyncFieldTimes.RecordUpdateAsync(conn, tx, entity, id, oldMs, newMs, changes.Select(c => c.Column).ToHashSet(StringComparer.Ordinal), ct).ConfigureAwait(false);
        await using var cmd = Command(
            $"UPDATE {entity.Table} SET {string.Join(", ", changes.Select((c, i) => $"{c.Column} = @v{i}"))}, updated_at_ms = @ms WHERE {string.Join(" || '|' || ", entity.KeyColumns)} = @id",
            [.. changes.Select((c, i) => ($"@v{i}", c.Value)), ("@ms", newMs), ("@id", id)]);
        return await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private async Task<List<T>> ReadAsync<T>(string sql, Func<DbDataReader, T> read, params (string, object?)[] parameters)
    {
        await using var cmd = Command(sql, parameters);
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        var rows = new List<T>();
        while (await reader.ReadAsync(ct).ConfigureAwait(false)) rows.Add(read(reader));
        return rows;
    }

    private DbCommand Command(string sql, (string Name, object? Value)[] parameters)
    {
        var cmd = conn.CreateCommand();
        (cmd.Transaction, cmd.CommandText) = (tx, sql);
        foreach (var (name, value) in parameters)
        {
            var parameter = cmd.CreateParameter();
            (parameter.ParameterName, parameter.Value) = (name, value ?? DBNull.Value);
            cmd.Parameters.Add(parameter);
        }
        return cmd;
    }
#pragma warning restore CA2100

    private static string? Text(DbDataReader row, int column) => row.IsDBNull(column) ? null : row.GetString(column);

    /// <summary>Come EF scrive un <c>DateTime</c>.</summary>
    private static string Instant(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);
}
