# Recordum — Fase 4 issue tracker

> **Scopo**: lista vivente dei bug e delle rifiniture aperte in Fase 4. Sostituisce le sezioni "Bloccanti / Rifinitura" che erano in `CLAUDE.md` §7. CLAUDE.md mantiene solo il pointer.
>
> **Stati**: `reported` (utente lo segnala, non ancora investigato) → `verified` (riprodotto da claude / utente conferma stato attuale) → `triaged` (root cause ipotizzata + scope chiaro) → `in-progress` (fix in lavorazione su un branch) → `fixed` (commit fatto, build verde) → `verified-fixed` (utente conferma sul build).
>
> Quando un issue raggiunge `verified-fixed`, toglilo da qui: resta nella storia git, col commit del fix.
>
> **Le voci chiuse** fino al 2026-12-30, e i verbali delle sessioni, stanno nel tag `archivio-docs-2026-12-30`:
> `git show archivio-docs-2026-12-30:docs/phase-4-issues.md`. Un codice che qui non si trova è chiuso, e si cerca lì.

## Indice — cosa resta aperto e dove si chiude (aggiornato al 2026-12-29)

> Una pagina per sapere cosa è ancora aperto e **dove si chiude**. Il dettaglio di ogni voce sta più sotto, nella sezione
> della sua onda. I problemi trovati dalla revisione del 2026-09-25 (`RV-*`) sono nel piano del Passo 0, non qui; i
> finding di F1 (`F1-*`) sono nella sezione "Onda F1". **Quando una voce cambia stato, si aggiorna anche questo indice.**

**Desktop verso la v1.0 (sezione in fondo, `DSK-*`)** — centocinquantasei difetti trovati e corretti dal 2026-12-22, da rivedere a schermo
su Windows e Linux con la sezione 6 della checklist. **DSK-157** (un avvio interrotto bloccava tutti quelli dopo) è `verified-fixed`, provato sul
Galaxy il 2026-12-24. **DSK-158** (un ripristino interrotto su Windows), **DSK-159** (i dati di una versione più nuova) e **DSK-160** (un database pieno
preso per nuovo) sono `fixed`. Aperto **DSK-156**, l'icona che manca · `reported`. Le cose minori rimandate (M1…M41) sono in fondo a
`docs/superpowers/plans/2026-12-22-desktop-v1-decisioni.md`.

