using System.Globalization;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.Backup;

/// <summary>Una passphrase di backup nuova, scritta due volte. Il suggerimento e il pulsante usano la stessa regola: prima
/// il primo diceva «Sufficiente» a 8 caratteri e il secondo ne voleva 12.</summary>
internal static class NewPassphrase
{
    public const int MinLength = 12;
    private const int GoodLength = 16;

    public static bool IsValid(string passphrase, string confirmation) =>
        passphrase.Length >= MinLength && string.Equals(passphrase, confirmation, StringComparison.Ordinal);

    /// <summary>Che cosa manca mentre la si scrive; vuoto finché non si comincia. Parla di lunghezza e basta: quanto una
    /// passphrase sia difficile da indovinare non si misura contando i caratteri.</summary>
    public static string Hint(string passphrase, string confirmation)
    {
        if (passphrase.Length == 0) return string.Empty;
#pragma warning disable CA1863 // la lingua dell'app può cambiare nei test
        if (passphrase.Length < MinLength) return string.Format(CultureInfo.CurrentCulture, Strings.Passphrase_TooShort, passphrase.Length);
#pragma warning restore CA1863
        if (confirmation.Length > 0 && !IsValid(passphrase, confirmation)) return Strings.Passphrase_Mismatch;
        return passphrase.Length < GoodLength ? Strings.Passphrase_Ok : Strings.Passphrase_Strong;
    }
}
