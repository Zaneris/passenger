# Glossary: French (fr)

Passenger's words in Français: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**Address: vous**, as Visual Studio, VS Code and every French developer tool write it; never *tu*.

**Titles** (menus, actions, buttons, tool windows, dialog titles) are an infinitive, as Microsoft's French does:
*Ouvrir le fichier*, *Générer la solution*, *Rechercher les utilisations*. Titles and sentences take sentence case
(*Historique local*, not *Historique Local*).

**Spacing:** a no-break space (U+00A0) before `:` `;` `?` `!` and inside « », so a colon never begins a line:
`{what} s'est arrêté : {why}` written with U+00A0 before the colon.

**Quotation marks** around a name are « … » with U+00A0 inside (CLDR's for French): `« {name} »`.

**Apostrophes:** typographic, ’ (decisions.md), which never quotes a brace. A straight `'` right before `{` or `}`
must be doubled: `l''{file}`, `d''{app}` (README.md, "Messages").

**Words developers keep:** each term is the word French .NET developers write, weighed against Microsoft Learn's French
pages, Visual Studio's French interface and French developers' own writing. Where Visual Studio's French names an item a
developer sees every day, this glossary takes its word (*point d’arrêt*, *pas à pas principal*, *Générer la solution*,
*génération*, *espion*, *pile des appels*), so a developer coming from it meets the same words. Where developers write
the English word, and Microsoft's French does too, the glossary keeps it (*commit*, *push*, *pull*, *fetch*, *diff*,
*thread*, *frame*, *cherry-pick*, *package*, *runtime*, *worktree*, *complétion*, *inliner*). A row's note says which,
where the word alone could leave it in doubt.

**Plurals:** `one`, `many`, `other` (CLDR): `one` is 0 and 1 (and 1.5), `many` a whole million and more in round millions (1 000 000 *de* fichiers), `other` the rest. Write `many` wherever a noun follows the count (`many {# de fichiers}`).

## Using this glossary

- A term here is the translation, wherever the English says it, in every file: the eleven languages each read one way.
  The English column is how Passenger says it; the note says what it is in Passenger where the word alone could mislead.
- **Keep** says `keep` for a word written exactly as in English (Latin letters, its own capitals), `translit` (Hindi,
  Punjabi) for the English word written in the language's script, as the language's developers say it.
- Names of products, programs, formats and code are never translated (README.md, "What stays as written"), and are not
  listed here.
