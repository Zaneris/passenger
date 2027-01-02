# Glossary: Italian (it)

Passenger's words in Italiano: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**Address: tu.** Passenger speaks to the reader as Italian developers write to one another, and as Microsoft's
Italian does (*Vuoi salvare le modifiche?*): *tu* (*tu*, *tuo*, *ti*, *te*), never *Lei*, and never an impersonal *si*
or a bare infinitive standing in for the reader, which reads as a manual's, not a colleague's. An instruction is the
imperative (*Apri*, *Scegli*, *Fai clic*, *Riprova*, *Installalo*, *Connettiti*), a negative one *non* with the
infinitive (*Non chiudere*); a question asks *Vuoi …?* (*Vuoi eliminare il file?*); a clause conjugates for the
reader (*quando salvi*, *finché non la consideri attendibile*); what is the reader's is *tuo* where the English says
*your* and Italian would say it (*il tuo codice*), dropped where Italian drops it (*nel browser*). An infinitive stays
where the grammar asks for one: after a preposition (*per*, *di*, *da*: *Fai clic per {place}*, whose places,
*aprire la finestra*, are infinitives), as a subject (*Trascinare un’icona sposta la finestra*), in a list of what an
agent may do, and in a Settings page's description. A *si* about things, reflexive or passive (*la finestra si apre*,
*si imposta tramite la sua scena*), addresses nobody and stays. Most of Passenger's words address nobody and need no
pronoun.

**Titles** (menus, actions, buttons) are the imperative Microsoft's Italian uses, the same form an instruction takes:
*Apri file*, *Salva tutto*, *Trova utilizzi*, *Esegui il commit*. Tool windows and dialog titles are noun phrases
(*Cronologia locale*); a dialog title that asks is a question (*Vuoi considerare attendibile {place}?*). Sentence case.

