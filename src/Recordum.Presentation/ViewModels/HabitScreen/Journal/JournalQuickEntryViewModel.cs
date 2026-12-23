using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Recordum.Core;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Data.Backup;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.ViewModels.HabitScreen.Notes;
using Recordum.Core.Time;
using Recordum.Core.Text;

namespace Recordum.Presentation.ViewModels.HabitScreen.Journal;

/// <summary>Stato della scrittura della bozza locale (<c>diary.draft.&lt;id&gt;</c>).</summary>
public enum JournalDraftStatus
{
    Idle,
    Saving,
    Saved,
}

/// <summary>Composer "nota veloce" della colonna Diario (Onda 2.4, U7). Ogni salvataggio e' una
/// voce di diario vera — Nota(Diario) + Completion via IDiaryService — cosi' streak, heatmap e
/// cifra chiave funzionano senza semantica nuova. Le foto si importano (normalizzano) quando le scegli, cosi'
/// l'errore su un file si vede subito, e restano in memoria come <see cref="ImportedPhoto"/> fino a "Salva":
/// testo, riga Tag e foto viaggiano nella stessa transazione, e se fallisce non si perde niente.</summary>
public sealed partial class JournalQuickEntryViewModel : ObservableObject
{
    private const string ImageFileFilter =
        "Image files (*.jpg;*.jpeg;*.png;*.webp)|*.jpg;*.jpeg;*.png;*.webp";

    private readonly IDiaryService _diary;
    private readonly INoteService _notes;
    private readonly IAttachmentService _attachments;
    private readonly IPhotoImporter _photoImporter;
    private readonly ITagService _tags;
    private readonly IOpenFileDialog _dialog;
    private readonly IConfirmationDialog _confirm;
    private readonly IClock _clock;
    private readonly IAppSettingService _appSettings;
    private readonly ICameraCapture? _camera;

    private Guid _habitNodeId;
    private DateOnly _day;
    // Bumped by every ReloadEntriesAsync call; a call that finds itself superseded (a newer one
    // started while it was awaiting) bails instead of touching Entries — the CR18/CR19 class of guard,
    // needed here because SetDay fires ReloadEntriesAsync without awaiting it (I4).
    private int _reloadGeneration;
    private bool _suppressSurfaceNotifications;

    [ObservableProperty] private string _draft = string.Empty;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isSaving;
    [ObservableProperty] private JournalDraftStatus _draftStatus = JournalDraftStatus.Idle;

    private IReadOnlyList<string> _knownTags = [];
    private string _inlineText = string.Empty;
    private TagQuery? _inlineQuery;

    /// <summary>Foto scelte e gia' normalizzate, non ancora salvate.</summary>
    public ObservableCollection<ImportedPhoto> PendingPhotos { get; } = [];

    /// <summary>La riga Tag della voce nuova.</summary>
    public TagEditorViewModel PropertyTags { get; } = new();

    /// <summary>Tag esistenti proposti dal menu <c>#</c> mentre si scrive nel testo (vuoto = menu chiuso).</summary>
    [ObservableProperty] private IReadOnlyList<string> _inlineSuggestions = [];

    public ObservableCollection<JournalEntryRowViewModel> Entries { get; } = [];

    /// <summary>Fissata al caricamento: nel diario (gesto Diary) la voce nuova e quella in modifica si scrivono nello stesso
    /// editor e le immagini sono riferimenti nel testo; in nota veloce nulla cambia.</summary>
    public bool IsDiaryMode { get; private set; }

    /// <summary>La voce che sta nell'editor al posto della nuova (solo in modalita' diario).</summary>
    public JournalEntryRowViewModel? EditingEntry => IsDiaryMode ? EditingRow : null;

    public string? EditingBanner => EditingEntry is { } e
        ? Format(Strings.Diario_Editor_EditingBanner, e.TimeDisplay)
        : null;

    /// <summary>Il testo che l'editor sta scrivendo: in modalita' diario quello della voce in modifica se c'e', altrimenti <see cref="Draft"/>.</summary>
    public string ActiveText
    {
        get => EditingEntry?.EditDraft ?? Draft;
        set
        {
            if (EditingEntry is { } e) e.EditDraft = value ?? string.Empty;
            else Draft = value ?? string.Empty;
        }
    }

    /// <summary>«164 parole», in fondo alla pagina; null finché non c'è niente di scritto.</summary>
    public string? WordsText => DiaryText.WordCount(ActiveText) switch
    {
        0 => null,
        1 => Strings.Diary_Words_One,
        var n => Format(Strings.Diary_Words_Many, AmountText.Number(n)),
    };

    /// <summary>Il giorno a cui va ciò che si scrive, per esteso.</summary>
    public string DayLabel => DayText.Long(_day, Today());

    /// <summary>La voce (nuova o in modifica) è stata scritta davvero.</summary>
    public event EventHandler? EntrySaved;

