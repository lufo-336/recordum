# TEL5-16 — la nota a tutto schermo sul telefono (mockup A)

**Obiettivo.** Sul telefono la scheda «Note» della pagina abitudine mostra solo l'elenco; toccare una nota o «+ Nuova
nota» apre una pagina a tutto schermo (come `PhoneDiaryPage`): testo che riempie lo schermo, strumenti sopra la tastiera,
← che torna all'elenco salvando. Oggi la colonna del computer (`NotesColumnView`) dà all'editor ~150 px, che con la
tastiera aperta diventano zero.

**Architettura.**
- `PhoneNotesSectionView` (nuova, solo elenco) prende il posto di `NotesColumnView` nella sezione Note di `PhoneHabitView`.
- Un tocco alza `NoteRequested`, che risale `PhoneHabitView` → `PhoneHabitPage` → `PhoneShell` (stesso percorso di
  `DiaryRequested`).
- `PhoneShell.PushNoteAsync` spinge `PhoneNotePage` su Oggi riusando il `NotesViewModel` già carico della pagina
  abitudine (niente scope nuovo).
- La pagina parla solo col `NotesViewModel` esistente. **Nessun cambiamento a Presentation**: `SavePending()` salva o
  scarta la nota vuota (già fatto in `47374387`).

**Vincoli globali.**
- `CLAUDE.md` del repo: `InitializeComponent()`, mai `AvaloniaXamlLoader.Load`; `x:DataType` su ogni view e template;
  binding compilati; `TreatWarningsAsErrors`.
- Stringhe solo in `Strings.resx` + `Strings.it.resx` + accessor in `src/Recordum.Presentation/Resources/Strings.Designer.cs`.
  Il Designer si modifica **solo via shell** (python o sed): un hook blocca Edit/Write sui `*.Designer.cs`.
- Icone Lucide già presenti come risorse (`Icon.X`, `Icon.Plus`, `Icon.Trash2`, `Icon.Image`, `Icon.ChevronRight`,
  `Icon.History` se esiste, altrimenti testo). Niente emoji.
- Il computer non cambia: `NotesColumnView` resta com'è e resta usata dal desktop.

## File

| File | Cosa |
|---|---|
| `src/Recordum.UI/Phone/PhoneNotesSectionView.axaml(.cs)` | nuovo: elenco + «+ Nuova nota» |
| `src/Recordum.UI/Phone/PhoneNotePage.axaml(.cs)` | nuovo: la nota a tutto schermo |
| `src/Recordum.UI/Phone/PhoneHabitView.axaml.cs` | sezione Note → nuova vista; evento `NoteRequested` |
| `src/Recordum.UI/Phone/PhoneHabitPage.cs` | inoltra `NoteRequested` |
| `src/Recordum.UI/Phone/PhoneShell.axaml.cs` | `PushNoteAsync`, chiusura, Indietro, barra delle schede, rilascio |
| `src/Recordum.Presentation/Resources/Strings.resx`, `Strings.it.resx`, `Strings.Designer.cs` | 2 chiavi nuove |
| `tests/Recordum.UI.Tests/Phone/PhoneNotePageTests.cs` | nuovo |

## Task 1 — Stringhe

