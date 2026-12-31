# Abitudini a elementi: dati nuovi, creatore unico, guida — design

> Stato: **approvata dall'autore** (2026-12-31). Prossimo: il piano del passo 1 (§10), poi un piano per passo. Strada scelta dall'autore: dati nuovi senza tipo, fatti a pezzi (la «B»).
> Che cosa si vede e come si comporta lo dice l'anteprima approvata: `docs/design/2026-12-30-creatore-mockups/prova.html`; i modi di segnare sono in
> `modi.html`, lo schema in `mappa.html`. Dove l'anteprima e questo testo si contraddicono vale questo testo (i casi noti sono in §12).
> Com'è fatto oggi: `docs/manuali/creatore.md`.

## 1. Intento

Il creatore è il cuore dell'app e oggi non si capisce come interagiscono i pezzi. La causa è sotto: ogni abitudine ha uno di cinque **tipi**, che cambia di
nascosto mentre si aggiungono i pezzi, e da cui dipende tutto quello che si vede dopo. L'esempio che lo fa cadere è Alan Wake II: tempo, voto e testo insieme
oggi fanno un «diario», e di un diario i grafici mostrano solo i giorni.

L'autore vuole:

1. costruire partendo da **che cosa si segna**, senza un tipo da scegliere o da subire;
2. **blocchi** riusabili (una sessione di gioco, una serie) e i loro totali a fine anno, fra tutte le abitudini;
3. ogni valore legato a unità, abitudine e momento, per incrociare ed esportare qualunque cosa;
4. creatore e Configura in una schermata sola, coi gruppi dentro;
5. dentro l'app, una **guida** col diagramma e l'elenco delle funzioni, più approfonditi di quelli dell'anteprima.

**La regola che decide i dubbi** (autore, 2026-12-30): quello che aggiungi è quello che vedi, sempre uguale; come usarlo lo scegli quando lo usi, non quando lo
costruisci.

## 2. Obiettivi, non-obiettivi, anti-obiettivi

**Obiettivi**: i cinque punti sopra, su computer e telefono, in italiano e inglese; l'app compila e si usa alla fine di ogni passo (§10).

