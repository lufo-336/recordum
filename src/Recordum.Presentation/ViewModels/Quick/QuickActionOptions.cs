namespace Recordum.Presentation.ViewModels.Quick;

/// <summary>Opzioni delle azioni rapide che dipendono dalla testa. <paramref name="SessionTimerFromHome"/>: il tocco su
/// una sessione avvia e ferma il timer (▶/■) invece di contare uno. Acceso sul telefono, spento sul computer
/// (risposta 7 dell'autore, 2026-12-04).</summary>
public sealed record QuickActionOptions(bool SessionTimerFromHome = false);
