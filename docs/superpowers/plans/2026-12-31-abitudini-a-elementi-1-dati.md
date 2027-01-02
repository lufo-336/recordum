# Abitudini a elementi, passo 1 «I dati»: piano

> **Da approvare** (scritto il 2026-12-31). Spec: `docs/superpowers/specs/2026-12-31-abitudini-a-elementi-design.md` (§4, §6 «Modelli», §9, §10 riga 1,
> §11). Branch da creare: `elementi-1-dati`, da `riordino-docs`. Mai su `main`. Si esegue un task alla volta, nell'ordine scritto; un task finito prende
> `- [x] Fatto …` sotto il titolo. Come da CLAUDE.md §9 qui ci sono decisioni, interfacce, prove e trappole, non codice da ricopiare.

**Obiettivo.** L'app di oggi, con le stesse schermate, gira su dati nuovi in cui un'abitudine è un elenco di elementi e blocchi e il tipo non è
scritto da nessuna parte.

**Come.** Il taglio sta sulle **interfacce dei servizi**. Le forme vecchie (`HabitType`, `MetricDefinition`, `TimerMode`…) diventano semplici oggetti
di passaggio in `Recordum.Core.Bridge`; le schermate continuano a chiamare le interfacce di sempre, che diventano adattatori sopra i servizi nuovi.
Sotto, lo schema 3.0 cambia una fetta alla volta: a ogni fetta l'app compila e le prove sono verdi.

**Con che cosa.** .NET 10 con C# 13, EF Core 10 su SQLite3MC, Avalonia 12, xunit v2 (v3 in `Recordum.UI.Tests`), FluentAssertions.

---

## 1. I numeri, ricontrollati sul codice

| Che cosa | La spec dice | Trovato (2026-12-31, `26106953`) |
|---|---|---|
| Righe di `src` che nominano `HabitType` (senza migrazioni) | 346 in 73 file | **348 in 73 file** |
| Righe di prova che scrivono il tipo | «circa 1350 su 1425» a mano | **1425 giuste, ma solo 382 creano un'abitudine.** Le altre: 641 argomenti passati a un aiutante, 148 confronti, 112 casi di tabella, 107 argomenti della funzione provata, 35 valori di partenza |
| Scritture dirette sulle tabelle che cambiano | non contate | **510 righe in 80 file** di `Recordum.Data.Tests`; 38 righe in 4 file fra Presentation e UI |
| Righe che usano le forme vecchie in Presentation e UI | non contate | **724 in 107 file** (674 in 85, 50 in 22), commenti compresi |
| Migrazioni di oggi | non contate | 24, più 9 file di prove (1168 righe) |

Conseguenza: convertire a mano tutte le 1425 righe adesso sarebbe lavoro buttato, perché la maggior parte prova schermate che i passi 2, 3 e 4
riscrivono. Vedi la scelta S1.

## 2. Correzioni proposte alla spec

| # | La spec | Il problema | Correzione |
|---|---|---|---|
| C1 | §4.1 scrive i nomi delle tabelle al singolare | le tabelle vere sono quasi tutte al plurale (`habit_nodes`, `completions`, `notes`) | nel database `elements`, `blocks`, `habit_blocks`, `completion_rounds`, `record_drafts`; al singolare solo i nomi pubblici in `recordum-sync`, come oggi |
| C2 | §4.2.4: senza valori la riga si cancella davvero | con «Unisci» acceso, chi la cancella non sa se l'altro dispositivo ci ha appena registrato sopra: la cancellazione porterebbe via quei valori | con «Unisci» collegato (`sync.joined`) si mette sempre `removed_at`; si cancella davvero solo da scollegati |
| C3 | §9: con un dispositivo alla 1 l'unione si rifiuta «come già previsto dal formato» | oggi il formato distingue solo un file **più nuovo**: uno più vecchio sarebbe chiamato «rovinato» | un problema nuovo, `OlderFormat`, col suo messaggio |
| C4 | §9: mettere da parte = rinominare il database | il database da solo non si riapre: servono `db.salt` (e `db.key` su Windows). E le foto ancora su file verrebbero **cancellate** al primo avvio nuovo: `AttachmentFileImport` toglie ogni file senza riga nel database | si mette da parte una cartella intera, fatta come una cartella dati: database, copia di salt e chiave, foto |
| C5 | §4.1 non dice come si fondono due correzioni della stessa registrazione | due dispositivi che scrivono lo stesso valore creerebbero due righe | id del valore e del testo registrato **calcolati** da registrazione, giro ed elemento |
| C6 | §4.2.3–4 non dicono che cosa succede a obiettivi e grafici di un elemento tolto | oggi si cancellano con lui | l'obiettivo si **chiude**, la serie del grafico resta |
| C7 | §4.2.5: «Da quanto va avanti» sta da solo | due dispositivi possono aggiungere, uno quello e l'altro una quantità | `DomainInvariantRepair` tiene l'elemento più vecchio e mette `removed_at` agli altri |

## 3. Decisioni

**D1. Il ponte.** Due funzioni pure in Core: composizione vecchia → contenuto, contenuto → vista vecchia. Regole:

| Abitudine di oggi | Contenuto nuovo |
|---|---|
| Azione | vuota |
| Astinenza | [Da quanto va avanti] |
| Diario | [Testo] |
| Stato | [Voto…] |
| Contatore senza campi | [Quantità contata, passo 1, senza unità]; «+1» scrive il valore 1 |
| Contatore con campi | un elemento per campo; `Seconds` → Tempo, `Integer`/`Decimal` → Quantità, `Scale` → Voto |
| Sessioni con durata | [Tempo **senza unità**] prima dei campi: è il tempo della sessione, non compare fra i campi vecchi |
| Sessione a intervalli | un blocco «Giro» di soli Tempi |

All'indietro, nell'ordine: «Da quanto va avanti» → Astinenza; vuota → Azione; solo Testi → Diario; solo Voti sciolti → Stato; tutto il resto →
Contatore. Un campo `Seconds` senza unità, entrando, prende «minuti», così non si confonde col tempo della sessione. Un contatore non resta mai vuoto:
tolto l'ultimo campo, torna la quantità contata.

**D2. Quello che il ponte scrive è già dato vero**: dopo questo passo comincia il dogfooding. Un valore approssimato «perché tanto poi si rifà» non è
ammesso.

**D3. Il compilatore trova i chiamanti.** Presentation, UI e le loro prove prendono un file `BridgeAliases.cs` per progetto (`global using
Recordum.Core.Bridge;` più un alias per ogni nome che esiste due volte, come `Completion`). Provato fuori dal repo con C# 13: l'alias vince
sull'`using` del file, e una schermata nuova prende il tipo nuovo scrivendo il suo `using` **sotto** la riga del `namespace`.

**D4. Dove le righe sono poche si cambia la schermata, senza ponte**: `NoteCategory` (5 punti), `MetricDefinitionId` di obiettivi e grafici,
`MeasureNature.Both`, `QuickComplete`.

**D5. Una migrazione sola, rigenerata a ogni fetta.** Fino al Task 19 nessun archivio 3.0 conta: chi prova a mano usa ogni volta una `--data-dir`
nuova. Al Task 19 la migrazione si congela.

**D6. Vincoli e cascade.**

| Relazione | Alla cancellazione |
|---|---|
| `habit_nodes` → `elements`, → `habit_blocks` | Restrict, Cascade |
| `blocks` → `elements`, → `habit_blocks`, → `completion_rounds` | Restrict, tutte e tre |
| `completions` → `completion_rounds` → `completion_values` | Cascade |
| `elements` → `completion_values`, → `goals`, → `chart_series` | Restrict |
| `elements.origin_element_id` | SetNull |
| `notes.completion_id` (oggi senza vincolo), `.completion_round_id`, `.element_id` | SetNull: i servizi cancellano testo e foto in modo esplicito, così un testo cambiato altrove sopravvive come nota libera |
| `record_drafts` → `habit_nodes` | Cascade, una per abitudine |