- A term that is missing: choose it by the same sources and rules (Microsoft's terminology for Visual Studio first,
  then what the language's developers say), and add it under "Added while translating" at the end of this file, with
  the file and key where it first appears, in the change that first uses it, so every translation after uses it too.
- Plural forms, quotation marks and spacing follow the conventions above; a title (a menu, an action, a tool window, a
  button) follows the title style above, a sentence the sentence style.

## Terms (302)


### Solutions and projects

| English | Français | Keep | Note |
|---|---|---|---|
| solution | solution |  | a .sln or .slnx and the projects it lists |
| project | projet |  | a .csproj or other project file |
| solution folder | dossier de solution |  | a folder inside a solution |
| open folder | dossier ouvert |  | the folder the window has open |
| file | fichier |  |  |
| folder | dossier |  |  |
| path | chemin d’accès |  | a file's place on disk |
| item | élément |  | a file a project includes (New Item) |
| reference | référence |  | a project's, package's or assembly's |
| target framework | framework cible |  | net10.0 and the like |
| template | modèle |  | a project or item template |
| workload | charge de travail |  | a .NET workload (Android, iOS) |
| SDK | SDK | keep | the .NET SDK |
| runtime | runtime |  | the .NET runtime; Microsoft's French writes *runtime .NET* |

### Build and run

| English | Français | Keep | Note |
|---|---|---|---|
| build | génération (n.), générer (v.) |  | noun; and the verb (Build Solution): Visual Studio's French, *Générer la solution* and the Output window's *Génération* |
| rebuild | régénérer |  | Rebuild Solution |
| clean | nettoyer |  | Clean Solution |
| run | exécuter; Exécution (window) |  | the verb; the Run window takes the noun |
| run configuration | configuration d’exécution |  | what Run and Debug start |
| launch profile | profil de lancement |  | launchSettings.json's profiles |
| startup project | projet de démarrage |  |  |
| build configuration | configuration de build |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | publier |  |  |
| deploy | déployer |  |  |
| output | sortie |  | a build's or a program's |
| console | console |  |  |
| terminal | terminal |  | also the Terminal window |
| process | processus |  | a running program's |
| program | programme |  |  |
| app | application |  |  |
| environment variable | variable d’environnement |  |  |
| device | appareil |  | a phone, tablet or this machine |
| emulator | émulateur |  | Android's |
| simulator | simulateur |  | an iOS simulator |

### Debugging

| English | Français | Keep | Note |
|---|---|---|---|
| debug | déboguer; Débogage (window) |  | the verb; the Debug window |
| debugger | débogueur |  |  |
| breakpoint | point d’arrêt |  | Visual Studio's French |
| method breakpoint | point d’arrêt de méthode |  |  |
| data breakpoint | point d’arrêt sur données |  | breaks when a value changes |
| condition | condition |  | a breakpoint's |
| tracepoint | point de trace |  | a breakpoint that logs a message |
| exception | exception |  |  |
| exception settings | paramètres d’exception |  |  |
| watch | espion |  | an expression watched while paused; Visual Studio's French (*Ajouter un espion*) |
| evaluate expression | évaluer l’expression |  |  |
| expression | expression |  |  |
| value | valeur |  |  |
| variable | variable |  |  |
| local variable | variable locale |  | also the Locals |
| call stack | pile des appels |  | the Frames; Visual Studio's French |
| frame (stack) | frame |  | a stack frame; Visual Studio's French writes *frame* in the Call Stack window |
| thread | thread |  | as developers and Visual Studio's French write it |
| step over | pas à pas principal |  | Visual Studio's French, as the two below |
| step into | pas à pas détaillé |  |  |
| step out | pas à pas sortant |  |  |
| smart step into | pas à pas détaillé intelligent |  | chooses which call to step into |
| run to cursor | exécuter jusqu’au curseur |  |  |
| set next statement | définir l’instruction suivante |  |  |
| Just My Code | Uniquement mon code |  | Visual Studio 2022's French option, *Activer uniquement mon code* |
| attach to process | attacher au processus |  |  |
| detach | détacher |  |  |
| pause | suspendre |  | Pause Program |
| resume | reprendre |  | Resume Program |
| stop | arrêter |  |  |
| restart | redémarrer |  |  |
| Hot Reload | rechargement à chaud |  | applies code changes to a running app |
| Step Back | reculer d’un pas |  | goes back to a recorded moment; a verb, as *reprendre* and *suspendre* are; Step Back to … is *reculer jusqu’à …* |
| Step Forward | avancer d’un pas |  | never *pas en arrière*, *pas en avant*: *pas* first reads as a negation |
| Record Calls | enregistrer les appels |  | turns step back debugging's recording on |
| step back debugging | débogage à rebours |  | the feature's name (decisions.md 6); never historical debugging |
| decompile | décompiler |  |  |
| Compiled Code | Code compilé |  | tool window: IL and decompiled C# |
| module | module |  | a loaded assembly (Modules) |
| symbol | symbole |  | a code symbol; debug symbols |
| Live Visual Tree | Arborescence d’éléments visuels en direct |  | tool window: a running app's elements |
| Select Element | Sélectionner l’élément |  | picks an element in the running app |
| inspector | inspecteur |  | Passenger's part inside a running app |

### Code

| English | Français | Keep | Note |
|---|---|---|---|
| code | code |  |  |
| refactor | refactorisation (n.), refactoriser (v.) |  | Refactor This… |
| rename | renommer |  |  |
| extract method | extraire la méthode |  |  |
| inline | inliner |  | Inline…; Visual Studio's French writes *Méthode inline*, *Variable temporaire inline* and *à inliner*, as developers say it |
| change signature | modifier la signature |  |  |
| safe delete | suppression sécurisée |  |  |
| move | déplacer |  | Move… (a type, a file) |
| pull members up / push members down | remonter les membres / descendre les membres |  |  |
| optimize imports | optimiser les imports |  | removes and sorts the usings |
| code cleanup | nettoyage du code |  |  |
| reformat code | reformater le code |  |  |
| fixes and refactorings | correctifs et refactorisations |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | ampoule |  | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | complétion |  | the code completion list; Visual Studio 2026's French (*Complétion d'instruction*) and developers' word, where Visual Studio 2022's *saisie semi-automatique* is older and longer |
| parameter info | info sur les paramètres |  |  |
| go to declaration | atteindre la déclaration |  |  |
| find usages | rechercher les utilisations |  |  |
| usage | utilisation |  |  |
| hierarchy | hiérarchie |  | Call Hierarchy, Type Hierarchy |
| declaration | déclaration |  |  |
| definition | définition |  |  |
| implementation | implémentation |  |  |
| namespace | espace de noms |  |  |
| type | type |  | a code type (class, struct) |
| class | classe |  |  |
| interface | interface |  |  |
| struct | struct | keep |  |
| enum | énumération |  |  |
| member | membre |  |  |
| method | méthode |  |  |
| function | fonction |  |  |
| property | propriété |  |  |
| field | champ |  |  |
| event | événement |  |  |
| parameter | paramètre |  |  |
| argument | argument |  |  |
| attribute | attribut |  | a C# attribute; an XML attribute is the language's own word for one |
| keyword | mot clé |  |  |
| statement | instruction |  |  |
| generated code | code généré |  |  |
| source generator | générateur de source |  |  |
| analyzer | analyseur |  |  |
| language server | serveur de langage |  |  |
| error | erreur |  |  |
| warning | avertissement |  |  |
| Problems | Problèmes |  | tool window |
| solution-wide analysis | analyse de toute la solution |  |  |
| code clones | clones de code |  | Find Code Clones |
| Dependency Map | Carte des dépendances |  | tool window |

