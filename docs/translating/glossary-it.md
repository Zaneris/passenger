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

- A term here is the translation, wherever the English says it, in every file: the nine languages each read one way.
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
| project | progetto |  | a .csproj or other project file |
| solution folder | cartella della soluzione |  | a folder inside a solution |
| open folder | cartella aperta |  | the folder the window has open |
| file | file |  |  |
| folder | cartella |  |  |
| path | percorso |  | a file's place on disk |
| item | elemento |  | a file a project includes (New Item) |
| reference | riferimento |  | a project's, package's or assembly's |
| target framework | framework di destinazione |  | net10.0 and the like |
| template | modello |  | a project or item template |
| workload | carico di lavoro |  | a .NET workload (Android, iOS) |
| SDK | SDK | keep | the .NET SDK |
| runtime | runtime |  | the .NET runtime |

### Build and run

| English | Italiano | Keep | Note |
|---|---|---|---|
| build | build (n.), compila (v.) |  | noun; and the verb (Build Solution), as Visual Studio's Italian menu (Compila soluzione) and Microsoft Learn's Italian (configurazione della build) write them |
| rebuild | ricompila |  | Rebuild Solution |
| clean | pulisci |  | Clean Solution |
| run | esegui; Esecuzione (window) |  | the verb; the Run window takes the noun |
| run configuration | configurazione di esecuzione |  | what Run and Debug start |
| launch profile | profilo di avvio |  | launchSettings.json's profiles |
| startup project | progetto di avvio |  |  |
| build configuration | configurazione della build |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | pubblica |  |  |
| deploy | distribuisci |  |  |
| output | output |  | a build's or a program's |
| console | console |  |  |
| terminal | terminale |  | also the Terminal window |
| process | processo |  | a running program's |
| program | programma |  |  |
| app | app |  |  |
| environment variable | variabile di ambiente |  |  |
| device | dispositivo |  | a phone, tablet or this machine |
| emulator | emulatore |  | Android's |
| simulator | simulatore |  | an iOS simulator |

### Debugging

| English | Italiano | Keep | Note |
|---|---|---|---|
| debug | esegui il debug; Debug (window) |  | the verb; the Debug window |
| debugger | debugger |  |  |
| breakpoint | punto di interruzione |  | Visual Studio's Italian, shown every day (finestra Punti di interruzione) |
| method breakpoint | punto di interruzione del metodo |  |  |
| data breakpoint | punto di interruzione dati |  | breaks when a value changes; Visual Studio's Italian (Debug › Nuovo punto di interruzione › Punto di interruzione dati) |
| condition | condizione |  | a breakpoint's; Visual Studio's Italian breakpoint settings (Condizioni) |
| tracepoint | punto di analisi |  | a breakpoint that logs a message |
| exception | eccezione |  |  |
| exception settings | impostazioni eccezioni |  |  |
| watch | espressione di controllo |  | an expression watched while paused; Visual Studio's Italian window (Espressioni di controllo) |
| evaluate expression | valuta espressione |  |  |
| expression | espressione |  |  |
| value | valore |  |  |
| variable | variabile |  |  |
| local variable | variabile locale |  | also the Locals; Visual Studio's Italian window (Variabili locali) |
| call stack | stack di chiamate |  | the Frames; Visual Studio's Italian window (Stack di chiamate) |
| frame (stack) | frame |  | a stack frame |
| thread | thread |  | as Visual Studio's Italian and Italian developers write it |
| step over | esegui istruzione/routine |  | Visual Studio's Italian Debug menu, as are step into and step out |
| step into | esegui istruzione |  |  |
| step out | esci da istruzione/routine |  |  |
| smart step into | esegui istruzione intelligente |  | chooses which call to step into |
| run to cursor | esegui fino al cursore |  |  |
| set next statement | imposta istruzione successiva |  |  |
| Just My Code | Just My Code | keep |  |
| attach to process | connetti a processo |  | Visual Studio's Italian Debug menu (Connetti a processo) |
| detach | scollega |  |  |
| pause | sospendi |  | Pause Program |
| resume | riprendi |  | Resume Program |
| stop | arresta |  | the Stop action, which ends a run |
| restart | riavvia |  |  |
| Hot Reload | Ricaricamento rapido |  | applies code changes to a running app; Microsoft's own Italian name (decisions.md) |
| Step Back | passo indietro |  | goes back to a recorded moment; the name of Visual Studio's Italian IntelliTrace button for the same move (Passo indietro, Alt+[) |
| Step Forward | passo avanti |  | Visual Studio's Italian IntelliTrace button (Passo avanti, Alt+]) |
| Record Calls | registra chiamate |  | turns step back debugging's recording on |
| step back debugging | debug a passi indietro |  | the feature's name, after its Passo indietro; never *debug cronologico*, Visual Studio's Italian for IntelliTrace's historical debugging (decisions.md). Italian writing has no settled word for it (*debugging reversibile* is academic), so the name stays the one its action gives |
| decompile | decompila |  |  |
| Compiled Code | Codice compilato |  | tool window: IL and decompiled C# |
| module | modulo |  | a loaded assembly (Modules) |
| symbol | simbolo |  | a code symbol; debug symbols |
| Live Visual Tree | Struttura ad albero visuale attiva |  | tool window: a running app's elements |
| Select Element | Seleziona elemento |  | picks an element in the running app |
| inspector | ispettore |  | Passenger's part inside a running app |

