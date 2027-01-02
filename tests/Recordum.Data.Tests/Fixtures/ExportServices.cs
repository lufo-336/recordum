using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Data.Services;
using Recordum.Data.Services.Aggregators;
using Recordum.Data.Services.Evaluators;
using Recordum.Data.Services.Policies;
using Recordum.Data.Services.Queries;

namespace Recordum.Data.Tests.Fixtures;

/// <summary>Il servizio dell'export con le dipendenze vere, sul database della fixture.</summary>
internal static class ExportServices
{
    public static ExportQueryService Create(DbFixture fx, IStreakAggregator? streaks = null)
        => Create(fx.Factory, fx.Clock, fx.ResetTimes, new AttachmentService(fx.Factory, fx.Clock, fx.PluginContext), streaks);

    public static ExportQueryService Create(IDbContextFactory<RecordumDbContext> factory, IClock clock,
        IResetTimeResolver resetTimes, IAttachmentService attachments, IStreakAggregator? streaks = null)
    {
        var bus = new RecordingEventBus();
        var scheduler = new ScheduleEvaluator();
        return new ExportQueryService(factory, clock,
            new CompletionService(factory, clock, NullLogger<CompletionService>.Instance, bus, resetTimes),
            new NoteService(factory, NullLogger<NoteService>.Instance, bus, resetTimes),
            new DiaryService(factory, clock, NullLogger<DiaryService>.Instance, bus, resetTimes),
            new MetricDefinitionService(factory, clock, bus),
            new GoalService(factory, clock, NullLogger<GoalService>.Instance, bus, new HabitSeriesQueryService(factory, resetTimes, clock)),
            new HabitConfigService(factory, clock, NullLogger<HabitConfigService>.Instance, bus),
            streaks ?? new NoStreaks(),
            new AbstinenceService(factory, clock, bus, resetTimes), attachments,
            new ReferenceDataQueryService(factory), resetTimes,
            new GroupHistoryQueryService(factory, clock, resetTimes, scheduler), scheduler);
    }

    /// <summary>Il motore vero dei giorni di fila.</summary>
    public static IStreakAggregator Aggregator(DbFixture fx)
    {
        var bus = new RecordingEventBus();
        var daily = new DailyStreakModeEvaluator();
        var weekly = new WeeklyStreakModeEvaluator();
        return new SchedulingAwareStreakAggregator(
            new HabitNodeService(fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, bus),
            new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, bus),
            new CompletionService(fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, bus, fx.ResetTimes),
            new StreakPauseService(fx.Factory, fx.Clock, NullLogger<StreakPauseService>.Instance),
            new ScheduleEvaluator(), daily, weekly, new OccurrencesStreakModeEvaluator(),
            new BothStreakModeEvaluator(daily, weekly),
            new NoneStreakRecoveryPolicy(), new GraceDayStreakRecoveryPolicy(),
            new ManualStreakRecoveryPolicy(), new RetroactiveStreakRecoveryPolicy(),
            new AbstinenceService(fx.Factory, fx.Clock, bus, fx.ResetTimes), fx.Clock, fx.ResetTimes,
            new GroupHistoryQueryService(fx.Factory, fx.Clock, fx.ResetTimes, new ScheduleEvaluator()));
    }

    private sealed class NoStreaks : IStreakAggregator
    {
        public ValueTask<IReadOnlyList<StreakRun>> GetHistoryAsync(Guid habitNodeId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
            => ValueTask.FromResult<IReadOnlyList<StreakRun>>([]);
    }
}
