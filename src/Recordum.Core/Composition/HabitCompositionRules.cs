using Recordum.Core.Enums;

namespace Recordum.Core.Composition;

/// <summary>Grammatica pura mattoni→tipo + guardrail (spec §3). Zero dipendenze UI/EF.</summary>
public static class HabitCompositionRules
{
    public static HabitType ResolveType(HabitComposition c)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Fields.Contains(FieldNature.Text)) return HabitType.Journal;            // #1
        if (c.Abstinence) return HabitType.Resistance;                                 // #2
        bool hasMeasured = c.Fields.Any(f => f is FieldNature.Quantity or FieldNature.Time);
        bool hasScale = c.Fields.Contains(FieldNature.Scale);
        bool counts = c.CountsOccurrences || c.Sessions;
        if (hasScale && !hasMeasured && !counts) return HabitType.State;               // #3
        if (counts || hasMeasured) return HabitType.Counter;                           // #4
        return HabitType.Action;                                                       // #5
    }

    public static bool CanAddField(HabitComposition c, FieldNature nature)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Abstinence) return false; // «da quanto va avanti» sta da solo: una ricaduta non registra campi
        if (c.CountsOccurrences && !c.Sessions) return false; // il contatore nudo non ha campi (spec §3.3 nota 2)
        bool hasText = c.Fields.Contains(FieldNature.Text);
        switch (nature)
        {
            case FieldNature.Text: // il testo sta da solo: il diario non sa registrare altro
                return !c.Sessions && c.Fields.Count == 0;
            case FieldNature.Quantity:
            case FieldNature.Scale:
                return !hasText;
            case FieldNature.Time:
                return !hasText && !c.Sessions; // in una sessione la durata sta su completion.duration_seconds
            case FieldNature.Count: // non è più un campo: mattone dedicato CountsOccurrences
            default:
                return false;
        }
    }

    /// <summary>Il mattone contatore vale solo a tela vuota: con campi o astinenza il conteggio è implicito.</summary>
    public static bool CanEnableCounter(HabitComposition c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return c.Fields.Count == 0 && !c.Abstinence;
    }

    public static bool CanEnableAbstinence(HabitComposition c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return c.Fields.Count == 0 && !c.CountsOccurrences && !c.Sessions;
    }
}
