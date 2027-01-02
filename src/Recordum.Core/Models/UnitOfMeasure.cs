using Recordum.Core.Services;

namespace Recordum.Core.Models;

public sealed class UnitOfMeasure
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Symbol { get; set; }

    /// <summary>I valori scritti con questa unità si sommano o si leggono?</summary>
    public MeasureNature Nature { get; set; }
    public bool IsOfficial { get; set; }
    public DateTime CreatedAt { get; set; }
    public long UpdatedAtMs { get; set; }
}
