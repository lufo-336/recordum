using System.Text.Json;
using System.Text.Json.Serialization;

namespace Recordum.Plugins.Contracts.Export;

/// <summary>What goes into an export. <paramref name="Photos"/> off keeps the text and leaves a mark where each photo was.</summary>
public sealed record ExportLayout(
    [property: JsonPropertyName("metadata")] bool Metadata = true,
    [property: JsonPropertyName("summary")] bool Summary = true,
    [property: JsonPropertyName("heatmap")] bool Heatmap = true,
    [property: JsonPropertyName("completions")] bool Completions = true,
    [property: JsonPropertyName("notes")] bool Notes = true,
    [property: JsonPropertyName("range")] string Range = "all",
    [property: JsonPropertyName("photos")] bool Photos = true)
{
    private static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static ExportLayout Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Trim() == "{}") return new ExportLayout();
        try { return JsonSerializer.Deserialize<ExportLayout>(json, Options) ?? new ExportLayout(); }
        catch (JsonException) { return new ExportLayout(); }
    }

    public string ToJson() => JsonSerializer.Serialize(this, Options);
}
