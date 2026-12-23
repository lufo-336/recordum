using CommunityToolkit.Mvvm.ComponentModel;

namespace Recordum.Presentation.ViewModels.Settings;

/// <summary>Singola opzione di una lista di scelte nella sezione Sicurezza.</summary>
public sealed partial class SecurityChoice : ObservableObject
{
    public required int Value { get; init; }
    public required string Title { get; init; }
    public string? Hint { get; init; }

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>Rilancia la notifica di selezione: un <c>RadioButton</c> in <c>OneWay</c> si accende da solo al tocco e
    /// resta acceso se il valore del ViewModel non è cambiato dopo un rifiuto o un guasto.</summary>
    internal void Reassert() => OnPropertyChanged(nameof(IsSelected));
}
