namespace Recordum.UI.Phone;

/// <summary>Una pagina dei backup spinta su Impostazioni («Backup ora», «Ripristina…», la passphrase): possiede uno scope DI che si
/// libera al <c>Dispose</c>, quando la pagina lascia la pila.</summary>
internal interface IPhoneBackupPage : IDisposable
{
    /// <summary>Sta lavorando: finché non ha finito non si torna indietro.</summary>
    bool IsRunning { get; }
}
