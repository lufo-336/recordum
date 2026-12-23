using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Services;

/// <summary>Le icone Lucide che un'abitudine può avere, con le parole per trovarle. Ogni chiave sta in <c>Themes/Icons.axaml</c>
/// (un test tiene allineati i due elenchi).</summary>
public static class IconCatalog
{
    /// <summary>La prima parola è il nome dell'icona; le altre servono solo a trovarla («palestra» trova il manubrio).</summary>
    private static readonly (string Key, Func<string> Words)[] s_icons =
    [
        // movimento, sport
        ("Icon.Dumbbell", () => Strings.IconWords_Dumbbell), ("Icon.Bike", () => Strings.IconWords_Bike),
        ("Icon.Footprints", () => Strings.IconWords_Footprints), ("Icon.Trophy", () => Strings.IconWords_Trophy),
        ("Icon.Mountain", () => Strings.IconWords_Mountain),
        // salute
        ("Icon.Heart", () => Strings.IconWords_Heart), ("Icon.HeartPulse", () => Strings.IconWords_HeartPulse),
        ("Icon.Pill", () => Strings.IconWords_Pill), ("Icon.Stethoscope", () => Strings.IconWords_Stethoscope),
        ("Icon.Activity", () => Strings.IconWords_Activity),
        // mente, sonno
        ("Icon.Brain", () => Strings.IconWords_Brain), ("Icon.Moon", () => Strings.IconWords_Moon),
        ("Icon.Sun", () => Strings.IconWords_Sun), ("Icon.Smile", () => Strings.IconWords_Smile),
        ("Icon.Leaf", () => Strings.IconWords_Leaf),
        // studio, lavoro
        ("Icon.BookOpen", () => Strings.IconWords_BookOpen), ("Icon.GraduationCap", () => Strings.IconWords_GraduationCap),
        ("Icon.PenLine", () => Strings.IconWords_PenLine), ("Icon.Laptop", () => Strings.IconWords_Laptop),
        ("Icon.Target", () => Strings.IconWords_Target),
        // cibo, acqua
        ("Icon.Utensils", () => Strings.IconWords_Utensils), ("Icon.Apple", () => Strings.IconWords_Apple),
        ("Icon.Coffee", () => Strings.IconWords_Coffee), ("Icon.Droplet", () => Strings.IconWords_Droplet),
        ("Icon.GlassWater", () => Strings.IconWords_GlassWater),
        // casa, cura di sé
        ("Icon.House", () => Strings.IconWords_House), ("Icon.Bath", () => Strings.IconWords_Bath),
        ("Icon.Brush", () => Strings.IconWords_Brush), ("Icon.Shirt", () => Strings.IconWords_Shirt),
        ("Icon.Sprout", () => Strings.IconWords_Sprout),
        // astinenza
        ("Icon.Cigarette", () => Strings.IconWords_Cigarette), ("Icon.Wine", () => Strings.IconWords_Wine),
        ("Icon.Ban", () => Strings.IconWords_Ban), ("Icon.ShieldCheck", () => Strings.IconWords_ShieldCheck),
        ("Icon.Flame", () => Strings.IconWords_Flame),
        // il resto
        ("Icon.Star", () => Strings.IconWords_Star), ("Icon.CheckCircle", () => Strings.IconWords_CheckCircle),
        ("Icon.Calendar", () => Strings.IconWords_Calendar), ("Icon.Clock", () => Strings.IconWords_Clock),
        ("Icon.Music", () => Strings.IconWords_Music),
    ];

    public static IReadOnlyList<string> All { get; } = [.. s_icons.Select(i => i.Key)];

    public static IReadOnlyList<string> Search(string? query) =>
        [.. s_icons.Where(i => TextSearch.Finds(query, i.Words())).Select(i => i.Key)];

    /// <summary>Il nome dell'icona nella lingua dell'app («Manubrio»).</summary>
    public static string NameOf(string key) => s_icons.First(i => i.Key == key).Words().Split(',')[0];
}