**Quotation marks** around a name are «…» (CLDR's first for Italian): `«{name}»`.

**Apostrophes:** typographic, ’ (decisions.md), which never quotes a brace. A straight `'` right before `{` or `}`
must be doubled: `dell''{app}`, `l''{file}`.

**Words developers keep:** *commit*, *push*, *pull*, *merge*, *rebase*, *branch* are what Italian developers say;
Microsoft's Italian keeps most of them (*Esegui il push*), and so does this glossary, *ramo* aside, which Visual Studio
uses for branch.

**Plurals:** `one`, `many`, `other` (CLDR): `one` is exactly 1, `many` round millions (1.000.000 *di* file), `other` the rest. Write `many` wherever a noun follows the count.

## Using this glossary

- A term here is the translation, wherever the English says it, in every file: the eleven languages each read one way.
  The English column is how Passenger says it; the note says what it is in Passenger where the word alone could mislead.
- **Keep** says `keep` for a word written exactly as in English (Latin letters, its own capitals), `translit` (Hindi,
  Punjabi) for the English word written in the language's script, as the language's developers say it.
- Names of products, programs, formats and code are never translated (README.md, "What stays as written"), and are not
  listed here.
- **How each term is weighed:** Visual Studio's Italian where Visual Studio shows it every day (*soluzione*, *punto di
  interruzione*, *Esegui istruzione/routine*, *Stack di chiamate*, *Espressione di controllo*, *Casella degli strumenti*),
  and the English word where Italian developers write it and Visual Studio's Italian writes it too (*build*, *commit*,
  *push*, *pull*, *fetch*, *merge*, *rebase*, *staging*, *diff*, *thread*, *heap*, *snapshot*), each such row's note
  saying why. Where Microsoft's Italian and Italian developers part, the developers' word wins: *container*, which
  Italian developers write and no Italian Docker doc translates, where Visual Studio's Italian writes *contenitore*. The sources are Microsoft Learn's Italian pages (the debugger's breakpoints and IntelliTrace step-back,
  Git's fetch, pull and push and its commits, code coverage, the Containers window), Visual Studio's Italian menus and
  windows as they show there, and Italian .NET writing; one term is one word everywhere.
- A term that is missing: choose it by the same sources and rules (Microsoft's terminology for Visual Studio first,
  then what the language's developers say), and add it under "Added while translating" at the end of this file, with
  the file and key where it first appears, in the change that first uses it, so every translation after uses it too.
- Plural forms, quotation marks and spacing follow the conventions above; a title (a menu, an action, a tool window, a
  button) follows the title style above, a sentence the sentence style.

## Terms (302)


### Solutions and projects

| English | Italiano | Keep | Note |
|---|---|---|---|
| solution | soluzione |  | a .sln or .slnx and the projects it lists; Visual Studio's Italian, shown every day (Esplora soluzioni) |
| project | progetto |  | a .csproj or other project file; Visual Studio's Italian (Nuovo progetto, Esplora soluzioni) |
| solution folder | cartella della soluzione |  | a folder inside a solution; Visual Studio's Italian (Nuova cartella della soluzione) |
| open folder | cartella aperta |  | the folder the window has open; Visual Studio's Italian (Apri cartella) |
| file | file |  | the English word, as Italian developers and Microsoft Learn's Italian write it; plural *i file* |
| folder | cartella |  | Microsoft's Italian, as Windows and Office write it |
| path | percorso |  | a file's place on disk; Microsoft's Italian, as Windows and Office write it |
| item | elemento |  | a file a project includes (New Item); Visual Studio's Italian (Aggiungi nuovo elemento) |
| reference | riferimento |  | a project's, package's or assembly's; Visual Studio's Italian (Aggiungi riferimento) |
| target framework | framework di destinazione |  | net10.0 and the like; Visual Studio's Italian project properties and Microsoft Learn's .NET Italian |
| template | modello |  | a project or item template; Visual Studio's Italian (modelli di progetto) and dotnet new's Italian help |
| workload | carico di lavoro |  | a .NET workload (Android, iOS); Visual Studio Installer's Italian (carichi di lavoro) |
| SDK | SDK | keep | the .NET SDK; the English word, as Italian developers and Microsoft Learn's Italian write it |
| runtime | runtime |  | the .NET runtime; the English word, as Italian developers and Microsoft Learn's Italian write it |

### Build and run

| English | Italiano | Keep | Note |
|---|---|---|---|
| build | build (n.), compila (v.) |  | noun; and the verb (Build Solution), as Visual Studio's Italian menu (Compila soluzione) and Microsoft Learn's Italian (configurazione della build) write them |
| rebuild | ricompila |  | Rebuild Solution; Visual Studio's Italian (Ricompila soluzione) |
| clean | pulisci |  | Clean Solution; Visual Studio's Italian (Pulisci soluzione) |
| run | esegui; Esecuzione (window) |  | the verb; the Run window takes the noun; Visual Studio's Italian (Avvia senza eseguire debug, Esegui); the window a noun, as tool windows are |
| run configuration | configurazione di esecuzione |  | what Run and Debug start; Passenger's own term, after Visual Studio's Italian configurazione and avvio; plain Italian |
| launch profile | profilo di avvio |  | launchSettings.json's profiles; Visual Studio's Italian project properties (profili di avvio) |
| startup project | progetto di avvio |  | Visual Studio's Italian (Imposta come progetto di avvio) |
| build configuration | configurazione della build |  | Debug or Release, and the platform; Visual Studio's Italian (Gestione configurazione), with the noun build |
| Debug, Release | Debug, Release | keep | the configurations' own names, as every Italian .NET tool writes them |
| publish | pubblica |  | Visual Studio's Italian (Pubblica) |
| deploy | distribuisci |  | Visual Studio's Italian (Distribuisci) |
| output | output |  | a build's or a program's; Visual Studio's Italian window (Output) |
| console | console |  | the English word, as Italian developers and Microsoft Learn's Italian write it |
| terminal | terminale |  | also the Terminal window; Visual Studio's Italian and VS Code's Italian (Terminale) |
| process | processo |  | a running program's; Visual Studio's Italian (Connetti a processo, finestra Processi) |
| program | programma |  | the plain Italian word; Visual Studio's Italian writes it too |
| app | app |  | the English word, as Italian developers and Microsoft Learn's Italian write it |
| environment variable | variabile di ambiente |  | Visual Studio's Italian Containers window (variabili di ambiente) |
| device | dispositivo |  | a phone, tablet or this machine; Visual Studio's Italian and Microsoft Learn's .NET MAUI Italian |
| emulator | emulatore |  | Android's; Microsoft Learn's .NET MAUI Italian (emulatore Android) |
| simulator | simulatore |  | an iOS simulator; Microsoft Learn's .NET MAUI Italian (simulatore iOS) |

### Debugging

| English | Italiano | Keep | Note |
|---|---|---|---|
| debug | esegui il debug; Debug (window) |  | the verb; the Debug window; Visual Studio's Italian (Avvia debug, Eseguire il debug), Debug its menu's and window's name |
| debugger | debugger |  | the English word, as Italian developers and Microsoft Learn's Italian write it |
| breakpoint | punto di interruzione |  | Visual Studio's Italian, shown every day (finestra Punti di interruzione) |
| method breakpoint | punto di interruzione del metodo |  | breakpoint's Italian with the method, as Visual Studio's Italian names a function breakpoint (punto di interruzione della funzione) |
| data breakpoint | punto di interruzione dati |  | breaks when a value changes; Visual Studio's Italian (Debug › Nuovo punto di interruzione › Punto di interruzione dati) |
| condition | condizione |  | a breakpoint's; Visual Studio's Italian breakpoint settings (Condizioni) |
| tracepoint | tracepoint | keep | a breakpoint that logs a message; Microsoft Learn's Italian writes tracepoint (Usare i tracepoint nel debugger) and Italian developers say it; never *punto di analisi*, Visual Studio's older Italian |
| exception | eccezione |  | Visual Studio's Italian and Microsoft Learn's .NET Italian |
| exception settings | impostazioni eccezioni |  | Visual Studio's Italian window (Impostazioni eccezioni) |
| watch | espressione di controllo |  | an expression watched while paused; Visual Studio's Italian window (Espressioni di controllo) |
| evaluate expression | valuta espressione |  | Visual Studio's Italian (Valutazione rapida, valuta l’espressione) |
| expression | espressione |  | Visual Studio's Italian (Espressioni nel debugger) |
| value | valore |  | the plain Italian word; Visual Studio's Italian writes it too |
| variable | variabile |  | Visual Studio's Italian (Variabili locali) |
| local variable | variabile locale |  | also the Locals; Visual Studio's Italian window (Variabili locali) |
| call stack | stack di chiamate |  | the Frames; Visual Studio's Italian window (Stack di chiamate) |
| frame (stack) | frame |  | a stack frame; the English word, as Italian developers and Microsoft Learn's Italian write it; Passenger's Frames window |
| thread | thread |  | as Visual Studio's Italian and Italian developers write it |
| step over | esegui istruzione/routine |  | Visual Studio's Italian Debug menu, as are step into and step out |
| step into | esegui istruzione |  | Visual Studio's Italian Debug menu (Esegui istruzione) |
| step out | esci da istruzione/routine |  | Visual Studio's Italian Debug menu (Esci da istruzione/routine) |
| smart step into | esegui istruzione intelligente |  | chooses which call to step into; Visual Studio's Italian Esegui istruzione, with intelligente for the choosing |
| run to cursor | esegui fino al cursore |  | Visual Studio's Italian (Esegui fino al cursore) |
| set next statement | imposta istruzione successiva |  | Visual Studio's Italian (Imposta istruzione successiva) |
| Just My Code | Just My Code | keep | Visual Studio's own name, kept in its Italian (README.md) |
| attach to process | connetti a processo |  | Visual Studio's Italian Debug menu (Connetti a processo) |
| detach | scollega |  | Visual Studio's Italian Debug menu (Scollega tutto) |
| pause | sospendi |  | Pause Program; the plain Italian verb; Visual Studio's Italian Interrompi tutto would read as ending the program |
| resume | riprendi |  | Resume Program; the plain Italian word; Visual Studio's Italian writes it too (riprendere l’esecuzione) |
| stop | arresta |  | the Stop action, which ends a run; Visual Studio's Italian Debug menu (Arresta debug) |
| restart | riavvia |  | Visual Studio's Italian (Riavvia) |
| Hot Reload | Ricaricamento rapido |  | applies code changes to a running app; Microsoft's own Italian name (decisions.md) |
| Step Back | passo indietro |  | goes back to a recorded moment; the name of Visual Studio's Italian IntelliTrace button for the same move (Passo indietro, Alt+[) |
| Step Forward | passo avanti |  | Visual Studio's Italian IntelliTrace button (Passo avanti, Alt+]) |
| Record Calls | registra chiamate |  | turns step back debugging's recording on; Passenger's own action, said in plain Italian |
| step back debugging | debug a passi indietro |  | the feature's name, after its Passo indietro; never *debug cronologico*, Visual Studio's Italian for IntelliTrace's historical debugging (decisions.md). Italian writing has no settled word for it (*debugging reversibile* is academic), so the name stays the one its action gives |
| decompile | decompila |  | the Italian verb, as Italian developers and Microsoft Learn's Italian write it |
| Compiled Code | Codice compilato |  | tool window: IL and decompiled C#; Passenger's own term, said in plain Italian, as no other program names it |
| module | modulo |  | a loaded assembly (Modules); Visual Studio's Italian window (Moduli) |
| symbol | simbolo |  | a code symbol; debug symbols; Visual Studio's Italian (file di simboli, server dei simboli) |
| Live Visual Tree | Albero visuale attivo |  | tool window: a running app's elements; the short form of Visual Studio's Italian Struttura ad albero visuale attiva, whose long form runs past a title's room; one form everywhere |
| Select Element | Seleziona elemento |  | picks an element in the running app; Visual Studio's Italian Live Visual Tree (Seleziona elemento) |
| inspector | ispettore |  | Passenger's part inside a running app; Passenger's own term, said in plain Italian, as no other program names it |

### Code

| English | Italiano | Keep | Note |
|---|---|---|---|
| code | codice |  | the plain Italian word; Visual Studio's Italian writes it too |
| refactor | refactoring (n.), effettua il refactoring (v.) |  | Refactor This…; Visual Studio's Italian (Azioni rapide e refactoring), and Italian developers' word |
| rename | rinomina |  | Visual Studio's Italian (Rinomina) |
| extract method | estrai metodo |  | Visual Studio's Italian (Estrai metodo) |
| inline | imposta come inline |  | plain Italian with inline, as Italian developers write it |
| change signature | cambia firma |  | Visual Studio's Italian (Cambia firma) |
| safe delete | eliminazione sicura |  | Passenger's own term, said in plain Italian, as no other program names it |
| move | sposta |  | Move… (a type, a file); Visual Studio's Italian (Sposta) |
| pull members up / push members down | sposta membri in alto / sposta membri in basso |  | Visual Studio's Italian (Sposta membri in alto) |
| optimize imports | ottimizza import |  | removes and sorts the usings; plain Italian, with import as Italian developers write it |
| code cleanup | pulizia del codice |  | Visual Studio's Italian (Pulizia codice) |
| reformat code | riformatta codice |  | the plain Italian word; Visual Studio's Italian writes it too (riformattare) |
| fixes and refactorings | correzioni e refactoring |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | lampadina |  | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | completamento codice |  | the code completion list; Microsoft Learn's Italian (completamento del codice); never autocompletamento, which is a browser's |
| parameter info | informazioni parametri |  | Visual Studio's Italian IntelliSense (Informazioni parametri) |
| go to declaration | vai a dichiarazione |  | Visual Studio's Italian (Vai a dichiarazione) |
| find usages | trova utilizzi |  | plain Italian; Visual Studio's Italian names its own command Trova tutti i riferimenti |
| usage | utilizzo |  | the plain Italian word; Visual Studio's Italian writes it too |
| hierarchy | gerarchia |  | Call Hierarchy, Type Hierarchy; Visual Studio's Italian (Gerarchia delle chiamate) |
| declaration | dichiarazione |  | Microsoft Learn's C# Italian |
| definition | definizione |  | Visual Studio's Italian (Vai a definizione) |
| implementation | implementazione |  | Visual Studio's Italian (Vai a implementazione) |
| namespace | spazio dei nomi |  | Visual Studio's and Microsoft Learn's Italian |
| type | tipo |  | a code type (class, struct); Microsoft Learn's C# Italian |
| class | classe |  | Microsoft Learn's C# Italian |
| interface | interfaccia |  | Microsoft Learn's C# Italian |
| struct | struct | keep | Microsoft Learn's C# Italian keeps the keyword's name |
| enum | enumerazione |  | Microsoft Learn's C# Italian (tipi di enumerazione) |
| member | membro |  | Microsoft Learn's C# Italian |
| method | metodo |  | Microsoft Learn's C# Italian |
| function | funzione |  | Microsoft Learn's Italian; GDScript's and JavaScript's functions too |
| property | proprietà |  | Microsoft Learn's C# Italian |
| field | campo |  | Microsoft Learn's C# Italian |
| event | evento |  | Microsoft Learn's C# Italian |
| parameter | parametro |  | Microsoft Learn's C# Italian |
| argument | argomento |  | Microsoft Learn's C# Italian |
| attribute | attributo |  | a C# attribute; an XML attribute is the language's own word for one; Microsoft Learn's C# Italian |
| keyword | parola chiave |  | Microsoft Learn's C# Italian |
| statement | istruzione |  | Microsoft Learn's C# Italian |
| generated code | codice generato |  | Microsoft Learn's Italian |
| source generator | generatore di origine |  | Microsoft Learn's Italian (generatori di origine) |
| analyzer | analizzatore |  | Microsoft Learn's Italian (analizzatori Roslyn) |
| language server | server di linguaggio |  | VS Code's and Microsoft Learn's Italian (server di linguaggio) |
| error | errore |  | Visual Studio's Italian Error List (Errore, Avviso) |
| warning | avviso |  | Visual Studio's Italian Error List (Errore, Avviso) |
| Problems | Problemi |  | tool window; VS Code's Italian panel (Problemi) |
| solution-wide analysis | analisi dell’intera soluzione |  | plain Italian, with Visual Studio's soluzione |
| code clones | cloni del codice |  | Find Code Clones; Passenger's own term, said in plain Italian, as no other program names it |
| Dependency Map | Mappa delle dipendenze |  | tool window; Visual Studio's Italian (mappa del codice, dipendenze); plain Italian |

### The editor

| English | Italiano | Keep | Note |
|---|---|---|---|
| editor | editor |  | the English word, as Italian developers and Microsoft Learn's Italian write it (Editor di testo) |
| tab | scheda |  | an editor's tab; Visual Studio's Italian (schede dei documenti) |
| split | dividi; annulla divisione |  | Split Right, Unsplit; Visual Studio's Italian (Dividi) |
| caret | cursore |  | the text cursor; plain Italian; Visual Studio's Italian says cursore |
| selection | selezione |  | the plain Italian word; Visual Studio's Italian writes it too |
| line | riga |  | a line of text; Visual Studio's Italian (Vai a riga) |
| column | colonna |  | a column of text or of a table; the plain Italian word; Visual Studio's Italian writes it too |
| line break | interruzione di riga |  | Microsoft's Italian, as Windows and Office write it |
| indent | rientro |  | indentation; Visual Studio's Italian (Aumenta rientro) |
| whitespace | spazio vuoto |  | Show Whitespaces; Visual Studio's Italian (Visualizza spazi vuoti) |
| soft wrap | ritorno a capo automatico |  | Visual Studio's Italian (Ritorno a capo automatico) |
| collapse, expand | comprimi, espandi |  | folding; Visual Studio's Italian outlining (Comprimi, Espandi) |
| bookmark | segnalibro |  | Visual Studio's Italian (Segnalibri) |
| gutter | margine |  | the editor's margin of marks; Visual Studio's Italian (margine indicatore) |
| encoding | codifica |  | a file's; Visual Studio's Italian (Salva con codifica) |
| undo, redo | annulla, ripeti |  | Microsoft's Italian, as Windows and Office write it |
| copy, paste, cut | copia, incolla, taglia |  | Microsoft's Italian, as Windows and Office write it |
| save, save all | salva, salva tutto |  | Microsoft's Italian, as Windows and Office write it |
| open, close | apri, chiudi |  | Microsoft's Italian, as Windows and Office write it |
| reload | ricarica |  | Microsoft's Italian, as Windows and Office write it |
| delete | elimina |  | a file, a row: gone; Microsoft's Italian, as Windows and Office write it |
| remove | rimuovi |  | from a list or a project: kept elsewhere; Microsoft's Italian, as Windows and Office write it |
| add | aggiungi |  | Microsoft's Italian, as Windows and Office write it |
| new | nuovo |  | New File, New Project; Microsoft's Italian, as Windows and Office write it |
| duplicate | duplica |  | Microsoft's Italian, as Windows and Office write it |
| comment | commento |  | a code comment; Visual Studio's Italian (Commenta selezione) |
| find, replace | trova, sostituisci |  | Visual Studio's Italian (Trova e sostituisci) |
| find in files | cerca nei file |  | VS Code's Italian (Cerca nei file) |
| find action | trova azione |  | Passenger's own term, said in plain Italian, as no other program names it |
| go to | vai a |  | Go to File, Go to Line, Go to Symbol; Visual Studio's Italian (Vai a riga, Vai a tutto) |
| navigate | Naviga |  | the menu; plain Italian; a menu's name |
| preview | anteprima |  | XAML, Markdown, HTML preview; Visual Studio's Italian and VS Code's Italian (Anteprima) |
| designer | finestra di progettazione |  | View Designer; Visual Studio's Italian (finestra di progettazione) |
| Toolbox | Casella degli strumenti |  | tool window; Visual Studio's Italian, shown every day in a designer |
| control | controllo |  | a UI control; Visual Studio's Italian Toolbox and Microsoft Learn's Windows Forms Italian (controlli) |
| element | elemento |  | a XAML or UI element; Microsoft Learn's XAML Italian |
| binding | binding |  | a data binding; the English word, as Italian developers and Microsoft Learn's Italian write it (data binding) |
| read-only | di sola lettura |  | Microsoft's Italian, as Windows and Office write it |

### The window

| English | Italiano | Keep | Note |
|---|---|---|---|
| tool window | finestra degli strumenti |  | Microsoft Learn's Italian (Visual Studio's tool windows) |
| Explorer | Esplora risorse |  | tool window: the folder's and solution's files; VS Code's Italian names its file tree so (Esplora risorse) |
| Structure | Struttura |  | tool window: the file's outline; VS Code's Italian names its outline so (Struttura) |
| stripe | barra laterale |  | the bars of tool window buttons down the window's sides; Passenger's own term, said in plain Italian, as no other program names it |
| layout | layout |  | the English word, as Italian developers and Microsoft Learn's Italian write it |
| dock, float, pin | ancora, rendi mobile, blocca |  | Visual Studio's Italian window menu (Ancora, Mobile) |
| toolbar | barra degli strumenti |  | Microsoft's Italian, as Windows and Office write it |
| title bar | barra del titolo |  |  |
| status bar | barra di stato |  | Microsoft's Italian, as Windows and Office write it |
| menu | menu |  | Microsoft's Italian, as Windows and Office write it |
| context menu | menu di scelta rapida |  | Microsoft's Italian, in every Learn page that names one |
| dialog | finestra di dialogo |  | Microsoft Learn's Italian (finestra di dialogo) |
| window | finestra |  | Microsoft's Italian, as Windows and Office write it |
| action | azione |  | an IDE command; plain Italian, as Visual Studio's Italian names its quick actions (azioni) |
| shortcut | scelta rapida |  | a key that runs an action; Visual Studio's Italian Options (Tastiera, tasti di scelta rapida) |
| keymap | mappatura della tastiera |  | plain Italian for a keyboard's mapping; Settings' Keymap page reads so |
| Welcome | Benvenuto |  | the start page; plain Italian, as Visual Studio's Italian greets a first start |
| recent | recenti |  | Recent Files, Recent Solutions; Microsoft's Italian, as Windows and Office write it |
| What's New | Novità |  | Visual Studio's Italian (Novità) |
| update | aggiornamento (n.), aggiorna (v.) |  | Passenger's own update; Microsoft's Italian, as Windows and Office write it |
| Restart to Update | Riavvia per aggiornare |  | plain Italian, after the update and restart words above |
| download | scarica |  | Microsoft's Italian, as Windows and Office write it |
| install, uninstall | installa, disinstalla |  | Microsoft's Italian, as Windows and Office write it |
| sign in | accedi |  | Microsoft's Italian, as Windows and Office write it |
| password | password |  | the English word, as Italian developers and Microsoft Learn's Italian write it; Windows' Italian too |
| browser | browser |  | the English word, as Italian developers and Microsoft Learn's Italian write it |

### Settings and the look

| English | Italiano | Keep | Note |
|---|---|---|---|
| Settings | Impostazioni |  | the dialog, and its pages; Microsoft's Italian, as Windows and Office write it |
| setting, option | impostazione, opzione |  | a row of Settings; Visual Studio's Italian (Strumenti, Opzioni) and Windows' Italian (Impostazioni) |
| Apply, Cancel, OK | Applica, Annulla, OK |  | a dialog's buttons; Microsoft's Italian, as Windows and Office write it |
| Appearance | Aspetto |  | Settings page; Microsoft's Italian, as Windows and Office write it |
| theme | tema |  | VS Code's and Windows' Italian (tema colori) |
| dark, light | scuro, chiaro |  | a theme's variant; Windows' Italian (modalità scura, chiara) |
| color scheme | combinazione di colori |  | the code's colors; Windows' Italian (combinazione di colori) |
| icon theme | tema di icone |  | VS Code's Italian (tema icona file) |
| font, font size | tipo di carattere, dimensioni del carattere |  | Visual Studio's Italian (Tipi di carattere e colori) |
| display scale | scala di visualizzazione |  | Windows' Italian (scala) |
| high contrast | contrasto elevato |  | Windows' Italian (Contrasto elevato) |
| language | lingua |  | the language a person reads (Settings \; Microsoft's Italian, as Windows and Office write it | General \| Language) |
| programming language | linguaggio |  | C#, XAML, GDScript; Microsoft Learn's Italian (linguaggio di programmazione) |
| system | sistema |  | as in "System follows your system's languages"; Microsoft's Italian, as Windows and Office write it |

### Trust and agents

| English | Italiano | Keep | Note |
|---|---|---|---|
| trusted folder | cartella attendibile |  | VS Code's Italian (cartella attendibile) |
| trust | considera attendibile |  | Trust Folder; VS Code's Italian (Considera attendibile) |
| untrusted | non attendibile |  | VS Code's Italian (non attendibile) |
| agent | agente |  | a coding agent connected over MCP; Microsoft Learn's Italian (agente) |
| MCP server | server MCP |  | Microsoft Learn's Italian (server MCP) |
| tool | strumento |  | an agent's MCP tool; Microsoft Learn's Italian for an agent's MCP tool (strumento) |
| allow, deny | consenti, nega |  | an agent's question; Microsoft's Italian, as Windows and Office write it |
| Local History | Cronologia locale |  | plain Italian, after Visual Studio's Italian cronologia |
| change set | insieme di modifiche |  | an entry of Local History; Passenger's own term, said in plain Italian, as no other program names it |
| label | etichetta |  | Put Label; the plain Italian word; Visual Studio's Italian writes it too |

### Git

| English | Italiano | Keep | Note |
|---|---|---|---|
| repository | repository |  | Visual Studio's Italian Git docs and Italian developers (repository Git) |
| commit | commit (n.), esegui il commit (v.) |  | noun and verb, as Visual Studio's Italian Git window (Eseguire un commit Git) and Italian developers write it |
| amend | modifica il commit |  | change the last commit; Visual Studio's Italian Git window (Modifica), with il commit so it reads apart from an edit |
| push | push (n.), esegui il push (v.) |  | as Visual Studio's Italian Git menu and window show it (Push) and its Italian docs write the verb |
| pull | pull (n.), esegui il pull (v.) |  | as Visual Studio's Italian Git menu and window show it (Pull) |
| fetch | fetch (n.), esegui il fetch (v.) |  | Visual Studio's Italian Git menu and window show Fetch, and its Italian docs write *eseguire il fetch*; never *recupera*, which reads as getting something back |
| branch | ramo |  | Visual Studio's Italian Git docs and window (ramo locale, ramo remoto) |
| tag | tag |  | a Git tag; Visual Studio's Italian Git docs and Italian developers |
| remote | remoto |  | Italian developers' word for a Git remote, as an adjective made a noun (il remoto) |
| merge | merge (n.), esegui il merge (v.) |  | Visual Studio's Italian Git docs (conflitti di merge, eseguire il merge) |
| rebase | esegui il rebase |  | Visual Studio's Italian Git docs (Rebase su, eseguire il rebase) |
| cherry-pick | cherry-pick |  | Visual Studio's Italian Git window (Cherry-Pick) |
| stash, unstash | accantona (stash), ripristina accantonamento |  | plain Italian for setting changes aside, every stash action and tab reading so |
| stage, unstage | esegui lo staging, annulla lo staging |  | Git's index; Visual Studio's Italian docs write *file in staging*, *effettuare lo staging* |
| conflict | conflitto |  | Visual Studio's Italian Git docs (conflitti di merge) |
| resolve | risolvi |  | Visual Studio's Italian Git docs |
| Accept Yours, Accept Theirs | Accetta la tua, Accetta la loro |  | a conflict's sides: the branch checked out, the one coming in; Passenger's own buttons, beside La tua versione, so the words say whose side each takes |
| working tree | albero di lavoro |  | the files checked out; Visual Studio's Italian Git docs (albero di lavoro) |
| worktree | worktree | keep | git worktree; Visual Studio's Italian Git docs keep worktree beside albero di lavoro, and Italian developers write it |
| diff | diff |  | Show Diff; Visual Studio's Italian docs keep it (visualizzazione diff) |
| compare | confronta |  | Compare Files, Compare with Branch; Visual Studio's Italian (Confronta con) |
| revision | revisione |  | the plain Italian word; Visual Studio's Italian writes it too |
| history | cronologia |  | Show History, the log; Visual Studio's Italian Git (Visualizza cronologia) |
| roll back | ripristina |  | Rollback Lines: put lines back as committed; the plain Italian word; Visual Studio's Italian writes it too |
| revert | revert (n.), esegui il revert (v.) |  | a commit undone by a new one; Visual Studio's Italian Git docs write il comando revert, and Italian developers say it; Ripristina, Visual Studio's menu item, is this glossary's roll back and restore |
| check out | esegui il checkout |  | Visual Studio's Italian Git docs and Italian developers |
| clone | clona |  | Visual Studio's Italian (Clona un repository) |
| annotate | annota |  | Annotate with Git Blame; Visual Studio's Italian Git (Annota, Blame) |
| submodule | sottomodulo |  | plain Italian, as Italian Git books write it (sottomoduli) |
| detached HEAD | HEAD scollegato |  | plain Italian, HEAD as Git names it |
| signing | firma |  | Commit Signing; the plain Italian word; Visual Studio's Italian writes it too |

### Packages and tests

| English | Italiano | Keep | Note |
|---|---|---|---|
| package | pacchetto |  | a NuGet package; NuGet's Italian Package Manager (Gestisci pacchetti NuGet) |
| feed | feed |  | a NuGet feed; the English word, as Italian developers and Microsoft Learn's Italian write it |
| version | versione |  | Microsoft's Italian, as Windows and Office write it |
| vulnerability | vulnerabilità |  | NuGet's Italian Package Manager (vulnerabilità) |
| deprecated | deprecato |  | NuGet's Italian Package Manager (deprecato) |
| transitive | transitivo |  | a package another brings in; Microsoft Learn's NuGet Italian (dipendenze transitive) |
| restore | ripristina |  | NuGet's restore; Visual Studio's Italian (Ripristina pacchetti NuGet) |
| user secrets | segreti utente |  | Manage User Secrets; Visual Studio's Italian (Gestisci segreti utente) |
| development certificate | certificato di sviluppo |  | the HTTPS one; Microsoft Learn's ASP.NET Core Italian (certificato di sviluppo HTTPS) |
| test | test |  | the English word, as Italian developers and Microsoft Learn's Italian write it |
| Unit Tests | Unit test |  | tool window; the English word, as Italian developers and Microsoft Learn's Italian write it (Unit test) |
| test session | sessione di test |  | plain Italian, with test |
| continuous testing | test continuo |  | the practice, singular (*Il test continuo è attivo*), as Italian writing names continuous testing; never *test continui* for it |
| coverage | copertura |  | Coverage window; Visual Studio's Italian window (Risultati della copertura del codice); never *code coverage* in a sentence |
| passed, failed, skipped | superato, non riuscito, ignorato |  | a test's outcome; Visual Studio's Italian Test Explorer (superato, non riuscito, ignorato) |
| step definition | definizione di passaggio |  | a Reqnroll binding; Reqnroll's concept in plain Italian, with passaggio for a step |
| Step Library | Libreria dei passaggi |  | tool window; Passenger's own term, said in plain Italian, as no other program names it |
| feature file, scenario, step | file di funzionalità, scenario, passaggio |  | Gherkin's; Gherkin's concepts in plain Italian, as Italian BDD writing names them |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords; Gherkin's keywords, never translated (README.md) |

### Containers, services and the web

| English | Italiano | Keep | Note |
|---|---|---|---|
| container | container | keep | a Docker or OCI container, plural *i container*, its image an *immagine del container*, the tool window Container: Italian developers write *container*, Docker's own word, which no Italian Docker doc translates, so it wins over Visual Studio's Italian *contenitore*. Another product's container keeps its own word: a Windows Forms container control (*contenitori* in the Toolbox, *contenitori divisi*), an Apple app's data container (*contenitore di dati*) |
| image | immagine |  | a container image; Visual Studio's Italian Containers window (Immagini) |
| service | servizio |  | a Compose or .NET service; Microsoft Learn's Italian (servizi Compose, servizi .NET) |
| replica | replica |  | Microsoft Learn's Aspire Italian |
| resource | risorsa |  | an Aspire resource; Microsoft Learn's Aspire Italian (risorse) |
| orchestration | orchestrazione |  | Add Aspire Orchestration; Microsoft Learn's Aspire Italian (orchestrazione) |
| dashboard | dashboard |  | the English word, as Italian developers and Microsoft Learn's Italian write it (dashboard di Aspire) |
| logs, traces, metrics | log, tracce, metriche |  | Microsoft Learn's Aspire and OpenTelemetry Italian |
| structured logs | log strutturati |  | Microsoft Learn's Aspire Italian (log strutturati) |
| telemetry | telemetria |  | Microsoft Learn's Italian |
| endpoint | endpoint |  | the English word, as Italian developers and Microsoft Learn's Italian write it |
| request, response | richiesta, risposta |  | Microsoft Learn's ASP.NET Core Italian |
| port | porta |  | Visual Studio's Italian Containers window (Porte) |
| volume | volume |  | a container volume; Visual Studio's Italian Containers window (Volumi) |

### Profiling

| English | Italiano | Keep | Note |
|---|---|---|---|
| Performance Profiler | Profiler prestazioni |  | tool window; Visual Studio's Italian (Profiler prestazioni) |
| profile | profila |  | the verb: run under the profiler; Italian developers' verb, as Microsoft Learn's Italian writes profilare |
| snapshot | snapshot |  | as Visual Studio's Italian (IntelliTrace, memory) writes it |
| memory snapshot | snapshot della memoria |  | Get Memory Snapshot; Visual Studio's Italian diagnostics (snapshot della memoria) |
| heap | heap |  | as Visual Studio's Italian and Italian developers write it |
| allocation | allocazione |  | Visual Studio's Italian diagnostics (allocazioni .NET) |
| recording | registrazione |  | the plain Italian word; Visual Studio's Italian writes it too |

### Databases

| English | Italiano | Keep | Note |
|---|---|---|---|
| database | database |  | the English word, as Italian developers and Microsoft Learn's Italian write it |
| DB Deck | Ponte DB |  | Passenger's database tool window: the language's short form for database, and a ship's deck; decisions.md, item 5 |
| connection | connessione |  | a database connection; the plain Italian word; Visual Studio's Italian writes it too |
| connection string | stringa di connessione |  | Microsoft Learn's Italian (stringa di connessione) |
| table, row | tabella, riga |  | the plain Italian word; Visual Studio's Italian writes it too |
| query | query |  | the English word, as Italian developers and Microsoft Learn's Italian write it |
| schema | schema |  | the English word, as Italian developers and Microsoft Learn's Italian write it |
| migration | migrazione |  | an EF Core migration; Microsoft Learn's EF Core Italian (migrazioni) |

### Godot

| English | Italiano | Keep | Note |
|---|---|---|---|
| game | gioco |  | a Godot game; the plain Italian word; Visual Studio's Italian writes it too |
| scene, node, script | scena, nodo, script |  | as Godot's editor names them |
| signal | segnale |  | Godot's Italian docs and editor (segnali) |
| shader | shader |  | Godot's Italian docs keep shader |
| addon | estensione |  | Passenger's Godot addon; Passenger's addon named as Italian names an add-in; a Godot plugin keeps plugin, as Godot's Italian writes it |
| export, export template | esportazione, modello di esportazione |  | Godot's Italian editor (Esporta, modelli di esportazione) |
| game loop | ciclo di gioco |  | Pause Game Loop; Italian game developers' word |
| frame (game) | fotogramma |  | a game's frame (Next Frame); Godot's Italian docs (fotogrammi al secondo) |
| Godot's editor | editor di Godot |  | the person's Godot editor |

## Added while translating

| English | Italiano | Keep | First at (file, key) |
|---|---|---|---|
| Live Visual Tree | Albero visuale attivo | | ToolWindowTitles, LiveTree (Visual Studio's long form passes a title's bound; used everywhere) |
| Find (tool window) | Ricerca | | ToolWindowTitles, Find; a tool window's noun, as VS Code's Italian names its search view (Ricerca) |
| X Tool Window (action showing it) | Finestra X | | ActionTitles, ShowBuild (Finestra Build); plain Italian, as Visual Studio's Italian View menu names its windows |
| Explorer (Windows' file manager) | Esplora file | | SharedWords, Explorer; Windows' Italian (Esplora file) |
| File Manager (Linux) | Gestore file | | SharedWords, FileManager; GNOME's and KDE's Italian |
| Switcher | Selettore | | ActionTitles, Switcher; Passenger's own term, said in plain Italian, as no other program names it |
| Search Everywhere | Cerca ovunque | | ActionTitles, GoToEverything; Passenger's own term, said in plain Italian, as no other program names it |
| Toggle X (title) | Attiva/disattiva X | | ActionTitles, ToggleBookmark; Visual Studio's Italian (Attiva/disattiva segnalibro) |
| occurrence | occorrenza | | ActionTitles, NextOccurrence; the plain Italian word; Visual Studio's Italian writes it too |
| match (a search's) | corrispondenza | | NavigationWords, Matches; Visual Studio's Italian Find (corrispondenze) |
| design-time build | build in fase di progettazione | | WindowWords, WaitingToRename; Microsoft Learn's Italian (in fase di progettazione) |
| Trash | Cestino | | EditorWords, DeletedOutright; Windows' Italian (Cestino), and the Mac's |
| unload / reload project | Scarica progetto / Ricarica progetto | | ActionTitles, UnloadProject; Visual Studio's Italian (Scarica progetto, Ricarica progetto) |
| region (the window's, Next Region) | area | | ActionTitles, NextRegion; plain Italian, apart from a code region |
| region (#region in code) | regione | | ActionTitles, GoToRegion; Microsoft Learn's C# Italian (#region) |
| stash (noun) | accantonamento | | ToolWindowWords, ChooseStashFirst; the noun of accantona, one word with it |
| stash Pop / Apply / Drop | Ripristina ed elimina / Applica / Elimina… | | ToolWindowWords, PopStash; plain Italian for what each does |
| Stashes (tab) | Accantonamenti | | ToolWindowWords, StashesTab; the noun of accantona |
| staged / partly staged (a changed file's tag) | in staging / in parte in staging | | VcsWords, StagedTag; Visual Studio's Italian Git docs (file in staging) |
| Unversioned Files | File senza versione | | ToolWindowWords, UnversionedGroup; plain Italian, as Italian Git writing says senza versione |
| severity: Low, Moderate, High, Critical | gravità: Bassa, Moderata, Alta, Critica | | ToolWindowWords, SeverityLow; NuGet's Italian Package Manager |
| downgrade | Effettua il downgrade | | ToolWindowWords, DowngradePackage; the English word, as Italian developers and Microsoft Learn's Italian write it |
| package source mapping | mapping delle origini dei pacchetti | | ToolWindowWords, SourceMapping; Microsoft Learn's NuGet Italian (mapping delle origini dei pacchetti) |
| Sources (NuGet tab) | Origini | | ToolWindowWords, SourcesTab; Visual Studio's Italian NuGet options (Origini pacchetti) |
| Prerelease (check box) | Includi versione preliminare | | ToolWindowWords, Prerelease; NuGet's Italian Package Manager (Includi versione preliminare) |
| Sign-off | Sign-off | keep | ToolWindowWords, SignOff; git's own word, as Italian developers write it |
| Vim's modes (NORMAL, INSERT, VISUAL…) | as Vim names them | keep | WindowWords, VimNormal; Vim's own words, as Vim writes them in every language |
| regex | espressione regolare (Regex on the toggle) | | TextSearch, RegexStopped; Microsoft Learn's .NET Italian (espressioni regolari) |
| sound cue | segnale acustico | | SettingsWords, SoundCuesLabel; Windows' Italian accessibility words |
| signposts (above types and members) | indicatori | | SettingsWords, SignpostsLabel; Passenger's own term, said in plain Italian, as no other program names it |
| Live Templates | Modelli dinamici | | SettingsWords, LiveTemplatesPage; plain Italian, after Visual Studio's frammenti di codice |
| Postfix Completion | Completamento postfisso | | SettingsWords, PostfixPage; completamento (above), with postfisso |
| screen reader | utilità per la lettura dello schermo | | SettingsWords, SoundCuesNote; Windows' Italian (utilità per la lettura dello schermo) |
| folding (Code Folding) | ripiegamento | | MenuTitles, Folding; plain Italian, apart from comprimi, the action |
| headless (Godot, a browser) | headless | keep | SettingsWords, GodotTestsWindowedNote; the English word, as Godot's and Chrome's Italian docs keep it |
| popup | popup | | SettingsWords, FindResultsNote; the English word, as Italian developers and Microsoft Learn's Italian write it |
| you (the reader, everywhere) | tu (tuo, ti, te) | | McpWords, AgentAskingTip; decisions.md, item 4 |
| untracked (Git) | non tracciato | | AssistWords; Italian Git writing (file non tracciati) |
| record (C#) | record | keep | AssistWords; Microsoft Learn's C# Italian keeps the keyword's name |
| hooks (Reqnroll) | hook | keep | AssistWords; the English word, as Reqnroll's docs and Italian developers write it |
| shading language | linguaggio di shading | | AssistWords; Godot's Italian docs |
| autoload (Godot) | autoload | keep | AssistWords, DebuggerWords Autoloads; Godot's own word, which its Italian editor keeps |
| Suppress (ESLint) | Elimina | | WebWords; plain Italian for what it does |
| fake / test doubles | oggetto fittizio / test double | | AssistWords; Italian testing writing (oggetto fittizio, test double) |
| previewer | anteprima | | XamlWords; Visual Studio's Italian and VS Code's Italian (Anteprima) |
| designer (WinForms) | finestra di progettazione | | DesignerCode, LiveTreeWords; Visual Studio's Italian (finestra di progettazione) |
| layer | livello | | XamlWords; the plain Italian word; Visual Studio's Italian writes it too |
| raw string | stringa raw | | AssistWords; Microsoft Learn's C# Italian (valori letterali stringa raw) |
| code-behind | code-behind | keep | XamlWords; the English word, as Italian developers and Microsoft Learn's Italian write it |
| source generator | generatore di origine | | AssistWords; Microsoft Learn's Italian (generatori di origine) |
| hit (a breakpoint's) / hit count | passaggio / numero di passaggi | | DebuggingWords HitCount; Visual Studio's Italian breakpoint settings (Numero di passaggi) |
| snapshot point | punto di snapshot | | DebuggingWords KindSnapshotPoint; snapshot (above), with punto as a breakpoint's |
| log message (tracepoint) | messaggio di log | | DebuggingWords LogMessage; plain Italian, with log as Italian developers write it |
| Suspend execution / Suspend If | Sospendi l’esecuzione / Sospendi se | | DebuggingWords; plain Italian, sospendi as Pause |
| user code / external code | codice utente / codice esterno | | DebuggingWords; Visual Studio's Italian call stack (codice esterno) and Just My Code (codice utente) |
| debuggee | programma in debug | | DebuggerWords; plain Italian; Italian has no noun for it |
| relay (device debugging) | relay | keep | DebuggerWords Relay*; the English word, as Italian developers and Microsoft Learn's Italian write it |
| boxing / unboxing | boxing / unboxing | keep | DebuggerWords; Microsoft Learn's C# Italian keeps them |
| Edit and Continue | Modifica e continuazione | | DebuggerWords LoadedWithoutEnc; Visual Studio's Italian (Modifica e continuazione) |
| heap | heap | keep | ProfilingWords, DebuggerWords; as Visual Studio's Italian and Italian developers write it |
| sample (profiler) | campione | | ProfilingWords; Microsoft Learn's profiling Italian (campionamento) |
| flame graph / hot spots | flame graph / punti critici | | ProfilingWords tabs; flame graph as Italian developers write it, Microsoft's grafico a fiamma aside; punti critici plain Italian |
| measure / arrange (layout passes) | misurazione / disposizione | | ProfilingWords; plain Italian for a layout's two passes |
| render (Avalonia, Godot) | rendering (renderer) | keep | ProfilingWords; the English word, as Italian developers and Microsoft Learn's Italian write it |
| retained bytes | byte trattenuti | | ProfilingWords; plain Italian |
| browser (a web browser) | browser | keep | DebuggingWords, DebuggerWords; the English word, as Italian developers and Microsoft Learn's Italian write it |
| binding (XAML) | binding | keep | LiveTreeWords; the English word, as Italian developers and Microsoft Learn's Italian write it |
| overlay (debug overlays) | overlay | keep | LiveTreeWords; the English word, as Italian developers and Microsoft Learn's Italian write it |
| profile (verb) / profiling | profilare / profilatura | | ProfilingWords; Microsoft Learn's Italian (profilatura) |
| Build images, as deployed / Fast (container Mode) | Compila immagini, come in distribuzione / Rapida (modalità rapida) | | LaunchWords ImagesMode, FastMode; plain Italian for each mode |
| Don't start (a service's Run does) | Non avviare | | LaunchWords StartsNothing; plain Italian |
| Use external console | Usa console esterna | | LaunchWords UseExternalConsole; plain Italian |
| run of several parts / part | più parti / parte | | LaunchWords SeveralPartsKind; Passenger's own term, said in plain Italian, as no other program names it |
| deploy (AppHost step) | distribuisci (distribuzione) | | LaunchWords, AppHostPipeline; Visual Studio's Italian (Distribuisci) |
| publisher (AppHost) | publisher | keep | BuildWords; Aspire's own word, which its Italian docs keep |
| push / fetch | push / fetch (esegui il push, esegui il fetch) | keep | BuildWords, VcsWords; the Fetch action is Fetch; Visual Studio's Italian Git window (Push, Fetch) |
| force push | forza push | | VcsWords ForcePushButton; plain Italian, with push |
| backing services | servizi di supporto | | LaunchWords KeepBackingServices; Microsoft Learn's Aspire Italian |
| dashboard (Aspire) | dashboard | keep | AspireWords, LaunchWords; the English word, as Italian developers and Microsoft Learn's Italian write it |
| prune / dangling image | Elimina inutilizzati / immagine dangling | | ContainerWords; Visual Studio's Italian Containers window (Elimina, immagini dangling) |
| healthy / health | integro / integrità | | ContainerWords, AspireWords; Microsoft Learn's Aspire Italian (integrità) |
| production (a connection) | produzione | | DatabaseWords; the plain Italian word; Visual Studio's Italian writes it too |
| time to live (Redis) | durata | | DatabaseWords; plain Italian for a TTL |
| statement (SQL) | istruzione | | DatabaseWords; Microsoft Learn's SQL Italian (istruzione) |
| commit / roll back (a transaction) | commit / rollback | keep | DatabaseWords; Microsoft Learn's SQL Italian keeps COMMIT and ROLLBACK |
| credential store | archivio credenziali | | DatabaseWords; Microsoft Learn's Italian (archivio credenziali) |
| test / continuous testing / coverage | test / test continuo / copertura | | TestingWords; the rows above |
| migration / startup project / design-time factory | migrazione / progetto di avvio / factory in fase di progettazione | | MigrationsWords; Microsoft Learn's EF Core Italian |
| scenario outline | schema dello scenario | | BddWords; Gherkin's Italian keyword (Schema dello scenario) |
| a diff (the view) | confronto (its content: diff) | | VcsWords; Visual Studio's Italian (Confronta), its content a diff |
| Godot addon (Passenger's) / Godot plugin | estensione / plugin | | GodotWording, Refusals NoGodotAddonIn; Godot's Italian editor (Plugin) |
| autoload (Godot) | autoload | keep | GodotWording; Godot's own word, which its Italian editor keeps |
| helper (Passenger's node in a game) | helper | | GodotWording HelperFailed; the English word, as Italian developers and Microsoft Learn's Italian write it |
| headless (a game) | headless (in modalità headless) | keep | GodotWording HeadlessUnseen; Godot's Italian docs keep headless |
| uniform (shader) / shading reference | uniform / riferimento dello shading | | GodotWording; Godot's Italian shader docs keep uniform |
| a mobile head (Mac Catalyst, Android) | destinazione | as MobileWords | Refusals NothingTrimmed; plain Italian for a build's target |
| seam (a fake's) | punto di innesto | | Refusals FakeNeedsSeam; plain Italian |
| instrumentation (Android tests) | strumentazione | | Refusals NoInstrumentation; Android's Italian docs (strumentazione) |
| SSH host key | chiave host SSH | | Refusals SshHostKeyUnknown; OpenSSH's Italian writing |
| Replace Them (the container replace question's button) | Sostituiscili | | ContainerWords, ReplaceThem; plain Italian |
| a menu path in a sentence | each step's title, " \| " between (Esegui \| Modifica configurazioni; a title's … kept or left as the English writes it) | | LaunchWords, ConfigurationPlace |
| moment (step back debugging) | momento |  | DebuggingWords, MomentOf; plain Italian |
| stop (where a debugged program stands) | arresto |  | DebuggingWords; the moment the debugger holds the program: Microsoft Learn's Italian says the debugger *si arresta* or *si interrompe* there, never *sosta* |
| past stop | arresto passato |  | DebuggingWords, GoingOnFromLiveStop; a stop is an *arresto* (above) |
| plot (a column across calls) | tracciare; tracciato |  | ToolWindowWords, PlotColumn; plain Italian (tracciare un grafico) |
| display (X's, which a window opens on); desktop session; X forwarding | schermo; sessione desktop; inoltro X |  | CommandLineWords, NoDisplaySet |
| class diagram (a .cd file, shown in the Dependency Map) | diagramma delle classi |  | MapWords, DiagramHeading |
| compartment (a type's box's group of fields, properties, methods or events) | compartimento |  | MapWords, KindCompartment |
| interceptor (C#, the method that runs in place of a call) | intercettore |  | ActionTitles, GoToInterceptor; Microsoft Learn's Italian (intercettori) |
