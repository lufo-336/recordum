using System.Globalization;

namespace Recordum.Presentation.ViewModels.HabitScreen.Figures;

/// <summary>Uno dei numeri della testa: il valore già scritto per la cultura corrente e la sua didascalia.</summary>
public sealed record HabitFigure(string Value, string Caption)
{
    /// <summary>Una percentuale; «—» finché non c'è stato niente da fare: uno «0%» il primo giorno sembra già un giudizio.</summary>
    internal static string Percent(int? value) => value is { } p ? string.Create(CultureInfo.CurrentCulture, $"{p}%") : "—";
}
