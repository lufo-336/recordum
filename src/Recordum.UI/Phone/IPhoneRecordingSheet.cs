namespace Recordum.UI.Phone;

/// <summary>Un foglio che registra da sé (valore, Stato, ricaduta): alza <see cref="Recorded"/> quando la registrazione è
/// andata a buon fine, e il coordinatore lo chiude (onda 5, Task 3).</summary>
public interface IPhoneRecordingSheet
{
    event EventHandler? Recorded;
}

/// <summary>Un foglio che si chiude da sé con un suo pulsante ("Fine" del foglio a serie, "Annulla" della ricaduta): il
/// coordinatore lo chiude col risultato ricevuto, true se nel foglio si è registrato qualcosa (onda 5, Task 4).</summary>
public interface IPhoneClosableSheet
{
    event EventHandler<bool>? CloseRequested;
}
