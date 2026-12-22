using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Core.Text;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.HabitEditor.Sections;

public sealed partial class TagsSectionViewModel(ITagService tags) : SectionViewModelBase
{
    public override string Title => Strings.Editor_Section_Tags;

    public override string Summary
    {
        get
        {
            var names = AvailableTags.Where(c => c.IsSelected).Select(c => c.Name).ToArray();
            return names.Length == 0 ? Strings.Editor_Summary_NoTags : string.Join(", ", names);
        }
    }

    private readonly ITagService _tags = tags;
    internal Guid NodeId { get; private set; }

    /// <summary>All available tags as chips; each carries its own IsSelected state.</summary>
    public ObservableCollection<TagChipViewModel> AvailableTags { get; } = new();

    /// <summary>Quello che si sta scrivendo nella casella «+ tag».</summary>
    [ObservableProperty] private string _newTag = string.Empty;

    public async Task LoadAsync(HabitNode node)
    {
        NodeId = node.Id;
        AvailableTags.Clear();
        var allTags = await _tags.ListAsync();
        var attached = await _tags.ListByHabitAsync(node.Id);
        var attachedIds = new HashSet<Guid>(attached.Select(t => t.Id));
        foreach (var t in allTags)
            AvailableTags.Add(new TagChipViewModel(t.Id, t.Name, attachedIds.Contains(t.Id)));
        NotifySummary();
    }

    [RelayCommand]
    private async Task ToggleTagAsync(TagChipViewModel chip)
    {
        if (chip is null || NodeId == Guid.Empty) return;
        chip.IsSelected = !chip.IsSelected;
        NotifySummary();
        await ApplyAsync(SaveSelectionAsync);
    }

    private Task SaveSelectionAsync() =>
        _tags.SetTagsAsync(NodeId, AvailableTags.Where(c => c.IsSelected).Select(c => c.Id).ToArray()).AsTask();

    /// <summary>Mette sull'abitudine il tag scritto in <see cref="NewTag"/>: quello che c'è già con quel nome (maiuscole a parte) o
    /// uno nuovo. Vale la regola del diario: un nome che <c>#nome</c> nel testo non saprebbe rileggere non è un tag.</summary>
    [RelayCommand]
    private async Task AddTagAsync()
    {
        if (NodeId == Guid.Empty) return;
        var name = NewTag.Trim();
        if (name is ['#', ..]) name = name[1..];
        if (name.Length == 0) { (Status, ErrorMessage) = (EditorStatus.Idle, null); return; }
        if (!InlineTags.IsValidName(name)) { (ErrorMessage, Status) = (Strings.Editor_Error_TagName, EditorStatus.Error); return; }

        NewTag = string.Empty;
        await ApplyAsync(async () =>
        {
            // Il diario può averne creati dopo l'apertura: si guarda nel database, non nell'elenco.
            var tag = (await _tags.ListAsync()).FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
            var (id, shown) = tag is null ? (await _tags.CreateAsync(new Tag { Name = name }), name) : (tag.Id, tag.Name);
            var chip = AvailableTags.FirstOrDefault(c => c.Id == id);
            if (chip is null)
            {
                chip = new TagChipViewModel(id, shown, false);
                var before = AvailableTags.TakeWhile(c => StringComparer.CurrentCultureIgnoreCase.Compare(c.Name, shown) < 0).Count();
                AvailableTags.Insert(before, chip);
            }
            if (chip.IsSelected) return;
            chip.IsSelected = true;
            await SaveSelectionAsync();
        });
        NotifySummary();
    }
}