### Code

| English | Italiano | Keep | Note |
|---|---|---|---|
| code | codice |  |  |
| refactor | refactoring (n.), effettua il refactoring (v.) |  | Refactor This… |
| rename | rinomina |  |  |
| extract method | estrai metodo |  |  |
| inline | imposta come inline |  |  |
| change signature | cambia firma |  |  |
| safe delete | eliminazione sicura |  |  |
| move | sposta |  | Move… (a type, a file) |
| pull members up / push members down | sposta membri in alto / sposta membri in basso |  |  |
| optimize imports | ottimizza import |  | removes and sorts the usings |
| code cleanup | pulizia del codice |  |  |
| reformat code | riformatta codice |  |  |
| context actions | azioni contestuali |  | Show Context Actions |
| completion | completamento codice |  | the code completion list |
| parameter info | informazioni parametri |  |  |
| go to declaration | vai a dichiarazione |  |  |
| find usages | trova utilizzi |  |  |
| usage | utilizzo |  |  |
| hierarchy | gerarchia |  | Call Hierarchy, Type Hierarchy |
| declaration | dichiarazione |  |  |
| definition | definizione |  |  |
| implementation | implementazione |  |  |
| namespace | spazio dei nomi |  | Visual Studio's and Microsoft Learn's Italian |
| type | tipo |  | a code type (class, struct) |
| class | classe |  |  |
| interface | interfaccia |  |  |
| struct | struct | keep |  |
| enum | enumerazione |  |  |
| member | membro |  |  |
| method | metodo |  |  |
| function | funzione |  |  |
| property | proprietà |  |  |
| field | campo |  |  |
| event | evento |  |  |
| parameter | parametro |  |  |
| argument | argomento |  |  |
| attribute | attributo |  | a C# attribute; an XML attribute is the language's own word for one |
| keyword | parola chiave |  |  |
| statement | istruzione |  |  |
| generated code | codice generato |  |  |
| source generator | generatore di origine |  |  |
| analyzer | analizzatore |  |  |
| language server | server di linguaggio |  |  |
| error | errore |  |  |
| warning | avviso |  |  |
| Problems | Problemi |  | tool window |
| solution-wide analysis | analisi dell’intera soluzione |  |  |
| code clones | cloni del codice |  | Find Code Clones |
| Dependency Map | Mappa delle dipendenze |  | tool window |

### The editor

