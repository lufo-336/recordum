# Aggiornare l'app senza rischiare i dati

> **Stato**: approvato dall'autore il 2026-12-24 con le tre decisioni qui sotto, scritto e provato sul Galaxy lo stesso giorno. Resta la
> misura dell'avvio (Chiusura, punto 2). È il primo punto di «quel che una 1.0 deve avere» (`docs/ROADMAP.md`, punto 3). Chiude anche DSK-157.

## Perché

Quando cambia lo schema, `CoreInitializer` migra il database vero, senza una copia. Preparando questo piano è uscito un difetto più grave della
copia che manca, misurato su un database finto (PC Windows, EF Core 10.0.12):

| Prova | Risultato |
|---|---|
| Processo ucciso mentre migra, in cinque momenti diversi | L'avvio dopo resta in attesa, **5 volte su 5** (interrotto dopo 12 s) |
| Database già aggiornato, lucchetto abbandonato | L'avvio resta in attesa lo stesso |
| Tolto il lucchetto | Il database si apre e finisce di aggiornarsi: dati integri, nessuna tabella a metà, 5 su 5 |
| Chiedere a EF che cosa manca, col lucchetto abbandonato | Risponde (5–34 ms) |
| Migrare una copia e metterla al posto dell'originale | Funziona; fino allo scambio l'originale è identico byte per byte |

Il lucchetto è `__EFMigrationsLock`, una riga che EF scrive a ogni `MigrateAsync`, **anche quando non c'è niente da migrare**, e che aspetta senza
scadenza. Sul telefono basta chiudere l'app nel momento sbagliato di un avvio qualunque: da lì in poi non si apre più, e l'unica uscita è
reinstallare e ripristinare un backup.

