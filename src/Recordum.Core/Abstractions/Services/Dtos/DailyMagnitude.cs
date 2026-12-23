namespace Recordum.Core.Abstractions.Services.Dtos;

public sealed record DailyMagnitude(DateOnly Date, decimal Magnitude, long Seconds = 0);
