using Microsoft.EntityFrameworkCore;
using Recordum.Core.Models;

namespace Recordum.Data;

public sealed class RecordumDbContext : DbContext
{
    public RecordumDbContext(DbContextOptions<RecordumDbContext> options) : base(options) { }

    public DbSet<HabitNode> HabitNodes => Set<HabitNode>();
    public DbSet<HabitConfig> HabitConfigs => Set<HabitConfig>();
    public DbSet<HabitConfigHistory> HabitConfigHistories => Set<HabitConfigHistory>();
    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();
    public DbSet<ScaleTemplate> ScaleTemplates => Set<ScaleTemplate>();
    public DbSet<ScaleAnchor> ScaleAnchors => Set<ScaleAnchor>();
    public DbSet<Element> Elements => Set<Element>();
    public DbSet<Block> Blocks => Set<Block>();
    public DbSet<HabitBlock> HabitBlocks => Set<HabitBlock>();
    public DbSet<Completion> Completions => Set<Completion>();
    public DbSet<CompletionValue> CompletionValues => Set<CompletionValue>();
    public DbSet<CompletionRound> CompletionRounds => Set<CompletionRound>();
    public DbSet<StreakPause> StreakPauses => Set<StreakPause>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<NoteHistory> NoteHistories => Set<NoteHistory>();
    public DbSet<Models.Attachment> Attachments => Set<Models.Attachment>();
    public DbSet<Goal> Goals => Set<Goal>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<HabitNodeTag> HabitNodeTags => Set<HabitNodeTag>();
    public DbSet<NoteTag> NoteTags => Set<NoteTag>();
    public DbSet<HabitTemplate> HabitTemplates => Set<HabitTemplate>();
    public DbSet<ExportTemplate> ExportTemplates => Set<ExportTemplate>();
    public DbSet<ExportJob> ExportJobs => Set<ExportJob>();
    public DbSet<Chart> Charts => Set<Chart>();
    public DbSet<ChartSeries> ChartSeries => Set<ChartSeries>();
    public DbSet<AIInsight> AIInsights => Set<AIInsight>();
    public DbSet<ActiveTimer> ActiveTimers => Set<ActiveTimer>();
    public DbSet<RecordDraft> RecordDrafts => Set<RecordDraft>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<BackupLog> BackupLogs => Set<BackupLog>();
    public DbSet<AbstinencePeriod> AbstinencePeriods => Set<AbstinencePeriod>();
    public DbSet<SyncMeta> SyncMeta => Set<SyncMeta>();
    public DbSet<Models.SyncTombstone> SyncTombstones => Set<Models.SyncTombstone>();
    public DbSet<Models.SyncBase> SyncBases => Set<Models.SyncBase>();
    public DbSet<Models.SyncFieldMs> SyncFieldMs => Set<Models.SyncFieldMs>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(RecordumDbContext).Assembly);
    }
}