### The editor

| English | Français | Keep | Note |
|---|---|---|---|
| editor | éditeur |  |  |
| tab | onglet |  | an editor's tab |
| split | fractionner; annuler le fractionnement |  | Split Right, Unsplit |
| caret | curseur |  | the text cursor |
| selection | sélection |  |  |
| line | ligne |  | a line of text |
| column | colonne |  | a column of text or of a table |
| line break | saut de ligne |  |  |
| indent | retrait |  | indentation |
| whitespace | espace blanc |  | Show Whitespaces |
| soft wrap | retour automatique à la ligne |  |  |
| collapse, expand | réduire, développer |  | folding |
| bookmark | signet |  |  |
| gutter | marge |  | the editor's margin of marks |
| encoding | encodage |  | a file's |
| undo, redo | annuler, rétablir |  |  |
| copy, paste, cut | copier, coller, couper |  |  |
| save, save all | enregistrer, tout enregistrer |  |  |
| open, close | ouvrir, fermer |  |  |
| reload | recharger |  |  |
| delete | supprimer |  | a file, a row: gone |
| remove | retirer |  | from a list or a project: kept elsewhere |
| add | ajouter |  |  |
| new | nouveau |  | New File, New Project |
| duplicate | dupliquer |  |  |
| comment | commentaire |  | a code comment |
| find, replace | rechercher, remplacer |  |  |
| find in files | rechercher dans les fichiers |  |  |
| find action | rechercher une action |  |  |
| go to | atteindre |  | Go to File, Go to Line, Go to Symbol |
| navigate | Naviguer |  | the menu |
| preview | aperçu |  | XAML, Markdown, HTML preview |
| designer | concepteur |  | View Designer |
| Toolbox | Boîte à outils |  | tool window |
| control | contrôle |  | a UI control |
| element | élément |  | a XAML or UI element |
| binding | liaison |  | a data binding |
| read-only | en lecture seule |  |  |

### The window

| English | Français | Keep | Note |
|---|---|---|---|
| tool window | fenêtre Outil |  |  |
| Explorer | Explorateur |  | tool window: the folder's and solution's files |
| Structure | Structure |  | tool window: the file's outline |
| stripe | bande latérale |  | the bars of tool window buttons down the window's sides |
| layout | disposition |  |  |
| dock, float, pin | ancrer, rendre flottant, épingler |  |  |
| toolbar | barre d’outils |  |  |
| title bar | barre de titre |  |  |
| status bar | barre d’état |  |  |
| menu | menu |  |  |
| context menu | menu contextuel |  |  |
| dialog | boîte de dialogue |  |  |
| window | fenêtre |  |  |
| action | action |  | an IDE command |
| shortcut | raccourci |  | a key that runs an action |
| keymap | configuration du clavier |  |  |
| Welcome | Bienvenue |  | the start page |
| recent | récents |  | Recent Files, Recent Solutions |
| What's New | Nouveautés |  |  |
| update | mise à jour (n.), mettre à jour (v.) |  | Passenger's own update |
| Restart to Update | Redémarrer pour mettre à jour |  |  |
| download | télécharger |  |  |
| install, uninstall | installer, désinstaller |  |  |
| sign in | se connecter |  |  |
| password | mot de passe |  |  |
| browser | navigateur |  |  |

### Settings and the look

| English | Français | Keep | Note |
|---|---|---|---|
| Settings | Paramètres |  | the dialog, and its pages |
| setting, option | paramètre, option |  | a row of Settings |
| Apply, Cancel, OK | Appliquer, Annuler, OK |  | a dialog's buttons |
| Appearance | Apparence |  | Settings page |
| theme | thème |  |  |
| dark, light | sombre, clair |  | a theme's variant |
| color scheme | jeu de couleurs |  | the code's colors |
| icon theme | thème d’icônes |  |  |
| font, font size | police, taille de police |  |  |
| display scale | échelle d’affichage |  |  |
| high contrast | contraste élevé |  |  |
| language | langue |  | the language a person reads (Settings \| General \| Language) |
| programming language | langage |  | C#, XAML, GDScript |
| system | système |  | as in "System follows your system's languages" |

### Trust and agents

| English | Français | Keep | Note |
|---|---|---|---|
| trusted folder | dossier approuvé |  |  |
| trust | approuver |  | Trust Folder |
| untrusted | non approuvé |  |  |
| agent | agent |  | a coding agent connected over MCP |
| MCP server | serveur MCP |  |  |
| tool | outil |  | an agent's MCP tool |
| allow, deny | autoriser, refuser |  | an agent's question |
| Local History | Historique local |  |  |
| change set | ensemble de modifications |  | an entry of Local History |
| label | étiquette |  | Put Label |

