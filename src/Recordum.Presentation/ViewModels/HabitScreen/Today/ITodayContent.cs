using Recordum.Core.Models;
using Recordum.Core.Time;

namespace Recordum.Presentation.ViewModels.HabitScreen.Today;

/// <summary>A per-type "Oggi" strip content ViewModel (one implementation per
/// <see cref="Recordum.Core.Bridge.HabitType"/>). Built by <see cref="TodayStripViewModel"/> from the
/// subject's type and rendered by the matching DataTemplate in <c>TodayContentTemplates.xaml</c>.</summary>
public interface ITodayContent
{
    /// <summary>Populates the content for <paramref name="node"/>. Called once per subject load and on
    /// the host's reload paths.
    /// <para><paramref name="day"/> e' il confine di giornata dell'abitudine, gia' risolto dallo screen
    /// (spec R9 §3.3): i pannelli lo <b>ricevono</b>, non lo ricalcolano. Prima erano tre formule
    /// diverse per "oggi" fra questi cinque file, e una era in UTC.</para></summary>
    Task LoadAsync(HabitNode node, DayBoundary day, CancellationToken ct = default);
}

/// <summary>Optional companion interface for content that mutates state without a bus event (abstinence
/// Start/Lapse write no completions). The host reloads the columns reading the same state when this fires.</summary>
public interface ITodayContentChanges
{
    event EventHandler? Changed;
}

/// <summary>A column the strip content asks the host to open/focus (the record module lives in Cronologia,
/// the diary in Diario, quick notes in Note).</summary>
public enum TodayContentAction { OpenRecordModule, OpenDiario, OpenQuickNote }

/// <summary>Optional companion interface for content whose primary affordance navigates the workspace
/// (Counter "+ Registra" → the record module; Journal → the diary or a quick note). The host maps the
/// requested action onto opening/focusing the matching column.</summary>
public interface ITodayContentNavigates
{
    event EventHandler<TodayContentAction>? ActionRequested;
}
