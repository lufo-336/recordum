# Il creatore di abitudini — com'è oggi

> Come funziona, dove si ingarbuglia e che cosa ha deciso l'autore. Ricostruito dal codice di `telefono-backup` (`6d7332ca`) da
> Antigravity il 2026-12-29; regole e condizioni ricontrollate sul codice il 2026-12-30. Le parole tra «» sono quelle a schermo.
> **Chi cambia il creatore aggiorna questa pagina.**

## Decisioni dell'autore (2026-12-29)

1. **Il tipo non deve essere un problema di chi crea.** «Non ho capito perché il codice deve scegliere un "tipo" per l'abitudine.»
   Il ridisegno parte da qui: a schermo si compongono pezzi, non si ottiene un tipo che cambia da solo.
2. **I gruppi fanno parte dell'esperienza**: suddividere e raggruppare è una possibilità in più per chi usa l'app.
3. **Creatore e Configura diventano una schermata sola.** Sì (era già la decisione 3 della spec dell'onda 2.5, mai fatta).

Il creatore ha già tutte le funzioni che servono: il problema è come stanno insieme. Il ridisegno si è deciso coi mockup; la strada (dati nuovi senza tipo, a
pezzi) e il resto stanno nella spec `docs/superpowers/specs/2026-12-31-abitudini-a-elementi-design.md`, approvata il 2026-12-31.

**2026-12-30**, sui mockup (quello corrente è `docs/design/2026-12-30-creatore-mockups/prova.html`; i precedenti sono nella storia, commit `af32ab27`):

- **Modulo + frase**: la frase riassume tutta l'abitudine anche se ripete quello che si vede sotto, e la parola che cambia si evidenzia: fa capire
  che cosa si sta facendo. La versione senza doppioni è stata scartata.
- **Blocchi**: un insieme di elementi che si ripete (una serie = peso + ripetizioni, diversi ogni volta), riutilizzabile.
- **Più blocchi nella stessa abitudine**, mescolati con elementi sciolti. Il rischio che un'abitudine diventi quasi un gruppo è accettato: la scelta
  sta all'utente.

Poi l'autore ha chiesto l'**anteprima completa**, con tutte le funzioni che il programma ha già: è lo stesso file, con dentro Home, scelta dei modelli,
creatore, pagina dell'abitudine e un «Elenco delle funzioni» dove ogni voce si apre su un esempio.

**Funzioni che erano nel codice senza una schermata** (inventario del 2026-12-30):

- **Pausa** (malattia, vacanza): `IStreakPauseService` c'è e il calcolo dei giorni di fila lo legge, ma nessuna schermata lo chiama.
- **Ricomincia da oggi**, per chi sceglie «non si riparte mai»: `IStreakService.MarkBroken` / `ClearBroken` non li chiama nessuno.
- **Promemoria**: si salvano (`NotificationsSectionViewModel`, senza vista), ma niente li fa suonare. Non basta una schermata.

Solo in Configura, e nell'anteprima anche creando: descrizione, tag, valore e striscia della riga in Home, inizio della giornata, colore del segno delle
note, obiettivo del gruppo. Restano nascosti, per la decisione del 2026-12-24 (dopo la 1.0): tolleranza, timer di riposo, richiesta automatica, conto alla
rovescia. Nel database senza effetto: secondi obiettivo, priorità, completamento rapido, abitudine bloccata, ripetizioni della sessione, condivisione con l'AI.

**Niente comandi che compaiono da soli** (autore, 2026-12-30): nella prima anteprima «Inizia», «+ a mano» e «+1» apparivano per condizioni nascoste. Il
rimedio provato subito dopo, un catalogo di pulsanti da aggiungere a mano (commit `a586edb2`), l'autore l'ha **scartato**: divideva in due la stessa
cosa («Tempo» e «Inizia») e gonfiava il creatore.

**La regola accettata** (autore, 2026-12-30): quello che si aggiunge è quello che si vede, sempre uguale; una scelta che si può fare usando l'abitudine non sta
nel creatore. Il passo successivo, chiesto da lui: partire da **che cosa** si segna (fatto o no, un numero, un testo) e da lì proporre il come, senza buttare
funzioni e senza perdere i legami fra valore, unità e abitudine, che servono a grafici ed esportazioni. La mappa è
`docs/design/2026-12-30-creatore-mockups/mappa.html` (l'autore ci si ritrova). Dal codice, i punti in cui i dati di oggi non la reggono:

- «+1» crea una registrazione senza valore: niente numero né unità (`CounterQuickActionHandler`).
- Il tempo sta in due posti: `Completion.DurationSeconds` (sessioni) e `CompletionValue.ValueSeconds` (campo Tempo).
- Il testo sta in tre posti: `Note.BodyMd`, `CompletionValue.ValueText`, `Completion.Notes`.
- I valori di un'unità inventata si sommano (`unit_of_measure.nature`): «battiti», che si leggono, va chiesto quando la si crea.
- I blocchi non ci sono: solo `SeriesIndex`.

**Tutti i modi di segnare** (chiesto dall'autore, 2026-12-30): `docs/design/2026-12-30-creatore-mockups/modi.html`, coi comandi che funzionano, mostra per ogni
cosa che cosa si sceglie nel creatore, che cosa si trova nell'abitudine e che cosa si salva. Lui chiede: la pausa del cronometro, ogni sessione che vale +1, un
blocco usato in più abitudini con i totali di fine anno, la scelta fra le scale e lo slider. **Confermato** dall'autore il 2026-12-31, e `prova.html` è rifatta così:

- Tempo: ▶ e ⏸ sullo stesso pulsante, e «Registra» ferma e salva. Niente ■: uno stop che non salva è una pausa.
- Un pulsante solo che salva: «Registra», oppure il «+1» se l'abitudine si conta, che salva anche quello che è compilato accanto. Un tocco può valere altro (250 ml).
- Voto: gradini, cursore o elenco coi nomi li sceglie chi crea (oggi decide l'app: gradini fino a 10 valori). Oltre 12 valori resta il cursore, che parte vuoto.
- Un blocco riusato è **lo stesso blocco**, non una copia: cambiarlo lo cambia ovunque, e dove serve diverso si stacca. Senza, i totali fra abitudini non tornano.
- I giri di lavoro e pausa («a intervalli») sono un blocco con due tempi: avviare l'uno mette in pausa l'altro.

Proposte di Claude dentro la prova, **da confermare** (niente blocchi dentro blocchi è già deciso): un blocco può diventare
un'abitudine del gruppo; il testo può stare con gli altri elementi (oggi fa un diario a parte); «da quanto va avanti» resta da solo, e il creatore lo
mette in un'abitudine accanto; aggiungendo una seconda abitudine nasce il gruppo; togliere un elemento non cancella i valori già registrati (oggi l'app li
cancella).

**Anteprima approvata** dall'autore il 2026-12-31. Confermato anche: il pulsante della riga in Home avvia il tempo, aggiunge uno o apre
l'abitudine, e si sceglie in «In Home»; cambiando un blocco mentre si crea un'abitudine, le altre cambiano solo quando si preme «Crea».

I dati reggono già più serie per registrazione (`CompletionValue.SeriesIndex`). Mancano: a quale blocco appartiene un elemento, e l'elenco dei blocchi salvati.

## 1. Come funziona

### L'idea

Non si sceglie il tipo: si aggiungono pezzi e il tipo ne viene fuori. Lo dice una riga sola sotto il nome: «Si comporta come
**contatore** · cambia da solo con quello che registri».

| Blocco | Che cosa contiene |
|---|---|
| Chi è | icona, nome, colore, la riga «Si comporta come…» |
| Cosa registri | le quattro tessere, i campi aggiunti e, sotto «Registrazione»: «Come conti?», gesto del diario, «Si può registrare più volte al giorno», «Astinenza», «A intervalli» |
| Quando conta | programma, giorni di fila, recupero, «Obiettivo» |
| Anteprima | riga in Home, fascia Oggi, modulo di registrazione |
| Barra in fondo | Annulla · perché è spento · «Salva come modello» · «Crea abitudine» |

### I pezzi

Le tessere aggiungono un campo, cioè una cosa da compilare a ogni registrazione. Quantità, Tempo e Scala si possono ripetere; i campi si
tolgono ma **non si riordinano**.

| Tessera | Registra | Chiede |
|---|---|---|
| «Quantità» | un numero | unità facoltativa, o «decimali» se non c'è unità |
| «Tempo» | una durata | un'unità di tempo, obbligatoria |
| «Scala» | un valore con un nome | una scala, obbligatoria |
| «Testo libero» | una voce di diario | niente; sta da solo |

| Interruttore | Che cosa fa |
|---|---|
| «Volte» | un tocco aggiunge 1; niente campi |
| «Sessioni con durata» | cronometro avvia/ferma, ogni sessione tiene la sua durata; toglie i campi Tempo e Testo già messi |
| «Valori» | da solo non fa niente: conta coi campi Quantità o Tempo che si aggiungono |
| «Astinenza» | conta il tempo dall'ultima ricaduta |
| «A intervalli» | cronometro a segmenti (lavoro, riposo); nei dati è un blocco «Giro» coi suoi tempi |
| «Più volte al giorno» | più registrazioni nello stesso giorno, con nomi facoltativi |

### La grammatica: come nasce il tipo

`OldComposition.TypeOf`, lo stesso per tutta l'app: guarda di che cosa è fatta l'abitudine, dall'alto, e vince la prima risposta.

| # | Se c'è… | il tipo è |
|---|---|---|
| 1 | «Astinenza» | astinenza |
| 2 | un blocco («A intervalli», o quelli di un modello) | contatore |
| 3 | niente | azione |
| 4 | solo testo | diario |
| 5 | solo scale | stato |
| 6 | tutto il resto | contatore |

Per esempio: Scala «Umore» → stato; poi + Quantità «Ore» → **contatore**, e la scala diventa un campo qualunque. «Astinenza» sta da
sola: dopo una ricaduta non c'è niente da compilare.

### Che cosa si accende e che cosa si spegne

| Pezzo | Quando |
|---|---|
| Quantità, Scala | niente Testo, niente «Volte», niente «Astinenza» |
| Tempo | come sopra, e niente «Sessioni» |
| Testo | nessun altro campo, niente «Volte», «Astinenza» o «Sessioni» |
| «Come conti?» | azione o contatore, astinenza spenta |
| «Volte» | nessun campo, niente astinenza |
| «Astinenza» | nessun campo, niente «Volte» o «Sessioni» |
| «A intervalli» | contatore che non è né «Volte» né «Sessioni», se il modello non porta intervalli che qui non si possono cambiare |
| «Più volte al giorno» | contatore |
| Blocco «Quando conta» | tutto tranne l'astinenza |
| Giorni di fila, recupero | programma non libero |
| «Obiettivo» | contatore (o lo porta il modello), programma non libero |

Un obiettivo o dei segmenti che non sono più ammessi si spengono da soli, senza chiedere.

### Obiettivo, Home, anteprima, modelli, gruppi

- L'obiettivo conta il primo campo sommabile, altrimenti le volte. Il creatore non lo chiede: si capisce solo dall'unità accanto al numero.
- La cifra della riga in Home usa il primo campo che non è testo. L'anteprima usa dati finti e fissi (5 giorni di fila, valore 2).
- «Crea abitudine», «Salva come modello» e l'anteprima partono dallo stesso contenuto (`Content()`). Il JSON lo scrive e lo legge solo
  `TemplatePayloadJson`. `BuilderTemplateParityTests` garantisce che ogni modello ufficiale si possa rifare a mano; fanno eccezione, finché non
  c'è il creatore nuovo, «Registro allenamento» (due blocchi) e «Acqua» (conta a passi di 0,25 l).
- Un modello può portare cose che il creatore non mostra: blocchi, elementi, impostazioni. Passano intere, l'anteprima ne mostra i campi e una riga
  le nomina: «Dal modello arrivano anche: …».
- Gli intervalli di un modello restano **quel blocco**, anche per le altre abitudini che lo usano; cambiati qui diventano un blocco nuovo.
- Un modello scritto da una versione più nuova si vede nel selettore ma non si può usare.
- Dopo la creazione si cambia tutto in Configura, un'altra schermata, dove il tipo è fisso.
- I gruppi non passano dal creatore: nascono vuoti («Nuovo gruppo»), si riempiono un'abitudine alla volta e l'obiettivo si mette in Configura.

## 2. Dove si ingarbuglia

1. **Il tipo cambia di nascosto.** A schermo i pezzi sembrano sommarsi, in realtà si sostituiscono. Cambiano anche la riga in Home, i giorni
   di fila e i blocchi visibili, e lo dice solo la riga sotto il nome. È il punto centrale.
2. **«Registrazione» mescola livelli diversi**: un cambio di tipo («Astinenza»), un modo di contare, un'opzione, un cronometro, un dettaglio
   del diario.
3. **«Come conti?» sono tre interruttori travestiti da uno.** «Valori» su una schermata vuota non si accende: mostra solo un avviso.
   «Sessioni» toglie campi senza chiedere. Nel codice, tre stati tenuti in riga da `_syncingCountingMode`.
4. **Due «sessioni» diverse**: «Sessioni con durata» (avvia/ferma) e «A intervalli» (un blocco di tempi), in punti lontani.
5. **Con più campi decide l'ordine di inserimento**: quale campo conta per l'obiettivo e quale va in Home. E l'ordine non si cambia.
6. **Un pezzo fantasma**: la tolleranza si salva ma nessun calcolo la usa (GIO-21, rimandata a dopo la 1.0).
7. **Due schermate per la stessa cosa**: ogni regola esiste due volte (`CanAddField` nel creatore, `IsApplicable` in Configura).
8. **La composizione non passa dal compositore**: il principio 4 dice "gruppi di abitudini semplici", il creatore spinge a mettere tutto in
   una sola abitudine con più campi.

## 3. Dove sta nel codice

| File | Righe | Ruolo |
|---|---|---|
| `Presentation/ViewModels/HabitBuilder/HabitBuilderViewModel.cs` | 905 | bozza, visibilità, «Come conti?», anteprima, «Crea» |
| `Presentation/ViewModels/HabitBuilder/HabitBuilderViewModel.Content.cs` | 351 | di che cosa è fatta la composizione; andata e ritorno col modello |
| `Core/Composition/HabitCompositionRules.cs` | 41 | che cosa si può aggiungere |
| `Core/Bridge/OldComposition.cs` | 165 | il tipo, dal contenuto |
| `Presentation/ViewModels/HabitBuilder/*Brick*`, `FieldBlock*` | 53–153 | programma, obiettivo, intervalli, campo |
| `Presentation/ViewModels/HabitBuilder/Preview/SamplePreviewFactory.cs` | 195 | l'anteprima |
| `UI/Views/HabitBuilder/HabitBuilderView.axaml` | 526 | la schermata |
| `Presentation/ViewModels/HabitEditor/Sections/*` | ~1975 | Configura |
| `Core/Templates/*` | 266 | il formato dei modelli, con l'unico lettore e scrittore |
| `Data/Services/HabitTemplateService*.cs`, `NewFromTemplate.cs` | 274 | da modello ad abitudini e ritorno |

**Da fare insieme al ridisegno**, perché la schermata unica cambia proprio questi pezzi: la bozza e le sue regole in `Core`, fuori dal ViewModel.

Spec di partenza: `git show archivio-docs-2026-12-30:docs/superpowers/archive/specs/2026-08-11-wave-2-5-builder-design.md`.
