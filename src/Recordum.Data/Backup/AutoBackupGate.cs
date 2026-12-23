namespace Recordum.Data.Backup;

/// <summary>Singleton del processo: un giro del backup automatico alla volta. Il giro a tempo e «Prova adesso» vivono in scope
/// diversi, e sul telefono scriverebbero insieme sullo stesso file; anche la scelta di quei file aspetta la fine del giro.</summary>
#pragma warning disable CA1001 // vive quanto il processo; disporre il cancello correrebbe con il finally di un giro sul pool
public sealed class AutoBackupGate
#pragma warning restore CA1001
{
    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>Aspetta il suo turno; il turno finisce col <c>Dispose</c> di quello che torna.</summary>
    public async Task<IDisposable> EnterAsync(CancellationToken ct = default)
    {
        await _one.WaitAsync(ct).ConfigureAwait(false);
        return new Turn(_one);
    }

    private sealed class Turn(SemaphoreSlim one) : IDisposable
    {
        private SemaphoreSlim? _one = one;
        public void Dispose() => Interlocked.Exchange(ref _one, null)?.Release();
    }
}
