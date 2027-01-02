using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Errors;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Templates;
using Recordum.Presentation.ViewModels.HabitBuilder;
using Recordum.Presentation.ViewModels.HabitBuilder.Preview;

namespace Recordum.Presentation.ViewModels.HabitEditor;

/// <summary>
/// Modal picker shown by the Home "+ New" button. Lists official templates plus two
/// blank options (blank habit / blank group). Picking an option instantiates the entity
/// (cloning the template via <see cref="IHabitTemplateService.InstantiateAsync"/> or creating an
/// empty node) and surfaces the new id via <see cref="CreatedHabitNodeId"/> for the modal host
/// to close itself and load it into the editor.
/// <para>Il selettore di spec §7.2 (Avalonia) aggiunge la ricerca, la scheda scelta col suo dettaglio, "Usa questo modello" e
/// "Personalizza…": un modello ufficiale passa sempre dal creatore (<paramref name="builders"/>, dalla DI), cosi' crea la stessa
/// abitudine che il creatore comporrebbe (principio 8) e i testi si traducono in un punto solo; uno dell'utente, usato com'e',
/// rifa' esattamente cio' che si era salvato.</para>
/// </summary>
public sealed partial class HabitTemplatePickerViewModel(
    IHabitTemplateService templates,
    IHabitNodeService nodes,
    IConfirmationDialog confirm,
    Func<HabitBuilderViewModel>? builders = null) : ObservableObject
{
    private readonly IHabitTemplateService _templates = templates;
    private readonly IHabitNodeService _nodes = nodes;
    private readonly Func<HabitBuilderViewModel>? _builders = builders;

    /// <summary>Vero quando la DI ha dato il creatore: senza, "Usa" ripiega su <c>InstantiateAsync</c> e il dettaglio resta vuoto.</summary>
    public bool HasBuilderFactory => _builders is not null;

    /// <summary>The two primary create actions ("build from scratch", "blank group"), pinned at the top
    /// of the picker outside the collapsible template sections.</summary>
    public ObservableCollection<PickerOption> Actions { get; } = new();

    /// <summary>Official/built-in templates (<see cref="HabitTemplate.IsOfficial"/> == true), shown in the
    /// collapsible "Predefined templates" section.</summary>
    public ObservableCollection<PickerOption> OfficialTemplates { get; } = new();

    /// <summary>User-saved templates (<see cref="HabitTemplate.IsOfficial"/> == false), shown in a
    /// separate collapsible "Your templates" section with rename/delete affordances.</summary>
    public ObservableCollection<PickerOption> CustomOptions { get; } = new();

    [ObservableProperty] private Guid? _createdHabitNodeId;

    /// <summary>Set when the "build from scratch" option is picked: the host closes the picker
    /// and opens the block-first builder instead of creating a node directly.</summary>
    [ObservableProperty] private bool _openBuilderRequested;

    /// <summary>Parent for the node the builder will create (carried from <see cref="LoadAsync"/>).</summary>
    public Guid? ParentForBuilder { get; private set; }

    public async Task LoadAsync(Guid? parentId = null, CancellationToken ct = default)
    {
        ParentForBuilder = parentId;
        Actions.Clear();
        OfficialTemplates.Clear();
        CustomOptions.Clear();
        Actions.Add(new PickerOption(Strings.HabitTemplatePicker_FromScratch, Strings.HabitTemplatePicker_BlankHabit_Description, null, NodeType.Habit, parentId));
        Actions.Add(new PickerOption(Strings.HabitTemplatePicker_BlankGroup, Strings.HabitTemplatePicker_BlankGroup_Description, null, NodeType.Group, parentId));
        var official = new List<PickerOption>();
        foreach (var t in await _templates.ListAsync(ct))
        {
            var outline = TemplateOutline.Read(t.PayloadJson);
            var option = new PickerOption(OfficialTexts.TemplateName(t), OfficialTexts.TemplateDescription(t) ?? "", t.Id,
                outline?.NodeType ?? NodeType.Habit, parentId, !t.IsOfficial,
                string.IsNullOrWhiteSpace(outline?.Color) ? PickerOption.NeutralColor : outline.Color, outline is null ? "" : TypeLine(outline), IsReadable: outline is not null);
            if (t.IsOfficial)
                official.Add(option);
            else
                CustomOptions.Add(option);
        }
        // ListAsync ordina per il nome seminato (inglese): le schede ufficiali vanno per il nome che si vede.
        foreach (var o in official.OrderBy(o => o.Name, StringComparer.Create(CultureInfo.CurrentCulture, true)))
            OfficialTemplates.Add(o);
        ApplyFilter();
    }

    // ===== Ricerca =====

    public ObservableCollection<PickerOption> VisibleOfficial { get; } = new();
    public ObservableCollection<PickerOption> VisibleCustom { get; } = new();

    [ObservableProperty] private string _searchText = string.Empty;

    /// <summary>Una ricerca che non trova niente, ne' fra i modelli ne' fra i tuoi.</summary>
    [ObservableProperty] private bool _noResults;

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        var query = SearchText.Trim();
        Sync(VisibleOfficial, OfficialTemplates.Where(o => Matches(o, query)));
        Sync(VisibleCustom, CustomOptions.Where(o => Matches(o, query)));
        NoResults = query.Length > 0 && VisibleOfficial.Count == 0 && VisibleCustom.Count == 0;
        // Una scheda che non si vede non si usa; ricaricata (rinominata) si ritrova per Id.
        Selected = Selected?.TemplateId is { } id
            ? VisibleOfficial.Concat(VisibleCustom).FirstOrDefault(o => o.TemplateId == id)
            : null;
    }

    // Sul testo che l'utente vede, tradotto.
    private static bool Matches(PickerOption o, string query) => TextSearch.Finds(query, o.Name, o.Description);

    // Toglie e inserisce senza svuotare: la scheda scelta, se resta visibile, non esce mai dalla lista (e la lista non perde
    // la selezione a ogni tasto). Le due sequenze seguono lo stesso ordine, quindi basta inserire al proprio indice.
    private static void Sync(ObservableCollection<PickerOption> target, IEnumerable<PickerOption> wanted)
    {
        var list = wanted.ToList();
        for (var i = target.Count - 1; i >= 0; i--)
            if (!list.Contains(target[i])) target.RemoveAt(i);
        for (var i = 0; i < list.Count; i++)
            if (i >= target.Count || !Equals(target[i], list[i])) target.Insert(i, list[i]);
    }

    // ===== Scheda scelta e dettaglio =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCustomize))]
    [NotifyCanExecuteChangedFor(nameof(UseSelectedCommand), nameof(CustomizeSelectedCommand))]
    private PickerOption? _selected;

    /// <summary>"Personalizza…" apre il creatore, che compone un'abitudine: per il modello di un gruppo non c'è.</summary>
    public bool ShowsCustomize => Selected?.NodeType != NodeType.Group;

    /// <summary>Il dettaglio della scheda scelta, letto da un creatore caricato col modello (la stessa fonte di "Usa"). Mentre
    /// si carica quello di una nuova scheda resta il precedente (niente lampo del segnaposto); null senza scheda o se non si
    /// e' potuto leggere.</summary>
    [ObservableProperty] private TemplateDetailViewModel? _detail;

    /// <summary>Il dettaglio della scheda scelta non si e' potuto leggere: il riquadro lo dice, invece di invitare a scegliere.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DetailPlaceholder))]
    private bool _detailFailed;

    /// <summary>Il testo del riquadro senza dettaglio.</summary>
    public string DetailPlaceholder => DetailFailed ? Strings.HabitTemplatePicker_DetailFailed : Strings.HabitTemplatePicker_DetailEmpty;

    /// <summary>Il caricamento del dettaglio in corso (i test lo aspettano).</summary>
    internal Task DetailLoad { get; private set; } = Task.CompletedTask;

    private int _detailGeneration;

    partial void OnSelectedChanged(PickerOption? value)
    {
        // La generazione: un cambio di scheda rapido non deve mai mostrare il dettaglio della scheda di prima.
        var generation = ++_detailGeneration;
        if (value?.TemplateId is { } id && _builders is not null)
        {
            DetailFailed = false;                                  // la scheda nuova si carica: non e' (ancora) fallita
            DetailLoad = LoadDetailAsync(value, id, generation);   // il dettaglio di prima resta finche' arriva il nuovo
            return;
        }
        Detail = null;
        DetailFailed = false;
        DetailLoad = Task.CompletedTask;
    }

    private async Task LoadDetailAsync(PickerOption option, Guid templateId, int generation)
    {
        TemplateDetailViewModel? detail = null;
        var failed = false;
        try
        {
            if (option.NodeType == NodeType.Group)
            {
                if (await _templates.GetAsync(templateId).ConfigureAwait(true) is { } group && TemplateOutline.Read(group.PayloadJson) is { } outline)
                    detail = new TemplateDetailViewModel(option.Name, option.Description, null, option.TypeLine, ChildRows(outline, string.Empty).ToList());
            }
            else
            {
                var builder = await LoadedBuilderAsync(templateId).ConfigureAwait(true);
                detail = new TemplateDetailViewModel(option.Name, option.Description, builder.Preview!.HomeRow,
                    TypeLine(builder.DerivedType, builder.SeveralPerDay, builder.JournalGesture), Contents(builder));
            }
        }
        catch (HabitTemplateNotFoundException) { }   // eliminato nel frattempo: niente dettaglio
        catch (Exception ex)
        {
            // Nessuno aspetta questo Task: un guasto non osservato sparirebbe e il riquadro inviterebbe ancora a scegliere.
            FailureLog.Write("Template detail load failed", ex);
            failed = true;
        }
        if (generation != _detailGeneration) return;
        Detail = detail;
        DetailFailed = failed;
    }

    private async Task<HabitBuilderViewModel> LoadedBuilderAsync(Guid templateId)
    {
        var builder = _builders!();
        builder.SetParent(ParentForBuilder);
        await builder.InitializeAsync().ConfigureAwait(true);
        await builder.LoadTemplateAsync(templateId).ConfigureAwait(true);
        return builder;
    }

    // Le figlie nell'ordine in cui stanno, quelle di un sottogruppo rientrate sotto di lui.
    private static IEnumerable<TemplateDetailRow> ChildRows(TemplateOutline group, string indent) =>
        group.Children.SelectMany(c => ChildRows(c, indent + "\u2003").Prepend(new TemplateDetailRow(indent + c.Name, TypeLine(c))));

    /// <summary>"gruppo · 5 abitudini", o la riga dell'abitudine.</summary>
    private static string TypeLine(TemplateOutline o) =>
        o.NodeType != NodeType.Group ? TypeLine(o.Type, o.Repeatable, o.Gesture)
        : o.HabitCount == 1 ? Strings.HabitTemplatePicker_GroupType_One
        : Fill(Strings.HabitTemplatePicker_GroupType, o.HabitCount);

    private static string Fill(string format, int n) => string.Format(CultureInfo.CurrentCulture, format, n);

    /// <summary>"journal · più volte al giorno": la parola del tipo come in Home e, per contatore e diario, il riassunto della
    /// Registrazione di Configura (il diario a note veloci si registra piu' volte al giorno, quello a voce una).</summary>
    internal static string TypeLine(HabitType type, bool repeatable, JournalPrimaryGesture gesture) =>
        Times(type, repeatable, gesture) is { } times
            ? $"{HabitBuilderViewModel.TypeWord(type)} · {times}"
            : HabitBuilderViewModel.TypeWord(type);

    private static string? Times(HabitType type, bool repeatable, JournalPrimaryGesture gesture)
    {
        bool? several = type switch
        {
            HabitType.Counter => repeatable,
            HabitType.Journal => gesture == JournalPrimaryGesture.QuickNote,
            _ => null,
        };
        return several is { } many
            ? LowerFirst(many ? Strings.Editor_Summary_MultiplePerDay : Strings.Editor_Summary_OncePerDay)
            : null;
    }

    // Il riassunto di Configura e' una frase ("Più volte al giorno"); qui sta a meta' riga.
    private static string LowerFirst(string s) =>
        s.Length == 0 ? s : string.Concat(char.ToLower(s[0], CultureInfo.CurrentCulture).ToString(), s[1..]);

    /// <summary>Le righe di "Cosa contiene": cosa registri (i campi con unita' o scala), i blocchi uno per uno, quante volte (con i nomi delle
    /// serie), il gesto principale del diario. Le parole sono quelle dei blocchi del creatore e di Configura.</summary>
    private static List<TemplateDetailRow> Contents(HabitBuilderViewModel b)
    {
        var rows = new List<TemplateDetailRow>();
        var content = b.Content();
        var what = b.CountsOccurrences ? Strings.HabitBuilder_CounterBlock_Help
            : b.Abstinence ? Strings.HabitBuilder_AbstinenceBlock_Help
            : Fields(b, content.Loose.Where(e => !b.IsSessionTime(e)));   // il tempo di una sessione lo dice il cronometro
        if (what.Length > 0) rows.Add(new(Strings.Editor_Block_Record, what));
        rows.AddRange(content.Blocks.Select(block => new TemplateDetailRow(block.Name, Fields(b, block.Elements))));
        if (Times(b.DerivedType, b.SeveralPerDay, b.JournalGesture) is { } times)
        {
            var labels = b.Repeatable && b.DerivedType == HabitType.Counter
                ? b.SeriesLabels.Select(l => l.Name.Trim()).Where(n => n.Length > 0).ToList()
                : [];
            rows.Add(new(Strings.Editor_Section_Registration, labels.Count > 0 ? $"{times}: {string.Join(", ", labels)}" : times));
        }
        if (b.DerivedType == HabitType.Journal)
            rows.Add(new(Strings.Editor_Registration_JournalGesture,
                b.JournalGestureOptions.First(o => o.Gesture == b.JournalGesture).Label));
        return rows;
    }

    private static string Fields(HabitBuilderViewModel b, IEnumerable<ElementSpec> elements) => string.Join(", ", elements.Select(e => FieldText(b, e)));

    private static string FieldText(HabitBuilderViewModel b, ElementSpec e)
    {
        var name = HabitBuilderViewModel.LabelOf(e);
        var suffix = e.Kind == ElementKind.Rating
            ? b.AvailableScales.FirstOrDefault(s => s.Id == e.ScaleId) is { } scale ? $"{scale.MinValue}–{scale.MaxValue}" : null
            : b.UnitOf(e.UnitId) is { } unit
                ? string.IsNullOrWhiteSpace(unit.Symbol) ? OfficialTexts.UnitName(unit) : unit.Symbol
                : null;
        return suffix is null ? name : $"{name} ({suffix})";
    }

    // ===== Usa e Personalizza =====

    /// <summary>Set by "Personalizza…" (and by "Usa" on a template the creator cannot launch as is): the host closes the
    /// picker and opens the creator filled from this template, with <see cref="ParentForBuilder"/>.</summary>
    [ObservableProperty] private Guid? _customizeTemplateRequested;

    /// <summary>Un modello che questa versione non sa leggere (arrivato con «Unisci» da una più nuova) si vede, ma non si può usare.</summary>
    private bool HasSelectedTemplate() => Selected is { TemplateId: not null, IsReadable: true };
    private bool CanCustomizeSelected() => HasSelectedTemplate() && ShowsCustomize;

    /// <summary>"Usa questo modello": crea l'abitudine con un creatore nuovo caricato dal modello, senza mostrarlo. Se il creatore
    /// non la puo' creare cosi' com'e' (un'unita' o una scala che non c'e', una finestra mobile senza giorni), non tace:
    /// lo chiede aperto, come "Personalizza…", e la sua riga del perche' lo spiega. Un modello dell'utente puo' portare cio' che
    /// il creatore non conosce: superato lo stesso controllo, si ripete com'e'.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedTemplate))]
    private async Task UseSelectedAsync()
    {
        // ExecuteAsync non consulta CanExecute e un doppio clic (o Invio ripetuto) crea due volte: la guardia sta qui.
        if (Selected is not { TemplateId: { } id, IsReadable: true } option || _picking || CreatedHabitNodeId is not null
            || CustomizeTemplateRequested is not null) return;
        _picking = true;
        try
        {
            if (_builders is null || option.NodeType == NodeType.Group) { await PickCoreAsync(option); return; }
            var builder = await LoadedBuilderAsync(id).ConfigureAwait(true);
            if (!builder.CanLaunch) { CustomizeTemplateRequested = id; return; }
            if (option.IsCustom) { await PickCoreAsync(option); return; }
            await builder.LaunchCommand.ExecuteAsync(null).ConfigureAwait(true);
            CreatedHabitNodeId = builder.CreatedHabitNodeId;
        }
        finally { _picking = false; }
    }

    [RelayCommand(CanExecute = nameof(CanCustomizeSelected))]
    private void CustomizeSelected()
    {
        if (Selected is not { TemplateId: { } id, IsReadable: true } || !ShowsCustomize || _picking || CreatedHabitNodeId is not null) return;
        CustomizeTemplateRequested = id;
    }

    /// <summary>Renames a custom template, then reloads so both sections reflect the change.</summary>
    [RelayCommand]
    private async Task RenameCustomAsync((PickerOption Option, string NewName) args)
    {
        if (args.Option?.TemplateId is not { } id || !args.Option.IsCustom) return;
        if (string.IsNullOrWhiteSpace(args.NewName)) return;
        var name = args.NewName.Trim();
        await _templates.UpdateAsync(id, t => t.Name = name);
        await LoadAsync(ParentForBuilder);
    }

    /// <summary>Deletes a custom template, then reloads the "Your templates" section.</summary>
    [RelayCommand]
    private async Task DeleteCustomAsync(PickerOption option)
    {
        if (option?.TemplateId is not { } id || !option.IsCustom) return;
#pragma warning disable CA1863 // CompositeFormat caching not worth it for a once-per-click UI string
        var message = string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.HabitTemplatePicker_DeleteConfirm_Message, option.Name);