Due chiavi nuove, nel blocco delle altre `Phone.Diary.*` (stesso formato di nome: punto nel `.resx`, trattino basso
nell'accessor, accessor `public static string X => Get("…");` accanto a `Phone_Diary_Placeholder`):

| Chiave | Inglese | Italiano |
|---|---|---|
| `Phone.Note.Placeholder` | Write your note… | Scrivi la nota… |
| `Phone.Note.Back` | Back to notes | Torna alle note |

Il resto si riusa: `Notes.Column.New`, `Notes.Save`, `Notes.History`, `Notes.Delete`, `Notes.ConfirmDelete`,
`Notes.Confirm`, `Notes.Cancel`, `Notes.Column.AddPhoto`, `Notes.Column.Back`, `Notes.History.Restore`,
`Notes.Lightbox.*`, `Notes.Attachments.Delete`, `Notes.EmptyHint`.

## Task 2 — `PhoneNotesSectionView` (solo elenco)

`UserControl`, `x:DataType="vm:NotesViewModel"` (namespace `Recordum.Presentation.ViewModels.HabitScreen.Notes`).

**Contenuto.**
- **In alto** un pulsante a tutta larghezza `x:Name="NewNoteButton"`, `MinHeight` 44, icona `Icon.Plus` + testo
  `Notes_Column_New`. Visibile solo se `!IsReadOnlyLegacy`.
- **Sotto** un `ItemsControl` `x:Name="NotesList"` (non `ListBox`: niente selezione evidenziata, si tocca e si apre) su
  `Notes`. Ogni riga è un `Button` `Classes="note-row"`, a tutta larghezza, `MinHeight` 56, allineata a sinistra, con:
  - una riga meta: `AnchorDateDisplay` · `CreatedAtTimeDisplay`, piccola e attenuata;
  - il riassunto `Summary` in serif (`Font.Serif`), una riga con ellissi.
- **Divisori** fra le righe: bordo sottile in basso, `Brush.Border`.
- **Senza note** un `TextBlock` `x:Name="EmptyHint"` con `Notes_EmptyHint` (visibile quando `Notes.Count` è 0).
- Margini 12 ai lati; lo scorrimento lo dà già il contenitore della pagina abitudine (non aggiungere un `ScrollViewer`
  se `PhoneHabitView` mette già la sezione in uno: controllare come è ospitata `CronologiaColumnView`).

**Comportamento** (code-behind).
- Evento pubblico `NoteRequested` (`EventHandler`).
- Tocco su una riga: `SelectedNote` = la riga, poi `NoteRequested`.
- Tocco su «Nuova nota»: `await NewCommand.ExecuteAsync(null)`; se poi `SelectedNote` non è null, `NoteRequested`.
- Per collegare il tocco delle righe usare un unico `AddHandler(Button.ClickEvent, …)` sull'`ItemsControl`, leggendo il
  `DataContext` del bottone come `NoteRowViewModel` (stesso schema di `TagSuggestions` in `PhoneDiaryPage`).
- Stili delle righe: sfondo trasparente, `pointerover`/`pressed` su `Brush.Surface` (copiare lo schema di
  `Button.tag-suggestion` di `PhoneDiaryPage`), testo `Brush.Text`.

## Task 3 — `PhoneNotePage` (la nota a tutto schermo)

`ContentPage`, `x:DataType="vm:NotesViewModel"`, `Background` `Brush.Background`. Struttura e stili da copiare da
`PhoneDiaryPage.axaml`: stessa intestazione, stesso `TextBox#EditorBox` trasparente, stessa barra `toolbar-btn` in fondo.

**Costruttore** `PhoneNotePage(NotesViewModel notes, string title)`, più il costruttore vuoto per il designer.
- `NavigationPage.SetHasNavigationBar(this, false)`; `DataContext = notes`.
- `TitleText` = `title`; `EditorBox.PlaceholderText` = `Phone_Note_Placeholder`.

**Intestazione** (`DockPanel.Dock="Top"`, come nel diario):

| Elemento | Nome | Contenuto e azione |
|---|---|---|
| Pulsante indietro | `BackButton` | 40×40, icona `Icon.ChevronRight` girata (`scaleX(-1)`, come `HistoryBackButton` della colonna). `AutomationProperties.Name` = `Phone_Note_Back`. Il tocco chiude la pagina (vedi «Chiusura»). |
| Titolo | `TitleText` | nome dell'abitudine |
| Sottotitolo | `SubtitleText` | `SelectedNote.AnchorDateDisplay` · `SelectedNote.CreatedAtTimeDisplay`, aggiornato quando cambia `SelectedNote` |
| Salva | `SaveButton` | stile inchiostro del diario; `Command` = `SaveCommand` (si spegne da solo quando non ci sono modifiche) |

**Corpo.** `TextBox` `x:Name="EditorBox"`, che riempie lo spazio, con le stesse proprietà del diario (`AcceptsReturn`,
`Wrap`, serif 16, padding 18,8,18,16, stili trasparenti). `AutomationProperties.Name` = `Phone_Note_Placeholder`.

**Sincronizzazione del testo**, senza riscrittura riflessa (il compositore IME di Android si rompe se si riassegna
`Text` mentre si scrive):
- vista → VM: a ogni cambio di `EditorBox.Text` si assegna `EditorMarkdown`, con un flag `_syncingFromView` acceso
  durante l'assegnazione;
- VM → vista: su `PropertyChanged` di `EditorMarkdown` (o di `SelectedNote`), se il flag è spento e il testo differisce,
  si assegna `EditorBox.Text` e si mette il cursore in fondo;
- all'apertura il testo iniziale è `EditorMarkdown`.

**In fondo** (`DockPanel.Dock="Bottom"`), dall'alto in basso:
1. **Striscia delle foto** `x:Name="AttachmentsStrip"`, visibile solo se `Attachments.Count` > 0.
   - Contenuto: `ScrollViewer` orizzontale con un `ItemsControl` su `Attachments`. Il `DataTemplate` è copiato da quello
     della colonna (`ThumbnailButton` → `OpenLightboxCommand`, `RemoveAttachmentButton` → `DeleteAttachmentCommand`),
     con miniature 56×56.
   - Nei binding `$parent[...]` il tipo diventa `phone:PhoneNotePage`.
2. **Barra** `x:Name="ToolbarBar"`, `UniformGrid` a una riga, `MinHeight` 44, classi `toolbar-btn`:
   - `AddPhotoButton`: icona `Icon.Image`, nome `Notes_Column_AddPhoto`, `AddAttachmentCommand`.
   - `HistoryButton`: testo `Notes_History`, `ShowHistoryCommand` con parametro `SelectedNote`.
   - `DeleteButton`: icona `Icon.Trash2`, nome `Notes_Delete`, `RequestDeleteCommand`.
   - Tutti `Focusable="False"`, come nel diario, così toccarli non chiude la tastiera.
3. **Riga di conferma** `x:Name="ConfirmDeleteRow"`, al posto della barra quando `IsConfirmingDelete`:
   - testo `Notes_ConfirmDelete`;
   - `ConfirmDeleteButton` (`Notes_Confirm`);
   - `CancelDeleteButton` (`Notes_Cancel`, `CancelDeleteCommand`);
   - `MinHeight` 44. La barra si nasconde quando la riga è visibile.

**Sopra tutto** (stessa cella, `Panel` esterno), due livelli copiati dalla colonna:
- `HistoryPane` (visibile con `IsShowingHistory`): `HistoryBackButton`, `VersionsList`, `RestoreButton`,
  `VersionPreview` (`c:DiaryEditor IsReadOnly`). Sfondo `Brush.Background`.
- `Lightbox` (visibile con `IsLightboxOpen`): identico a quello della colonna.

**Eliminare.** `ConfirmDeleteButton` non usa direttamente `ConfirmDeleteCommand`: il code-behind
1. accende `_deleting`;
2. esegue `await ConfirmDeleteCommand.ExecuteAsync(null)`;
3. alza `CloseRequested`.

Il VM dopo l'eliminazione seleziona la nota successiva: la pagina non deve mostrarla, si chiude.

**Indietro interno.** Metodo pubblico `bool HandleBack()`, che si ferma al primo caso vero:

| Stato | Azione | Ritorna |
|---|---|---|
| `IsLightboxOpen` | `CloseLightboxCommand` | `true` |
| `IsShowingHistory` | `HideHistoryCommand` | `true` |
| `IsConfirmingDelete` | `CancelDeleteCommand` | `true` |
| nessuno dei tre | niente | `false` |

**Chiusura.**
- Evento `CloseRequested`, alzato da `BackButton`.
- Metodo `void PrepareClose()`, chiamato dalla cornice prima del Pop:
  - se non `_deleting`, chiama `SavePending()` del VM (salva il testo, o scarta la nota vuota);
  - poi chiude visore, versioni e conferma, se aperti;
  - idempotente (flag `_closed`).
- Dopo un'eliminazione la nota rimasta selezionata non è sporca, quindi `SavePending` non farebbe danni. Il flag
  `_deleting` lo evita comunque.

**Focus.** All'apertura (`OnAttachedToVisualTree`, `DispatcherPriority.Loaded`) il focus va su `EditorBox` **solo se la
nota è vuota**, cioè nuova; una nota esistente si apre in lettura, senza tastiera, finché non si tocca il testo.

**Pulizia.** `Dispose()` stacca le sottoscrizioni a `PropertyChanged` del VM e mette `DataContext = null`. La pagina
**non** possiede il VM: niente scope da chiudere.

## Task 4 — Collegamenti in `PhoneHabitView` e `PhoneHabitPage`

**`PhoneHabitView`**:
- in `BuildSectionView`, il caso `PhoneSection.Note` costruisce `PhoneNotesSectionView { DataContext = vm.Notes }` e ne
  aggancia `NoteRequested` a un nuovo evento pubblico `NoteRequested` (`EventHandler`) della vista;
- i quattro controlli `SectionHost.Child is NotesColumnView` (righe ~123, 139, 183, 325) diventano
  `is PhoneNotesSectionView`;
- togliere lo `using` di `Recordum.UI.Views.HabitScreen.Notes` se non serve più.

**`PhoneHabitPage`**: evento `NoteRequested` inoltrato come `DiaryRequested`: aggancio nel costruttore, sgancio in
`Dispose`, sender = la pagina.

## Task 5 — `PhoneShell`

Sullo schema del diario (`_pushedDiaryPages`, `IsDiaryAlive`, `PushDiaryAsync(SubjectScreen …)`,
`CloseDiaryAndLogAsync`, `Release`, `ReleaseMissing`, `Dispose`):

- **Elenco e controllo.** Campo `_pushedNotePages` (`List<PhoneNotePage>`) e `IsNoteAlive`.
- **Apertura.** In `PushAsync` della pagina abitudine (dove si aggancia `DiaryRequested`) agganciare `NoteRequested` a
  `OnHabitNoteRequested`, che chiama `PushNoteAsync(page.Subject)`. Lo sgancio va in tutti i punti dove oggi si sgancia
  `DiaryRequested`.
- **`public async Task<PhoneNotePage?> PushNoteAsync(SubjectScreen subject)`**:
  - stesse guardie del diario: Oggi selezionato, niente navigazione in corso, se in cima c'è già una `PhoneNotePage` la
    restituisce;
  - crea `new PhoneNotePage(subject.Screen.Notes, subject.Screen.Name)`, aggancia `CloseRequested` e fa `Today.PushAsync`;
  - in caso di eccezione rilascia la pagina.
- **Chiusura.** `CloseNoteAndLogAsync(PhoneNotePage)`:
  1. `PrepareClose()`;
  2. `WaitForTodayIdleAsync()`;
  3. Pop se è in cima, oppure `RemovePage`;
  4. `Release`.
  Gli errori vanno a `CrashLogger.Log("PhoneShell.CloseNote", ex)`.
- **`HandleBack`.** Prima del ramo `StackDepth > 1`, se `nav.CurrentPage is PhoneNotePage note`:
  - se `note.HandleBack()` è vero, ritorna `true`;
  - altrimenti lancia `CloseNoteAndLogAsync(note)` e ritorna `true`.
- **Barra delle schede.** Nel calcolo di `diaryOnTop` (riga ~541) anche `PhoneNotePage` in cima la nasconde. Il nome
  diventa `fullScreenOnTop`. Controllare che l'aggiornamento parta anche al Push/Pop della nota: lo fa
  `OnTodayPropertyChanged`, verificare.
- **Rilascio.** `Release`, `ReleaseMissing` e `Dispose` trattano `PhoneNotePage` come il diario: sgancio di
  `CloseRequested`, `Dispose`.

## Task 6 — Test (`tests/Recordum.UI.Tests/Phone/PhoneNotePageTests.cs`)

**Montaggio.** Copiare da `PhoneDiaryPageTests`: `NewDb`, `ShowAsync`, `PumpAsync`, `WaitUntilAsync`, `Named`, `Click`.
L'abitudine si semina come in `PhoneHabitPageTests`, cercando lì come si crea un'abitudine qualunque e come si apre la
sua pagina dalla Home. La sezione Note si apre selezionando il segmento `SegmentNote` di `PhoneHabitView`.

Ogni test è `[AvaloniaFact]`, in una finestra 360 × 780.

1. **Nuova nota.** «Nuova nota» spinge una `PhoneNotePage` su Oggi; scrivere in `EditorBox` aggiorna `EditorMarkdown` e
   accende `SaveButton`.
2. **Indietro salva.** Dopo aver scritto «ciao», `HandleBack()` della cornice chiude la pagina e nel DB la nota ha
   `BodyMd` «ciao».
3. **Indietro su nota vuota.** Una nota nuova lasciata vuota, dopo Indietro, non è più nel DB.
4. **Nota esistente.** Toccare una riga di `NotesList` apre la pagina con il suo testo in `EditorBox`.
5. **Indietro con le versioni aperte.** Con le versioni aperte, Indietro chiude solo le versioni: la pagina resta.
6. **Eliminare.** `DeleteButton` → `ConfirmDeleteButton` cancella la nota dal DB e chiude la pagina, senza aprirne
   un'altra.
7. **Barra delle schede.** Con la pagina in cima, `PART_TabStrip` è nascosta (helper `TabStrip` di `PhoneDiaryPageTests`).
8. **Spazio per scrivere.**
   - Senza tastiera, `EditorBox.Bounds.Height` ≥ 450.
   - Con `shell.ApplyKeyboardInsetForTest(InputPaneState.Open, new Rect(0, 497, 360, 283), default)` più `PumpAsync`,
     `EditorBox.Bounds.Height` ≥ 250.
   - Il fondo di `ToolbarBar` in coordinate della finestra è ≤ 497.

**Comandi.**
- `dotnet build tests/Recordum.UI.Tests`
- `tests/Recordum.UI.Tests/bin/Debug/net10.0/win-x64/Recordum.UI.Tests.exe -class Recordum.UI.Tests.Phone.PhoneNotePageTests`
- Poi `-class Recordum.UI.Tests.Phone.PhoneHabitPageTests` e `-class Recordum.UI.Tests.Phone.PhoneDiaryPageTests`
  (regressioni).

## Build dopo ogni task

- `dotnet build src/Recordum.UI/Recordum.UI.csproj`
- `dotnet build tests/Recordum.UI.Tests`

Mai `-p:UseAppHost=false`.