**Non-obiettivi**
- Convertire i dati di prova: si riparte da un archivio vuoto (autore, 2026-12-31). Quello vecchio si mette da parte, non si cancella (§9).
- Gli incroci veri («l'umore quando dormo poco»): restano dopo la 1.0. Qui si salvano dati che li permettono.
- Conto alla rovescia, timer di riposo, richiesta automatica, tolleranza: dopo la 1.0 (autore, 2026-12-24).
- Blocchi dentro blocchi.

**Anti-obiettivi** (fallirebbe anche funzionando)
- Un comando che compare o cambia da solo per una condizione che non si vede.
- Un catalogo di opzioni o di pulsanti da configurare.
- Un tipo che rientra dalla finestra: una tendina, un'etichetta, un `switch` su cinque casi.
- Lo stesso dato scritto in due posti.
- Una guida che descrive cose che l'app non fa.

## 3. Approcci considerati

- **A · Allargare i dati di oggi.** Si aggiungono i blocchi; il tipo resta, nascosto e calcolato. Meno lavoro subito, ma ogni abitudine mista chiede eccezioni
  in grafici, Home ed export, e tempo e testo restano in 2 e 3 posti. Consigliata all'inizio per non rischiare lo storico; caduto quel motivo, scartata.
- **B · Dati nuovi, senza tipo, a pezzi.** Il tipo compare in 346 righe di 73 file; 175 sono in parti che si rifanno comunque (creatore, Configura, pagina).
  Nessuna versione è mai uscita, quindi anche i formati pubblici si possono cambiare: dopo la 1.0 costerebbe molto di più. **Scelta dall'autore il 2026-12-31.**
- **C · Solo le schermate.** La più veloce, ma i blocchi sarebbero copie (niente totali) e un testo non starebbe con un tempo o un voto. Scartata.

## 4. Il modello

Si toglie `HabitType`. Un'abitudine è un elenco ordinato di **elementi** e **blocchi**, più le sue regole (programma, giorni di fila, obiettivo).

| Cosa | Che cos'è | Esempio |
|---|---|---|
| Elemento | una cosa da segnare: Tempo, Quantità, Voto, Testo, «Da quanto va avanti» | Peso, in kg |
| Blocco | più elementi che si segnano insieme; si riusa in più abitudini | Serie = peso + ripetizioni |
| Abitudine | elementi e blocchi, con le regole | Panca |
| Gruppo | più abitudini, coi sottogruppi | Allenamento |
| Registrazione | una volta che l'hai fatto, coi suoi valori | ieri alle 19:05 |
| Giro | una ripetizione di un blocco dentro una registrazione | la seconda serie |

### 4.1 Tabelle

Nomi in inglese nel codice e nel database, snake_case, cascade e indici espliciti (CLAUDE.md §5).

```
habit_node ──< element            elementi sciolti        element.habit_node_id
habit_node ──< habit_block >── block ──< element          element.block_id
habit_node ──< completion ──< completion_round >── block
completion ──< completion_value >── element               completion_value.completion_round_id (null = sciolto)
completion ──< note >── element                           il testo di un elemento Testo
```

| Tabella | Colonne che contano | Note |
|---|---|---|
| `block` (nuova) | `id`, `name`, `repeat_kind` (`Once`, `Free`, `Usual`), `repeat_count`, `removed_at` | è la definizione, una sola per tutte le abitudini: «I miei blocchi» è questa tabella. Niente `created_by_plugin_id`, come unità e scale |
| `element` (al posto di `metric_definition`) | `habit_node_id` **o** `block_id` (CHECK: uno solo), `name`, `kind` (`Time`, `Quantity`, `Rating`, `Text`, `Elapsed`), `unit_of_measure_id`, `scale_template_id`, `look` (`Steps`, `Slider`, `List`), `is_counted`, `step`, `has_decimals`, `sort_order`, `origin_element_id`, `removed_at` | CHECK sui campi che valgono solo per un `kind` |
| `habit_block` (nuova) | `habit_node_id`, `block_id`, `sort_order`, `removed_at` | stessa numerazione d'ordine degli elementi sciolti; un blocco sta una volta sola in un'abitudine |
| `completion` | perde `duration_seconds`, `notes`, `started_at*`, `ended_at*`; prende `label` | `label` = «Notte», «Pisolino» |
| `completion_round` (nuova) | `completion_id`, `block_id`, `round_index` | esiste anche senza valori: **la volta conta comunque** |
| `completion_value` | `element_id`, `completion_round_id`, `value_decimal` (quantità, voto), `value_seconds` (tempo), `started_at_ms`, `ended_at_ms`, `paused_seconds` (solo tempo cronometrato) | via `series_index`, `value_integer`, `value_text`, `completion_segment_id` |
| `note` | prende `element_id`, `completion_round_id`; perde `category` | con `element_id` è il testo registrato, senza è una nota libera |
| `goal`, `chart_series` | `element_id` e `block_id` al posto di `metric_definition_id`; in `chart_series` `habit_node_id` può mancare | senza abitudine = «in tutte le abitudini» |
| `unit_of_measure` | prende `nature` (`Adds`, `Reads`) | cade `MeasureNature.Both` |
| `active_timer` | prende `element_id`, `round_index`; perde `timer_mode`, `segment_index` | resta uno per abitudine |
| `record_draft` (nuova, **locale**) | `habit_node_id`, `payload_json`, `updated_at_ms` | quello che è scritto e non ancora registrato (§5.6) |

Spariscono: `segment_definition`, `completion_segment`, e da `habit_config` (e dalla sua storia) i campi del timer: `has_integrated_timer`, `timer_mode`,
`timer_target_seconds`, `timer_auto_prompt`, `rest_timer_seconds`, `session_*`, `quick_complete`. Da `habit_node` spariscono `habit_type`, `priority` e
`is_locked`, che non hanno effetto. Restano com'è: programma, giorni di fila, pause, promemoria, scale, tag, foto, gruppi, `abstinence_period`, le colonne sull'AI.

### 4.2 Le regole del modello

1. **Un posto solo.** Il tempo sta in `completion_value.value_seconds`, scritto o cronometrato. Il testo sta in `note`, che ha già foto, tag, versioni e il
   blocco di conflitto di «Unisci». «+1» scrive un valore vero: `step`, con la sua unità.
2. **Un blocco usato in più abitudini è lo stesso blocco.** I totali fra abitudini sono una somma sugli stessi `element_id`.
3. **Staccare** crea un blocco nuovo con elementi nuovi, ognuno con `origin_element_id` verso quello di prima. Dentro quell'abitudine un elemento e le sue
   origini si leggono come una misura sola (grafici, obiettivi, valore in Home), e la storia non si spezza; nei totali del blocco vecchio resta quello che si era
   registrato prima. La catena si risolve in un punto solo del codice.
4. **Togliere un elemento o un blocco non cancella i valori** (`removed_at`): spariscono dalla pagina e dal creatore, restano in cronologia ed export. Senza
   valori registrati, la riga si cancella davvero. Un blocco si toglie da «I miei blocchi» solo quando non è più in nessuna abitudine; se ha
   registrazioni, non si può più aggiungere ma resta nei totali.
5. **«Da quanto va avanti» sta da solo**: un'abitudine che lo contiene non ha altro. I suoi periodi restano in `abstinence_period`.
6. **Fatto** è l'abitudine vuota: una registrazione senza valori.
7. L'unità si può correggere e vale anche per il passato, come oggi; una scala nuova si accetta solo se contiene i valori già registrati, come oggi
   (`EnsureRecordedFitAsync`).

### 4.3 Che cosa sostituisce il tipo

Una funzione pura in `Core`, `HabitShape.Of(elementi, blocchi)`, risponde alle sole domande che servono. Non si salva mai e non si mostra mai.

| Domanda | Risposta |
|---|---|
| Come si segna? | vuota → «Fatto»; con «Da quanto va avanti» → orologio; con una quantità sciolta contata → «+N»; altrimenti modulo con «Registra» |
| Più volte al giorno? | sempre se si conta; altrimenti lo decide l'opzione dell'abitudine |
| Qual è la misura principale? | quella scelta in «In Home»; sennò la prima che non è un testo, nell'ordine dell'abitudine |
| Che striscia ha? | dalla misura principale: si somma → barre, si legge → sfumature; solo testi → punti; orologio → banda; «Fatto» → quadrati |
| È un diario? | solo elementi Testo |

## 5. Registrare: la pagina dell'abitudine

Una pagina sola per tutte le abitudini. Ogni elemento ha **un solo controllo**, uguale dovunque stia: sciolto, in un blocco, in una correzione, nella «Prova».

1. **Tempo.** Casella col numero e ▶ accanto. Si scrive (45, 1:30, 2 h: `SessionDurationText`) o si cronometra; ▶ e ⏸ sono lo stesso pulsante. Mentre conta, la
   casella mostra il tempo e toccandola si ferma e si scrive a mano. Sul telefono, sopra la tastiera, +15, +30, +1 h. Del tempo cronometrato si salvano inizio,
   fine e pausa: «53 min, dalle 21:00 alle 22:01, pausa di 8 min».
2. **Quantità.** «La scrivo»: una casella. «La conto»: − e numero, e il pulsante che salva è «+N». − toglie l'ultima; se accanto c'era altro, si può annullare.
   Dentro un blocco una quantità contata è − numero + del suo giro, e a salvare resta «Registra».
3. **Voto.** Gradini, cursore o elenco, scelti da chi crea. Oltre 12 valori, o coi decimali, resta il cursore, che parte vuoto e ha la casella del valore esatto.
4. **Testo.** Una casella che cresce, prende le foto e si apre a pagina intera (la pagina del diario di oggi: barra, tag, parole).
5. **Un solo pulsante che salva**: «Fatto», «Registra» o «+N». «Registra» ferma il cronometro e salva; «+N» salva anche quello che è compilato accanto. Con più
   quantità contate, un pulsante per ognuna.
6. **Registrare a vuoto si può**: la volta c'è stata, i valori si aggiungono dopo con «Correggi».
7. **Blocchi.** «Una volta sola»: i suoi elementi in fila. Ripetuto: una tabella se sono solo quantità, altrimenti riquadri uno sotto l'altro; «+ Serie» aggiunge
   un giro coi valori del precedente. Se il blocco ha più tempi, avviarne uno mette in pausa l'altro (lavoro e riposo).
8. **La barra del cronometro** sta in fondo a ogni schermata finché un tempo corre: nome, tempo, pausa, «Registra». È l'attuale `TimerStatusBar`, estesa; sul
   telefono anche la notifica usa gli stessi due comandi.
9. **Un altro giorno**: si tocca il giorno e si registra lì («aggiunta dopo»). Sui giorni passati il cronometro non c'è.
10. Sotto: le registrazioni del giorno con «Correggi» ed «Elimina» (con Annulla), e le Note, che restano su ogni abitudine.

**Quello che è scritto e non registrato non si perde** (cronometro compreso): cambiando pagina, chiudendo l'app o dopo un crash si ritrova (`record_draft` e
`active_timer`). Le bozze sono del dispositivo: non viaggiano con «Unisci» e non finiscono nell'export.

