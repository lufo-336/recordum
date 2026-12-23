# Desktop verso la v1.0 — le scelte fatte e le cose rimandate

> Piano: [`2026-12-22-desktop-v1.md`](2026-12-22-desktop-v1.md). Mentre lo eseguiva (22–23 dicembre 2026) Claude ha deciso da solo
> tutto quello che spec e piano lasciavano aperto. Qui ci sono **tutte** quelle scelte: che cosa, perché, e che cosa costa se è
> sbagliata. Per cambiarne una basta dire il numero («cambia la S42»). I difetti trovati e corretti stanno nel tracker
> ([`docs/phase-4-issues.md`](../../phase-4-issues.md), sezione `DSK-*`), non qui.

## Quelle che si incontrano subito

- **S68** — oggi non spezza i giorni di fila finché non è finito.
- **S157** — la prima settimana chiede solo la sua parte.
- **S144** — l'obiettivo di un gruppo: «almeno 2 di 3», e nei giorni più leggeri bastano le previste.
- **S129** — togliere un campo usato cancella i suoi valori, con una conferma.
- **S179** — le unità proprie si correggono ma non si cancellano.
- **S120** — AI, richiesta automatica, conto alla rovescia e cambio della passphrase non si vedono finché non ci sono.
- **S126** — «Avanzate» non c'è più, né in Configura né nel creatore.
- **S174** — un diario non ha il campo «Tempo».
- **S118** — un modello di gruppo non porta archiviate, obiettivi fra due date, etichette e promemoria.
- **S136** — schema 2.22/2.23: il telefono va aggiornato prima di ripristinarci un backup del computer.
- **S138** — date, ore e CSV nel formato del paese.
- **S171** — l'elenco della Home segue la scheda che si guarda, e cercare apre i gruppi.
- **S189** — «ogni X giorni» si conta dal primo giorno registrato, non da quando si è creata l'abitudine.
- **S190** — un'astinenza non ha «Campi» né «Timer».

## Tutte, per parte (223)

### Impostazioni a categorie (Task 1)

- **S1** · Plugin e AI non stanno nell'elenco delle categorie — non hanno ancora niente da mostrare e il piano dice «niente in arrivo» — se sbagliato: una riga in SettingsCategories.
- **S2** · SettingsPageFactory.Create prende il ViewModel della pagina, non la SettingsCategory — la vista dipende dal contenuto (Sicurezza computer/telefono) — costo nullo.
- **S3** · Le Impostazioni del telefono aprono anche Generale, Diario e foto, Informazioni — stesse pagine, stessa fabbrica — se sbagliato: IsEnabled per testa.
- **S4** · La conferma con la passphrase sul computer sta dentro la pagina, non in una finestra sopra — si vede cosa si conferma — costo: una vista.
- **S5** · La riga «chiave ricordata su questo dispositivo / Dimentica» esce da Dati e backup: la stessa cosa si fa in Sicurezza › Apertura scegliendo «Passphrase ogni volta» — se sbagliato: rimettere la riga.
- **S6** · Evento app.day_start.changed — cambiare l'inizio della giornata aggiorna subito Home e schermata abitudine, tranne mentre si scrive — senza, «Oggi» restava quello vecchio fino al riavvio.
- **S7** · ShortcutList è obbligatoria e il telefono registra ShortcutList.None — la guardia PhoneShellServicesTests vuole ogni astrazione dichiarata per testa — costo nullo.
- **S8** · Nelle pagine Impostazioni sul telefono ogni comando è alto almeno 44 px — le pagine sono quelle del computer — costo nullo.

### Backup e ripristino (Task 2)

