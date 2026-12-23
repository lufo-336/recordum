#pragma warning disable CA1863 // CompositeFormat caching not worth it for a form filled in once
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Templates;

namespace Recordum.Presentation.ViewModels.HabitBuilder;

/// <summary>La scheda di un'unità dell'utente. Nel creatore è una bozza (Onda 2.5 T7): non scrive niente, l'unità la scrive
/// <c>ComposedHabitService</c> con l'abitudine, o viaggia nel modello. In Configura si salva subito, ed è anche quella per
/// correggerla (W2V-11).</summary>
/// <param name="taken">I nomi già nell'elenco, come si leggono: due voci uguali non si distinguono (W2V-13).</param>
/// <param name="editing">L'unità da correggere; null per una nuova.</param>
public sealed partial class NewUnitFormViewModel(IEnumerable<string>? taken = null, UnitOfMeasure? editing = null) : ObservableObject
{
    private readonly HashSet<string> _taken = new(taken ?? [], StringComparer.CurrentCultureIgnoreCase);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm), nameof(Error), nameof(Example))]
    private string _name = editing?.Name ?? string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Example))]
    private string? _symbol = editing?.Symbol;

    public bool IsNew => editing is null;

    public string Title => IsNew ? Strings.HabitBuilder_NewUnit.TrimEnd('…') : Strings.Unit_EditTitle;

    public string ConfirmLabel => IsNew ? Strings.HabitBuilder_New_Confirm : Strings.HabitScreen_QuickAdd_Save;

    public bool CanConfirm => !string.IsNullOrWhiteSpace(Name) && Error is null;

    public string? Error => _taken.Contains(Name.Trim()) ? Fill(Strings.Unit_Error_Taken, Name.Trim()) : null;

    /// <summary>Dove finisce il simbolo: «Si leggerà «12 vs».» (W2V-12: il campo c'era e non si capiva a che servisse).</summary>
    public string? Example => !CanConfirm ? null
        : Fill(Strings.Unit_Example, UnitLabel.WithValue("12", string.IsNullOrWhiteSpace(Symbol) ? Name.Trim() : Symbol.Trim()));

    private static string Fill(string format, string value) => string.Format(CultureInfo.CurrentCulture, format, value);
}
