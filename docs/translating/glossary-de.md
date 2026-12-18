# Glossary: German (de)

Passenger's words in Deutsch: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**Address: du.** Passenger speaks to the reader as German developers speak to one another: *du*, written lowercase
(*du*, *dein*, *dir*, *dich*), never *Sie*. It is a colleague's word, not a formal letter's. A capital *Sie* or *Ihr*
is never written, even as the third person after a colon or at a sentence's start, where a reader takes it for the
formal *Sie*: name what it stands for (*Die Datei wurde gelöscht*) or join the clause so it is lower case (*… und
wurde gelöscht*, *…, denn sie beginnt …*); `just xlf check de` warns on one. An instruction is the imperative, with the
*-e* where the verb takes one (*Wähle*, *Öffne*, *Speichere*, *Füge … hinzu*) and a strong verb's own (*Gib … ein*,
*Sieh*, *Lies*, *Nimm*, *Lass*); a question asks *du* (*Möchtest du die Änderungen verwerfen?*); a clause conjugates
for it (*bis du ihm vertraust*). Most of Passenger's words address nobody and need no pronoun.

**Titles** (menus, actions, buttons, tool windows, dialog titles) stay an infinitive phrase with the verb last, as
Microsoft's German does: *Datei öffnen*, *Projektmappe erstellen*, *Verwendungen suchen*; never an imperative
(*Öffne*), which is a sentence's. German capitalizes its nouns and nothing else: no English Title Case.

**Compounds** are written solid, or with a hyphen where one part is a name, an abbreviation or an English word:
*Haltepunkt*, *MCP-Server*, *NuGet-Paket*, *Git-Repository*, *C#-Datei*, *DB-Deck*.

**Quotation marks** around a name are „…“ (U+201E, U+201C), CLDR's for German: `„{name}“`. Number formatting is the
culture's own (the `{n, number}` arguments write it); never type a number's separators.

**Length:** German runs about a third longer than English. Titles are tight: of two right words take the shorter
(*Ausführen* rather than *Ausführung starten*).

**Plurals:** `one`, `other` (CLDR): `one` is exactly 1, `other` everything else.

## Using this glossary

- A term here is the translation, wherever the English says it, in every file: the eleven languages each read one way.
  The English column is how Passenger says it; the note says what it is in Passenger where the word alone could mislead.
- **Keep** says `keep` for a word written exactly as in English (Latin letters, its own capitals), `translit` (Hindi,
  Punjabi) for the English word written in the language's script, as the language's developers say it.
- Names of products, programs, formats and code are never translated (README.md, "What stays as written"), and are not
  listed here.
- **How each term is weighed:** Visual Studio's German where Visual Studio shows it every day (*Haltepunkt*,
  *Projektmappe*, *Aufrufliste*, *Prozedurschritt*), and the English word where German developers write it and
  Visual Studio's German writes it too or has none (*Build*, *Commit*, *Branch*, *Repository*, *Thread*, *Heap*), each
  such row's note saying why. Another program's own German wins for its own things: Godot's editor and docs say *Node*,
  *Szene*, *Skript*. The sources are Microsoft Learn's German pages, Visual Studio's German menus and windows as
  Microsoft documents them, Godot's German editor and docs, and German .NET writing; one term is one word everywhere.
