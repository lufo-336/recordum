using System.Security.Cryptography;
using System.Text;

namespace Recordum.Core.Recordings;

/// <summary>L'id di un valore si ricava da dove sta: due dispositivi che riempiono la stessa casella della stessa registrazione scrivono la stessa riga, e
/// «Unisci» ne vede una. La ricetta è pubblica: <c>docs/formats/sync-file.md</c>, §6.</summary>
public static class RecordIds
{
    public static Guid ForValue(Guid completionId, Guid? roundId, Guid elementId) => Of("recordum-value", completionId, roundId, elementId);

    public static Guid ForText(Guid completionId, Guid? roundId, Guid elementId) => Of("recordum-text", completionId, roundId, elementId);

    private static Guid Of(string what, Guid completionId, Guid? roundId, Guid elementId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{what}\0{Text(completionId)}\0{(roundId is { } id ? Text(id) : "")}\0{Text(elementId)}")).AsSpan(0, 16));

    private static string Text(Guid id) => id.ToString("D").ToUpperInvariant();
}