**In Home** il pulsante della riga avvia il tempo, aggiunge uno, segna fatto o apre l'abitudine. Parte dal primo che c'è fra contare e avviare un tempo; si cambia in
«In Home». Un Voto o un Testo aprono l'abitudine.

## 6. Creare e modificare: una schermata

`HabitBuilderView` e Configura diventano una schermata sola. La colonna «Configura» sparisce, al suo posto c'è «Modifica».

- **Tre zone** sul computer: a sinistra il gruppo con le sue abitudini e «I miei blocchi», al centro l'abitudine, a destra la «Prova». Sul telefono: le abitudini
  in alto, e «Componi / Prova» in basso.
- **Al centro**: icona, nome, descrizione e tag; la **frase** che riassume tutto (ogni parola porta alla sua impostazione, e si evidenzia quando cambia); «Che cosa
  compili» con elementi e blocchi, che si riordinano trascinando o con le frecce; i due pulsanti «Elemento» e «Blocco»; «Le regole» in sei riquadri: quante volte,
  quando conta, obiettivo, giorni di fila, in Home, altro.
- **La «Prova» è la pagina vera**, non un'imitazione: stesse viste e stessi ViewModel di §5. Mentre si crea lavora su dati che non toccano l'archivio; quello che
  vi si registra resta quando si preme «Crea», tranne i valori di elementi tolti nel frattempo.