    /// <summary>«Modifica» ha aperto una voce: si vuole scrivere lì. Non quando a riaprirla è la bozza, perché aprire una scheda
    /// non sposta il cursore.</summary>
    public event EventHandler? EditStarted;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e?.PropertyName == nameof(ActiveText)) OnPropertyChanged(nameof(WordsText));
        else if (e?.PropertyName == nameof(Day)) OnPropertyChanged(nameof(DayLabel));
    }

    /// <summary>La riga Tag dell'editor: quella della voce in modifica (diario) o della voce nuova.</summary>
    public TagEditorViewModel ActiveTags => EditingEntry?.EditTags ?? PropertyTags;

    /// <summary>Miniature delle foto in attesa e di quelle delle voci del giorno, per id (null = mancante), per l'editor.</summary>
    public IReadOnlyDictionary<Guid, byte[]?> PhotoThumbnails
    {
        get
        {
            var map = new Dictionary<Guid, byte[]?>();
            foreach (var p in PendingPhotos) map[p.Id] = p.Thumbnail;
            foreach (var row in Entries)
            {
                foreach (var p in row.AddedPhotos) map[p.Id] = p.Thumbnail;
                foreach (var a in row.Photos) map[a.Id] = a.Thumbnail;
            }
            return map;
        }
    }

    partial void OnDraftChanged(string value)
    {
        OnPropertyChanged(nameof(ActiveText));
        ScheduleDraftWrite();
    }

    private void OnActiveSurfaceChanged()
    {
        _inlineQuery = null;
        InlineSuggestions = [];
        OnPropertyChanged(nameof(EditingEntry));
        OnPropertyChanged(nameof(EditingBanner));
        OnPropertyChanged(nameof(ActiveText));
        OnPropertyChanged(nameof(ActiveTags));
        NotifyComposerCommands();
    }

    // F2d1-5: in nota veloce, con una voce in modifica il composer (Aggiungi foto, Salva) e' spento: agisce la riga.
    private bool ComposerEnabled => IsDiaryMode || EditingRow is null;

    private bool CanAddPhoto => ComposerEnabled && !IsInserting;

    private bool CanTakePhoto => ComposerEnabled && CanCapturePhoto && !IsInserting;

    private void NotifyComposerCommands()
    {
        AddPhotoCommand.NotifyCanExecuteChanged();
        TakePhotoCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsInsertingChanged(bool value) => NotifyComposerCommands();

    private void Watch(JournalEntryRowViewModel row)
    {
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(JournalEntryRowViewModel.IsEditing)) { OnActiveSurfaceChanged(); ScheduleDraftWrite(); }
            else if (e.PropertyName == nameof(JournalEntryRowViewModel.EditDraft)) { OnPropertyChanged(nameof(ActiveText)); ScheduleDraftWrite(); }
            else if (e.PropertyName == nameof(JournalEntryRowViewModel.EditTags))
            {
                OnPropertyChanged(nameof(ActiveTags));
                if (row.EditTags is { } et) et.Tags.CollectionChanged += (_, _) => ScheduleDraftWrite();
                ScheduleDraftWrite();
            }
        };
        row.Photos.CollectionChanged += (_, _) => OnPropertyChanged(nameof(PhotoThumbnails));
        row.AddedPhotos.CollectionChanged += (_, _) => OnPropertyChanged(nameof(PhotoThumbnails));
    }

    public JournalQuickEntryViewModel(
        IDiaryService diary,
        INoteService notes,
        IAttachmentService attachments,
        IPhotoImporter photoImporter,
        ITagService tags,
        IOpenFileDialog dialog,
        IConfirmationDialog confirm,
        IClock clock,
        IAppSettingService appSettings,
        ICameraCapture? camera = null)
    {
        ArgumentNullException.ThrowIfNull(diary);
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(attachments);
        ArgumentNullException.ThrowIfNull(photoImporter);
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(dialog);
        ArgumentNullException.ThrowIfNull(confirm);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(appSettings);
        _diary = diary;
        _notes = notes;
        _attachments = attachments;
        _photoImporter = photoImporter;
        _tags = tags;
        _dialog = dialog;
        _confirm = confirm;
        _clock = clock;
        _appSettings = appSettings;
        _camera = camera;
        PropertyTags.Tags.CollectionChanged += (_, _) => ScheduleDraftWrite();
        _day = Today();
        PendingPhotos.CollectionChanged += (_, _) => OnPropertyChanged(nameof(PhotoThumbnails));
        Entries.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(PhotoThumbnails));
            if (!_suppressSurfaceNotifications) OnActiveSurfaceChanged();
        };
    }

    private DateOnly Today() => _dayBoundary.Today(_clock);

    private DayBoundary _dayBoundary = DayBoundary.Utc;

    public async Task LoadAsync(HabitNode node, DayBoundary dayBoundary, bool isDiaryMode, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        // Prima si finisce la scrittura in volo (ancora del vecchio abito), poi si cambia abitudine: una
        // iterazione coalescente non deve mai scrivere il testo di A sotto la chiave di B.
        await FlushDraftAsync().ConfigureAwait(true);
        _habitNodeId = node.Id;
        IsDiaryMode = isDiaryMode;
        OnPropertyChanged(nameof(IsDiaryMode));
        NotifyComposerCommands();
        // Il confine arriva dallo screen: va impostato PRIMA di ri-derivare il giorno corrente,
        // altrimenti il composer si apre sul giorno che diceva il vecchio confine.
        _dayBoundary = dayBoundary;
        _day = Today();
        OnPropertyChanged(nameof(Day));
        _draftRestoring = true; // azzerare lo stato qui non e' una modifica dell'utente: non deve riscrivere la bozza
        try
        {
            Draft = string.Empty;
            ErrorMessage = null;
            PendingPhotos.Clear();
            PropertyTags.Tags.Clear();
            InlineSuggestions = [];
            DraftStatus = JournalDraftStatus.Idle;
        }
        finally { _draftRestoring = false; }
        await RefreshKnownTagsAsync(ct).ConfigureAwait(true);
        await ReloadEntriesAsync(ct).ConfigureAwait(true);
        await RestoreDraftAsync(ct).ConfigureAwait(true);
    }

    // ---- Bozza (decisione 3): ogni modifica la scrive in app_setting; LoadAsync la rilegge, mai la riscrive. ----

    private sealed record DraftDto(
        string? Text, List<string>? Tags, Guid? EditNoteId, string? EditText, List<string>? EditTags, string? Day = null);

    private static readonly JsonSerializerOptions DraftJson = new(JsonSerializerDefaults.Web); // camelCase: text, tags, editNoteId...

    private const string DayFormat = "yyyy-MM-dd";

    /// <summary>C'è qualcosa di scritto e non salvato: testo, tag o foto della voce nuova, o una voce in modifica con
    /// cambiamenti (una modifica aperta e intatta non conta: cambiando giorno si chiude senza perdere niente).</summary>
    public bool HasUnsavedWriting =>
        Draft.Length > 0 || PropertyTags.Tags.Count > 0 || PendingPhotos.Count > 0 || EditingRow is { HasChanges: true };

    private bool HasDraftContent => Draft.Length > 0 || PropertyTags.Tags.Count > 0 || EditingRow is not null;

    private string DraftKey => "diary.draft." + _habitNodeId.ToString("N");

    private bool _draftRestoring;
    private bool _draftWriting;
    private bool _draftDirty;
    private Task _draftTask = Task.CompletedTask;

    /// <summary>Attende la scrittura della bozza in volo (e quelle che si accodano). Per i test e per <see cref="LoadAsync"/>:
    /// la chiusura della tab non attende niente, la finestra di perdita e' una scrittura di pochi ms.</summary>
    public async Task FlushDraftAsync()
    {
        while (!_draftTask.IsCompleted) await _draftTask.ConfigureAwait(true);
    }

    private void ScheduleDraftWrite()
    {
        if (_draftRestoring || _habitNodeId == Guid.Empty) return;
        _draftDirty = true;
        DraftStatus = JournalDraftStatus.Saving;
        if (_draftWriting) return; // la scrittura in volo, finita, rilegge lo stato e riscrive
        _draftWriting = true;
        _draftTask = WriteDraftLoopAsync();
    }

    // Coalescente, senza timer: al piu' una scrittura in volo; a fine scrittura, se nel frattempo e' cambiato qualcosa, ancora.
    private async Task WriteDraftLoopAsync()
    {
        try
        {
            var lastSucceeded = false;
            var lastEmpty = true;
            while (_draftDirty)
            {
                _draftDirty = false;
                var key = DraftKey; // chiave e valore presi insieme, per questa scrittura
                var json = BuildDraftJson();
                lastEmpty = string.IsNullOrEmpty(json);
                try
                {
                    await _appSettings.SetAsync(key, json).AsTask().ConfigureAwait(true);
                    // Il messaggio di bozza sparisce alla prima scrittura riuscita; un errore di Salva non si nasconde.
                    if (ErrorMessage == Strings.Diario_Editor_DraftFailed) ErrorMessage = null;
                    lastSucceeded = true;
                }
#pragma warning disable CA1031 // un errore di scrittura non ferma l'editor: si mostra e il testo resta
                catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    System.Diagnostics.Debug.WriteLine($"JournalQuickEntryViewModel draft write failed: {ex}");
                    ErrorMessage = Strings.Diario_Editor_DraftFailed;
                    lastSucceeded = false;
                }
            }
            if (!_draftDirty)
                DraftStatus = lastSucceeded && !lastEmpty ? JournalDraftStatus.Saved : JournalDraftStatus.Idle;
        }
        finally { _draftWriting = false; }
    }

    private string BuildDraftJson()
    {
        var tags = PropertyTags.Tags.ToList();
        var edit = IsDiaryMode ? EditingRow : null;
        var editTags = edit?.EditTags?.Tags.ToList();
        // Il giorno che l'utente sta guardando: la bozza riapre su quello (F2d2-6).
        var dto = new DraftDto(Draft, tags, edit?.Id, edit?.EditDraft, editTags, _day.ToString(DayFormat, CultureInfo.InvariantCulture));
        // Niente da ricordare = stringa vuota.
        return Draft.Length == 0 && tags.Count == 0 && edit is null ? string.Empty : JsonSerializer.Serialize(dto, DraftJson);
    }

    private async Task RestoreDraftAsync(CancellationToken ct)
    {
        DraftDto? dto = null;
        string? raw = null;
        try { raw = await _appSettings.GetAsync(DraftKey, ct).ConfigureAwait(true); }
#pragma warning disable CA1031 // la lettura fallita non ferma l'apertura: si dice che la bozza non si e' potuta leggere
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"JournalQuickEntryViewModel draft read failed: {ex}");
            ErrorMessage = Strings.Diario_Editor_DraftReadFailed;
            return;
        }
        try { if (!string.IsNullOrEmpty(raw)) dto = JsonSerializer.Deserialize<DraftDto>(raw, DraftJson); }
        catch (JsonException ex) // valore illeggibile = nessuna bozza
        {
            System.Diagnostics.Debug.WriteLine($"JournalQuickEntryViewModel draft unreadable: {ex}");
        }
        if (dto is null) return;
        // La bozza riapre sul giorno in cui era stata scritta (senza "day" = versione vecchia: resta oggi), purche' non sia
        // nel futuro (il calendario non lo ammette) e ci sia qualcosa da ripristinare li': testo o tag della voce nuova, o
        // una modifica la cui voce e' fra quelle di quel giorno. _day si assegna senza SetDay: caricare non riscrive la bozza.
        if (DateOnly.TryParseExact(dto.Day, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var draftDay)
            && draftDay != _day && draftDay <= Today())
        {
            var previous = _day;
            _day = draftDay;
            await ReloadEntriesAsync(ct).ConfigureAwait(true);
            var hasNew = !string.IsNullOrEmpty(dto.Text) || dto.Tags is { Count: > 0 };
            var hasEdit = IsDiaryMode && dto.EditNoteId is { } eid && Entries.Any(r => r.Id == eid);
            if (!hasNew && !hasEdit)
            {
                _day = previous;
                await ReloadEntriesAsync(ct).ConfigureAwait(true);
            }
            else
            {
                OnPropertyChanged(nameof(Day));
            }
        }
        _draftRestoring = true;
        try
        {
            Draft = dto.Text ?? string.Empty;
            foreach (var t in dto.Tags ?? []) PropertyTags.Tags.Add(t);
            // La parte di modifica torna solo se la voce e' fra quelle del giorno caricato.
            if (IsDiaryMode && dto.EditNoteId is { } id && Entries.FirstOrDefault(r => r.Id == id) is { } row)
            {
                row.BeginEdit(_knownTags);
                row.EditDraft = dto.EditText ?? row.Text;
                row.EditTags?.Tags.Clear();
                foreach (var t in dto.EditTags ?? []) row.EditTags?.Tags.Add(t);
            }
            DraftStatus = HasDraftContent ? JournalDraftStatus.Saved : JournalDraftStatus.Idle;
        }
        finally { _draftRestoring = false; }
    }

    /// <summary>Il giorno delle voci mostrate (e su cui va una voce nuova).</summary>
    public DateOnly Day => _day;

    /// <summary>Prima di cambiare giorno (Ruling 6): una modifica aperta con cambiamenti chiede con la domanda di
    /// <see cref="BeginEditCommand"/> (decisione 5); "No" = il giorno resta. Durante "Inserisci immagine…" il giorno resta
    /// senza chiedere. Vero = si puo' cambiare: la modifica aperta e' scartata.</summary>
    public async Task<bool> ConfirmDayChangeAsync()
    {
        if (IsInserting) return false;
        if (EditingRow is { HasChanges: true } open)
        {
            var ok = await _confirm.ConfirmAsync(
                Strings.Diario_Editor_DiscardEdit_Title,
                Format(Strings.Diario_Editor_DiscardEdit_Message, open.TimeDisplay),
                Strings.Confirm_Discard).ConfigureAwait(true);
            if (!ok) return false;
        }
        CancelEdit();
        return true;
    }

    /// <summary>Allinea il composer al giorno selezionato nel calendario di Cronologia — e' cosi'
    /// che si registra la cena di ieri, senza un secondo selettore di data. Fire-and-forget (nessun
    /// caller ha un CancellationToken da propagare da un click calendario), quindi guardato: una
    /// reload che scopre di essere stata superata da una piu' recente si ritira invece di sovrascrivere
    /// Entries con un mix di due giorni (I4), e un fallimento si traccia invece di sparire nel nulla.</summary>
    public void SetDay(DateOnly day)
    {
        // Stesso giorno (clic sul giorno gia' selezionato, primo carico dopo il ripristino della bozza): niente
        // ricarica, o la riga in modifica sparisce e la prossima battuta scrive editNoteId:null (C1).
        if (day == _day) return;
        _day = day;
        OnPropertyChanged(nameof(Day));
        if (HasDraftContent) ScheduleDraftWrite(); // il giorno memorizzato segue quello che l'utente vede
        _ = ReloadEntriesGuardedAsync();
    }

    private async Task ReloadEntriesGuardedAsync()
    {
        try
        {
            await ReloadEntriesAsync(CancellationToken.None).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // fire-and-forget da SetDay: non c'e' nessun caller da cui propagare
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"JournalQuickEntryViewModel.ReloadEntriesAsync failed: {ex}");
        }
    }

    /// <summary>Rilegge le voci del giorno dopo un evento esterno (una voce cancellata dalla Cronologia). Una modifica
    /// aperta sopravvive alla ricarica senza riscrivere il testo dell'editor; se la sua voce non esiste piu' il testo non
    /// si perde: passa in coda alla bozza.</summary>
    public async Task RefreshEntriesAsync(CancellationToken ct = default)
    {
        var open = EditingRow;
        await ReloadEntriesAsync(ct, preserveEditing: open).ConfigureAwait(true);
        if (open is null || !open.IsEditing || Entries.Contains(open)) return;
        var editText = open.EditDraft;
        var editTags = open.EditTags?.Tags.ToList() ?? [];
        if (editText.Length > 0)
        {
            Draft = Draft.Length == 0 ? editText : Draft + "\n\n" + editText;
            foreach (var t in editTags.Where(t => !PropertyTags.Tags.Contains(t))) PropertyTags.Tags.Add(t);
        }
        else ScheduleDraftWrite(); // la voce e' sparita: la bozza non deve piu' puntare a lei
    }

    private async Task ReloadEntriesAsync(CancellationToken ct, JournalEntryRowViewModel? preserveEditing = null)
    {
        if (_habitNodeId == Guid.Empty) return;
        var generation = ++_reloadGeneration;
        // Capture the day this reload is FOR. Reading _day after the await would silently re-target a
        // superseded reload at whatever day is current by then — which also made the interleaving
        // regression test pass against the pre-guard code, since the late reload rebuilt the *new*
        // day's rows and looked correct (W24-R2).
        var day = _day;

        var all = await _notes.ListByHabitAsync(_habitNodeId, ct).ConfigureAwait(true);
        if (generation != _reloadGeneration) return; // superseded while awaiting the note list

        var ofDay = all
            .Where(n => n.Category == NoteCategory.Diario
                        && NoteAnchor.For(n, _dayBoundary) == day)
            .OrderByDescending(n => n.CreatedAt)
            .ToList();

        // Build the day's rows in a local first — Entries is only ever touched once, atomically,
        // by whichever reload turns out to still be current. Two overlapping SetDay calls used to
        // interleave through a shared Entries.Clear() (I4); this can't, because neither call's
        // partial state is ever visible to the other.
        var tagsByNote = await _diary.GetEntryTagsAsync(ofDay.Select(n => n.Id).ToList(), ct).ConfigureAwait(true);
        if (generation != _reloadGeneration) return; // superseded while awaiting the tags

        var rows = new List<JournalEntryRowViewModel>();
        foreach (var n in ofDay)
        {
            var row = new JournalEntryRowViewModel(
                n, tagsByNote.TryGetValue(n.Id, out var t) ? t : [], _clock);
            Watch(row);
            foreach (var a in await _attachments.ListByNoteAsync(n.Id, ct).ConfigureAwait(true))
                row.Photos.Add(new AttachmentViewModel(a, await _attachments.ReadThumbnailAsync(a.Id, ct).ConfigureAwait(true)));
            if (generation != _reloadGeneration) return; // superseded mid-build; drop this partial batch
            rows.Add(row);
        }

        if (generation != _reloadGeneration) return; // bail before ever touching Entries
        var keepOpen = preserveEditing is { IsEditing: true } && ReferenceEquals(preserveEditing, EditingRow);
        var preservedIndex = keepOpen ? rows.FindIndex(r => r.Id == preserveEditing!.Id) : -1;
        if (preservedIndex >= 0)
        {
            rows[preservedIndex] = preserveEditing!;
            _suppressSurfaceNotifications = true;
        }
        try
        {
            Entries.Clear();
            foreach (var row in rows) Entries.Add(row);
        }
        finally
        {
            _suppressSurfaceNotifications = false;
        }
    }

    // I nomi per il menu e per la riga Tag. Un elenco che non si legge non deve fermare la nota: niente suggerimenti.
    private async Task RefreshKnownTagsAsync(CancellationToken ct)
    {
        try
        {
            _knownTags = (await _tags.ListAsync(ct).ConfigureAwait(true)).Select(t => t.Name).ToList();
            PropertyTags.KnownNames = _knownTags;
        }
#pragma warning disable CA1031 // suggerimenti opzionali
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"JournalQuickEntryViewModel tag list failed: {ex}");
        }
    }

    /// <summary>Il testo o il cursore sono cambiati: aggiorna il menu <c>#</c>.</summary>
    public void UpdateInlineQuery(string text, int caret)
    {
        _inlineText = text ?? string.Empty;
        _inlineQuery = TagCompletion.Find(_inlineText, caret);
        if (_inlineQuery is not { } q) { InlineSuggestions = []; return; }
        var list = TagEditorViewModel.Match(_knownTags, q.Prefix, []).Select(n => "#" + n).ToList();
        // Come la riga Tag: un prefisso che non e' ancora un tag noto offre "Crea «…»" in coda.
        if (InlineTags.IsValidName(q.Prefix)
            && !_knownTags.Contains(q.Prefix, StringComparer.OrdinalIgnoreCase))
            list.Add(TagEditorViewModel.CreateLabel("#" + q.Prefix));
        InlineSuggestions = list;
    }

    /// <summary>L'utente sceglie un suggerimento del menu <c>#</c>: torna il testo e il cursore nuovi (la view li applica).</summary>
    public (string Text, int Caret) AcceptInlineSuggestion(string name)
    {
        if (_inlineQuery is not { } q) return (_inlineText, _inlineText.Length);
        // Le voci mostrano il '#' (spec §5.1); nel testo ne va uno solo, quello che c'e' gia'.
        if (name == TagEditorViewModel.CreateLabel("#" + q.Prefix)) name = q.Prefix;
        else if (name is ['#', ..]) name = name[1..];
        var result = TagCompletion.Apply(_inlineText, q, name);
        _inlineQuery = null;
        InlineSuggestions = [];
        return result;
    }

