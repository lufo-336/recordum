using System.Text.Json;
using System.Text.Json.Serialization;

namespace Recordum.Core.Templates;

/// <summary>L'unico posto che scrive e che legge <c>payload_json</c>.</summary>
public static class TemplatePayloadJson
{
    private const int Version = 3;

    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        RespectNullableAnnotations = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // «è», non «\u00E8»: nessuno lo mette in una pagina web
    };

    private sealed record Envelope(int Version, TemplateNode Node, IReadOnlyList<TemplateBlock>? Blocks, IReadOnlyList<TemplateUnit>? Units, IReadOnlyList<TemplateScale>? Scales);

    public static string Write(TemplatePayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return JsonSerializer.Serialize(new Envelope(Version, payload.Node, payload.Blocks, payload.Units, payload.Scales), s_options);
    }

    /// <exception cref="NotSupportedException">È scritto da una versione che questa non sa leggere, prima o dopo, o è rovinato.</exception>
    public static TemplatePayload Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            if (JsonSerializer.Deserialize<JsonElement>(json) is not { ValueKind: JsonValueKind.Object } root
                || !root.TryGetProperty("version", out var version) || !version.TryGetInt32(out var found) || found != Version)
                throw new NotSupportedException("template-version");
            var read = root.Deserialize<Envelope>(s_options)!;
            if (read.Node is null) throw new NotSupportedException("template-empty");
            var payload = new TemplatePayload { Node = read.Node, Blocks = read.Blocks ?? [], Units = read.Units ?? [], Scales = read.Scales ?? [] };
            return BlocksAreThere(payload, payload.Node) ? payload : throw new NotSupportedException("template-block-missing");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            throw new NotSupportedException("template-unreadable", e);
        }
    }

    private static bool BlocksAreThere(TemplatePayload payload, TemplateNode node) =>
        node.Blocks.DistinctBy(use => use.Id).Count() == node.Blocks.Count && node.Blocks.All(use => payload.Blocks.Count(b => b.Id == use.Id) == 1) && (node.Children ?? []).All(c => BlocksAreThere(payload, c));
}
