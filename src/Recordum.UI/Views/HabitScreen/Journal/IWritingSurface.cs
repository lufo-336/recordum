namespace Recordum.UI.Views.HabitScreen.Journal;

/// <summary>Dove si scrive nella colonna Diario (il diario o la nota veloce): «Scrivi la voce di oggi» ci porta il cursore.</summary>
internal interface IWritingSurface
{
    void TakeFocus();
}
