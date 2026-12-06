namespace Recordum.UI.Phone;

/// <summary>Un foglio che registra da sé (valore, Stato): alza <see cref="Recorded"/> quando la registrazione è andata a
/// buon fine, e il coordinatore lo chiude (onda 5, Task 3).</summary>
public interface IPhoneRecordingSheet
{
    event EventHandler? Recorded;
}