| English | Italiano | Keep | Note |
|---|---|---|---|
| editor | editor |  |  |
| tab | scheda |  | an editor's tab |
| split | dividi; annulla divisione |  | Split Right, Unsplit |
| caret | cursore |  | the text cursor |
| selection | selezione |  |  |
| line | riga |  | a line of text |
| column | colonna |  | a column of text or of a table |
| line break | interruzione di riga |  |  |
| indent | rientro |  | indentation |
| whitespace | spazio vuoto |  | Show Whitespaces |
| soft wrap | ritorno a capo automatico |  |  |
| collapse, expand | comprimi, espandi |  | folding |
| bookmark | segnalibro |  |  |
| gutter | margine |  | the editor's margin of marks |
| encoding | codifica |  | a file's |
| undo, redo | annulla, ripeti |  |  |
| copy, paste, cut | copia, incolla, taglia |  |  |
| save, save all | salva, salva tutto |  |  |
| open, close | apri, chiudi |  |  |
| reload | ricarica |  |  |
| delete | elimina |  | a file, a row: gone |
| remove | rimuovi |  | from a list or a project: kept elsewhere |
| add | aggiungi |  |  |
| new | nuovo |  | New File, New Project |
| duplicate | duplica |  |  |
| comment | commento |  | a code comment |
| find, replace | trova, sostituisci |  |  |
| find in files | cerca nei file |  |  |
| find action | trova azione |  |  |
| go to | vai a |  | Go to File, Go to Line, Go to Symbol |
| navigate | Naviga |  | the menu |
| preview | anteprima |  | XAML, Markdown, HTML preview |
| designer | finestra di progettazione |  | View Designer |
| Toolbox | Casella degli strumenti |  | tool window; Visual Studio's Italian, shown every day in a designer |
| control | controllo |  | a UI control |
| element | elemento |  | a XAML or UI element |
| binding | binding |  | a data binding |
| read-only | di sola lettura |  |  |

### The window

| English | Italiano | Keep | Note |
|---|---|---|---|
| tool window | finestra degli strumenti |  | Microsoft Learn's Italian (Visual Studio's tool windows) |
| Explorer | Esplora risorse |  | tool window: the folder's and solution's files |
| Structure | Struttura |  | tool window: the file's outline |
| stripe | barra laterale |  | the bars of tool window buttons down the window's sides |
| layout | layout |  |  |
| dock, float, pin | ancora, rendi mobile, blocca |  |  |
| toolbar | barra degli strumenti |  |  |
| status bar | barra di stato |  |  |
| menu | menu |  |  |
| context menu | menu di scelta rapida |  | Microsoft's Italian, in every Learn page that names one |
| dialog | finestra di dialogo |  |  |
| window | finestra |  |  |
| action | azione |  | an IDE command |
| shortcut | scelta rapida |  | a key that runs an action |
| keymap | mappatura della tastiera |  |  |
| Welcome | Benvenuto |  | the start page |
| recent | recenti |  | Recent Files, Recent Solutions |
| What's New | Novità |  |  |
| update | aggiornamento (n.), aggiorna (v.) |  | Passenger's own update |
| Restart to Update | Riavvia per aggiornare |  |  |
| download | scarica |  |  |
| install, uninstall | installa, disinstalla |  |  |
| sign in | accedi |  |  |
| password | password |  |  |
| browser | browser |  |  |

### Settings and the look

| English | Italiano | Keep | Note |
|---|---|---|---|
| Settings | Impostazioni |  | the dialog, and its pages |
| setting, option | impostazione, opzione |  | a row of Settings |
| Apply, Cancel, OK | Applica, Annulla, OK |  | a dialog's buttons |
| Appearance | Aspetto |  | Settings page |
| theme | tema |  |  |
| dark, light | scuro, chiaro |  | a theme's variant |
| color scheme | combinazione di colori |  | the code's colors |
| icon theme | tema di icone |  |  |
| font, font size | tipo di carattere, dimensioni del carattere |  |  |
| display scale | scala di visualizzazione |  |  |
| high contrast | contrasto elevato |  |  |
| language | lingua |  | the language a person reads (Settings \| General \| Language) |
| programming language | linguaggio |  | C#, XAML, GDScript |
| system | sistema |  | as in "System follows your system's languages" |

### Trust and agents