#pragma warning restore CA1863
        if (!await confirm.ConfirmAsync(Strings.HabitTemplatePicker_DeleteConfirm_Title, message, Strings.Confirm_Delete)) return;
        await _templates.DeleteAsync(id);
        await LoadAsync(ParentForBuilder);
    }

    [RelayCommand]
    private async Task PickAsync(PickerOption option)
    {
        // ExecuteAsync non consulta CanExecute e un doppio clic crea due volte: la guardia sta qui.
        if (option is null || _picking || CreatedHabitNodeId is not null) return;
        _picking = true;
        try { await PickCoreAsync(option); }
        finally { _picking = false; }
    }

    private bool _picking;

    private async Task PickCoreAsync(PickerOption option)
    {
        if (option.TemplateId is { } tid)
        {
            CreatedHabitNodeId = await _templates.InstantiateAsync(tid, option.ParentId);
            return;
        }
        if (option.NodeType == NodeType.Habit)
        {
            // "Build from scratch": don't create a node here — signal the host to open the builder.
            ParentForBuilder = option.ParentId;
            OpenBuilderRequested = true;
            return;
        }
        var draft = new HabitNode
        {
            ParentId = option.ParentId,
            NodeType = option.NodeType,
            HabitType = option.NodeType == NodeType.Habit ? HabitType.Action : null,
            Name = option.NodeType == NodeType.Habit ? Strings.Editor_Default_NewHabit : Strings.Editor_Default_NewGroup,
            Color = "#808080",
        };
        CreatedHabitNodeId = await _nodes.CreateAsync(draft);
    }
}

/// <summary>Una voce del selettore. <see cref="Color"/> e <see cref="TypeLine"/> servono alla scheda (§7.2: barra del colore,
/// "journal · più volte al giorno"); le voci senza modello li tengono al default.</summary>
public sealed record PickerOption(string Name, string Description, Guid? TemplateId, NodeType NodeType, Guid? ParentId,
    bool IsCustom = false, string Color = PickerOption.NeutralColor, string TypeLine = "", bool IsReadable = true)
{
    public const string NeutralColor = "#808080";
}

/// <summary>Il dettaglio della scheda scelta: come apparira' in Home (null per un gruppo), il tipo e cosa contiene.</summary>
public sealed record TemplateDetailViewModel(string Name, string Description, HomeRowPreviewModel? HomeRow, string TypeLine,
    IReadOnlyList<TemplateDetailRow> Contents);

/// <summary>Una riga di "Cosa contiene": "Cosa registri · Ore dormite (h), Qualità del sonno (1–5)".</summary>
public sealed record TemplateDetailRow(string Label, string Value);