CHECK: `ck_element_owner` (uno solo fra abitudine e blocco), `ck_element_kind`, `ck_element_kind_fields` (scala solo e sempre nel Voto; unità solo in
Tempo e Quantità; `is_counted`, `step`, `has_decimals` solo in Quantità; `look` solo nel Voto; Elapsed mai in un blocco), `ck_block_repeat`
(`repeat_count` ≥ 1 se `Usual`, altrimenti null), `ck_completion_value_one` (un solo valore fra decimale e secondi), `ck_goal_target` e
`ck_chart_series_target` (mai elemento e blocco insieme). «Un giro vuole la sua registrazione» **non** è un CHECK sulle note: SQLite lo controlla a
ogni riga, e lo SetNull di `completion_id` farebbe fallire la cancellazione; lo garantiscono i servizi. Indici: `elements(habit_node_id, sort_order)`,
`elements(block_id, sort_order)`, `habit_blocks(block_id)`, `completion_rounds(completion_id, round_index)` **non unico**,
`completion_values(element_id)`, `notes(completion_id)`, `notes(element_id)`. `habit_blocks` ha chiave (abitudine, blocco), come `habit_node_tags`.

**D7. Chi legge `round_index`** ordina per (`round_index`, `id`): due dispositivi possono scrivere lo stesso numero. La prima correzione rinumera.

## 4. Vincoli che valgono in ogni task

- Non si toccano dati veri, Galaxy e backup. Le prove a mano girano su una cartella temporanea nuova. Prima di installare su PC o Galaxy si chiede.
- `IClock` e `DayBoundary` (CLAUDE.md §5), chiavi e cartelle private (§6), stringhe in inglese e italiano, `tools/strings.py` per scriverle.
- Una prova di regressione si vede rossa prima. Dopo ogni task: `python3 tools/suite.py` (tutto) verde, commit, push, CI guardata fino in fondo.
- **Il giro di ogni fetta di schema** (Task 9–15), da spuntare tutto: entità e configurazione EF · migrazione rigenerata, col `#pragma` CA1861 ·
  `SyncCatalog`, la tabella in `docs/formats/sync-file.md` e `SyncSeed` · i **due** elenchi di cancellazione in `PurgeService` ·
  `TimestampInterceptor` · l'interno di `TestKit` · `PerfDataSeeder` · `ExportQueryService` · i 14 file di prova con SQL scritto a mano.
- **Le schermate di oggi non cambiano**, tranne dove lo dice il §7. Prima del Task 8 si tengono da parte i PNG delle prove UI; dopo i Task 8–15 si
  confrontano e si guardano quelli diversi. Prima due giri sullo stesso commit, per sapere quali cambiano da soli.

## 5. Da guardare nella review

Cinque casi che la spec non nomina e che farebbero male a chi usa l'app. Ognuno ha la sua prova nel task indicato.

1. **Le foto rimaste su file** dopo «Mettilo da parte»: non le cancella nessuno, nemmeno al secondo avvio (Task 4).
2. **L'app muore a metà** mentre mette da parte: al riavvio l'archivio è ancora al suo posto, o tutto nella cartella nuova (Task 4).
3. **Si tolgono le sessioni da Configura col cronometro acceso**: fermandolo, il tempo si registra lo stesso (Task 13).
4. **Tre serie registrate un istante prima del cambio di giorno** restano nello stesso giorno e nell'ordine giusto (Task 11).
5. **«Torna a prima del ripristino» su una copia 2.x**: dice che è di una versione di prova, non «errore» (Task 5).

---

## 6. I task

### Task 1. Il costruttore di prova e i contatori (Claude)
- [x] Fatto 2027-01-01 (Claude): `tests/Recordum.TestKit`, `OldShapeGuardTests` — verifica: `suite.py data`, 1254 verdi e i 2 rossi che il Mac aveva già.

**File.** Nuovi: `tests/Recordum.TestKit/` (`Recordum.TestKit.csproj`, `HabitRecipe.cs`, `RecordSeed.cs`),
`tests/Recordum.Data.Tests/TestKit/HabitRecipeTests.cs`, `tests/Recordum.Data.Tests/Architecture/OldShapeGuardTests.cs`. Modificati: `Recordum.slnx`,
i `.csproj` di Data.Tests, Presentation.Tests, UI.Tests.

**Interfacce** (`Recordum.TestKit`, `net10.0`, nessun riferimento a xunit: lo usano v2 e v3):
- `HabitRecipe`: `Done(name)`, `Tally(name)`, `Sessions(name, params Field[])`, `Intervals(name, params string[] times)`, `Measures(name, params
  Field[])`, `Sets(name, params Field[])`, `Rated(name, params Field[])`, `Written(name)`, `Abstaining(name)`, `Group(name)`; poi `.Under(Guid)`,
  `.WithId(Guid)`, `.Configure(Action<HabitConfig>)`, `.AddTo(RecordumDbContext) → SeededHabit`.
- `Field`: `Number(name, unitId?, decimals)`, `Duration(name, unitId?)`, `Rating(name, scaleId)`. `SeededHabit(Guid Id, IReadOnlyList<Guid> Fields)`.
- `RecordSeed`, estensioni di `RecordumDbContext`: `AddRecord(habit, at, params (Guid Field, decimal Value)[])`, `AddSets(habit, at, sets)`,
  `AddSession(habit, start, end)`, `AddEntry(habit, day, text)`, `AddNote(habitId, at, text)`, `AddPeriod(habitId, from, to?)`,
  `AddRunningTimer(habit, startedAt)`, `AddGoal(habit, target, field?)`.

I nomi dicono che cosa si segna, mai il tipo. Oggi dentro scrive lo schema 2.23; nelle fette cambia solo l'interno.

- [ ] Prove rosse: ogni ricetta, riletta coi servizi veri, dà l'abitudine attesa (`Every_recipe_is_read_back_by_the_real_services`, una riga per
  ricetta); una registrazione per ogni aiutante di `RecordSeed`.
- [ ] Prova rossa: `OldShapeGuardTests` con tre numeri: righe con `HabitType` in `src` **348**, righe con `HabitType.` nelle prove **1425**, scritture
  dirette in Data.Tests **510**. Fallisce se il numero sale («usa TestKit») e se scende senza abbassare la costante («abbassa il numero»). `TestKit`
  non si conta.
- [ ] Implementa. Modello da imitare per leggere i sorgenti: `DayDerivationGuardTests`.
- [ ] `python3 tools/suite.py`, commit.

**Trappole.** `IsTestProject=false`, o la CI lo lancia come prova vuota. I `Guid` di partenza sono fissi solo se la prova li chiede.
**Finito quando** le ricette passano e i tre numeri sono scritti.

### Task 2. Le prove dei dati passano dal costruttore (Antigravity, in quattro lotti)
> 2027-01-01: agy è senza quota fino al 2027-01-03 (Gemini). Istruzioni e dieci lotti sono pronti. Prima del Task 9 si convertono a mano solo i file di Data che scrivono
> campi, intervalli o valori (li romperebbe lui); gli altri ad agy appena torna, entro il Task 14: fino ad allora il tipo resta in `habit_nodes`.

**File.** Gli 80 di `Recordum.Data.Tests` e i 4 di Presentation e UI che scrivono nel database. Lotti: `Integration` (39 file); `Services` e
`Interceptors`; il resto; i 4 fuori da Data. **Esclusi**: `Migrations/` (muore nel Task 3), `Schema/`, `Mapping/`, `Fixtures/Sync/SyncSeed.cs`, che
provano le righe stesse: sono un elenco di eccezioni nella guardia.