| English | Italiano | Keep | Note |
|---|---|---|---|
| trusted folder | cartella attendibile |  |  |
| trust | considera attendibile |  | Trust Folder |
| untrusted | non attendibile |  |  |
| agent | agente |  | a coding agent connected over MCP |
| MCP server | server MCP |  |  |
| tool | strumento |  | an agent's MCP tool |
| allow, deny | consenti, nega |  | an agent's question |
| Local History | Cronologia locale |  |  |
| change set | insieme di modifiche |  | an entry of Local History |
| label | etichetta |  | Put Label |

### Git

| English | Italiano | Keep | Note |
|---|---|---|---|
| repository | repository |  |  |
| commit | commit (n.), esegui il commit (v.) |  | noun and verb, as Visual Studio's Italian Git window (Eseguire un commit Git) and Italian developers write it |
| amend | modifica il commit |  | change the last commit |
| push | push (n.), esegui il push (v.) |  | as Visual Studio's Italian Git menu and window show it (Push) and its Italian docs write the verb |
| pull | pull (n.), esegui il pull (v.) |  | as Visual Studio's Italian Git menu and window show it (Pull) |
| fetch | fetch (n.), esegui il fetch (v.) |  | Visual Studio's Italian Git menu and window show Fetch, and its Italian docs write *eseguire il fetch*; never *recupera*, which reads as getting something back |
| branch | ramo |  | Visual Studio's Italian Git docs and window (ramo locale, ramo remoto) |
| tag | tag |  | a Git tag |
| remote | remoto |  |  |
| merge | merge (n.), esegui il merge (v.) |  | Visual Studio's Italian Git docs (conflitti di merge, eseguire il merge) |
| rebase | esegui il rebase |  |  |
| cherry-pick | cherry-pick |  |  |
| stash, unstash | accantona (stash), ripristina accantonamento |  |  |
| stage, unstage | esegui lo staging, annulla lo staging |  | Git's index; Visual Studio's Italian docs write *file in staging*, *effettuare lo staging* |
| conflict | conflitto |  |  |
| resolve | risolvi |  |  |
| Accept Yours, Accept Theirs | Accetta la tua, Accetta la loro |  | a conflict's sides: the branch checked out, the one coming in; Passenger's own buttons, beside La tua versione, so the words say whose side each takes |
| working tree | albero di lavoro |  | the files checked out |
| worktree | worktree | keep | git worktree |
| diff | diff |  | Show Diff; Visual Studio's Italian docs keep it (visualizzazione diff) |
| compare | confronta |  | Compare Files, Compare with Branch |
| revision | revisione |  |  |
| history | cronologia |  | Show History, the log |
| roll back | ripristina |  | Rollback Lines: put lines back as committed |
| revert | annulla (revert) |  | a commit undone by a new one |
| check out | esegui il checkout |  |  |
| clone | clona |  |  |
| annotate | annota |  | Annotate with Git Blame |
| submodule | sottomodulo |  |  |
| detached HEAD | HEAD scollegato |  |  |
| signing | firma |  | Commit Signing |

### Packages and tests

