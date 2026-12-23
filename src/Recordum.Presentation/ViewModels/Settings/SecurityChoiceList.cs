using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Recordum.Presentation.ViewModels.Settings;

/// <summary>Lista di opzioni a scelta singola per una voce di Sicurezza (apertura, blocco, ripasso).</summary>
public sealed partial class SecurityChoiceList : ObservableObject
{
    private readonly Func<SecurityChoice, Task<bool>> _selectAsync;

    public SecurityChoiceList(
        string title,
        string? intro,
        IEnumerable<SecurityChoice> choices,
        Func<SecurityChoice, Task<bool>> selectAsync)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(selectAsync);

        Title = title;
        Intro = intro;
        Choices = new ObservableCollection<SecurityChoice>(choices);
        _selectAsync = selectAsync;
        SelectCommand = new AsyncRelayCommand<SecurityChoice>(OnSelectAsync);
    }

    public string Title { get; }
    public string? Intro { get; }
    public ObservableCollection<SecurityChoice> Choices { get; }
    public IAsyncRelayCommand<SecurityChoice> SelectCommand { get; }

    public event EventHandler? ChoiceMade;

    private async Task OnSelectAsync(SecurityChoice? choice)
    {
        if (choice is null) return;
        if (await _selectAsync(choice))
            ChoiceMade?.Invoke(this, EventArgs.Empty);
    }

    internal void Mark(int value)
    {
        foreach (var c in Choices)
        {
            var selected = c.Value == value;
            if (c.IsSelected == selected)
                c.Reassert();
            else
                c.IsSelected = selected;
        }
    }
}
