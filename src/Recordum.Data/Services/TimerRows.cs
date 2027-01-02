using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Models;
using Recordum.Core.Recordings;

namespace Recordum.Data.Services;

/// <summary>Un cronometro nel database: la riga di quello che misura adesso e, nella bozza dell'abitudine, i tempi già presi. Chi chiama salva.</summary>
internal static class TimerRows
{
    private sealed record Payload(int V, IReadOnlyList<TakenTime> Times);

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <param name="habitId">Null = tutti.</param>
    public static async Task<List<RunningTimer>> ListAsync(RecordumDbContext db, Guid? habitId, CancellationToken ct)
    {
        var rows = await db.ActiveTimers.AsNoTracking().Where(t => habitId == null || t.HabitNodeId == habitId).OrderBy(t => t.CreatedAt).ThenBy(t => t.Id)
            .Select(t => new { Timer = t, Draft = db.RecordDrafts.Where(d => d.HabitNodeId == t.HabitNodeId).Select(d => d.PayloadJson).FirstOrDefault() }).ToListAsync(ct);
        return rows.ConvertAll(r => Read(r.Timer, r.Draft));
    }

    public static RunningTimer Read(ActiveTimer row, string? payloadJson) => new(
        row.HabitNodeId, row.ElementId, row.RoundIndex, row.StartedAtMs, row.PausedAtMs, row.AccumulatedPausedMs,
        payloadJson is null ? [] : JsonSerializer.Deserialize<Payload>(payloadJson, Json)!.Times);

    /// <param name="row">Nuova o già nel contesto, come la bozza.</param>
    public static void Write(RecordumDbContext db, RunningTimer timer, ActiveTimer row, RecordDraft? draft)
    {
        (row.HabitNodeId, row.ElementId, row.RoundIndex) = (timer.HabitId, timer.ElementId, timer.Round);
        (row.StartedAtMs, row.PausedAtMs, row.AccumulatedPausedMs) = (timer.StartedAtMs, timer.PausedAtMs, timer.PausedMs);
        if (timer.Taken.Count == 0) return;
        if (draft is null) db.RecordDrafts.Add(draft = new RecordDraft { HabitNodeId = timer.HabitId });
        draft.PayloadJson = JsonSerializer.Serialize(new Payload(1, timer.Taken), Json);
    }

    /// <summary>C'è un cronometro che misura questo elemento, o che l'ha misurato prima di passare a un altro?</summary>
    public static async Task<bool> MeasuresAsync(RecordumDbContext db, Guid elementId, CancellationToken ct)
    {
        var inPayload = elementId.ToString("D");
        return await db.ActiveTimers.AnyAsync(t => t.ElementId == elementId, ct) || await db.RecordDrafts.AnyAsync(d => d.PayloadJson.Contains(inPayload), ct);
    }
}
