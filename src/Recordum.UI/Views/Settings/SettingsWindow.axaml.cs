using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Recordum.Presentation.ViewModels.Settings;
using Recordum.UI.Behaviors;

namespace Recordum.UI.Views.Settings;

/// <summary>La finestra Impostazioni del computer: categorie a sinistra, pagina a destra.</summary>
public partial class SettingsWindow : RecordumWindow
{
    private SettingsWindowViewModel? _viewModel;
    private SyncSettingsViewModel? _sync;
    private IDisposable? _loadingTimer;

    /// <summary>Dopo quanto la pagina dice "un momento": sotto un quarto di secondo sarebbe solo uno sfarfallio.</summary>
    internal TimeSpan SlowPage { get; set; } = TimeSpan.FromMilliseconds(250);

    public SettingsWindow()
    {
        InitializeComponent();
        ClosesOnEscape = true;
        CommitOnEnter.Watch(PageBody);
        CommitOnEnter.ShowWhatWasUnderstood(PageBody);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = DataContext as SettingsWindowViewModel;
        if (_viewModel is not null) _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        FollowLoading();
        FollowPage();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Un campo si scrive quando perde il fuoco: chiudendo con la X il fuoco sarebbe ancora lì.
        PageBody.Focus();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _loadingTimer?.Dispose();
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        if (_sync is not null) _sync.CloseRequested -= OnCloseRequested;
        base.OnClosed(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SettingsWindowViewModel.IsLoading): FollowLoading(); break;
            case nameof(SettingsWindowViewModel.Page): FollowPage(); break;
            case nameof(SettingsWindowViewModel.SelectedCategory): PageScroll.Offset = default; break;
        }
    }

    private void FollowLoading()
    {
        _loadingTimer?.Dispose();
        _loadingTimer = null;
        LoadingText.IsVisible = false;
        if (_viewModel is { IsLoading: true })
            _loadingTimer = DispatcherTimer.RunOnce(() => LoadingText.IsVisible = _viewModel is { IsLoading: true }, SlowPage);
    }

    // Unisci chiude la finestra quando porta l'utente su una voce da sistemare.
    private void FollowPage()
    {
        if (_sync is not null) _sync.CloseRequested -= OnCloseRequested;
        _sync = _viewModel?.Page as SyncSettingsViewModel;
        if (_sync is not null) _sync.CloseRequested += OnCloseRequested;
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();
}