- **S9** · ShowAutoBackupPassphraseAsync(bool replacesOne) — la finestrella dice che i backup già fatti si aprono con quella di prima — costo nullo.
- **S10** · ShowBackupAsync torna il percorso salvato (string?) — la pagina dice dove è finito il backup — costo nullo.
- **S11** · L'anteprima non mostra la versione dell'app (i backup vecchi portano «3.10.0», mai esistita), aggiunge le foto e legge la dimensione dal file (nel manifest è sempre 0) — se sbagliato: una riga in Describe.
- **S12** · RunNowAsync nello scheduler e chiave locale backup.auto.last_error — «Prova adesso» deve girare anche se non è ora, e un automatico fallito deve lasciare un segno — costo: una chiave in SyncCatalog.
- **S13** · Il backup si scrive in un file .part e poi si sposta — un backup fallito sopra uno buono lo cancellava — costo nullo.
- **S14** · Una destinazione scritta a mano non sovrascrive mai un file e prende l'estensione .recbak — chi vuole sovrascrivere passa da «Sfoglia…», che chiede conferma — se sbagliato: togliere la guardia.
- **S15** · Il suggerimento sulla passphrase parla solo di lunghezza, niente «Forte» — contare i caratteri non misura la forza — costo nullo.
- **S16** · Numeri come testo, vuoto o fuori limite torna al valore valido uscendo dal campo; la correzione (ShowWhatWasUnderstood) vale per tutte le pagine Impostazioni — costo nullo.
- **S17** · Se il file di un backup non si cancella la riga resta e lo dice — prima spariva la riga e restava il file — costo nullo.
- **S18** · Scegliere un'altra cartella toglie l'avviso della vecchia — risponde all'avviso — costo nullo.
- **S19** · «Prova adesso» invece di «Fai adesso un backup automatico» — nella riga c'è già la spiegazione — costo nullo.
- **S20** · Nel ripristino una sola azione principale per volta; a cose fatte la finestra resta e lo dice, solo sul computer (Android riapre l'app da solo) — costo nullo.
- **S21** · I manifest portano la versione vera dell'app — costo nullo.
- **S22** · I token di interruttore acceso e campi disattivati passano ai nostri colori in tutta l'app — in scuro il pomello era 1,26:1 — costo nullo.

### Export (Task 3)

- **S23** · Prima del dialogo si rifà il contenuto dei documenti — letti i formatter: esce solo il primo valore di ogni registrazione (i kg di una serie si perdono), le date sono UTC, le note ignorano periodo e giorno, le parole sono inglesi fisse; il criterio della v1.0 è «export leggibili» — costo: Contracts/Data/ExportEngine toccati oltre ai file del piano.
- **S24** · ExportModel resta il dato grezzo (JSON) e porta in più Reading, le stesse cose già scritte nella lingua dell'app, costruite da Presentation; PDF, HTML, Markdown e CSV la impaginano senza parole proprie — le parole stanno in .resx, i plugin non vedono Strings — se sbagliato: un campo opzionale da togliere.
- **S25** · Il CSV segue il paese (separatore e decimali della cultura, BOM UTF-8, una riga per misura); il JSON resta invariante con format/version — Excel italiano apre in una colonna sola un CSV con le virgole e legge 7.5 come 7 maggio — se sbagliato: due righe nel builder.
- **S26** · Si esporta anche un gruppo (ExportSubject.Group, sottoalbero in ordine) — «il PDF da portare al medico» è sintomi+farmaci+sonno insieme — costo nullo.
- **S27** · I modelli di export (ExportTemplate) non compaiono nella finestra — i quattro ufficiali hanno un layout a blocchi che nessuno legge, sceglierli non cambia niente — se sbagliato: un selettore.
- **S28** · DurationFormat prende giorni, anni e «appena ora» da Strings — in inglese l'app diceva «21g 6:14:09» — costo nullo.
- **S29** · Il motore di export lo referenzia solo Recordum.Desktop (QuestPDF non va su Android) e la licenza di QuestPDF si imposta alla prima scrittura di un PDF, non all'avvio — costo nullo.
- **S30** · La mappa dell'export copre solo il periodo scelto (colonne = settimane del periodo, al massimo 53) — un export di 30 giorni non deve portare con sé l'anno — costo nullo.
- **S31** · Intensità dei giorni in DayIntensity (Core), la regola del calendario — un livello 0 su una scala («nessun dolore») è una registrazione e si vede — costo nullo.
- **S32** · Esportare un gruppo lascia fuori le archiviate, «tutto» le comprende e lo dice — costo nullo.
- **S33** · I documenti vanno dal più vecchio al più nuovo, le date nell'ordine del paese (dal modello di data lunga del sistema), i titoli non restano mai soli in fondo a una pagina, le tabelle strette si affiancano — un documento si legge come una storia, non come la Cronologia dell'app — costo se sbagliato: basso, una riga d'ordinamento.
- **S34** · La percentuale dell'obiettivo nel documento si misura sulla finestra dell'obiettivo (GoalWindow, condivisa con la scheda dell'app), non sul periodo esportato — altrimenti «30 giorni» cambiava il risultato di un obiettivo mensile — costo: basso.
- **S35** · CSV con data ISO, numeri nel formato del paese, un apostrofo davanti ai testi che un foglio di calcolo prenderebbe per formula; un tocco di contatore vale 1 («Volte») — così si somma e non esegue niente — costo: medio per chi leggesse il CSV con un programma suo (per quello c'è il JSON).
- **S36** · Nelle cifre i chili e le scale si leggono (media, minimo–massimo), le unità che si accumulano si sommano, un'unità inventata mostra somma e media — sommare i pesi del corpo non dice niente — costo: basso.
- **S37** · Togliendo «Note e diario» escono anche le note scritte dentro le registrazioni, e senza note niente foto — chi le toglie lo fa per non farle leggere — costo: basso.
- **S38** · Che cosa offre ogni formato: PDF e HTML tutto; Markdown senza mappa; CSV e JSON solo «Note e diario» (i valori ci sono sempre) — il brief dice di nascondere ciò che un formato ignora — costo: basso.
- **S39** · La mappa del documento è disegnata in SVG nel colore dell'abitudine (via il PNG verde e SkiaSharp dal renderer), non compare sotto le tre settimane e senza legenda per fatto/non fatto — costo: basso.
- **S40** · Source Serif 4 incorporato nel motore di export (circa 900 KB) per il testo dell'utente, come nell'app; pagina web con una regola che le vieta la rete — costo: peso dell'installazione.
- **S41** · `ExportFolder` sostituito da `ExportFileWriter`: si scrive una bozza accanto alla destinazione, poi la si sposta; una cartella che esiste già non si tocca mai — la vecchia svuotava la cartella scelta — costo se sbagliato: alto (dati dell'utente), per questo provato per mutazione.
- **S42** · Nome proposto «Abitudine AAAA-MM-GG.ext» o «Recordum AAAA-MM-GG.ext», data del calendario, estensione aggiunta se manca e mai sopra un file non concordato con la finestra di sistema — costo: basso.
- **S43** · La finestra resta aperta dopo aver salvato («Salvato in … (peso)», «Apri cartella») e dice «Il file non è cifrato»; un documento senza niente dentro non si offre — costo: basso.
- **S44** · Il periodo parte dall'inizio della giornata dell'abitudine, dell'app per «tutto»; se la cronologia degli export non si scrive, l'export è riuscito lo stesso — costo: basso.
- **S45** · Sul telefono la riga «Esporta tutto» non c'è (`IExportDialogLauncher.IsAvailable`), i segnaposto restano solo lì — l'APK non porta i motori — costo: basso, si accende registrando i servizi veri.
- **S46** · `FirstPartyEnginesStep` cattura il guasto di un motore e lo scrive nel registro; l'app parte, la finestra di export dice che il motore manca — costo: basso.
- **S47** · `CrashLoggerProvider` porta nel registro gli avvisi e gli errori dei servizi (prima `AddLogging()` non aveva nessun fornitore e si perdevano tutti: backup automatico, unione, export) — costo: qualche riga in più nel registro.
- **S48** · La percentuale «30 giorni» della testa (abitudine e gruppo) usa `ScheduleAdherence`: «3 volte a settimana» rispettato è 100% e non 43%, e la giornata di oggi pesa solo quando è fatta — è la stessa cifra del documento — costo: cambia un numero che l'autore vede ogni giorno.
- **S49** · `SessionDurationText` rilegge «1d 2h» come «1g 2h»: con le lettere dei giorni nella lingua dell'app il foglio della sessione in inglese mostrava una durata che poi rifiutava — costo: nessuno.
- **S50** · Il menu ⋯ della testa ha per ora la sola voce «Esporta…»; `ExportLibraryCommand` tolto da MainWindowViewModel (resto del menu WPF) — costo: basso.

### Grafici del Dettaglio e giorni di fila (Task 4)

- **S51** · Un solo servizio dà le serie di dati (`IHabitSeriesQueryService`, per giorno) e la composizione dei grafici sta in Presentation (`ChartComposer`), non nel servizio dati come nella WPF — Dettaglio e Statistiche dicono gli stessi numeri e le parole restano in .resx — costo se sbagliato: basso.
- **S52** · Contratto dei grafici riscritto senza colori del tema dentro (`ChartRenderModel` con assi, valori già scritti, riassunto) e con `IChartView` per aggiornarsi senza rifarsi — il vecchio portava una fotografia del tema e non aveva nessun disegnatore — costo: basso, nessun plugin esterno lo usa ancora.
- **S53** · Le viste trovano il disegnatore nel registro dei plugin che la finestra dà ai suoi figli (`ChartHost.Registry`, proprietà ereditata) — il piano vuole passare dal registro, e un servizio statico non si prova — costo: nullo.
- **S54** · Quarto periodo «Tutto» oltre a 30 giorni, 90 giorni, un anno — chi registra da due anni non vedeva l'inizio — costo: nullo.
- **S55** · I giorni fatti si contano a settimane intere (a mesi oltre i due anni) — barre alte 0 o 1 non dicono niente — costo: basso.
- **S56** · «I periodi più lunghi» a barre, quello in corso a colore pieno, al posto della linea dei periodi — la linea non dava né date né lunghezze — costo: basso.
- **S57** · La mappa dell'anno non sta nel Dettaglio — c'è già in Cronologia — costo: nullo.
- **S58** · L'ora di una sessione è quella dell'inizio, anche se aggiunta dopo — «A che ora» deve dire quando la fai, non quando la scrivi — costo: basso.
- **S59** · Nell'andamento di un allenamento il carico è il più alto del giorno e un livello su una scala è la media; più misure che non si ripetono (una corsa) contano «Volte», non «Serie» — sommare i chili o i livelli non dice niente — costo: basso.
- **S60** · Un'unità inventata dall'utente offre sia la somma sia la media — non si sa se si accumula — costo: una voce in più.
- **S61** · Il tempo di una sessione ripiega sul primo campo a secondi dell'abitudine quando non c'è la durata del cronometro — la testa fa già così — costo: basso.
- **S62** · Il Dettaglio legge i dati solo quando la colonna è aperta — l'apertura di un'abitudine non deve pagarlo — costo: nullo.
- **S63** · Le Statistiche fanno un riquadro per unità di misura e scrivono i numeri sotto al posto della legenda — due unità sullo stesso asse mentono — costo: basso.
- **S64** · Le misure scelte di un grafico stanno nel JSON della configurazione (`ChartConfig.Measures`), non in una colonna nuova — nessuna migrazione e viaggia con l'unione — costo: basso.
- **S65** · Nome e colore di una serie si salvano solo se l'utente li tocca; una serie la cui abitudine è nel cestino resta e lo dice — così seguono l'abitudine — costo: basso.
- **S66** · Tutte le caselle dell'app (a discesa, date, ore) hanno la cornice dei campi di testo — le discese avevano il bordo nero del tema di serie — costo: nullo.
- **S67** · «In quali giorni» e l'asse delle ore che parte dall'inizio della giornata non si fanno — non servono alla 1.0 — costo: nullo.
- **S68** · Il motore dei giorni di fila considera oggi ancora aperto e il periodo in corso finisce solo con un giorno perso davvero — trovato cercando le settimane: finché l'abitudine di oggi non era fatta la testa, la Home e l'export dicevano 0, e a chi si allena lun/mer/ven 0 anche la domenica; a settimane 0 per cinque giorni su sette — costo se sbagliato: medio, è la cifra più guardata (5 test sul motore vero).
- **S69** · Contando le settimane, quella in corso vale appena raggiunge il numero che chiede — come il giorno, che vale appena è fatto — costo: basso.
- **S70** · La testa dice «settimane di fila» quando conta settimane; le «serie» di un allenamento si contano una per una anche se stanno in una registrazione sola; più misure senza ripetizioni dicono «volte» — la cifra e la parola devono essere la stessa cosa — costo: basso.
- **S71** · I documenti esportati e i grafici chiedono alla stessa regola che cosa vuol dire sommare una misura (`MeasureRules`) — due copie si allontanano — costo: nullo.

### Statistiche (Task 5)

- **S72** · Il modulo chiede prima «Che cosa mostrare», poi tipo, periodo, raggruppamento e nome — chi apre pensa alle abitudini, il nome lo propone l'app — costo se sbagliato: basso (ordine di blocchi in una vista).
- **S73** · Sotto il titolo c'è il periodo vero scritto per esteso («29 set – 28 ott 2026, giorno per giorno»), non «30 giorni» — un grafico guardato domani deve dire di che giorni parla — costo: basso.
- **S74** · Il nome di una linea sta dietro la matita e richiudere la matita toglie il nome scritto a mano — quasi nessuno rinomina una linea; il nome automatico dice abitudine e misura — costo: basso.
- **S75** · Abitudini con unità diverse stanno in riquadri sovrapposti con gli stessi giorni in colonna, mai due assi nello stesso disegno — due scale sovrapposte fanno vedere rapporti che non esistono — costo: medio (è la forma del grafico).
- **S76** · La torta dice le quote nell'elenco sotto («50% · in tutto 11 volte»), non sulle fette — su una fetta stretta la scritta non ci sta — costo: basso.
- **S77** · La misura di una linea si legge per posizione salvata (`SortOrder`) e non per indice — eliminata per sempre un'abitudine, le altre prendevano la misura sbagliata — costo: nullo (difetto corretto).
- **S78** · Invio salva solo dal campo del nome ed Esc non chiude il modulo — `IsDefault`/`IsCancel` avrebbero agito anche con il modulo nascosto; perdere un modulo a metà per un tasto è peggio di un clic in più — costo: basso.
- **S79** · Un modulo lasciato a metà resta aperto passando alla Home e tornando — costo: basso.
- **S80** · Con le Statistiche davanti i tasti della Home (Canc, Spazio, F2, frecce, Esc, Ctrl+W) non fanno niente — prima Canc avrebbe messo nel cestino un'abitudine che non si vede — costo: nullo.
- **S81** · Dentro un gruppo «N volte a settimana» è prevista nei giorni in cui è stata fatta e in quelli in cui una volta è andata persa, non tutti i giorni — i «giorni completi di fila» del gruppo non partivano mai — costo: medio (cambia i numeri della testa dei gruppi).
- **S82** · Nel selettore del colore i preferiti si mostrano solo dove si possono salvare — «Aggiungi ai preferiti» nei grafici non faceva niente — costo: nullo.

### Diario a tutta finestra (Task 6)

- **S83** · «Oggi» nella barra esce dalla pagina o dalla colonna a tutta finestra invece di commutare una barra laterale che lì è già nascosta — premuto dal diario deve riportare all'elenco — costo: chi lo usava per togliere la barra mentre era in focus deve premerlo due volte.
- **S84** · Ctrl+1/2/3 mostrano sempre l'elenco, mai lo nascondono — prima, premuti dalla Home, lo chiudevano — costo: nessun tasto chiude più l'elenco (resta il clic su «Oggi»).
- **S85** · Ctrl+F cerca fra le abitudini da ogni punto della Home e riporta l'elenco se è chiuso; dalla pagina del diario non fa niente — l'elenco delle scorciatoie lo prometteva senza condizioni — costo: nella colonna del diario Ctrl+F lascia il testo (la bozza resta).
- **S86** · Una nota veloce non è fra i «diari» della barra e non ha la pagina — è un campo di poche righe — costo: chi tiene il diario a nota veloce vede «Non hai ancora un diario».
- **S87** · «Crea un diario…» parte dal modello ufficiale del diario — evita un modulo vuoto — costo: chi lo vuole diverso cambia i campi nel builder.
- **S88** · «Diario» apre la pagina di oggi, salvo una scrittura a metà su un altro giorno, che resta davanti — non si perde testo né lo si sposta di giorno — costo: può aprirsi su ieri, e il giorno è scritto in testa.
- **S89** · Lo schermo intero finisce cambiando scheda o sezione — è della pagina che si guarda — costo: tornando la pagina è a tutta finestra, serve un altro F11.
- **S90** · La barra dell'editor si ricorda solo per la finestra; a schermo intero parte nascosta ogni volta — §7.5 «solo l'editor» — costo: chi la vuole sempre a schermo intero preme Ctrl+Maiusc+B ogni volta.
- **S91** · A schermo intero il mouse sul bordo alto fa affacciare testa e barra sopra il testo, e scrivendo se ne vanno — senza, col solo mouse non si salverebbe né si uscirebbe — costo: coprono la prima riga finché ci si sta sopra.
- **S92** · #tag nel colore dell'abitudine e titoli in proporzione al testo ovunque si usi l'editor, telefono compreso — il colore dice di chi è il dato (§11) — costo: sul telefono i #tag cambiano colore.
- **S93** · Si dice solo «bozza salvata», mai «salvataggio…» — la scrittura dura pochi ms e lampeggerebbe — costo: un disco lentissimo non si vede (un errore sì, nel piede).
- **S94** · Dopo Salva a schermo intero si torna alla finestra — lì la voce salvata si legge sotto l'editor, sennò il testo sparirebbe e basta — costo: chi scrive più voci di fila preme F11 ogni volta.
- **S95** · Esc è di chi sta sopra (tendina, menu, visore), poi scende di una misura; mentre si scrive nella colonna non la chiude — un Esc di troppo non deve chiudere il testo che si ha davanti — costo: per chiudere la colonna mentre si scrive serve la X.
- **S96** · Allargare la pagina, «Scrivi la voce di oggi», la matita nella Home e «Modifica» mettono il cursore nel testo — sono tutti «voglio scrivere» — costo: nessuno noto.
- **S97** · Il «+» della Home che porta alla schermata apre la Cronologia, dove sta il modulo — con la colonna chiusa non si vedeva dove registrare — costo: riapre una colonna che l'utente aveva chiuso.
- **S98** · Ctrl+Invio salva (diario, nota veloce, voce in modifica) — nel testo Invio va a capo — costo: nessuno.
- **S99** · Su una pagina vuota niente titolo «Voci di questo giorno» né «Ancora niente»; parole, bozza e segnaposto «Scrivi…» anche nella colonna — costo: nessuno.
- **S100** · «Focus» / «Esci» diventano «A tutta finestra» / «Torna alle colonne (Esc)» per tutte le colonne — «Focus» non dice che cosa succede — costo: etichette nuove per chi le conosceva.
- **S101** · La barra della citazione sta nel margine e non rientra il testo — le righe a capo tornano comunque al margine: il TextFormatter di Avalonia 12.1 ignora Indent (misurato) — costo: nel disegno il testo della citazione era un po' rientrato.
- **S102** · Tolti dall'editor il pannello di ricerca di AvaloniaEdit (in inglese, si prendeva Esc) e Ctrl+D (cancellava il paragrafo) — costo: nel testo del diario non si cerca.
- **S103** · La Home larga zero è nascosta davvero — Canc, Spazio e frecce agivano su una riga che non si vedeva — costo: nessuno noto.

### Rifiniture in tutta l'app (Task 7)

- **S104** · Una casella a discesa sola (`ChoiceBox`) per tutta l'app, con guardia sugli axaml; lega il valore con `Value` e non lo cancella mai se manca nell'elenco — aprire Configura riscriveva unità e scala — costo: chi scrive una vista nuova con `<ComboBox` vede un test rosso.
- **S105** · In inglese le serie registrate si chiamano «sets» ovunque, «series» resta ai grafici — era una parola per due cose — costo: nullo.
- **S106** · Ogni PNG dei test controlla anche nomi accessibili e icone centrate — i difetti trovati a occhio tornano da soli — costo: un controllo nuovo senza nome rompe un test che parlava d'altro.
- **S107** · Le scritte che il tema di Avalonia ha in inglese le dice l'app, con una guardia sulle chiavi — costo: una versione nuova di Avalonia può far diventare rossa la guardia.
- **S108** · Menu del tasto destro nel diario; Ctrl+X/Ctrl+C senza selezione non fanno niente, il clic destro fuori dalla selezione sposta il cursore — AvaloniaEdit tagliava la riga intera — costo: chi usava il taglio di riga non l'ha più.
- **S109** · Le scorciatoie nei suggerimenti si scrivono solo dove c'è una tastiera, le frecce delle barre di scorrimento escono dall'albero accessibile — costo: nullo.
- **S110** · «tab» diventa «scheda», «Log rapido» «Registrazione veloce», «metrica» «campo», e «template» è vietato in italiano — glossario — costo: chi conosceva le parole di prima le ritrova cambiate.
- **S111** · La schermata aperta passa da sola al giorno nuovo; restano fermi il giorno scelto a mano, un testo a metà e i valori scritti e non registrati, che nemmeno uno spostamento o un cambio d'inizio giornata cancella — costo: un battito al secondo per scheda aperta.
- **S112** · Eventi `habit.created`, `habit.moved`, `habit.deleted` nel contratto dei plugin; uno spostamento annuncia solo il suo, non anche `habit.updated` — prima nascite, spostamenti e cancellazioni non si annunciavano, e le schede aperte non li seguivano — costo: il contratto pubblico cresce di tre nomi.
- **S113** · La scheda di un'abitudine cestinata si chiude e una scheda la cui abitudine non c'è più non torna al riavvio — costo: ripristinandola dal cestino la scheda va riaperta.
- **S114** · Un'anteprima con valori scritti e non registrati diventa scheda fissa — altrimenti il clic su un'altra abitudine li buttava — costo: qualche scheda in più.
- **S115** · La nota libera si salva anche chiudendo la finestra, e una nota vuota si scarta — costo: nullo.
- **S116** · Esc chiude Impostazioni, selettori e creatore; il creatore chiede prima di buttare un lavoro iniziato, tranne con «Annulla» — «Annulla» dice già di no — costo: chi preme «Annulla» per sbaglio perde la composizione.
- **S117** · Nelle conferme il fuoco parte da «Annulla», quindi Invio non elimina — costo: un tasto in più per chi conferma.
- **S118** · «Salva come modello» vale anche per un gruppo, con tutto quello che contiene (principio 8) — fuori: archiviate, obiettivi fra due date, etichette, promemoria — costo: un modello di gruppo non riporta quelle quattro cose, e non lo dice.
- **S119** · Un modello dell'utente rinominato dà il nome nuovo all'abitudine che ne nasce — costo: nullo.
- **S120** · Sul computer niente dice «in arrivo»: AI, richiesta automatica e cambio della passphrase non si mostrano finché non ci sono — è il criterio di rilascio della ROADMAP, supera la spec del 2026-10-28 — costo: chi li cerca non trova nemmeno la promessa. Sul telefono restano «Cerca» e «Statistiche».
- **S121** · Nella Home «today» può uscire di pochi pixel dalla sua colonna pur di leggersi intero — costo: su nomi di giorno molto lunghi può toccare la colonna dopo.
- **S122** · Senza icona scelta il selettore mostra un «+» — costo: nullo.
- **S123** · In Configura le modalità del timer che non fanno niente (conto alla rovescia, secondi obiettivo, riposo) non si vedono; le configurazioni salvate restano com'erano — un comando senza effetto è un difetto — costo: chi aveva scelto il conto alla rovescia vede «Cronometro».
- **S124** · Accendere il timer dà subito il cronometro; «A intervalli» vale dal primo segmento con un nome e senza segmenti torna cronometro, nel creatore e in Configura — costo: nullo.
- **S125** · Un obiettivo senza traguardo, o a zero, è nessun obiettivo; parte da «Ogni giorno», conta il primo campo che si somma e non si offre alle astinenze — costo: chi lo voleva «da sempre» deve sceglierlo.
- **S126** · Quello che una scelta richiede sta dove la si sceglie, e «Avanzate» sparisce da Configura e dal creatore — era quasi vuoto — supera la spec §6.4 punto 5 — costo: due sezioni più lunghe di qualche riga.
- **S127** · Il periodo dell'obiettivo si sceglie anche nel creatore (supera il Ruling 7 dell'onda 3a); le due date restano a Configura — nasceva sempre «da sempre» — costo: una casella in più nel creatore.
- **S128** · L'obiettivo di un gruppo conta i giorni completi e non offre «ogni giorno» — prima restava a 0 qualunque cosa si facesse — costo: se l'autore lo intendeva come somma delle registrazioni il numero va cambiato. *(Superata dalla S146.)*
- **S129** · Togliere un campo già usato chiede conferma e cancella i suoi valori, i suoi obiettivi (anche chiusi) e le sue righe nei grafici; le registrazioni restano — prima falliva — costo: non si annulla, e la conferma lo dice.
- **S130** · Rinominare un'abitudine rinomina l'obiettivo che porta il suo nome, e il Dettaglio non ripete quel nome — costo: chi aveva scritto apposta lo stesso nome lo vede cambiare.
- **S131** · I tag si creano anche da Configura con la regola del diario, e quelli di un gruppo stanno in «Chi è» — costo: nullo.
- **S132** · L'errore di una sezione si legge accanto ai suoi campi, in fondo si dice «Non salvato» — costo: nullo.
- **S133** · Le scelte dei giorni di fila dicono quello che succede; «Manuale» è «Non si riparte mai» — costo: nullo.
- **S134** · Una registrazione fatta dopo conta anche nella sua settimana, se si è scelto così, e «Giorni e settimane» non aggiunge un giorno la domenica — due difetti del motore — costo: i giorni di fila di chi usa queste combinazioni possono cambiare numero.
- **S135** · «Nessuna unità» è la prima voce (non per i tempi) e ogni campo ha una casella dell'unità sola — nel creatore erano due e quella nascosta cancellava l'unità dei modelli — costo: nullo.
- **S136** · Il modello «Acqua» conta litri al giorno, con migrazione dei dati e schema 2.22 — era «da sempre» — costo: un backup fatto da questa versione non si ripristina su una precedente, quindi il telefono va aggiornato prima; le abitudini «Acqua» già create non cambiano.
- **S137** · «Registra» senza conto quando il modulo delle serie è vuoto — «Registra 0 serie» — costo: nullo.
- **S138** · Date e ore nell'ordine del paese in tutta l'app, telefono compreso («2:05 PM» in inglese americano) — supera la decisione 8 («ora invariante») — costo: in inglese le ore occupano più spazio.
- **S139** · Un'ora scritta a mano si capisce uguale in ogni casella («5», «5.30», «05:30») — Configura rifiutava «5:00» — costo: nullo.
- **S140** · In Configura «Inizio della giornata» come nelle Impostazioni, col suo avviso letto aprendo la riga e senza icona — supera «con l'avviso accanto» della spec §6.4, chiude TEL5-25 (g) — costo: a riga chiusa l'avviso non si vede.
- **S141** · Nel creatore «A intervalli» e «Obiettivo» sono caselle da spuntare con la spiegazione sotto, come «Astinenza» — da accesi erano bottoni neri col «+» — costo: nullo.
- **S142** · Nella mappa del mese i giorni degli altri mesi sono solo il numero, senza punto della nota — il numero prendeva il colore della cella piena, che lì non c'è, e poteva essere bianco su bianco — costo: la nota di quei giorni si vede solo andando sul loro mese.
- **S143** · I periodi di astinenza dicono le date come il resto dell'app («18 set – 16 ott 2026») — costo: nullo.

### Obiettivo di un gruppo (Task 7b)

- **S144** · Un giorno vale quando è fatta almeno la quantità scelta delle abitudini scelte; nei giorni con meno abitudini previste bastano quelle — «tutte» e «almeno 5 di 5» devono dire la stessa cosa — costo: chi voleva N secco ogni giorno vede contare anche i giorni più leggeri.
- **S145** · Due colonne nella riga dell'obiettivo (elenco JSON e numero), non una tabella ponte — l'unione decide per riga e l'obiettivo resta una cosa sola — costo: niente vincolo di chiave esterna, gli id spariti si ignorano in lettura.
- **S146** · Per un gruppo torna «Ogni giorno» ed è il predefinito; con quello giorni di fila e percentuale seguono la regola dell'obiettivo — supera il Ruling del Task 7 — costo: chi aveva un obiettivo a giorni non vede differenze, chi ne crea uno nuovo parte da «ogni giorno».
- **S147** · Un'abitudine «Libera» conta solo se spuntata — oggi non entra in «x di y» — costo: nullo.
- **S148** · L'elenco delle abitudini nell'obiettivo e la mappa «Insieme» seguono l'ordine a mano della Home (fissate in cima, posto, nome) — a pari posto l'ordine era quello del database — costo: nullo.
- **S149** · Le scritture dell'obiettivo sono in fila e restano legate all'abitudine su cui è stato fatto il gesto — cambiando scheda in fretta finivano sull'altra — costo: nullo.
- **S150** · Sul telefono le caselle di Configura › Obiettivo sono alte 40 px, le altre sezioni restano a 32 — sono una sotto l'altra — costo: nullo.

### Il giro da utente nuovo, la review e la chiusura (Task 8)

- **S151** · «di solito verso le …» compare da cinque registrazioni in su, se almeno metà cade nelle stesse due ore, e arrotonda alla mezz'ora — dopo una sola registrazione delle 21:50 diceva «verso le 21:00» — costo: chi ha orari sparsi non lo vede mai.
- **S152** · Una colonna che si apre fuori dalla finestra entra in vista da sola — a 1280 px Configura restava nascosta a destra — costo: la prima colonna scorre via a sinistra.
- **S153** · «Oggi» premuto senza schede aperte non nasconde più l'elenco alla prima abitudine aperta dopo — costo: nullo.
- **S154** · Un nome tagliato nella Home si legge intero passandoci sopra; larghezza e numero di giorni restano quelli decisi dall'autore — costo: col mouse fermo resta «Ni…».
- **S155** · Con una quantità sola la riga non ha cornice, spunta e «×»; quegli attrezzi restano dove ci sono le serie — costo: nullo.
- **S156** · I dati demo sono possibili (nate quando comincia la storia, niente nel futuro, quelle aggiunte dopo a mezzogiorno) — costo: nullo.
- **S157** · La settimana in cui nasce un'abitudine «N volte a settimana» chiede solo la sua parte, nella percentuale e nelle settimane di fila; di domenica può non chiedere niente — creata sabato leggeva 50 %, lunedì 100 % — costo: le settimane di fila di chi ha cominciato a metà settimana possono salire di una.
- **S158** · Una registrazione aggiunta un altro giorno dice «aggiunta dopo» al posto di un'ora inventata (12:00), e passandoci sopra spiega che per i giorni di fila vale come saltata e dove si cambia — un giorno pieno accanto a «0 giorni di fila» non si spiegava — costo: sul telefono la spiegazione lunga non si vede.
- **S159** · «giorni a obiettivo» di un contatore a tocchi conta i giorni che l'obiettivo l'hanno raggiunto; senza un obiettivo del giorno la cifra torna «giorni di fila» — contava i giorni con almeno un tocco — costo: il numero può scendere.
- **S160** · Con uno solo si dice «giorno di fila», «settimana di fila», «giorno a obiettivo», «1 abitudine» — costo: nullo.
- **S161** · Il totale di una sessione sotto l'ora è in minuti — «0 h in tutto» dopo la prima — costo: nullo.
- **S162** · Nel ripristino «Anteprima» si accende con qualunque passphrase, ed è la lettura a dire se è sbagliata — con una frase corta il pulsante restava spento senza dire perché — costo: nullo.
- **S163** · L'anteprima del creatore per le sessioni mostra «Inizia» e «+ a mano» — era un riquadro vuoto — costo: nullo.
- **S164** · «Giorni del mese» si scelgono (31 caselle, sette per riga) in Configura e nel creatore — «Mensile» non li chiedeva e l'abitudine non tornava mai più, senza dirlo — se sbagliato si toglie la voce dai due elenchi.
- **S165** · Un programma si salva solo con ciò che gli serve (almeno un giorno, un numero positivo); fino ad allora resta quello di prima e la riga dice che cosa manca — se sbagliato si torna a salvare il tipo da solo.
- **S166** · «Personalizzato» non si sceglie più e chi ce l'ha legge «Ogni giorno» (così si comportava); niente viene riscritto all'apertura — se sbagliato si rimette la voce in ScheduleChoices.All.
- **S167** · «Usa questo modello» su un modello dell'utente lo ripete esattamente com'è stato salvato (InstantiateAsync) invece di passare dal creatore, che non conosce tutte le impostazioni — costo: una regola in più che il creatore ha e il servizio no varrebbe solo per i modelli ufficiali.
- **S168** · «Personalizza…» conserva inizio della giornata, cronometro, riga Home, colore delle note e l'obiettivo del modello, e lo dice in una riga; l'obiettivo di un'azione, uno stato o un diario nel creatore si vede solo se lo porta il modello (da zero resta in Configura) — se sbagliato è una condizione in Recompute.
- **S169** · Il creatore non chiede più programma e giorni di fila per un'astinenza, come Configura — se sbagliato si toglie ShowsSchedule.
- **S170** · L'obiettivo nel creatore accetta punto e virgola come le caselle di registrazione (decisione dell'autore del 2026-12-09; in F2b il rifiuto di «2.5» era voluto) — il tastierino numerico italiano scrive il punto, e la stessa persona nella stessa app si aspetta la stessa regola — costo se sbagliato: «1.500» scritto per dire millecinquecento vale 1,5, come già nelle caselle di registrazione. HabitBuilderViewTests.The_goal_target_reads_both_separators… RED→GREEN (3 casi).
- **S171** · L'elenco segue la scheda che si guarda, e una ricerca che nasconde la sua riga non chiude più la scheda — prima la riga accesa poteva essere di un'altra abitudine, e cercare chiudeva ciò che si stava leggendo — costo se sbagliato: chi usava la ricerca per tornare all'elenco intero deve premere «Oggi» o cliccare nel vuoto.
- **S172** · Mentre si cerca i gruppi si aprono su ciò che si è trovato e un gruppo trovato per nome mostra ciò che contiene; «nascondi le fatte» non è una ricerca e lascia chiusi i gruppi chiusi — è come cercano gli elenchi ad albero — costo se sbagliato: chi cerca «allen» vede anche le dodici abitudini del gruppo, non solo la sua riga.
- **S173** · Archiviare l'abitudine che si guarda riporta all'elenco e lascia la scheda nella striscia (com'era prima); cestinarla chiude la scheda e mostra quella accanto — costo se sbagliato: un clic.
- **S174** · Un diario non offre più il campo «Tempo»: nessuna schermata lo registrava — supera il «rilassamento journal+tempo» della spec archiviata del 2026-06-02 §4.3 — costo: se si vuole la scrittura cronometrata va costruita la registrazione della durata nel diario; un modello proprio vecchio con Testo e Tempo, aperto con «Personalizza…», perde quel campo; i diari che esistono restano come sono.
- **S175** · «—» al posto di «0%» finché niente era previsto, e nessuna cifra su un gruppo vuoto, che al loro posto offre «Aggiungi un'abitudine» (a contorno; non in un gruppo archiviato né accanto a un sottogruppo vuoto) — un numero senza dati dietro sembra un giudizio — costo: nullo.
- **S176** · La mappa dell'anno si apre su oggi, un anno passato sulla sua fine, una volta sola per periodo; poi resta dove la si lascia — a finestra stretta si apriva su gennaio — costo: chi cerca gennaio scorre indietro.
- **S177** · Ogni giorno della mappa si dice a parole, come lo direbbe un grafico («15 marzo · 12 L · con una nota», «libero», «ricaduta», «2 di 4», anche «0 di 4») — prima per un contatore diceva quante registrazioni («1» per 12 litri) e per il lettore di schermo la mappa dell'anno era muta — costo: una lettura in più quando la mappa si carica (prestazioni nei limiti).
- **S178** · Il fuoco da tastiera sulla mappa e sui grafici lo mostra solo il contorno di serie di Avalonia — il disegno in più ci finiva sopra — costo: nullo.
- **S179** · Le unità proprie si creano e si correggono da Configura › Campi, non si cancellano — la chiave esterna vieta di togliere un'unità usata, e l'unione sull'altro dispositivo porterebbe via campo e valori — costo: un'unità di troppo resta nell'elenco.
- **S180** · Un'unità con un nome già nell'elenco è rifiutata, nel creatore e in Configura — due «Litri» non si distinguono — costo: non si possono avere due unità con lo stesso nome e simboli diversi.
- **S181** · Unità e scale in ordine alfabetico del nome che si legge — in italiano restavano nell'ordine inglese — costo: chi ne ricordava il posto lo ritrova cambiato.
- **S182** · «Nuova unità…» è l'ultima voce dell'elenco e «Modifica…» un pulsante sotto il campo, come «Duplica e modifica» delle scale — cambiare l'elenco mentre si sceglie è fragile — costo: nel creatore l'unità nuova si aggiunge ancora col «+», in Configura dall'elenco.
- **S183** · Un campo che diventa «Testo» perde l'unità, e sotto un campo di testo o a scala non ci sono caselle senza senso — costo: tornando a un numero l'unità va riscelta.
- **S184** · Rinominare un campo o la sua unità rifà la registrazione aperta — diceva il nome di prima — costo: i valori scritti lì e non ancora registrati si perdono.
- **S185** · Nella testa il nome sta su due righe e non scende sotto i 200 px; caselle, serie e gradini di una scala vanno a capo, e con una scala il comando passa sotto il nome già da 740 px — con tre campi «Salva» finiva fuori dalla finestra e un nome lungo passava sopra le caselle — costo: la testa è più alta quando c'è molto da registrare.
- **S186** · La ricerca della Home trova anche le abitudini fatte oggi quando sono nascoste, e non guarda gli accenti — chi scrive un nome vuole quella riga, non sapere perché manca — costo: con l'occhio chiuso una fatta ricompare finché si cerca.
- **S187** · Il tasto destro apre il menu della riga sotto il puntatore senza aprire l'abitudine; la riga resta segnata finché il menu è aperto, e il tasto Menu o Maiusc+F10 aprono quello della riga scelta — prima sceglieva la riga, e a tutta larghezza l'elenco spariva sotto il menu — costo: nullo.
- **S188** · Ogni icona ha un nome e qualche parola nella lingua dell'app, e si cerca con quelle — si trovavano solo in inglese — costo: quaranta voci in più da tradurre per una lingua nuova.
- **S189** · «ogni X giorni» si conta dal primo giorno registrato, e chi ha scelto di contare le registrazioni aggiunte dopo si vede contare anche i giorni prima della creazione — contando dalla creazione chi era puntuale restava a zero giorni di fila — costo: registrando un giorno più vecchio degli altri i giorni previsti si spostano.
- **S190** · Un'astinenza non ha più «Campi» e «Timer» in Configura — nessuna schermata li leggeva — costo: per scrivere qualcosa a ogni ricaduta c'è solo la nota.
- **S191** · Menu, elenchi a tendina, finestrelle e calendario stanno sul fondo caldo dei popup, i numeri del calendario sono alla misura del testo e oggi si legge anche in scuro — venivano dal tema di serie: grigio freddo, numeri a 20, bianco su bianco — costo: nullo.
- **S192** · Registrando, il nome di un campo sta accanto alla casella finché ci stanno, poi sopra; un programma lungo va a capo con l'ora abituale — con la finestra al minimo una scala o un cronometro acceso uscivano dalla scheda — costo: a finestra stretta la testa è più alta.
- **S193** · In Configura «In quali giorni» al posto di «Pianificazione», nella Home «Ultima registrazione» e «Nascondi le abitudini fatte oggi» al posto di «completamento» e «completate» — sono le parole del glossario — costo: nullo.
- **S194** · Nella mappa dell'anno, se il giorno scelto è in un altro anno, la prima freccia entra dall'ultimo giorno passato — partiva dal 31 dicembre che deve ancora venire, e nessuna freccia faceva niente — costo: nullo.
- **S195** · Sul telefono la testa di un gruppo non ha il menu «…» — la sua unica voce, «Esporta…», lì non fa niente — costo: quando il telefono esporterà, va rimesso.
- **S196** · Registrando, «Salva» sta sulla riga dei campi finché ci sta, e va sotto con una scala, con più righe o con le serie — è il disegno approvato («Le combinazioni»), e la testa perde una riga a favore della mappa — costo: nullo.
- **S197** · La mappa dell'anno segue oggi anche quando la colonna si stringe o si allarga, finché non la si scorre da sé — aprendo Configura restava su gennaio, vuota — costo: nullo.
- **S198** · La voce «Note» di Configura, da chiusa, dice «Colore del segno» — è tutto quello che contiene, ed era l'unica senza riassunto — costo: se un giorno conterrà altro, il riassunto va rifatto.
- **S199** · «+ Nuova nota» nella vista «Giorno» scrive del giorno scelto sul calendario; nella vista «Periodo» di oggi, e se il periodo si ferma prima di oggi l'elenco torna a «Tutto» — la nota nasceva sempre di oggi e al primo salvataggio spariva da quello che si stava guardando — costo: nullo.
- **S200** · Le note si elencano per il giorno che mostrano, dal più recente, e nello stesso giorno per quando sono nate — l'elenco andava per ultima modifica, e le date sembravano a caso — costo: per ritrovare l'ultima nota ritoccata bisogna ricordarne il giorno.
- **S201** · Sotto il nome di un'astinenza c'è «dal 3 dic 2026» invece di «Ogni giorno», e niente quando nessun periodo è in corso — non ha un programma, ed è quello che diceva il disegno approvato — costo: nullo.
- **S202** · Un'astinenza può cominciare da un giorno passato: scelto il giorno, «Inizio» la fa partire da mezzogiorno di quel giorno, o subito dopo l'ultima ricaduta se è dello stesso giorno; non prima che il periodo di prima finisse, e lo dice — «per un altro giorno» c'era, ma partiva sempre da adesso — costo: l'ora esatta non si sceglie, l'orologio può sbagliare di mezza giornata.
- **S203** · Accanto a una nota «Modificata il…» si legge solo se è cambiata in un altro giorno — compariva su ogni nota appena scritta — costo: una correzione dello stesso giorno si vede solo nelle versioni.
- **S204** · Aprendo le versioni di una nota si salva prima quello che si sta scrivendo, e «Ripristina» è spento sulla versione attuale — il confronto era con un testo più vecchio di quello sullo schermo — costo: nullo.
- **S205** · Archivio e Cestino sono ad albero come la Home, col gruppo e ciò che contiene; da una riga dentro un gruppo si riporta il gruppo più esterno («Ripristina il gruppo «Salute»») — le figlie stavano sparse, o non si vedevano affatto, e ripristinarne una dava un errore — costo: non si riporta una sola abitudine lasciando il suo gruppo nel cestino.
- **S206** · In Archivio e Cestino il pulsante in fondo alla riga riporta in Home invece di registrare — con un clic si registrava su un'abitudine messa via — costo: per registrare su un'archiviata bisogna aprirla.
- **S207** · Una riga del cestino non si apre — apriva una scheda vuota datata 1 gennaio 0001 — costo: per guardarci dentro bisogna ripristinarla.
- **S208** · «Elimina definitivamente» chiede sempre, una volta sola anche per più righe, e dice che cosa se ne va; Canc nel cestino fa la stessa cosa — cancellava subito, senza una domanda e senza ritorno — costo: un clic in più.
- **S209** · Un'abitudine viva col gruppo nel cestino (può succedere unendo due dispositivi) sta in Home al primo livello — non si vedeva da nessuna parte — costo: nullo.
- **S210** · «Salva come modello» c'è anche nel Configura di una singola abitudine — si poteva solo dal creatore, cioè prima di averla usata e regolata (principio 8) — costo: nullo.
- **S211** · Nella mappa la cornice è del giorno scelto e oggi ha un anello attorno al numero — due cornici nere uguali non dicevano quale fosse il giorno scelto — costo: nullo.
- **S212** · In CI la suite dell'interfaccia gira in quattro processi insieme (telefono, schermata dell'abitudine, Configura, tutto il resto) — di fila superava il tempo massimo del job — costo: quattro registri intrecciati, ognuno col suo nome davanti.
- **S213** · «Unisci» sul primo dispositivo chiede un gesto solo, «Comincia da questo dispositivo», con un backup prima, invece della scelta fra i dati degli altri e i propri — non c'è nessun altro da cui partire, e la scelta consigliata non poteva riuscire — costo: chi ne ha già collegato un altro e non aspetta il suo file si ritrova poi le due storie unite, coi doppioni da sistemare (il backup di prima c'è).
- **S214** · «Unisci ora» è spento finché il dispositivo non è collegato, e la riga sotto dice che cosa manca — finiva subito senza unire niente e senza dirlo — costo: nullo.
- **S215** · Nella pagina «Unisci» lo stato e gli errori stanno sotto i comandi, il collegamento sta subito sotto la frase, e ciò che manca si porta da solo in vista — erano in fondo, fuori dalla finestra — costo: la pagina scorre da sé una volta, dopo la frase.
- **S216** · Cartella e frase appena date fanno partire subito un'unione, senza i 30 secondi di pausa fra un giro e l'altro — sul secondo computer non arrivava niente per cinque minuti — costo: un giro in più.
- **S217** · Ciò che arriva da un'unione si vede subito nelle schermate aperte, senza spostare il giorno scelto né toccare ciò che si sta scrivendo; una scheda su un'abitudine eliminata altrove si chiude — l'unione non avvisava nessuno (evento nuovo `app.data.merged`, anche per i plugin) — costo: una rilettura in più quando arriva qualcosa.
- **S218** · La scritta di un salvataggio non riuscito dice la causa solo quando chi usa l'app può farci qualcosa (disco pieno, database occupato), altrimenti «Qualcosa è andato storto. Riprova.» — il testo dell'eccezione è in inglese e parla di codice — costo: per segnalare un guasto raro il dettaglio si copia da `recordum.log` (ce lo scrive già Entity Framework, che lì registra ogni scrittura fallita), non dallo schermo.
- **S219** · Un'ora si mostra sempre come la scrive il paese di chi legge («00:00», «12:00 AM») e si capisce anche scritta «5», «5.30» o «5 am»; quella salvata resta «HH:mm» — la stessa ora compariva in tre modi, e uno non si poteva riscrivere — costo: nessuno per i dati; la casella è più larga.
- **S220** · Quando la testa della Home è stretta il giorno si dice in breve («mer 28 ott») e, se non basta, sparisce la data e resta il conto — si tagliava a metà e il conto finiva sotto le frecce — costo: a finestra stretta il mese è abbreviato.
- **S221** · L'inglese dell'app è scritto all'americana («color», «organize»), con una guardia — le due grafie stavano mescolate — costo: per averlo alla britannica servirebbe una terza lingua.
- **S222** · Le descrizioni dei modelli ufficiali sono riscritte in parole semplici nelle stringhe, e i semi del database non si toccano — parlavano di «figlie» e di «session-mode» — costo: nel database resta il testo vecchio, che l'app non mostra.
- **S223** · Nel Configura di un gruppo la parte sulle abitudini che contiene si chiama «Per le sue abitudini» — «Per le figlie» è una parola di chi programma — costo: nullo.

## Rimandate (41)

Difetti piccoli o lavori di pulizia visti e lasciati lì: nessuno cancella ciò che si è registrato.

- **M1** · 160 stringhe non usate, resti della WPF, fuori da backup (Workspace.*, HabitBuilder.*, HabitScreen.Tab.*…): da togliere in un giro apposta.
- **M2** · Le foto di un diario enorme stanno tutte in memoria mentre si scrive il documento.
- **M3** · Le serie di una stessa registrazione possono spezzarsi fra due pagine del PDF.
- **M4** · Cinque anni di dati in PDF (1450 pagine) richiedono circa 12 secondi e l'impaginazione non si interrompe a metà: «Interrompi» torna subito e il risultato si butta.
- **M5** · Le Statistiche aperte non si aggiornano da sole se un cronometro finisce o un'unione arriva in quel momento (tornandoci si rileggono).
- **M6** · Due abitudini con lo stesso nome non si distinguono nel menu del modulo (manca il nome del gruppo).
- **M7** · In `MainWindowViewModel` restano comandi della finestra WPF che nessuna vista usa (`BackupCreate`, `BackupRestore`, `BackupSettings`, `ShowBackupHistory`, `ToggleRibbon`, `Quit`, `AppWorkspace.BackupHistory`).
- **M8** · L'editor WebView di un tempo (IEditorAvailability, JournalQuickAddViewModel, QuickAddForDiario) è un residuo morto della WPF.
- **M9** · Elenchi lunghi: le righe a capo tornano sotto il pallino, non sotto il testo (limite del TextFormatter di Avalonia, vedi citazione).
- **M10** · Nella testa della Home stretta il conteggio «· 0 di 1» sta staccato dalla data.
- **M11** · Dopo «Registra N serie» i valori restano nelle caselle (com'era).
- **M12** · Incollare o trascinare una foto nel diario del computer non esiste.
- **M13** · `AiSharingSectionView`, `TimerAdvancedView`, `StreakAdvancedView` e i loro ViewModel restano nel codice, non raggiungibili.
- **M14** · `PurgeService.PurgeExpiredAsync` non è chiamato da nessuno e non conosce `chart_series`.
- **M15** · Cambiare tipo a un campo con valori registrati li reinterpreta (tornando indietro tornano).
- **M16** · `FallbackSchemaVersion` di backup e ripristino è fermo a «2.15».
- **M17** · Gli errori imprevisti mostrano il messaggio di .NET, in inglese (Home, unisci, correzione di una sessione, sezioni di Configura).
- **M18** · L'anteprima del creatore ha ancora la fascia «Oggi» di prima dell'onda 2a, che nella schermata vera non c'è più (la spec chiede l'anteprima «com'è oggi»).
- **M19** · Con tutte le registrazioni nel giorno scelto, il titolo «Cronologia» in fondo resta senza righe sotto.
- **M20** · «Personalizza…» non porta le impostazioni che oggi nessuno legge (durata obiettivo del cronometro, conto alla rovescia, ripetizioni, colore e durata dei segmenti); «Usa» sì.
- **M21** · Due caricamenti intrecciati dell'editore di Configura leggono la stessa abitudine (ogni scheda ha il suo), quindi non possono scambiare gli obiettivi; resta un lavoro doppio.
- **M22** · Fermare un'esportazione e rilanciarla lascia finire la prima impaginazione in sottofondo; non scrive niente e non usa più i servizi.
- **M23** · Il modulo di un grafico aperto due volte in fretta mostra l'ultimo arrivato; un grafico cancellato altrove apre un modulo vuoto.
- **M24** · Un numero dell'obiettivo rifiutato (casella rossa) lascia valere quello di prima, e cambiando il periodo si salva quello.
- **M25** · Impostazioni chiuse mentre una pagina sta ancora leggendo: l'errore finisce nel registro, non all'utente.
- **M26** · Secondi con un'unità che non è di tempo (solo dati di una versione vecchia): nel CSV e nell'obiettivo del documento l'unità è sbagliata.
- **M27** · La scala di un campo di un contatore non si cambia né si corregge da Configura (la sezione Scale vale solo per lo Stato).
- **M28** · La griglia «Insieme» è muta per il lettore di schermo (gli stessi nomi stanno nell'elenco sopra).
- **M29** · Scorrendo le unità con ↓ o la rotella a casella chiusa si arriva a «Nuova unità…» e si apre la scheda (il valore non cambia).
- **M30** · In un contatore con un campo a scala una serie vuota conta come compilata, perché il cursore parte dal minimo.
- **M31** · Contando le settimane, una settimana senza giorni previsti (un programma «Giorni del mese») spezza la fila.
- **M32** · Un contatore con la sola scala, aperto con «Personalizza…», nasce come «stato».
- **M33** · Salvando un modello da un'abitudine con due obiettivi aperti si prende il più vecchio, mentre la scheda mostra il più recente.
- **M34** · L'anteprima del creatore usa «2» come valore d'esempio anche dove non ha senso (W2V-17 b).
- **M35** · Un pezzo della suite dell'interfaccia può chiudersi con «Waiting 10 seconds for foreground threads to exit…»: i test sono già finiti.
- **M36** · Un lettore di schermo dice i colori col loro codice («#2F8FB0»), non con un nome.
- **M37** · In Impostazioni › Generale un salvataggio riuscito spegne l'avviso di un altro fallito poco prima.
- **M38** · Lingua e formato delle date cambiano in memoria prima di essere scritti: se la scrittura non riesce valgono fino al riavvio.
- **M39** · Dietro ogni scheda gira ancora il vecchio calendario, che nessuna vista mostra: qualche lettura in più a ogni registrazione.
- **M40** · Configura già aperta mentre arriva un'unione mostra i valori di prima finché non la si riapre (niente di nuovo si perde: ogni sezione salva solo il proprio campo).
- **M41** · 84 testi non più usati sono rimasti nei file delle stringhe (nessuna schermata li mostra).

## Rilievi della review risultati infondati

Controllati uno per uno con un test, senza toccare il codice.

- «la nota del giorno si perde chiudendo scheda, finestra o colonna» — falso: UnsavedWritingTests copre finestra e scheda, e ora anche colonna chiusa e anteprima riusata da un'altra abitudine (6 casi nuovi, verdi) — costo: nullo.
- «rinominare fissa il vecchio nome nell'obiettivo» — falso, coperto da un test — costo: nullo.
- «una foto tagliata può fermare tutto il PDF» — misurato su PNG, WebP e JPEG tagliati e guasti in sei punti: l'export esce sempre (PicturesTests) — costo: nullo.