### Git

| English | Français | Keep | Note |
|---|---|---|---|
| repository | dépôt |  |  |
| commit | commit (n.), commiter (v.) |  | noun and verb, as developers and Microsoft's French Git pages write them (decisions.md 9) |
| amend | amender; amendement (n.) |  | change the last commit; Visual Studio's Git window says *Amender* |
| push | push (n.); Push (action); faire un push | keep | as Visual Studio's French Git window shows its buttons Fetch, Pull, Push and Sync (Microsoft Learn's French "git fetch, pull, push & sync"), and French developers say it; a noun in a sentence (*le push de main*, *faire un push*), *pusher* only where no noun fits |
| pull | pull (n.); Pull (action); faire un pull | keep | as push |
| fetch | fetch (n.); Fetch (action); faire un fetch | keep | as push; *au dernier fetch* for "as last fetched" |
| branch | branche |  |  |
| tag | étiquette |  | a Git tag |
| remote | dépôt distant |  |  |
| merge | fusionner |  |  |
| rebase | rebaser |  | Visual Studio's French *Rebaser … sur …* |
| cherry-pick | cherry-pick |  | Visual Studio's French *Cherry-Pick*, and developers' word |
| stash, unstash | remiser (stash), réappliquer la remise |  |  |
| stage, unstage | indexer, désindexer |  | Git's index |
| conflict | conflit |  |  |
| resolve | résoudre |  |  |
| Accept Yours, Accept Theirs | Accepter l’actuel, Accepter l’entrant |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | arbre de travail |  | the files checked out |
| worktree | worktree | keep | git worktree |
| diff | diff |  | Show Diff; Visual Studio's French writes *Diff* |
| compare | comparer |  | Compare Files, Compare with Branch |
| revision | révision |  |  |
| history | historique |  | Show History, the log |
| roll back | restaurer |  | Rollback Lines: put lines back as committed |
| revert | annuler (revert) |  | a commit undone by a new one |
| check out | extraire |  |  |
| clone | cloner |  |  |
| annotate | annoter |  | Annotate with Git Blame |
| submodule | sous-module |  |  |
| detached HEAD | HEAD détaché |  |  |
| signing | signature |  | Commit Signing |

### Packages and tests

| English | Français | Keep | Note |
|---|---|---|---|
| package | package |  | a NuGet package; Microsoft's French writes *package NuGet* |
| feed | flux |  | a NuGet feed |
| version | version |  |  |
| vulnerability | vulnérabilité |  |  |
| deprecated | déconseillé |  |  |
| transitive | transitif |  | a package another brings in |
| restore | restaurer |  | NuGet's restore |
| user secrets | secrets utilisateur |  | Manage User Secrets |
| development certificate | certificat de développement |  | the HTTPS one |
| test | test |  |  |
| Unit Tests | Tests unitaires |  | tool window |
| test session | session de test |  |  |
| continuous testing | tests continus |  |  |
| coverage | couverture |  | Coverage window |
| passed, failed, skipped | réussi, échoué, ignoré |  | a test's outcome |
| step definition | définition d’étape |  | a Reqnroll binding |
| Step Library | Bibliothèque d’étapes |  | tool window |
| feature file, scenario, step | fichier de fonctionnalité, scénario, étape |  | Gherkin's |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | Français | Keep | Note |
|---|---|---|---|
| container | conteneur |  |  |
| image | image |  | a container image |
| service | service |  | a Compose or .NET service |
| replica | réplica |  |  |
| resource | ressource |  | an Aspire resource |
| orchestration | orchestration |  | Add Aspire Orchestration |
| dashboard | tableau de bord |  |  |
| logs, traces, metrics | journaux, traces, métriques |  |  |
| structured logs | journaux structurés |  |  |
| telemetry | télémétrie |  |  |
| endpoint | point de terminaison |  |  |
| request, response | requête, réponse |  |  |
| port | port |  |  |
| volume | volume |  | a container volume |

### Profiling

| English | Français | Keep | Note |
|---|---|---|---|
| Performance Profiler | Profileur de performances |  | tool window |
| profile | profiler |  | the verb: run under the profiler |
| snapshot | instantané |  |  |
| memory snapshot | instantané de la mémoire |  | Get Memory Snapshot |
| heap | tas |  |  |
| allocation | allocation |  |  |
| recording | enregistrement |  |  |

### Databases

| English | Français | Keep | Note |
|---|---|---|---|
| database | base de données |  |  |
| DB Deck | Pont BDD |  | Passenger's database tool window: the language's short form for database, and a ship's deck |
| connection | connexion |  | a database connection |
| connection string | chaîne de connexion |  |  |
| table, row | table, ligne |  |  |
| query | requête |  |  |
| schema | schéma |  |  |
| migration | migration |  | an EF Core migration |