- [ ] Prima di ogni lotto: numero di prove eseguite da `suite.py data`, scritto nel brief.
- [ ] Conversione: cambia solo la preparazione, mai un'asserzione.
- [ ] Controllo di Claude: `git diff -U0 | grep -E '^-.*(Should|Assert)'` è vuoto; stesso numero di prove; tre righe di `src` rotte apposta per lotto
  danno rosso come prima.
- [ ] La costante della guardia scende alle sole eccezioni. Un commit per lotto.

**Trappole.** Una prova che ha bisogno di un dato **impossibile** (un valore senza campo, per esempio) non si addomestica: resta scritta a mano ed
entra fra le eccezioni, col perché. **Finito quando** fuori dalle eccezioni non resta una scrittura diretta.

### Task 3. Schema 3.0 con una migrazione sola; un archivio 2.x si riconosce (Claude)
- [x] Fatto 2027-01-01 (Claude): una migrazione, 2.x rifiutato, `MigrationAhead` — verifica: suite intera, schema uguale a quello delle 24 (507 righe, cambiano solo la versione e 18 valori di partenza mai usati).

**File.** `src/Recordum.Data/Migrations/` (via le 24, dentro `InitialSchema`), `Maintenance/DatabaseUpdater.cs`, `Backup/SchemaVersionGuard.cs`,
`Core/Errors/DatabaseUpdateException.cs`, `SeedData/AppSettingSeed.cs:42`, `Presentation` `StartupFailure.cs`. Prove: `Data.Tests/Migrations/*`,
`SyncMigrationDownTests`, `StreakBrokenAtV26Tests`, `DatabaseUpdaterTests`, `InterruptedStartupTests`, `CoreCompositionTests:324`,
`AppStartupTests:317`, i riferimenti a `"2.23"`.

**Interfacce.** `SchemaVersionGuard.IsTrial(string schema)`: vero per una versione maggiore 1 o 2. `DatabaseUpdateException.IsTrial`. In TestKit
`MigrationAhead`: aggiunge in coda una migrazione finta, per provare gli aggiornamenti futuri ora che ce n'è una sola.

Le tabelle in questo task restano **identiche a oggi**: cambia solo da dove nascono.

- [ ] Prova rossa: lo schema creato dalle 24 migrazioni e quello della nuova sono uguali (tabelle, colonne, indici, CHECK, righe di partenza). Si
  scrive e si guarda **prima** di cancellare le vecchie; poi resta come confronto permanente fra migrazione ed `EnsureCreated`.
- [ ] Prove rosse: un archivio 2.x non si apre, il file è identico byte per byte, il messaggio dice che è di una versione di prova; `"0"` (tabelle
  senza `app_settings`) **non** è 2.x e fallisce come oggi; un primo avvio interrotto ricomincia come oggi.
- [ ] Riscrivi con `MigrationAhead` le prove di `DatabaseUpdater` e dei tre avvii interrotti: devono restare tutte (19 in `DatabaseUpdaterTests`), non
  sparire con le migrazioni.