#pragma warning disable CA1863 // messaggi d'errore rari, non vale una CompositeFormat
    private static string Format(string template, string arg) => string.Format(CultureInfo.CurrentCulture, template, arg);
#pragma warning restore CA1863

    private JournalEntryRowViewModel? EditingRow => Entries.FirstOrDefault(r => r.IsEditing);

    /// <summary>Vero quando l'host offre una fotocamera disponibile per "Scatta".</summary>
    public bool CanCapturePhoto => _camera?.IsAvailable == true;

    [RelayCommand(CanExecute = nameof(CanAddPhoto))]
    public Task AddPhotoAsync(CancellationToken ct)
    {
        if (!CanAddPhoto) return Task.CompletedTask; // ExecuteAsync non consulta CanExecute
        return AcquireAndAppendInDiaryAsync(ImportChosenPhotosAsync, ct);
    }

    [RelayCommand(CanExecute = nameof(CanTakePhoto))]
    public Task TakePhotoAsync(CancellationToken ct)
    {
        if (!CanTakePhoto) return Task.CompletedTask; // ExecuteAsync non consulta CanExecute
        // Lo scatto dura quanto l'utente resta nella fotocamera: giorno, Modifica e Annulla aspettano, cosi' la foto
        // arriva alla superficie da cui e' partita.
        return AcquireAndAppendInDiaryAsync(CaptureAndImportAsync, ct);
    }

    private async Task AcquireAndAppendInDiaryAsync(
        Func<CancellationToken, Task<List<ImportedPhoto>>> acquire, CancellationToken ct)
    {
        var photos = await AcquireWhileInsertingAsync(acquire, ct).ConfigureAwait(true);
        // In modalita' diario una foto vale solo col riferimento nel testo (Save scarta le altre): senza cursore va in coda.
        if (IsDiaryMode && photos.Count > 0) ActiveText = AppendPhotoRefs(ActiveText, photos);
    }

    private async Task<List<ImportedPhoto>> AcquireWhileInsertingAsync(
        Func<CancellationToken, Task<List<ImportedPhoto>>> acquire, CancellationToken ct)
    {
        IsInserting = true; // Save non parte mentre lo scatto/import e' in corso (come AddPhotoCommand.IsRunning)
        try { return await acquire(ct).ConfigureAwait(true); }
        finally { IsInserting = false; }
    }

    private static string AppendPhotoRefs(string? text, IEnumerable<ImportedPhoto> photos)
    {
        var sb = new System.Text.StringBuilder(text ?? string.Empty);
        if (sb.Length > 0 && sb[^1] != '\n') sb.Append('\n');
        foreach (var p in photos) sb.Append(PhotoRefs.Format(p.Id, p.Filename)).Append('\n');
        return sb.ToString();
    }

    /// <summary>"Inserisci immagine…" e' in corso (dialogo e import): Salva, Modifica, Annulla e il cambio di giorno
    /// aspettano, cosi' la superficie che riceve le foto e' quella che ricevera' i riferimenti.</summary>
    [ObservableProperty] private bool _isInserting;

    /// <summary>Sceglie i file, li importa e li aggiunge alla voce attiva (quella in modifica, altrimenti il composer).
    /// Torna le foto entrate; gli errori per file vanno in <see cref="ErrorMessage"/>.</summary>
    private async Task<List<ImportedPhoto>> ImportChosenPhotosAsync(CancellationToken ct)
    {
        // Mai durante un salvataggio: le foto scelte nel frattempo non finirebbero nella transazione e il successo le svuoterebbe.
        if (IsSaving) return [];
        var paths = await _dialog.PromptMultipleAsync(ImageFileFilter).ConfigureAwait(true);
        return await ImportFilesAsync(paths, ct).ConfigureAwait(true);
    }

    /// <summary>Scatta con la fotocamera, importa la copia temporanea e la cancella sempre in <c>finally</c>.</summary>
    private async Task<List<ImportedPhoto>> CaptureAndImportAsync(CancellationToken ct)
    {
        if (IsSaving || !CanCapturePhoto) return [];
        var result = await _camera!.CaptureAsync(ct).ConfigureAwait(true);
        if (result.Status == CameraCaptureStatus.Captured && result.TempFilePath is { } path)
        {
            try { return await ImportFilesAsync([path], ct).ConfigureAwait(true); }
            finally { SecureWipe.DeleteFile(path); }
        }
        if (result.Status is CameraCaptureStatus.Failed or CameraCaptureStatus.Unavailable)
            ErrorMessage = Strings.Diario_QuickEntry_Error_CameraFailed;
        return [];
    }

    private async Task<List<ImportedPhoto>> ImportFilesAsync(IEnumerable<string> paths, CancellationToken ct)
    {
        var imported = new List<ImportedPhoto>();
        // Durante una modifica le foto vanno alla voce che si sta modificando, non al composer.
        ObservableCollection<ImportedPhoto> target = EditingRow?.AddedPhotos ?? PendingPhotos;
        var errors = new List<string>();
        foreach (var path in paths)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var photo = await _photoImporter.ImportAsync(path, ct).ConfigureAwait(true);
                target.Add(photo);
                imported.Add(photo);
            }
            catch (PhotoImportException ex)
            {
                errors.Add(Format(ex.Reason switch
                {
                    PhotoImportFailure.Unsupported => Strings.Diario_QuickEntry_Error_PhotoUnsupported,
                    PhotoImportFailure.TooLarge => Strings.Diario_QuickEntry_Error_PhotoTooLarge,
                    PhotoImportFailure.TooManyPixels => Strings.Diario_QuickEntry_Error_PhotoTooManyPixels,
                    _ => Strings.Diario_QuickEntry_Error_PhotoUnreadable,
                }, ex.Filename));
            }