- **Creando** si salva con «Crea»; se manca qualcosa il pulsante dice che cosa e ci porta lì. **Modificando** si salva da solo, con Annulla.
- **Un blocco condiviso** dice in quante abitudini è, in quali, e che cambiarlo lo cambia anche lì; «Stacca da qui» lo separa. Modificando, le altre cambiano subito
  e un avviso lo dice, con Annulla; creando, solo quando si preme «Crea».
- **Aggiungere una seconda abitudine fa nascere il gruppo.** Un blocco può diventare un'abitudine del gruppo.
- **Vincoli, una volta sola** in `Core`, sulla bozza: «da quanto va avanti» da solo (aggiungendolo ad altro va in un'abitudine accanto); un blocco non contiene
  blocchi né quell'elemento; lo stesso blocco non sta due volte nella stessa abitudine; un nome per ogni blocco. «Più volte al giorno» su un'abitudine vuota aggiunge
  la quantità contata «Volte», e lo dice.
- **Tornano visibili** due funzioni che erano nel codice senza schermata: la pausa (malattia, vacanza) e «Ricomincia da oggi». I **promemoria** compaiono solo quando
  suonano davvero (punto 3 della roadmap): prima sarebbero un comando che non fa niente.

**Modelli.** Un formato solo (`payload_json` versione 3) e un solo lettore e scrittore, in `Core`, per abitudini e gruppi interi. Un modello salva i blocchi con la
loro identità: se il blocco c'è già fra i tuoi si usa quello, **com'è adesso**; sennò si crea. Gli otto modelli ufficiali si riscrivono come nell'anteprima; il
«Registro allenamento» usa un blocco Giro (lavoro, riposo) e uno Serie. Resta il principio 8, con la sua guardia `BuilderTemplateParityTests`.

## 7. Home, grafici, statistiche, export

- **Grafici** (`ChartMeasures`): le misure si elencano dagli elementi. Tempo e quantità che si sommano → somma; quantità che si leggono → media, e il massimo
  dentro un blocco ripetuto; voto → media o ultimo del giorno; ogni blocco → quante volte; sempre: quante volte e quali giorni. Una serie può essere «in tutte le
  abitudini» che usano quel blocco.
- **I miei blocchi** in Statistiche: per ogni blocco, in un periodo a scelta (mese, anno, sempre), quante volte, somma e media di ogni elemento, e una barra per
  abitudine. Le abitudini archiviate contano, quelle nel cestino no. Sul telefono è la prima cosa vera della scheda «Statistiche», che oggi dice «in arrivo».
- **Home**: `HomeRowPresentation` risponde da `HabitShape`; i budget di tempo della query di Home (E9, E20) restano quelli.
- **Diario**: la pagina raccoglie le abitudini di soli testi; un filtro aggiunge i testi delle altre (sennò «Capitolo 9» finirebbe fra le pagine di diario).
- **Export**: `ExportModel` perde il tipo e prende elementi, blocchi e giri. Il CSV ha **una riga per valore**: giorno, ora, gruppo, abitudine, registrazione, blocco,
  giro, elemento, valore, unità, tag. Una registrazione vuota ha la sua riga. JSON con la stessa forma; PDF, HTML e Markdown si leggono come oggi.
- **Obiettivi**: su un elemento, sulle volte di un blocco o sulle registrazioni. Il creatore dice quale, senza indovinare dall'unità. Il traguardo si salva
  nell'unità dell'elemento e un tempo si legge a parole («5 h»), come oggi.

## 8. La guida dentro l'app

Chiesta dall'autore il 2026-12-31: il diagramma e l'elenco delle funzioni dell'anteprima entrano nell'app, approfonditi e migliorati, per chi vuole capire meglio.
È una pagina, **Guida**, che si apre dal creatore («Che cosa posso segnare?»), dalla barra del computer, dalle Impostazioni sul telefono e dalla Home vuota. Non si apre mai
da sola.

```
Guida                                    [ Cerca una funzione… ]
[ Che cosa segno ]  [ Come si combina ]  [ Tutte le funzioni ]

Che cosa vuoi segnare?
  Se l'ho fatto        →  [ ✓ Fatto ]                     provala · usala
  Quanto tempo         →  [ 45 min ] [▶]                  provala · usala
  Quante, quanto       →  [ 23 pagine ]   oppure  [ +1 ]  provala · usala
  Com'è andata         →  gradini · cursore · elenco      provala · usala
  Qualcosa da scrivere →  [ Scrivi… ]                     provala · usala
  Da quanto va avanti  →  12 g 4 h                        provala · usala
```

1. **Che cosa segno**: il diagramma, dalla domanda alla risposta. I controlli sono quelli veri di §5 e funzionano; quello che ci si scrive non si salva. «Usala»
   apre il creatore con quell'elemento già messo.
2. **Come si combina**: elemento → blocco → abitudine → gruppo, con un esempio vero per passo; che cosa resta scritto di ogni valore (valore, unità, abitudine,
   quando); la differenza fra ciò che si somma e ciò che si legge; che cosa si può chiedere ai propri dati.
3. **Tutte le funzioni**: l'elenco per capitoli, con la ricerca. Ogni voce ha una frase, due o tre righe di spiegazione («a che serve, quando conviene»), dove si
   trova, e **Mostra**, che apre l'esempio nel punto giusto coi dati di esempio, mai con quelli dell'utente. Se una tua abitudine la usa già, lo dice e ci porta.

**Migliorata rispetto all'anteprima**: via le note da cantiere («prima decideva l'app», «mancava»), più spiegazione, ricerca, legame col creatore e con le proprie
abitudini, computer e telefono, due lingue. **Resta vera da sola**: il catalogo è un elenco nel codice, una voce esiste solo se la funzione c'è, e una prova apre ogni
«Mostra» e controlla che il punto indicato esista. L'aspetto si decide con un mockup prima di costruirla.

