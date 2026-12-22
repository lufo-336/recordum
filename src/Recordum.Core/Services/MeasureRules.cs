using Recordum.Core.Enums;
using Recordum.Core.Models;

namespace Recordum.Core.Services;

/// <summary>Che cosa dicono i valori di una misura messi insieme.</summary>
public enum MeasureNature
{
    /// <summary>Si accumulano: passi, pagine, minuti. Si dice la somma.</summary>
    Adds,
    /// <summary>Si leggono: il peso, un livello su una scala. Sommarli non dice niente.</summary>
    Reads,
    /// <summary>Un'unità inventata dall'utente: non si sa, valgono la somma e la media.</summary>
    Both,
}

/// <summary>Una regola sola per i documenti esportati e per i grafici.</summary>
public static class MeasureRules
{
    public static MeasureNature Of(MetricType type, bool hasScale, UnitOfMeasure? unit)
    {
        if (hasScale) return MeasureNature.Reads;
        if (type == MetricType.Seconds || unit is null) return MeasureNature.Adds;
        if (!unit.IsOfficial) return MeasureNature.Both;
        return unit.Code == "kg" ? MeasureNature.Reads : MeasureNature.Adds;
    }
}