#pragma warning disable CA1031 // un file illeggibile non deve fermare le altre foto della stessa scelta
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                errors.Add(Format(Strings.Diario_QuickEntry_Error_PhotoUnreadable, path[(path.LastIndexOfAny(['\\', '/']) + 1)..]));
            }
        }
        ErrorMessage = errors.Count == 0 ? null : string.Join(Environment.NewLine, errors);
        return imported;
    }

    /// <summary>"Inserisci immagine…": sceglie e importa i file (stesso dialogo e stessi errori di <see cref="AddPhotoCommand"/>) e
    /// mette al cursore una riga di riferimento per foto. Torna il testo e il cursore nuovi (dopo i riferimenti, a inizio riga),
    /// o null se nessuna foto e' entrata.</summary>
    public Task<(string Text, int Caret)?> InsertPhotosAsync(string text, int caret, CancellationToken ct)
        => InsertImportedAsync(text, caret, ImportChosenPhotosAsync, ct);

    /// <summary>Gemello di <see cref="InsertPhotosAsync"/> per la fotocamera: scatta, importa, cancella il file temporaneo
    /// e mette al cursore la riga di riferimento. Torna null se annullato, non disponibile o fallito.</summary>
    public Task<(string Text, int Caret)?> CapturePhotoAsync(string text, int caret, CancellationToken ct)
        => InsertImportedAsync(text, caret, CaptureAndImportAsync, ct);

    private async Task<(string Text, int Caret)?> InsertImportedAsync(
        string text, int caret, Func<CancellationToken, Task<List<ImportedPhoto>>> acquire, CancellationToken ct)
    {
        if (IsInserting) return null;
        var photos = await AcquireWhileInsertingAsync(acquire, ct).ConfigureAwait(true);
        if (photos.Count == 0) return null;
        return InsertReferenceLines(text, caret, BuildReferenceLines(photos));
    }

    private static string BuildReferenceLines(IEnumerable<ImportedPhoto> photos)
    {
        var refs = new System.Text.StringBuilder();
        foreach (var p in photos) refs.Append(PhotoRefs.Format(p.Id, p.Filename)).Append('\n');
        return refs.ToString();
    }

    /// <summary>Mette <paramref name="refs"/> (righe di riferimento, ciascuna col suo a capo) al cursore, in una riga a se'.
    /// Torna il testo e il cursore dopo i riferimenti.</summary>
    public static (string Text, int Caret) InsertReferenceLines(string? text, int caret, string refs)
    {
        ArgumentNullException.ThrowIfNull(refs);
        text ??= string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);
        if (caret > 0 && text[caret - 1] != '\n') refs = "\n" + refs;
        return (text.Insert(caret, refs), caret + refs.Length);
    }

    /// <summary>"Aggiungi foto" della riga in modifica (nota veloce): le foto vanno alla voce, non al composer.</summary>
    [RelayCommand]
    private async Task AddEditPhotoAsync(CancellationToken ct)
    {
        if (EditingRow is null || IsInserting) return;
        await AcquireWhileInsertingAsync(ImportChosenPhotosAsync, ct).ConfigureAwait(true);
    }

    [RelayCommand]
    private void RemovePendingPhoto(ImportedPhoto? photo)
    {
        if (photo is null) return;
        PendingPhotos.Remove(photo);
        EditingRow?.AddedPhotos.Remove(photo);
    }

    /// <summary>Toglie, in modifica, una foto gia' salvata: sparisce davvero solo con "Salva".</summary>
    [RelayCommand]
    private void RemoveEditPhoto(AttachmentViewModel? photo)
    {
        if (photo is not null) EditingRow?.RemovePhoto(photo);
    }

    [RelayCommand]
    private async Task BeginEditAsync(JournalEntryRowViewModel? row)
    {
        if (row is null || IsInserting) return;
        // Cambiare voce con modifiche aperte chiede prima di scartarle (in tutte e due le modalita').
        if (EditingRow is { } open && open != row && open.HasChanges)
        {
            var ok = await _confirm.ConfirmAsync(
                Strings.Diario_Editor_DiscardEdit_Title,
                Format(Strings.Diario_Editor_DiscardEdit_Message, open.TimeDisplay),
                Strings.Confirm_Discard).ConfigureAwait(true);
            if (!ok) return;
        }
        CancelEdit();
        row.BeginEdit(_knownTags);
        EditStarted?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CancelEdit()
    {
        if (IsInserting) return;
        foreach (var r in Entries.Where(r => r.IsEditing)) r.CancelEdit();
    }

    /// <summary>Toglie dal testo i riferimenti a foto che non sono fra <paramref name="validIds"/> (ne' in attesa ne' allegate).</summary>
    private static string StripUnknownRefs(string text, IEnumerable<Guid> validIds)
    {
        var valid = validIds.ToHashSet();
        var sb = new System.Text.StringBuilder(text);
        foreach (var r in PhotoRefs.Find(text).Reverse().Where(r => !valid.Contains(r.Id)))
        {
            var end = r.Start + r.Length;
            var lineStart = r.Start == 0 ? 0 : text.LastIndexOf('\n', r.Start - 1) + 1;
            var nl = text.IndexOf('\n', end);
            var lineEnd = nl < 0 ? text.Length : nl;
            if (string.IsNullOrWhiteSpace(text[lineStart..r.Start]) && string.IsNullOrWhiteSpace(text[end..lineEnd]))
            {
                // Il riferimento era l'unico contenuto della riga: via la riga, non resta un buco.
                if (nl >= 0) sb.Remove(lineStart, nl + 1 - lineStart);
                else sb.Remove(Math.Max(lineStart - 1, 0), lineEnd - Math.Max(lineStart - 1, 0));
            }
            else sb.Remove(r.Start, r.Length);
        }
        return sb.ToString().Trim();
    }

    /// <summary>Salva dal composer (nota veloce) e torna <c>true</c> solo se la voce e' stata davvero scritta.</summary>
    public Task<bool> TrySaveAsync(CancellationToken ct = default) =>
        ComposerEnabled ? SaveCoreAsync(ct) : Task.FromResult(false);

    [RelayCommand(CanExecute = nameof(ComposerEnabled))]
    private async Task Save(CancellationToken ct)
    {
        if (!ComposerEnabled) return; // ExecuteAsync non consulta CanExecute
        await SaveCoreAsync(ct).ConfigureAwait(true);
    }

    /// <summary>"Salva" della riga in modifica (nota veloce): stessa logica di <see cref="SaveCommand"/>, che li' e' spento.</summary>
    [RelayCommand]
    private async Task SaveEdit(CancellationToken ct)
    {
        if (EditingRow is null) return;
        await SaveCoreAsync(ct).ConfigureAwait(true);
    }

    private async Task<bool> SaveCoreAsync(CancellationToken ct)
    {
        // Salvare mentre una scelta di foto e' in corso perderebbe quelle che arrivano dopo lo snapshot.
        if (_habitNodeId == Guid.Empty || IsSaving || IsInserting || AddPhotoCommand.IsRunning || AddEditPhotoCommand.IsRunning || TakePhotoCommand.IsRunning)
            return false;
        ErrorMessage = null;

        // Una modifica in riga in corso vince sul composer: e' l'azione che l'utente sta guardando.
        if (EditingRow is { } editing)
        {
            var editText = editing.EditDraft?.Trim() ?? string.Empty;
            var kept = editing.Photos.Select(p => p.Id).ToList();
            var added = editing.AddedPhotos.ToList();
            var removed = editing.RemovedPhotoIds.ToList();
            if (IsDiaryMode)
            {
                // Decisione 6: si tolgono solo le foto il cui riferimento c'era all'inizio della modifica e ora non c'e' piu';
                // quelle nate senza riferimento (nota veloce) restano. Entrano solo le nuove con il riferimento nel testo.
                var before = JournalEntryRowViewModel.ReferencedIds(editing.Text);
                var now = JournalEntryRowViewModel.ReferencedIds(editing.EditDraft);
                var dropped = kept.Where(id => before.Contains(id) && !now.Contains(id)).ToList();
                removed.AddRange(dropped);
                kept.RemoveAll(dropped.Contains);
                added = added.Where(p => now.Contains(p.Id)).ToList();
            }
            editText = StripUnknownRefs(editText, [.. kept, .. added.Select(p => p.Id)]);
            if (editText.Length == 0 && kept.Count + added.Count == 0)
            {
                // Stessa regola del composer piu' sotto: una voce non puo' restare senza testo ne' foto.
                ErrorMessage = Strings.Diario_QuickEntry_Error_Empty;
                return false;
            }
            IsSaving = true;
            try
            {
                var edit = new DiaryEntryEdit(
                    editText, editing.EditTags?.Tags.ToList() ?? [], added, removed);
                await _diary.EditEntryAsync(editing.Id, edit, ct).ConfigureAwait(true);
                editing.Text = editText;
                editing.IsEditing = false;
                await RefreshKnownTagsAsync(ct).ConfigureAwait(true);
                await ReloadEntriesAsync(ct).ConfigureAwait(true);
                EntrySaved?.Invoke(this, EventArgs.Empty);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine($"JournalQuickEntryViewModel edit save failed: {ex}");
                ErrorMessage = Strings.Diario_QuickEntry_Error_SaveFailed; // la modifica resta aperta, con tutto quello che c'era
                return false;
            }
            finally
            {
                IsSaving = false;
            }
        }

        var text = Draft?.Trim() ?? string.Empty;
        var photos = PendingPhotos.ToList();
        if (IsDiaryMode)
        {
            // Entrano solo le foto con il riferimento ancora nel testo.
            var now = JournalEntryRowViewModel.ReferencedIds(text);
            photos = photos.Where(p => now.Contains(p.Id)).ToList();
        }
        // I riferimenti a id sconosciuti si tolgono in entrambe le modalita' (M2); in nota veloce le foto senza riferimento restano.
        text = StripUnknownRefs(text, photos.Select(p => p.Id));
        if (text.Length == 0 && photos.Count == 0)
        {
            ErrorMessage = Strings.Diario_QuickEntry_Error_Empty;
            return false;
        }

        IsSaving = true;
        try
        {
            var draft = new DiaryEntryDraft(text, PropertyTags.Tags.ToList(), photos);
            await _diary.SaveEntryAsync(_habitNodeId, _day, draft, ct).ConfigureAwait(true);

            // Solo dopo il successo si svuota: un salvataggio che fallisce non toglie niente all'utente.
            Draft = string.Empty;
            PendingPhotos.Clear();
            PropertyTags.Tags.Clear();
            InlineSuggestions = [];
            await RefreshKnownTagsAsync(ct).ConfigureAwait(true);
            await ReloadEntriesAsync(ct).ConfigureAwait(true);
            EntrySaved?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"JournalQuickEntryViewModel save failed: {ex}");
            ErrorMessage = Strings.Diario_QuickEntry_Error_SaveFailed;
            return false;
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private async Task Delete(JournalEntryRowViewModel? row, CancellationToken ct)
    {
        if (row is null) return;
        var ok = await _confirm.ConfirmAsync(
            Strings.Diario_QuickEntry_DeleteConfirm_Title,
            Strings.Diario_QuickEntry_DeleteConfirm_Message,
            Strings.Confirm_Delete).ConfigureAwait(true);
        if (!ok) return;
        await _diary.DeleteEntryAsync(row.Id, ct).ConfigureAwait(true);
        Entries.Remove(row);
    }
}