## 9. Dati di oggi, backup, «Unisci»

- **Schema 3.0**, con una migrazione iniziale nuova: quelle vecchie restano nella storia di git. Nessuna conversione.
- **Un archivio 2.x non si apre e non si tocca**: l'app lo dice e propone «Mettilo da parte e ricomincia» o «Chiudi». Metterlo da parte vuol dire rinominarlo nella
  cartella dei backup, con un nome fuori dalla rotazione (`DatabaseUpdater` oggi tiene solo le ultime 2 copie). Niente si cancella.
- **Un backup 2.x non si ripristina**: il messaggio dice che è di una versione di prova. Il contenitore `.recbak` resta alla versione 2 e si legge anche la 1: le prove
  sui file vecchi controllano che si apra, si decifri e venga rifiutato per lo schema, non per un errore.
- **`recordum-sync` passa a 2.0**: con un dispositivo rimasto alla 1 l'unione si rifiuta, come già previsto dal formato. Ogni tabella nuova va in `SyncCatalog`
  (`record_draft` fra le locali). `habit_block` ha chiave naturale (abitudine, blocco): due dispositivi che aggiungono lo stesso blocco non lo raddoppiano.
- **PC e Galaxy dell'autore**: prima di installare la versione nuova si chiede. Il dogfooding coi dati veri comincia dopo il passo 1, non prima.
- Restano i vincoli di CLAUDE.md §5 e §6: `DayBoundary`, `IClock`, trigger della sync, formato SQLCipher 4, cartelle private.

