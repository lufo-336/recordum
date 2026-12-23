using Recordum.Presentation.Services;

namespace Recordum.UI.Services.Null;

/// <summary>Sul computer i backup automatici vanno in una cartella: i due file del telefono non ci sono.</summary>
public sealed class NullAutoBackupDocuments : IAutoBackupDocuments
{
    public bool IsAvailable => false;

    public Task<AutoBackupFiles?> GetAsync(CancellationToken ct = default) => Task.FromResult<AutoBackupFiles?>(null);

    public Task<AutoBackupFilesPick> PickAsync(CancellationToken ct = default) => Task.FromResult(AutoBackupFilesPick.Cancelled);
}
