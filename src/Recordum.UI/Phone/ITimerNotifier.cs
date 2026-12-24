namespace Recordum.UI.Phone;

/// <summary>Quel che la testa Android sa fare con le notifiche dei timer. Quando, quale e per chi lo decide <see cref="TimerNotifications"/>.</summary>
public interface ITimerNotifier
{
    /// <summary>Le abitudini la cui notifica si vede adesso, anche messa da un processo che non c'è più.</summary>
    IReadOnlyCollection<Guid> Shown();

    /// <summary>La mette, o la aggiorna senza suonare.</summary>
    void Show(TimerNotification notification);

    void Remove(Guid habitNodeId);

    /// <summary>Chiede il permesso di mostrare notifiche, una volta sola. Dopo un no non insiste: il timer funziona lo stesso.</summary>
    void AskPermissionOnce();
}