## 10. I passi

Ogni passo è un branch, con l'app che si usa, la CI verde e una review dell'intero branch. Il piano di dettaglio si scrive un passo alla volta.

| # | Passo | Finisce quando |
|---|---|---|
| 1 | **I dati.** Schema 3.0, servizi, query, `HabitShape`, `SyncCatalog`, modelli, archivio vecchio da parte. Le schermate di oggi girano su un **ponte**: una funzione traduce la composizione vecchia in elementi, un'altra ricava dagli elementi il tipo che chiedono | l'app di oggi funziona sui dati nuovi; una prova conta gli usi del ponte, e il numero può solo scendere |
| 2 | **La pagina.** I controlli di §5, blocchi e giri, bozze, barra del cronometro; computer e telefono | Alan Wake II coi suoi tre elementi si registra e si corregge |
| 3 | **Il creatore unico** con la «Prova», i blocchi condivisi e i gruppi; via Configura e il creatore vecchio | ogni voce dell'elenco dell'anteprima si ritrova, o è fra le esclusioni di §2 |
| 4 | **Home, grafici, diario, statistiche, export** dagli elementi; `HabitType` e il ponte si cancellano | `HabitType` non esiste più nel codice |
| 5 | **I miei blocchi** coi totali, e le serie «in tutte le abitudini» | le ore di Alan Wake II, Zelda e Hades si sommano, per anno |
| 6 | **La guida**, dopo un mockup approvato | ogni voce si apre, nelle due lingue, su computer e telefono |

