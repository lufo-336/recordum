using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Data.SeedData;
using Recordum.Presentation.ViewModels.HabitBuilder;

namespace Recordum.Presentation.ViewModels.Workspace;

/// <summary>Un diario nell'elenco che apre «Diario» nella barra.</summary>
public sealed record DiaryChoice(Guid Id, string Name, string ColorHex);

/// <summary>«Diario» nella barra a sinistra: un diario solo si apre, fra più d'uno si sceglie, e senza nessuno si propone di
/// crearne uno. Un'abitudine a nota veloce non conta: non è una pagina da scrivere.</summary>
public sealed partial class DiaryEntranceViewModel : ObservableObject
{
    private readonly IHabitTreeQueryService _tree;
    private readonly IHabitUiPrefsService _uiPrefs;
    private readonly IHabitTemplateService _templates;
    private readonly IHabitBuilderLauncher _builder;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private IReadOnlyList<DiaryChoice> _diaries = [];

    /// <summary>L'elenco (o la proposta) è aperto accanto al pulsante.</summary>
    [ObservableProperty] private bool _isMenuOpen;

    public bool IsEmpty => Diaries.Count == 0;

    /// <summary>Il diario da aprire: lo apre la finestra.</summary>
    public event EventHandler<DiaryChoice>? DiaryChosen;

    /// <summary>Un diario appena creato da qui: la finestra lo mette nell'elenco della Home e lo apre.</summary>
    public event EventHandler<Guid>? DiaryCreated;

    public DiaryEntranceViewModel(
        IHabitTreeQueryService tree, IHabitUiPrefsService uiPrefs, IHabitTemplateService templates, IHabitBuilderLauncher builder)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(uiPrefs);
        ArgumentNullException.ThrowIfNull(templates);
        ArgumentNullException.ThrowIfNull(builder);
        _tree = tree;
        _uiPrefs = uiPrefs;
        _templates = templates;
        _builder = builder;
    }

    [RelayCommand]
    private async Task OpenAsync()
    {
        var found = new List<DiaryChoice>();
        foreach (var row in await _tree.GetHomeTreeAsync().ConfigureAwait(true))
        {
            if (row.HabitType != HabitType.Journal || row.IsArchived) continue;
            var prefs = await _uiPrefs.GetAsync(row.HabitNodeId).ConfigureAwait(true);
            if (prefs.JournalGesture != JournalPrimaryGesture.QuickNote) found.Add(new(row.HabitNodeId, row.Name, row.ColorHex));
        }
        Diaries = found;
        if (found.Count == 1) Choose(found[0]);
        else IsMenuOpen = true;
    }

    [RelayCommand]
    private void Choose(DiaryChoice diary)
    {
        IsMenuOpen = false;
        DiaryChosen?.Invoke(this, diary);
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        IsMenuOpen = false;
        var template = await _templates.GetAsync(HabitTemplateSeed.DailyJournalId).ConfigureAwait(true);
        var created = template is not null
            ? await _builder.LaunchFromTemplateAsync(template.Id).ConfigureAwait(true)
            : await _builder.LaunchAsync().ConfigureAwait(true);
        if (created is { } id) DiaryCreated?.Invoke(this, id);
    }
}
