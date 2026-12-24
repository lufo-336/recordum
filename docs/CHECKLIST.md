# Checklist a schermo dell'autore

> Tutto ciò che solo una persona davanti allo schermo può verificare, in un file solo (prima era sparso nella
> ROADMAP). Le voci sono quelle scritte dalle onde, **non riscritte**: l'ordine delle sezioni dice la priorità.
> Si spunta qui; un difetto trovato va nel tracker (`docs/phase-4-issues.md`).
>
> **Finché la sezione 1 non è fatta, la voce Recordum del menu apre la cartella dati vera: non avviarla.**
> Le sezioni 3–5 si guardano sulla versione che si userà: "Giornata", il telefono e il desktop v1.0 (sezione 6) sono già dentro. Dove una voce e
> la sezione 6 non concordano, vale la sezione 6.

## 1. Prima dei dati veri — F2d-1, su una COPIA della cartella dati (`--data-dir`)

  - [ ] (Ruling 6) **primo avvio su una COPIA della cartella dati vera** (`--data-dir`, mai l'originale): le foto esistenti
    entrano nel DB, `attachments/` non ha più file, le voci vecchie mostrano le loro foto; **cronometrare il primo avvio**;
    backup e ripristino della copia; `ls -lR` della cartella non mostra nessuna immagine;
  - [ ] nota veloce dal diario del Cibo e da un diario normale;
  - [ ] `#` con suggerimenti (mostrati come `#nome`) e «Crea «#…»»; scegliere un suggerimento con un **vero clic del MOUSE**
    lo inserisce (nei test c'è solo un tap sintetico);
  - [ ] la riga Tag (provare un nome con spazi: rifiutato);
  - [ ] una foto dal telefono esce dritta e ridimensionata; un HEIC è rifiutato con un messaggio che nomina il file; un
    panorama molto grande o una foto da 200 MP dà il messaggio «troppi pixel»;
  - [ ] una voce di sole foto, poi modificarne solo i tag;
  - [ ] modifica con una foto tolta, poi Annulla;
  - [ ] le tre scelte D10 in «Dati e backup»;
  - [ ] l'ora delle voci è l'ora locale;
  - [ ] nessuna immagine leggibile nella cartella dati;

## 2. Prima dei dati veri — F2c su GNOME (portachiavi, backup, ripristino)

- **Checklist a schermo dell'autore** (GNOME per tutte; Windows per F1; la lista D7 è nel piano F1): F1 (finestra, tab,
  trascinamento, barra di sistema); F2a (i quattro tipi dalla colonna "Oggi" e dal quick-add, "ieri" vicino al reset, timer
  dopo riavvio, separatore decimale, chiaro e scuro, rinomina e cancellazione); F2b (creare da tutti e otto i template e dal
  builder, configurare ogni sezione, finestra stretta, **W2V-16** e **W2V-18**); **F2c su GNOME**: (1) primo avvio con
  "Ricorda su questo dispositivo"; (2) riavvio senza passphrase; (3) Seahorse mostra le due voci "Recordum …" con
  l'etichetta giusta; (4) "Dimentica su questo dispositivo" e riavvio con la passphrase; (5) backup automatico acceso con la sua
  passphrase, e spento (con l'avviso nella pagina) se la si cancella in Seahorse; "Sfoglia…" apre il selettore di
  cartella del sistema e "Salva" dice l'esito; con Seahorse bloccato e il prompt annullato la pagina dice "portachiavi non
  raggiungibile" e il backup automatico resta acceso; nello storico "Apri cartella" apre il file manager ed "Elimina" toglie la riga; (6) "Backup ora" e "Ripristina…" dalle
  Impostazioni; (7) un `.recbak` della VM Windows ripristinato su Linux; (8) `ls -l` della cartella dati: i tre file
  del database sono 0600.

## 3. Onda 3a — selettore dei modelli e creatore (GNOME, in italiano e in inglese dove detto)

  - [ ] il selettore: "Da zero" e "Gruppo vuoto"; la ricerca in italiano ("sonno", "umore", "diario", con e senza accenti) e in
    inglese; frecce e Invio fra le schede; un doppio clic su "Usa questo modello" crea **una** abitudine;
  - [ ] **"I tuoi modelli"**: Rinomina ed Elimina dal ⋮ col mouse e con la tastiera — **Invio su Rinomina o Elimina agisce sul
    menu e non esegue mai "Usa"** (UX3A-4, in headless non si prova);
  - [ ] il creatore da **ciascuno degli otto modelli** con "Personalizza…": nome, campi, serie, scale e unità in italiano,
    l'anteprima a destra, "Crea abitudine"; poi "Personalizza…" e Annulla: nessuna abitudine né modello;
  - [ ] il creatore da zero: le quattro tessere (spente con la ragione), unità e scala nuove, Avanzate, "Salva come modello"
    con "Salvato ✓", la finestra stretta con l'anteprima sotto;
  - [ ] Configura di uno stato: le etichette della scala come elenco di campi; cambiare scala: le etichette
    nuove nella lingua di adesso, le stesse in Configura e in testa alla schermata (UX3A-2);
  - [ ] cambiare lingua dopo aver creato: l'abitudine resta nella lingua di quando è nata; chiaro e scuro.

## 4. F2d-2 — editor del diario della sera (GNOME; gesto Diario)

  - [ ] diario della sera con un titolo, un elenco (Invio che continua, Invio su voce vuota che chiude), una citazione,
    Ctrl+B e Ctrl+I con e senza selezione;
  - [ ] `#` con la tastiera (frecce, Invio che sceglie senza andare a capo) e con un **vero clic del mouse**;
  - [ ] "Inserisci immagine…": la miniatura appare nel testo fuori dalla riga del cursore; scrivere a lungo: la colonna segue
    il cursore;
  - [ ] Salva, poi rilettura dalla Cronologia: chip dei tag e "[foto]";
  - [ ] Modifica di una voce, Annulla (torna la bozza di prima); Modifica con cambi, poi un'altra voce o un altro giorno: chiede;
  - [ ] chiudere la finestra a metà frase e riaprire: la bozza torna; `kill -9` a metà frase (anche durante una Modifica) e
    riaprire: torna anche la modifica;
  - [ ] ieri dal calendario: le voci di ieri rese con le immagini; una voce nuova scritta lì va su ieri;
  - [ ] chiaro e scuro;
  - [ ] **export** di una voce con un'immagine: il Markdown aperto in Obsidian mostra le immagini, la pagina web ha l'immagine al
    suo posto;

## 5. Telefono — dalla sonda del 2026-11-10 (`docs/design/2026-11-10-android-probe.md`)

  - [x] il database cifrato si apre sul Galaxy S21; la Home si disegna;
  - [x] l'editor del diario con la correzione automatica: **non regge** (il diario del telefono usa un campo di testo);
  - [ ] da rifare a ogni onda del telefono: tempo dall'icona alla Home, tastiera, fotocamera, impronta.

**Backup automatico** (TEL5-26; Task 7 di `docs/superpowers/plans/2026-12-23-backup-automatico-telefono.md`). Prima di aggiornare
l'app: «Backup ora» sul telefono in un file nuovo (serve anche dopo: è di versione 1), e una copia della chiave di firma (`.jks` e
password) fuori dal PC.

  - [x] scelti i due file su Drive e impostata la passphrase, riavviato il telefono, «Prova adesso» riesce ancora (2026-12-24: 2,2 s, il
    file arriva sul PC in pochi secondi e si apre);
  - [x] «Prova adesso» due volte: su Drive due file con ore diverse (2026-12-24: 330 KB, 1,4 s e 0,9 s, memoria da 357 a 436 MB);
  - [x] uno dei due, preso da Drive, si apre sul PC in una cartella di prova (`--data-dir`): stesse abitudini, note e foto (2026-12-24: 5
    abitudini, 15 registrazioni, 5 note, 1 foto; ripristinato col codice dell'app, poi aperto con l'app. Al primo tentativo «passphrase
    errata»: TEL5-33);
  - [x] usciti dalla pagina durante «Prova adesso», l'app resta aperta e il backup compare in cronologia (2026-12-24);
  - [x] senza rete la pagina dice la verità (2026-12-24: riesce in 0,8 s e il file resta sul telefono; tornata la rete non è partito da solo in
    quasi 8 minuti, è partito insieme al backup dopo. Con la modalità aereo il Wi-Fi può restare acceso: va spento anche quello);
  - [x] con uno dei due file cancellato da Drive la pagina dice la verità (2026-12-24: messo nel cestino quello da riscrivere, l'avviso dice
    che non riesce a scrivere in uno dei due file e che cosa fare; quello buono non è stato toccato);
  - [x] rimesso a posto il file, «Prova adesso» riesce di nuovo e l'avviso sparisce (2026-12-24);
  - [x] col blocco immediato acceso, il secondo selettore si apre lo stesso e la scelta riesce (2026-12-24, ma al ritorno l'impronta non
    veniva richiesta: TEL5-34, corretto e riprovato);
  - [ ] il giorno dopo il backup è partito da solo: **è il primo giorno delle quattro settimane**.

**Aggiornamento dei dati** (DSK-157, `docs/superpowers/plans/2026-12-24-aggiornamento-sicuro.md`). Serve un database di uno schema prima: quello che
c'è adesso sul telefono, o il backup fatto prima di aggiornare l'app.

  - [ ] alla prima apertura si legge «Aggiorno i tuoi dati», poi la Home con le abitudini di prima;
  - [x] chiusa l'app a metà dell'aggiornamento, quella dopo si apre lo stesso e i dati ci sono (2026-12-24, da 2.21 a 2.23);
  - [ ] negli altri giorni quella scritta non si vede, e l'avvio non è più lento di prima.

**Backup a blocchi** (`.recbak` v2, `docs/superpowers/plans/2026-12-24-backup-a-blocchi.md`): sul telefono cifratura e spazio libero passano da
altre librerie, quindi le prove sul PC non bastano.

  - [x] «Backup ora», poi il ripristino di quel file sul telefono stesso: note, foto e impostazioni ci sono (2026-12-24: una registrazione
    aggiunta dopo il backup è sparita, le 5 note, la foto, il blocco e i file dei backup automatici ci sono, e «Prova adesso» riesce ancora);
  - [ ] quello fatto prima di aggiornare l'app (versione 1) si apre ancora;
  - [x] passphrase sbagliata: lo dice e non cambia niente (2026-12-24);
  - [ ] un file tagliato a metà: un messaggio diverso («la passphrase non c'entra»), e i dati restano quelli di prima;
  - [x] uno del telefono si apre sul PC (2026-12-24, i due automatici e quello fatto a mano);
  - [ ] uno del PC si apre sul telefono;
  - [ ] ripristinato il backup sbagliato, si può tornare ai dati di prima (oggi no: TEL5-38).

**Notifica del timer** (Task 8 di `docs/superpowers/plans/2026-12-04-telefono-onda-5.md`; prima si installa l'app nuova). Sul PC si prova quando
compare e quando sparisce; come si vede e che cosa fa Android, solo qui.

  - [ ] aperta l'app senza timer, nessuna richiesta; avviato il primo timer, Android chiede il permesso delle notifiche;
  - [ ] detto sì, la notifica c'è: nome dell'abitudine, cronometro uguale a quello dell'app, nessun suono;
  - [ ] a schermo bloccato si vede; coi contenuti delicati nascosti dice solo «Un timer è in corso»;
  - [ ] in pausa il tempo si ferma, ripreso riparte da lì; due timer, due notifiche; fermato il timer, la sua sparisce;
  - [ ] chiusa l'app dalle recenti, la notifica resta e il tempo va avanti; toccandola si apre quell'abitudine, dopo l'impronta se serve;
  - [ ] riavviato il telefono, torna appena si apre Recordum;
  - [ ] detto no al permesso, il timer funziona lo stesso e la domanda non torna.

**Tastiera e pagina dei backup** (TEL5-4, TEL5-32; stessa app nuova):

  - [ ] toccato un campo in fondo a una pagina lunga (Configura) o a un foglio (Aggiungi sessione, la nota), resta sopra la tastiera;
  - [ ] in una nota lunga, toccato un punto a metà, si continua a vedere la riga in cui si scrive;
  - [ ] rientrati nell'app su «Dati e backup» quando un backup è dovuto, la riga nuova compare da sola nella cronologia.

## 6. Desktop verso la v1.0 — su Windows **e** su Linux (branch `desktop-v1`)

Tutto ciò che segue è provato nei test e nell'app sul Mac. Su Windows il 2026-12-24 un programma ha aperto l'app vera e fatto le strade
principali (schermate, backup e ripristino, export): manca chi la guarda. Su Linux non l'ha ancora aperta nessuno. Si fa in una cartella
di prova (`--data-dir <cartella>`, con `--seed-demo` per i dati finti), **mai sui dati veri**. Le schermate di confronto sono i PNG
headless negli artefatti della CI. Sul PC Windows c'è un'anteprima già pronta, nella cartella `recordum-anteprima` accanto al
repository: si apre dai suoi due collegamenti, senza installare niente. Altrove: `git switch telefono-backup`, `git pull`, poi
`dotnet run --project src/Recordum.Desktop -- --data-dir <cartella> --seed-demo` (senza `--seed-demo` e con una cartella nuova per la
prima volta da principiante). Prima di ripristinare sul telefono un backup fatto da questa versione, aggiornare l'app del
telefono: lo schema dati è 2.23.

**Prima volta, da principiante** (cartella vuota)

  - [ ] dalla finestra vuota alla prima registrazione senza leggere istruzioni: dove ci si ferma, è un difetto;
  - [ ] creare da "Acqua" (litri al giorno), un allenamento a serie, un contatore "Sessioni con durata", un diario, un'astinenza;
  - [ ] un gruppo nuovo e vuoto offre "Aggiungi un'abitudine"; crearne una da lì;
  - [ ] "Giorni del mese": non si salva finché non se ne spunta almeno uno, e lo dice;
  - [ ] Esc ed "Annulla" nel creatore a metà: Esc chiede, "Annulla" no.

**Schermata dell'abitudine**

  - [ ] finestra stretta, fino alla misura minima con l'elenco largo, con tre campi (una scala, un tempo col cronometro acceso) e un
    nome lungo: niente esce, "Salva" si vede sempre;
  - [ ] registrare per un altro giorno: la riga dice "aggiunta dopo" e passandoci sopra spiega perché i giorni di fila non cambiano;
  - [ ] scrivere valori senza registrarli, cambiare giorno e tornare: ci sono ancora;
  - [ ] lasciare l'app aperta a cavallo dell'inizio della giornata: "Oggi" passa da solo al giorno nuovo;
  - [ ] Cronologia, Anno: frecce da tastiera, il giorno scelto resta in vista; Dettaglio: i grafici si leggono in chiaro e in scuro;
  - [ ] Statistiche (Ctrl+4): un grafico con due abitudini di unità diversa, poi modificarlo ed eliminarlo.

**Configura**

  - [ ] obiettivo di un'abitudine: metterlo, cambiarlo, toglierlo; obiettivo di un gruppo: scegliere quali e "Almeno 2";
  - [ ] togliere un campo già usato: la conferma dice che cosa se ne va;
  - [ ] un'unità propria: crearla, correggerne il nome, provare un nome che c'è già;
  - [ ] creare un tag; inizio della giornata scritto "5", "5.30", "05:30"; timer a cronometro e a intervalli;
  - [ ] "Salva come modello" in fondo a Configura, su un gruppo e su un'abitudine, poi "Usa" e "Personalizza…".

**Home e schede**

  - [ ] cercare il nome di un'abitudine che sta in un gruppo chiuso; Invio la apre, ↓ passa all'elenco;
  - [ ] tasto destro su una riga e su un gruppo, anche nel vuoto accanto al nome: il menu si apre lì, la riga resta segnata e
    l'abitudine non si apre; tasto Menu e Maiusc+F10 sulla riga scelta;
  - [ ] due schede aperte: registrare in una non cambia quella davanti; chiuderla mostra quella accanto;
  - [ ] archiviare, cestinare e ripristinare l'abitudine che si sta guardando;
  - [ ] archiviare e poi cestinare un gruppo: in Archivio e nel Cestino c'è con le sue abitudini, il pulsante sulla riga lo riporta in Home;
    nel Cestino "Elimina definitivamente" e Canc chiedono prima (provarlo su un gruppo di prova).

**Diario**

  - [ ] colonna → tutta finestra → schermo intero (F11) e ritorno con Esc, a metà frase: il testo resta; su due schermi e con la
    barra di sistema nascosta;
  - [ ] a schermo intero il mouse in alto fa comparire testa e barra; Ctrl+Maiusc+B; tasto destro: Taglia, Copia, Incolla;
  - [ ] chiudere la finestra a metà frase e riaprire; Versioni di una nota con l'ora giusta.

**"Unisci"** (due computer, o due `--data-dir` sullo stesso; una cartella in comune, meglio quella vera del cloud)

  - [ ] sul primo, con dati: cartella, frase, "Comincia da questo dispositivo"; nella cartella compare il suo file;
  - [ ] sul secondo, vuoto: stessa cartella e stessa frase, e la Home si riempie da sola;
  - [ ] su uno dei due rinominare, registrare e cestinare con l'altro aperto: entro cinque minuti, o con "Unisci ora", si vede anche lì;
  - [ ] un terzo con dati suoi: "Parti dai dati degli altri", e il backup di prima si riapre con la frase dell'unione;
  - [ ] cartella tolta di mezzo, frase diversa, computer in stand-by: lo stato lo dice e niente si perde.

**Impostazioni, backup, export**

  - [ ] ogni categoria; cambiare lingua, formato e inizio della giornata; Sicurezza: ogni modo di aprire l'app (DPAPI su Windows,
    portachiavi su Linux, anche bloccato);
  - [ ] backup, "Prova adesso", eliminazione dallo storico; ripristino con una passphrase sbagliata, una corta e quella giusta;
  - [ ] esportare un'abitudine, un gruppo e tutto: aprire il CSV in Excel e in LibreOffice in italiano, il PDF e la pagina web con
    le foto.

**Tastiera, lettore di schermo, aspetto**

  - [ ] Narratore (Windows) e Orca (Linux) su Home, schermata dell'abitudine, mappa dell'anno, grafici, creatore: ogni comando ha un
    nome e i giorni si leggono a parole;
  - [ ] il tasto decimale del tastierino nelle caselle di registrazione e nell'obiettivo;
  - [ ] ingrandimento al 125% e al 150%; chiaro e scuro, anche dentro menu, tendine e calendari; inglese e italiano.
