using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Fixtures;

/// <summary>I due file del telefono. <see cref="IsAvailable"/> parte falso: di serie i test sono quelli del computer.</summary>
public sealed class FakeAutoBackupDocuments : IAutoBackupDocuments
{
    public bool IsAvailable { get; set; }
    public AutoBackupFiles? Files { get; set; }
    public int Asked { get; private set; }

    /// <summary>Come finisce il prossimo «Scegli…»; se la scelta è fatta, i file diventano <see cref="Picked"/>.</summary>
    public AutoBackupFilesPick Answer { get; set; } = AutoBackupFilesPick.Chosen;
    public AutoBackupFiles Picked { get; set; } = new("Phone 1.recbak", "Phone 2.recbak", AutoBackupFilesPlace.GoogleDrive);
    public Exception? Throw { get; set; }

    public Task<AutoBackupFiles?> GetAsync(CancellationToken ct = default) => Task.FromResult(Files);

    public Task<AutoBackupFilesPick> PickAsync(CancellationToken ct = default)
    {
        Asked++;
        if (Throw is not null) return Task.FromException<AutoBackupFilesPick>(Throw);
        if (Answer == AutoBackupFilesPick.Chosen) Files = Picked;
        return Task.FromResult(Answer);
    }
}
