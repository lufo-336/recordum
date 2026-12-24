using Microsoft.Extensions.Logging;
using Recordum.Core.Backup;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.Presentation.Services;

/// <summary>«Prova adesso». Se non riesce, la pagina lo dice con parole semplici; il motivo vero lo scrive qui nel registro, dove per il giro
/// automatico lo scrive <c>BackupSchedulerHost</c> (TEL5-37).</summary>
public sealed partial class BackupSchedulerRunnerAdapter(IBackupScheduler scheduler, ILogger<BackupSchedulerRunnerAdapter> log)
    : IBackupSchedulerRunner
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "The backup asked for by hand failed")]
    private partial void LogFailed(Exception error);

    public async Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default)
    {
        try
        {
            return await scheduler.RunNowAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(ex);
            throw;
        }
    }
}
