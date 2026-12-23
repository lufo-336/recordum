using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;

namespace Recordum.Data.Services.Evaluators;

public sealed class BothStreakModeEvaluator(
    DailyStreakModeEvaluator daily,
    WeeklyStreakModeEvaluator weekly) : IStreakModeEvaluator
{
    public StreakMode Mode => StreakMode.Both;

    public DayVerdict Evaluate(DayContext ctx)
    {
        // Il numero sono giorni: la settimana può solo interromperli, non aggiungerne uno la domenica in cui finisce.
        return weekly.Evaluate(ctx) == DayVerdict.Misses ? DayVerdict.Misses : daily.Evaluate(ctx);
    }
}