**Prima del dogfooding — quel che resta del lotto P-6** (F0-Y1 = A5, W2V-10…15 e F0-M5 sono `fixed`, W2V-20 dall'onda "Giornata")
- **W2V-5** — il numero non sta più nella cella e il giorno si dice a parole; resta l'intensità di un contatore misurato, uguale
  per 1 L e per 12 L · decisione dell'autore
- **W2V-17 (b)** — l'anteprima del creatore usa sempre "2", anche per un campo coi decimali · `verified`
- **F0-M4, F0-Q1, F0-T3** — residui di F0: guardia di C1 a metà, `QuitCommand` senza consumatori, nessun test che il ticker
  riparta dopo `Clear()` · `reported`
- **R9-M1…M8** — i minori della review di R9 · `reported`

**Telefono, onda 5 (sezione "Telefono, onda 5")** — TEL5-1 modello delle sessioni con durata (Alan Wake 2), TEL5-2 barra in basso alta, TEL5-3 pagina carica, TEL5-4 tastiera che schiaccia, TEL5-5 aggiunta manuale, TEL5-6 "1 di fila", TEL5-7 `#tag` sul telefono (`verified-fixed`), TEL5-8 creatore che nasconde le sessioni, TEL5-9 fascia nera sopra la tastiera, TEL5-10 scheda della pagina ereditata, TEL5-11 nome troncato col cronometro, TEL5-12 «0 min» sotto il minuto, TEL5-13 ▶/■ che sposta tutta la Home, TEL5-14…26 dalla prova di Claude del 2026-12-15 (margini di sistema, striscia morta, note, durata, accessibilità, tema chiaro, backup) · TEL5-1/2/3/5/6 `fixed` (TEL5-1 provato da Claude sul Galaxy il 2026-12-14) · TEL5-8/10/11/12/13 `verified-fixed` (provati da Claude sul Galaxy il 2026-12-15) · TEL5-9/14/15/16/28 `verified-fixed` il 2026-12-15 · TEL5-17, 20, 23, 25 e TEL5-29 aperti · TEL5-19 (durate a parole) e TEL5-24 (pulsanti col colore grigio) `fixed` il 2026-12-29, da provare sul Galaxy · TEL5-4 (campo coperto dalla tastiera) e TEL5-32 (pagina aperta che non si aggiorna) `fixed` il 2026-12-24, da provare sul Galaxy · TEL5-27 (orari in UTC) `verified-fixed` il 2026-12-24 · TEL5-26 (backup automatico) `fixed` il 2026-12-24, sul Galaxy provato in parte (`docs/CHECKLIST.md` §5) · TEL5-30 (campi bassi) `fixed`, da provare sul Galaxy · TEL5-31 (uscire durante «Prova adesso»), **TEL5-33 (la tastiera cambiava le passphrase sotto i pallini)**, TEL5-34 (l'impronta che non tornava) e TEL5-35 (registro doppio) `verified-fixed` il 2026-12-24 · TEL5-36 (appunti per la valutazione di UI e UX) `reported` · **TEL5-38 (torna a prima del ripristino)** `fixed` il 2026-12-29, da provare sul Galaxy · TEL5-37 (nessuna traccia di un «Prova adesso» non riuscito) e TEL5-39 (il blocco che si alzava da solo) `fixed` il 2026-12-24

**Trovati in F1 (sezione "Onda F1")**
- **F1-PERF1** — la Home con 300 righe: era ≈ 3,8 s a caldo contro il budget di 500 ms (E9/E20); ora ≈ 115 ms in
  headless con la lista piatta virtualizzata (branch `f2-perf1-home`) · `fixed`, manca la verifica a schermo · **F1-SEC1** — `recordum.db`/`-wal`/`-shm` nascevano 0644: `fixed` in F2c (0600, verifica a schermo) · **F1-RAIL1** — `fixed` il 2026-12-22 · **F1-ICON1** — il glifo
  "riduci a icona" era vuoto: misurato e `fixed` (verifica a schermo su Windows)
- Informativi: F1-1, F1-2, F1-3, F1-5, F1-8, F1-9, F1-10, F1-DND1, F1-LOG1 · `reported`

**Trovati in F2c (sezione "Onda F2c")** — F1-SEC1 e RV-5 sono `fixed` (verifica a schermo su GNOME); il pulsante Impostazioni
di F1-RAIL1 è riacceso. Nuovi, tutti `reported`: **F2c-1** "Apri cartella" mancante (`fixed`) · **F2c-2** (`fixed`) quiesce di tutti gli utenti del DB durante un
restore (il tick dell'auto-backup è uno) · **F2c-3** modo del file dopo un restore (`fixed`) · **F2c-4** "ricorda" scaduta che si completa dopo un "Dimentica" (`fixed`) ·
**F2c-5** avviso di timeout impreciso (`fixed`) · **F2c-6** stringhe inglesi preesistenti (`fixed`) · **F2c-7** "Salva" silenzioso (`fixed`) ·
**F2c-8** stato della pagina col portachiavi irraggiungibile (`fixed`) · **F2c-9** rekey e sblocco senza cancello (`triaged`: nessun caso reale oggi).

**Trovati in F2d-1 (sezione "Onda F2d-1")** — tag e foto nelle voci del diario, schema 2.19. `fixed` dal giro finale: **F2d1-1** voce
di sole foto non modificabile · **F2d1-2** nomi della riga Tag non validi inline · **F2d1-3** minori M1-M7. `triaged`, da decidere o
da fare: **F2d1-4** miniature sul thread UI (accettato dall'autore, si rivede col test di F2d2-9) · **F2d1-5** pulsanti del
composer durante una modifica (`fixed`: spenti durante una modifica) · **F2d1-6** `BeginEdit` su un'altra riga scarta la modifica aperta (`fixed` in F2d-2) · **F2d1-7** chip dei tag in
Cronologia (`fixed` in F2d-2) ·
**F2d1-8** decodifica JPEG scalata · **F2d1-9** import al primo avvio senza avanzamento · **F2d1-10** log di salvataggio solo su
`Debug.WriteLine` (`fixed`) · **F2d1-11** "#pra" nella riga Tag senza Crea · **F2d1-12** CrashLoggerTests su Windows (`fixed` nel test) ·
**F2d1-13** minori rimandati.

**Trovati in F2d-2 (sezione "Onda F2d-2")** — editor del diario della sera. `fixed` dal giro finale: **F2d2-1** la bozza di una
modifica non sopravviveva alla riapertura (né a un clic sul giorno già scelto) · **F2d2-2** Cronologia ferma dopo la modifica di
una voce · **F2d2-3** minori M1-M4 · **F2d2-4** editor invisibile senza `Markdown.Avalonia` (tema di AvaloniaEdit mancante).
`triaged`: **F2d2-5** foto senza riferimento non rimovibili in modalità diario (`fixed`: × in modifica) · **F2d2-6** bozza non legata a
un giorno (`fixed`: la bozza ricorda il giorno) · **F2d2-7** gesto Nota veloce dopo un crash perde la parte di modifica · **F2d2-8** export raggiungibile
(`fixed` il 2026-12-22) · **F2d2-9** un editor completo per voce, senza virtualizzazione · **F2d2-10** "Aggiungi foto" della nota
veloce durante una modifica · **F2d2-11** minori rimandati.

**Direzione visiva, onde 2a e 2b (sezioni in fondo)** — UX2A-1, 5, 6, 8, 9 `fixed` in 2b, poi UX2A-2, 4, 7; resta UX2A-3. Di
2b: **UX2B-1…8** `fixed` (2, 3 e 4 a dicembre); i minori **UX2B-M1…M25** ·
`reported` (salvo M5, M6, M11 per metà, `fixed`).

**Direzione visiva, onda 3a (sezione in fondo)** — **UX-11** e **UX-12** `fixed`; **UX3A-3** `fixed` nel Task 7;
**UX3A-2** `fixed` nell'ondata finale (con metà di M4 e di M5); **UX3A-1** e **UX3A-Q1…Q4** `fixed` nell'onda "Giornata".
**UX3A-5** `fixed` il 2026-12-22. Aperti: **UX3A-4** (verifica a schermo del ⋮) e i minori **UX3A-M1…M6** ·
`reported`; accettati **UX3A-A1…A4** · `triaged`.

**Onda "Giornata" (sezione in fondo)** — **A1–A4** e **B1–B6** `fixed`; **GIO-3**, **GIO-6**, **GIO-7**, **GIO-9** e **GIO-12…15** `fixed`; **GIO-2**, **GIO-4** `fixed` il 2026-11-17. **GIO-11** `fixed` anche nelle sottoscrizioni della Home il 2026-12-01 (`telefono-onda4`, Task 12); **GIO-1**, **GIO-5**, **GIO-8** `fixed` il 2026-11-17 (`agy-minori`), **GIO-10** `fixed` il 2026-11-18 (`gio10-abstinence-screen`); dalla revisione dei PNG con l'autore
(2026-11-16) **GIO-16…20** `fixed`, **GIO-21** nascosto e in ROADMAP, **GIO-23** `fixed` (2026-11-18, `gio23-scales`), **GIO-22**, **GIO-24**, **GIO-25** `fixed`. Fuori dall'onda: **B7** e **B8** `fixed` il 2026-11-19 (`gio11-minori`); **B9** chiuso dall'autore il 2026-11-16 (i valori restano nel colore dell'abitudine).

**Trovati in F2a (sezione "Onda F2a")**
- **F2a-WPF1** — il ✎ delle registrazioni in WPF non fa nulla · `reported`
- **F2a-1**, **F2a-2**, **F2a-8** — superate (colonne del gruppo, periodi della Cronologia, cifre in testa) · **F2a-3** — il cronometro di cella di una serie compare nella barra dei timer
  e il suo Stop registra una durata (CM-4) · **F2a-4** — il purge toglie `active_timer` senza evento: la barra tiene una riga
  morta il cui Stop lancia · **F2a-5** — Presentation traccia con `Debug.WriteLine`: in Release i guasti in background sono
  invisibili · `fixed` · **F2a-6** — F0-Y2 `fixed` nel calendario Avalonia; W2V-4/U4 **non** risolti (vedi sotto) · **F2a-7** — rinomina dalla Home non arrivava all'intestazione · `fixed` · **F2a-9** — il flip di Ripetibile non pubblica `HabitUpdated` · **F2a-10** — `ActiveTimerService.StopAsync` non atomico · `fixed` · **F2a-11** — eccezioni dei comandi async → `CrashLogger` `Handled=false` · `fixed` · **F2a-12** — `TimerStatusBarViewModel` transient con `IHabitNodeService` scoped (F2a-9 e F2a-12 `reported`) · stati: F2a-1…F2a-5 `reported`, F2a-6 `fixed` solo per F0-Y2 (W2V-4/U4 `reported`)

**Trovati e chiusi in F2b (sezione "Onda F2b")**
- **F2b-1** — l'orario di reset cambiato su un gruppo non arriva ai tab aperti dei figli · **F2b-2** — "Date fisse" dell'obiettivo
  `fixed` il 2026-12-22 · **F2b-3** — il colore di una nota si scrive e pubblica
  a ogni `PointerMoved` · `reported` · **F2b-4** — le sezioni di Configura non occupavano la colonna · `fixed` ·
  **F2b-5** — l'intestazione della Home stretta sovrappone "Nuova" e "Archiviate" · `fixed` (direzione visiva, onda 1)
- Esiti dei finding di F5 chiusi su Avalonia: **A8, A12, W2V-9, W2V-19, F1-5** `fixed`; **F1-RAIL1** e **W2V-11** `fixed` a dicembre; **W2V-16, W2V-18** da ricontrollare a schermo.

**Da ricontrollare sulle schermate Avalonia, onda per onda**
- **F1 Home** — W2V-2 (zero-state muto), W2V-3 (nomi tagliati senza ellissi), A7 (zona destra della riga tagliata
  nell'albero stretto), F0-12 (banda bianca in tema scuro), W2V-7 (conferma: su Avalonia è già una finestra nostra)
- **F2 Registrazione** — la sezione §3 della checklist del pass visivo (tap counter, somma, cronometro, export)
- **F3 Dettaglio** — W2V-4 (il cerchietto copre il numero del giorno), U4 (numero scentrato nel cerchio della heatmap),
  R8 (la card Goal non porta a Configura)
- **F4 Diario** — (W2V-8 `fixed`) B14 (editor di completamento o colonna Note)
- **F5 Configura e builder** — (anticipati in F2b: A8, A12, W2V-9, W2V-19 `fixed` su Avalonia) W2V-16 e W2V-18 (da ricontrollare a schermo), W23-VF4 (il cronometro non
  si scopre dal builder), W23-VF5 (le abitudini "cronometro" di prima restano escluse)
- **F6 Impostazioni, backup, export** e **F7 Grafici** — F0-8, F0-10, A4 = W23-VF7 e W1a-VF1 `fixed` il 2026-12-22, da guardare
  a schermo (sezione 6 della checklist)

**Le decide il dogfooding — questioni di modello**
- **CM-1** — "ripetibile" inerte sui tap-counter · **CM-2** — Sonno: totale o sessioni · **CM-3** — durata e unità
  separate (in parte risolta: l'unità è obbligatoria) · **CM-4** — più metriche durata e più cronometri (`active_timer` è
  UNIQUE per abitudine) · **W23-VF8** — il badge del calendario conta le occorrenze, il totale somma · **CM-5** — ripartire
  da soli dopo una ricaduta

**Verso il pubblico — dopo F8**
- **F0-14** — le notifiche si configurano ma nessun motore le fa scattare (E14)
- **F0-6** — l'app in inglese di default (il selettore di lingua c'è già) e il seeder demo
- **0.3-residuo** — auto-backup osservato nel tempo; passphrase opt-in provata con un backup fresco
- **R5, A10** — accessibilità: nomi e pattern di automazione nelle onde, l'audit completo dopo la v1.0

**Ambiente e note informative**
- **W24-E1** — la suite WPF in parallelo può appendersi: la CI la serializza, e sparisce con WPF a F8
- **F0-F1** — `SemiBold` risolve sul Bold (Source Serif 4 è spedito senza il peso 600) · **F0-M6** — nomi di file e tipi
  poco scopribili · **F0-T1** — la fixture `FakeReferenceData` ha una scala 1-5 con Min/Max a 0
- **A11** — click sintetici sull'albero WPF senza effetto: superato insieme a WPF

**Chiuse dallo spegnimento della WPF (2026-11-24)** — le voci aperte che riguardano solo viste o test WPF: **F2a-WPF1**,
**W24-E1**, **A11**, **F0-T2** (la WPF e i suoi test non esistono più; le voci restano com'erano).

**Chiuse, anche dove il titolo più sotto dice ancora "aperto"**
- **B1** (salvataggio note) `fixed` · **B11** (builder e registrazione) `verified-fixed` · **B-calYearRender**
  `verified-fixed` · **CR8** chiuso dalla migration `AbstinencePeriodV212` · **U3, U5** `verified-fixed` · **U6, U8, U10**
  fatti nelle Onde 2.1, 2.3, 2.2 · **F0-13** (selezione o completato, Onda 2.2) · **A6** (parola del tipo tolta, 2.1-bis)
- **Superate**: **B2** (tema dell'editor Toast UI: l'editor sparisce con F4) · **B3** ("tante altre cose non
  funzionano", maggio: triata voce per voce da allora)

## Voci ancora aperte da sezioni archiviate

- **F0-10 — Errore restore mostrato come codice grezzo** · `fixed` (2026-12-22, `e10290c1`: ogni errore ha la sua frase, `RestoreDialogViewModel.Readable`; "passphrase sbagliata o file rovinato" quando non si può distinguere) · il dialog mostra "invalid_passphrase" in grigio semi-illeggibile: è `ErrorMessage = ex.Code` (raw, non localizzato) invece del messaggio; e per un file corrotto è anche fuorviante (AES-GCM non distingue passphrase errata da file danneggiato — il messaggio giusto è "passphrase errata **o file danneggiato**", che infatti esiste già in `AesGcmBackupCipher.cs:119` ma non arriva alla UI). Stessa famiglia UX di F0-8.
- **F0-12 — Banda bianca spontanea sulla testata Home in tema scuro** (`verified`, screenshot + conferma autore "sto facendo tutto col tema scuro"): l'intera fascia alta (titolo "Recordum", tab Attive/Archiviate/Cestino, +Nuova, sfondo dietro la riga filtri) è apparsa **bianca** mentre righe/sidebar/resto restavano scuri. Trigger non identificato (nello screenshot era attivo il tooltip "Grafici" del ribbon; Home a piena larghezza, nessun tab workspace aperto). Da riprodurre/triage: qualche superficie della testata Home perde il `DynamicResource` del background? Gravità **media** (theming, visibile subito).
- **W1a-VF1 — LiveCharts2 incoerente su tema scuro** · `fixed` (2026-12-22, `1fd6f837`: LiveCharts non c'è più, i grafici si disegnano coi colori dell'app) · I grafici trend+hourly (Task 7-8, LiveCharts2) rendono con assi/label/gridline in grigio chiaro (`#E0E0E0` / `#C0C0C0`) che risultano invisibili su sfondo scuro tema app. Il componente LiveCharts2 non sta ricevendo il tema dell'app o non ha overrides per dark. **Impatto**: Detail screen illeggibile; nessun crash. **Onda di fix proposta**: Onda 3 (polish coerenza estetica dual-theme). **Workaround**: forzare LiveCharts2 a usare il tema app via probing `IsDarkTheme` del builder (Task 12) e delle viste di dettaglio; o fork i render renderer per dark.

### 0.3-residuo (deferiti con motivo)
- ~ **Auto-backup scheduler**: scatta ogni `frequency_days=7` — non osservabile in sessione; verificabile guardando lo storico backup in Impostazioni tra qualche giorno d'uso. Coperto da unit test (`BackupSchedulerHost`).
- ~ **Passphrase opt-in DPAPI→passphrase**: transizione one-shot che ri-cifra il DB — rischiosa da provare a metà sessione di verifica; da testare a parte (con backup fresco in mano) prima dell'Onda 4.

### B14. Journal — editor di completamento vs colonna Note (design)
- **Stato**: `reported` (2026-06-08) — **deferito per scelta utente** ("pensiamoci dopo al journal").
- **Sintomo**: in un'abitudine Journal la tab Abitudine mostra sia l'editor journal (QuickAdd) sia il blocco "Nota del giorno"; scrivendo nell'editor e salvando, **niente compare nella colonna Note**.
- **Non è un bug/regressione**: il Journal registra **`Completion`** con corpo markdown (visibili in Abitudine/Dettaglio), la colonna Note mostra entità **`Note`** — due archivi distinti. Serve una **decisione di design** (es. nascondere DayNote sulle abitudini Journal, o unificare journal-entry↔note). Da brainstorming quando si riprende.

## Come segnalare un nuovo bug

Quando ne incontri uno, copia il template qui sotto in una nuova voce `B<N>` (bloccante) o `R<N>` (rifinitura) sopra. Più dettagli = meno round-trip di domande.

```markdown
### B<N>. <Titolo breve, < 60 caratteri>
- **Stato**: `reported`
- **Quando**: 2026-MM-DD
- **Steps**:
  1. <ogni passaggio per riprodurre, dall'avvio dell'app>
  2. ...
- **Atteso**: <cosa dovrebbe succedere>
- **Osservato**: <cosa succede davvero — sintomo visibile>
- **Screenshot**: <path o "incolla in chat"> (opzionale ma molto utile per bug visuali)
- **Ambiente**:
  - Theme: <System | Light | Dark>
  - WebView2 Runtime installato: <yes/no, vedi Help → Diagnostic info>
  - Schema version: <da Diagnostic info>
  - Branch + SHA: <da Diagnostic info>
- **Note**: <qualsiasi info collaterale: prima funzionava? è successo dopo un'azione specifica? log/stack trace allegata?>
```

**Diagnostic info** (Help → Diagnostic info, dialog modale): copia-incolla l'output e hai l'intera sezione "Ambiente" già compilata.

**Log di crash**: se l'app cracha, `%LocalAppData%\Recordum\logs\recordum.log` ha lo stack trace appeso. Incollalo nella sezione "Note".

---

## Rifinitura R1-R10 (stato di ciascuna nell'indice in testa)

### R1. Theming Pass 2 — chrome flat per Button/TabItem/ComboBox
- **Stato**: `fixed` (Theming Pass 1→3, vedi CLAUDE.md Fase 4; tracker allineato 2026-06-11) — Button/TabItem/ComboBox hanno ControlTemplate flat in `BaseStyles.xaml` (Border + ContentPresenter, hover/focus all'accent).
- **Scope (storico)**: BaseStyles Pass 1 (commit `6a15cea`) cabla solo Foreground; il `ControlTemplate` Aero di Button/TabItem/ComboBox usa un gradiente chiaro hardcoded. In dark mode il testo è leggibile ma lo sfondo bottone resta light-gradient = ugly.

### R2. WebView2 fallback UX
- **Stato**: `fixed` (tracker allineato 2026-06-11) — banner di guida con Hyperlink al download del Runtime già presente sopra `HabitScreen` (`HabitScreen.xaml`, `Editor_WebView2_NotAvailable_*`), visibile quando `Availability.IsAvailable=false`.
- **Scope (storico)**: se WebView2 Runtime non è installato, l'editor cade su `TextBox` senza preview markdown. Aggiungere banner di guida con link diretto al Runtime download.

### R3. Toast UI toolbar — opzioni mancanti
- **Stato**: `fixed` (2026-06-09, commit `ce155fe`) — aggiunti `task`/`table`/`codeblock`; source-view già nativo (mode-switch). `image` escluso (no `addImageBlobHook`). Vedi "Blocco limature 2026-06-09 (sera)".

### R4. BackupSchedulerHost — start delay configurabile
- **Stato**: `fixed` (tracker allineato 2026-06-11) — `BackupSchedulerHost` legge `BackupSchedulerOptions` iniettabile (`InitialDelay`/`Interval`); i default sono già reattivi (InitialDelay 2 min, Interval 30 min, "Defaults favour responsiveness"). Configurabile via DI in `ServiceRegistrar`.
- **Scope (storico)**: il fix di M3.10b era "wait one tick = 60min prima del primo run". Per polish: rendere il delay configurabile (es. 5min default per esperienza utente più reattiva).

### R5. Accessibility / keyboard navigation
- **Stato**: `fixed` parziale (2026-06-09, commit `c9442e4`) — color/icon picker resi keyboard-accessible (focus/Invio-Spazio/Escape + AutomationProperties.Name). **Resta aperto** l'audit app-wide: focus order, tab traversal su tutte le view, AutomationPeers, contrasto colori WCAG, nav-tastiera dei controlli custom. Effort separato (candidato milestone/brainstorm dedicato).

### R6. CLAUDE.md ridotto — strategia di consultazione dei file companion
- **Stato**: `fixed` (questo commit) — `CLAUDE.md` rimosso le sezioni storiche, ora pointer a `docs/MILESTONES.md`. Tracker bug in questo file.

### R8. La card Goal non ha più una CTA "apri Configura"
- **Stato**: `reported` (2026-08-08, emerso pulendo A9).
- **Scope**: `GoalProgressCardViewModel` portava un `OpenConfigureRequested` + `OpenConfigureCommand` senza alcun binding XAML né subscriber: la scorciatoia "da qui vai a configurare il goal" era stata pensata e non esiste in interfaccia. Ho **rimosso il codice morto** invece di lasciarlo (dava l'illusione che la feature ci fosse), ma la lacuna d'interfaccia resta: dalla card del goal non c'è modo di saltare alla sezione Goal di Configura.
- **Perché non l'ho ricablato**: aggiungere la CTA significa decidere dove sta il pulsante e come si presenta — giudizio a schermo, e stiamo rimandando le verifiche visive. Da valutare insieme al giro estetico (Onda 3) o quando si guarda la card Goal.

### R7. Template seed "Workout log" — metrica durata senza unità
- **Stato**: `fixed` (2026-08-08, commit `bc23e5a`) — migration data-only **v2.16** `WorkoutLogUnitV216`: il payload seed dichiara `"unit":"minutes"` e `schema_version` sale a 2.16. `SaveAsTemplateAsync` è protetto da `CanLaunch` (guard **anche dentro il metodo**: `AsyncRelayCommand.ExecuteAsync` non consulta `CanExecute`), quindi il giro salva→istanzia non aggira più il gate — chiude anche il "correlato" qui sotto. Test di guardia: uno percorre **tutti** i template ufficiali e fallisce su qualsiasi metrica `Seconds` la cui unità non sia temporale, così un template aggiunto in futuro non può ripetere l'omissione. **Le abitudini già istanziate dal vecchio template conservano la metrica senza unità**: sono dati utente, coperti dalla decisione "nessun backfill". Trovato dalla review finale del giro "unità durata obbligatoria".
- **Scope**: `HabitTemplateSeed.cs:21` definisce `{"name":"Duration","type":"Seconds"}` senza chiave `unit`, e `HabitTemplateService` lascia `UnitOfMeasureId = null` quando il codice unità manca. Dal 2026-08-07 il builder impedisce di *creare* una durata senza unità e Configura ne assegna una, ma istanziare questo template ufficiale continua a produrre esattamente l'oggetto che la regola vuole rendere impossibile — su ogni installazione nuova, non solo sui dati legacy.
- **Perché non è stato chiuso nello stesso giro**: il seed è `HasData`, quindi correggerlo richiede una migration data-only (stile `SleepRepeatableV215`), esplicitamente fuori dai vincoli di quel piano. Una chiave JSON di distanza dalla correttezza.
- **Correlato**: `HabitBuilderViewModel.SaveAsTemplateAsync` non è protetto da `CanLaunch`, quindi si può salvare un template con un campo Tempo senza unità che non si potrebbe lanciare — il gate del builder è aggirabile col giro salva→istanzia. Simmetrico al buco preesistente sulle scale.

### R9. Il giorno di appartenenza è il giorno **UTC** (e `reset_time` non lo consuma nessuno)
- **Stato**: `fixed` (2026-09-09, branch `r9-day-boundary`) — spec `2026-08-19-day-boundary-design.md`, piano `2026-09-07-r9-day-boundary.md`, 12 task. **Nessun cambio di schema**: `schema_version` resta 2.17, i dati restano istanti, il giorno resta un'interpretazione.
- **Forma della soluzione**: un valore puro `DayBoundary` in Core (`DayOf` / `Today` / `StartOf` / `NoonOf` / `RangeOf`, sincroni, senza I/O) prodotto da `IResetTimeResolver` — che prima non aveva **un solo chiamante**. Si risolve una volta in cima a un'operazione e si passa giù: i servizi Data lo risolvono da sé (le firme pubbliche non cambiano, i ~20 call site restano intatti), i VM WPF lo ricevono come parametro da chi carica la schermata. Convertiti **58 siti di famiglia A** (istante → giorno) e **~20 di famiglia B** (giorno → finestra di query): convertire solo la prima avrebbe dato bucket giusti che pescano da finestre sfalsate, cioè un risultato peggiore di prima.
- **`reset_time` adesso ha un consumatore.** Era configurabile in due punti d'interfaccia — Impostazioni → Generale e la sezione ResetTime dell'editor — e non cambiava il comportamento di niente (stessa forma di F0-14 per le notifiche). È la prima volta che quella manopola fa qualcosa, ed è la cosa da guardare per prima nella verifica a schermo.
- **Rischio dichiarato, non scoperto**: passando da UTC a locale **lo storico si ri-interpreta**. Ogni registrazione fatta fra mezzanotte e l'offset locale cambia giorno, e con essa streak, heatmap ed export del passato: **un numero di streak può cambiare al primo avvio dopo l'aggiornamento**. È corretto — prima erano nel giorno sbagliato — e **non è una regressione**.
- **Conseguenza scelta della spec §6**: `reset_time` **resta fuori da `HabitConfigHistory`** (è un setting, non uno stato versionato), quindi cambiarlo **ri-interpreta anche lo storico**, non solo il futuro. È il prezzo dell'alternativa scelta — i dati sono istanti — e va detto all'utente che sposta il reset: i numeri del passato cambieranno sotto i suoi occhi.
- **Backfill una tantum**: solo le retroattive esistenti, ri-stampigliate a mezzogiorno locale del giorno che già dichiarano (`RetroactiveNoonBackfill`, nell'`ApplicationInitializer`, idempotente, guardato da un AppSetting che nasce alla prima scrittura). Le registrazioni live non si toccano: l'istante è l'istante.
- **Guard**: `DayDerivationGuardTests` rilegge tutto `src/` e fallisce se ricompare un `DateOnly.FromDateTime(...)` o un `.UtcNow.UtcDateTime.Date` fuori da una whitelist di sei siti, ognuno con la sua ragione scritta. `DayBoundaryParityTests` prova che heatmap, calendario, streak, andamento ed export dicono **lo stesso giorno** sugli stessi dati, con reset 00:00 e con reset 04:00, e attraverso il cambio d'ora.
- **Nota per il pass visivo dell'Onda 2, ancora aperto**: le voci §1-§3 della checklist che riguardano cifre e strisce vanno **riguardate dopo R9** — i numeri possono essere cambiati, e legittimamente.
- **Diagnosi allargata (2026-08-19)**: il titolo originale sottostimava. Le registrazioni si stampigliano `clock.UtcNow.UtcDateTime` e si bucketizzano per **data UTC**, quindi in Italia d'estate una registrazione delle 00:30 del 19 **finisce nel 18** — in streak, heatmap, calendario, andamento ed export. Il sistema è coerente in UTC, per questo non produce spazzatura evidente. In più, su 55 punti che derivano un giorno da un istante, **14 calcolano "oggi" in UTC e 9 in locale**: fra mezzanotte e le 02:00 la striscia "Oggi" e il calendario indicano D mentre i dati atterrano su D−1. `reset_time` è la rifinitura configurabile di un confine che non è ancora nemmeno locale.
- **Decisioni prese**: un solo risolutore (locale + cascata `reset_time`) come **valore risolto una volta + funzione pura** in Core, con versione batch per le aggregazioni multi-abitudine; retroattive nuove salvate a **mezzogiorno locale**; **backfill** delle sole retroattive esistenti come passo di manutenzione una tantum allo startup (non una migration: `datetime(…,'localtime')` di SQLite è inaffidabile sulle date passate). Nessun cambio di schema.
- **Scope**: `IResetTimeResolver` è registrato in DI (`ServiceRegistrar.cs:112`) e **non ha un solo chiamante in tutto `src/`**. Il calendario e la heatmap bucketizzano le registrazioni con `DateOnly.FromDateTime(c.CompletedAt)` (`CompletionService.cs:204`, `GetDailyMagnitudeAsync`), cioè mezzanotte civile; gli evaluator di streak (`Services/Evaluators/*`) e le policy di recovery non nominano `ResetTime`. Quindi `reset_time` si configura in due punti d'interfaccia — Impostazioni → Generale (`GeneralSettingsViewModel`) e la sezione ResetTime dell'editor — e **non cambia il comportamento di niente**. Stessa forma di F0-14 (notifiche configurabili senza motore).
- **Non è una regressione**: `docs/MILESTONES.md:152` lo dichiara esplicitamente rimandato — *"L'engine bucketizza per `CompletedAt` calendar date; il bucketing local-by-reset (consumo di `IResetTimeResolver`) arriva in milestone successiva quando 'today' sarà rivisitato"*. Quella milestone non è mai arrivata.
- **Sintomo che si vedrà nel dogfooding**: con reset alle 04:00, una registrazione delle 02:30 conta per il giorno prima nelle *intenzioni* dell'utente ma viene dipinta sul giorno dopo in calendario e heatmap, e lo streak la assegna al giorno civile. Colpisce esattamente chi il reset lo imposta (chi si corica tardi).
- **Perché non si chiude da solo**: tocca streak, heatmap, calendario ed export insieme, e ha un bivio di prodotto vero — o si consuma il risolutore ovunque, o si decide che `reset_time` riguarda **solo** lo streak e si toglie la promessa dall'interfaccia. Sede naturale: **Onda 2.9** ("verità sul core abitudini"), che già ha reset-time nella matrice di parità.
- **Dipendenza**: la spec `docs/superpowers/specs/2026-08-19-calendar-lens-design.md` §7 assume R9 risolto.

### R10. "Oggi" calcolato in UTC nei marker dell'astinenza
- **Stato**: `fixed` (2026-09-09) — chiuso **per costruzione** da R9: i marker e il navigatore ricevono ora lo stesso `DayBoundary` dallo screen, e il guard impedisce che ne ricompaia un secondo. Il test `DetailDayBoundaryTests.Abstinence_markers_use_the_same_today_as_the_calendar` confronta le due superfici fra loro invece di guardarne una due volte: la cella marcata "oggi" dalla griglia e il giorno con cui la colorazione ha chiuso il periodo aperto devono nominare lo stesso giorno.
- **Scope**: `HabitScreenViewModel.BuildAbstinenceMarkersAsync` calcola `var today = DateOnly.FromDateTime(_clock.UtcNow.UtcDateTime)` (`HabitScreenViewModel.cs:915`), mentre `CalendarNavigatorViewModel` costruisce il proprio `_today` convertendo in ora locale (`TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow.UtcDateTime, clock.LocalTimeZone)`). In Italia (UTC+1/+2), fra mezzanotte e le 01:00/02:00 locali i due "oggi" sono **giorni diversi**: la classificazione clean/lapse/gap dei periodi e l'evidenziazione della griglia si disallineano di un giorno.
- **Fix**: usare la stessa conversione locale del navigatore. Il test lo vuole con un `IClock` fissato a un istante notturno in un fuso positivo.
- **Correlato**: R9 (stessa famiglia — "quale giorno è questa registrazione").

---

## Audit interattivo 2026-07-11 (sessione Claude: code audit + navigazione UIA + screenshot)

> Contesto: durante la verifica dell'Onda 2.1 l'autore ha segnalato (a) Configura vuota, (b) Mood senza scala, (c) serie non salvabile, (d) chart builder "non c'è niente qui". Audit condotto navigando l'app via UI Automation con cattura schermo. Branch `wave-2-1-home-row`.

**Fixati in sessione (commit sul branch):**
- **A1 — Colonna Configura vuota (editor mai caricato)** · `fixed` (commit `9af35e0`) · Il wiring che caricava `HabitEditorViewModel` quando la colonna si apre viveva in `MainWindowViewModel` ed è andato perso nel passaggio alla workspace shell (`fdb6c2e`): `ConfigureRequested` non aveva più subscriber → la colonna mostrava un editor mai caricato (nome vuoto, chip "azione", zero sezioni). Ora lo screen carica l'editor su apertura chip, su load con colonna già aperta, e su switch di soggetto. Test `HabitScreenEditorWiringTests` (3). **Verificato a schermo**: Mood → Configura mostra tutte le sezioni inclusa "Riga Home".

**Riparazione dati (danno da bug ComboBox, fix codice in `4d01f9c`):**
- **A3 — Dati azzerati dal wipe pre-fix** · Mood: `ScaleTemplateId` ricollegato a "Mood Scale (1–5)" **in sessione via UIA, verificato**: il quick-add è tornato **slider** con etichette Pessimo…Ottimo (le etichette custom su `labels_json` erano sopravvissute — vivono sulla metrica). **TODO autore**: ri-selezionare l'**unità di misura** nelle Metriche dei counter toccati (Acqua, Allenamento, Lettura, …) — probabile causa del "non riesco a salvare la serie su Allenamento"; se dopo il re-link il salvataggio serie fallisce ancora, aprire finding separato.

**Findings nuovi `reported` (da triare):**
- **A6 — Riga Home: etichetta tipo ridondante e in lingua mista** · Colonna 2 del template riga (`HabitRowTemplate.xaml` ~57) mostra la parola del tipo ("azione"/"contatore"/"journal"/"stato") accanto alla nuova cifra chiave 2.1 — ridondante, e "journal" non è localizzato come gli altri. Candidata a rimozione o spostamento in tooltip.
- **A7 — Albero ristretto: zona destra righe tagliata in modo incoerente** · Con la sidebar stretta (tab aperta) alcune righe mostrano ancora ☐/+, altre li perdono (dipende dalla larghezza di striscia/cifra). Serve una regola di collasso coerente (es. nascondere prima la striscia, poi la cifra, mai ☐/+).
- **A8 — Sezioni editor sbordano dalla colonna Configura** · Il contenuto delle sezioni non si adatta alla larghezza colonna: il ComboBox "Scala" è largo 600px e finisce **oltre il bordo destro della finestra** (rect UIA 1405..2005 con finestra che finiva a ~1760). Le sezioni furono disegnate per il pane editor largo; in colonna serve MaxWidth/wrap.
- **A10 — Accessibilità UIA** · Item del ComboBox scala espongono `ToString()` come Name (`Recordum.Core.Models.ScaleTemplate`); il bottone chiudi-tab non ha `AutomationProperties.Name`; le righe dell'albero non espongono pattern Invoke/SelectionItem. Impatta screen reader e automazione. *2026-12-24, visto su Windows nell'app di oggi*: vale ancora per le righe della Home, che non hanno nome; i giorni si leggono «✓» e «·», e i pulsanti si chiamano tutti «Registrazione veloce».
- **A11 — (da confermare con mouse reale) click sull'albero senza effetto dopo l'apertura di una tab** · Nella sessione automatizzata, dopo la prima apertura tab i click sintetici su righe/chevron dell'albero non selezionavano/aprivano più nulla, mentre i pattern UIA (toggle chip, Invoke "+", combo) e i click nella zona workspace funzionavano. Sospetto artefatto dei click sintetici contro `TreeDragDropBehavior` (down/up senza movimento), ma **l'autore verifichi col mouse**: apri una tab, chiudila con ✕, poi clicca un'altra riga — se non si apre nulla, promuovere a bug alto. *(Verifica autore 2026-07-11: navigazione usata normalmente senza lamentele → con ogni probabilità artefatto sintetico; declassato, si chiude alla prossima sessione di verifica.)*

**Esiti verifica autore 2026-07-11 (screenshot, dopo i fix A1/A2):**
- ✅ Configura si popola e segue il soggetto (A1 ok); fix anti-wipe regge; **serie su Allenamento di nuovo salvabile** (screenshot: modulo serie "Minuti 12" attivo); Charts custom: creato un grafico, tipologie apprezzate; Mood ripristinato (riga Home mostra "stato Ok").
- **A12 — Sezioni editor: salvataggio non percepibile** · `reported` (UX) · L'autore cerca "un tasto per salvare" nelle Metriche: l'editor **autosalva a ogni modifica** (`OnUnitOfMeasureIdChanged` → `UpdateAsync`; status Salvataggio→Salvato in fondo alla colonna) ma l'affordance è invisibile — lo status è fuori viewport quando la sezione è in alto. Candidato: status "Salvato ✓" inline per-sezione o vicino al campo modificato.
- **A4 (esteso) — Trend/orario del Dettaglio vuoti ANCHE per i counter** · Screenshot Acqua (seed demo ~100 giorni): trend e "Ora del giorno" = griglia bianca vuota, assi compressi, nessuna serie né empty-state "Dati insufficienti". La **schermata Charts custom invece renderizza** → il difetto è nel percorso Dettaglio (`TrendChartViewModel`/`HourlyHistogramControl` + `ITrendQueryService`), non in LiveCharts2 in sé. Possibile regressione post-1a (merge 1b/2.0/2.1) o dataset non colto dalla query. **Direzione approvata dall'autore**: vuole "semplici grafici x-y" coerenti — candidata unificazione del Dettaglio sul renderer del ChartEngine (stessa estetica + dark theme risolto una volta sola). Priorità alta: da triare prima/durante Onda 3.
- **A5 (confermato anche su Acqua)** — le due righe inferiori della heatmap annuale verdi ovunque anche per Acqua; pattern identico a Mood → bug di mapping riga/giorno del `YearHeatmap`, non dato del singolo habit.



## Onda 2.3 — pass visivo 2026-07-28 (W23-VF1…VF8) + chiusura 2026-08-07

> Contesto: pass visivo dell'Onda 2.3 (U8 registrazione) sul branch `wave-2-3-registration`. Evidenza
> in `docs/verification/2026-07-28-wave-2-3/` — 8 screenshot + `REPORT.md`. **La cartella è in
> `.gitignore`**: è evidenza locale, non storia del repo, e quella è l'unica copia.
> Nessuno dei `fixed` qui sotto è ancora `verified-fixed`: il pass visivo di conferma è da fare.

**Chiusi in codice:**

- **W23-VF1 — Quattro numeri diversi per lo stesso giorno su un tap-counter** · `fixed` (commit `3cec5d1`) · Due cause indipendenti che si sommavano: nel Data mancava il fallback "conta le occorrenze" per un counter nudo (senza metriche), e il `DayCount` del quick-add a tap non veniva mai riallineato dopo una registrazione. Riga Home, striscia "Oggi", badge calendario e totale Dettaglio divergevano fra loro.

**Rimandati al giro sul modello counter** (questioni **CM-1…CM-4**, v. §"Onda 2.4 — review finale" in fondo al file):

- **W23-VF4 — Il cronometro non è scopribile dal builder** · `triaged` (UX, media) · Il ⏱ nasce solo dal campo "+ Tempo": chi costruisce l'abitudine non ha modo di sapere che esiste.
- **W23-VF5 — Le abitudini "cronometro" pre-esistenti non ricevono niente** · `triaged` (media) · Il gate guarda il *tipo* metrica `Seconds`, non l'unità: un'abitudine costruita prima resta esclusa dalla feature.
- **W23-VF8 — Badge calendario = occorrenze, totale = somma** · `triaged` (domanda di modello) · Non è un bug ma una scelta mai decisa: due numeri legittimi per lo stesso giorno.

**Pre-esistente, non dell'onda:**


**Chiusi nella stessa finestra ma senza numero VF** (emersi analizzando i VF, non dal pass visivo):

- **Goal-actual 60× su metrica durata** · `fixed` (commit `bebfd06`) · Un goal su metrica `Seconds` sommava `value_seconds` grezzi mentre il target era digitato nell'unità: 7,5h leggeva 27000 contro un target di 10. Nuova regola condivisa `SecondsDisplay.ConvertTotal` in Core; goal card ed export convertono; i 3 siti che ricopiavano la conversione a mano ora la chiamano (e guadagnano il guard fuori range che non avevano).
- **Export: valori senza unità, e il goal invisibile** · `fixed` (commit `37ecd8c`, `09b3107`) · Tutti e 5 i formatter stampavano il valore come numero nudo (7.5 senza "hours"; una durata senza unità usciva "27000"). E `GoalActual`/`GoalTarget` esistevano nel modello ma **solo il JSON li emetteva**, perché serializza l'intero model: Markdown/HTML/PDF buttavano via il goal, quindi il fix `bebfd06` era invisibile in ogni formato leggibile. CSV lasciato fuori di proposito dal summary (è il formato macchina a righe).
- **Unità temporale obbligatoria su metrica durata** · `fixed` (commit `7f628c3`→`1d96967`) · Chiude alla radice il caso di VF2 per le metriche nuove. Spec e piano in `docs/superpowers/`; decisioni di modello riassunte in CLAUDE.md §7 e nella memoria `recordum-duration-unit-required`. Vedi **R7** per il buco che resta aperto (template seed).


## Onda 2.4 — review finale (2026-08-09/10): residui parcheggiati + questioni-modello counter

> Contesto: review finale dell'intero branch `wave-2-4-food-diary` (opus, `5d9667a..3925a9e`): due Critical
> trovati e fixati — **C1** WebView2 fantasma (un `ContentControl` con `ContentTemplate` esplicito applica il
> template anche con `Content` null; chiuso con `ContentTemplateSelector`, `1a97aa8`) e **C2** due sezioni di
> Configura che si annullavano su `ui_prefs_json` (nuova merge API `IHabitUiPrefsService.UpdateAsync`,
> `16f6ffb`) — più tre Important (`21038f6`, `f15a8bc`, `17eca02`). Suite alla chiusura: Core 113 / Data 440 /
> WPF 872 / Plugins 66 / ExportEngine 37 / ChartEngine 18 = 1546. I residui sotto erano rimasti solo nella
> prosa di CLAUDE.md §7 e in memorie machine-local: trascritti qui il 2026-08-11 perché il tracker è l'unica
> lista che ogni sessione (e ogni modello) legge.

**Residui della review (nessun secondo giro di fix, decisione 2026-08-10):**


**Questioni-modello counter CM-1…CM-4** (trasferite dalla memoria machine-local
`recordum-counter-repeatability-rethink`; giro di *decisioni* con l'autore, nessuna esecuzione prima; si
adjudicano preferibilmente col dogfooding, E21):

- **CM-1 — Flag "ripetibile" inerte sui tap-counter** · un counter senza metriche ignora il flag, ma
  l'etichetta in Configura promette un comportamento che non c'è.
- **CM-2 — Sonno: totale-vs-sessioni** · il template Sleep ripetibile somma le serie, ma non è mai stato
  deciso se "il valore del giorno" sia il totale o la lista delle sessioni (imparentato con W23-VF8).
- **CM-3 — Metrica durata + unità separata** · la durata è una metrica `Seconds` + unità di visualizzazione:
  rivedere se l'unità debba far parte del tipo (goal-actual 60× e W23-VF2 nascevano esattamente qui; il giro
  "unità obbligatoria" del 2026-08-07 ha tamponato per le metriche nuove, non risolto il modello).
- **CM-4 — Più metriche durata / più cronometri** · `active_timer` ha UNIQUE su `habit_node_id`: il secondo
  cronometro simultaneo sulla stessa abitudine è strutturalmente impossibile oggi.
- **CM-5 — Dopo una ricaduta, ripartire da soli?** (2026-10-30, discussione col piano 2b) · Oggi "Ho ceduto…"
  chiude il periodo e non ne apre un altro: si resta in "ricaduta" finché non si preme "Inizia" (scelta di U9, che lascia
  i periodi usabili come intervalli). In un gruppo, con la regola "fatta = giorno pulito", una ricaduta non ripresa rende
  incompleti tutti i giorni finché non si riparte. Ripartire da soli per tutti romperebbe l'uso a intervalli: semmai una
  scelta dell'abitudine, se l'uso vero la chiede. Nella stessa decisione: se serve un "cronometro generico" e dove
  (un'astinenza usata così, o la sessione con più cronometri di CM-4). Per misurare il tempo di lettura oggi c'è il
  contatore a sessione. `reported`, la decide il dogfooding.

**Gotcha ambiente scoperto durante la verifica pre-merge (2026-08-11):**

- **W24-E1 — Il run WPF completo può appendersi con le collezioni xunit parallele (VM)** · `reported`
  (ambiente, non difetto dell'app) · Due hang riprodotti nella notte 2026-08-10/11: 855 e poi 848 test verdi,
  zero falliti, poi stallo a CPU ferma; il blame-dump nomina in volo `MarkdownEditorControlTests`
  (sonda WebView2), `BootstrapSmokeTests`, `HabitScreenDetailSmokeTests`, `CrashLoggerTests`,
  `BackupRoundTripE2ETests`. Gli stessi 5 gruppi sono verdi in isolamento (24/24) e il run **serializzato**
  (`dotnet test -- xUnit.ParallelizeTestCollections=false`) è **872/872 in 25s**. Sospetti: sonda WebView2
  concorrente + I/O DriveFS. Se si ripresenta: serializzare le collezioni, non inseguire i singoli test.
  (Nello stesso giro: il lock `CreateAppHost` di DriveFS ha rotto una build — `-p:UseAppHost=false` resta
  obbligatorio, come da mappa §9.2.)

---

## Pass visivo unico dell'Onda 2 (2026-08-14) — findings `W2V-*`

Sessione con l'autore sulla build di `main` (`d6cc97e`, schema 2.17), DB **vuoto** → 8 template ufficiali
istanziati + registrazioni su 12/13/14 agosto. Checklist vincolante:
`docs/superpowers/plans/2026-08-11-wave-2-visual-pass-checklist.md`. Evidenza fotografica:
`C:\Users\sonit\Pictures\Screenshots\report_recordum` (7 screenshot, **fuori dal repo** — da spostare in
`docs/verification/2026-08-14-wave-2-pass/`).

**Confermato funzionante** in questo giro (sezioni 1–3 della checklist, per quanto gli screenshot coprono):
serie nominate dai template col rinomina inline (`Night` su Sleep tracker → **W23-VF3 chiuso a schermo**);
durata coerente nei tre posti (`12 minutes` in riga Home e fascia Oggi = aggregato nell'unità, `Duration: 12:00`
nelle Registrazioni = evento singolo come orologio → **il fix 60× regge**); nessuna unità doppiata accanto al
campo (**W23-VF2**); goal di Water intake con barra + `100%`; fascia "Oggi" completa e per-tipo (action:
`Segna come fatto · Streak ×1 · 3% ultimi 30 giorni · di solito verso le 20:00`); calendario con selezionato =
anello e completato = fill; cinque stili di striscia distinti e allineati a destra su tutte le righe.

**Falso allarme scartato dopo lettura del codice**: la banda verde continua di *Stop smoking* a zero periodi
non dichiara 14 giorni di astinenza — i giorni scoperti sono la traccia debole ad alpha 24/255
(`HeatmapStrip.xaml.cs:129-131`). Comportamento corretto.

- **W2V-1 — Le date sono in formato americano dentro un'app in italiano** (`verified`, screenshot + codice).
  Sintomo: `Registrando per: 8/14/2026` e `Nota del giorno 8/14/2026` su ogni tipo. **Non è F0-6** (che chiede
  il problema opposto: poter *presentare* l'app in inglese). Causa: `HabitScreen.xaml:212` (e i 4 gemelli alle
  righe 458/523/673/704) usano `Text="{Binding CompletionDate, StringFormat=d}"`, e `StringFormat` in XAML
  formatta con il `Language` del `FrameworkElement`, che WPF lascia a **en-US** a prescindere da
  `CultureInfo.CurrentCulture`. Le stringhe passano invece dalle `.resx` (`CurrentUICulture` = it) e i numeri
  da `CurrentCulture` in C# — infatti la stessa schermata stampa `Weight: 30,0` con la **virgola** e i timestamp
  delle Registrazioni in ISO. Tre convenzioni contemporaneamente. Fix: override di
  `FrameworkElement.LanguageProperty` con `XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag)`
  in `App.OnStartup` — una riga, ma **va censito ogni `StringFormat` della UI** perché il difetto è di famiglia,
  non di quel binding. Priorità autore: **alta**.
  → **`fixed` 2026-08-17** (mini-giro pre-pass, commit `culture`): `CultureBootstrap.Apply(CultureInfo.CurrentCulture)`
  in `App.OnStartup`, prima di qualsiasi finestra. **Censire i singoli `StringFormat` non serve**: l'override
  del metadato copre l'intero albero visuale in un colpo solo. I test asseriscono la **conseguenza** (una data
  bindata rende `14/08/2026`), non il meccanismo. `LanguageFor` è separato da `Apply` perché
  `OverrideMetadata` si può chiamare **una volta sola** per processo — quindi cambiare cultura richiederà un
  riavvio, vincolo che F0-6 deve rispettare (già annotato lì).
- **W2V-2 — Zero-state muto proprio sui tipi che ne hanno più bisogno** (`verified`, screenshot + codice).
  Sintomo: a DB appena seminato *Stop smoking* e *Mood tracker* non mostrano **nessuna** cifra chiave, mentre
  gli altri sei mostrano `×0` / `0 l` / `0 hours` / `—`. Causa: `HomeRowViewModel.cs:228-242` — `LiveClock`,
  `StateValue` e `JournalEntriesWeek` tornano `string.Empty` quando non c'è dato, e `ShowKeyFigure` nasconde
  il chip. È **la stessa lezione già imparata e applicata solo allo streak**: il commento a
  `HomeRowViewModel.cs:286` dice che `×0` smorzato fu scelto apposta perché *"an empty right zone made the row
  read as broken during author verification"* (A13a, 2.1-bis). Caso peggiore l'astinenza: la riga non invita in
  nessun modo a iniziare e il gesto si scopre solo dal `+`.
- **W2V-3 — I nomi delle abitudini sono tagliati netto, senza ellissi** (`verified`, screenshot + codice).
  Sintomo: con la colonna Home stretta (workspace aperto) si legge `Mood track`, `Sleep tracke`, `Workout`.
  Causa: `HabitRowTemplate.xaml:46` — il `TextBlock` del nome non ha `TextTrimming="CharacterEllipsis"`.
  Imparentato con **A7** ma distinto: A7 è la *zona destra* che perde ☐/+ in modo incoerente, questo è il
  **nome** che sparisce senza segnalarlo. Da fixare insieme ad A7 (stessa regola di collasso).
- **W2V-4 — Nel calendario il cerchietto del conteggio si sovrappone al numero del giorno** (`verified`,
  screenshot ingrandito 3× + codice). Sintomo: nella cella del 14 agosto di *Morning routine* il bordo del
  cerchio `2×` **taglia la cifra "4"** del "14"; su *Mood tracker* il cerchio ① tocca il "13". Causa:
  `CalendarNavigator.xaml:64-72` — il numero del giorno è ancorato in alto a sinistra con `Margin="5,3"` a
  `FontSize=10`, il badge è centrato con `Height=18` e `MinWidth=18`+`Padding="4,0"`: alla dimensione reale
  della cella i due riquadri si intersecano, e il problema peggiora sui giorni a due cifre e sui badge larghi
  (`2×`, `12`). Serve o spostare il badge (in basso a destra) o rimpicciolirlo, non entrambi al centro.
- **W2V-5 — Lo stesso cerchietto dice tre cose diverse a seconda del tipo, e per un contatore non dice il
  valore** (`fixed` in parte, 2026-12-23, `1a4e1863`: la cella non porta più numeri e il giorno si dice a parole, "12 L"; **resta da decidere** l'intensità, uguale per 1 L e 12 L). Sintomo: *Mood tracker* mostra `3` (= il **livello** della scala,
  Neutral), *Morning routine* mostra `2×` (= le **volte**), *Water intake* mostra `1` **mentre il totale del
  giorno è 12 litri**. Causa: `HabitScreenViewModel.NumberFor` (:1014-1025) sceglie tre semantiche diverse, e
  per Counter/Resistance la magnitudine arriva da `CompletionService.GetDailyMagnitudeAsync` (:211-212) come
  **numero di occorrenze/serie**, non come somma dei valori. Conseguenza più grave del badge: la stessa
  `mag` alimenta `TintStepFor`, quindi la **heatmap del mese di un contatore è piatta** — un giorno da 1 litro
  e uno da 12 hanno identica tinta, perché entrambi valgono "1 occorrenza". Il comportamento è **conforme alla
  spec §12** (che definisce la magnitudine di un counter come occorrenze), quindi non è una regressione
  d'implementazione: è la spec a produrre un calendario che non mostra il dato che l'utente ha inserito.
  → **decisione di modello**, stessa famiglia di CM-1…CM-4: da adjudicare col dogfooding, non a tavolino.
  Nel frattempo resta almeno da disambiguare il badge (tre significati, nessuna etichetta).
- **W2V-6 — Le azioni di astinenza non aggiornano la Home, e dopo una ricaduta la riga continua a scorrere un
  cronometro morto** (`verified`, autore + codice). **Priorità alta: è un dato falso a schermo.** Sintomi
  osservati in sequenza: (a) premuto **Inizio** su Stop smoking, la riga Home **non** parte — il cronometro
  compare solo dopo un giro in "Archiviate" e ritorno (cioè dopo un reload); (b) premuta **Ricaduta**, la riga
  Home **continua a contare** come se l'astinenza fosse ancora in corso; (c) solo un altro reload la azzera.
  Causa: `HomeViewModel.cs:91-94` si ricarica su `CompletionRecorded/Updated/Deleted` + `HabitUpdated`, ma
  l'astinenza a stato esplicito (U9) **non produce completion** e `WellKnownEvents` **non ha nessun evento
  `abstinence.*`** (`src/Recordum.Plugins.Contracts/Events/WellKnownEvents.cs`: solo completion.*, note.*,
  habit.updated). Una mutazione di dati che nessuna altra superficie può osservare. Aggravante: la riga ha un
  ticker attivo ogni secondo (`HomeRowViewModel.RefreshClock`) che continua a ricalcolare
  `now − AbstinenceOpenSinceMs` su uno stato ormai chiuso, quindi non è un valore fermo ma **un valore vivo e
  sbagliato**. Fix: pubblicare eventi di astinenza (start / lapse / period-deleted) da `IAbstinenceService` e
  sottoscriverli dove i periodi si leggono (Home, Dettaglio, calendario, quick-add).
  → **`fixed` 2026-08-17** (mini-giro pre-pass): tre nomi nuovi in `WellKnownEvents`
  (`abstinence.started` / `.lapsed` / `.period.deleted`) e **un solo** `AbstinenceChangedPayload` per tutti e
  tre — ogni ascoltatore reagisce allo stesso modo, il nome distingue per chi servisse. `AbstinenceService`
  pubblica **dopo** `SaveChanges`, e i **tre guard** (secondo Start, Lapse senza periodo aperto, id ignoto)
  restano muti: un test lo blocca, perché annunciare un cambiamento che non è avvenuto farebbe ricaricare
  tutti per niente. `HomeViewModel` si iscrive ai tre. **Non toccato** `HabitScreenViewModel.OnAbstinenceChanged`:
  la schermata ha già un refresh locale via evento C# della quick-add (U9.1) e funziona; ora però il bus
  renderebbe possibile toglierlo — resta un'occasione di semplificazione, non un difetto (nota per l'Onda 3).
- **W2V-7 — Il dialog di conferma è una MessageBox di Windows, fuori dalla famiglia visiva** (`verified`,
  screenshot + codice). "Eliminare questa registrazione d'astinenza?" arriva come finestra di sistema chiara,
  con l'icona "?" blu Win32 e i pulsanti Sì/No standard, dentro un'app dark interamente tematizzata. Causa:
  `Services/MessageBoxConfirmationDialog.cs:9` → `MessageBox.Show(..., MessageBoxImage.Question)`.
  L'astrazione `IConfirmationDialog` esiste già (U9.1): serve solo un'implementazione tematizzata, che vale
  per ogni conferma futura. Nota di design brief: "niente controlli desktop reinventati" **non** copre questo —
  qui non si reinventa un controllo, si applica il tema a un dialog dell'app.
- **W2V-8 — Il composer nota veloce non dice dove scrivere** · `fixed` (2026-10-21, `7e9e3ba5`, visto il 2026-12-23: il segnaposto si legge, e ha un nome per il lettore di schermo) (prima `verified`, screenshot + codice). Il campo di
  testo è una hairline senza etichetta né placeholder: la voce del giorno si scrive in un punto che non si
  vede. Il placeholder **esiste come stringa ma non viene mai reso**: `JournalQuickEntryView.xaml` lo passa
  come `Strings.Diario_QuickEntry_Placeholder` sul `TextBox.Tag`, ma in `BaseStyles.xaml` non c'è nessun
  meccanismo Tag-driven che lo disegni (stesso pattern morto di `EditorPane.xaml:62`). Era **parcheggiato**
  in CLAUDE.md §7 "in attesa del pass visivo": ora è osservato → promosso a finding. Minore collegato: la
  lista "Voci di questo giorno" non ha stato vuoto (resta il solo titolo).

**Confermato funzionante in questo blocco**: Food diary apre il **composer di note veloci** e non l'editor
Markdown, senza flash né processo browser → **C1** (Onda 2.4) e **W24-Q1** (Onda 2.5) tengono a schermo, e la
promessa "niente WebView2 per un journal QuickNote" è vera in esecuzione, non solo nei test. La ricaduta
registra correttamente l'**intervallo di tempo**, la cancellazione chiede conferma e funziona (U9.1).

**Builder (§6) — i tre dubbi aperti del piano 2.5 sono chiusi, tutti in positivo** (autore, 2026-08-14):

- **Sfarfallio dell'anteprima mentre si scrive**: **non si verifica**. Era un sospetto *da codice* (il
  DataContext del pannello è un record nuovo a ogni proprietà, quindi il riquadro "Oggi" ricostruisce il
  proprio sotto-albero visuale a ogni tasto) annotato in checklist §6 e mai visto girare: scrivendo un nome
  lungo lettera per lettera l'anteprima non lampeggia. **La cura proposta — ricostruire il piano "Oggi" solo
  al cambio di tipo derivato — non serve**: nessun intervento.
- **Larghezza 1080px**: il dialog si apre correttamente sullo schermo dell'autore. Era il cambio più invasivo
  dell'onda sul layout.
- **Anteprima inerte** (`IsHitTestVisible=False`): non sembra rotta né disabilitata — giudizio dell'autore
  "ottima". La scelta regge.

Altro verificato a schermo nel builder (composizione "Abitudine di prova creazione": Quantità in grammi,
obiettivo 3, sessione a 2 segmenti): chip **"Si comporta come: Counter"** (tipo derivato) corretto; **"+"**
accanto al picker unità presente; la spunta **"Decimali" correttamente assente** perché il campo ha già
un'unità (Gram); **Programma e streak** collassato che legge "Ogni giorno"; **Obiettivo e Sessione visibili
solo sul counter**; segmenti **Work/Rest** coi default e "Riposo" spuntato su Rest; il **gate F1/F2 della
review 2.5 funziona** — con l'obiettivo attivo e il target vuoto *Lancia* e *Salva come template* sono
disabilitati; l'anteprima **reagisce** (chip dei segmenti aggiornati, barra goal al 67% con target 3).
**Prova decisiva della composizione**: l'abitudine lanciata porta davvero i segmenti `Work | Prova` nel timer
di sessione, il campo Quantità con l'unità `g` e la card goal — il builder compone, non finge.

- **W2V-9 — I ToggleButton del builder non sono tematizzati: azzurro di sistema da accesi, illeggibili da
  spenti** (`verified`, screenshot + codice). Sintomo: "+ Obiettivo" e "+ Sessione" hanno fondo **chiaro** a
  riposo con testo chiaro sopra (sembrano disabilitati) e diventano **azzurro Windows** quando attivi — un
  colore che non esiste nella palette dell'app, in un dialog interamente dark. Causa: in
  `HabitBuilderView.xaml:596` e `:626` i due `ToggleButton` sono nudi (nessuno `Style`), e lo stile implicito
  in `BaseStyles.xaml:779-781` imposta **solo il `Foreground`**: il `ControlTemplate` resta quello Aero di
  sistema, quindi il `Brush.Text` chiaro finisce su un fondo chiaro. Stesso difetto sui **day-toggle del
  Programma** (`HabitBuilderView.xaml:543-545`, stessa forma nuda). Fix a portata: `Recordum.PillToggle`
  esiste già (`BaseStyles.xaml:785`) ed è **keyed apposta** per non essere implicita — basta applicarla ai tre
  siti. Nota: lo stile implicito che tocca il solo `Foreground` è una **trappola di famiglia** — dà
  l'impressione che il controllo sia tematizzato mentre ne peggiora il contrasto.
- **W2V-10 — Con Lancia disabilitato, l'hint elenca tutte le condizioni invece di quella che manca** · `fixed` (2026-11-05, `93a7c79c`, visto il 2026-12-23: `LaunchBlockedReason` dice la sola cosa che manca)
  (prima `verified`, screenshot). Il testo in fondo al dialog recita per intero *"Dai un nome, scegli una scala per
  ogni campo Scala e un'unità per ogni campo Tempo, completa il programma (i giorni, o quante volte) — e un
  target positivo sull'obiettivo, se attivo — per lanciare"*, anche quando l'unico requisito mancante è il
  target del goal. Il gate è corretto (è il fix F1/F2 della review 2.5): è la **diagnosi** a non essere
  specifica. Minore, ma è la stessa famiglia UX di F0-8 (bottone disabilitato che non dice perché).

### Segmento 2026-08-16 — unità staged nel builder

**Confermati a schermo** (checklist §6): il micro-form "Nuova unità…" si apre **inline sotto la lista campi**
e confermando l'unità è già selezionata sul campo; un **secondo** campo Quantità la **riusa** dal proprio
picker; **annullare** il builder non lascia nulla nel catalogo (staging). La spunta **"Decimali"** compare
correttamente su un campo Quantità **senza** unità. Visibile in foto anche **W2V-9** (i due ToggleButton
"+ Obiettivo"/"+ Sessione" chiari e illeggibili) — già a tracker, non ri-segnalato.

**Non è un difetto — chiarito**: dopo *Salva come template* l'unità **non** è nel catalogo alla riapertura del
builder. È il progetto: il payload la porta come definizione incorporata e la crea `InstantiateAsync`
(risolvi-o-crea). **Resta da verificare a schermo** la seconda metà del round-trip: istanziare il template
(l'unità appare) e istanziarlo una **seconda** volta (non deve nascere `pagina-2`) — il guard è
`HabitTemplateService.cs:161`, `unitsByCode.ContainsKey(u.Code) → continue` case-insensitive.

- **W2V-11 — Unità e scale si possono solo aggiungere: nessun editor, nessuna cancellazione** · `fixed` (2026-12-23, `1a4e1863`: le unità proprie si creano e si correggono da Configura › Campi, `IUnitOfMeasureService`; le scale già dall'onda GIO-23. **Nessuna cancellazione**, voluto: la chiave esterna vieta di togliere un'unità usata e l'"unisci" porterebbe via campo e valori sull'altro dispositivo) (prima `verified`,
  autore + codice). `IReferenceDataQueryService` espone **solo** `ListUnitsAsync`/`ListScalesAsync` — non
  esiste update né delete in nessun punto dell'app. L'unico creatore è il builder
  (`HabitBuilderViewModel.ConfirmCustomUnit/Scale`, staged) più `HabitTemplateService` all'istanziazione;
  Configura → Metriche le sa solo **scegliere** da un picker (`MetricsSectionViewModel`), e `Settings` ha la
  sola `SettingsWindow`. Conseguenze concrete: un refuso nel nome è **permanente**; il catalogo cresce in modo
  monotono; e poiché `ReferenceCodeSlug.From` deduplica col suffisso, ricreare "Pagina" dopo averla già
  lanciata produce un secondo `pagina-2` con lo **stesso nome visibile**, indistinguibile nel picker e
  incancellabile. Aggravante da dogfooding (E21): è la fase in cui si sperimenta di più con le composizioni.
  Nota di scope: un editor va progettato con la regola di cosa succede a un'unità **in uso** (bloccare
  l'eliminazione, o staccarla dalle metriche) — non è un CRUD banale. Priorità autore: da concordare nel giro
  fix.
- **W2V-12 — Il "Simbolo" di un'unità non compare da nessuna parte: campo scritto e mai letto** · `fixed` (2026-11-11, `90c76dac`, visto il 2026-12-23: `UnitLabel` mostra il simbolo, o il nome se non c'è; la scheda dell'unità ne dà l'esempio) (prima `verified`,
  autore + codice). Sintomo: il micro-form chiede "Simbolo (opzionale)" e non si capisce dove finisca. Causa
  verificata per esclusione: `UnitOfMeasure.Symbol` è persistito (`UnitOfMeasureConfiguration.cs:15`,
  maxLength 16), scritto dal builder (`HabitBuilderViewModel.cs:155`), incorporato nel payload template
  (`:568`) e riletto all'istanziazione (`HabitTemplateService.cs:168`) — ma **nessun binding e nessuna lettura
  in UI**: l'unico `Symbol` in tutto lo strato di presentazione è il `TextBox` che lo scrive
  (`HabitBuilderView.xaml:463`). Tutte le superfici che mostrano l'unità usano la **Code**:
  `SeriesCellViewModel.cs:116` (`UnitLabel = unitCode`), `CompletionListViewModel.cs:154` (`" " + m.Unit`), e
  gli aggregati riga Home / fascia Oggi. Il difetto è invisibile sui seed perché le unità ufficiali hanno
  `Code == Symbol` (`l`, `g`, `km`) con il nome esteso a parte ("Litre"); per un'unità utente la Code è lo
  **slug del nome**, quindi "Pagina" + simbolo "pg" si legge a schermo `2 pagina` — mai `2 pg`. Due strade,
  decisione dell'autore: **(a)** togliere il campo (l'etichetta a schermo resta lo slug del nome, e allora
  serve almeno poterlo correggere → W2V-11); **(b)** rendere il simbolo **l'etichetta di visualizzazione**
  (`display = Symbol ?? Code`), che è ciò che il campo implicitamente promette — con un'anteprima viva accanto
  al campo ("es. `2 pg`") che risponda da sola alla domanda "dove compare". Il TextBox libero **non** è il
  problema (i simboli reali sono testo: `pg`, `tz`, `kcal`): non serve un picker di glifi.
- **W2V-13 — Due unità con lo stesso nome nel picker, e a schermo si legge lo slug** · `fixed` (2026-12-23, `1a4e1863`: un nome già nell'elenco è rifiutato, nel creatore e in Configura; lo slug non si legge più) (prima `verified`, screenshot +
  codice). Osservato: dopo aver creato "Facciate" due volte il picker Quantità elenca **due voci identiche
  "Facciate"** e l'abitudine lanciata mostra `0 facciate-2` nella fascia Oggi e `facciate-2` accanto al campo.
  È W2V-11 + W2V-12 che si materializzano insieme, e mostra l'inversione esatta: il picker usa
  `DisplayMemberPath="Name"` (`HabitBuilderView.xaml:302`) → i duplicati sono **indistinguibili nel punto in
  cui scegli**; tutto il resto dell'app usa la `Code` → si legge lo **slug che l'utente non ha mai digitato**,
  suffisso di deduplica incluso. Il suffisso arriva da `ReferenceCodeSlug.From` (dedup `-2`, `-3`… contro i
  codici già presi), che è corretto come chiave di join dei payload ma non è mai stato pensato per essere
  letto. Chiudere W2V-12 (display = simbolo, o comunque un'etichetta scelta) e W2V-11 (poter rinominare /
  eliminare) chiude anche questo; separatamente, il picker dovrebbe distinguere due voci omonime.
- **W2V-14 — I mattoni illegali per la composizione corrente non sono disabilitati: il click è un no-op muto** · `fixed` (2026-11-05, `93a7c79c`, visto il 2026-12-23: tessere spente con la ragione, `FieldTileHint`)
  (prima `verified`, autore + codice + spec). Con un campo **Testo libero** nella composizione, "+ Quantità" e
  "+ Scala" restano di aspetto normale e cliccabili, ma non fanno **nulla**: `AddField` esce subito
  (`HabitBuilderViewModel.cs:288`, `if (!CanAddField(nature)) return;`) perché
  `HabitCompositionRules.CanAddField` nega Quantity/Scale quando c'è un Text. In XAML la palette ha un solo
  `IsEnabled="{Binding FieldsAllowed}"` sull'intero `WrapPanel` (`HabitBuilderView.xaml:219`), che copre **solo**
  il caso contatore-a-tap: non esiste alcun gating per-bottone. **Non è una richiesta nuova**: la spec del
  builder §4.4 lo prescriveva già — *"Mattoni illegali per il tipo corrente: disabilitati in palette con
  tooltip che spiega"* (`2026-06-02-modular-habit-builder-design.md:69`) — ed è rimasta non implementata. Il
  VM espone già `CanAddField(FieldNature)`: serve la superficie (4 proprietà calcolate, o un converter), non
  la regola.
- **W2V-15 — Il builder compone un journal con una metrica durata che nessuna superficie sa registrare** · `fixed` (2026-12-23, `1a4e1863`: strada (a), un diario non offre il campo Tempo; i diari che ce l'hanno restano)
  (prima `verified`, codice). La grammatica permette **Testo libero + Tempo** (`CanAddField`: Text ammesso solo se
  tutti i campi esistenti sono Time; Time ammesso con Text se non ce n'è già uno) — è il **"rilassamento
  journal+tempo"** deciso in brainstorming e documentato in `2026-06-02-modular-habit-builder-design.md:64`
  ("Scrittura cronometrata"). Ma la registrazione di un journal è `JournalQuickAddViewModel`, che salva
  **solo il testo della nota** via `IDiaryService` e non ha alcun campo metrica (né il composer nota veloce,
  né l'editor Markdown ne hanno). Risultato: una composizione lecita produce un `MetricDefinition` di tipo
  `Seconds` **invisibile per sempre** — esattamente le "metriche fantasma" che l'Onda 2.4 ha tolto dal seed
  Food diary con la migration `FoodDiaryQuickNoteV217`, e che un test-guardia impedisce ai template ufficiali.
  Il guard di parità (E16) non lo intercetta: confronta template↔builder, non builder↔superficie di
  registrazione. Tre strade: (a) togliere il rilassamento dalla grammatica (il journal cronometrato si compone
  come counter con un campo testo… che però la grammatica manda in Journal — quindi la strada implica
  ripensare la regola #1); (b) dare al journal una superficie per la durata (cronometro nella colonna Diario);
  (c) tenere la regola e accettare la metrica invisibile — **da escludere**, è il difetto appena migrato via.
  → **decisione di modello**, famiglia CM-*.
- **W2V-16 — "Ripetibile" non si chiama ripetibile e compare prima dei mattoni che lo abilitano**
  (`verified`, autore + codice). L'autore ha chiesto *"dove dovrei spuntare ripetibile?"* con la spunta a
  schermo: si chiama **"Si può registrare più volte al giorno"** (`Strings.Editor_Registration_Repeatable`) —
  copy corretta in sé, ma la checklist, la spec e la conversazione dicono "ripetibile", e il termine non
  compare da nessuna parte. Aggravante di posizione: il blocco è visibile solo quando `DerivedType == Counter`
  (`HabitBuilderView.xaml:142`) e sta **sopra** la sezione "Mattoni", cioè appare all'improvviso più in alto
  di dove stai lavorando nel momento in cui aggiungi il primo campo. Le serie nominate stanno annidate sotto,
  visibili solo a spunta attiva: chi non trova la spunta non scopre mai i chip.
- **W2V-17 — La spunta "Decimali" insegna il modello sbagliato, e l'input numerico non dice le sue regole**
  (`verified`, autore + codice). Tre cose distinte osservate insieme. (a) La spunta **sparisce** quando scegli
  un'unità e l'autore ne ha dedotto *"andrebbe spuntata prima"*: in realtà un'unità **implica** i decimali
  (`FieldBlockViewModel.cs:39` — `Quantity` → `Decimal` se c'è unità **o** se la spunta è attiva), quindi
  spuntarla prima è inutile. La UI comunica una perdita di controllo dove c'è un automatismo. (b)
  **L'anteprima non riflette la scelta**: `SamplePreviewFactory` campiona sempre `SampleValue = 2m` formattato
  `"0.##"`, quindi un campo decimale mostra `2` identico a un intero — l'unica manopola che cambia il tipo di
  dato non ha riscontro nel piano che serve a mostrarti cosa otterrai. (c) **Separatore e valori non numerici**
  (domande dell'autore, risposte verificate): le celle numeriche sono `TextBox` con binding nudo
  (`HabitScreen.xaml:275/304/312`, nessun `ConverterCulture`, nessuna `ValidationRule`, nessun filtro di
  input), quindi la conversione stringa→`decimal` usa la cultura del `FrameworkElement`, che WPF lascia a
  **en-US**. È la **stessa radice di W2V-1**, qui però non è cosmetica.
  → **CORREZIONE (2026-08-17), misurata scrivendo il test invece che dedotta dal codice.** La prima
  descrizione — "la virgola è rifiutata in silenzio, i valori alfabetici pure" — era **sbagliata in
  entrambe le metà**, e la verità è peggiore su quella che conta:
  - **`abc` WPF lo segnala già**: la conversione fallisce, il binding va in `Validation.HasError`, la
    sorgente conserva il valore precedente. Non era silenzioso (mancava solo una resa decente dell'errore,
    perché il template di default è un riquadro rosso Aero fuori famiglia).
  - **`2,5` non veniva rifiutato: diventava `25`.** Il convertitore del binding accetta il separatore delle
    **migliaia**, quindi la virgola in en-US non è un errore, è un raggruppamento. Un valore **sbagliato di
    dieci volte, scritto senza una parola** — e il fix di W2V-1 da solo avrebbe **ribaltato la trappola sul
    punto** (`2.5` → 25 in italiano), cioè l'avrebbe spostata addosso all'abitudine di digitazione più
    probabile. Caratterizzato in `NumericInputRuleTests.Wpf_alone_flags_unreadable_text_but_not_a_misread_number`.
  → **`fixed` 2026-08-17** (la parte (c); (a) e (b) restano aperte): nuova `NumericInputRule`
  (`ValidationStep.RawProposedValue`, cioè **prima** della conversione, l'unico punto in cui il testo grezzo
  esiste ancora) che accetta solo un numero semplice nella cultura corrente — segno, cifre, al massimo un
  separatore decimale, **nessun raggruppamento**; vuoto è valido, perché svuotare un campo non è un errore.
  Applicata ai tre campi di registrazione **e** ai due target di obiettivo (builder + Configura): sono i
  valori che si rileggono come dato. Restano senza regola i campi interi di configurazione (giorni,
  conteggi, tolleranza, timer) — stesso difetto di classe, blast radius minore, **follow-up**. La resa: lo
  stile condiviso `TextBox` annulla il riquadro rosso di default e porta l'errore sulla **sottolineatura**
  (`Brush.Danger`) con la ragione nel ToolTip, dopo il trigger del focus così un valore rifiutato resta
  visibile mentre lo correggi.
- **W2V-18 — Contatore e Astinenza sono checkbox in mezzo a una palette di mattoni-bottone** (`verified`,
  autore + codice). Obiezione di grammatica visiva dell'autore: *"perché non sono mattoni anche loro?"*.
  Nel modello **lo sono** — la spec li chiama mattoni-base (`2026-06-12-multivalue-habits-revision-design.md`
  §3.1: "Astinenza — *nuovo* mattone-base esclusivo"), e `HabitCompositionRules` li tratta alla pari dei campi
  nella risoluzione del tipo. È solo la resa a dissentire: quattro `Button` "+ …" per i campi, due `CheckBox`
  per i due mattoni esclusivi (`HabitBuilderView.xaml:241-252`). Sono davvero diversi — sono esclusivi e
  senza sotto-campi, non aggiungono una riga alla lista — ma la differenza è *modale*, non *categoriale*, e
  presentarla come un'altra specie di controllo suggerisce che siano opzioni di contorno invece che due dei
  cinque modi di far nascere un tipo. Nota: la spec del builder §5 immaginava una palette unica di
  "`+ mattone ▾`". Rifinitura UX, non un difetto funzionale — ma tocca la leggibilità del pezzo centrale.
- **W2V-19 — L'anteprima "In Home" è piatta: le strisce che codificano una grandezza non la mostrano**
  (`verified`, autore + codice). Osservato: l'anteprima non sembra cambiare con il tipo. Gli stili **sono**
  per-tipo (`HomeRowPresentation.ResolveStripStyle`: Counter→`Bars`, Resistance→`Band`, Journal→`Dots`,
  State→`Ramp`, resto→`Squares`), ma il campione li rende indistinguibili: `SamplePreviewFactory` usa
  `DayPattern = [1,0,1,1,0,1,1]` (**binario**) e poi calcola `fractions = c == 0 ? 0 : 0.4 + 0.2 * (c % 3)` —
  con `c ∈ {0,1}` il risultato è **sempre 0.6**. Quindi in anteprima le barre del counter hanno tutte la
  **stessa altezza** e la ramp dello state ha una **tinta unica**, cioè le due strisce che esistono apposta per
  mostrare *quanto*, in anteprima mostrano solo *se*: a colpo d'occhio sono la stessa cosa dei quadretti
  action. In Home vera la differenza si vede (le barre di Water intake sono di altezze diverse), quindi
  l'anteprima è **meno fedele della cosa che anticipa**. Fix piccolo e circoscritto: un campione di valori
  **non binario** (il pattern dei giorni resta, cambiano le magnitudini), verificando che `Fractions` copra
  l'intervallo utile.

## Review di branch R9 (2026-09-09) — due Critical, un Important, tutti chiusi

Review sull'**intero diff** del branch (`4c63af7..8961005`, 136 file), non per-task: è la forma che
nell'ultimo anno ha trovato ciò che le review per-task non potevano vedere (C1/C2 dell'Onda 2.4, i sei
findings della 2.5). Il piano R9 aveva **predetto la forma** del difetto — *"una superficie dimenticata,
un sito marcato C in §0 che nessun task ha toccato"* — e la predizione era giusta due volte su tre.

**Chiusi in questo giro:**

- **R9-C1 — `StateTodayContent` riceveva il confine e non lo assegnava** (`fixed`). Il **quarto** caso
  della stessa famiglia dei tre trovati nel WIP: `_day` restava `DayBoundary.Utc` per sempre, quindi
  A54/A55/B15 erano convertiti solo in apparenza. La seconda conseguenza è **perdita di dati**:
  `RecordAsync` fa last-wins cancellando le completion nella finestra del giorno, e con la finestra in
  UTC alle 00:30 locali del 19 cancellava il valore registrato alle 20:00 del **18**. Passato perché
  `TodayStripDayBoundaryTests` copriva Action, Resistance, Counter e HomeRow — **non State**. Ora c'è
  anche il quinto test.
- **R9-M5 — `ThrowIfNull(resetTimes)` mancante** dove tutti gli altri parametri erano guardati (`fixed`).

**Aperti, deliberatamente — nessuno blocca il merge:**

- **R9-M1 — il guard anti-regressione è a granularità di file** (`reported`).
  `DayDerivationGuardTests` salta l'**intero file** whitelistato: una derivazione nuova dentro
  `QuickAddViewModelBase.cs` non verrebbe mai vista. Inoltre il pattern è `UtcNow.UtcDateTime.Date`,
  mentre §0 contava tre siti scritti `.UtcDateTime.Date` **senza** `UtcNow` davanti: quella forma oggi
  non esiste più, ma il guard non la riprenderebbe. Fix: whitelist per `file:pattern` (o marcatore di
  riga) e secondo pattern allargato.
- **R9-M2 — `RetroactiveNoonBackfill`: N+1, flag non atomico, idempotenza con un'eccezione geografica**
  (`reported`). Una `FirstAsync` per ogni riga spostata dentro il loop, all'avvio su DB cifrato;
  `SaveChangesAsync` e la scrittura del flag non sono nella stessa transazione, quindi un crash fra le
  due fa rigirare il passo. E rigirando **non è idempotente ovunque**: `declared` si ricava dalla data
  UTC dell'istante, che dopo il primo giro è mezzogiorno locale — con offset in (−12, +12) la data UTC
  coincide e nulla si muove, ma a **UTC+13/+14** mezzogiorno locale cade nel giorno UTC precedente e
  ogni giro sposterebbe la riga indietro di un giorno. Non è un rischio per l'autore; la docstring però
  dice "idempotente" senza condizioni. O flag nella stessa transazione, o si nomina il limite.
- **R9-M3 — il range dei grafici usa il confine dell'app, i bucket quello dell'abitudine**
  (`reported`). Scelta dichiarata e difendibile (un chart può avere serie su abitudini diverse), ma la
  conseguenza non è scritta: con `reset_time` 04:00 il bucket agli estremi del range può risultare
  tagliato rispetto a ciò che la heatmap della stessa abitudine mostra.
- **R9-M6 — `CalendarNavigatorViewModel._today` è leggibile prima di `LoadAsync`** (`reported`).
  Il commento dice "le celle nascono solo dentro LoadAsync", ma `:298` (`_weekAnchor = SelectedDate ?? _today`)
  legge il campo dal cambio di vista: con `SelectedDate` null e nessun load, l'ancora finisce nell'anno 1.
  Nel flusso reale non capita; un `DateOnly?` renderebbe l'invariante **verificabile** invece che documentata.
- **R9-M7 — `HabitTreeQueryService` ha spostato un `GROUP BY` SQL in memoria** (`reported`). Inevitabile
  (il bucket dipende dall'abitudine e i giorni non durano 24 ore) e `HomeTreeBudgetTests` resta verde, ma
  ora il costo scala col **numero di registrazioni**, non di abitudini: va accanto al budget E20.
- **R9-M8 — `CompletionRowViewModel.Display` mostra ancora l'ora UTC** (`reported`). La modifica inline
  converte ora dal fuso dell'abitudine in entrambe le direzioni, ma `Display` no. Oggi invisibile perché
  quell'editor **non ha superficie XAML**; il giorno che ce l'avrà, riga ed editor mostreranno due orari
  diversi. Vale per tutte le righe della Cronologia, quindi è una decisione di presentazione, non un fix
  da infilare qui.

**Difetti del piano, non dell'esecuzione** (da correggere in §0 quando lo si rilegge): la tabella non
elenca `PanoramicaViewModel`/il goal di gruppo fra i siti — da cui I1 — e classifica B4 come semplice
"converti" senza notare che il suo chiamante passa `DateOnly.MinValue` come sentinella — da cui C2.
Entrambi sono buchi dell'**audit**: la tabella §0 è ora aggiornata con le due righe mancanti.


## Onda F0 — review finale di branch (2026-09-20): residui e scoperte (`F0-*`)

Estrazione di `Recordum.Presentation` (piano `2026-09-10-wave-f0-presentation-extraction.md`). La review
finale (opus, `bb6c645..HEAD`) ha dato "With fixes", 0 Critical; il fix wave ha chiuso I1/M1/M2/M3/M7.
Restano questi, ciascuno con la sua ragione.

- **F0-Q1 — `QuitCommand` non ha consumatori e ha una dipendenza obbligatoria** (`reported`,
  **decisione dell'autore**). `MainWindowViewModel.QuitCommand` non è legato a nessun XAML né code-behind;
  la stringa `Settings.Quit` esiste in entrambi i `.resx` senza binding; ed è l'**unico** consumatore di
  `IApplicationLifetime`, che F0 ha reso `ThrowIfNull` nel costruttore. Stessa forma di A9/R8: o è
  un'**affordance persa** (cablare una voce "Esci") o è **scaffolding morto** (cancellare comando + stringa +
  iniezione). Non lasciarlo com'è: il seam esiste per un comando che nessuno può invocare.
- **F0-M4 — la guardia di C1 copre solo la metà lettura di `StateTodayContent`** (`reported`, ereditato da
  R9). `RecordAsync` (`StateTodayContent.cs:129-140`) decide con `_day.RangeOf(today)` quali registrazioni
  cancellare (last-wins): era la metà che perdeva dati. `StateTodayContentTests` passa `DayBoundary.Utc`
  a ogni chiamata, quindi nulla fallisce se la finestra torna alla clock. Test a basso costo: completion
  alle 20:00 di D−1 con confine `+02:00 / 04:00`, `RecordAsync` alle 00:30 di D, asserire che la riga D−1
  sopravviva.
- **F0-M5 — `ChartBuilderViewModel` possiede un `ITickSource` e non è `IDisposable`** · `fixed` (2026-12-22, `1fd6f837`: `ChartBuilderViewModel : IDisposable`) (prima `reported`).
  Limitato in pratica (debounce a un colpo, ≤300 ms, fermato da `OnPreviewTick`), ma in quella finestra il
  VM è tenuto in vita dal dispatcher e può rendere un'anteprima in un VM scartato.
- **F0-M6 — nomi di file/tipo poco scopribili** (`reported`, estetica): `MarkerTint` vive in
  `Core/Abstractions/IApplicationLifetime.cs`; `ViewModels/DropPlan.cs` contiene `DropZone` + `DropPlan` +
  `DropResolver`.
- **F0-T1 — la fixture `FakeReferenceData` ha una scala "Mood (1-5)" con Min/Max a 0** (`reported`,
  preesistente): un nome che mente sul proprio intervallo. Ha reso *impossibile da passare* la guardia di C1
  finché non l'ha corretta il test locale; il prossimo autore di un test State/scala ricade nella stessa
  trappola. Una riga nella fixture (o un commento "nessun range di proposito") la chiude.
- **F0-T2 — i test di ViewModel Settings restano in `Recordum.WPF.Tests`** (`reported`, informativo):
  `GeneralSettingsViewModelTests`, `GeneralSettingsCultureTests`, `SettingsWindowViewModelTests` dipendono da
  `CultureService`/`ThemeService`/`AppFontService`, che vivono in `Recordum.WPF.Theming`. Sono servizi che
  un'onda successiva vorrà portabili.
- **F0-Y1 — heatmap-anno riempita per righe** · `fixed` (2026-10-29, `7a689c85`, visto il 2026-12-23: la mappa dell'anno è `HeatGrid`, in Cronologia, coi giorni in colonna; quella WPF non c'è più) (prima `reported`, **pre-esistente in WPF**, probabile causa di A5).
  `YearHeatmapViewModel` emette `anchor.AddDays(i)` per i=0..370 consecutivi (anchor = lunedì) e
  `UniformGrid Rows=7 Columns=53` li dispone per **riga**: un anno reale si legge come 7 righe di giorni
  successivi, non come colonne-settimana stile GitHub. Il test `Year_heatmap_grid_is_7_rows_by_53_columns_and_fills_ROW_MAJOR`
  lo documenta, così correggerlo (emissione column-major nel VM, o pannello diverso) farà scattare un test
  *consapevolmente*. Da fare nel VM, non in un porting.
- **F0-Y2 — il re-tint live del calendario al cambio tema non c'è** (`fixed` nel calendario Avalonia di F2a, test `The_calendar_retints_on_a_theme_switch`; `verified-fixed` dopo lo sguardo a schermo dell'autore; era `reported`, Onda 3). Il
  `HabitColorTintConverter` legge `Brush.Danger` imperativamente dentro un `MultiBinding` le cui tre sorgenti
  (`TintColorHex`, `TintStep`, `Tint`) non cambiano a un cambio di tema, e `App.ApplyTheme` invalida solo i
  `DynamicResource`. Non è una regressione (prima era uguale); serve una sottoscrizione a
  `IThemeService.EffectiveThemeChanged` che forzi un reload. Un commento di F0 prometteva il contrario
  ed è stato corretto.
- **F0-F1 — `FontWeight.SemiBold` risolve sul Bold** (`reported`, informativo). Source Serif 4 è spedito in
  Regular/Italic/Bold/BoldItalic; il Semibold statico ha due nomi di famiglia nel file ed è stato lasciato
  fuori. I titoli dell'editor (`MarkdownLivePreviewColorizer.cs:54`) escono Bold, non semi. Nessun test per
  lo stack di ripiego; `Font.System` resta sans di sistema (l'aspetto non è ancora identico ovunque per il
  testo sans).
- **F0-D1 — debito verso la VM** (`verified-fixed` 2026-09-25: la CI su Windows, run `36179927020`, ha eseguito la suite WPF dopo la rinomina — verde; il primo run aveva trovato solo due difetti di test, corretti in `f27d3a7`). *Storia, aggiornata il 2026-09-25*: la metà R9 è chiusa — la suite
  WPF di R9 è verde sulla VM dall'11/09 (§"Verifica sulla VM di R9"), e i tre commit relativi sono stati riportati su questo
  branch (i due test nuovi ora in `Recordum.Presentation.Tests`, la fixture State tenuta nella versione di F0). Resta la metà
  F0: `Recordum.WPF.Tests` (38 file) dopo la rinomina non è mai stato eseguito. Tre costrutti F0 falliscono solo a runtime su Windows: `IApplicationLifetime`
  obbligatorio in `MainWindowViewModel` (registrato a `ServiceRegistrar.cs:233`, gate `BootstrapSmokeTests`),
  la registrazione forwarder di `IEditorAvailability` e di `ITickSourceFactory`
  (`ServiceRegistrarTickSourceTests` asserisce il tipo concreto), e `SubscribeOnUi` su
  `SynchronizationContext`. Comando in `docs/dev-environment-sync.md` §"Handoff per la VM — onda F0".
  Se il primo dei due giri è rosso il colpevole è R9, se lo è solo il secondo è il porting.
  Se anche il rosso è di R9, il fix dovrà atterrare attraverso la rinomina di 126 file (rischio accettato
  dall'autore scavalcando il prerequisito del Task 7).
- **F0-T3 — nessun test asserisce che `HomeClockTicker.Register` riavvii la sorgente dopo `Clear()`**
  (`reported`, trovato dalla mutazione del re-reviewer). Sostituire lo `Stop()` di `Clear()` con un
  `Dispose()` non fa fallire nessun test (10/10 verdi), ma la sorgente disposta ignora ogni `Start()`
  successivo: l'orologio della Home morirebbe dopo il primo reload. Non è il leak che `TickingClockTests`
  sorveglia — è il suo opposto — e si chiude con un test "Register dopo Clear ridà `RunningCount == 1`".

## Onda F1 — Home su Avalonia (`F1-*`)

> Trovati eseguendo i Task 1-12 di `docs/superpowers/plans/2026-09-20-wave-f1-home.md` e controllati contro il codice a
> `6200ede`. Nessun Critical nelle review dei singoli task. Tutti `reported`: nessuno blocca il codice completo dell'onda,
> ma **F1-PERF1** va chiuso prima del dogfooding e **F1-SEC1** prima di rendere pubblico qualcosa.

- **F1-1 — `Icons.xaml` (WPF, congelato) disegna cinque icone storte** (`Dumbbell`, `Sun`, `ShieldCheck`,
  `CheckCircle`, `Pill`) per un errore di concatenazione dei path SVG: un `m` relativo diventato `M` assoluto senza
  convertire i lineto che seguono. WPF è congelato fino a F8; `Themes/Icons.axaml` le scrive correttamente, quindi da F1
  i due cataloghi non sono più identici su queste cinque chiavi (`IconCatalogTests` sorveglia la versione Avalonia). Un
  confronto fra i due cataloghi troverà queste differenze e non deve sorprendere. `reported`.
- **F1-2 — Il commento di `ApplicationInitializer.cs` (WPF) sulla verifica della chiave è falso.** Dice che la prima
  apertura "forces an error here if the key is wrong": `PRAGMA key` non verifica nulla, l'errore arriva alla prima
  lettura vera (`MigrateAsync`). `DbUnlockService` (Avalonia) verifica invece con una lettura esplicita. Da correggere
  se WPF viene toccato di nuovo, o quando F8 lo toglie. `reported`.
- **F1-3 — `DbUnlockService.UnlockAsync` ha un solo esito `Failed` per cause diverse.** Per esempio rifiuta di ricreare
  il salt se esiste già un database non vuoto (un altro avvio l'ha appena creato, o altro) e torna lo stesso
  `UnlockOutcome.Failed` col messaggio generico. Ogni guasto lascia una riga nel log (con eccezione dal Task 11; i rifiuti senza eccezione —
  chiave DPAPI che non legge il DB, creazione rifiutata, passphrase senza DB, nessuna chiave di piattaforma — dalla
  review finale di F1), quindi la causa si ricostruisce; la distinzione per l'utente vale una voce solo se il dogfooding la incontra. `reported`.
- **F1-5 — La riga gruppo offre "Rinomina" nel menu contestuale ma non ha una casella di rinomina.** Difetto già in WPF
  (`BeginRenameCommand` mette `IsRenaming = true` e non succede nulla di visibile), portato com'è per decisione D6 del
  piano: un difetto di WPF non si risolve dentro un porting. `GroupRow.axaml` ha la voce di menu e nessun editor. Si
  risolve fuori da F1: la casella in `GroupRow`, o la voce tolta. `reported`.
- **F1-DND1 — la Home su Avalonia non ha il fantasma del trascinamento** (rifinitura, non parità). Avalonia 12 non espone
  né `QueryContinueDrag` né un'API di immagine trascinata (verificato per reflection sul pacchetto 12.1.2), e gli
  eventi di movimento del puntatore non arrivano all'applicazione mentre il ciclo di trascinamento del sistema è
  attivo: la riga sorgente si limita a sfumare a 0,4 di opacità. `src/Recordum.WPF/Behaviors/DragGhost.cs` e
  `Interop/NativeMethods.cs` restano solo per WPF, congelato. Da riconsiderare come rifinitura. `reported`.
- **F1-8 — `AutomationProperties.Name` scritto in inglese sui tre pulsanti di didascalia di `MainWindow` (WPF)**
  (`"Minimize"` ecc., `MainWindow.xaml` e `WindowChromeStyles.xaml`). La versione Avalonia usa le stringhe
  `Window_Minimize/Maximize/Restore/Close` delle risorse. WPF resta com'è: è congelato. `reported`.
- **F1-9 — Captive dependency nel contenitore Avalonia**, la stessa forma già presente in WPF: i ViewModel transient
  (`HomeViewModel`, `MainWindowViewModel`, …) prendono servizi scoped dal contenitore radice, perché
  `AppComposition.BuildServices` — come `ServiceRegistrar` — non valida gli scope. Con `ValidateScopes=true` quei VM non
  si risolvono più. Conservato di proposito (commento in `AppComposition.cs`); da annotare, non da risolvere in F1. `reported`.
- **F1-10 — Icone di didascalia duplicate in WPF**: `MainWindow.xaml` ha le proprie `Caption.*` invece di riusare
  `Chrome.Caption*` di `WindowChromeStyles.xaml`. La versione Avalonia ne ha **una sola** copia (`Path.caption` in
  `MainWindow.axaml`): quando F6 porta le finestre figlie, quella copia va promossa a stile condiviso, non ricopiata. `reported`.
- **F1-ICON1 — Il glifo di "riduci a icona" non disegnava niente.** `MainWindow.axaml` lo disegnava con
  `Data="M5 12h14"` e `Stretch="Uniform"` (stile `Path.caption`): una geometria alta zero ha scala verticale 0 e sotto
  `Uniform` min(sx, sy) = 0, quindi 0 px. **Misurato** nella review finale di F1 (render Skia headless: 0 pixel di inchiostro
  per il minimizza, 88 per il massimizza); dipende dal layout, non dalla piattaforma, quindi su Windows il pulsante era vuoto.
  Corretto: `Stretch="None" Data="M0 5.5H11"` (11 px di inchiostro). Guardia: `MainWindowTests.Every_caption_glyph_draws_something_when_the_caption_buttons_are_ours`
  (provato rosso: larghezza resa 0). `fixed` (da verificare a schermo su Windows).
- **F1-PERF1 — La Home con molte righe è lenta: budget E9/E20 (< 500 ms).** Misurato in headless (Task 7, una sola
  misura per caso): 300 righe (20 gruppi da 10 figli + 80 abitudini) ≈ **3,8 s a caldo, ≈ 7 s a freddo**; con 4 righe
  318 ms (Task 12). Cause misurate: lo `StyleInclude` di `RowCardStyles` **per riga**, un `ContextMenu` da 10 voci
  costruito subito **per ogni riga**, nessuna virtualizzazione (~24 nodi visuali per riga); e ogni `LoadAsync` (dopo
  ogni registrazione o archiviazione) ricostruiva l'intero albero.
  **Fix** (branch `f2-perf1-home`, misure di `HomePerformanceTests`, `Category=Performance`, fuori dalla CI):
  1. `ff5e44f` — stili inclusi una volta in `App.axaml`; il menu di riga è una risorsa XAML agganciata alla prima
     `ContextRequested` (`RowMenu`). Caldo 1720 → 1261 ms.
  2. `28a98ee` — la Home è una **lista piatta** (`Rows`) in un `VirtualizingStackPanel`, non più l'albero
     `Roots`/`Children` (che resta per WPF). Virtualizzare l'albero annidato era stato provato e scartato: l'estensione
     stimata saltava da 42 900 a 3 800 px scorrendo, perché un gruppo aperto è alto quanto 11 righe. Le cornici dei
     gruppi aperti si disegnano a fette, riga per riga: il ViewModel dà a ogni riga le `GroupFrameSlice` che la
     attraversano, `GroupFrames` le disegna senza figli visuali, `RowCardMarginConverter` rientra la card con le misure
     del layout annidato (confronto delle schermate in chiaro e in scuro: nessun pixel che differisce di più di 8).
  Dopo: 300 righe **≈ 115 ms a caldo, ≈ 120 ms la ricarica**, 16 righe con una vista; estensione stabile entro il 15%
  scorrendo. Limiti noti: la misura è headless (senza il costo del rendering vero), e la ricarica ricrea ancora tutti i
  ViewModel di riga (oggi costa poco: si rimette mano solo se una misura lo chiede). `fixed`; diventa `verified-fixed`
  con la verifica a schermo su GNOME (scorrimento, cornici anche annidate, menu col tasto destro e Shift+F10,
  trascinamento); su Windows basta uno sguardo alla Home durante la checklist D7 di F1, per le linee da 1 px a scala
  125-150%.
- **F1-SEC1 — `recordum.db`, `-wal` e `-shm` nascono 0644 dentro la cartella dati 0700** (visto avviando la shell vera su
  Linux, Task 11; il comportamento è precedente). La cartella 0700 li protegge e il contenuto è cifrato, ma i file
  stessi non sono privati al proprietario come lo sono la cartella e il log. **Nella lista del
  `/security-review` prima di rendere pubblico qualcosa.** `reported`.
- **F1-RAIL1 — Pulsanti del rail e scorciatoie spenti finché non ha senso accenderli.** · `fixed` (2026-12-22, `94bef092`, `d2ea1dee`: Statistiche (Ctrl+4) e Diario nella barra; "Esporta" sta nel menu ⋯ e in Dati e backup, la diagnostica in Informazioni. Ctrl+5 non esiste più) Sono `IsVisible="False"`
  (statico, con un commento nel XAML che nomina l'onda) per non mostrare comandi che non fanno niente: **Grafici** (F7;
  con il suo `Border` ospite), il separatore sopra **Backup**, fra i pulsanti dei workspace e le azioni, e **Backup** stesso (F2), **Esporta** (F6), **Diagnostica** e
  **Impostazioni** (F6, tutti e due puntano a `NullSettingsWindowLauncher`). Omesse anche le scorciatoie **Ctrl+4**
  (Grafici, F7) e **Ctrl+5** (Cronologia backup, F6) in `MainWindow.axaml`. Ogni onda riaccende le sue: toglie
  l'`IsVisible="False"`, riaggiunge la scorciatoia, e riprova il test dei pulsanti visibili del rail. Resta visibile
  solo Home. Spenti nella review finale di F1 anche la voce **"＋ Nuovo → Abitudine"** di `HomeView.axaml` e il pulsante
  **"Crea la tua prima abitudine"** di `EmptyState.axaml` (il selettore di template non c'era): **riaccesi in F2b (Task 4)**
  con il selettore vero (`AvaloniaHabitTemplatePickerLauncher`), e nell'`EmptyState` il binding "solo su Attive". Guardie
  rovesciate: `HomeViewTests.The_new_menu_shows_both_the_habit_item_and_the_group_item` e
  `EmptyStateTests.The_active_tab_shows_the_seedling_and_the_call_to_action`. Restano spenti i pulsanti del rail sopra. `reported`.
- **F1-LOG1 — Il log degli errori sta ora in `<cartella-dati>/logs`** (cartella 0700, file 0600 su Unix; Task 10-11) e
  ogni guasto di sblocco, di qualunque tipo, vi lascia una riga. Con `--data-dir` il log segue la cartella scelta e non
  scrive più nella cartella utente vera. Con la cartella predefinita WPF (congelata) e Avalonia scrivono lo **stesso**
  file, `%LocalAppData%/Recordum/logs/recordum.log` (su Linux `~/.local/share/Recordum/logs/recordum.log`): le righe delle due
  shell si mescolano e non dicono quale shell le ha scritte. "Quale shell ha girato" conta solo con `--data-dir`, dove
  Avalonia scrive nella cartella scelta e WPF no. `reported`.
- **F1-11 — decaduto (D7)**: nessun ripiego del chrome su Linux, nessuna maniglia fatta in casa (la barra di sistema resta).

## Onda F2a — Registrazione su Avalonia (`F2a-*`)

- **F2a-WPF1 — ✎ muto nelle registrazioni della Cronologia (WPF)** · `reported` (task 7) · In `HabitScreen.xaml` il
  pulsante ✎ chiama `BeginEditCommand`, che accende `IsEditing`, ma nessun template ha mai avuto un editor: non succede
  niente di visibile (stesso schema di F1-5). Su Avalonia il pulsante non c'è (decisione 9); l'editor arriva con F3.
  WPF è congelata: nessun fix lì. Nota collegata: la cancellazione di una registrazione ora chiede conferma anche in WPF
  (`CompletionListViewModel` riceve `IConfirmationDialog`) e l'ora in elenco è quella di parete dell'abitudine, non UTC.

- **F2a-1 — un gruppo non ha chip né colonne** · superata dall'onda 2b (`reported` in F2a, Ruling R5) · In F2a la schermata di un gruppo mostra solo
  l'intestazione; la Panoramica del gruppo (chip, colonne per abitudine) arriva con F3. Non è una regressione.
- **F2a-2 — calendario: niente vista Anno né salto mese/anno** · superata: Settimana, Mese, 3 mesi, Anno, Tutto e "Dal… al…" (`reported` in F2a, decisione del controller, ledger F2a, ruling R9: non è la R9 del reset) · Il brief chiede Mese/Settimana e
  precedente/successivo: per tornare indietro di molti mesi si clicca più volte. Vista Anno (mesi + heatmap) e menu di salto
  restano a F3.
- **F2a-3 — il cronometro di cella di una serie finisce nella barra dei timer** · `reported` (Ruling R12) ·
  `active_timer` non ha un marcatore d'origine (cella della serie o cronometro di sessione), quindi la barra mostra anche il
  cronometro di cella e il suo "ferma" registra una sessione di sola durata, cancellabile dalla Cronologia. È la questione
  di modello **CM-4**, rimandata al dogfooding. In F2a la cella si risincronizza sugli eventi dei timer e il suo stop
  tollera `ActiveTimerNotFound`.
- **F2a-4 — il purge cancella `active_timer` senza evento** · `reported` (preesistente) · La barra dei timer tiene una riga
  morta: il suo Stop lancia perché la riga non c'è più. Da risolvere pubblicando `TimerStopped` dal purge (Data).
- **F2a-6 — F0-Y2 `fixed` nel calendario Avalonia; W2V-4 e U4 ancora aperti** · F0-Y2 (il calendario non si ritingeva al
  cambio di tema) è `fixed` per costruzione: le celle leggono i pennelli come risorse dinamiche e il test
  `The_calendar_retints_on_a_theme_switch` legge il pixel in chiaro e in scuro (resta lo sguardo a schermo). **W2V-4**
  (il cerchietto del conteggio copre il numero del giorno) e **U4** (numero scentrato) **non** sono risolti: negli
  screenshot di F2a (`habit-counter-dark.png`, `habit-state-dark.png`) il cerchietto si sovrappone ancora al numero del
  giorno. Restano per F3.
- **F2a-8 — fascia astinenza: "1 tentativi (90g)" su un periodo appena iniziato** · superata dalle cifre in testa ("ricadute in 90 g") · Visto in
  `habit-resistance-light.png` (screenshot di F2a, `HabitScreenScreenshotTests`): subito dopo `StartAsync` la fascia "Oggi"
  mostra "0:00:00 · Ricaduta · 1 tentativi (90g)": plurale sbagliato e il "(90g)" non ha senso con un periodo di zero secondi.
  Non corretto in F2a.
- **F2a-9 — il flip di Ripetibile non pubblica `HabitUpdated`** · `reported` (preesistente; F5 Configura) · Il flip passa da
  `IHabitConfigService.UpsertAsync`, che non pubblica nulla: il ramo "ricostruisci il quick-add al cambio di Ripetibile" di
  `HabitScreenViewModel` non è raggiungibile dall'editor.
- **F2a-10 — `ActiveTimerService.StopAsync` non è atomico** · `fixed` (`1ac8e1d`) · Cancellava la riga del timer e poi
  registrava il completamento: se `RecordAsync` falliva (per esempio uno stato senza valori, cioè il cronometro di cella
  fermato dalla barra) il tempo della sessione era perso. Ora registra prima e cancella dopo: se la registrazione fallisce,
  il timer resta. Limite rimasto (commento `ponytail:` nel codice): due transazioni, quindi se la cancellazione fallisse
  dopo una registrazione riuscita la sessione sarebbe registrata e il timer ancora vivo. Test
  `ActiveTimerServiceStopTests`.
- **F2a-11 — le eccezioni dei comandi async arrivano al `CrashLogger` con `Handled=false` e chiudono l'app** · `fixed`
  (`65b69ac`, scelta dell'autore 2026-10-13) · Su Avalonia `CrashLogger` gestisce le sole `RecordumDomainException`
  (timer non trovato, abitudine sparita, registrazione non valida per il tipo): log, un avviso con solo "OK"
  (`RecoverableErrorNotice`, uno alla volta), l'app continua. Un errore inatteso la chiude ancora, col log. La riga della
  barra e il cronometro della Cronologia, se il timer non c'è più, si ricaricano senza eccezione (caso del purge, F2a-4).
  WPF resta com'era (congelato). Test `CrashLoggerTests`, `RecoverableErrorNoticeTests`,
  `TimerStatusBarViewModelTests`, `TimerControlViewModelTests`.
- **F2a-12 — `TimerStatusBarViewModel` è transient, risolto dalla radice, e tiene un `IHabitNodeService` scoped** ·
  `reported` (preesistente; stessa nota della decisione 8 di F1) · Dipendenza catturata (captive dependency).

---

## Onda F2b — Creare e configurare su Avalonia (`F2b-*`)

Esiti dei finding di Configura e builder noti da WPF, verificati contro codice e test dell'onda (branch `f2b-creation`):

- **F1-5 — la riga gruppo offriva "Rinomina" senza casella** · `fixed` nel senso della decisione 7: la rinomina e il
  colore di un gruppo hanno ora una superficie (Configura, aperta da un gruppo nuovo: `EditorPaneTests`). La voce "Rinomina" del
  menu di riga resta inerte, come in WPF.
- **F1-RAIL1** · in parte: "Nuovo → Abitudine" e "Crea la tua prima abitudine" riaccesi (Task 4); restano spenti Grafici
  (F7), Backup (F2c), Esporta, Diagnostica, Impostazioni (F6) e Ctrl+4/Ctrl+5. `reported`.
- **W2V-11 — unità e scale non si modificano né si cancellano** · resta `verified` (funzione mancante, fuori da F2b).
- **W2V-16, W2V-18 — etichette e ordine dei mattoni** · da ricontrollare a schermo (checklist dell'autore).

Nuovi, rimandati dalle review dell'onda:

- **F2b-1 — il reset time cambiato su un gruppo non arriva ai tab aperti dei suoi figli** · `reported` (preesistente) · Il
  gestore di `HabitUpdated` in `HabitScreenViewModel` filtra sul proprio id: un gruppo che cambia `reset_time` reinterpreta
  lo storico dei figli (CLAUDE.md §5), ma la loro Cronologia e la fascia Oggi, se aperte, restano com'erano fino a un
  ricaricamento.
- **F2b-2 — l'opzione "Date fisse" dell'obiettivo non può mai essere valida su Avalonia** · `fixed` (2026-12-22, `007b0a32`: due selettori di data in Configura › Obiettivo, nella lingua dell'app) · Mancano i
  selettori di data (il `DatePicker` è WPF): scegliere "Date fisse" lascia le date vuote e non è salvabile; un obiettivo
  Fixed già esistente con le date si carica e si salva normalmente. Serve un selettore di date portabile, oppure togliere
  l'opzione.
- **F2b-3 — il colore di una nota si scrive e pubblica `HabitUpdated` a ogni `PointerMoved`** · `reported` · Il
  trascinamento HSV nella sezione Note salva a ogni movimento. Corretto per i dati, costoso; da dibattere con un debounce
  (come `DebouncedColorRecorder`).

## Onda F2c — Dati al sicuro (`F2c-*`)

Esiti verificati contro codice e test dell'onda (branch `f2c-data-safety`, in pila dopo `f2b-creation`; nessuno in `main`):

- **RV-5 — il backup automatico su Linux si spegneva da solo, in silenzio** · `fixed` · `AppComposition.InitializeAsync`
  avvia `BackupSchedulerHost`; la passphrase vive nel portachiavi (`SecretStoreAutoBackupKeyStore`, DPAPI su Windows);
  se manca lo scheduler si spegne (un portachiavi momentaneamente irraggiungibile fa solo saltare il giro, R11) e la pagina "Dati e backup" lo dice (`backup.auto.disabled_reason`).
  Provato in `BackupCompositionTests`; verifica a schermo con la checklist della ROADMAP.
- **F1-RAIL1** · in parte: il pulsante **Impostazioni** del rail è di nuovo acceso e apre la finestra ridotta su "Dati e
  backup" (da lì si fa "Backup ora" e "Ripristina…"). Restano spenti Grafici (F7), il menu **Backup** del rail, Esporta e
  Diagnostica (F6) e Ctrl+4/Ctrl+5. `reported`.

Nuovi, rimandati dalle review dell'onda:

- **F2c-1 — "Apri cartella" nello storico dei backup manca su Avalonia** · `fixed` · WPF usava `explorer.exe`; serve un
  lanciatore per piattaforma (`xdg-open` su Linux). Ora `IFolderOpener` (WPF `explorer.exe`, Avalonia
  `Launcher.LaunchDirectoryInfoAsync`). Trovato strada facendo: su Avalonia anche "Elimina" nello storico aveva un comando
  null (il binding cercava `BackupHistoryViewModel` nel DataContext dell'`ItemsControl`, che è la pagina); corretto e provato.
- **F2c-6 — stringhe inglesi preesistenti ora visibili su Avalonia** · `fixed` · Tutto in `.resx` (en + it):
  `RestorePreview` porta gli id dei plugin inattivi (`InactivePlugins`) e la frase la compone il ViewModel; un codice
  o un'eccezione inattesi diventano "non riuscito. Dettagli: …"; il filtro dei dialog è localizzato; lo storico mostra
  `KindDisplay` (Manuale / Automatico / Prima del ripristino). WPF resta sul `Kind` grezzo (congelata). Era: Avvisi dei plugin del restore,
  il fallback grezzo di `Readable(code)`, `ex.Code`/`ex.Message` in `BackupDialogViewModel`, l'etichetta del filtro
  "Recordum backup (*.recbak)" e il `Kind` grezzo nelle righe dello storico.
- **F2c-8 — con il portachiavi irraggiungibile la pagina "Dati e backup" dice la cosa sbagliata** · `fixed` · (a) Al
  caricamento la pagina dice che il portachiavi non risponde e non mostra l'avviso "manca la passphrase"; (b)
  `IBackupScheduler.RunDueAsync` torna `BackupRunOutcome` e "Prova" dice cosa è successo (spento, non dovuto, creato,
  portachiavi irraggiungibile, spento per passphrase mancante); (c) `LibsecretSecretStore.TryRead`, se la lettura torna
  vuota, cerca senza sbloccare: una voce che c'è ma è bloccata (prompt annullato) è "portachiavi irraggiungibile", non
  "passphrase mancante", e lo scheduler salta il giro invece di spegnersi. Il ramo "bloccata" di (c) non è provabile in
  CI (serve un prompt annullato): da verificare a schermo. Era: Al
  caricamento mostra "nessuna passphrase" invece del motivo vero; "Prova" risponde "controllo finito" anche se non ha
  letto niente (lo scheduler inghiotte l'eccezione, R11); un prompt di sblocco annullato conta come passphrase mancante e
  spegne l'auto-backup. Nessun dato perso: va mostrato lo stato vero.
- **F2c-9 — rekey e sblocco svuotano il pool senza il cancello del database** · `triaged` · `KeyTransitionService` e
  `DbUnlockService` usano `ClearAllPools()` come faceva il restore prima di F2c-2: un'altra connessione aperta durante
  un rekey non è fermata. Da valutare se passarli da `DatabaseGate.QuiesceAsync`. Valutato il 2026-10-20: nessun caso reale oggi.
  Lo sblocco gira in `App.axaml.cs` prima che il container esista (il provider che restituisce serve a comporlo):
  nessun altro utente del DB è aperto, e `DatabaseGate` non esiste ancora. Il rekey non ha chiamanti (registrato in DI,
  nessuna schermata lo usa). **Obbligo**: la funzione "cambia passphrase", quando arriverà, passa da
  `DatabaseGate.QuiesceAsync` come il restore.

## Onda F2d-1 — Tag e foto nella nota veloce (`F2d1-*`)

Esiti verificati contro codice, test e review dell'onda (branch `f2d1-tags-photos`, in pila dopo `f2c-data-safety`; nessuno in
`main`). Schema 2.19: `note_tag` e le foto nel database cifrato (`attachment`: contenuto, miniatura, "mancante"). Review finale
(opus) "con correzioni": due Important e sette minori, tutti chiusi nell'onda `bb56b86d..f8bcf4d5`, riesaminati (sonnet) senza
nuovi problemi.

Chiusi dal giro finale:

- **F2d1-1 — una voce di sole foto non si poteva modificare** · `fixed` (`f8bcf4d5`) · Il percorso di modifica rifiutava
  il testo vuoto qualunque fossero le foto, mentre il composer accetta voci di sole foto. Ora rifiuta solo se testo vuoto **e**
  nessuna foto resta dopo la modifica. Provato: modifica dei soli tag di una voce di sole foto salvata; rimozione dell'ultima
  foto a testo vuoto rifiutata.
- **F2d1-3 — minori M1-M7 della review finale** · `fixed` (`86424e48`, `f8bcf4d5`) · M1 messaggio dedicato "troppi pixel" per il
  tetto di pixel e di lato (prima diceva "limite 50 MB"); M2 un allegato storico illeggibile o vuoto non fa più fallire
  l'export PDF; M3 un file storico oltre il tetto resta dov'è con una riga di log, non entra nel DB; M4 il salvataggio fallito
  mostra un messaggio localizzato, non `ex.Message` grezzo; M5 una modifica solo di tag o solo di foto aggiorna
  `Note.UpdatedAtMs` (LWW della sync); M6 `CrashLoggerTests` legge il log con `FileShare.ReadWrite | Delete`; M7 il menu `#`
  mostra `#nome` e `Crea «#…»` come nel mockup della spec §5.1 (l'inserito non cambia).

Aperti, con le decisioni del controllore:

- **F2d1-4 — le miniature si decodificano sul thread dell'interfaccia** · `triaged` · Scostamento accettato dalla spec §5.3
  (Ruling 7): misurato 40-50 ms per 10 PNG da 320 px nel caso peggiore (4-5 ms l'una), una pausa breve, non un blocco. **L'autore
  firma.** **Accettato dall'autore il 2026-10-27**: si rivede col test di prestazioni di F2d2-9 o se scatta nell'uso. Se serve: decodifica nel ViewModel con `Task.Run`. Costa se sbagliato: scatti visibili in giorni con 20+ foto.
- **F2d1-5 — "Aggiungi foto" e "Salva" del composer agiscono sulla riga in modifica** · `fixed` (`65f7f714`) · Scelta di UX dell'autore
  (Ruling 8): disabilitarli o riagganciarli alla nuova voce. **Deciso dall'autore il 2026-10-27: spenti durante una modifica**
  (la riga ha i suoi pulsanti). Oggi una foto può finire sulla voce sbagliata (si recupera con
  "Annulla"); ogni riga ha i suoi pulsanti. In modalità diario (F2d-2) la domanda non si pone più: c'è una superficie sola;
  resta per la nota veloce.
- **F2d1-7 — i chip dei tag mancano in Cronologia (spec §5.1)** · `fixed` in F2d-2 · Chip dei tag e "[foto]" nelle righe del
  diario in Cronologia.
- **F2d1-8 — decodifica JPEG scalata** · `triaged` · Le foto da 200 MP sono rifiutate con "troppi pixel"; sotto il tetto la
  decodifica a dimensione piena può usare ~400 MB a 100 MP. Serve una decodifica scalata (Skia `SampleSize`/scaled codec).
- **F2d1-9 — l'import al primo avvio non dà avanzamento e decodifica ogni file storico** · `triaged` · Da misurare sui
  dati veri dell'autore (checklist ROADMAP, primo punto).
- **F2d1-11 — nella riga Tag "#pra" non offre Crea** · `triaged` · Cosmetico: la query grezza è validata prima di togliere il
  `#`, mentre `Add` lo toglie.
- **F2d1-13 — minori rimandati (possono aspettare)** · `triaged`, una riga ciascuno:
  - `NoteTagSchemaTests` asserisce il nome del vincolo dentro il messaggio SQLite (fragile se cambia la formulazione);
  - test 2.11: l'interceptor lancia al primo salvataggio, quindi non distingue uno da due `SaveChanges`;
  - `NoteTagWriter` carica tutti i tag tracciati a ogni salvataggio;
  - nessun test diretto del default di `SaveEntryAsync(h, d, text)`; `FakeDiaryService.GetEntryTagsAsync` sempre vuoto;
  - `ct` non rispettato durante la decodifica della foto;
  - WPF: `BytesToImageSourceConverter` non passa mai `DecodePixelWidth` (il lightbox decodifica a piena dimensione);
  - `NotesViewModel.LightboxContent` senza test; caricamento fire-and-forget senza gestione dell'eccezione;
  - export: PDF controlla `Content` non nullo, HTML `Length > 0`; `ReadContentAsync` N+1, byte caricati anche per MD/JSON/CSV;
    commento vecchio in `ExportQueryServiceTests.Build()`;
  - testo vuoto con tutte le importazioni fallite salva comunque una voce vuota (preesistente);
  - import all'avvio: nessun RED prima dell'implementazione per 5.1-5.8 (solo mutazione); nessun test per "cancellazione
    fallita dopo il commit conta solo Imported"; `Directory.Exists(root)` potrebbe lanciare con un genitore illeggibile;
  - `TagCompletion.IsTagChar` usa `char.IsLetterOrDigit`, `InlineTags` `\p{N}` (², ½);
  - percorso di rifiuto di una foto durante il salvataggio in modifica coperto solo a ragionamento;
  - `LostFocus` dereferenzia `TagMenu.Child!` (sicuro finché il menu è dichiarato in XAML); un tag chiamato come l'etichetta
    "Crea" sarebbe mappato male (trascurabile);
  - il menu `#` non si riapre al rifocus finché non si preme un tasto.

## Onda F2d-2 — Editor del diario della sera (`F2d2-*`)

Esiti verificati contro codice, test e review dell'onda (branch `f2d2-editor`, in pila dopo `f2d1-tags-photos`; nessuno in
`main`). Nessuna migrazione: la bozza vive in `app_setting` (dentro il DB cifrato), le foto nel testo sono riferimenti
`![nome](photo:<id>)` alle righe `attachment` di F2d-1. Review finale (opus) "non pronta": un Critical, un Important e quattro
minori, tutti chiusi in `5172e730` e riesaminati.

Chiusi:

- **F2d2-3 — minori M1-M4 della review finale** · `fixed` (`5172e730`) · M1 l'export Markdown dava l'ora UTC nei titoli delle
  voci, ora quella locale; M2 la nota veloce salvava riferimenti a foto inesistenti, ora li toglie come il diario; M3 Ctrl+Z
  portava testo da una voce all'altra quando i due testi erano uguali; M4 una voce cancellata dalla Cronologia restava nella
  colonna Diario (una modifica aperta su quella voce passa nella bozza, le foto aggiunte solo lì si perdono).

Aperti, con le decisioni del controllore:

- **F2d2-7 — aprire col gesto Nota veloce dopo un crash perde la parte di modifica della bozza** · `triaged` · Al primo tasto la
  bozza si riscrive senza modifica (la decisione 3 ripristina la modifica solo in modalità diario).
- **F2d2-9 — un editor AvaloniaEdit completo per ogni voce del giorno, senza virtualizzazione** · `triaged` · Va bene nei giorni
  normali; ogni cambio delle miniature ridisegna tutte le voci. Un test di prestazioni prima della v1.0 (20+ voci).
- **F2d2-10 — "Aggiungi foto" della nota veloce sceglie la voce prima del dialogo** · `triaged` · Premere Modifica o Annulla
  durante l'import può allegare la foto alla voce sbagliata; in modalità diario la superficie è bloccata durante l'inserimento.
  Stessa famiglia di F2d1-5.
- **F2d2-11 — minori rimandati (possono aspettare)** · `triaged`, una riga ciascuno:
  - `PhotoRefs.Format` non toglie i backtick dal nome e `[` nel nome rompe il link nel Markdown esportato;
  - export: un percorso non sicuro o un errore a metà scrittura lancia senza messaggio nel dialogo e può lasciare una cartella
    a metà; l'estensione dell'immagine viene dal nome senza filtro; `ExportJob.FilePath` registra il percorso scelto, non quello
    scritto;
  - composer: `BeginEditAsync` rientrante durante la conferma; `PhotoThumbnails` ricostruita a ogni accesso e il menu `#`
    chiuso a ogni ricarica; una riga con due riferimenti sconosciuti lascia una riga di spazi; `_isInserting` è un bool semplice;
    Salva rifiutato in silenzio durante un inserimento; un clic sul calendario durante un import torna indietro senza dirlo;
  - bozza: due composer della stessa abitudine (ricarica della schermata) possono leggere una bozza vecchia di pochi ms;
  - ricarica delle voci su un evento di completion (`RefreshEntriesAsync`): un Annulla nei pochi ms della ricarica può far
    riaprire la modifica (confrontare `_reloadGeneration` invece di dedurre da `IsEditing`); una modifica riapplicata non porta
    con sé le foto aggiunte o segnate per la rimozione; `JournalDiaryView` si stacca da `PropertyChanged` solo al cambio di
    `DataContext`; nessun test di M2 sul percorso di modifica della nota veloce;
  - editor: maschera degli span di codice con spazi (`` `x`#tag `` è un tag) e dei riferimenti con `\0`; test di tastiera
    senza selezione dopo Ctrl+B, Invio su CRLF e miniatura indecodificabile; tema scuro provato solo dal PNG;
  - test: `RecordsViewTests` imposta la cultura prima del `try`; firma di `CompletionListTests.JournalListAsync`;
  - storia: `ab77aa48` non compila da solo (rinomine senza contenuto; il commit dopo lo completa).

## Onda D9 — SQLite3 Multiple Ciphers al posto del bundle SQLCipher (`D9-*`)

Branch `d9-sqlite3mc`. Provider `SQLite3MC.PCLRaw.bundle` 2.6.1 (SQLite ≥ 3.50), formato dei file invariato (SQLCipher 4,
dichiarato in `CipherPragmas`). Un database del bundle 4.5.2 congelato come fixture (`Fixtures/Cipher`) si apre con lo
stesso contenuto; i `.recbak` di prima si ripristinano.

- **D9-1 — un journal caldo del bundle di prima non si annulla** · `triaged` (deciso dall'autore il 2026-10-28) · Misurato:
  SQLCipher calcola il checksum di una pagina del journal sul testo cifrato, SQLite3MC su quello in chiaro. Il primo record
  non passa, SQLite lo prende per la fine del journal, non annulla niente e il database resta a metà (SQLITE_CORRUPT). MC
  annulla correttamente i propri journal. Succede solo se la build di prima si è chiusa a metà di una scrittura e si
  aggiorna prima di riaprirla; i dati veri arrivano dopo D9. Difesa: `scripts/install-linux.sh` rifiuta di aggiornare se
  c'è `recordum.db-journal`; `LegacyCipherDatabaseTests.A_hot_journal_left_by_the_old_bundle_is_not_rolled_back` tiene la
  misura (se diventa verde al contrario, MC ha imparato i journal vecchi e il controllo nello script si può togliere).
- **D9-4 — avvisi di licenza del nativo** · `fixed` (`sha2.c` BSD-3, rijndael LGPL con eccezione WxWindows, AEGIS, copyright
  della libreria) · resta `triaged`: `THIRD-PARTY-NOTICES.md` non viaggia ancora con `dotnet publish` (packaging, Onda 4).

## Review UI/UX prima della checklist (`UX-*`, 2026-10-28)

Fonti: i PNG headless della suite UI di oggi (chiaro e scuro), il codice delle viste e dei token, `PRODUCT.md` "Come si
presenta", CLAUDE.md §11. Riferimenti scelti dall'autore: **Obsidian** (variabili CSS ufficiali: grigi acromatici a 12
gradini, un solo accento, testo normale/attenuato/tenue, scala UI 12/13/15/20 px, testo dell'editor 16, interlinea 1,5) e
**Loop Habit Tracker** (`iSoron/uhabits`: il colore dell'abitudine sta sul nome, sulle spunte e sui grafici, il resto è
grigio; 20 colori Material 600–700 in chiaro, le tinte 200 in scuro; intestazione dei giorni sopra la griglia). Limiti: il
render headless non è GNOME; mouse, scorrimento e movimento non si vedono; le schermate del dettaglio sono rese fuori da
`MainWindow` e quindi in sans (v. UX-P2). PNG vecchi ignorati: `editor-*`, `livepreview-*`, `theme-*`, `frame-*`.

Certi (visti in un'immagine e confermati nel codice), tutti `reported`:

- **UX-2 — il colore dell'abitudine tinge l'intera riga della Home** · `fixed` (onda 1, nel modo deciso dall'autore: la tinta resta, dosata per tema (9 % / 16 %)) · Oltre alla barra di 4 px, ogni riga ha il fondo
  pastello (in scuro un fango scuro): un muro arcobaleno, contro "il colore identifica… e non decora". In Loop e Obsidian la
  riga è neutra.
- **UX-10 — la Cronologia del diario mostra il Markdown grezzo** · `fixed` (onda 2a: la voce è resa da `DiaryEditor` in sola lettura; `CronologiaColumnTests.Journal_history_is_rendered`, `RecordsViewTests.A_diary_row_shows_its_tag_chips_and_the_photo_label`. Resta: le righe del diario nella Cronologia non mostrano le miniature delle foto, `DiaryEntrySummary` non le porta) · ("## Una giornata al lago", "**fredda**", "[foto]").
- (Già tracciato: **F2b-5**, "Nuova" sopra "Archiviate" nell'intestazione stretta, visibile anche in `configura-light`. **Chiuso dall'onda 1**: `HomeLayoutTests.Narrow_home_has_no_overlap`, rosso sul layout di prima.)

Da verificare a schermo:


Trovati nell'onda 2a (Task 10, PNG e misure; `reported` salvo dove detto — UX2A-1, 5, 6, 8, 9 chiusi in 2b):

- **UX2A-2 — il riepilogo nell'elenco della colonna Note è Markdown grezzo** · `fixed` (2026-11-16, `39073679`, visto il 2026-12-23: `PreviewMarkdown`) ("Giornata 0: \*\*lenta\*\*…") · È la prima riga
  di `NoteRowViewModel.Summary`, come in WPF; manca un helper Markdown → testo.
- **UX2A-3 — `SerializedSecretStoreTests.A_pending_write_of_one_secret_does_not_hold_the_other` instabile su Windows** ·
  Timeout al primo giro della CI di `8c561beb`, verde al rilancio senza modifiche: dipende dai tempi del runner condiviso.
  Il 2026-11-04 la CI Windows è caduta due volte di seguito su questa classe (`99933042`: `A_forget_waits_for_a_late_remember_and_the_key_ends_up_forgotten`, `WriteEntered.Wait` di 5 s; `35d4a013`: questo test), senza modifiche in `Security`: l'instabilità riguarda l'intera classe, non un solo test.
- Minori della review dell'intero branch, rimandati (`reported`):
  - **UX2A-4** · `fixed` (2026-12-22, `7f74e666`: `ScheduleAdherence`, la stessa cifra in testa, nel gruppo e nei documenti) — percentuale "30 giorni" per "N volte a settimana": `ScheduleEvaluator` conta ogni giorno come previsto
    (chi fa 3 su 3 vede ~43%); servirebbero le settimane riuscite sulle settimane della finestra.
  - **UX2A-5** — `fixed` (onda 2b; `HeadCommandTests.CounterTap_without_a_goal_still_shows_the_count_of_the_chosen_day`) — contatore a tocco senza obiettivo: il conteggio del giorno scelto non compare in testa (prima "oggi: N");
    il "−" è un glifo (manca `Icon.Minus`).
  - **UX2A-6** — `fixed` (onda 2b; `HeadCommandTests.After_a_lapse_start_is_the_record_command`, `Abstinence_command_shows_the_error_message`) — astinenza in testa: non mostra `ErrorMessage` né "ricaduta il …" (`RelapsedOnDisplay`).
  - **UX2A-7** · `fixed` (2026-12-23, `1a4e1863`: ogni giorno si dice a parole, il giorno scelto resta in vista, il fuoco è quello di serie; da provare con Narratore e Orca) — `HeatGrid` è un solo controllo: nessun nome di automazione per giorno e nessun indicatore di fuoco da
    tastiera (le frecce funzionano).
  - **UX2A-8** — `fixed` (onda 2b; `HistoryListTests.A_config_change_reloads_the_period_list_with_the_new_series_labels`) — cambi di comportamento condivisi con WPF fuori dall'elenco del piano: `CounterTapQuickAddViewModel` rilegge
    invece di ±1 con la finestra da `DayBoundary` (correzione); `OnHabitUpdated` non ricarica `PeriodRecords` (dopo un
    cambio delle etichette di serie l'elenco del periodo resta vecchio fino al prossimo evento).
  - **UX2A-9** — `fixed` (onda 2b; `HeadCommandTests.Action_button_follows_IsDone_when_the_command_changes_nothing`) — `ActionCommandView`: `IsChecked` OneWay su un `ToggleButton` con comando; se il comando non cambia nulla
    (guardia `IsSaving`) lo stato visivo può divergere da `IsDone` (plausibile, non riprodotto).

## Onda 2b — gruppo, Configura in cinque blocchi, scelta del colore (`UX2B-*`)

Trovati nel Task 9 (PNG in chiaro e in scuro, inventario, misure; tutti `reported` salvo dove detto):

- **UX2B-2 — il gruppo vuoto mostra numeri senza dati** · `fixed` (2026-12-23, `1a4e1863`: nessuna cifra su un gruppo vuoto, e "Aggiungi un'abitudine") ("0 giorni completi di fila", "0%" su 30 giorni) accanto a "Nessuna
  abitudine in questo gruppo" (`group-brief-empty-*.png`): l'anti-obiettivo della spec dice di non farlo; da decidere se i
  numeri spariscono a gruppo vuoto.
- Minori delle review per task, rimandati:
  - **UX2B-M1** — regola del giorno pulito duplicata fra `GroupHistoryQueryService` e `AbstinenceService` (manca un test di parità o un helper comune).
  - **UX2B-M2** — `GroupHistoryQueryService`: la lambda di `ScheduledRules` ricostruita per ogni giorno con un parametro inutile; una seconda query per `SortOrder`; `WalkDepth` senza guardia contro i cicli.
  - **UX2B-M3** — i giorni previsti usano l'`HabitConfig` di oggi: cambiare il programma riscrive lo storico del gruppo.
  - **UX2B-M4** — mancano test per un sottogruppo archiviato, per l'ordine con il sottogruppo per primo, per un'astinenza con orario di reset.
  - **UX2B-M5** — `fixed` (onda di correzioni) — il commento di `GroupFigures` dice che WPF riceve null, ma la DI comune registra il servizio anche per WPF.
  - **UX2B-M6** — `fixed` (con UX2B-5; `HabitScreenFiguresWiringTests.A_childs_abstinence_change_reloads_the_group`) — il test del cablaggio copre `OnCompletionEvent`, non `OnAbstinenceChanged`, per la Panoramica del gruppo.
  - **UX2B-M7** — `Changed` dal menu di una riga ricarica le righe ma non Insieme, mappa e numeri (latente: nel gruppo la riga non ha menu); un `Goal.LoadAsync` vecchio può scrivere dopo un caricamento nuovo.
  - **UX2B-M8** — barra di avanzamento su `Brush.Border` invece di `Brush.Cell`; titolo della mappa = etichetta del periodo (doppione); la soppressione del menu passa da `FindAncestorOfType`; `Icon.LayoutList` non confrontato con Lucide.
  - **UX2B-M9** — `TogetherGrid`: `ScrollToToday` riaccodato a ogni cambio di misura annulla uno scorrimento a mano; la barra orizzontale copre l'ultima riga; `Cells.Render` disegna tutti i giorni × righe senza ritaglio (misurato: 12 figlie × "Tutto" su tre anni ≈ 0,34 s, nel budget).
  - **UX2B-M10** — riassunto dell'orario di reset: "Ereditato" vecchio o nudo per un attimo dopo aver svuotato il campo; `catch (Exception)` in `RefreshInheritedAsync` inghiotte anche l'annullamento; `ResolveUnitAsync` di `GoalSection` senza la stessa guardia.
  - **UX2B-M11** — `HabitBuilder.Recovery.GraceDay` non tradotto in italiano ("Grace day", preesistente; `fixed`: "Giorno di grazia", `SectionSummaryTests`); nessun test raggiunge il campione `JournalEntriesWeek` di `HomeRowFor`.
  - **UX2B-M12** — Configura: `AiSharing` aperto da fuori resta nascosto finché Avanzate è chiusa (nessun chiamante oggi); nessun test che riaprire la colonna ri-aggancia `EditorPane`; la striscia vuota dell'anteprima si vede appena in scuro.
  - **UX2B-M13** — scelta del colore: `FocusSelected` ignora preferiti e tonalità; un nome vuoto dà un'anteprima senza nome; i cerchi hanno per nome solo l'esadecimale e nessuno stato "scelto" per l'automazione.
  - **UX2B-M14** — `TimerStatusBarView`: `FontSize=15` letterale fuori scala (dal piano), da fare token; il test "fatte" non spuntato di `HomeLayoutTests` misura su uno sfondo forse trasparente; la variante "testo" di `HabitTextBrushConverter` ora tarata sulla tinta della riga scelta ovunque.
  - **UX2B-M15** — test: `Task.Delay(50/100)` in `HistoryWiringTests`/`HistoryListTests`; `FakeHabitStartQueryService` torna 0001-01-01 senza `Start`; `HeatmapStrip` costruisce in `MeasureOverride` (chi legge `Cells` prima del layout la trova vuota).

Dalla review dell'intero branch (corretti nell'onda di correzioni, test rossi prima in `HabitScreenFiguresWiringTests`):

- **UX2B-9 — un'astinenza sola aperta nella sua scheda resta vecchia se la si inizia o la si ricade altrove** · `reported` ·
  precedente a 2b: la schermata di un'abitudine non ascolta `AbstinenceStarted`/`AbstinenceLapsed`/`AbstinencePeriodDeleted` del bus
  (`OnAbstinenceChanged` parte solo da sorgenti interne alla schermata; il gestore aggiunto con UX2B-5 vale solo per i gruppi).
  Orologio e stato Inizia/Ricaduta della scheda restano vecchi, e un secondo clic lì registra l'azione opposta. Rimedio: instradare
  l'evento con `HabitNodeId == Node.Id` in `OnAbstinenceChanged`, evitando la doppia ricarica dalle sorgenti interne.
- Minori della review dell'intero branch, rimandati (`reported`):
  - **UX2B-M16** — il chevron di un sottogruppo nella colonna del gruppo non fa niente (`PanoramicaViewModel.RebuildRows`, `GroupRow.axaml:47`).
  - **UX2B-M17** — le righe si ricostruiscono a ogni ricarica: fuoco e posizione da tastiera nella colonna del gruppo si perdono dopo ogni registrazione rapida.
  - **UX2B-M18** — `Group.Head.Subtitle` usa `TotalChildren` (senza le astinenze mai iniziate): "2 abitudini" con tre righe; manca il singolare.
  - **UX2B-M19** — l'inizio dell'abitudine sola (e del gruppo) si legge una volta in `LoadAsync`: una registrazione retroattiva prima dell'inizio non allarga "Tutto" e i numeri finché non si riapre.
  - **UX2B-M20** — ricaduta e ripartenza nello stesso giorno: `GroupProgress.IsDoneToday` lo conta fatto, la query esclude il giorno della ricaduta.
  - **UX2B-M21** — fase di "ogni X giorni": la query del gruppo si ancora a `StartsOn`, aggregatore delle serie e numeri dell'abitudine a creazione/inizio: possono differire quando la prima registrazione precede la creazione.
  - **UX2B-M22** — due stringhe italiane esistenti cambiate ("Salva come template" → "modello", "Pianificazione" → "Programma"): cambiano anche le etichette di WPF.
  - **UX2B-M23** — mappa del gruppo in Settimana/Mese: i pulsanti dei giorni eseguono ancora `SelectCommand` (senza effetto).
  - **UX2B-M24** — dalla review del Task 9: `TogetherGrid.HeaderLabel` `[..1]` su un nome di giorno vuoto o una coppia surrogata; il `Close` di `OpenOnceAsync` del test di prestazioni non sta in un `finally`; "Insieme" in Settimana è un blocco di ~50 px in un pannello di ~950.
  - **UX2B-M25** — dopo UX2B-8: `MoveAsync` non pubblica eventi, quindi un'abitudine spostata nel gruppo dalla Home mentre il gruppo è aperto non c'è finché non lo si riapre (prima ci entrava alla sua prima registrazione, perché ogni registrazione ricaricava). Vale anche per un'abitudine riattivata dall'archivio dalla Home. Rimedi: un evento di spostamento in Data, oppure, per un id sconosciuto, risalire al genitore e ricaricare se sta sotto il gruppo.

## Onda 3a — il creatore nei cinque blocchi e il selettore dei modelli (`UX3A-*`)

Chiusi: **UX-11** e **UX-12** (sopra, col test che lo prova). Trovati nel Task 7 (PNG in chiaro e in scuro, inventario
dell'Appendice A "Creare") e nelle review per task; tutti `reported` salvo dove detto.

- **UX3A-4 — Invio su Rinomina/Elimina nel ⋮ di un tuo modello** · `reported`, **verifica a schermo** · deve agire sul menu e
  mai eseguire "Usa" sulla scheda scelta. In headless i tasti di un `MenuItem` non passano dalla lista: il test copre il
  pulsante ⋮ (`HabitTemplatePickerTests.Keys_on_the_card_menu_stay_with_the_menu`, rosso prima), la metà del `MenuItem` solo a
  schermo.
- Minori delle review per task, rimandati (`reported`):
  - **UX3A-M1** — modelli scritti a mano o importati: `HabitTemplateService` scrive tolleranza, riposo e `rolling_days` dal
    payload senza controllare l'intervallo; un payload `Rolling` senza `rolling_days` fallisce il CHECK dopo aver creato nodo
    e config (abitudine a metà; precedente, ora più raggiungibile). Il creatore lo carica come `Rolling` senza giorni e
    blocca "Crea abitudine" (Ruling 4), e "Usa" passa a "Personalizza…" (Ruling 9).
  - **UX3A-M2** — `LoadTemplateAsync` senza guardia contro una seconda chiamata o una chiamata prima di `InitializeAsync`;
    `LoadMetric`/`LoadSession` scartano in silenzio campi rifiutati e timer `Stopwatch`/con obiettivo; `FindOrStageUnit` non
    controlla che una metrica in secondi prenda un'unità di tempo.
  - **UX3A-M3** — creatore: manca la riga che spiega per gesto del diario, tolleranza, giorni mobili e riposo (anche
    Configura non ha gli `Editor.Help.*`); spegnere la sessione tiene riposo e richiesta automatica (tornano riaccendendola).
  - **UX3A-M4** — selettore: la riga del tipo della scheda (dal payload) e quella del dettaglio (dal creatore) possono
    differire su un payload scritto a mano; l'errore di caricamento del dettaglio va solo in `Debug.WriteLine`. (`fixed`
    nell'ondata finale: `DetailFailed` torna falso quando comincia il caricamento della scheda successiva,
    `HabitTemplatePickerTemplateTests.After_a_failed_detail_the_next_card_shows_the_normal_placeholder_while_it_loads`; e le
    schede ufficiali sono in ordine col nome tradotto, `.Official_cards_are_sorted_by_their_translated_name`; rossi prima.)
  - **UX3A-M5** — etichette: `OnEditorLabelsChanged` → `RebuildEditor()` svuota le righe dal setter di una riga (rientrante,
    i test passano). (`SamplePreviewFactory` e `labels[1]`: chiuso, passa già da `ScaleLabelText.At`.)
  - **UX3A-M6** — solo codice e test: il test UI dei menu legge la tendina chiusa, non le voci; commento sull'escape
    rilassato del JSON delle etichette (cosmetico) e posizione di `s_labelsJsonOptions`; i valori `.Labels` dei `.resx`
    divisi da `|` senza commento per chi traduce; mancano un test di `CanLaunch` per sessione + riposo 0 e un giro
    creatore → `InstantiateAsync` con le chiavi nuove; i conteggi di `Customize_then_cancel` non possono andare in rosso;
    `ScheduleBrick.IsExpanded` morto per Avalonia e tre righe di test senza effetto; `ReportRejected` legge il
    `DataContext` al momento dell'evento.
- Ondata finale, anche: un modello senza `config` (forma del builder di prima della 2.4) si carica nel creatore con il
  recupero della serie a `None`, come `InstantiateAsync` (prima restava il `GraceDay` del creatore) · `fixed`,
  `BuilderTemplateParityTests.A_payload_without_config_loads_with_no_streak_recovery_like_InstantiateAsync`, rosso prima; e
  `OfficialTextsTests.The_card_name_and_the_created_habit_name_are_the_same_text` tiene uguali `Template.Official.NN.Name`
  (la scheda) e `Template.Text.<Nome>` (l'abitudine creata) in `en-US` e `it-IT` (provato rosso alterandone una).
- Accettati, `triaged` (dalla review dell'intero branch):
  - **UX3A-A1** — il selettore WPF mostra i nomi tradotti, ma `PickAsync` → `InstantiateAsync` crea l'abitudine coi testi
    seminati (inglesi). Deriva solo WPF; WPF si spegne a F8.
  - **UX3A-A2** — il Ruling 5 e UX3A-2 toccano anche Configura WPF (`ScalesSectionViewModel` è condiviso): la casella del
    `LabelsJson` grezzo riceve le etichette tradotte a ogni cambio di scala.
  - **UX3A-A3** — "Usa" passa dal creatore nascosto, che registra il colore del modello fra i colori recenti dell'utente
    (`InstantiateAsync` non lo faceva).
  - **UX3A-A4** — mentre si carica il dettaglio di una scheda nuova resta visibile quello della precedente, ma "Usa" agisce
    sulla scheda nuova.
- Domande per l'autore:
  - **UX3A-Q1** — "journal" o "diario" come parola italiana del tipo (`Home.HabitType.Journal`, condivisa con la Home); nelle
    schede si legge anche "resistenza" per "Smettere di fumare", mentre il creatore dice "Astinenza" · `fixed` (onda
    "Giornata", Task 1): deciso "diario" (mai "journal" in italiano) e "astinenza" ovunque (mai "resistenza"/"resistance"),
    in `docs/GLOSSARY.md`. Test: `GlossaryGuardTests.Italian_values_avoid_forbidden_words`,
    `GlossaryGuardTests.English_values_avoid_forbidden_words`.
  - **UX3A-Q2** — il "+" nei titoli delle tessere ("+ Quantità", "+ Testo libero") contro la spec "Quantità · Tempo · Scala · Testo"
    · `fixed` (onda "Giornata", Task 2): via il "+" dal testo delle tessere (resta l'icona del pulsante). Test:
    `HabitBuilderViewModelTests.Builder_tiles_have_no_plus_in_the_title`.
  - **UX3A-Q3** — l'unità "sets": "Serie" (si confonde con le serie delle registrazioni e la streak) o "Set" · `fixed`
    (onda "Giornata", Task 1): "serie" resta solo all'unità `sets` (e alle serie dei grafici); lo streak è "di fila" e
    le più registrazioni nello stesso giorno sono "registrazioni" (`docs/GLOSSARY.md`). Test:
    `GlossaryGuardTests.Italian_values_avoid_forbidden_words`.
  - **UX3A-Q4** — "2 hours" (UX3A-1): simbolo ("2 h") o nome tradotto ("2 ore")? · `fixed` (onda "Giornata", Task 2):
    simbolo se c'è ("2 h", "20 min"), altrimenti nome tradotto ("12 pagine"), via `UnitLabel` (`docs/GLOSSARY.md`).
    Test: `UnitLabelTests.Unit_next_to_a_value_uses_the_symbol_when_there_is_one`,
    `UnitLabelTests.Unit_next_to_a_value_otherwise_the_translated_name`.

## Onda "Giornata" (`GIO-*`)

**Finding della revisione del 2026-11-10 chiusi dall'onda**


- **B8 — la mappa dell'anno** · `fixed` (2026-11-19, `gio11-minori`; l'autore ha scelto fra tre varianti disegnate su un
  banco di prova: "A e C, con un tasto che da settimane passa a giorni"). `HeatGrid` (Cronologia, mappa del gruppo,
  "Tutto") mette le iniziali dei mesi sopra le colonne e allarga le celle da 11 fino a 18 px per riempire lo ScrollViewer
  (sotto 11 px si scorre come prima). "Insieme" del gruppo, oltre i tre mesi: una cella per settimana (più piena quanti
  più giorni fatti), larga fino al bordo, i mesi sopra, niente scorrimento né linea orfana a 1000 px; "Mostra i giorni"
  (`TogetherGrid.Expanded`) apre ogni figlia nella sua mappa 7 × settimane, "Mostra le settimane" la richiude. Fino a tre
  mesi resta giorno per giorno. Test: `CronologiaColumnTests.Period_bar_switches_the_map_shape` (mesi, larghezza),
  `GroupScreenTests.Together_follows_the_period`, `GroupScreenTests.Together_year_opens_day_by_day_and_back`; PNG
  `group-brief-together-year-*`, `group-brief-together-year-days-*`, `habit-period-year-*`.

Fuori dall'onda non resta niente di aperto; B9 ha la sua immagine di confronto
(`home-manifesto-comfortable-light-900-inchiostro.png` accanto a `home-manifesto-comfortable-light-900.png`,
`GiornataScreenshotTests.Home_with_values_in_ink_B9`).
**B9 deciso dall'autore il 2026-11-16, viste le due immagini affiancate: i valori restano nel colore dell'abitudine.** Chiuso, nessun codice.

- **Cosa si vede nella prima Home piena** (Task 3, PNG `home-manifesto-{light,dark}-{900,360}.png`, fixture
  `ManifestHome`: un gruppo con tre azioni e sei abitudini sciolte, oggi 4 fatte su 9). Regge: a 900 e a 360 nessun nome
  troncato, la testa sta su una riga, i nove colori si distinguono in chiaro e in scuro, a 360 l'intestazione scende a
  quattro giorni e le righe la seguono. Tutti `reported`:
  - **GIO-2 — le strisce dentro un gruppo non stanno sotto le colonne dell'intestazione** · `fixed` (2026-11-17): le
    figlie rientravano di 6 px a destra per ogni livello di cornice, quindi in un sottogruppo lo scarto cresceva e una
    correzione sulla sola striscia sarebbe finita sotto il log rapido. Scelta dell'autore fra tre varianti
    (`docs/design/2026-11-17-gio2-gio4/`): **B1, bordo destro comune** — tutte le card finiscono allo stesso x
    (`GroupFrames.RightInset` = 4) e le cornici chiudono a destra su un'unica linea; l'intestazione rientra degli stessi
    4 px. `HomeLayoutTests.Today_column_is_aligned_across_strip_lengths` ora ha una nipote in un sottogruppo e chiede
    ±1 px a ogni riga (rosso prima: 6 px); stessa regola in `GiornataScreenshotTests`.
  - **GIO-3 — a 900 px l'intestazione ha 14 giorni ma quasi tutte le righe ne riempiono 7** · `fixed`: solo l'astinenza disegna
    14 colonne; azioni, contatori, stato e diari usano le ultime 7 (`HomeStrip.Days7`), e le sette etichette di sinistra
    stanno sopra il vuoto. Da decidere con le tre righe del Task 9.
    **Dal Task 7 (2026-11-12) pesa di più**: i 14 giorni dell'intestazione si cliccano, quindi si può scegliere un giorno
    da 7 a 13 giorni fa che su quasi tutte le righe non ha una cella: il titolo e la fascia lo dicono, il log rapido ci
    scrive, ma la riga non lo mostra.
    **Deciso dall'autore (2026-11-13): le righe seguono l'intestazione.** Quanti giorni si vedono lo decide la Home dalla
    larghezza, uguale per tutte le righe (14 / 7 / 5 / 4, `HomeRowsMetrics.VisibleDays`); l'abitudine dice solo se la
    striscia c'è. `HomeRowPresentation.ResolveStrip(prefs)` torna `None` o `Days14`, e un `Days7` salvato prima vale come
    sì (l'enum resta: è nei dati). In Configura la scelta è "Nessuna / Ultimi giorni" (`Editor.HomeRow.Strip.Shown`; via
    `.Days7` e `.Days14`). Anche l'anteprima del creatore ha 14 celle per ogni tipo. Test:
    `HomeLayoutTests.Every_row_has_a_cell_under_every_header_day` (rosso provato col taglio a 7 di prima),
    `HomeRowPresentationTests.ResolveStrip_is_yes_or_no`, `HomeRowSectionViewModelTests.A_seven_days_strip_saved_before_shows_as_the_strip`.
    A 660 px i nomi stanno ancora interi (PNG di prova). Resta da guardare a schermo.
  - **GIO-4 — il pulsante di spunta è uguale per una fatta e una non fatta** · `fixed` (2026-11-17): "Letto rifatto"
    (non fatta oggi) aveva lo stesso segno nel pulsante di "Stretching" (fatta). Scelta dell'autore fra quattro varianti
    (`gio4-varianti.png`): **A2, tinto** — un'azione fatta nel giorno scelto ha il fondo tinto (alfa 48) e il bordo
    pieno nel colore; solo le azioni (ricaduta, +, stato e matita sono comandi uguali ogni giorno).
    `HomeRowViewModel.IsQuickLogDone`, classe `done` su `Button.quicklog`. Test
    `HomeLayoutTests.A_done_action_has_a_tinted_quick_log_button`, rosso prima.
- **GIO-5 — con la lista vuota per un filtro, il filtro non si può più togliere** · `fixed` (2026-11-17, `agy-minori`: stato `HomeState.NoResults` con "Togli i filtri", strumenti visibili; `HomeNoResultsTests`, `HomeNoResultsViewTests`) · precedente all'onda,
  letto nel codice durante il Task 7 (non provato a schermo). `HomeViewModel.Rebuild` mette `State = Empty` quando non
  resta nessuna riga, e lente, "fatte" e ordinamento si vedono solo con `State == Loaded`: con "fatte" acceso e tutto
  fatto resta lo schermo vuoto col germoglio ("crea un'abitudine") e il pulsante per spegnere il filtro non c'è. Prima del
  Task 7 valeva anche per la ricerca; ora la casella di ricerca aperta resta a vista. Serve uno stato "nessun risultato"
  distinto da "nessuna abitudine".
- **GIO-6 — tornata la Home a oggi, la schermata aperta da un giorno passato resta su quel giorno** · `reported` ·
  dal Task 8 (2026-11-13), letto nel codice e fissato da un test (`Opening_from_today_leaves_the_screen_on_its_day`), non
  provato a schermo. Home su ieri → clic su "Peso": la schermata si apre su ieri. "Torna a oggi" nella Home: la scheda
  resta su ieri, e anche il log rapido della riga (che da oggi apre la schermata) la lascia lì. La schermata lo dice in
  testa ("per lunedì 9 novembre" e "torna a oggi", in piccolo), ma la Home accanto dice "Oggi". È la regola del
  piano: da oggi la Home non tocca il giorno della schermata, perché un diario aperto sulla bozza di ieri riceverebbe
  la domanda "cambiare giorno?" a ogni apertura. Da decidere: lasciare così, oppure da oggi riportare a oggi la
  schermata **tranne** quando il diario ha una modifica aperta. Vale anche il contrario, per scelta (Task 8, "Com'è
  stato fatto"): cambiare giorno nella Home non sposta una schermata già aperta.
- **GIO-7 — in scuro i quadratini vuoti di "Segni" si leggono poco** · `fixed` · dal Task 9 (2026-11-13), visto nei PNG
  `home-manifesto-marks-dark-*`. Il vuoto è `Brush.Border` (in scuro quasi il colore del pannello) e sulla tinta della riga
  sparisce: la settimana sembra fatta di soli giorni pieni. Il mockup usa un grigio suo (`--cellbg`, `#33332f` in scuro),
  un po' più chiaro. Da decidere a schermo: un token nuovo per la cella vuota, oppure `Brush.Border` più marcato.
  **Deciso dall'autore (2026-11-13): un colore apposta.** Token `Brush.CellEmpty`: `#E9E8E4` in chiaro (il mockup),
  `#3F3F3B` in scuro (il `#33332F` del mockup faceva 1,26 sul pannello, poco più di `Brush.Border`; questo 1,51). Guardia in
  `TokenContrastTests.Ink_and_states_read` (≥ 1,2 sul pannello in entrambi i temi; rosso provato col vecchio colore, 1,17).
  Resta da guardare a schermo.
- **Chiusura dell'onda (Task 15, 2026-11-16)** — inventario, PNG e review dell'intero branch.
  - **Inventario** (Antigravity Hydrogen, sola lettura, contro `ux3a-creator-templates`): venti voci della Home
    controllate una per una (viste Attive/Archivio/Cestino, ricerca, "fatte", ordinamenti, "+ Nuova" abitudine e gruppo,
    rinomina, fissa, archivia, elimina, ripristina, trascinamento, selezione multipla, "reset 5:00", cifre chiave, cornici
    dei gruppi, menu della riga, log rapido, stati vuoto/errore/caricamento): nessuna persa; quelle cambiate sono tutte
    scritte nel piano.
  - **Review dell'intero branch** (Antigravity Argon, 24 minuti; Opus su Antigravity era senza quota): 2 alte e 4 medie,
    verificate nel codice una per una. Corrette nell'ondata finale le quattro nate nell'onda (GIO-12…15); le altre sono
    qui sotto.
  - **GIO-8 — nell'editor della colonna Note il secondo punto di un elenco resta "- "** · `fixed` (2026-11-17, `agy-minori`: la riga del cursore resta grezza solo con l'editor a fuoco; `DiaryEditorBulletTests`, rosso provato) · precedente
    all'onda (l'editor del diario di F2d-2), visto in `habit-notes-light.png`: di "- 14 km\n- ritmo 5:40" il primo ha il
    pallino, il secondo il trattino; il blocco del giorno, sola lettura, li rende giusti tutti e due.
  - **GIO-9 — il giorno di una ricaduta è "pulito" nella striscia della Home** · `reported` · regola precedente
    (`HabitTreeQueryService`, banda dell'astinenza: un periodo copre ogni giorno che tocca, compreso quello in cui
    finisce), ma dall'onda pesa di più: su un giorno passato il conto "x di y" e il filtro "fatte" leggono quella cella,
    quindi il giorno della ricaduta conta come fatto, mentre la schermata dell'abitudine lo segna come ricaduta
    (`BuildAbstinenceMarkersAsync`). **Da decidere con l'autore**: se la ricaduta svuota la cella, cosa mostra un giorno
    con ricaduta e nuovo inizio.
  - **GIO-10 — la schermata di un'astinenza non segue ciò che succede fuori da lei** · `fixed` (2026-11-18, branch
    `gio10-abstinence-screen`): il servizio annuncia sul bus ogni inizio, ricaduta ed eliminazione, da dovunque partano;
    la schermata di un'abitudine sola ora ascolta il bus per sé (prima solo i gruppi) e non più i segnali interni della
    casella, della striscia e dell'elenco del giorno, che con il bus avrebbero ricaricato due volte. Test:
    `HabitScreenAbstinenceFollowTests` (Inizia dalla Home; periodo aperto eliminato dall'elenco della Cronologia; una
    ricaduta dalla casella rilegge quanto una da fuori: 9 letture, 18 col segnale interno rimesso). Il finto servizio
    dei test annuncia sul bus come quello vero. Difetto di prima:
    `OnAbstinenceEvent` ascolta il bus solo per i gruppi: "Inizia" dalla riga della Home con la scheda aperta lascia la
    scheda su "Inizia". E l'elenco dei periodi in fondo alla Cronologia (`PeriodRecords.Periods`) non è collegato a
    `OnAbstinenceChanged`: eliminato da lì il periodo aperto, l'orologio in testa continua a correre. Letto nel codice,
    non provato a schermo. Correggerlo dal bus vuole una guardia contro la doppia ricarica.
  - **GIO-6, un caso in più**: Home su ieri → apro "Senza fumo" → "Torna a oggi" → log rapido della riga: il riquadro
    della ricaduta dice "La ricaduta va su lunedì 9 novembre" mentre la Home dice "Oggi". Lo dice, ma è il caso in cui
    lasciare la schermata sul giorno vecchio costa di più.
  - **GIO-11 — minori dalla review** · `fixed` (2026-11-19, branch `gio11-minori`; le sottoscrizioni il 2026-12-01). La selezione
    sovrascritta dal ricaricamento `fixed` il 2026-11-17 (`agy-minori`: `HomeReloadSelectionTests`, rosso provato). Il
    filtro che riduce due righe scelte a una non porta più la sua schermata sul giorno della Home: la Home alza
    `IsRestoringSelection` mentre rimette la selezione e `MainWindowViewModel` non lo prende per un'apertura se la scheda
    c'era già (`MainWindowViewModelTests.A_filter_that_shrinks_a_multi_selection_to_one_row_does_not_move_its_screen`,
    rosso provato). La nota in Markdown grezzo **non si riproduce**: un clic sulla mappa le prende il fuoco e la casella
    torna resa, e i tasti della Home si fermano in una casella di testo; resta la guardia
    `CronologiaColumnTests.A_day_chosen_on_the_year_map_shows_its_note_rendered_even_from_the_focused_box` (mai rossa).
    Le sottoscrizioni `fixed` il 2026-12-01 (`telefono-onda4`, Task 12): `HomeViewModel.Dispose` rilascia le sette
    sottoscrizioni al bus e i gestori delle righe, e una riga sostituita da un ricaricamento perde `ExpandToggled`
    (`HomeViewModelDisposeTests`, rosso provato). Testo di prima: `HomeViewModel` non rilascia le sette sottoscrizioni al
    bus né `ExpandToggled` delle righe sostituite (precedente; la Home vive quanto l'app);
    `ReloadPreservingSelectionAsync` legge la selezione prima dell'attesa e la rimette sopra una scelta fatta nel
    frattempo; nel blocco del giorno, cambiando giorno dalla mappa dell'anno con la casella della nota a fuoco, la nota
    del giorno nuovo resta in Markdown grezzo finché la casella non perde il fuoco.
  - **Dai PNG**: nei gradini dello stato di `habit-state-*.png` le etichette sono in inglese ("Very low"…) perché la
    fixture usa la scala seminata senza passare dal creatore (che fissa quelle tradotte, UX3A-2): non è un difetto
    dell'app; "Very good" va su due righe sotto il gradino. GIO-4 (il pulsante di spunta uguale per fatta e non fatta)
    si vede ancora in tutte le versioni.
  - **Ondata finale** (test e correzioni scritti da Antigravity Hydrogen su brief, 151 s; ogni test provato rosso contro
    il codice di prima), tutti `fixed`:
    - **GIO-12 — "fatte" su oggi non nascondeva un'astinenza in corso**: il filtro leggeva `HasEntryOn` (per oggi
      `IsCompletedToday`, mai vero per un'astinenza) mentre il conto "x di y" usa `IsDoneOn`; su ieri la nascondeva. Ora
      il filtro usa `IsDoneOn`. Test: `HomeDayTests.Hide_done_on_today_hides_an_abstinence_in_progress`.
    - **GIO-13 — dopo un clic su ‹ ›, "fatte" o un altro pulsante le frecce erano morte**: il fuoco restava sul pulsante
      e la Home gli lasciava tutti i tasti. Un pulsante tiene solo Spazio e Invio; tendine e menu tengono tutto come
      prima. Test: `HomeKeyboardTests.Arrows_still_work_with_the_focus_on_a_button`.
    - **GIO-14 — cambiato un filtro, la riga scelta restava un'istanza staccata**: ricerca, "fatte", ordinamento, filtri
      e apri/chiudi di un gruppo rifacevano le righe senza riallineare `SelectedRow`: ↓ saltava alla prima riga e Spazio
      registrava una riga che il filtro aveva nascosto. Ora passano da `RebuildPreservingSelection`. Test:
      `HomeDayTests.A_filter_that_hides_the_selected_row_clears_the_selection`,
      `HomeDayTests.A_filter_keeps_the_selected_row_as_a_live_row`.
    - **GIO-15 — la nota del giorno poteva nascere due volte**: uscire dalla casella salva senza attendere (Task 13), e
      il clic su un altro giorno salva di nuovo: `ExecuteAsync` non consulta `CanExecute`, quindi col primo salvataggio
      ancora in volo partiva una seconda creazione, e la nota del giorno vecchio poteva diventare quella corrente del
      giorno nuovo. `DayNoteViewModel` mette in fila i salvataggi, carica il giorno nuovo dopo che il vecchio è salvato e
      non adotta una nota di un altro giorno. Test: `DayNoteViewModelTests.Two_saves_in_a_row_create_one_note`,
      `DayNoteViewModelTests.A_save_in_flight_does_not_leak_into_the_next_day`.
- **Deciso dall'autore il 2026-11-16, sulle immagini** (`docs/design/2026-11-16-ricaduta/`): da fare in un task a parte.
  - **GIO-6 · `triaged`: vince il giorno della Home.** Ogni gesto che parte dalla Home (aprire, registrare, la ricaduta)
    porta la schermata sul giorno della Home, oggi compreso. Unica eccezione: una schermata con una scrittura in corso
    su un altro giorno (bozza del diario, nota del giorno non salvata) resta dov'è.
  - **GIO-9 · `triaged`: il giorno di una ricaduta non è un giorno pulito.** Nella Home la cella mostra una × grigia
    attenuata (in "Segni" il quadratino vuoto con la × dentro, `home.png`); quel giorno non conta nel "x di y" e "fatte"
    non lo nasconde. Ricaduta e nuovo inizio nello stesso giorno: resta ×, il primo giorno pulito è il successivo.
  - **Il calendario della Cronologia**: il giorno della ricaduta è una cella vuota col contorno e una × grande al
    centro nel colore dell'abitudine, il numero piccolo in alto a sinistra (`calendario-d3.png`, secondo riquadro); via
    la tacca di oggi, che copre il numero e lascia la ricaduta come la cella più piena del mese. Da curare: la × è
    l'icona Lucide, non un carattere; per i colori chiari la correzione di contrasto già usata per i numeri delle
    strisce; i giorni scoperti restano senza tinta come sono.
- **Fatto il 2026-11-16, task "ricaduta e giorno della Home"** (in sessione; ogni test provato rosso contro il codice
  di prima; PNG `home-ricaduta-marks-light`, `home-ricaduta-comfortable-light`, `habit-abstinence-*`):
  - **GIO-9 · `fixed`.** `HabitTreeQueryService` mette a 0 la banda nel giorno in cui un periodo finisce (anche se quel
    giorno ne comincia un altro) e lo segna in `HomeTreeRow.LapsesLast14Days`; `GroupProgress.IsDoneToday` non conta
    un'astinenza ricominciata oggi dopo una ricaduta. La cella è `StripCell.IsLapse`: "×" nel testo tenue in Larga e
    Compatta, quadratino vuoto con la × Lucide in Segni. Test:
    `HabitTreeQueryServiceTests.GetHomeTreeAsync_the_day_of_a_lapse_is_not_a_clean_day`,
    `HomeRowStripCellsTests.The_day_of_a_lapse_is_a_cross_and_not_on`,
    `HomeDayTests.A_lapse_today_is_not_done_even_after_starting_again`, `HomeRowsTests.The_day_of_a_lapse_is_a_faint_cross`.
    Non toccata: la striscia a 7 giorni della Panoramica di un gruppo mostra quel giorno vuoto, senza ×.
  - **Il calendario · `fixed`.** La ricaduta è una cella vuota (`Step` 0) col contorno di 1,5 e la × Lucide nella
    variante "testo" del colore dell'abitudine, il numero a 9 in alto a sinistra; la tacca non c'è più. Le heatmap di
    "3 mesi" e "Anno" la mostrano come giorno vuoto. Test: `HistoryMapTests.Lapse_is_an_empty_marked_cell_not_a_red_day`
    e le asserzioni in `HabitScreenScreenshotTests.Each_case_with_the_log_open` (caso astinenza).
  - **GIO-6 · `fixed`.** `MainWindowViewModel.LandOnHomeDayAsync` porta la schermata sul giorno della Home, oggi
    compreso (il giorno dell'abitudine, `CurrentDay`). Resta dov'è, senza domande, se
    `HabitScreenViewModel.HasWritingInProgress`: testo o tag della voce nuova del diario, una voce in modifica con
    cambiamenti, una foto in attesa, la nota del giorno non salvata. Una modifica aperta e intatta non la trattiene. La ri-selezione che la
    Home fa da sola e il cambio di giorno nella Home continuano a non spostare una schermata aperta. Test:
    `MainWindowViewModelTests.Opening_from_today_brings_the_screen_to_today`,
    `MainWindowViewModelTests.A_screen_with_writing_in_progress_stays_on_its_day`.
  - **Review di Antigravity Argon** (sola lettura, 1 alta, 1 media, 2 basse, verificate nel codice). Corrette: un clic
    sulla riga già scelta non cambiava `SelectedRow` e la schermata restava sul giorno vecchio (ora
    `HomeViewModel.SelectedRowClicked`, raccolto da `MainWindowViewModel`); una ricaduta nelle code fuori mese della
    griglia era segnata (`HistoryMapTests.A_lapse_outside_the_month_is_not_marked`); una foto in attesa nella voce
    nuova conta come scrittura in corso. Non corretta, `reported` con **GIO-11**: con due righe scelte e un filtro che
    ne nasconde una, la Home rimette la selezione sull'altra e `MainWindowViewModel` lo prende per un'apertura (la
    schermata va sul giorno della Home); il meccanismo è precedente.
- **Revisione dei PNG con l'autore (2026-11-16)** — 23 fogli chiaro/scuro (Giornata e 3a), suite UI 858 verde, CI verde
  su `622f2273`. Le varianti disegnate sulla Home vera stanno in `docs/design/2026-11-16-revisione-png/` (banco di prova
  usa-e-getta, nessun codice di prodotto rimasto). Rilievi dell'autore, con ciò che dice il codice:
  - **GIO-16 — in "Segni" la cornice del giorno scelto è troppo spessa e stona** · `fixed` (scelta dell'autore: **A2**, sottile e
    grigia; test `HomeRowsTests.Marks_draws_squares_and_no_text`, rosso prima) · immagini `A-segni-cornice-*` · oggi 2 px d'inchiostro staccata di 1 px dal quadratino (`HeatmapStrip.BuildMarkCells`).
    Varianti: A1 sottile d'inchiostro, A2 sottile grigia, A3 contorno sul quadratino stesso.
  - **GIO-17 — nell'intestazione il riquadro del giorno scelto è troppo grande** · `fixed` (scelta dell'autore: **B3**, un
    contorno d'inchiostro alto 18; test `HomeRowsTests.The_selected_header_day_is_an_outline`, rosso prima) · immagini
    `B-testa-giorno-*` · oggi una pillola piena larga quanto la colonna (26×22): a 360 px tocca i giorni vicini ("dom[lun]oggi").
    Varianti: B1 pillola bassa, B2 sottolineato, B3 contorno.
  - **GIO-18 — una linea che segue l'astinenza** (idea dell'autore: dare soddisfazione al percorso; si interrompe il
    giorno della ricaduta e riprende) · `fixed` (scelta dell'autore: **C2** in Segni, i quadratini fusi in un nastro con
    un ponte nello spazio fra le colonne, `BandBridge`; **C1** in Larga e Compatta, una linea di 2 px sotto le spunte,
    `BandLine`; test `HomeRowsTests.An_abstinence_in_Marks_is_a_band_torn_by_the_lapse` e
    `.An_abstinence_with_checks_has_a_line_under_them`, rossi prima) · immagini `C-astinenza-*` · C1 linea sotto spunte/quadratini, C2 solo
    la linea (Larga, Compatta) e quadratini fusi in un nastro (Segni). La striscia di prima dell'onda (`StripStyle.Band`,
    `BuildStyledCells`) era già un nastro continuo.
  - **GIO-19 — Impostazioni › Aspetto: Compatta e Larga sembrano uguali** · `fixed` (ogni esempio ha
    sopra la sua intestazione dei giorni, `SettingsViewModel.HomeRowsSampleDays`; `DayHeaderView.SelectCommand` al posto
    del cast su `HomeViewModel`; test `AppearancePageTests.Each_choice_shows_its_day_header_over_the_strip`, rosso prima)
    · la differenza vera sono i nomi
    dei giorni in testa (iniziali contro "lun mar") e l'altezza della riga (30 contro 36), ma l'anteprima
    (`AppearancePage`, `RowPreview`) disegna la sola riga, senza intestazione: restano 6 px di altezza.
  - **GIO-20 — le anteprime di creatore, selettore dei modelli e Configura disegnano la striscia di prima** (barrette,
    pallini) · `fixed` (`HomeRowFor` scrive anche `Values`; la versione delle righe arriva alle anteprime da uno stile
    dell'applicazione, `HomeRowsAppStyle`, che `App` aggiorna a ogni cambio della preferenza; test
    `SamplePreviewFactoryTests.The_home_row_writes_its_days_like_the_home`,
    `RowPreviewTests.A_sample_row_is_drawn_like_the_home_in_the_chosen_version`, rossi prima) ·
    `SamplePreviewFactory.HomeRowFor` riempiva `Counts` e `Fractions` ma non `Values`, e senza
    `Values` `HeatmapStrip` cade su `BuildStyledCells`. L'anteprima deve scrivere le celle come la Home, nella versione
    delle righe scelta in Aspetto.
  - **GIO-21 — "Tolleranza (minuti)" e "Secondi timer di riposo" non spiegano cosa fanno** · `triaged` · **nascosti il
    2026-11-16 per scelta dell'autore** (creatore: i due campi restano nell'albero con `IsVisible="False"`; Configura:
    `StreakSectionViewModel.HasAdvanced` falso, il riposo nascosto in `TimerAdvancedView`; i valori salvati restano;
    test `BuilderBlocksTests.Advanced_is_closed_and_holds_tolerance_rolling_segments_rest_prompt_ai` e
    `ConfiguraBlocksTests.Advanced_is_closed_and_holds_the_advanced_parts`, rossi prima). Farli funzionare è in ROADMAP,
    passo 7: nemmeno l'autore ricorda cosa dovesse fare la tolleranza, va deciso lì. Com'erano: non fanno
    niente: `StreakToleranceMinutes` e `RestTimerSeconds` si salvano e finiscono nella storia della config, ma nessun
    aggregatore né il timer della sessione li legge (cercati in `src`, fuori da creatore, Configura e modelli). L'autore
    chiede una riga di spiegazione e l'unità a scelta (minuti anche per il riposo). Da decidere: nasconderli finché non
    hanno effetto, oppure "In arrivo" come "Richiesta automatica".
  - **GIO-22 — i tag di un'abitudine non servono a niente che si veda** · `fixed` (2026-11-17) · Configura › Tag li
    assegna e `HomeViewModel.TagFilter` filtra le righe, ma la Home su Avalonia non aveva un comando per sceglierli, e
    la ricerca guardava solo il nome. (I tag delle voci del diario sono un'altra cosa.) Ora: voce "Tag" nel menu ⋯ (solo
    i tag che qualche riga ha, scelta singola), pastiglia col nome del tag accanto a "fatte" che toglie il filtro, la
    ricerca legge anche i nomi dei tag; un filtro su un tag sparito si svuota al ricaricamento; un servizio dei tag che
    fallisce lascia la Home caricata. Scritto da agy (Hydrogen) dal brief
    `docs/superpowers/plans/2026-11-17-gio22-tag-filter.md`; test `HomeTagFilterTests`, `HomeTagFilterViewTests`,
    `CompositionTests.The_home_from_the_container_gets_the_tag_service` (rosso provato), PNG `home-tag-*`.
  - **GIO-23 — scale continue** (richiesta dell'autore) · `fixed` (2026-11-18, branch `gio23-scales`: spec `docs/superpowers/specs/2026-11-17-gio23-scales-design.md`, piano `docs/superpowers/plans/2026-11-17-gio23-scales.md`; schema 2.20, scaglioni con nome libero e tag ricavato, valore vero in `value_decimal`, lettura "Male · 37" / "37, fra Male e Così così", editor B; PNG `scale-editor-*`, `state-umore-37-*`, `state-nrs-0-*`, `home-state-umore-*`) · era `triaged`, spec a parte dopo i merge (deciso il 2026-11-16, in
    ROADMAP "Prossimo") · oggi `ScaleTemplate` ha
    `MinValue`/`MaxValue` interi e il valore salvato è sempre l'intero (§5 di CLAUDE.md). Chiesto: una scala su cui ci si
    colloca fra due scaglioni (1,37 fra "Sto malissimo" e "Sto male"), o 0–100.
  - **GIO-24 — in chiaro i numeri del calendario si leggono poco sulle celle piene** · `fixed` (2026-11-16) · il numero
    era sempre `Brush.Text`: sul cremisi pieno in chiaro 3,5:1, su un colore molto scuro fino a 2,1:1 (misurati dal
    test; il "2,5:1" scritto qui in un primo momento veniva da un ritaglio che prendeva solo il bordo sfumato della
    cifra). Ora `HeatLevelTextBrushConverter` sceglie, fra il testo del tema chiaro e quello dello scuro, quello che
    contrasta di più con la cella; cella vuota, fuori mese e ricaduta tengono il colore dello stile. Sui toni medi
    nessun colore arriva a 4,5:1: il peggiore misurato è 3,7. Test `HeatLevelTextTests`, rossi prima. Non toccata la
    heatmap a colonne (`HeatGrid`), che non scrive numeri.
  - **GIO-25 — minori dai fogli** · `fixed` (2026-11-17): nel creatore stretto "Testo libero" finiva sotto il "+"
    della tessera (`builder-narrow-*`): i titoli delle tessere vanno a capo, e il test del creatore stretto misura che il
    testo stia nella sua colonna; la × della ricaduta in Larga era quasi un puntino (`home-ricaduta-comfortable-light`):
    ora `Brush.TextMuted`, un gradino sopra il tenue, come la × di Segni; in `habit-abstinence-*` "Segna una ricaduta…"
    sembrava rosso solo perché la fixture era cremisi: l'astinenza della fixture ora è ambra.

## Telefono, onda 5 — prova sul Galaxy del 2026-12-10/11 (`TEL5-*`)

Trovati dall'autore usando l'app sul Galaxy S21 (build `telefono-onda5`, app reinstallata coi dati vuoti). Caso reale
usato per tutti: l'abitudine **Alan Wake 2** (contatore con due campi, Quantità "sessione" e Tempo in ore, più il
cronometro).

- **TEL5-1 — il modello "sessioni con durata" confonde** · `fixed` (2026-12-11, piano `2026-12-11-sessioni-con-durata`, `4ddf869a`…`9c8474ec`: contatore a sessioni = contatore senza campi col cronometro, +1 e ▶/■ separati, durata sulla registrazione, correzione dal foglio; frequenza «Libera» senza serie né obiettivo; da provare sul Galaxy) · L'autore vuole contare le sessioni di gioco
  del giorno e quanto dura ognuna. Si aspetta: +1 secco; ▶/■ che registra da solo +1 sessione **e** la durata; poter
  aggiungere o correggere entrambi i valori, anche di una sessione già registrata. Oggi il creatore lascia comporre un
  contatore con "sessione" + "Tempo": il cronometro riempie solo il Tempo (la "sessione" resta vuota nei giri
  cronometrati), la manuale ha "sessione 1" e "3 h", e non si capisce cosa è stato registrato. Il caso "Sessione"
  (`timer_mode='session'`, una registrazione = una sessione) esiste già ma il creatore non ci porta. È la questione
  parcheggiata del "contatore ripetibile" (memoria `recordum-counter-repeatability-rethink`): da decidere con mockup.
- **TEL5-2 — la barra in basso è troppo alta** · `fixed` (2026-12-11, `4ddf869a`: schede a 40 px, barra dei comandi più bassa; da provare sul Galaxy) · toglie molto spazio a 360 × 780.
- **TEL5-3 — la pagina dell'abitudine è troppo carica** · `fixed` (2026-12-11, `4ddf869a`: mockup P1, testa a tre cifre su una riga, scheda «Oggi» per i contatori a sessioni; da provare sul Galaxy) · "overwhelming", anche per testa e barra alte.
- **TEL5-4 — la tastiera schiaccia o copre ovunque** · `fixed` (2026-12-24, da provare sul Galaxy) · aperta per un valore comprime la pagina; nel
  diario copre il testo (il diario a tutto schermo con la barra sopra la tastiera è il Task 7). Va trattata come difetto comune. In tre passi:
  con la tastiera aperta la barra delle schede si toglie (Task 7), il margine si conta una volta sola (TEL5-14), e ora **la riga in cui si scrive
  resta in vista**: la pagina si accorciava senza scorrere, e un campo in basso finiva più di 100 punti sotto il bordo. Vale per pagine, fogli,
  blocco e promemoria (`InSight.ShowWhereWriting`); di un testo lungo conta la riga del cursore, non l'inizio del campo. Prove:
  `PhoneKeyboardTests`, rosse prima della correzione.
- **TEL5-5 — aggiunta manuale impaginata male, × difficile da prendere** · `fixed` per le sessioni (2026-12-11, `PhoneSessionSheet`: Annulla/Salva testuali e larghi); gli altri fogli rivisti nel Task 11 (2026-12-13, `75564456`): scala del foglio del valore impilata (usciva a 424 px), Salva del diario a 40 px; da provare sul Galaxy.
- **TEL5-6 — "1 di fila" in cima alla pagina si legge come "una registrazione"** · `fixed` (2026-12-13: le didascalie della serie dicono l'unità — «giorni di fila», «record, giorni», «giorni a obiettivo» / «days in a row», «best, days», «days on goal»; glossario aggiornato; guardia `Streak_figure_captions_name_their_unit`, rosso provato; da guardare sul Galaxy) · è la serie in giorni;
  con più registrazioni nello stesso giorno resta 1, e l'autore non capiva cosa avesse segnato.
- Non era un difetto: il "2" diventato "1" sulla Home dopo la reinstallazione era il cambio di giorno (le registrazioni
  col cronometro alle 23:5x del 10, la manuale dopo mezzanotte).

**Prova del 2026-12-14 (PC Windows, build `547a5dba`).** L'autore ha creato «Alan Wake II» per provare TEL5-1 e non ha
trovato +1 e ▶/■: l'abitudine era stata salvata come «Volte» (vedi TEL5-8). Claude ha provato sul Galaxy un contatore
nuovo «ProvaSessioni» creato con «Sessioni con durata»: ▶ accende il cronometro rosso sulla riga e la striscia del timer,
■ registra la sessione con Annulla, +1 registra subito, riassunto «2 · 9s», pagina P1 con la lista e foglio «Correggi
sessione» (+30 min salvato, cifre aggiornate). Il resto del modello TEL5-1 regge; restano i punti qui sotto.

- **TEL5-9 — fascia nera fra il creatore e la tastiera** · `verified-fixed` (2026-12-15, `be3d1719`, con TEL5-14: provato da Claude sul Galaxy, la barra Annulla/Crea poggia sulla tastiera e il campo Nome è intero) · nel creatore, col nome in modifica, fra il
  contenuto e la tastiera resta una fascia nera vuota di ~220 px (su 1080 × 2400). Probabilmente lo stesso difetto
  comune di TEL5-4.
- **TEL5-13 — il secondo pulsante (▶/■) sposta tutta la Home** · `verified-fixed` (2026-12-14, piano `2026-12-14-tel5-8-13`; provato da Claude sul Galaxy il 2026-12-15); decisione dell'autore: **B′** dei mockup `docs/design/2026-12-14-tel5-13-home-sessioni/` — un solo pulsante ▶/■ per riga, il +1 secco si tocca sulla cella di oggi della striscia, che mostra il numero con un «+» piccolo (solo «+» a zero); area del tocco ~32 × 42 px oltre la cella disegnata; Annulla per 5 s come ora; la colonna dei comandi torna larga un pulsante su tutte le righe) · appena esiste un contatore a sessioni, la
  colonna dei comandi si allarga su **tutte** le righe (`HasSessionRows`): strisce e «+» delle altre abitudini scivolano a
  sinistra e a destra resta un vuoto dove loro non hanno ▶. L'autore: "fotte un po' l'UI della Home". Da ridisegnare
  con mockup (es. riservare lo spazio solo sulla riga a sessioni, o ▶/■ al posto della striscia).

**Prova di Claude sul Galaxy del 2026-12-15** (adb, autorizzata; APK di `041df281`, tema scuro, 1080 × 2400). TEL5-8…13
reggono (sopra). Il giro largo ha trovato quanto segue; le misure sono in pixel del telefono (2400 di altezza, la
finestra è edge-to-edge: `frame=[0,0][1080,2400]`). Regge anche il recupero del cronometro: avviato, app chiusa con
`am force-stop`, riaperta dopo 9 minuti → «● 9:01» e striscia corretti; pausa e ■ dalla riga funzionano.

- **TEL5-15 — striscia morta sopra la barra «+1 / Inizia» della pagina** · `verified-fixed` per i tocchi (2026-12-15, `be3d1719`: era il bordo contato due volte; in Note «Elimina» ora mostra la conferma e la nota vuota è stata cancellata). Resta in Configura la riga di stato del salvataggio (`EditorPane`, Grid.Row 1) vuota e alta ~95 px sopra la barra: spazio da recuperare sul telefono · una fascia di ~100 px
  (y ≈ 1550–1650) sopra la barra dei comandi non passa né tocchi né scorrimenti: in Configura uno scorrimento che parte
  lì non muove niente (si vede una banda vuota), in Note i pulsanti Salva / Versioni / Elimina, che cadono a y 1556, non
  rispondono (Elimina non mostra la conferma sul posto, Versioni non apre niente).
- **TEL5-16 — le note della pagina sul telefono non si usano** · `verified-fixed` (2026-12-15, provato dall'autore sul Galaxy: `47374387` nota vuota scartata, orari locali, «Scrivine una con +»; `3323ade3` nota a tutto schermo `PhoneNotePage` (mockup A) con elenco `PhoneNotesSectionView`, salvataggio atteso alla chiusura e in pausa, fotocamera + galleria nella nota, visore a piena risoluzione — prima decodificava a 160 px anche sul computer) · (1) un tocco su «+ Nuova nota» crea e
  salva subito una nota vuota «(senza titolo)» (dopo l'uscita dalla pagina resta: sul Galaxy ce n'è una su ProvaSessioni
  che non si riesce a eliminare, vedi TEL5-15); (2) l'ora della nota è in UTC: «15 Dic 2026 11:45» alle 12:45 locali;
  (3) l'editor è alto ~150 px fra la riga e «Allegati», l'etichetta «Allegati» si sovrappone a «Salva» appena aperta, e
  con la tastiera aperta l'editor ha altezza zero (testa + barra «+1 / Inizia» prendono tutto): una nota non si scrive;
  (4) «Click + per scriverne una.» (parola del computer) resta visibile anche con una nota in elenco; (5) uno scorrimento
  sull'area dell'editor apre la tastiera.
- **TEL5-17 — la durata non si scrive** · `fixed` (2026-12-15, scelta dell'autore: numero nudo = minuti; `SessionDurationText`: «45» = 45 min, «90» = 1 h 30, ore e minuti con «.», «,», spazio o «:» e due cifre di minuti — «1.5» si rifiuta perché ambiguo —; il campo mostra «30 min» / «1 h 05 min» / «14 s» e li rilegge, segnaposto «minuti, o 1.30»; `DurationFormat.TryParse` resta mm:ss per la cella tempo; da provare sul Galaxy, anche che la tastiera numerica abbia «.» o «,») · fogli «Aggiungi sessione» / «Correggi sessione»: la tastiera
  numerica non ha «:» (né «h»), quindi «1:30» non si scrive; «45» diventa 45 **secondi** (0:45). Atteso: un numero nudo
  in minuti, e una tastiera che permetta ore e minuti.
- **TEL5-18 — sessione aggiunta senza ora: parte adesso e finisce nel futuro** · `fixed` (2026-12-15: dal foglio, con la durata, la sessione è un intervallo come quella del cronometro — senza ora, oggi, finisce adesso (12:13–12:43); con l'ora parte lì e finisce dopo la durata, rifiutata se esce dal giorno; senza durata, o giorno passato senza ora, resta un istante —; segnaposto «inizio, es. 9:30»; resta: un +1 a cui si aggiunge la durata dopo mostra ancora un solo orario; da provare sul Galaxy) · «+30 min» con «Ora» vuota
  alle 12:43 → riga «12:43 · 30:00» (12:43–13:13). Una durata aggiunta dopo il fatto dovrebbe finire adesso
  (12:13–12:43). In lista le sessioni nate da +1 o dal foglio mostrano solo l'inizio («12:35»), quelle del cronometro
  l'intervallo («12:36–12:36»). Il segnaposto «HH:mm» è tecnico.
- **TEL5-19 — la durata ha cinque formati** · `fixed` (2026-12-29, scelta «Come le scriverei» approvata dall'autore su `tel5-24-19-grigio-e-durate.png`: formato uniforme a parole con spazi anche nell'elenco delle sessioni (`SessionListViewModel`: «40 min», «2 h 15 min»), nel riepilogo sessioni della riga Home (`HomeRowViewModel`: «3 · 4 h 10», «2 · 40 min», «1 · 14 s») e nei totali dei contatori di durata senza unità (`CounterTotalDisplay`: «12 min»); restano numerici `0:03:07` / `● 42:17` solo i cronometri vivi in corsa o in pausa; prove rosse prima della correzione; da provare sul Galaxy) · **al 2026-12-24** campo, testa e Cronologia erano già in parole (TEL5-17, TEL5-20);
  restavano l'elenco delle sessioni («0:14»), la riga Home («2 · 14s», «4h10») e il totale di un contatore di tempo senza unità («12:00») · com'era: testa «30 min» / «14 s», lista «30:00» / «0:14» (30:00 si legge
  come un orario), riga Home «2 · 14s» (senza spazio), campo «30:00», striscia «09:10».
- **TEL5-20 — Cronologia del contatore a sessioni senza durate** · `in-progress` (2026-12-17: **fixed** la durata in parole «· 30 min» e l'intervallo «12:13–12:43» sulle righe della Cronologia e del giorno scelto (`CompletionRowViewModel.DurationLabel`/`TimeLabel`, fa89e516); **fixed** il selettore del periodo su una riga a 360 px (margine dei segmenti 7 invece di 11, misurato: nessuna etichetta tagliata); «Dal… al…» **non riprodotto** a 360 px in headless — bottone, «Oggi» e riquadro delle date entrano — probabile carattere di sistema più grande sul Galaxy, da guardare lì; **resta** la testa della pagina che non si ritira (da decidere: come si ritira) ·  il giorno elenca solo gli orari (12:36,
  12:35) e la lista «Cronologia» «Lun 14 Dic 02:24» due volte, senza durata; la testa della pagina non si ritira, quindi
  il contenuto ha circa un terzo dello schermo; il selettore del periodo va a capo («Tutto» da solo sulla seconda riga) e
  «Dal… al…» è troncato.
- **TEL5-21 — il creatore si chiude col tasto Indietro senza chiedere** · `fixed` (2026-12-15: `HabitBuilderViewModel.MarkPristine`/`HasUnsavedEdits` — fotografia del payload del modello più la descrizione, presa all'apertura, anche da modello —; l'Indietro di sistema sul creatore chiede «Scartare la nuova abitudine?» solo se è cambiato qualcosa, altrimenti chiude come prima; il pulsante Annulla resta senza conferma; test rosso provato col vecchio `HandleBack`; da provare sul Galaxy) · col nome già scritto, il secondo
  Indietro di sistema (il primo chiude la tastiera) esce e butta via quanto scritto.
- **TEL5-22 — accessibilità (TalkBack)** · `fixed` (2026-12-22, `007b0a32`: scorciatoie solo dove c'è una tastiera, "Scheda 1 di 4", barre di scorrimento fuori dall'albero accessibile, "Manuale"; da provare sul Galaxy) · prima (2026-12-17: **fixed** i nomi di tipo — guardia `AccessibilityProbe` che chiede a ogni peer di automazione il nome che legge TalkBack, su Home, creatore, nota e ogni sezione della pagina per gli otto tipi: ▶/■ «Avvia/Ferma sessione», log rapido, righe delle sessioni e delle note, celle della mappa, «Aggiungi sessione», «Nuova nota», «Registra», «Fatto», pulsante del diario, tessere del creatore; **resta**: le scorciatoie del computer nelle descrizioni, «Tab 1 of 4», «Line up/Page down» delle barre e «Manual» nel menu dell'ordine) · i pulsanti a sola icona espongono come testo
  «Avalonia.Controls.Shapes.Path» (▶/■ della riga non ha nome), le schede del creatore «Avalonia.Controls.StackPanel», le
  celle della mappa «Avalonia.Controls.Panel», le righe delle note
  «Recordum.Presentation.ViewModels.HabitScreen.Notes.NoteRowViewModel»; le descrizioni portano le scorciatoie del computer
  («Log rapido (Spazio)», «(Ctrl+N)», «Giorno prima (←)»); in inglese «Tab 1 of 4: Oggi», «Line up/Page down» delle barre
  di scorrimento e «Manual» (testo del menu dell'ordine accanto a «Manuale»).
- **TEL5-23 — tema chiaro** · `reported` · la barra di navigazione di Android resta grigio scuro sotto l'app chiara; le
  fasce di TEL5-14 sono bianco puro, staccate dal fondo; il «+» e la cella di oggi color ciano (Alan Wake) su fondo chiaro
  hanno pochissimo contrasto.
- **TEL5-24 — col colore grigio i pulsanti principali sembrano spenti** · `fixed` (2026-12-29, scelta A approvata dall'autore su `tel5-24-19-grigio-e-durate.png`: quando il colore dell'abitudine è acromatico/grigio — `HabitColors.IsGray`, croma RGB `< 36` — `PhoneHabitView.ApplyAccent` usa l'inchiostro del tema `Brush.Ink`/`Brush.OnInk` per i pulsanti principali pieni di pagina e fogli, riallineando anche un foglio aperto al cambio tema e lasciando il grigio dell'abitudine su barra in testa, tinta della riga e mappe; i 13 colori cromatici della tavolozza restano invariati; prove rosse prima della correzione; da provare sul Galaxy) · ProvaSessioni e Diario Prova sono
  grigi: «Inizia» della pagina e «Salva» del foglio del diario hanno lo stesso aspetto vuoti e pronti, e sembrano
  disattivati anche quando funzionano.
- **TEL5-25 — minori** · `reported` (2026-12-22, `007b0a32`: **(g) fixed** — "Inizio della giornata" col suo avviso leggibile; restano c e f, da decidere; 2026-12-15: **(b) fixed** — il foglietto del +1 retroattivo dice «ProvaSessioni · 2 il 13 dic», `QuickActionResult.Day`; **(e) fixed** — la cifra rossa segue `IsSessionClock`, in pausa non è rossa; **(a) fixed** — a testa «a capo» (telefono, finestre strette) il blocco del titolo prende tutta la larghezza, così le frecce restano ancorate a destra anche quando l'etichetta si allunga; **(d) fixed** — sul telefono (classe `touch` sulla scheda) la selezione non disegna bordo né tinta, resta per `SelectedRowClicked`; (f) da decidere: il «registrazione» viene dalla Cronologia generica di tutti i tipi e il pulsante distruttivo chiede un parametro nuovo in `IConfirmationDialog` più una scelta visiva; da provare sul Galaxy) · (a) Home: dopo «Giorno prima» le frecce si spostano (x 799 → 908) perché
  l'etichetta della data si allunga («… · ieri»): il secondo tocco va a vuoto; (b) +1 retroattivo su un contatore: il
  foglietto dice «ProvaSessioni · fatto» invece del conteggio («· 2 oggi» come oggi); (c) il menu «…» si chiama
  «Archivio, cestino e tag» ma offre solo Attive / Archiviate / Cestino, e si apre sotto il menu dell'ordine; (d) tornati
  dalla pagina, la riga resta evidenziata (bordo di selezione, senza significato sul telefono); (e) cronometro in pausa:
  la riga mostra lo stesso «● 9:10» rosso di quando corre; (f) conferma «Elimina registrazione»: «Elimina» è il pulsante
  chiaro principale (non distruttivo) e dice «registrazione» dove la pagina dice «sessione»; (g) Configura › Orario di
  reset: etichetta «(HH:mm, vuoto = ereditato)» e un'icona d'avviso gialla senza spiegazione finché non si apre.
- **TEL5-26 — i dati del telefono non hanno backup** · `fixed` (2026-12-24, `e1eaa6a8`, piano
  `2026-12-23-backup-automatico-telefono.md`: due file scelti una volta e riscritti a turno, riletti e confrontati prima di dirli buoni;
  parte da solo all'apertura dopo 24 ore; in Impostazioni la riga dei backup dice se l'ultimo non è riuscito; il 2026-12-24 sul Galaxy
  «Prova adesso» riesce, 330 KB in 1 s circa, anche dopo aver riavviato il telefono, e i due file si aprono sul PC con le stesse abitudini,
  note e foto; senza rete riesce lo stesso, e il file parte per Drive insieme al backup dopo; con un file nel cestino di Drive l'avviso
  lo dice e il file buono resta com'era; manca il backup che parte da solo, Task 7 del piano) · Impostazioni › Backup sul Galaxy: «Nessun backup ancora», e sul telefono non c'era backup automatico. Rischio
  concreto per il dogfooding.
- **TEL5-27 — orari in UTC sul telefono** · `verified-fixed` (sul Galaxy il 2026-12-24: alle 20:10 il nome proposto è `recordum-20261224-2010`, e la
  cronologia dice 20:10; 2026-12-15: nome proposto del backup e cronologia in ora locale da `IClock.LocalTimeZone`, test rossi provati con fuso UTC+1; la nota era già a posto con TEL5-16; l'estensione doppia era già corretta in `PhoneBackupSaveFileDialog`, il file del 30-11 è precedente; restano in UTC, voluto, i nomi interni `auto-`/`pre-restore-`/`pre-sync-join-` e la Diagnostica che dice «UTC») · alle 14:00 locali (UTC+1) il backup creato dal telefono si chiama
  `recordum-20261215-1300.recbak` e la cronologia dice «2026-12-15 13:00»; la nota creata alle 12:45 dice 11:45
  (TEL5-16). Mai `UtcNow` per ciò che si mostra o si propone come nome: ora locale da `IClock`. Visto anche: in Drive un
  vecchio `recordum-20261130-1533.recbak.recbak` (estensione doppia, da controllare se il nome proposto la riaggiunge).
- **TEL5-28 — la passphrase in chiaro all'accessibilità** · `verified-fixed` (2026-12-15, `41edb468`, provato da Claude sul Galaxy: in Ripristina backup `uiautomator dump` mostra «●●●●●●●●●●●●», il testo non compare; causa in Avalonia 12.1.2, `TextBoxAutomationPeer.Value => Owner.Text` e su Android `nodeInfo.Text = provider.Value`; `SecretTextBox` espone solo la copertura, 16 campi convertiti, guardia sui `.axaml`) · sicurezza · nei campi passphrase (Ripristina
  backup, e da controllare in Crea backup, sblocco e promemoria) il testo è coperto a schermo ma l'albero di
  accessibilità (`uiautomator dump`, quindi qualunque servizio di accessibilità installato) lo legge in chiaro: visto
  il 2026-12-15 sul Galaxy. Un campo con `PasswordChar`/`RevealPassword` falso non deve esporre `Text` all'automazione.
  Anche: l'anteprima del ripristino mostra solo «Schema: 2.21» (niente data, abitudini, dimensione).
- **TEL5-29 — «Elimina» della cronologia backup: senza conferma, e il file resta** · `fixed` (2026-12-22, `e10290c1`: chiede conferma e dice che cosa sparisce — sul computer il file, sul telefono solo la riga —; **da decidere** se sul telefono debba togliere anche il file; da provare sul Galaxy) · sul Galaxy (2026-12-15)
  «Elimina» su una riga della cronologia la toglie subito, senza chiedere; il file `.recbak` su Drive resta (visto nel
  selettore). Da decidere che cosa fa (solo la riga o anche il file) e dirlo nella conferma.
- **TEL5-30 — campi di testo bassi per il pollice** · `fixed` (2026-12-24, `e1eaa6a8`: 44 px come i pulsanti, prove rosse prima; da
  provare sul Galaxy) · trovato facendo TEL5-26: «Inizio della giornata» in Generali e i campi della passphrase in Backup ora e in
  Ripristina erano alti 32 px.
- **TEL5-31 — uscire da Dati e backup durante «Prova adesso» chiudeva l'app** · `verified-fixed` (2026-12-24, `3c344a48`: la cronologia
  apre un contesto per chiamata invece di tenere quello della pagina; guardia `ScopedContextGuardTests`; lo stesso giorno sul Galaxy, usciti
  dopo 0,3 s: stesso processo, backup riuscito e riga in cronologia) · trovato dalla review di TEL5-26: il
  backup riusciva ma risultava fallito, senza riga in cronologia. Lo stesso sul computer, chiudendo le Impostazioni (visto rosso con la
  finestra vera, `e5563b84`). Con `d75db257` corretti
  due minori: l'errore dei file vecchi che restava scritto dopo averne scelti altri, e il permesso tolto a un file ancora in uso.
- **TEL5-32 — Dati e backup aperta non si accorge del backup che parte da solo** · `fixed` (2026-12-24, letto nel codice) · se l'app
  riparte su quella pagina, la cronologia e l'avviso restavano quelli di prima finché non si usciva e si rientrava. Ora la pagina aperta segue i
  giri di `BackupSchedulerHost` (evento `Ran`), sul computer e sul telefono, e rilegge solo quello che scrive il giro: ciò che l'utente sta
  scegliendo non si tocca, e il portachiavi non si interroga. Se si rilegge mentre è aperta la domanda «Elimina?», la riga va via lo stesso.
- **TEL5-34 — usciti mentre l'app chiede l'impronta, al ritorno non la richiedeva** · `verified-fixed` (2026-12-24, `4d85278f`, prove
  rosse prima; sul Galaxy, uscendo due volte mentre la chiedeva: tre rientri, tre richieste) · col blocco «Subito», aprire il secondo selettore di file annulla il riquadro dell'impronta; al ritorno restava
  la schermata del blocco col solo campo della passphrase, e l'autore ci ha scritto quella dei backup credendo di essere tornato lì. Ora
  l'impronta si richiede da sola a ogni rientro; dove è il riquadro stesso a mettere in pausa l'app (PIN), una volta sola.
- **TEL5-36 — appunti per la valutazione di UI e UX** · `reported` (visti da Claude sul Galaxy il 2026-12-24, durante le prove del backup;
  si decidono coi mockup) · (a) i campi della passphrase non hanno modo di mostrare ciò che si è scritto: dodici caratteri alla cieca, e lo
  sbaglio si scopre solo quando non apre più; (b) la schermata del blocco dice solo «Passphrase», senza dire che è quella dell'app: in mezzo
  a un'operazione si confonde con quella dei backup; (c) un selettore di file aperto da Recordum conta come un'uscita, e col blocco «Subito»
  scegliere i due file chiede l'impronta due volte; (d) all'apertura un'impronta interrotta si richiede con un pulsante, non da sola come
  ora nel blocco; (e) alcuni comandi di serie hanno il nome in inglese per TalkBack («Go back», «Line up», «Page down», «Position»); (f)
  nelle pagine interne il titolo è grigio e attaccato alla freccia; (g) senza rete «Prova adesso» risponde «Fatto» come sempre: il file
  però è ancora solo sul telefono, e a dirlo è una riga più in alto, sempre uguale («se eri senza rete, aprila una volta»); (h) con una
  passphrase sbagliata si legge ancora «Passphrase errata o file di backup danneggiato», anche se per un file della versione 2 Recordum sa
  distinguere i due casi; (i) in Cronologia una voce del diario non si apre e non dice che ha una foto: la foto si vede solo in «Diario»,
  scegliendo quel giorno.
- **TEL5-38 — sul telefono la copia di sicurezza di un ripristino non si raggiunge** · `fixed` (2026-12-29, scelta A approvata dall'autore su `tel5-38-torna-indietro.png`: `PreRestoreSnapshots` numera eventuali copie nello stesso secondo e pota quelle oltre i 30 giorni all'avvio in `BackupSchedulerHost` e all'apertura di Dati e backup; su telefono e computer compare «Torna a prima del ripristino» sotto «Ripristina» quando esiste almeno una copia valida entro 30 giorni, aprendo una vista di ripristino già puntata a quella copia — senza scelta del file, con `ctl:ChoiceBox` se le copie valide sono due o più — che chiede solo la passphrase; prova completa a quattro riavvii in `PhoneBackupPagesTests`; da provare sul Galaxy) · **dati** · prima di ripristinare Recordum salva i dati di adesso in `pre-restore-*.recbak`, e la pagina lo promette. Sul telefono
  però quel file stava nella cartella privata dell'app: nessuna schermata lo mostrava né lo apriva, e la sua riga di cronologia era scritta nel
  database che veniva sostituito. Chi ripristinava il backup sbagliato non poteva tornare indietro, e quelle copie non si toglievano mai.
- **TEL5-39 — il blocco si alzava da solo se il telefono si addormentava controllando la passphrase** · `fixed` (2026-12-24, trovato dalla
  seconda revisione di DSK-157, prova rossa prima della correzione) · scritta la passphrase giusta e spento subito lo schermo, Android può fermare il
  controllo a metà e finirlo ore dopo, al rientro: l'app si apriva a chi aveva in mano il telefono in quel momento. Ora il tempo passato fuori conta
  come in ogni altro rientro, e si richiede l'impronta.

## Desktop verso la v1.0 (`DSK-*`, 2026-12-22/23, branch `desktop-v1`)

Trovati usando l'app da utente nuovo, guardando i PNG e nella review; tutti `fixed`, e tutti **da rivedere a schermo su Windows
e Linux** (`docs/CHECKLIST.md`, sezione 6). Fra parentesi il commit, dove stanno anche i test. I minori rimandati (M1…M41) e le
scelte (S1…S223) stanno in `docs/superpowers/plans/2026-12-22-desktop-v1-decisioni.md`.

**Backup, ripristino, export e Impostazioni**


**Giorni di fila, percentuali e obiettivi**


**Configura e creatore**


**Schermata dell'abitudine e del gruppo**


**Grafici e Statistiche**


**Home, tastiera e diario**


**Le due ultime review e l'app riaperta** (tutte in `2c531891`)


**Backup a blocchi e primo avvio su Windows** (2026-12-24, branch `telefono-backup`; `fixed`, il telefono e lo schermo da rivedere)

- **DSK-156** · `reported` · L'app per computer non ha un'icona: finestra, barra delle applicazioni e collegamenti hanno quella generica del
  sistema. Il telefono ce l'ha. Serve prima dei pacchetti.
- **DSK-157** · `verified-fixed` (2026-12-24, `e7adf93f` e `e22c86d6`; provato sul Galaxy con l'autore) · **Chiudere l'app mentre prepara il database la bloccava per
  sempre.** EF scrive un lucchetto (`__EFMigrationsLock`) a ogni `MigrateAsync`, anche se non c'è niente da migrare, e lo aspetta
  senza scadenza: ucciso il processo in cinque momenti diversi, l'avvio dopo è rimasto in attesa 5 volte su 5. I dati restano integri: tolto il
  lucchetto si aprono. Ora si migra solo se manca qualcosa, su una copia che prende il posto del database quando è completa; quella di prima resta
  fra i backup. Con l'app vera su Windows, uccisa quattro volte a metà, si è sempre riaperta coi suoi dati. Piano:
  `docs/superpowers/plans/2026-12-24-aggiornamento-sicuro.md`. Sul Galaxy, col database vero ancora allo schema 2.21: fermata 42 ms dopo l'inizio
  dell'aggiornamento e riaperta, ha ricominciato, ha finito in 0,6 s e la Home aveva le cinque abitudini di prima.
- **DSK-158** · `fixed` (2026-12-24, letto nel codice, prove rosse prima della correzione) · **dati** · Su Windows, se l'app moriva fra i due
  spostamenti con cui un ripristino scambiava i file, l'avvio dopo non trovava il database e ne creava uno vuoto: `ReconcileOrphans` recuperava
  `recordum.db.old` solo col salt, che con la chiave di Windows non esiste, e il ripristino successivo lo cancellava. Ora non c'è più un momento
  senza database: i file delle foto prima, il database per ultimo e con una rinomina sola, come nell'aggiornamento. Un `recordum.db.old` lasciato
  da una versione di prima si recupera con qualunque chiave. (2026-12-29, revisione indipendente `.superpowers/agy/2026-12-25-review/rapporto-opus.md`:
  prima dello scambio `RestoreService` rifiuta con `busy` se restano `-wal` o `-journal` non vuoti fuori dal cancello, distrugge `attachments.old` con
  `SecureWipe.DeleteDirectory`, e `BackupSchedulerHost.FindLeftovers` rimette `attachments.old` al suo posto o la distrugge se il processo è morto a
  metà di `CommitSwap`; prove rosse prima della correzione.)
- **DSK-159** · `fixed` (2026-12-24, letto nel codice, prove rosse prima della correzione; 2026-12-29, revisione indipendente: `schema_version` viene
  controllato anche quando le migrazioni presenti sono già un sottoinsieme di quelle note o la tabella di storia manca) · **dati** · Una versione vecchia dell'app apriva senza
  dire niente i dati di una più nuova, e ci scriveva senza conoscere ciò che era cambiato. Ora si ferma prima di toccarli e dice di aggiornare
  l'app, come già faceva il ripristino di un backup. Decide lo schema dichiarato dai dati. Riguarda solo il computer, tenendo due versioni sulla
  stessa cartella: Android non lascia installare una versione più vecchia.
- **DSK-160** · `fixed` (2026-12-24, trovato dalla seconda revisione di DSK-157, prova rossa prima della correzione; 2026-12-29, revisione indipendente:
  `IsNeededAsync` gestisce anche l'assenza di `app_settings` senza lanciare `SqliteException` grezza all'avvio) · **dati** · Un database pieno
  ma senza la storia delle migrazioni di EF veniva preso per nuovo: al suo posto ne nasceva uno vuoto, senza una copia. Non si conosce una strada
  per arrivarci, ma si sarebbe perso tutto; prima dell'aggiornamento sicuro l'avvio falliva e basta. Ora conta come un database da aggiornare:
  l'aggiornamento non riesce, l'app lo dice e il file resta com'è.