| English | Italiano | Keep | Note |
|---|---|---|---|
| package | pacchetto |  | a NuGet package |
| feed | feed |  | a NuGet feed |
| version | versione |  |  |
| vulnerability | vulnerabilità |  |  |
| deprecated | deprecato |  |  |
| transitive | transitivo |  | a package another brings in |
| restore | ripristina |  | NuGet's restore |
| user secrets | segreti utente |  | Manage User Secrets |
| development certificate | certificato di sviluppo |  | the HTTPS one |
| test | test |  |  |
| Unit Tests | Unit test |  | tool window |
| test session | sessione di test |  |  |
| continuous testing | test continuo |  | the practice, singular (*Il test continuo è attivo*), as Italian writing names continuous testing; never *test continui* for it |
| coverage | copertura |  | Coverage window; Visual Studio's Italian window (Risultati della copertura del codice); never *code coverage* in a sentence |
| passed, failed, skipped | superato, non riuscito, ignorato |  | a test's outcome |
| step definition | definizione di passaggio |  | a Reqnroll binding |
| Step Library | Libreria dei passaggi |  | tool window |
| feature file, scenario, step | file di funzionalità, scenario, passaggio |  | Gherkin's |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | Italiano | Keep | Note |
|---|---|---|---|
| container | container | keep | a Docker or OCI container, plural *i container*, its image an *immagine del container*, the tool window Container: Italian developers write *container*, Docker's own word, which no Italian Docker doc translates, so it wins over Visual Studio's Italian *contenitore*. Another product's container keeps its own word: a Windows Forms container control (*contenitori* in the Toolbox, *contenitori divisi*), an Apple app's data container (*contenitore di dati*) |
| image | immagine |  | a container image |
| service | servizio |  | a Compose or .NET service |
| replica | replica |  |  |
| resource | risorsa |  | an Aspire resource |
| orchestration | orchestrazione |  | Add Aspire Orchestration |
| dashboard | dashboard |  |  |
| logs, traces, metrics | log, tracce, metriche |  |  |
| structured logs | log strutturati |  |  |
| telemetry | telemetria |  |  |
| endpoint | endpoint |  |  |
| request, response | richiesta, risposta |  |  |
| port | porta |  |  |
| volume | volume |  | a container volume |

### Profiling

| English | Italiano | Keep | Note |
|---|---|---|---|
| Performance Profiler | Profiler prestazioni |  | tool window |
| profile | profila |  | the verb: run under the profiler |
| snapshot | snapshot |  | as Visual Studio's Italian (IntelliTrace, memory) writes it |
| memory snapshot | snapshot della memoria |  | Get Memory Snapshot |
| heap | heap |  | as Visual Studio's Italian and Italian developers write it |
| allocation | allocazione |  |  |
| recording | registrazione |  |  |

### Databases

| English | Italiano | Keep | Note |
|---|---|---|---|
| database | database |  |  |
| DB Deck | Ponte DB |  | Passenger's database tool window: the language's short form for database, and a ship's deck |
| connection | connessione |  | a database connection |
| connection string | stringa di connessione |  |  |
| table, row | tabella, riga |  |  |
| query | query |  |  |
| schema | schema |  |  |
| migration | migrazione |  | an EF Core migration |

### Godot

| English | Italiano | Keep | Note |
|---|---|---|---|
| game | gioco |  | a Godot game |
| scene, node, script | scena, nodo, script |  | as Godot's editor names them |
| signal | segnale |  |  |
| shader | shader |  |  |
| addon | estensione |  | Passenger's Godot addon |
| export, export template | esportazione, modello di esportazione |  |  |
| game loop | ciclo di gioco |  | Pause Game Loop |
| frame (game) | fotogramma |  | a game's frame (Next Frame) |
| Godot's editor | editor di Godot |  | the person's Godot editor |

## Added while translating

