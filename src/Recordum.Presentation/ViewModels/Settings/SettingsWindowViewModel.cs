using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.Settings;

/// <summary>Le Impostazioni (spec 7.3): le categorie a sinistra e, a destra, la pagina di quella scelta. La finestra si
/// apre subito; ogni categoria si legge la prima volta che la si apre.</summary>
public sealed partial class SettingsWindowViewModel(
    IReadOnlyList<SettingsCategory> categories, ILogger<SettingsWindowViewModel>? logger = null) : ObservableObject
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Settings category {Category} could not be read")]
    private static partial void LogOpenFailed(ILogger logger, Exception exception, SettingsCategoryId category);

    public IReadOnlyList<SettingsCategory> Categories { get; } = categories;

    [ObservableProperty] private SettingsCategory? _selectedCategory;

    /// <summary>Il ViewModel della categoria aperta; null mentre si legge o se non si è riusciti a leggerla.</summary>
    [ObservableProperty] private object? _page;

    [ObservableProperty] private bool _isLoading;

    [ObservableProperty] private string? _errorMessage;

    /// <summary>L'apertura in corso (o l'ultima): la scelta nell'elenco scrive una proprietà, che non si può attendere.</summary>
    public Task Opening { get; private set; } = Task.CompletedTask;

    /// <summary>Apre la categoria richiesta; senza richiesta, o se quella voce è chiusa o non c'è, apre la prima.</summary>
    public Task SelectAsync(SettingsCategoryId? id)
    {
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == id && c.IsEnabled) ?? Categories.First(c => c.IsEnabled);
        return Opening;
    }

    partial void OnSelectedCategoryChanged(SettingsCategory? value)
    {
        if (value is not null) Opening = OpenAsync(value);
    }

    private async Task OpenAsync(SettingsCategory category)
    {
        ErrorMessage = null;
        Page = null;
        IsLoading = true;
        object? content = null;
        string? error = null;
        try
        {
            content = await category.OpenAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // una categoria che non si legge (portachiavi, disco) non chiude la finestra: lo dice la pagina
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (logger is not null) LogOpenFailed(logger, ex, category.Id);
            error = Strings.Settings_LoadFailed;
        }

        if (!ReferenceEquals(SelectedCategory, category)) return;   // nel frattempo si è passati a un'altra
        Page = content;
        ErrorMessage = error;
        IsLoading = false;
    }
}