- [ ] Le prove di migrazione si cancellano; quelle che proteggono ancora qualcosa (scale, semi dell'acqua, obiettivo di un gruppo) passano in
  `SeedDataTests`.
- [ ] `suite.py`, avvio a mano su una cartella vuota, commit.

**Trappole.** Per un archivio 2.x di prova servono i file veri già in `Fixtures/Cipher/` (2.19): non si possono rifare e non si toccano.
`CrossPlatformRestoreTests`, `CrossMachineRestoreTests` e `LegacyCipherDatabaseTests` per ora diventano «si apre, si decifra, si rifiuta per lo
schema». `MigrationAhead` sostituisce un servizio interno di EF (`IMigrationsAssembly`): solo nelle prove, con l'avviso EF1001 spento lì.
`guard-generated.js` blocca le modifiche a mano: si cancella con `git rm`, si genera con `dotnet ef`.
**Finito quando** c'è una migrazione sola, e un 2.x si rifiuta senza essere toccato (la scelta arriva col Task 4).

### Task 4. «Mettilo da parte e ricomincia» (Claude; la vista del telefono ad Antigravity)
- [x] Fatto 2027-01-01 (Claude): `ArchiveSetAside`, domanda all'avvio su computer e telefono — verifica: `suite.py`, solo i 5 rossi che il Mac aveva già; Android lo compila la CI.

**File.** Nuovi: `src/Recordum.Data/Maintenance/ArchiveSetAside.cs`, `src/Recordum.Presentation/ViewModels/Startup/TrialArchiveViewModel.cs`,
`src/Recordum.UI/Views/Startup/TrialArchiveView.axaml`. Modificati: `AppStartup.cs`, `IStartupHost.cs`, `DesktopStartupHost`, `PhoneStartupHost`,
`FakeStartupHost` nelle prove, `Strings`.

**Interfacce.** `ArchiveSetAside.RunAsync(string schema, CancellationToken) → string` (la cartella).
`IStartupHost.AskAboutTrialArchiveAsync(TrialArchiveViewModel) → Task<bool>`: vero = mettilo da parte, falso = chiudi.

La cartella è `backups/archivio-2.23-AAAA-MM-GG-hhmmss/`, fatta come una cartella dati (`recordum.db`, `db.salt`, `db.key`, `attachments/`): l'app di
oggi la apre con `--data-dir`. Salt e chiave si **copiano** (l'archivio nuovo usa la stessa passphrase), foto e database si **spostano**, il database
per ultimo. Una cartella senza database è un tentativo interrotto: si riusa.

Testo (it): «I dati di questo dispositivo sono di una versione di prova. Recordum è cambiato e non può aprirli. Puoi metterli da parte e ricominciare
con un archivio vuoto: non si cancella niente.» Pulsanti «Mettilo da parte e ricomincia» e «Chiudi». Sul computer si legge anche la cartella; sul
telefono si dice di fidarsi del backup su Drive, perché lì quella cartella non si raggiunge.

- [ ] Prove rosse sul servizio: la cartella si riapre da sola con la stessa passphrase; una foto rimasta su file c'è ancora **dopo due avvii**
  dell'archivio nuovo; col processo morto dopo ognuno dei passaggi non si perde e non si divide niente; `-journal` e `-wal` seguono il database; su
  Unix la cartella è 0700.
- [ ] Prove rosse sull'avvio: «Chiudi» non tocca un byte; «Mettilo da parte» arriva alla Home vuota; la domanda non compare con un archivio 3.0 né al
  primo avvio.
- [ ] Prova: né la rotazione dei backup automatici, né quella delle copie `pre-update-`, né la pulizia dopo 30 giorni toccano la cartella.
- [ ] PNG della domanda su computer e a 360 px, chiaro e scuro, da mostrare all'autore. `suite.py`, build Android, commit.

**Trappole.** `KeyTransitionService` può riscrivere o cancellare `db.salt`: senza la copia l'archivio vecchio non si aprirebbe più. `ClearAllPools()`
prima di spostare, o su Windows il file è occupato. **Finito quando** da un archivio 2.x si arriva a uno vuoto senza perdere niente.

### Task 5. I backup 2.x si rifiutano, «Unisci» passa a 2.0 (Claude)
- [x] Fatto 2027-01-01 (Claude): `trial_schema` su manifest e database, `OlderFormat`, `recordum-sync` 2.0 — verifica: `suite.py`, i 5 rossi noti del Mac più uno corretto e rilanciato verde.

**File.** `Backup/RestoreService.cs`, `Presentation` `RestoreDialogViewModel.cs:240`, `Sync/SyncArchiveReader.cs`, `SyncArchiveWriter.cs`,
`SyncService.cs:380`, `SyncPeerProblem`, `SyncSettingsViewModel.cs:551`, `docs/formats/backup-file.md`, `docs/formats/sync-file.md` §7, `Strings`.

**Interfacce.** Codice `trial_schema` in `RestoreException`. `SyncPeerProblem.OlderFormat`. `SyncArchiveWriter.CurrentFormatVersion = "2.0"`.

- [ ] Prove rosse: i quattro `.recbak` vecchi in `Fixtures/` si aprono, si decifrano e danno `trial_schema` sia in anteprima sia in ripristino, coi
  dati di adesso intatti; la passphrase sbagliata resta «passphrase sbagliata»; «Torna a prima del ripristino» su una copia 2.x dà lo stesso
  messaggio; un backup senza `schema_version` è di prova.
- [ ] Prove rosse: un file `recordum-sync` 1.1 dà `OlderFormat`, uno 3.0 `NewerFormat`, uno guasto `BrokenFile`; il file 1.1 non viene né riscritto né
  cancellato.
- [ ] Implementa, aggiorna i due documenti (`BackupFormatDocTests`, `SyncFormatDocTests`), `suite.py`, commit.

**Trappole.** `FallbackSchemaVersion = "2.15"` è vecchio di otto versioni: in `RestoreService:33` va bene (vuol dire «di prova»), in
`BackupService:30` diventa la versione di questa build. Il contenitore `.recbak` resta 2 e legge la 1. **Finito quando** nessun file 2.x produce un
errore generico.

### Task 6. `HabitShape` e le regole del contenuto, in Core (prove di Claude, codice di Antigravity)
- [x] Fatto 2027-01-01 (Claude, agy senza quota): `Core/Content` — verifica: `Core.Tests` 367 verdi; codice rotto in 22 punti, 22 volte rosso.

**File.** Nuovi in `src/Recordum.Core/Content/`: `ElementKind.cs`, `ElementLook.cs`, `BlockRepeat.cs`, `HabitContent.cs`, `HabitShape.cs`,
`ContentRules.cs`. Prove in `tests/Recordum.Core.Tests/Content/`.

**Interfacce.**
- `ElementSpec(Guid Id, ElementKind Kind, int SortOrder)` con `Name?`, `UnitId?`, `UnitNature?`, `ScaleId?`, `Look?`, `IsCounted`, `Step?`,
  `HasDecimals`, `OriginId?`.
- `BlockSpec(Guid Id, string Name, BlockRepeat Repeat, int? RepeatCount, int SortOrder, IReadOnlyList<ElementSpec> Elements)`.
- `HabitContent(IReadOnlyList<ElementSpec> Loose, IReadOnlyList<BlockSpec> Blocks)`, con `Empty` e `InOrder()`.
- `HabitShape.Of(HabitContent content, bool repeatable, Guid? chosenMeasure = null)` → `Way` (`Done`, `Clock`, `CountUp`, `Form`), `ManyTimesADay`,
  `MainMeasure?`, `Strip` (lo `StripStyle` di oggi), `IsDiary`.
- `ContentRules.Problems(HabitContent) → IReadOnlyList<ContentProblem>`: `ElapsedNotAlone`, `ElapsedInBlock`, `BlockTwice`, `BlockWithoutName`,
  `RatingWithoutScale`, `FieldOnWrongKind`, `StepNotPositive`, `RepeatCountMissing`.

- [ ] Prove rosse, a tabella: le cinque domande del §4.3 per le 6 combinazioni di `modi.html` e gli 8 modelli di `prova.html`; `chosenMeasure` provato
  con un caso in cui la misura scelta **non** è la prima; una quantità senza unità si somma; un blocco rimasto senza elementi non rompe niente; ogni
  `ContentProblem` con un caso che lo dà e uno vicino che non lo dà.
- [ ] Brief ad Antigravity, lettura del diff, `suite.py veloci`, commit.

**Finito quando** le tabelle passano e niente di `Content/` nomina `HabitType`.

### Task 7. Le due traduzioni del ponte (prove di Claude, codice di Antigravity)
- [x] Fatto 2027-01-01 (Claude, agy senza quota): `Core/Bridge/OldComposition`, `OldView` — verifica: 23 prove rosse su un guscio vuoto, poi 25 verdi; il giro completo copre tutto ciò che il creatore compone con al più tre campi.

**File.** Nuovi in `src/Recordum.Core/Bridge/`: `OldComposition.cs`, `OldView.cs`. Prove: `Core.Tests/Bridge/OldCompositionTests.cs`.

**Interfacce.** `OldComposition.ToContent(HabitType, HabitConfig?, IReadOnlyList<MetricDefinition>, IReadOnlyList<SegmentDefinition>, Func<Guid>
newId) → HabitContent`; `OldComposition.ToOld(HabitContent, bool repeatable) → OldView(HabitType Type, bool HasTimer, TimerMode? Mode, bool
Repeatable, Metrics, Segments, Guid? SessionElementId, Guid? CountedElementId)`.

- [ ] Prove rosse: la tabella di D1 nei due versi; andata e ritorno identici per ogni composizione che il creatore di oggi sa fare (tipo × campi ×
  timer × ripetibile), meno le perdite del §7, elencate nella prova; l'id di un campo vecchio **è** l'id dell'elemento.
- [ ] Prova: `ToOld` su un contenuto che oggi non si può comporre (testo più voto, due blocchi) dà un Contatore coi campi che sa mostrare, senza
  errori.
- [ ] Brief, lettura del diff, `suite.py veloci`, commit.

**Finito quando** il giro completo torna uguale per tutte le composizioni di oggi.

### Task 8. Il confine del ponte (Claude; un task solo, non divisibile)
- [x] Fatto 2027-01-02 (Claude): forme e interfacce in `Core/Bridge`, sette servizi e `BridgeMaps` in `Data/Bridge`, `BridgeAliases.cs` nei progetti — verifica: 11 rotture su 11 viste dalle prove, suite intera, PNG uguali; il ponte parte da 837 righe (contano anche Core e Data, per questo più delle 724 misurate).

Qui le firme condivise cambiano tutte insieme: a metà non compila. È lungo ma meccanico, e a schermo **non cambia niente**: gli adattatori copiano uno
a uno le tabelle di oggi.

**File.** Core: le forme vecchie e le interfacce `ICompletionService`, `IActiveTimerService`, `IHabitNodeService`, `IHabitConfigService`,
`IMetricDefinitionService`, `IComposedHabitService`, `IDiaryService` passano in `Recordum.Core.Bridge`, con gli enum `HabitType`, `MetricType`,
`TimerMode`. Data: i servizi passano in `src/Recordum.Data/Bridge/` con `BridgeMaps.cs`. Nuovo `BridgeAliases.cs` in Presentation, UI, Desktop,
Android e nei progetti di prova. Nuova `BridgeUsageGuardTests.cs`.

- [ ] Prova rossa: `BridgeMaps` porta **ogni** proprietà nei due versi (per riflessione: una proprietà nuova senza la sua copia dà rosso).
- [ ] Prova rossa: `BridgeUsageGuardTests` prende i nomi dal namespace del ponte e conta le righe di `src` che li usano, fuori da `Bridge/`. Nei
  progetti senza alias i nomi doppi non contano. Il primo numero lo scrive la prova (724 righe misurate oggi fra Presentation e UI); da qui può solo
  scendere, con la stessa regola del Task 1.
- [ ] Sposta e fai compilare; confronto dei PNG: nessuna differenza.
- [ ] `suite.py`, build Android, commit.

**Trappole.** `UpdateAsync(id, c => …)` modifica un oggetto di passaggio: va riletto e salvato solo quello che è cambiato, o una modifica fatta
altrove nel frattempo si perde. Le entità hanno proprietà di navigazione (`Children`, `Metrics`): negli oggetti di passaggio non esistono, e il
compilatore dice chi le usava. Un `new(...)` senza tipo sfugge a `grep`.
**Finito quando** nessuna schermata vede più un'entità che sta per cambiare e il numero del ponte è fissato.

### Task 9. `elements` al posto di `metric_definitions` (Claude)
- [x] Fatto 2027-01-02 (Claude): `elements`, `IHabitContentService`, `ContentSettler` (il doppio binario), `ElementRemoval` — verifica: suite intera (restano i 5 rossi che il Mac aveva già), PNG guardati: cambia solo «Astinenza», spenta quando c'è un campo.

**File.** `Core/Models/Element.cs`, `ElementConfiguration.cs`, `Services/HabitContentService.cs` (nuovi); `Bridge/MetricDefinitionBridge.cs`,
`HabitConfigBridge.cs`, `ComposedHabitBridge.cs`; query che leggono `MetricDefinitions`; `CompletionListViewModel.cs:176`; `goals`, `chart_series`,
`completion_values` prendono `element_id`, con le righe di obiettivi e grafici in Presentation che lo leggono (D4); `Strings`; il giro del §4.

**Interfacce.** `IHabitContentService`: `GetAsync(habitId) → HabitContent`, `GetManyAsync(ids)`, `AddElementAsync(habitId, ElementSpec) → Guid`,
`UpdateElementAsync(id, Action<Element>)`, `RemoveElementAsync(id)`, `GetUsageAsync(id)`, `ReorderAsync(habitId, ids)`.
`IMetricDefinitionService.ListByHabitAsync` prende `bool includeRemoved = false`.

- [x] Prove rosse: ogni ricetta scrive il contenuto della tabella D1; **doppio binario**: in `DbFixture`, a ogni scrittura, il tipo salvato è uguale a
  quello ricavato dal contenuto (resta fino al Task 14).
- [x] Prove rosse: togliere un campo con valori mette `removed_at` e i valori restano, **anche a schermo** nella cronologia e nell'export; senza
  valori la riga sparisce; con «Unisci» collegato non sparisce mai (C2); l'obiettivo che lo contava si chiude (C6).
- [x] Prove rosse: accendere il timer su un'abitudine che ha già un Tempo usa quello; spegnerlo mette `removed_at`, riaccenderlo riprende lo stesso
  elemento; il primo campo su un contatore nudo toglie la quantità contata.
- [x] Implementa, con il giro della fetta. Le frasi «spariscono per sempre» di `Editor.Metrics.Delete.*` diventano: «I valori registrati restano nella
  cronologia e nell'export.» e «L'obiettivo che lo conta si chiude.»
- [x] `suite.py`, confronto dei PNG, commit.

**Trappole.** «Usato» vuol dire con valori, obiettivi o serie di un grafico: solo un elemento mai usato si cancella davvero. `EnsureRecordedFitAsync` deve guardare anche gli elementi tolti. `CompletionListViewModel` salta in silenzio un valore di cui non trova
il campo: è lì che la storia sparirebbe.
**Finito quando** `metric_definitions` non esiste più e il doppio binario è verde.

### Task 10. `blocks` e `habit_blocks`; via segmenti e campi del timer (Claude)
- [x] Fatto 2027-01-02 (Claude): `Block`, `HabitBlock`, `OldViews`, `ContentSettler` — verifica: suite intera, i 5 rossi noti del Mac; PNG uguali tranne la casella «pausa» tolta
  e sei pixel vuoti in una sessione «a intervalli» senza intervalli.

**File.** `Core/Models/Block.cs`, `HabitBlock.cs`, configurazioni; `HabitContentService`; `HabitConfigBridge`; via `segment_definitions` e i campi del
timer da `habit_configs` e dalla storia (`has_integrated_timer`, `timer_mode`, `timer_target_seconds`, `timer_auto_prompt`, `rest_timer_seconds`,
`session_*`); `HabitBuilderView.axaml:374` e `TimerSectionView.axaml:36` (la casella «pausa» si nasconde); il giro del §4.

- [x] Prove rosse sullo schema: tutti i CHECK di D6, uno per uno, con una riga che li viola; lo stesso blocco due volte nella stessa abitudine è
  rifiutato.
- [x] Prove rosse: intervalli da Configura (aggiungi, rinomina, riordina, togli) scrivono un blocco «Giro» di Tempi, e la schermata li rilegge uguali;
  un blocco di quantità si legge dalle schermate di oggi come campi ripetibili; elementi e blocchi stanno in un ordine solo.
- [x] Prova rossa: cambiare `HasIntegratedTimer` e `TimerMode` dal ponte cambia il contenuto; i campi senza effetto si leggono al valore di partenza.
- [x] Implementa, giro della fetta, `suite.py`, confronto dei PNG, commit.

**Trappole.** `HabitConfigHistory` fotografa ogni modifica: tolti i campi, accendere il timer non deve più creare una riga di storia vuota. **Finito
quando** nessun campo del timer è più nel database.

### Task 11. Le registrazioni: giri, valori, etichetta (Claude; un task solo)

- [x] Fatto 2027-01-02 (Claude): `Core/Recordings`, `RecordingRows`, `RecordingService`, `CompletionBridge`, `completion_rounds` — verifica: 20 rotture su 20 viste dalle prove, suite intera (restano i 5 rossi che il Mac aveva già), PNG uguali tranne le date del giorno; cambiano i conti del §7.

Valori, giri e durata stanno nella stessa tabella: spezzarli vorrebbe dire scrivere due volte tutte le query.

**File.** `Core/Models/CompletionRound.cs`, `Core/Recording/Recording.cs`, `RecordIds.cs`, `Data/Services/RecordingService.cs` (nuovi);
`Bridge/CompletionBridge.cs`; `HabitTreeQueryService`, `HabitSeriesQueryService`, `GroupHistoryQueryService`, `ExportQueryService`,
`HourlyDistributionQueryService`, `SchedulingAwareStreakAggregator`; `CounterSeriesQuickAddViewModel.SaveAsync`; via `completion_segments`; il giro del §4.

**Interfacce.**
- `Recording(Guid HabitId, DateTimeOffset At, bool IsRetroactive, string? Label, IReadOnlyList<RecordingValue> Values, IReadOnlyList<RecordingRound>
  Rounds)`; `RecordingRound(Guid? Id, Guid BlockId, IReadOnlyList<RecordingValue> Values)`; `RecordingValue(Guid ElementId, decimal? Number, int?
  Seconds, DateTimeOffset? StartedAt, DateTimeOffset? EndedAt, int PausedSeconds)`.
- `IRecordingService`: `RecordAsync(Recording) → Guid`, `CorrectAsync(Guid, Recording)`, `DeleteAsync(Guid)`, `GetAsync(Guid)`, `ListAsync(habitId,
  first, last)`.
- `RecordIds.ForValue(completionId, roundId?, elementId)` e `ForText(…)`: primi 16 byte di SHA-256, come già si fa in `sync-file.md` §6; la ricetta si
  scrive lì.
- `ICompletionService.RecordSetsAsync(draft, sets) → IReadOnlyList<Guid>`.

- [x] Prove rosse, «un posto solo»: per ogni gesto di oggi (Fatto, +1, valore, serie, sessione scritta, sessione cronometrata, voto, altro giorno, a
  vuoto, corretto, annullato) si controlla la **riga salvata**.
- [x] Prove rosse sulle serie: N serie sciolte diventano N registrazioni con la loro etichetta, le volte contate restano N, Annulla le toglie tutte;
  tre serie all'ultimo millisecondo della giornata restano in quel giorno e in quell'ordine.
- [x] Prove rosse: un giro senza valori esiste e conta; un'abitudine di solo blocco registrata a vuoto conta una volta (§12.1), con altri pezzi no;
  correggere due volte non raddoppia le righe.
- [x] Prova rossa: correggere una durata fatta di più tempi applica la differenza dall'ultimo all'indietro, mai sotto zero, e il totale è quello
  scritto.
- [x] Implementa, giro della fetta, `suite.py`, confronto dei PNG, commit.

**Trappole.** `GetDailyMagnitudeAsync` e il calendario contano `SeriesIndex` distinti: adesso contano giri e registrazioni, o tre serie diventano una.
Lo scarto di un millisecondo fra le serie va all'indietro se in avanti cambia giorno. «+1» di un contatore nudo scrive 1, ma i totali di oggi contano
le righe: la prova confronta i due. Fino al Task 13 il tempo di una sessione a intervalli va tutto sull'intervallo corrente: nessuno installa in
mezzo.
**Finito quando** ogni gesto scrive la riga giusta e i numeri a schermo sono quelli di prima.

### Task 12. Il testo sta solo nelle note (Claude)

- [x] Fatto 2027-01-02 (Claude): `NoteRows`, `RecordingRows.SettleAsync`, `completion_round_id` ed `element_id` sulle note, niente più `category`, `completions.notes`, `value_text` — verifica: 28 rotture su 28 viste dalle prove, suite intera (restano i 5 rossi che il Mac aveva già), PNG uguali tranne le date del giorno. Le prove nuove hanno trovato un difetto vecchio nei trigger di «Unisci» (un legame staccato dal database su una riga già modificata dava errore): corretto.

**File.** `Note`, `NoteConfiguration`, `Completion` (via `notes`), `DiaryService`, `NoteService`, `Bridge/DiaryBridge.cs`, `TimestampInterceptor`,
`SyncService.cs:698`, `SyncMerger.cs:620`, `ExportQueryService.cs:258`, i 5 punti di Presentation che usano `NoteCategory`,
`CompletionRowViewModel:152`; il giro del §4.

**Regola.** Una nota è un testo registrato solo se ha **sia** `completion_id` **sia** `element_id`; col solo `completion_id` è la nota di quella
registrazione; senza, è libera. `RecordingValue` prende `string? Text`.

- [x] Prove rosse: una pagina di diario è una registrazione col testo nell'elemento Testo, con foto, tag e versioni; cancellarla toglie tutto; la nota
  di una registrazione si vede una volta sola, non due (riga e colonna Note).
- [x] Prova rossa: cancellare una registrazione mentre la sua nota è stata cambiata altrove lascia la nota libera, non la perde.
- [x] Implementa, giro della fetta, `suite.py`, confronto dei PNG, commit.

**Trappole.** `attachment` → `note` è Restrict: prima le foto, poi la nota. Da qui «un elemento ha valori» vuol dire anche **testi**: un Testo con
pagine scritte non si cancella davvero. Il blocco di conflitto di «Unisci» ora vive solo in `note.body_md`: le «voci da sistemare» delle registrazioni
si leggono da lì.
**Finito quando** `category` e `completions.notes` non esistono più.

### Task 13. Il cronometro e la bozza (Claude)

- [x] Fatto 2027-01-02 (Claude): `RunningTimer`, `RunningTimerService`, `TimerRows`, tabella `record_drafts`; `active_timer` con `element_id` e `round_index`, senza `timer_mode` e `segment_index` — verifica: 30 rotture su 30 viste dalle prove, suite intera (restano i 5 rossi che il Mac aveva già), PNG uguali tranne le ore; Android lo compila la CI.

**File.** `ActiveTimer`, `Core/Models/RecordDraft.cs`, `Data/Services/RunningTimerService.cs`, `RecordDraftService.cs`, `Bridge/ActiveTimerBridge.cs`,
`ActiveTimerSnapshot`; `SyncCatalog.LocalTables` (`record_drafts`); il giro del §4.

**Interfacce.** `IRunningTimerService`: `StartAsync(habitId, elementId?, roundIndex)`, `PauseAsync`, `ResumeAsync`, `SwitchToAsync(habitId, elementId,
roundIndex)`, `StopAndRecordAsync → Guid`, `DiscardAsync`. `RecordDraft` porta `{ "v": 1, "times": [{ element, round, seconds, started_at_ms,
ended_at_ms, paused_seconds }] }`: solo i tempi parziali; il resto del modulo arriva col passo 2.

- [x] Prove rosse: fermare scrive registrazione, toglie cronometro e bozza in **una** transazione (guasto a metà = tutto come prima); inizio, fine e
  pausa sono quelli veri; oggi sono due transazioni.
- [x] Prove rosse: una sessione a intervalli registra un tempo per intervallo e per giro, e la somma è il totale; Annulla rimette cronometro e tempi
  parziali.
- [x] Prove rosse: processo morto a cronometro acceso, dopo due intervalli: si ritrova tutto; sessioni tolte da Configura col cronometro acceso:
  fermandolo il tempo si registra.
- [x] Prova: `record_drafts` non è nel file di «Unisci» né nell'export.
- [x] Implementa, giro della fetta, `suite.py`, build Android (la notifica usa questi servizi), commit.

**Finito quando** il cronometro sa quale tempo sta misurando e una sessione interrotta non perde un secondo.

### Task 14. Il tipo sparisce dal database (Claude)
> 2027-01-02: si fa **dopo** i Task 15, 16, 17 e 18, che non usano la colonna del tipo. Toglierla romperebbe le ~350 scritture a mano delle prove: sono il lotto 2b, che
> aspetta la quota di agy (dal 2027-01-03 sera).

**File.** `HabitNode` (via `habit_type`, `priority`, `is_locked`), `HabitConfig` (via `quick_complete`), i due CHECK sul tipo, `HabitNodeBridge`,
`HabitTreeQueryService`, `HabitSeriesQueryService`, `GroupHistoryQueryService`, `ExportQueryService`, `DemoDataSeeder.cs:114`, `HabitTemplateService`
(`QuickComplete`); il giro del §4.

- [ ] Prova rossa: nessuna colonna del database si chiama o contiene il tipo; in `src/Recordum.Data` `HabitType` compare solo in `Bridge/` e nei
  modelli di lettura che le schermate chiedono ancora.
- [ ] Prova rossa: la Home di un archivio con tutte le ricette è uguale a prima, riga per riga, e legge il contenuto **una volta** per tutte le
  abitudini (si contano le SELECT con `DbFixture.Sql`).
- [ ] Implementa; togli il doppio binario; `HomeTreeBudgetTests` in locale, coi tempi prima e dopo scritti nel commit.
- [ ] `suite.py`, confronto dei PNG, commit.

**Trappole.** Un contatore a cui restano solo voti ora **è** uno Stato (§7): la Home deve dirlo coerentemente ovunque, non metà e metà. **Finito
quando** il tipo si ricava sempre e i limiti di tempo della Home reggono.

### Task 15. Obiettivi, grafici e unità (Claude lo schema, Antigravity le schermate)

- [x] Fatto 2027-01-02 (Claude; agy era senza quota): `Goal.BlockId`, `ChartSeries.BlockId` con abitudine facoltativa, `UnitOfMeasure.Nature`; quanto si è fatto
  di un obiettivo lo dice solo `IGoalService.ProgressAsync`. Le schermate di oggi non sanno scrivere linee sui giri o «in tutte le abitudini»: le lasciano com'erano.
  Verifica: `GoalsAndLinesTests` (17), 27 righe rotte apposta su 27 viste, `parti.sh` e `suite.py ui` coi soli rossi noti del Mac.

**File.** `Goal`, `ChartSeries` (`block_id`; `habit_node_id` facoltativo nella serie), `UnitOfMeasure.Nature`, `MeasureRules`, `ChartMeasures`,
`ChartComposer`, `ChartSeriesRowViewModel`, `GoalSectionViewModel`, `GoalBrickViewModel`, semi delle unità; il giro del §4.

- [x] Prove rosse: obiettivo su un elemento, su un blocco (conta i giri), sulle volte; serie senza abitudine = somma su tutte le abitudini che usano
  l'elemento; `chart_series` con blocco ed elemento insieme è rifiutata.
- [x] Prove rosse: delle unità ufficiali solo `kg` si legge; una inventata si somma; `MeasureNature.Both` non esiste più e un grafico salvato con la
  media su un'unità inventata si apre sulla somma.
- [x] Implementa, `suite.py`, confronto dei PNG dei grafici, commit.

**Finito quando** obiettivi e grafici parlano solo di elementi e blocchi, e `Both` non c'è più.

### Task 16. Le operazioni sui blocchi (prove di Claude, codice di Antigravity)

- [x] Fatto 2027-01-02 (Claude; agy era senza quota): `IBlockService`, `BlockService`, `ElementLineage`, colonna `blocks.origin_block_id` (senza, i giri di un
  blocco senza elementi perderebbero la storia) — verifica: 38 rotture su 39 viste dalle prove (l'altra non cambia niente), suite intera (restano i 5 rossi che
  il Mac aveva già). Corretto un difetto: con un blocco in due abitudini, Home sommava i valori di una nell'altra.

**File.** Nuovi: `Core/Abstractions/Services/IBlockService.cs`, `Data/Services/BlockService.cs`, `Data/Services/ElementLineage.cs`. Nessuna schermata:
le usano i passi 3 e 5.

**Interfacce.** `IBlockService`: `AddToHabitAsync(habitId, blockId)`, `DetachAsync(habitId, blockId) → Guid`, `RemoveFromHabitAsync`,
`ListLibraryAsync → IReadOnlyList<LibraryBlock(BlockSpec, int Habits, bool HasRecords)>`, `RemoveFromLibraryAsync`. `ElementLineage.ResolveAsync(ids)
→ origine per ogni elemento`: l'unico punto che segue `origin_element_id`.

- [x] Prove rosse: cambiare in uno cambia in tutti; staccare crea blocco ed elementi nuovi, la storia dell'abitudine resta una misura sola (grafico,
  obiettivo, Home) e il totale del blocco vecchio resta quello di prima; staccare due volte di fila segue la catena; una catena ad anello (arrivata da
  «Unisci») non gira all'infinito.
- [x] Prove rosse: dalla libreria si toglie solo un blocco che non è in nessuna abitudine; con registrazioni resta nei totali e non si può più
  aggiungere.
- [x] Brief, lettura del diff, `suite.py data`, commit.

**Finito quando** le regole 2, 3 e 4 del §4.2 hanno ognuna la sua prova.

### Task 17. I modelli: formato 3 (Claude il formato, Antigravity il codice)

- [x] Fatto 2027-01-02 (Claude, agy senza quota): `Core/Templates/*`, `NewContent`, `NewFromTemplate`, `HabitTemplateService*`, `ComposedHabitService`, `HabitBuilderViewModel.Content`, `TemplateOutline`, selettore, otto ufficiali, guardia `TemplateFormatGuardTests` — verifica: tutte le suite verdi tranne i rossi noti di macOS, PNG confrontati, guasti provati.

**File.** Nuovi: `Core/Templates/TemplatePayload.cs`, `TemplatePayloadJson.cs`. Modificati: `HabitTemplateService` e `.FromNode`,
`HabitBuilderViewModel` (via `BuildTemplatePayloadJson` e le classi private 1185–1395), `DescribeTemplate`, `HabitTemplateSeed`,
`BuilderTemplateParityTests`.

**Interfacce.** `TemplatePayloadJson.Write(TemplatePayload) → string`, `Read(string) → TemplatePayload`; `"version": 3`; un payload 1 o 2 dà
`NotSupportedException`. Il payload è un albero di nodi (gruppi compresi) con contenuto, regole e obiettivo; i blocchi stanno una volta sola, con il
loro `id`.

- [x] Prove rosse: scrivi e rileggi = uguale, per ogni ricetta e per un gruppo con sottogruppi; un blocco che c'è già si usa **com'è adesso**, uno
  tolto dalla libreria torna, uno sconosciuto si crea; lo stesso modello usato due volte non raddoppia i blocchi.
- [x] Prove rosse sugli otto ufficiali, contro la tabella qui sotto; `BuilderTemplateParityTests` verde coi payload nuovi.
- [x] Prova: in `src` una sola classe legge e una sola scrive `payload_json`.
- [x] Implementa, `suite.py`, commit.

| Modello | Contenuto (da `prova.html`) |
|---|---|
| Routine del mattino | vuota |
| Diario quotidiano | Testo «Voce di oggi» |
| Registro allenamento | blocco Giro (Tempo Lavoro, Tempo Riposo, min) + blocco Serie (Quantità Ripetizioni, Quantità Peso kg); 3 a settimana |
| Acqua bevuta | Quantità Acqua, l, contata, passo 0,25; obiettivo 2 al giorno |
| Monitor del sonno | Quantità Ore dormite (ore, decimali) + Voto Qualità; più volte, «Notte» e «Pisolino» |
| Smettere di fumare | Da quanto va avanti |
| Diario del cibo | Testo «Pasto»; più volte |
| Monitor dell'umore | Voto Umore |

**Trappole.** Gli id degli ufficiali restano; la loro data di partenza deve essere nuova, o «Unisci» terrebbe i vecchi. Il creatore di oggi non sa
comporre due blocchi: usando «Registro allenamento» l'abitudine nasce giusta, ma nel modulo se ne vede una parte (§7).
**Finito quando** esiste un solo lettore e scrittore.

### Task 18. «Unisci» sui dati nuovi (Claude)

- [x] Fatto 2027-01-02 (Claude): un pezzo segue la sua riga (`OwnerColumns`, lapidi con `owner_id` solo locale), ciò che è di tutti resta se è usato
  (`UsedBy`), i campi che stanno insieme si decidono insieme (`RowRules`), e dopo l'unione l'abitudine torna come la terrebbero i servizi (`ContentRepair`:
  C7, obiettivi e linee su ciò che non c'è più, blocchi usati fuori dalla libreria) — verifica: 67 rotture: 64 viste dalle prove, due dicevano che quel codice era inutile (tolto), una non cambia niente; tre giri
  a caso con 240 righe su tre dispositivi, suite intera (restano i 5 rossi che il Mac aveva già).

**File.** `Sync/SyncCatalog.cs`, `SyncMerger.cs` (anche `SalvageTextAsync`), `DomainInvariantRepair.cs`, `docs/formats/sync-file.md` (tutto), prove in
`Data.Tests/Sync`.

Le tabelle sono già classificate fetta per fetta; qui si prova che **unendo** il risultato ha senso.

- [x] Prove rosse con due `SyncDevice`: stesso blocco cambiato da tutti e due (campo per campo vince l'ultimo); giri aggiunti alla stessa
  registrazione (ci sono tutti, in un ordine uguale sui due); stesso blocco aggiunto alla stessa abitudine (una riga); stesso valore corretto da tutti
  e due (una riga).
- [x] Prove rosse: uno toglie un elemento, l'altro ci registra sopra: il valore c'è; valore tolto e rimesso con lo stesso id: dopo l'unione c'è;
  registrazione cancellata da uno mentre l'altro ne cambia il testo: il testo resta come nota libera; «Da quanto va avanti» e una quantità aggiunti
  insieme (C7).
- [x] Prova rossa: uno cambia la specie di un elemento (Tempo → Testo), l'altro ne cambia l'unità dopo: la riga fusa viola `ck_element_kind_fields` e
  l'unione si ferma a metà. Si ripara prima di scrivere: ciò che non vale per la specie torna vuoto. Stesso giro per `ck_goal_period_consistency`.
- [x] Prova rossa: una registrazione cancellata qui e corretta là **dopo** (un valore, la nota) torna intera. Oggi (visto nel Task 11) torna la riga, ma i valori
  e i giri che la correzione non ha toccato restano sotto le lapidi della cancellazione: con la durata ora fra i valori, chi aggiunge una nota perde il
  tempo. Da distinguere dal valore tolto di proposito, che non deve tornare.
- [x] Prova rossa: due valori di specie diversa nella stessa casella, uniti campo per campo, violano `ck_completion_value_one`.
- [x] Prova con tre dispositivi e ordine di arrivo diverso: stesso archivio finale.
- [x] Implementa, documento del formato completo per la 2.0 (tabelle, id calcolati, versioni), `suite.py data`, commit.

**Trappole.** Riscrivere una riga già cancellata deve togliere la sua lapide. `SweepOrphansAsync` cancella i figli senza padre: un giro arrivato prima
della sua registrazione non è un orfano.
**Finito quando** ogni riga di «Unisci» del §11 della spec ha la sua prova.

### Task 19. Chiusura (Claude; i documenti ad Antigravity)

- [ ] **Migrazione congelata**: una prova confronta l'impronta SHA-256 dello script SQL generato; da qui ogni cambiamento è una migrazione 3.1. Lo
  schema dichiarato è `3.0`.
- [ ] **Documenti**: `docs/manuali/creatore.md`, `GLOSSARY.md` (e la sua guardia), `ARCHITECTURE.md`, `PRODUCT.md` e `README.md` dove dicono cinque
  tipi, i due formati, CLAUDE.md §1, §3, §5; `docs/CHECKLIST.md`: prima di installare, copiare in un'altra cartella di Drive i due file di backup del
  telefono. Nel piano di «Unisci» sul telefono: schema e formato aggiornati.
- [ ] **Prestazioni** in locale (`Category=Performance`), con i tempi prima e dopo.
- [ ] **A mano** su una cartella nuova, computer: gli otto modelli, una registrazione per tipo, backup e ripristino, unione fra due cartelle; poi con
  una copia di un archivio 2.x **di prova**.
- [ ] **PNG** delle schermate cambiate, guardati dall'autore. **Review** dell'intero branch con gli occhi sul §5, difetti corretti, CI verde su Linux,
  Windows e Android.
- [ ] ROADMAP e memoria. Niente installazioni su PC o Galaxy: si chiede.

---

## 7. Dove l'app di oggi perde qualcosa durante il passo 1

| Che cosa cambia per chi la usa | Dal task | Torna |
|---|---|---|
| L'archivio e i backup 2.x si aprono solo con l'app di oggi; si riparte da vuoto, e i modelli salvati da te si rifanno | 3–5 | mai (deciso nella spec) |
| Un dispositivo rimasto all'app di oggi non si unisce più con quelli aggiornati, e il messaggio lo dice | 5 | aggiornando anche quello |
| Tempo da raggiungere, conto alla rovescia, riposo e richiesta automatica: si salvavano senza fare niente, ora non si salvano | 10 | il riposo, come blocco, col passo 2 |
| La casella «pausa» sugli intervalli si nasconde: era solo un'etichetta | 10 | passo 2 |
| Più serie scritte insieme sul computer diventano più righe in cronologia, una per serie (come già fa il telefono). Volte e totali non cambiano | 11 | passo 2, coi giri |
| Un obiettivo «quante volte» e il numero di registrazioni dell'export contano ogni serie anche sul computer, dove prima un salvataggio valeva uno | 11 | non serve: è già così sul telefono e nel calendario |
| La nota scritta insieme a più serie sta sulla prima | 11 | passo 2, coi giri |
| I campi aggiunti a un'astinenza: oggi il creatore li accetta, ma nessuna schermata li mostra né li registra. Non si possono più aggiungere | 9 | mai: «Da quanto va avanti» sta da solo |
| Un campo Tempo lasciato senza unità si legge in minuti («12 min» invece di «12:00») | 9 | non serve: un tempo senza unità è quello della sessione |
| Un contatore a cui restano solo voti si comporta da Stato, e uno a cui resta solo un testo da Diario; uno Stato a cui togli la scala diventa «Fatto»; un contatore con solo un tempo senza unità è una sessione | 14 | non serve più col passo 3 |
| Nei grafici, la media di un'unità inventata da te | 15 | passo 4 |
| «Registro allenamento» e gli altri modelli a blocchi: nelle schermate di oggi si vede e si registra solo una parte. «Acqua» si registra scrivendo i litri, come oggi: il tocco da 0,25 l c'è nei dati ma nessuna schermata lo offre ancora | 17 | passo 2 |
| Priorità, abitudine bloccata e completamento rapido spariscono dal database: nessuna schermata li mostrava | 14 | mai (§12.9) |

Se una di queste righe non va bene, si dice **prima** del task indicato.

## 8. Chi fa che cosa

| Ad Antigravity | Perché si può |
|---|---|
| 2 | meccanico, con un controllo che scopre se tocca un'asserzione |
| 6, 7, 16 | funzioni e servizi nuovi, con le prove rosse già scritte |
| 4 (vista del telefono), 15 (schermate), 17 (codice), 19 (documenti) | confini stretti; le stringhe le scrive Claude |

**Mai ad Antigravity**: 1, 3, 5, 8, 9, 10, 11, 12, 13, 14, 18, cioè schema, migrazioni, chiavi, firme condivise e regole di «Unisci». Mai a Haiku i
task sui dati. Scrive Hydrogen, rivede Argon; ogni brief dice i file permessi, vieta comandi fuori dal repo e `.resx`; le verifiche che dichiara si
rilanciano sempre. Niente subagent di Claude, salvo richiesta dell'autore.

## 9. Rischi, dal più grande

1. **Un numero giusto oggi e sbagliato domani** (Task 11): le volte, i totali e i giorni di fila si contano in sei query diverse. Difesa: le prove
   sulla riga salvata, i numeri a schermo confrontati prima e dopo, i PNG.
2. **Il ponte che perde in silenzio** (Task 8): una proprietà dimenticata non dà errori. Difesa: la prova per riflessione.
3. **Perdere l'archivio vecchio** (Task 4): foto, salt, chiave, interruzioni. Difesa: la cartella intera e le prove col processo ucciso.
4. **La Home lenta** (Task 14): il tipo ora si calcola. Difesa: una lettura sola per tutte, e i limiti di tempo.
5. **Il passo che non finisce**: 19 task. Dopo ognuno l'app funziona e si può mettere in pausa; ma si installa solo alla fine.

## 10. Scelte mie, da controllare

- **S1.** Si convertono adesso le prove che scrivono nel database (Data, più 4 file). Le altre righe col tipo (817 in Presentation, 280 in UI, 65 in
  Core) provano schermate e funzioni che i passi 2–4 riscrivono: restano, contate, e il numero può solo scendere.
- **S2.** Le correzioni C1–C7 del §2: approvato il piano, si riportano nella spec.
- **S3.** Le 24 migrazioni vecchie e le loro prove si tolgono dal codice (Task 3). Restano nella storia di git; nessun archivio viene toccato.
- **S4.** Le serie scritte insieme diventano registrazioni separate, invece di inventare un blocco che l'utente non ha creato.
- **S5.** Un'unità inventata si somma; «si legge» si potrà scegliere nel creatore nuovo.
- **S6.** Togliere un campo chiude l'obiettivo che lo conta, invece di cancellarlo.
- **S7.** L'archivio vecchio diventa una cartella che l'app di oggi sa aprire, non un solo file.