È un problema noto a chi usa EF Core con SQLite: lo raccontano [un'app con lo stesso avvio](https://github.com/ray-amjad/hyperwhisper-app/issues/996) e
[un server](https://github.com/NoMercy-Entertainment/nomercy-media-server/issues/704). In EF è stato corretto
[un caso vicino](https://github.com/dotnet/efcore/issues/38958), una migrazione che fallisce, non il processo ucciso.

## Che cosa cambia per chi usa l'app

- Chiudere l'app durante un aggiornamento non fa danni: all'avvio dopo ricomincia da capo.
- Se l'aggiornamento non riesce, i dati restano com'erano e l'app lo dice.
- Prima di ogni aggiornamento dei dati resta una copia di com'erano.
- Negli altri giorni non si vede niente, e l'avvio salta un passaggio (76 → 5 ms sul PC; sul Galaxy è da misurare).

## Decisioni (confermate il 2026-12-24)

1. **Senza spazio non si aggiorna.** Serve libero il triplo del database (due copie e il lavoro della migrazione). Se non c'è, l'app non tocca niente
   e dice quanto spazio serve. L'alternativa è aggiornare senza copia: sconsigliata.
2. **Si tengono le ultime due copie.** I file su Drive tornano indietro di un giorno o due; queste arrivano a due aggiornamenti fa.
3. **Nessun pulsante «torna a prima», per ora.** Sul computer la copia si rimette a mano. Sul telefono non si raggiunge da fuori, ma una versione
   corretta dell'app può leggerla: è già una via d'uscita. Il pulsante si fa se serve davvero.

## Come funziona

Una classe nuova in `Recordum.Data/Maintenance`, `DatabaseUpdater`, prende il posto della chiamata a `MigrateAsync` in `CoreInitializer`. Prima
chiede a EF che cosa manca: se non manca niente, finisce lì e il lucchetto non si tocca mai. Se manca qualcosa:

1. controlla lo spazio;
2. copia il database in un file di lavoro accanto a quello vero;
3. nella copia toglie il lucchetto (la cartella dati è di un processo solo, `DataDirectoryLock`) e fa le migrazioni;
4. controlla che la copia si apra e che non le manchi niente;
5. mette il database di prima fra i backup, come copia di sicurezza;
6. il file di lavoro prende il posto di quello vero **con un solo rinomina che sovrascrive**: in nessun momento manca il database.

Un errore, o l'app chiusa, prima del punto 6 lascia il database vero com'era. Per questo si lavora su una copia invece di migrare l'originale e
tornare indietro: non c'è un «tornare indietro» che possa fallire.

## Vincoli

- Prima il test rosso, poi la correzione. Ogni attesa ha una scadenza in secondi: il rosso deve essere un messaggio, non una suite ferma.
- Nessuna migrazione nuova, nessun cambio di schema, nessun formato pubblico toccato.
- Si prova solo su cartelle temporanee, col database di prova `sqlcipher-4.5.2-v2.19.db` (chiave nota). Mai sulla cartella vera.
- Niente ad agy: sono dati e sicurezza. Lo scrive Claude, la revisione la fa un altro modello.

## File

| File | Cosa |
|---|---|
| `src/Recordum.Data/Maintenance/DatabaseUpdater.cs` | nuovo: `IsNeededAsync`, `RunAsync` |
| `src/Recordum.Core/Errors/` | nuovo: `DatabaseUpdateException`, col motivo (spazio e byte che servono, oppure non riuscito) |
| `src/Recordum.Presentation/Bootstrap/CoreInitializer.cs` | usa `DatabaseUpdater`; i trigger della sync restano dove sono, sul database vero |
| `src/Recordum.Presentation/Bootstrap/RecordumServiceCollectionExtensions.cs` | registrazione |
| `src/Recordum.Presentation/Bootstrap/StartupFailure.cs` | nuovo: che cosa dire quando l'avvio si ferma |
| `src/Recordum.UI/Phone/PhoneStartupHost.cs`, `src/Recordum.Android/MainActivity.cs` | sul telefono «riapri Recordum» riparte davvero |
| `src/Recordum.UI/Bootstrap/AppStartup.cs` | scritta d'attesa e messaggi d'errore |
| `src/Recordum.UI/Diagnostics/CrashLoggerAdapter.cs` | nel registro, inizio e fine di un aggiornamento: uno interrotto lascia almeno l'inizio |
| `Strings` (tre file, da shell) | quattro stringhe |

## Task 1 — Un avvio interrotto non blocca quelli dopo

- [x] Fatto 2026-12-24 (Claude): due prove rosse col codice di prima (in attesa dopo 30 s), verdi adesso.

Prove, rosse col codice di oggi:
- database aggiornato con un lucchetto abbandonato: l'avvio arriva in fondo;
- database fermo a uno schema vecchio con un lucchetto abbandonato: arriva in fondo ed è aggiornato.

Poi: `MigrateAsync` si chiama solo se manca qualcosa, e solo dopo aver tolto il lucchetto. Controprova: senza togliere il lucchetto il secondo test
torna rosso.

## Task 2 — Si lavora su una copia, e quella di prima resta

- [x] Fatto 2026-12-24 (Claude): 17 prove; ogni pezzo della correzione, tolto apposta, ne fa diventare rossa almeno una. Un aggiornamento non
  riuscito non lascia copie fra i backup: sarebbero doppioni del database che c'è, uno per tentativo.

Il file di lavoro si chiama `.update-new-<guid>.db`, come `.restore-new-*` del ripristino. La copia di sicurezza va nella cartella dei backup come
`pre-update-<data e ora>-schema-<schema>.db` (la data davanti: in ordine di nome sono in ordine di tempo), scritta prima con un nome provvisorio.
I file di lavoro rimasti li toglie `DatabaseUpdater` stesso prima di cominciare, così non occupano lo spazio che sta per controllare.

Prove:
- da schema 2.19: il database arriva allo schema di oggi; la copia di sicurezza è identica all'originale byte per byte e si apre con la stessa chiave;
- niente da aggiornare: nessuna copia, nessun file in più;
- primo avvio: nessuna copia di sicurezza, database completo; su Linux il file nasce 0600;
- una migrazione che fallisce a metà (una tabella manomessa nel database di prova): database vero identico byte per byte, nessun file di lavoro
  rimasto, errore col suo motivo; il secondo tentativo dà lo stesso risultato;
- un file di lavoro rimasto da un processo morto: l'avvio lo ignora, finisce, e la pulizia lo toglie;
- spazio insufficiente (funzione sostituibile, come in `RestoreService`): errore coi byte che servono, niente scritto;
- terzo aggiornamento: restano due copie; i backup dell'utente e i `pre-restore-*` non si toccano.

Trappole:
- un `-journal` o un `-wal` (su Windows EF crea i database in WAL) lasciato da un processo morto: prima si legge il database, che lo rimette a
  posto, poi si chiudono le connessioni e si copia;
- a un database nuovo non si tocca il lucchetto: aprirlo prima di EF gli toglierebbe il modo di scrittura WAL;
- `SqliteConnection.ClearAllPools()` prima dello scambio, o su Windows il file risulta occupato;
- il file di lavoro sta accanto al database, non in `TempDirectory`: il rinomina è un colpo solo se il disco è lo stesso;
- l'indirizzo si cambia sul contesto già creato dalla factory, così restano chiave, orologio e trigger. La factory non è in pool: se un giorno lo
  diventa, l'indirizzo cambiato passerebbe ad altri.

## Task 3 — Dirlo a chi aspetta

- [x] Fatto 2026-12-24 (Claude): testi, prove e immagini (`phone-startup-*`). Guardandole è uscito che sul telefono «riapri Recordum» non bastava:
  l'avvio gira una volta per processo e si rivedeva lo stesso errore. Ora, se l'avvio è fallito, uscendo dall'app il processo si chiude. Non provato
  sul telefono: non c'è un modo innocuo di far fallire l'avvio là.

| Chiave | Italiano | Inglese |
|---|---|---|
| `Startup.Waiting.Updating` | Aggiorno i tuoi dati. Non chiudere l'app. | Updating your data. Please keep the app open. |
| `Startup.Update.NoSpace` | Per aggiornare i tuoi dati servono {0} liberi. Fai un po' di posto e riapri Recordum: i dati sono rimasti com'erano. | Updating your data needs {0} of free space. Make some room and open Recordum again: your data has not been changed. |
| `Startup.Update.Failed` | L'aggiornamento dei dati non è riuscito. I tuoi dati sono rimasti com'erano: riapri Recordum per riprovare. | Your data could not be updated. It has not been changed: open Recordum again to retry. |
| `Startup.Update.DiskFull` | Lo spazio non è bastato per aggiornare i tuoi dati. Fai un po' di posto e riapri Recordum: i dati sono rimasti com'erano. | Space ran out while updating your data. Make some room and open Recordum again: your data has not been changed. |

Prove: la scritta d'attesa compare solo quando c'è da aggiornare; i due errori arrivano alla schermata giusta su computer e telefono; l'ordine
documentato dei passi d'avvio non cambia. Immagini delle due schermate del telefono da guardare con l'autore.

## Chiusura

1. `py -3 tools\suite.py`, push, CI verde; revisione di un altro modello sull'intero blocco.
   - [x] Revisione di agy (Hydrogen xhigh, sola lettura) il 2026-12-24: nessun modo di perdere dati, un punto medio e quattro bassi. Corretti: se il
     disco si riempie a metà il messaggio non dà più una cifra falsa; i file di lavoro che non si potevano cancellare vanno via all'avvio dopo; lo
     spazio si conta sul database col suo `-wal`; la registrazione è esplicita. Lasciato: se l'aggiornamento fallisce mentre l'app è in secondo
     piano, tornandoci si legge quell'errore, ed è vero.
   - [x] Seconda revisione, con Opus di agy, lo stesso giorno: niente di grave, quattro punti bassi, tutti veri. Corretti due: un database pieno ma
     senza la storia delle migrazioni veniva preso per nuovo e rifatto da capo (DSK-160), e il blocco si alzava da solo se il telefono si addormentava
     mentre controllava la passphrase (TEL5-39). Il terzo era un commento impreciso. Lasciato: se l'app muore nei pochi millisecondi fra la copia di
     riserva e lo scambio, le due copie tenute sono dello stesso database e si perde quella di due aggiornamenti fa.
   - [x] Provato con l'app vera su Windows il 2026-12-24 (cartella di prova, dati finti, da schema 2.21): processo ucciso dopo 0, 60, 150 e 300 ms
     dall'inizio dell'aggiornamento, quattro volte su quattro il database era quello di prima e l'app si è riaperta in meno di 3 s con tutto dentro,
     una copia fra i backup e nessun avanzo. Anche due primi avvii uccisi a metà ripartono da capo.
2. **Sul Galaxy**, con dati di prova: si ripristina il backup vecchio (`…-1525.recbak`, schema 2.21), così l'avvio dopo deve aggiornare davvero, e lo si
   interrompe apposta a metà. Poi la misura dell'avvio, prima e dopo.
   - [x] 2026-12-24, senza bisogno del ripristino: il database del telefono era ancora allo schema 2.21. Installato `ba6cd1fb` sopra la versione di
     prima, l'app è stata fermata 42 ms dopo l'inizio dell'aggiornamento; riaperta, ha aggiornato in 0,6 s e la Home aveva le cinque abitudini.
     Resta la misura dell'avvio.
3. DSK-157 è `verified-fixed`.

## Fuori da qui

DSK-158 (un ripristino interrotto fra due spostamenti, su Windows) si corregge a parte: stessa famiglia, altro codice. Fatto la sera del
2026-12-24, con DSK-159 (una versione vecchia che apre dati più nuovi).
