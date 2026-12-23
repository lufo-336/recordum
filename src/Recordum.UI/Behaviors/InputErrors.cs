using Recordum.Presentation.Resources;

namespace Recordum.UI.Behaviors;

/// <summary>Quello che una casella dice quando non capisce ciò che c'è scritto: parole dell'app. Da sé Avalonia mostra l'eccezione com'è
/// ("System.InvalidCastException: Could not convert 'abc'…"). Le caselle che rifiutano un testo sono tutte numeriche.</summary>
public static class InputErrors
{
    public static readonly Func<object, object> Describe = error => error is not Exception e ? error
        : e.Message.Contains("System.Int", StringComparison.Ordinal) ? Strings.Input_WholeNumbersOnly : Strings.Input_NumbersOnly;
}