### Godot

| English | Français | Keep | Note |
|---|---|---|---|
| game | jeu |  | a Godot game |
| scene, node, script | scène, nœud, script |  | as Godot's editor names them |
| signal | signal |  |  |
| shader | shader |  |  |
| addon | extension |  | Passenger's Godot addon |
| export, export template | exportation, modèle d’exportation |  |  |
| game loop | boucle de jeu |  | Pause Game Loop |
| frame (game) | image |  | a game's frame (Next Frame) |
| Godot's editor | éditeur Godot |  | the person's Godot editor |

## Added while translating

| English | Français | Keep | First at (file, key) |
|---|---|---|---|
| Folding (menu), outlining | Mode Plan |  | MenuTitles, Folding |
| Toggle (a breakpoint, a bookmark) | Basculer … |  | ActionTitles, ToggleBreakpoint |
| Toggle (a feature on or off) | Activer/désactiver … |  | ActionTitles, ToggleSolutionAnalysis |
| region (of the window, Next Region) | zone |  | ActionTitles, NextRegion |
| region (#region in code) | région |  | ActionTitles, GoToRegion |
| Unwrap | Retirer le bloc englobant; Retirer « {name} » |  | ActionTitles, Unwrap |
| test double | doublure |  | ActionTitles, FillArgumentsWithDoubles |
| fake | fake |  | ActionTitles, CreateFake |
| Switcher | Sélecteur |  | ActionTitles, Switcher |
| design (a form's designer view) | conception |  | ActionGroups, Design |
| shared project | projet partagé |  | ExplorerWords, Shared |
| database commit, rollback | Valider la transaction, Annuler la transaction |  | ActionTitles, DatabaseCommit |
| Trash | Corbeille |  | EditorWords, ItDeletes |
| mapping (Vim) | mappage |  | VimWords, MappingNamesKeys |
| Search Everywhere; Go to Everything | Rechercher partout; Atteindre tout |  | ActionTitles, GoToEverything |
| recent locations | emplacements récents |  | ActionTitles, RecentLocations |
| mute breakpoints | Ignorer les points d’arrêt |  | ActionTitles, MuteBreakpoints |
| pull, push (a container image) | Pull; faire un pull, un push |  | ActionTitles, ContainerPull: as Git's |
| a tool window named in a title (Build Tool Window) | Fenêtre Génération |  | ActionTitles, ShowBuild |
| Click to {place} | Cliquez pour {place} (infinitive) |  | WindowWords, ClickTo |
| outline (the Structure window's) | structure |  | ToolWindowWords, OutlineShowsHere |
| Callers / Callees | Appelants / Appelés |  | ToolWindowWords, Callers |
| Supertypes / Subtypes | Types de base / Types dérivés |  | ToolWindowWords, Supertypes |
| clone (code) | clone |  | ToolWindowWords, ClonesOfLines |
| token | jeton |  | ToolWindowWords, CloneSetTip |
| branch (coverage) | branche |  | ToolWindowWords, BranchesColumn |
| container engine | moteur de conteneurs |  | ToolWindowWords, EngineWell |
| byte | octet |  | ToolWindowWords, BytesChanged |
| Data Inspector | Inspecteur de données |  | ToolWindowWords, DataInspector |
| Live Stop | Arrêt actuel |  | ToolWindowWords, LiveStop |
| write / read access | accès en écriture / en lecture |  | ToolWindowWords, WriteGroup |
| Log tab | Journal |  | ToolWindowWords, LogTab |
| FPS | IPS |  | ToolWindowWords, FpsOverlay |
| stash pop | Pop |  | ToolWindowWords, PopStash |
| Sign-off; Soft/Mixed/Hard (reset) | kept |  | ToolWindowWords, SignOff |
| staged / partly staged (a changed file's tag) | indexé / partiellement indexé |  | VcsWords, StagedTag |
| Unversioned Files | Fichiers non versionnés |  | ToolWindowWords, UnversionedGroup |
| vulnerable | vulnérable |  | ToolWindowWords, VulnerableCount |
| prerelease | préversion |  | ToolWindowWords, Prerelease |
| downgrade | rétrograder |  | ToolWindowWords, DowngradePackage |
| package source mapping | mappage de source de package |  | ToolWindowWords, SourceMapping |
| brought in by (transitive) | provenant de |  | ToolWindowWords, BroughtInBy |
| advisory (security) | avis de sécurité |  | ToolWindowWords, Advisory |
| severity | gravité (Faible/Modérée/Élevée/Critique) |  | ToolWindowWords, AdvisorySeverity |
| held back | retenu |  | ToolWindowWords, HeldBackTag |
| health (container, resource) | intégrité |  | ToolWindowWords, DetailsHealth |
| credentials | informations d’identification |  | ToolWindowWords, CredentialsFor |
| machine-wide | à l’échelle de l’ordinateur |  | ToolWindowWords, MachineWide |
| branch groups Local / Remote / Tags / Worktrees | Locales / Distantes / Étiquettes / Worktrees |  | ToolWindowWords, LocalGroup |
| NuGet repositoryPath | chemin du référentiel |  | ToolWindowWords, RepositoryPath |
| theme file | fichier de thème |  | ThemeWords, FileTooLarge |
| token (a theme's color token) | jeton |  | ThemeWords, UnknownToken |
| color theme (VS Code) | thème de couleur |  | ThemeWords, TooManyColourThemes |
| file icon theme | thème d’icônes de fichier |  | ThemeWords, VsCodeIconThemeJson |
| VS Code theme | thème VS Code |  | ThemeWords, TwoBases |
| extension (VS Code) | extension |  | ThemeWords, ManifestNoId |
| carried (shipped with Passenger) | livré avec Passenger |  | ThemeWords, BaseNotCarried |
| passed over | ignoré |  | ThemeWords, UnknownToken |
| gradient, gradient stop | dégradé, point de dégradé |  | ThemeWords, WhereAGradient |
| tint | teinte |  | ThemeWords, BackgroundTintOther |
| background picture | image d’arrière-plan |  | ThemeWords, PictureTooLarge |
| a theme's or extension's label | libellé |  | ThemeWords, ExtensionNoObject |
| release (n.) | version |  | UpdatesWords, NoMatch |
| security update | mise à jour de sécurité |  | UpdatesWords, SecurityUpdate |
| package manager | gestionnaire de packages |  | UpdatesWords, PackagedCommandByNone |
| disk image | image disque |  | UpdatesWords, ImageRefusedAccess |
| a running Passenger (instance) | instance de Passenger |  | UpdatesWords, OtherPassengerRan |
| unpack | décompresser |  | UpdatesWords, Unpacking |
| design-time build | génération au moment du design |  | WindowWords, WaitingToRename |
| code-behind | code-behind |  | WindowWords, NoCodeBehind |
| brush (XAML) | pinceau |  | WindowWords, BrushColourFixed |
| central package management | gestion centralisée des packages |  | WindowWords, NotCentralized |
| at the caret | à l’emplacement du curseur |  | WindowWords, NoTestAtCaret |
| diagnostic port | port de diagnostic |  | WindowWords, WaitingForDiagnosticPort |
| Match case / Words / Regex / In selection | Respecter la casse / Mots entiers / Regex / Dans la sélection |  | WindowWords, Option* |
| Vim's modes INSERT / VISUAL / VISUAL LINE / VISUAL BLOCK / REPLACE | INSERTION / VISUEL / VISUEL LIGNE / VISUEL BLOC / REMPLACEMENT |  | WindowWords, Vim* |
| Maintainability Index; cyclomatic complexity; class coupling | index de maintenabilité; complexité cyclomatique; couplage de classe |  | CodeMetricsWords |
| Settings pages: Typing / Analysis and Hints / Code Folding / Saving / Code Style | Saisie / Analyse et indicateurs / Mode Plan / Enregistrement / Style de code |  | SettingsWords, *Page |
| Settings pages: Accessibility / General / Trusted Folders / Diagnostics / Version Control | Accessibilité / Général / Dossiers approuvés / Diagnostics / Contrôle de version |  | SettingsWords, *Page |
| Settings pages: Build, Run and Debug / Languages and Frameworks / Agents | Générer, exécuter, déboguer / Langages et frameworks / Agents |  | SettingsWords, *Page |
| live template; postfix completion | modèle dynamique; complétion postfixée |  | SettingsWords, LiveTemplatesPage |
| signposts; cognitive complexity | repères; complexité cognitive |  | SettingsWords, SignpostsLabel |
| sound cue | signal sonore |  | SettingsWords, SoundCuesLabel |
| screen reader | lecteur d’écran |  | SettingsWords, SoundCuesNote |
| inlay hints | indicateurs (de nom de paramètre/type) |  | SettingsWords, ParameterHintsLabel |
| popup | fenêtre contextuelle |  | SettingsWords, WindowFontFamilyNote |
| font family | famille de polices |  | SettingsWords, WindowFontFamilyLabel |
| override (n.) | substitution |  | SettingsWords, SignpostInheritingLabel |
| Edit and Continue | Modifier & Continuer |  | SettingsWords, HotReloadWhileDebuggingLabel |
| a debugger's stop (n.) | arrêt |  | SettingsWords, ShowElapsedAtStopsLabel |
| symbol server | serveur de symboles |  | SettingsWords, SymbolServersLabel |
| lockfile | fichier de verrouillage |  | SettingsWords, WebRuntimeNote |
| image tag (container) | étiquette d’image |  | SettingsWords, DockerHubTagsLabel |
| registry (container) | registre |  | SettingsWords, BuildKitChecksNote |
| executable (n.) | exécutable |  | SettingsWords, GodotExecutableLabel |
| trace (protocol messages) | tracer |  | SettingsWords, TraceProtocolsLabel |
| exit code | code de sortie |  | SettingsWords |
| processing instruction; start/end tag | instruction de traitement; balise ouvrante/fermante |  | SettingsWords, WrapTagsLabel |
| chord (keys) | séquence de touches |  | SettingsWords, KeymapChordsItBegins |
| mouse shortcut | raccourci souris |  | SettingsWords, MouseShortcutTitle |
| modifier keys | touches de modification |  | SettingsWords, ClickHere |
| previewer | programme d’aperçu |  | XamlWords, StartingPreviewer |
| form (Windows Forms) | formulaire |  | FormWords, TheForm |
| component tray | barre d’état des composants |  | FormWords, InTray |
| event handler | gestionnaire |  | FormWords, GoToHandler |
| markup extension | extension de balisage |  | XamlDiagnosticWords, CannotResolveExtension |
| root element | élément racine |  | XamlWords, EmptyRoot |
| data template; data context | modèle de données; contexte de données |  | XamlDiagnosticWords, CannotResolveInDataContext |
| style (XAML); style class | style; classe de style |  | XamlWords, ExtractStyleTitle |
| converter | convertisseur |  | XamlDiagnosticWords, CreateConverterFix |
| neutral language | langue neutre |  | LocalizationWords, NeutralLanguage |
| layer (dependency map) | couche |  | MapWords, LayerUseBroken |
| node / edge (dependency map) | nœud / lien |  | MapWords, FilterNodes |
| delegate | délégué |  | MapWords, KindDelegate |
| record | record |  | MapWords, KindRecord |
| Low-Level C# | C# de bas niveau |  | IlWords, LowLevelCSharp |
| stylesheet | feuille de style |  | WebWords, HttpStylesheetsOnly |
| network share | partage |  | WebWords, OwnDisksOnly |
| Move to Another File / Move to Namespace | Déplacer vers un autre fichier / Déplacer vers un espace de noms |  | AssistWords, MoveToAnotherFile |
| fix (code fix); quick-fix | correctif; correctif rapide |  | AssistWords, QuickFixKind |
| inheritors | classes dérivées |  | AssistWords, ChooseInheritors |
| usings | directives using |  | AssistWords, RemovedUnusedUsings |
| raw string | chaîne brute |  | AssistWords, RawStringCannotSay |
| type parameter | paramètre de type |  | AssistWords, CompletionKind* |
| untracked (Git) | non suivi |  | AssistWords, UntrackedFile |
| layer (Godot) | couche |  | AssistWords, LayerNamedIn |
| input action (Godot) | action d’entrée |  | AssistWords, AddInputAction |
| Gherkin tag; Scenario Outline | tag; plan du scénario |  | AssistWords, GherkinTag |
| XAML or XML tag | balise |  | AssistWords, TemplateTag |
| escape sequence | séquence d’échappement |  | AssistWords, WrittenWithEscapes |
| Run for files (ESLint/Prettier row) | Exécuter pour les fichiers |  | SettingsWords, ToolFilesLabel |
| override (v., C#) | substituer |  | ExtensionWords, SignatureOverridesOutside |
| primary constructor | constructeur principal |  | ExtensionWords, PrimaryParameterOf |
| lambda | expression lambda |  | ExtensionWords, LambdaWrites |
| unsafe code | code non sécurisé |  | ExtensionWords, HoldsUnsafe |
| extension method | méthode d’extension |  | ExtensionWords, ExtensionParameterFirst |
| method group | groupe de méthodes |  | ExtensionWords, MethodGroup |
| collection (C#) | collection |  | PostfixTemplates, IteratesCollection |
| exception / line / property / function breakpoint | point d’arrêt d’exception / de ligne / de propriété / de fonction |  | DebuggingWords, AddExceptionBreakpoints |
| snapshot point; method tracepoint | point d’instantané; point de trace de méthode |  | DebuggingWords, KindSnapshotPoint |
| hit (n.), hit count (breakpoint) | accès, nombre d’accès |  | DebuggingWords, HitCount |
| log message (tracepoint) | message de journal |  | DebuggingWords, LogMessage |
| bound / pending (breakpoint) | lié / en attente |  | DebuggingWords, BreakpointBound |
| user code / external code / unhandled | code utilisateur / code externe / non gérée |  | DebuggingWords, UserCode |
| managed code; managed heap | code managé; tas managé |  | DebuggingWords, NoChangesToApply |
| overload | surcharge |  | DebuggingWords, MethodNote |
| scope (a Variables row) | portée |  | DebuggingWords, ScopeNoValue |
| implicit evaluation | évaluation implicite |  | DebuggerWords, ImplicitOffStopped |
| debug adapter; debugging session | adaptateur de débogage; session de débogage |  | DebuggingWords, AdapterMissing |
| update handler | gestionnaire de mise à jour |  | DebuggingWords, HandlersUnreached |
| binding error | erreur de liaison |  | DebuggingWords, BindingError |
| debug relay | relais |  | DebuggerWords, RelayBroken |
| box / unbox | boxing / unboxing |  | DebuggerWords, ValueNotBoxed |
| copy (of a program run beside another) | instance |  | LaunchWords, RunningCopies |
| Don't start (a service's Starts choice) | Ne pas démarrer |  | LaunchWords, StartsNothing |
| fast mode (a Compose run's) | mode rapide |  | LaunchWords, FastModeOneRuntime |
| deploy step; publisher (Aspire) | étape de déploiement; éditeur |  | LaunchWords, RunsStep |
| backchannel (Aspire's) | canal de retour |  | AspireWords, StepsBackchannelFailed |
| export preset (Godot) | préréglage d'exportation |  | BuildWords, NoPresets |
| packaged app; register (Windows) | application empaquetée; inscrire |  | LaunchWords, PackagesNeedDeveloperMode |
| workload set | ensemble de charges de travail |  | MobileWords, InstallingWorkloadSet |
| criterion (an .http request's # @expect) | critère |  | EndpointWords, NotACriterion |
| request body; header; redirect (HTTP) | corps; en-tête; redirection |  | EndpointWords, BodyFileUnread |
| hook (Reqnroll); step phrase | hook; phrase |  | BddWords, Hooks |
| design-time factory (EF Core) | fabrique au moment du design |  | MigrationsWords, FactoryFix |
| a menu path in a sentence | Fichier \| Enregistrer (steps apart by a bar, Part 0) |  | SettingsWords, ReformatOnSaveNote |
| force push | push forcé; Push forcé |  | VcsWords, ForcePushTitle |
| Accept Left / Accept Right (merge window) | Accepter la gauche / Accepter la droite |  | VcsWords, AcceptLeft |
| annotated / lightweight tag | étiquette annotée / légère |  | VcsWords, Annotated |
| interactive rebase; Pick, Reword, Edit, Squash, Fixup, Drop | rebasage interactif; git's commands kept |  | VcsWords, InteractiveRebaseTitle |
| passphrase; credential helper | phrase secrète; assistant d'identification |  | VcsWords, PassphraseLabel |
| good / unverified / bad signature | signature {kind} valide / non vérifiée / incorrecte |  | GitWords, SignatureGood |
| connection marked production; Submit (a table's changes) | production; Envoyer |  | DatabaseWords, SubmitToProduction |
| auto-commit / manual commit (a console's) | Validation automatique / Validation manuelle |  | DatabaseWords, AutoCommit |
| time to live (Redis) | durée de vie |  | DatabaseWords, ExpireOnProduction |
| view, trigger, routine, index (database) | vue, déclencheur, routine, index |  | DatabaseWords, ViewsGroup |
| collection (MongoDB); set / sorted set (Redis) | collection; ensemble / ensemble trié |  | DatabaseWords, CollectionsGroup |
| tenant (Entra ID) | locataire |  | DatabaseWords, TenantLabel |
| main scene; Input Map; autoload; plugin (Godot) | scène principale; Contrôles; autoload; plugin |  | GodotWording, MainSceneSection |
| theme color / constant / font / icon / stylebox (Godot) | couleur / constante / police / icône / stylebox de thème |  | GodotWording, Kind |
| uniform (shader) | uniform (le) |  | GodotWording, UniformOf |
| Passenger's helper (node in a game) | assistant de Passenger |  | GodotWording, HelperFailed |
| headless (a game) | sans affichage (headless) |  | GodotWording, HeadlessUnseen |
| the Game window | fenêtre Jeu |  | GodotWording, ShowsAsDrawn |
| Godot's own menus and dialogs (Project \| Export, Editor Settings, Attach Script, Run Project) | kept in English |  | GodotWording, NoExportPresets |
| seam (a fake fills) | point d'injection |  | Refusals, FakeNeedsSeam |
| moment (step back debugging) | moment |  | DebuggingWords, MomentOf |
| past stop | arrêt passé |  | DebuggingWords, GoingOnFromLiveStop |
| plot (a column across calls) | tracer; tracé |  | ToolWindowWords, PlotColumn |
| display (X's, which a window opens on); desktop session; X forwarding | affichage; session de bureau; transfert X |  | CommandLineWords, NoDisplaySet |
| class diagram (a .cd file, shown in the Dependency Map) | diagramme de classes |  | MapWords, DiagramHeading |
| compartment (a type's box's group of fields, properties, methods or events) | compartiment |  | MapWords, KindCompartment |
| interceptor (C#, the method that runs in place of a call) | intercepteur |  | ActionTitles, GoToInterceptor; Microsoft Learn's French (intercepteurs) |
