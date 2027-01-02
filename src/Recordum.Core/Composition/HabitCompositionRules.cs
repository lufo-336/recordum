using Recordum.Core.Enums;

namespace Recordum.Core.Composition;

/// <summary>Che cosa si può aggiungere a una composizione del creatore di oggi. Il tipo che ne esce lo dice il contenuto (<see cref="Bridge.OldComposition.TypeOf"/>).</summary>
public static class HabitCompositionRules
{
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
                return !hasText && !c.Sessions; // una sessione il suo tempo ce l'ha già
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
