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
}
