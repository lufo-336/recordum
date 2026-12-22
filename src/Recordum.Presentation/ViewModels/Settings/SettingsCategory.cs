namespace Recordum.Presentation.ViewModels.Settings;

/// <summary>Una voce dell'elenco delle Impostazioni. Il suo ViewModel nasce e si legge solo quando la si apre, una volta:
/// un portachiavi lento non ferma la finestra, e aprire Aspetto non interroga la cronologia dei backup. Senza
/// <paramref name="open"/> la voce si vede ma è chiusa.</summary>
public sealed class SettingsCategory(
    SettingsCategoryId id, string name, string iconKey, Func<CancellationToken, Task<object>>? open)
{
    private Task<object>? _content;

    public SettingsCategoryId Id { get; } = id;
    public string Name { get; } = name;
    public string IconKey { get; } = iconKey;
    public bool IsEnabled { get; } = open is not null;

    /// <summary>Il ViewModel della categoria, letto alla prima apertura. Una lettura fallita non si ricorda: riaprire riprova.</summary>
    public Task<object> OpenAsync(CancellationToken ct = default)
    {
        if (open is null) throw new InvalidOperationException($"Settings category {Id} is closed on this device.");
        if (_content is null or { IsFaulted: true } or { IsCanceled: true }) _content = open(ct);
        return _content;
    }
}
