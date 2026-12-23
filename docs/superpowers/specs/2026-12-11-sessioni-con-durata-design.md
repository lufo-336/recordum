# Sessioni con durata e frequenza «Libera» — design (TEL5-1)

> Stato: bozza da approvare (2026-12-11), letta da agy come costruttore. Nasce da TEL5-1 (`docs/phase-4-issues.md`, sezione "Telefono, onda 5") e
> chiude la questione parcheggiata del "contatore ripetibile" (memoria `recordum-counter-repeatability-rethink`, punto 2).
> Branch: `telefono-onda5`; entra prima dei Task 8 e 11 del piano `2026-12-04-telefono-onda-5.md`.

## 1. Intento

L'autore tiene i giochi (caso reale: **Alan Wake 2**) come abitudini **di solo storico**: vuole sapere *quante volte* e
*quanto* gioca, per farne un diario personale. Non c'è un fine: niente obiettivo, niente serie da non rompere.

Cosa si aspetta:

1. **+1 secco**: una sessione, senza durata.
2. **▶/■**: il cronometro, fermato, registra da solo **+1 sessione con la sua durata**.
3. **Aggiunta a mano** di una sessione, con o senza durata.
4. **Correzione** di una sessione già registrata: la durata (e l'ora), oppure eliminarla.
5. Poter creare un'abitudine **senza frequenza**.

Oggi non funziona perché il creatore fa comporre un contatore con un campo "sessione" più un campo "Tempo": il
cronometro riempie solo la durata della registrazione, la manuale scrive "sessione 1" e "3 h" nei campi, e non si capisce
cosa sia stato registrato. In più la frequenza è obbligatoria.

## 2. Obiettivi, non-obiettivi, anti-obiettivi

**Obiettivi**
- Un contatore «a sessioni» in cui **una registrazione = una sessione**, con una durata opzionale sulla registrazione.
- Una sola fonte per la durata della sessione, uguale per cronometro e mano.
- Una frequenza **«Libera (solo storico)»** valida per ogni tipo di abitudine.
- Tutto componibile nel creatore e salvabile come template (principio 8, `BuilderTemplateParityTests`).
- Prima il telefono (360 × 780); il computer riceve la stessa logica da Presentation, la cura visiva desktop può seguire.

**Non-obiettivi**
- Nessun backfill: le abitudini esistenti composte con "sessione" + "Tempo" restano come sono e continuano a funzionare
  (i numeri della pagina già leggono `DurationSeconds` e, in mancanza, il primo campo tempo).
- Più cronometri per abitudine (`active_timer` UNIQUE per abitudine): resta fuori, è il punto 4 della memoria del
  contatore ripetibile.
- Sessioni come intervallo inizio→fine da correggere a orari (variante C scartata).

**Anti-obiettivi** (fallirebbe anche funzionando)
- Un'abitudine «Libera» che mostra comunque "da fare", scolorisce, o segnala un giorno saltato.
- Una riga che mostra "1 di fila" o una serie per un'abitudine senza fine (vedi TEL5-6).
- Durata scritta in due posti diversi a seconda di come si registra (è la confusione di oggi).
- Un'opzione in più sulla singola abitudine dove basta comporre (principio 4).

## 3. Approcci considerati

Mostrati all'autore in mockup a 360 px (`.superpowers/sessioni-varianti.png`, non versionato).

- **A · Una registrazione = una sessione** — il conteggio sono le registrazioni del giorno; la durata sta sulla
  registrazione (`completion.duration_seconds`), vuota per un +1. Si corregge durata e ora. **Scelto dall'autore.**
  È quello che i dati fanno già: `ActiveTimerService.StopWithSnapshotAsync` crea una `Completion` con
  `DurationSeconds`, `StartedAt`, `EndedAt`.
- **B · Due cifre che si sommano** — ogni registrazione porta "sessioni" e "tempo"; il cronometro mette 1 e la durata.
  Permette "2 sessioni, 3 h" in una riga, ma una riga non è una sessione: riapre la confusione di oggi. Scartato.
- **C · La sessione è un intervallo** — si corregge con inizio e fine, durata calcolata, striscia della giornata. Preciso
  ma per "circa 2 ore" obbliga a inventare orari. Scartato.

Per la frequenza «Libera»: un valore nuovo di `ScheduleType` è l'unico modo onesto. Fingere una frequenza (es. "0 a
settimana") confonderebbe serie, obiettivi e Cronologia e mentirebbe nei dati.

## 4. Decisioni

### 4.1 Contatore «a sessioni» = composizione, non opzione nuova

Un contatore a sessioni è un **contatore senza campi con il cronometro integrato** (`HasIntegratedTimer = true`, modo
`Stopwatch`; `Countdown` e il timer a segmenti restano possibili). Non serve un flag nuovo in `HabitConfig`: è la
composizione che oggi esiste già ma che il creatore non propone e la Home non sa mostrare.

- **Creatore**: nel contatore la domanda «Come conti?» con tre scelte: *Volte* (+1), *Sessioni con durata* (+1 e ▶,
  nessun campo da comporre), *Valori* (i campi di oggi). *Sessioni con durata* accende il cronometro.
  Si possono aggiungere altri campi (es. "capitolo"): la durata resta quella della sessione, mai un campo "Tempo".
  Se un contatore ha campi, il +1 dalla Home oggi apre il foglio (`CounterQuickActionHandler`): per le sessioni con
  campi aggiuntivi resta così.
- **Nome del mattone esistente**: il mattone «Sessione» di oggi (`SessionBrickViewModel`, timer a segmenti lavoro/pausa,
  `TimerMode.Session`) si rinomina **«A intervalli»** nelle stringhe utente (`.resx`, inglese "Intervals" o equivalente).
  Il nome tecnico `TimerMode.Session` non cambia (niente migrazione per un nome).

### 4.2 Una sola durata

La durata di una sessione è **sempre** `completion.duration_seconds`, sia dal cronometro sia a mano. Per le abitudini
nuove a sessioni il creatore non crea un campo tempo. `started_at`/`ended_at` si valorizzano solo dal cronometro; una
correzione a mano della durata di una sessione cronometrata aggiorna `duration_seconds` (e `ended_at` di conseguenza,
lasciando `started_at`) — dettaglio al costruttore, purché la riga mostri un orario coerente.

### 4.3 Home (riga)

- La riga di un contatore a sessioni ha **due azioni**: **+1** (registra una sessione senza durata, con annulla come
  oggi) e **▶/■** (avvia; fermando registra la sessione con la durata). Oggi con `SessionTimerFromHome` la sola azione
  del contatore col cronometro è il ▶: va separato.
- Riassunto della riga: «3 sessioni · 4 h 10 min» (oggi), «● 0:42:17 in corso» col cronometro acceso.
- Da un giorno diverso da oggi: +1 registra retroattivo (`NoonOf(giorno)` come le altre); ▶ non tocca il timer di oggi
  (comportamento esistente: apre il foglio o la pagina).

### 4.4 Pagina dell'abitudine (telefono)

- Testa: «3 sessioni · 4 h 10» del giorno scelto.
- Elenco delle sessioni del giorno, numerate: orario (intervallo se cronometrata, ora se a mano o +1), durata o un chip
  «aggiungi durata» per un +1.
- Tocco su una sessione → foglio **Correggi sessione**: Durata, Ora, Elimina. «Aggiungi sessione» dallo stesso posto
  dell'aggiunta manuale (che il Task 11 / TEL5-5 ridisegna: i due lavori vanno insieme).

### 4.5 Frequenza «Libera (solo storico)»

- Nuovo valore di `ScheduleType` (nome tecnico al costruttore, es. `Free`). Vale per **ogni** tipo di abitudine.
- **Niente serie**: l'aggregatore delle serie (`SchedulingAwareStreakAggregator`) per un giorno «Libero» non conta e non
  rompe; la testa non mostra "N di fila" ma «ultima volta: …» e un conteggio del periodo (es. «3 sessioni questa
  settimana»).
- **Home**: la riga è sempre presente, mai "da fare", mai scolorita né segnalata per un giorno saltato.
- **Creatore**: «Libera» è una scelta della frequenza; se scelta, i mattoni Obiettivo e Serie si nascondono.
- **Obiettivi**: per un'abitudine Libera non si propongono. Per le abitudini a sessioni con frequenza, gli obiettivi
  sul numero di sessioni o sul tempo totale **non entrano ora** (l'autore non ne ha bisogno): restano un'estensione.
- **Calendario/heatmap**: il giorno è colorato se c'è almeno una sessione; per le sessioni l'intensità segue il tempo.

### 4.6 Vincoli tecnici

- `ScheduleType` è salvato come TEXT (`HasMaxLength(16)`) **senza CHECK** (verificato): nessuna migrazione.
- **Unisci**: nessuna tabella né colonna nuova; `SyncCatalog` invariato.
- Template: un template ufficiale «Gioco» (o simile) a sessioni con frequenza Libera è una fixture nuova in
  `BuilderTemplateParityTests` — opzionale, decide l'autore al piano.
- Stringhe in `Strings.resx` + `Strings.it.resx` + accessor via shell (§9).
- Nessun `DateTime.Now`; il giorno di una sessione da `DayBoundary`.

## 4.7 Scelte di Claude dopo la lettura del costruttore (da controllare)

La lettura di agy (2026-12-11) ha trovato sei punti aperti; nessuno richiedeva l'autore, sono decisi così:

1. **Sessioni con campi aggiuntivi**: la riga mostra comunque +1 e ▶/■; ■ salva subito la sessione (campi vuoti, come
   oggi `StopWithSnapshotAsync` con `values: null`), i campi si compilano dalla correzione. anche +1 registra subito coi
   campi vuoti (non esiste un "campo obbligatorio"). Nel creatore, con *Sessioni con durata* la natura "Tempo" non si offre fra i campi; *Valori* +
   timer a intervalli (Workout log) resta un caso distinto. Va allentata la regola di `HabitCompositionRules` che oggi
   esclude contatore nudo e campi solo dove serve, e `HasSessionTimer` (`HabitTreeQueryService`) non deve più chiedere
   zero metriche.
2. **Riga Home**: due azioni su entrambe le teste (anche il computer: stessa `HabitRow`). L'impaginazione a 360 px si
   decide in mockup col Task 11 (TEL5-2/3), compreso l'allineamento di `DayHeader`. «● in corso» ticchetta: `HomeTreeRow`
   porta l'inizio del timer.
3. **«Libera» nei conteggi**: esclusa dal denominatore «x di y» di Home e gruppi e dal filtro «Fatte»; la cifra chiave
   di una riga Libera è «ultima volta» (mai `×0`/serie). In testa e nel Dettaglio: «ultima volta: …» e il conteggio della
   **settimana di calendario**; i pannelli di serie (`StreakSummary`, `StreakTimeline`) si nascondono. L'aggregatore
   delle serie restituisce `Neutral` per un giorno Libero prima di ogni valutatore (Occurrences e Weekly ignorano
   `IsScheduled`).
4. **Configura**: Serie e Obiettivo si nascondono anche lì per una Libera. Un obiettivo già esistente su un'abitudine
   che passa a Libera **non si cancella né si chiude**: resta nei dati, nascosto, e torna se si rimette una frequenza
   (niente perdita di dati).
5. **Calendario e heatmap**: il numero nel cerchio del giorno è il **conteggio delle sessioni**; la tinta segue la somma
   di `duration_seconds`, con passo minimo 1 se ci sono solo +1 senza durata. Servono due dati distinti
   (presenza/conteggio e secondi), non un solo `DailyMagnitude`. Trend ed export restano come oggi in questa onda.
6. **«Ora» su una sessione cronometrata**: sposta l'intera sessione (inizio, fine e registrazione traslati, durata
   invariata). Il foglio **Correggi sessione** vale per le sessioni del modello nuovo (`duration_seconds`); le vecchie
   abitudini con campo Tempo tengono la correzione di oggi.

Già chiarito leggendo il codice: **nessun CHECK** su `schedule_type` → niente migrazione né bump di `schema_version`
per `Free` (né `SyncCatalog`), salvo un template ufficiale seedato. `ScheduleText` va esteso per la riga sotto il nome.
Annulla per +1 e ■ è già cablato.

## 5. Lasciato al costruttore

- Il nome tecnico del nuovo `ScheduleType`.
- Come il servizio delle registrazioni espone «modifica durata/ora» di una `Completion` esistente (metodo nuovo o
  estensione di quello di modifica attuale), purché passi dai servizi e da `IClock`.
- L'impaginazione esatta del foglio «Correggi sessione», da mostrare in mockup prima del codice (come per il resto
  dell'onda).
- Cosa succede al computer: stessa logica; la vista desktop può restare quella attuale finché la riga sa mostrare le
  due azioni.

## 6. Ordine proposto

1. Frequenza «Libera» (dati + aggregatore + creatore + Home/testa).
2. Contatore a sessioni: riga con due azioni e riassunto, durata a mano, correzione.
3. Rinomina del mattone a intervalli.
4. Poi i Task 8, 9 e 11 del piano dell'onda 5 (11 assorbe l'aggiunta manuale delle sessioni).