- A term that is missing: choose it by the same sources and rules (Microsoft's terminology for Visual Studio first,
  then what the language's developers say), and add it under "Added while translating" at the end of this file, with
  the file and key where it first appears, in the change that first uses it, so every translation after uses it too.
- Plural forms, quotation marks and spacing follow the conventions above; a title (a menu, an action, a tool window, a
  button) follows the title style above, a sentence the sentence style.

## Terms (302)


### Solutions and projects

| English | Deutsch | Keep | Note |
|---|---|---|---|
| solution | Projektmappe |  | a .sln or .slnx and the projects it lists; Visual Studio's German, shown every day (Projektmappen-Explorer) |
| Solution (the Explorer's view) | Projekte |  | the view switch naming the view of the solution's projects, beside Dateien: Projektmappe runs past its room |
| project | Projekt |  | a .csproj or other project file |
| solution folder | Projektmappenordner |  | a folder inside a solution |
| open folder | geöffneter Ordner |  | the folder the window has open |
| file | Datei |  |  |
| folder | Ordner |  |  |
| path | Pfad |  | a file's place on disk |
| item | Element |  | a file a project includes (New Item) |
| reference | Verweis |  | a project's, package's or assembly's; Visual Studio's German, shown every day (Verweis hinzufügen) |
| target framework | Zielframework |  | net10.0 and the like |
| template | Vorlage |  | a project or item template |
| workload | Workload |  | a .NET workload (Android, iOS); Visual Studio Installer's word, and German developers' |
| SDK | SDK | keep | the .NET SDK |
| runtime | Runtime |  | the .NET runtime; as Microsoft Learn's German and German developers write it |

### Build and run

| English | Deutsch | Keep | Note |
|---|---|---|---|
| build | Build (n.), erstellen (v.) |  | noun; and the verb (Build Solution); the noun as Visual Studio's German Output says it (Build: 1 erfolgreich), the verb as its Build menu |
| rebuild | neu erstellen |  | Rebuild Solution |
| clean | bereinigen |  | Clean Solution |
| run | ausführen; Ausführen (window) |  | the verb; the Run window takes the noun |
| run configuration | Ausführungskonfiguration |  | what Run and Debug start; Passenger's own; ausführen as Visual Studio's Ohne Debuggen ausführen |
| launch profile | Startprofil |  | launchSettings.json's profiles |
| startup project | Startprojekt |  |  |
| build configuration | Buildkonfiguration |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | veröffentlichen |  |  |
| deploy | bereitstellen |  |  |
| output | Ausgabe |  | a build's or a program's |
| console | Konsole |  |  |
| terminal | Terminal |  | also the Terminal window |
| process | Prozess |  | a running program's |
| program | Programm |  |  |
| app | App |  |  |
| environment variable | Umgebungsvariable |  |  |
| device | Gerät |  | a phone, tablet or this machine |
| emulator | Emulator |  | Android's |
| simulator | Simulator |  | an iOS simulator |

### Debugging

| English | Deutsch | Keep | Note |
|---|---|---|---|
| debug | debuggen; Debuggen (window) |  | the verb; the Debug window |
| debugger | Debugger |  | as Visual Studio and German developers write it |
| breakpoint | Haltepunkt |  | Visual Studio's German, shown every day; never Breakpoint |
| method breakpoint | Methodenhaltepunkt |  |  |
| data breakpoint | Datenhaltepunkt |  | breaks when a value changes |
| condition | Bedingung |  | a breakpoint's |
| tracepoint | Ablaufverfolgungspunkt |  | a breakpoint that logs a message; Visual Studio's German, shown every day (Ablaufverfolgungspunkt einfügen) |
| exception | Ausnahme |  |  |
| exception settings | Ausnahmeeinstellungen |  |  |
| watch | Überwachung |  | an expression watched while paused; Visual Studio's German, shown every day (the Überwachen windows) |
| evaluate expression | Ausdruck auswerten |  |  |
| expression | Ausdruck |  |  |
| value | Wert |  |  |
| variable | Variable |  |  |
| local variable | lokale Variable |  | also the Locals |
| call stack | Aufrufliste |  | the Frames; Visual Studio's German, shown every day (the Aufrufliste window) |
| frame (stack) | Frame |  | a stack frame; as German developers write it (Stackframe) |
| thread | Thread |  | as Visual Studio's Threads window and German developers write it |
| step over | Prozedurschritt |  | Visual Studio's German, shown every day |
| step into | Einzelschritt |  | Visual Studio's German, shown every day |
| step out | Ausführen bis Rücksprung |  | Visual Studio's German, shown every day |
| smart step into | Intelligenter Einzelschritt |  | chooses which call to step into |
| run to cursor | Ausführen bis Cursor |  |  |
| set next statement | Nächste Anweisung festlegen |  |  |
| Just My Code | Nur eigenen Code |  | Visual Studio's German, shown every day (Debuggen | Optionen) |
| attach to process | An Prozess anhängen |  |  |
| detach | trennen |  |  |
| pause | anhalten |  | Pause Program |
| resume | fortsetzen |  | Resume Program |
| stop | beenden |  |  |
| restart | neu starten |  |  |
| Hot Reload | Hot Reload | keep | applies code changes to a running app; decision 8: Microsoft keeps it English in German |
| Step Back | Schritt zurück |  | goes back to a recorded moment |
| Step Forward | Schritt vor |  |  |
| Record Calls | Aufrufe aufzeichnen |  | turns step back debugging's recording on |
| step back debugging | Schritt-zurück-Debugging |  | the feature's name; never historical debugging |
| decompile | dekompilieren |  |  |
| Compiled Code | Kompilierter Code |  | tool window: IL and decompiled C# |
| module | Modul |  | a loaded assembly (Modules) |
| symbol | Symbol |  | a code symbol; debug symbols |
| Live Visual Tree | Visuelle Livestruktur |  | tool window: a running app's elements; Visual Studio's German, shown every day |
| Select Element | Element auswählen |  | picks an element in the running app |
| inspector | Inspektor |  | Passenger's part inside a running app |

### Code

| English | Deutsch | Keep | Note |
|---|---|---|---|
| code | Code |  |  |
| refactor | Refactoring |  | Refactor This…; the English word Duden lists and German developers write, as Visual Studio's own Schnellaktionen und Refactorings; never umgestalten |
| rename | umbenennen |  |  |
| extract method | Methode extrahieren |  |  |
| inline | inline einfügen |  |  |
| change signature | Signatur ändern |  |  |
| safe delete | Sicheres Löschen |  |  |
| move | verschieben |  | Move… (a type, a file) |
| pull members up / push members down | Member nach oben ziehen / Member nach unten verschieben |  |  |
| optimize imports | Importe optimieren |  | removes and sorts the usings |
| code cleanup | Codebereinigung |  |  |
| reformat code | Code neu formatieren |  |  |
| fixes and refactorings | Korrekturen und Refactorings |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | Glühbirne |  | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | Codevervollständigung |  | the code completion list |
| parameter info | Parameterinfo |  |  |
| go to declaration | Gehe zu Deklaration |  |  |
| find usages | Verwendungen suchen |  |  |
| usage | Verwendung |  |  |
| hierarchy | Hierarchie |  | Call Hierarchy, Type Hierarchy |
| declaration | Deklaration |  |  |
| definition | Definition |  |  |
| implementation | Implementierung |  |  |
| namespace | Namespace |  | as Microsoft Learn's German and German developers write it |
| type | Typ |  | a code type (class, struct) |
| class | Klasse |  |  |
| interface | Schnittstelle |  | Visual Studio's German, shown every day (Schnittstelle extrahieren) |
| struct | Struct | keep | as German C# developers write it; Microsoft Learn's Strukturtyp is the docs' |
| enum | Enumeration |  |  |
| member | Member |  | as Microsoft Learn's German writes it |
| method | Methode |  |  |
| function | Funktion |  |  |
| property | Eigenschaft |  |  |
| field | Feld |  |  |
| event | Ereignis |  |  |
| parameter | Parameter |  |  |
| argument | Argument |  |  |
| attribute | Attribut |  | a C# attribute; an XML attribute is the language's own word for one |
| keyword | Schlüsselwort |  |  |
| statement | Anweisung |  |  |
| generated code | generierter Code |  |  |
| source generator | Quellgenerator |  |  |
| analyzer | Analysetool |  | Visual Studio's German, shown every day (the Analysetools node of a project) |
| language server | Sprachserver |  |  |
| error | Fehler |  |  |
| warning | Warnung |  |  |
| Problems | Probleme |  | tool window |
| solution-wide analysis | projektmappenweite Analyse |  |  |
| code clones | Codeklone |  | Find Code Clones |
| Dependency Map | Abhängigkeitskarte |  | tool window |

### The editor

| English | Deutsch | Keep | Note |
|---|---|---|---|
| editor | Editor |  | as German developers write it |
| tab | Registerkarte |  | an editor's tab; Visual Studio's, VS Code's and Windows Terminal's German word; browsers' Tab stays theirs |
| split | teilen; Teilung aufheben |  | Split Right, Unsplit |
| caret | Cursor |  | the text cursor; as German developers say it; Einfügemarke is a word of Visual Studio's options alone |
| selection | Auswahl |  |  |
| line | Zeile |  | a line of text |
| column | Spalte |  | a column of text or of a table |
| line break | Zeilenumbruch |  |  |
| indent | Einzug |  | indentation |
| whitespace | Leerraum |  | Show Whitespaces |
| soft wrap | automatischer Zeilenumbruch |  |  |
| collapse, expand | einklappen, ausklappen |  | folding |
| bookmark | Lesezeichen |  |  |
| gutter | Indikatorrand |  | the editor's margin of marks; Visual Studio's German, shown every day |
| encoding | Codierung |  | a file's |
| undo, redo | rückgängig machen, wiederholen |  |  |
| copy, paste, cut | kopieren, einfügen, ausschneiden |  |  |
| save, save all | speichern, alle speichern |  |  |
| open, close | öffnen, schließen |  |  |
| reload | neu laden |  |  |
| delete | löschen |  | a file, a row: gone |
| remove | entfernen |  | from a list or a project: kept elsewhere |
| add | hinzufügen |  |  |
| new | neu |  | New File, New Project |
| duplicate | duplizieren |  |  |
| comment | Kommentar |  | a code comment |
| find, replace | suchen, ersetzen |  |  |
| find in files | In Dateien suchen |  |  |
| find action | Aktion suchen |  |  |
| go to | Gehe zu |  | Go to File, Go to Line, Go to Symbol |
| navigate | Navigieren |  | the menu |
| preview | Vorschau |  | XAML, Markdown, HTML preview |
| designer | Designer |  | View Designer |
| Toolbox | Toolbox |  | tool window; Visual Studio's German, shown every day |
| control | Steuerelement |  | a UI control |
| element | Element |  | a XAML or UI element |
| binding | Bindung |  | a data binding |
| read-only | schreibgeschützt |  |  |

### The window

| English | Deutsch | Keep | Note |
|---|---|---|---|
| tool window | Toolfenster |  |  |
| Explorer | Explorer |  | tool window: the folder's and solution's files |
| Structure | Struktur |  | tool window: the file's outline |
| stripe | Leiste |  | the bars of tool window buttons down the window's sides |
| layout | Layout |  | as German developers and Windows' German write it |
| dock, float, pin | andocken, abdocken, anheften |  |  |
| toolbar | Symbolleiste |  |  |
| title bar | Titelleiste |  |  |
| status bar | Statusleiste |  |  |
| menu | Menü |  |  |
| context menu | Kontextmenü |  |  |
| dialog | Dialogfeld |  |  |
| window | Fenster |  |  |
| action | Aktion |  | an IDE command |
| shortcut | Tastenkombination |  | a key that runs an action |
| keymap | Tastenzuordnung |  |  |
| Welcome | Willkommen |  | the start page |
| recent | zuletzt verwendet |  | Recent Files, Recent Solutions |
| What's New | Neuigkeiten |  |  |
| update | Update (n.), aktualisieren (v.) |  | Passenger's own update |
| Restart to Update | Zum Aktualisieren neu starten |  |  |
| download | herunterladen |  |  |
| install, uninstall | installieren, deinstallieren |  |  |
| sign in | anmelden |  |  |
| password | Kennwort |  |  |
| browser | Browser |  |  |

### Settings and the look

| English | Deutsch | Keep | Note |
|---|---|---|---|
| Settings | Einstellungen |  | the dialog, and its pages |
| setting, option | Einstellung, Option |  | a row of Settings |
| Apply, Cancel, OK | Übernehmen, Abbrechen, OK |  | a dialog's buttons |
| Appearance | Darstellung |  | Settings page |
| theme | Design |  |  |
| dark, light | dunkel, hell |  | a theme's variant |
| color scheme | Farbschema |  | the code's colors |
| icon theme | Symboldesign |  |  |
| font, font size | Schriftart, Schriftgrad |  |  |
| display scale | Anzeigeskalierung |  |  |
| high contrast | hoher Kontrast |  |  |
| language | Sprache |  | the language a person reads (Settings \| General \| Language) |
| programming language | Sprache |  | C#, XAML, GDScript |
| system | System |  | as in "System follows your system's languages" |

### Trust and agents

| English | Deutsch | Keep | Note |
|---|---|---|---|
| trusted folder | vertrauenswürdiger Ordner |  |  |
| trust | vertrauen |  | Trust Folder |
| untrusted | nicht vertrauenswürdig |  |  |
| agent | Agent |  | a coding agent connected over MCP; as German developers write it (Coding-Agent) |
| MCP server | MCP-Server |  |  |
| tool | Tool |  | an agent's MCP tool; as German developers write it |
| allow, deny | zulassen, verweigern |  | an agent's question |
| Local History | Lokaler Verlauf |  |  |
| change set | Änderungssatz |  | an entry of Local History |
| label | Bezeichnung |  | Put Label |

### Git

| English | Deutsch | Keep | Note |
|---|---|---|---|
| repository | Repository |  | Visual Studio's German Git word, and German developers' |
| commit | Commit (n.), committen (v.) |  | noun and verb; Visual Studio's German Git word (Committen), and German developers' |
| amend | Commit ändern |  | change the last commit |
| push | pushen (Push) |  | Visual Studio's German Git word (Pushen) |
| pull | pullen (Pull) |  | Visual Studio's German Git word (Pullen) |
| fetch | abrufen (Fetch) |  |  |
| branch | Branch |  | Visual Studio's German Git word, and German developers' |
| tag | Tag |  | a Git tag |
| remote | Remote |  | as German developers and Visual Studio's German write it |
| merge | zusammenführen (Merge) |  |  |
| rebase | Rebase |  | Visual Studio's German Git word |
| cherry-pick | Cherry-Pick |  | Visual Studio's German Git word |
| stash, unstash | Stash, Stash anwenden |  | Visual Studio's German Git word |
| stage, unstage | stagen, Stagen aufheben |  | Git's index; German developers' word (decision 9): Visual Studio's bereitstellen is this glossary's deploy |
| conflict | Konflikt |  |  |
| resolve | auflösen |  |  |
| Accept Yours, Accept Theirs | Aktuelle übernehmen, Eingehende übernehmen |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | Arbeitsverzeichnis |  | the files checked out |
| worktree | Worktree | keep | git worktree |
| diff | Diff |  | Show Diff; as German developers write it |
| compare | vergleichen |  | Compare Files, Compare with Branch |
| revision | Revision |  |  |
| history | Verlauf |  | Show History, the log |
| roll back | zurücksetzen |  | Rollback Lines: put lines back as committed |
| revert | rückgängig machen (Revert) |  | a commit undone by a new one |
| check out | auschecken |  |  |
| clone | klonen |  |  |
| annotate | annotieren |  | Annotate with Git Blame |
| submodule | Submodul |  |  |
| detached HEAD | losgelöster HEAD |  |  |
| signing | Signierung |  | Commit Signing |

### Packages and tests

| English | Deutsch | Keep | Note |
|---|---|---|---|
| package | Paket |  | a NuGet package |
| feed | Feed |  | a NuGet feed; as Visual Studio's NuGet windows and German developers write it |
| version | Version |  |  |
| vulnerability | Sicherheitsrisiko |  |  |
| deprecated | veraltet |  |  |
| transitive | transitiv |  | a package another brings in |
| restore | wiederherstellen |  | NuGet's restore |
| user secrets | Benutzergeheimnisse |  | Manage User Secrets |
| development certificate | Entwicklungszertifikat |  | the HTTPS one |
| test | Test |  |  |
| Unit Tests | Komponententests |  | tool window |
| test session | Testsitzung |  |  |
| continuous testing | kontinuierliches Testen |  |  |
| coverage | Abdeckung |  | Coverage window |
| passed, failed, skipped | bestanden, fehlgeschlagen, übersprungen |  | a test's outcome |
| step definition | Schrittdefinition |  | a Reqnroll binding |
| Step Library | Schrittbibliothek |  | tool window |
| feature file, scenario, step | Feature-Datei, Szenario, Schritt |  | Gherkin's |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | Deutsch | Keep | Note |
|---|---|---|---|
| container | Container |  | as German developers write it |
| image | Image |  | a container image; as German developers write it; Abbild is nobody's |
| service | Dienst |  | a Compose or .NET service |
| replica | Replikat |  |  |
| resource | Ressource |  | an Aspire resource |
| orchestration | Orchestrierung |  | Add Aspire Orchestration |
| dashboard | Dashboard |  | as German developers write it |
| logs, traces, metrics | Protokolle, Traces, Metriken |  | Traces as German developers write OpenTelemetry's; Protokoll as Microsoft's German says log |
| structured logs | strukturierte Protokolle |  |  |
| telemetry | Telemetrie |  |  |
| endpoint | Endpunkt |  |  |
| request, response | Anforderung, Antwort |  | Microsoft Learn's ASP.NET Core German; developers' Request competes with MDN's Anfrage, so no one word all of them write |
| port | Port |  | as German developers write it |
| volume | Volume |  | a container volume; as Docker's users write it |

### Profiling

| English | Deutsch | Keep | Note |
|---|---|---|---|
| Performance Profiler | Leistungs-Profiler |  | tool window; Visual Studio's German (Debuggen | Leistungs-Profiler) |
| profile | Profil erstellen |  | the verb: run under the profiler |
| snapshot | Momentaufnahme |  | Visual Studio's Diagnosetools (Momentaufnahme erstellen) |
| memory snapshot | Speichermomentaufnahme |  | Get Memory Snapshot |
| heap | Heap |  | as Visual Studio's German and German developers write it |
| allocation | Zuordnung |  | Visual Studio's German (.NET-Objektzuordnung) |
| recording | Aufzeichnung |  |  |

### Databases

| English | Deutsch | Keep | Note |
|---|---|---|---|
| database | Datenbank |  |  |
| DB Deck | DB-Deck |  | Passenger's database tool window: the language's short form for database, and a ship's deck |
| connection | Verbindung |  | a database connection |
| connection string | Verbindungszeichenfolge |  |  |
| table, row | Tabelle, Zeile |  |  |
| query | Abfrage |  |  |
| schema | Schema |  |  |
| migration | Migration |  | an EF Core migration |

### Godot

| English | Deutsch | Keep | Note |
|---|---|---|---|
| game | Spiel |  | a Godot game |
| scene, node, script | Szene, Node, Skript |  | as Godot's German editor and docs name them (Nodes und Szenen, Node-Pfad); a dependency map's node stays Knoten |
| signal | Signal |  | as Godot's German editor writes it (Signale) |
| shader | Shader |  | as Godot's German editor writes it |
| addon | Add-on |  | Passenger's Godot addon |
| export, export template | Export, Exportvorlage |  |  |
| game loop | Spielschleife |  | Pause Game Loop |
| frame (game) | Frame |  | a game's frame (Next Frame) |
| Godot's editor | Godot-Editor |  | the person's Godot editor |

## Added while translating

| English | Deutsch | Keep | First at (file, key) |
|---|---|---|---|
| Folding (menu), outlining | Gliederung |  | MenuTitles, Folding |
| Toggle (a mark on or off) | … umschalten |  | ActionTitles, ToggleBreakpoint |
| region (of the window, Next Region) | Bereich |  | ActionTitles, NextRegion |
| region (#region in code) | Region |  | ActionTitles, GoToRegion |
| Unwrap | Umschließung entfernen; „{name}“ auflösen |  | ActionTitles, Unwrap |
| test double | Test-Double |  | ActionTitles, FillArgumentsWithDoubles |
| fake | Fake |  | ActionTitles, CreateFake |
| Switcher | Umschalter |  | ActionTitles, Switcher |
| design (a form's designer view) | Entwurf |  | ActionGroups, Design |
| shared project | freigegebenes Projekt |  | ExplorerWords, Shared |
| database commit, rollback | Commit, Rollback |  | ActionTitles, DatabaseCommit |
| Trash | Papierkorb |  | EditorWords, ItDeletes |
| mapping (Vim) | Zuordnung |  | VimWords, MappingNamesKeys |
| Search Everywhere; Go to Everything | Überall suchen; Gehe zu allem |  | ActionTitles, GoToEverything |
| recent locations | zuletzt besuchte Stellen |  | ActionTitles, RecentLocations |
| mute breakpoints | Haltepunkte stummschalten |  | ActionTitles, MuteBreakpoints |
| pull (a container image) | Pullen |  | ActionTitles, ContainerPull |
| Click to {place} | Klicken, um {place} (zu-infinitive) |  | WindowWords, ClickTo |
| quit (Passenger) | beenden |  | WindowWords, Quit |
| outline (the Structure window's) | Struktur |  | ToolWindowWords, OutlineShowsHere |
| Callers / Callees | Aufrufer / Aufgerufene |  | ToolWindowWords, Callers |
| Supertypes / Subtypes | Basistypen / Abgeleitete Typen |  | ToolWindowWords, Supertypes |
| clone (code) | Klon |  | ToolWindowWords, ClonesOfLines |
| token | Token |  | ToolWindowWords, CloneSetTip |
| branch (coverage) | Verzweigung |  | ToolWindowWords, BranchesColumn |
| container engine | Container-Engine |  | ToolWindowWords, EngineWell |
| byte | Byte |  | ToolWindowWords, BytesChanged |
| Data Inspector | Dateninspektor |  | ToolWindowWords, DataInspector |
| Live Stop | Aktueller Halt |  | ToolWindowWords, LiveStop |
| write / read access | Schreibzugriff / Lesezugriff |  | ToolWindowWords, WriteGroup |
| Log tab | Protokoll |  | ToolWindowWords, LogTab |
| FPS | FPS |  | ToolWindowWords, FpsOverlay |
| stash pop | Pop |  | ToolWindowWords, PopStash |
| Sign-off; Soft/Mixed/Hard (reset) | kept |  | ToolWindowWords, SignOff |
| staged / partly staged (a changed file's tag) | gestagt / teilweise gestagt |  | VcsWords, StagedTag |
| Unversioned Files | Nicht versionierte Dateien |  | ToolWindowWords, UnversionedGroup |
| vulnerable | anfällig |  | ToolWindowWords, VulnerableCount |
| prerelease | Vorabversion |  | ToolWindowWords, Prerelease |
| downgrade | herabstufen |  | ToolWindowWords, DowngradePackage |
| package source mapping | Paketquellenzuordnung |  | ToolWindowWords, SourceMapping |
| brought in by (transitive) | eingebracht durch |  | ToolWindowWords, BroughtInBy |
| advisory (security) | Sicherheitshinweis |  | ToolWindowWords, Advisory |
| severity | Schweregrad (Niedrig/Mittel/Hoch/Kritisch) |  | ToolWindowWords, AdvisorySeverity |
| held back | zurückgehalten |  | ToolWindowWords, HeldBackTag |
| health (container, resource) | Integrität |  | ToolWindowWords, DetailsHealth |
| credentials | Anmeldeinformationen |  | ToolWindowWords, CredentialsFor |
| machine-wide | computerweit |  | ToolWindowWords, MachineWide |
| branch groups Local / Remote / Tags / Worktrees | Lokal / Remote / Tags / Worktrees |  | ToolWindowWords, LocalGroup |
| NuGet repositoryPath | Repositorypfad |  | ToolWindowWords, RepositoryPath |
| theme file | Designdatei |  | ThemeWords, FileTooLarge |
| token (a theme's color token) | Token |  | ThemeWords, UnknownToken |
| color theme (VS Code) | Farbdesign |  | ThemeWords, TooManyColourThemes |
| file icon theme | Dateisymboldesign |  | ThemeWords, VsCodeIconThemeJson |
| VS Code theme | VS Code-Design |  | ThemeWords, TwoBases |
| extension (VS Code) | Erweiterung |  | ThemeWords, ManifestNoId |
| carried (shipped with Passenger) | mitgeliefert |  | ThemeWords, BaseNotCarried |
| passed over | übergangen |  | ThemeWords, UnknownToken |
| gradient, gradient stop | Farbverlauf, Farbverlaufsstopp |  | ThemeWords, WhereAGradient |
| tint | Tönung |  | ThemeWords, BackgroundTintOther |
| background picture | Hintergrundbild |  | ThemeWords, PictureTooLarge |
| a theme's or extension's label | Bezeichnung |  | ThemeWords, ExtensionNoObject |
| release (n.) | Release |  | UpdatesWords, NoMatch |
| security update | Sicherheitsupdate |  | UpdatesWords, SecurityUpdate |
| package manager | Paketmanager |  | UpdatesWords, PackagedCommandByNone |
| disk image | Festplattenimage |  | UpdatesWords, ImageRefusedAccess |
| a running Passenger (instance) | Passenger-Instanz |  | UpdatesWords, OtherPassengerRan |
| unpack | entpacken |  | UpdatesWords, Unpacking |
| design-time build | Entwurfszeitbuild |  | WindowWords, WaitingToRename |
| code-behind | Code-Behind |  | WindowWords, NoCodeBehind |
| brush (XAML) | Pinsel |  | WindowWords, BrushColourFixed |
| central package management | zentrale Paketverwaltung |  | WindowWords, NotCentralized |
| at the caret | am Cursor |  | WindowWords, NoTestAtCaret |
| diagnostic port | Diagnoseport |  | WindowWords, WaitingForDiagnosticPort |
| Match case / Words / Regex / In selection | Groß-/Kleinschreibung beachten / Ganze Wörter / Regex / In Auswahl |  | WindowWords, Option* |
| Vim's modes INSERT / VISUAL / VISUAL LINE / VISUAL BLOCK / REPLACE | EINFÜGEN / VISUELL / VISUELLE ZEILE / VISUELLER BLOCK / ERSETZEN |  | WindowWords, Vim* |
| Maintainability Index; cyclomatic complexity; class coupling | Wartbarkeitsindex; zyklomatische Komplexität; Klassenkopplung |  | CodeMetricsWords |
| Settings pages: Typing / Analysis and Hints / Code Folding / Saving / Code Style | Eingabe / Analyse und Hinweise / Codegliederung / Speichern / Codestil |  | SettingsWords, *Page |
| Settings pages: Accessibility / General / Trusted Folders / Diagnostics / Version Control | Barrierefreiheit / Allgemein / Vertrauenswürdige Ordner / Diagnose / Versionskontrolle |  | SettingsWords, *Page |
| Settings pages: Build, Run and Debug / Languages and Frameworks / Agents | Build, Ausführen, Debuggen / Sprachen und Frameworks / Agenten |  | SettingsWords, *Page |
| live template; postfix completion | Live-Vorlage; Postfix-Vervollständigung |  | SettingsWords, LiveTemplatesPage |
| signposts; cognitive complexity | Wegweiser; kognitive Komplexität |  | SettingsWords, SignpostsLabel |
| sound cue | Audiohinweis |  | SettingsWords, SoundCuesLabel |
| screen reader | Bildschirmsprachausgabe |  | SettingsWords, SoundCuesNote |
| inlay hints | Hinweise (zu Parameter-/Typnamen) |  | SettingsWords, ParameterHintsLabel |
| popup | Popup |  | SettingsWords, WindowFontFamilyNote |
| font family | Schriftart |  | SettingsWords, WindowFontFamilyLabel |
| override (n.) | Überschreibung |  | SettingsWords, SignpostInheritingLabel |
| Edit and Continue | Bearbeiten und Fortfahren |  | SettingsWords, HotReloadWhileDebuggingLabel |
| a debugger's stop (n.) | Halt |  | SettingsWords, ShowElapsedAtStopsLabel |
| symbol server | Symbolserver |  | SettingsWords, SymbolServersLabel |
| lockfile | Sperrdatei |  | SettingsWords, WebRuntimeNote |
| image tag (container) | Image-Tag |  | SettingsWords, DockerHubTagsLabel |
| registry (container) | Registry |  | SettingsWords, BuildKitChecksNote |
| executable (n.) | ausführbare Datei |  | SettingsWords, GodotExecutableLabel |
| trace (protocol messages) | aufzeichnen |  | SettingsWords, TraceProtocolsLabel |
| exit code | Exitcode |  | SettingsWords |
| processing instruction; start/end tag | Verarbeitungsanweisung; Start-Tag/End-Tag |  | SettingsWords, WrapTagsLabel |
| chord (keys) | Tastenfolge |  | SettingsWords, KeymapChordsItBegins |
| mouse shortcut | Mauskombination |  | SettingsWords, MouseShortcutTitle |
| modifier keys | Zusatztasten |  | SettingsWords, ClickHere |
| previewer | Vorschauprogramm |  | XamlWords, StartingPreviewer |
| form (Windows Forms) | Formular |  | FormWords, TheForm |
| component tray | Komponentenfach |  | FormWords, InTray |
| event handler | Handler |  | FormWords, GoToHandler |
| markup extension | Markuperweiterung |  | XamlDiagnosticWords, CannotResolveExtension |
| root element | Stammelement |  | XamlWords, EmptyRoot |
| data template; data context | Datenvorlage; Datenkontext |  | XamlDiagnosticWords, CannotResolveInDataContext |
| style (XAML); style class | Stil; Stilklasse |  | XamlWords, ExtractStyleTitle |
| converter | Konverter |  | XamlDiagnosticWords, CreateConverterFix |
| neutral language | neutrale Sprache |  | LocalizationWords, NeutralLanguage |
| layer (dependency map) | Schicht |  | MapWords, LayerUseBroken |
| node / edge (dependency map) | Knoten / Kante |  | MapWords, FilterNodes |
| delegate | Delegat |  | MapWords, KindDelegate |
| record | Record |  | MapWords, KindRecord |
| Low-Level C# | Low-Level-C# |  | IlWords, LowLevelCSharp |
| stylesheet | Stylesheet |  | WebWords, HttpStylesheetsOnly |
| network share | Freigabe |  | WebWords, OwnDisksOnly |
| Move to Another File / Move to Namespace | In andere Datei verschieben / In Namespace verschieben |  | AssistWords, MoveToAnotherFile |
| fix (code fix); quick-fix | Korrektur; Schnellkorrektur |  | AssistWords, QuickFixKind |
| inheritors | abgeleitete Klassen |  | AssistWords, ChooseInheritors |
| usings | using-Direktiven |  | AssistWords, RemovedUnusedUsings |
| raw string | Rohzeichenfolgenliteral |  | AssistWords, RawStringCannotSay |
| type parameter | Typparameter |  | AssistWords, CompletionKind* |
| untracked (Git) | nicht nachverfolgt |  | AssistWords, UntrackedFile |
| layer (Godot) | Ebene |  | AssistWords, LayerNamedIn |
| input action (Godot) | Eingabeaktion |  | AssistWords, AddInputAction |
| Gherkin tag; Scenario Outline | Tag; Szenariogrundriss |  | AssistWords, GherkinTag |
| XAML or XML tag | Tag |  | AssistWords, TemplateTag |
| escape sequence | Escapesequenz |  | AssistWords, WrittenWithEscapes |
| Run for files (ESLint/Prettier row) | Für Dateien ausführen |  | SettingsWords, ToolFilesLabel |
| override (v., C#) | überschreiben |  | ExtensionWords, SignatureOverridesOutside |
| primary constructor | primärer Konstruktor |  | ExtensionWords, PrimaryParameterOf |
| lambda | Lambdaausdruck |  | ExtensionWords, LambdaWrites |
| unsafe code | unsicherer Code |  | ExtensionWords, HoldsUnsafe |
| extension method | Erweiterungsmethode |  | ExtensionWords, ExtensionParameterFirst |
| method group | Methodengruppe |  | ExtensionWords, MethodGroup |
| collection (C#) | Auflistung |  | PostfixTemplates, IteratesCollection |
| exception / line / property / function breakpoint | Ausnahme- / Zeilen- / Eigenschafts- / Funktionshaltepunkt |  | DebuggingWords, AddExceptionBreakpoints |
| snapshot point; method tracepoint | Momentaufnahmepunkt; Methoden-Ablaufverfolgungspunkt |  | DebuggingWords, KindSnapshotPoint |
| hit (n.), hit count (breakpoint) | Treffer, Trefferanzahl |  | DebuggingWords, HitCount |
| log message (tracepoint) | Protokollmeldung |  | DebuggingWords, LogMessage |
| bound / pending (breakpoint) | gebunden / ausstehend |  | DebuggingWords, BreakpointBound |
| user code / external code / unhandled | Benutzercode / externer Code / nicht behandelt |  | DebuggingWords, UserCode |
| managed code; managed heap | verwalteter Code; verwalteter Heap |  | DebuggingWords, NoChangesToApply |
| overload | Überladung |  | DebuggingWords, MethodNote |
| scope (a Variables row) | Gültigkeitsbereich |  | DebuggingWords, ScopeNoValue |
| implicit evaluation | implizite Auswertung |  | DebuggerWords, ImplicitOffStopped |
| debug adapter; debugging session | Debugadapter; Debugsitzung |  | DebuggingWords, AdapterMissing |
| update handler | Updatehandler |  | DebuggingWords, HandlersUnreached |
| binding error | Bindungsfehler |  | DebuggingWords, BindingError |
| debug relay | Relais |  | DebuggerWords, RelayBroken |
| box / unbox | boxen / Unboxing |  | DebuggerWords, ValueNotBoxed |
| copy (of a program run beside another) | Instanz |  | LaunchWords, RunningCopies |
| Don't start (a service's Starts choice) | „Nicht starten“ |  | LaunchWords, StartsNothing |
| fast mode (a Compose run's) | schneller Modus |  | LaunchWords, FastModeOneRuntime |
| deploy step; publisher (Aspire) | Bereitstellungsschritt; Herausgeber |  | LaunchWords, RunsStep |
| backchannel (Aspire's) | Rückkanal |  | AspireWords, StepsBackchannelFailed |
| export preset (Godot) | Exportvoreinstellung |  | BuildWords, NoPresets |
| packaged app; register (Windows) | gepackte App; registrieren |  | LaunchWords, PackagesNeedDeveloperMode |
| workload set | Workload-Satz |  | MobileWords, InstallingWorkloadSet |
| criterion (an .http request's # @expect) | Kriterium |  | EndpointWords, NotACriterion |
| request body; header; redirect (HTTP) | Inhalt; Header; Umleitung |  | EndpointWords, BodyFileUnread |
| hook (Reqnroll); step phrase | Hook; Formulierung |  | BddWords, Hooks |
| design-time factory (EF Core) | Entwurfszeitfactory |  | MigrationsWords, FactoryFix |
| a menu path in a sentence | Datei \| Speichern (steps apart by a bar, Part 0) |  | SettingsWords, ReformatOnSaveNote |
| remote (Git), its article | das Remote |  | VcsWords, RemoveRemoteAsks |
| force push | Force-Push (per Force-Push pushen) |  | VcsWords, ForcePushTitle |
| Accept Left / Accept Right (merge window) | Links übernehmen / Rechts übernehmen |  | VcsWords, AcceptLeft |
| annotated / lightweight tag | Tag mit Anmerkung / einfaches Tag |  | VcsWords, Annotated |
| interactive rebase; Pick, Reword, Edit, Squash, Fixup, Drop | Interaktiver Rebase; git's commands kept |  | VcsWords, InteractiveRebaseTitle |
| passphrase; credential helper | Passphrase; Credential Helper |  | VcsWords, PassphraseLabel |
| good / unverified / bad signature | Gültige / Nicht überprüfte / Ungültige {kind}-Signatur |  | GitWords, SignatureGood |
| connection marked production; Submit (a table's changes) | Produktion; Übermitteln |  | DatabaseWords, SubmitToProduction |
| auto-commit / manual commit (a console's) | Automatischer Commit / Manueller Commit |  | DatabaseWords, AutoCommit |
| time to live (Redis) | Gültigkeitsdauer |  | DatabaseWords, ExpireOnProduction |
| view, trigger, routine, index (database) | Sicht, Trigger, Routine, Index (Indizes) |  | DatabaseWords, ViewsGroup |
| collection (MongoDB); set / sorted set (Redis) | Sammlung; Menge / sortierte Menge |  | DatabaseWords, CollectionsGroup |
| tenant (Entra ID) | Mandant |  | DatabaseWords, TenantLabel |
| main scene; Input Map; autoload; plugin (Godot) | Hauptszene; Eingabezuordnung; Autoload; Plug-in |  | GodotWording, MainSceneSection |
| theme color / constant / font / icon / stylebox (Godot) | Theme-Farbe / -Konstante / -Schriftart / -Symbol / -StyleBox |  | GodotWording, Kind |
| uniform (shader) | Uniform (die) |  | GodotWording, UniformOf |
| Passenger's helper (node in a game) | Helfer von Passenger |  | GodotWording, HelperFailed |
| headless (a game) | ohne Anzeige (headless) |  | GodotWording, HeadlessUnseen |
| the Game window | Fenster „Spiel“ |  | GodotWording, ShowsAsDrawn |
| Godot's own menus and dialogs (Project \| Export, Editor Settings, Attach Script, Run Project) | kept in English |  | GodotWording, NoExportPresets |
| seam (a fake fills) | Nahtstelle |  | Refusals, FakeNeedsSeam |
| moment (step back debugging) | Moment |  | DebuggingWords, MomentOf |
| past stop | vergangener Halt |  | DebuggingWords, GoingOnFromLiveStop |
| plot (a column across calls) | als Diagramm darstellen; im Diagramm |  | ToolWindowWords, PlotColumn |
| while {stage} (a memory snapshot's stage) | the stage carries its own preposition (beim Lesen des Heap-Dumps …), the sentence none |  | ProfilerWords, TimedOutWhile |
| display (X's, which a window opens on); desktop session; X forwarding | Display; Desktop-Sitzung; X-Weiterleitung |  | CommandLineWords, NoDisplaySet |
| class diagram (a .cd file, shown in the Dependency Map) | Klassendiagramm |  | MapWords, DiagramHeading |
| compartment (a type's box's group of fields, properties, methods or events) | Abschnitt |  | MapWords, KindCompartment |
| interceptor (C#, the method that runs in place of a call) | Interceptor |  | ActionTitles, GoToInterceptor; Microsoft Learn's German (Interceptors) |
