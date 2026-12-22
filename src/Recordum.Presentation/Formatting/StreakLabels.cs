using Recordum.Core.Enums;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Formatting;

/// <summary>Come si contano i giorni di fila e che cosa succede quando si salta, a parole: il nome di ogni scelta (F0-11: mai
/// quello dell'enum) e la riga che la spiega. Un posto solo per il creatore, Configura e i loro riassunti.</summary>
public static class StreakLabels
{
    public static string For(StreakMode mode) => mode switch
    {
        StreakMode.Daily => Strings.HabitBuilder_StreakMode_Daily,
        StreakMode.Weekly => Strings.HabitBuilder_StreakMode_Weekly,
        StreakMode.Occurrences => Strings.HabitBuilder_StreakMode_Occurrences,
        StreakMode.Both => Strings.HabitBuilder_StreakMode_Both,
        _ => string.Empty,
    };

    public static string For(StreakRecovery recovery) => recovery switch
    {
        StreakRecovery.None => Strings.HabitBuilder_Recovery_None,
        StreakRecovery.GraceDay => Strings.HabitBuilder_Recovery_GraceDay,
        StreakRecovery.Manual => Strings.HabitBuilder_Recovery_Manual,
        StreakRecovery.Retroactive => Strings.HabitBuilder_Recovery_Retroactive,
        _ => string.Empty,
    };

    public static string Help(StreakMode mode) => mode switch
    {
        StreakMode.Daily => Strings.StreakHelp_Daily,
        StreakMode.Weekly => Strings.StreakHelp_Weekly,
        StreakMode.Occurrences => Strings.StreakHelp_Occurrences,
        StreakMode.Both => Strings.StreakHelp_Both,
        _ => string.Empty,
    };

    public static string Help(StreakRecovery recovery) => recovery switch
    {
        StreakRecovery.None => Strings.StreakHelp_None,
        StreakRecovery.GraceDay => Strings.StreakHelp_GraceDay,
        StreakRecovery.Manual => Strings.StreakHelp_Manual,
        StreakRecovery.Retroactive => Strings.StreakHelp_Retroactive,
        _ => string.Empty,
    };
}
