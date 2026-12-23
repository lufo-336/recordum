namespace Recordum.Presentation.ViewModels.Settings;

/// <summary>Una scorciatoia da tastiera: i tasti come sono scritti sulla tastiera e che cosa fanno.</summary>
public sealed record ShortcutRow(string Keys, string Description);

/// <summary>Le scorciatoie della testa, per Impostazioni › Informazioni.</summary>
public sealed record ShortcutList(IReadOnlyList<ShortcutRow> Rows)
{
    /// <summary>Il telefono: non c'è una tastiera da spiegare, quindi la sezione non si mostra.</summary>
    public static ShortcutList None { get; } = new([]);
}