Il piano pronto di «Unisci» sul telefono (`docs/superpowers/plans/2026-12-29-unisci-telefono.md`) va dopo il passo 1, perché cambia il formato.
Lungo la strada si aggiornano `docs/manuali/creatore.md`, `GLOSSARY.md` (con la sua guardia), `PRODUCT.md`, `README.md`, `ARCHITECTURE.md`, i due documenti di
`docs/formats/` e CLAUDE.md, che oggi parlano di cinque tipi.

## 11. Come si prova

- **Modello**: `HabitShape` e i vincoli della bozza con tabelle di casi, comprese le 6 combinazioni di `modi.html` e gli otto modelli.
- **Un posto solo**: una prova per ogni gesto (scritto, cronometrato, +N, a vuoto, corretto, in un altro giorno) controlla la riga salvata, non lo schermo.
- **Blocchi**: cambiare in uno cambia in tutti; staccare non spezza la storia dell'abitudine né i totali vecchi; un modello vecchio non riporta indietro un blocco.
- **Unisci**: due dispositivi che cambiano lo stesso blocco, aggiungono giri alla stessa registrazione, aggiungono lo stesso blocco alla stessa abitudine.
- **Crash**: chiudere col cronometro acceso e un modulo a metà, riaprire, ritrovare tutto.
- **Schermo**: PNG di ogni passo accanto all'anteprima, a 1440 e a 360 px, chiaro e scuro, visti dall'autore.
- Le prove di oggi creano le abitudini quasi sempre scrivendo il tipo a mano (circa 1350 righe su 1425): il passo 1 comincia da un costruttore di prova unico.

## 12. Scelte di Claude, da controllare

Mostrate all'autore con la spec, che ha approvato senza obiezioni (2026-12-31). Se una non torna, si cambia qui.

1. Una registrazione vuota di un'abitudine fatta **solo di un blocco** conta come una volta di quel blocco (nell'anteprima non succede). Con più pezzi, un blocco
   lasciato vuoto non conta.
2. Un modello salvato tempo fa usa il blocco **com'è adesso**; nell'anteprima lo riporterebbe a com'era, in tutte le abitudini.
3. Togliere un elemento conserva i valori già registrati; oggi l'app li cancella.
4. Quello che registri nella «Prova» mentre crei resta quando premi «Crea» (come nell'anteprima).
5. Le bozze non registrate si conservano, anche chiudendo l'app.
6. Il diario mostra solo le abitudini di soli testi, con un filtro per gli altri.
7. Il CSV cambia: una riga per ogni valore.
8. Un backup fatto finora non si potrà ripristinare nella versione nuova. L'archivio vecchio resta da parte e si apre solo con l'app di oggi.
9. Si tolgono dal database priorità, abitudine bloccata, completamento rapido e i campi del timer che non fanno niente. Le colonne sull'AI restano ferme.
10. I promemoria non compaiono nel creatore finché non suonano davvero.

## 13. Lasciato a chi costruisce

- Come far girare la «Prova» e gli esempi della guida senza toccare l'archivio. La via consigliata è un database in memoria con gli stessi servizi, se sul telefono
  regge la prontezza dell'anteprima; altrimenti sorgenti finte come `SampleServices`.
- Forma interna di `payload_json` v3 e di `record_draft`, nomi delle classi, indici oltre a quelli per giorno e per elemento.
- Come dividere i ViewModel. Vincolo: nessun file prende il posto dei 1417 righe di `HabitBuilderViewModel` o delle 1800 e più di `HabitScreenViewModel`.
- L'ordine interno di ogni passo.