| English | Italiano | Keep | First at (file, key) |
|---|---|---|---|
| Live Visual Tree | Albero visuale attivo | | ToolWindowTitles, LiveTree (Visual Studio's long form passes a title's bound; used everywhere) |
| Find (tool window) | Ricerca | | ToolWindowTitles, Find |
| X Tool Window (action showing it) | Finestra X | | ActionTitles, ShowBuild (Finestra Build) |
| Explorer (Windows' file manager) | Esplora file | | SharedWords, Explorer |
| File Manager (Linux) | Gestore file | | SharedWords, FileManager |
| Switcher | Selettore | | ActionTitles, Switcher |
| Search Everywhere | Cerca ovunque | | ActionTitles, GoToEverything |
| Toggle X (title) | Attiva/disattiva X | | ActionTitles, ToggleBookmark |
| occurrence | occorrenza | | ActionTitles, NextOccurrence |
| match (a search's) | corrispondenza | | NavigationWords, Matches |
| design-time build | build in fase di progettazione | | WindowWords, WaitingToRename |
| Trash | Cestino | | EditorWords, DeletedOutright |
| unload / reload project | Scarica progetto / Ricarica progetto | | ActionTitles, UnloadProject |
| region (the window's, Next Region) | area | | ActionTitles, NextRegion |
| region (#region in code) | regione | | ActionTitles, GoToRegion |
| stash (noun) | accantonamento | | ToolWindowWords, ChooseStashFirst |
| stash Pop / Apply / Drop | Ripristina ed elimina / Applica / Elimina… | | ToolWindowWords, PopStash |
| Stashes (tab) | Accantonamenti | | ToolWindowWords, StashesTab |
| staged / unstaged (groups) | In staging / Non in staging | | ToolWindowWords, StagedGroup |
| Unversioned Files | File senza versione | | ToolWindowWords, UnversionedGroup |
| severity: Low, Moderate, High, Critical | gravità: Bassa, Moderata, Alta, Critica | | ToolWindowWords, SeverityLow |
| downgrade | Effettua il downgrade | | ToolWindowWords, DowngradePackage |
| package source mapping | mapping delle origini dei pacchetti | | ToolWindowWords, SourceMapping |
| Sources (NuGet tab) | Origini | | ToolWindowWords, SourcesTab |
| Prerelease (check box) | Includi versione preliminare | | ToolWindowWords, Prerelease |
| Sign-off | Sign-off | keep | ToolWindowWords, SignOff |
| Vim's modes (NORMAL, INSERT, VISUAL…) | as Vim names them | keep | WindowWords, VimNormal |
| regex | espressione regolare (Regex on the toggle) | | TextSearch, RegexStopped |
| sound cue | segnale acustico | | SettingsWords, SoundCuesLabel |
| signposts (above types and members) | indicatori | | SettingsWords, SignpostsLabel |
| Live Templates | Modelli dinamici | | SettingsWords, LiveTemplatesPage |
| Postfix Completion | Completamento postfisso | | SettingsWords, PostfixPage |
| screen reader | utilità per la lettura dello schermo | | SettingsWords, SoundCuesNote |
| folding (Code Folding) | ripiegamento | | MenuTitles, Folding |
| headless (Godot, a browser) | headless | keep | SettingsWords, GodotTestsWindowedNote |
| popup | popup | | SettingsWords, FindResultsNote |
| you (the reader, everywhere) | tu (tuo, ti, te) | | McpWords, AgentAskingTip |
| untracked (Git) | non tracciato | | AssistWords |
| record (C#) | record | keep | AssistWords |
| hooks (Reqnroll) | hook | keep | AssistWords |
| shading language | linguaggio di shading | | AssistWords |
| autoload (Godot) | autoload | keep | AssistWords, DebuggerWords Autoloads |
| Suppress (ESLint) | Elimina | | WebWords |
| fake / test doubles | oggetto fittizio / test double | | AssistWords |
| previewer | anteprima | | XamlWords |
| designer (WinForms) | finestra di progettazione | | DesignerCode, LiveTreeWords |
| layer | livello | | XamlWords |
| raw string | stringa raw | | AssistWords |
| code-behind | code-behind | keep | XamlWords |
| source generator | generatore di origine | | AssistWords |
| hit (a breakpoint's) / hit count | passaggio / numero di passaggi | | DebuggingWords HitCount; Visual Studio's Italian breakpoint settings (Numero di passaggi) |
| snapshot point | punto di snapshot | | DebuggingWords KindSnapshotPoint |
| log message (tracepoint) | messaggio di log | | DebuggingWords LogMessage |
| Suspend execution / Suspend If | Sospendi l’esecuzione / Sospendi se | | DebuggingWords |
| user code / external code | codice utente / codice esterno | | DebuggingWords |
| debuggee | programma in debug | | DebuggerWords |
| relay (device debugging) | relay | keep | DebuggerWords Relay* |
| boxing / unboxing | boxing / unboxing | keep | DebuggerWords |
| Edit and Continue | Modifica e continuazione | | DebuggerWords LoadedWithoutEnc |
| heap | heap | keep | ProfilingWords, DebuggerWords |
| sample (profiler) | campione | | ProfilingWords |
| flame graph / hot spots | grafico a fiamma / punti critici | | ProfilingWords tabs |
| measure / arrange (layout passes) | misurazione / disposizione | | ProfilingWords |
| render (Avalonia, Godot) | rendering (renderer) | keep | ProfilingWords |
| retained bytes | byte trattenuti | | ProfilingWords |
| browser (a web browser) | browser | keep | DebuggingWords, DebuggerWords |
| binding (XAML) | binding | keep | LiveTreeWords |
| overlay (debug overlays) | overlay | keep | LiveTreeWords |
| profile (verb) / profiling | profilare / profilatura | | ProfilingWords |
| Build images, as deployed / Fast (container Mode) | Compila immagini, come in distribuzione / Rapida (modalità rapida) | | LaunchWords ImagesMode, FastMode |
| Don't start (a service's Run does) | Non avviare | | LaunchWords StartsNothing |
| Use external console | Usa console esterna | | LaunchWords UseExternalConsole |
| run of several parts / part | più parti / parte | | LaunchWords SeveralPartsKind |
| deploy (AppHost step) | distribuisci (distribuzione) | | LaunchWords, AppHostPipeline |
| publisher (AppHost) | publisher | keep | BuildWords |
| push / fetch | push / fetch (esegui il push, esegui il fetch) | keep | BuildWords, VcsWords; the Fetch action is Fetch |
| force push | forza push | | VcsWords ForcePushButton |
| backing services | servizi di supporto | | LaunchWords KeepBackingServices |
| dashboard (Aspire) | dashboard | keep | AspireWords, LaunchWords |
| prune / dangling image | Elimina inutilizzati / immagine dangling | | ContainerWords |
| healthy / health | integro / integrità | | ContainerWords, AspireWords |
| production (a connection) | produzione | | DatabaseWords |
| time to live (Redis) | durata | | DatabaseWords |
| statement (SQL) | istruzione | | DatabaseWords |
| commit / roll back (a transaction) | commit / rollback | keep | DatabaseWords |
| credential store | archivio credenziali | | DatabaseWords |
| test / continuous testing / coverage | test / test continuo / copertura | | TestingWords |
| migration / startup project / design-time factory | migrazione / progetto di avvio / factory in fase di progettazione | | MigrationsWords |
| scenario outline | schema dello scenario | | BddWords |
| a diff (the view) | confronto (its content: diff) | | VcsWords |
| Godot addon (Passenger's) / Godot plugin | estensione / plugin | | GodotWording, Refusals NoGodotAddonIn |
| autoload (Godot) | autoload | keep | GodotWording |
| helper (Passenger's node in a game) | helper | | GodotWording HelperFailed |
| headless (a game) | headless (in modalità headless) | keep | GodotWording HeadlessUnseen |
| uniform (shader) / shading reference | uniform / riferimento dello shading | | GodotWording |
| a mobile head (Mac Catalyst, Android) | destinazione | as MobileWords | Refusals NothingTrimmed |
| seam (a fake's) | punto di innesto | | Refusals FakeNeedsSeam |
| instrumentation (Android tests) | strumentazione | | Refusals NoInstrumentation |
| SSH host key | chiave host SSH | | Refusals SshHostKeyUnknown |
| Install .NET SDK… (title, in prose too) | Installa .NET SDK… | | Refusals AgentInstalls |
| Replace Them (the container replace question's button) | Sostituiscili | | ContainerWords, ReplaceThem |
| a menu path in a sentence | each step's title, " \| " between (Esegui \| Modifica configurazioni; a title's … kept or left as the English writes it) | | LaunchWords, ConfigurationPlace |
| moment (step back debugging) | momento |  | DebuggingWords, MomentOf |
| stop (where a debugged program stands) | arresto |  | DebuggingWords; the moment the debugger holds the program: Microsoft Learn's Italian says the debugger *si arresta* or *si interrompe* there, never *sosta* |
| past stop | arresto passato |  | DebuggingWords, GoingOnFromLiveStop |
| plot (a column across calls) | tracciare; tracciato |  | ToolWindowWords, PlotColumn |
