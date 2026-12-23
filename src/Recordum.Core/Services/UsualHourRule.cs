namespace Recordum.Core.Services;

/// <summary>«Di solito verso le 8:00»: la mezz'ora più vicina al momento in cui di solito si registra. C'è un «di solito» quando
/// le registrazioni sono almeno <see cref="MinimumRecords"/> e metà di loro cade nelle stesse due ore, anche a cavallo della
/// mezzanotte; una volta sola, o un bicchiere d'acqua ogni ora, non ha un'ora abituale.</summary>
public static class UsualHourRule
{
    public const int MinimumRecords = 5;

    private const int Day = 24 * 60;
    private const int Window = 2 * 60;
    private const int Step = 30;

    /// <param name="minutesOfDay">Il minuto della giornata (0–1439) di ogni registrazione, in ordine qualsiasi.</param>
    public static TimeOnly? Of(IReadOnlyList<int> minutesOfDay)
    {
        ArgumentNullException.ThrowIfNull(minutesOfDay);
        var count = minutesOfDay.Count;
        if (count < MinimumRecords) return null;
        var sorted = minutesOfDay.Order().ToArray();
        // Dopo l'ultima registrazione della giornata si ricomincia dalla prima, un giorno più in là.
        int At(int i) => i < count ? sorted[i] : sorted[i - count] + Day;

        var (start, most) = (0, 0);
        for (int first = 0, end = 0; first < count; first++)
        {
            while (end < first + count && At(end) - sorted[first] < Window) end++;
            if (end - first > most) (start, most) = (first, end - first);
        }
        if (most * 2 < count) return null;

        var middle = At(start + (most - 1) / 2);
        var minute = (middle + Step / 2) / Step * Step % Day;
        return new TimeOnly(minute / 60, minute % 60);
    }
}
