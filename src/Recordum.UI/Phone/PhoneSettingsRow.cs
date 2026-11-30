using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Presentation.ViewModels.Settings;

namespace Recordum.UI.Phone;

/// <summary>Riga dell'elenco Impostazioni sul telefono: nome, icona, stato e se apre una pagina.</summary>
public sealed partial class PhoneSettingsRow : ObservableObject
{
    public required SettingsCategoryId Id { get; init; }
    public required string Name { get; init; }
    public required string IconKey { get; init; }
    public required bool CanOpen { get; init; }
    public bool ShowSeparator { get; init; } = true;

    [ObservableProperty]
    private string _status = string.Empty;

    public string RowName => $"Row_{Id}";

    public double RowOpacity => CanOpen ? 1.0 : 0.5;
}
