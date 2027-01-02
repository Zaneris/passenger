# Glossary: Spanish (es)

Passenger's words in Español: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**Spanish for every Spanish-speaking country** (the `es` file serves es-ES, es-MX and the rest): neutral words, never a
region's (*archivo*, not *fichero*; *equipo* or *computadora*, never *ordenador*; *agregar*, as Microsoft writes it).

**Address: usted**, as Visual Studio's and VS Code's Spanish write it.

**Titles** (menus, actions, buttons, tool windows, dialog titles) are an infinitive, as Microsoft's Spanish does:
*Abrir archivo*, *Compilar solución*, *Buscar usos*. Sentence case everywhere (*Historial local*).

**Punctuation:** opening ¿ and ¡ with every question and exclamation.

**Quotation marks** around a name are «…» (CLDR's first for Spanish): `«{name}»`.

**Git:** Microsoft's Spanish translates Git's verbs at length (*fusionar mediante cambio de base*); here *rebase*,
*stash*, *cherry-pick* stay as developers say them (*hacer rebase*), and the verbs Microsoft gives short forms of take
them with the Git word after it in a title: *Enviar (push)*, *Extraer (pull)*, *Recuperar (fetch)*.

**Plurals:** `one`, `many`, `other` (CLDR): `one` is exactly 1, `many` round millions (1 000 000 *de* archivos), `other` the rest. Write `many` wherever a noun follows the count.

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

| English | Español | Keep | Note |
|---|---|---|---|
| solution | solución |  | a .sln or .slnx and the projects it lists |
| project | proyecto |  | a .csproj or other project file |
| solution folder | carpeta de soluciones |  | a folder inside a solution |
| open folder | carpeta abierta |  | the folder the window has open |
| file | archivo |  |  |
| folder | carpeta |  |  |
| path | ruta de acceso |  | a file's place on disk |
| item | elemento |  | a file a project includes (New Item) |
| reference | referencia |  | a project's, package's or assembly's |
| target framework | plataforma de destino |  | net10.0 and the like |
| template | plantilla |  | a project or item template |
| workload | carga de trabajo |  | a .NET workload (Android, iOS) |
| SDK | SDK | keep | the .NET SDK |
| runtime | runtime |  | the .NET runtime |

### Build and run

| English | Español | Keep | Note |
|---|---|---|---|
| build | compilación (n.), compilar (v.) |  | noun; and the verb (Build Solution) |
| rebuild | recompilar |  | Rebuild Solution |
| clean | limpiar |  | Clean Solution |
| run | ejecutar; Ejecución (window) |  | the verb; the Run window takes the noun |
| run configuration | configuración de ejecución |  | what Run and Debug start |
| launch profile | perfil de inicio |  | launchSettings.json's profiles |
| startup project | proyecto de inicio |  |  |
| build configuration | configuración de compilación |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | publicar |  |  |
| deploy | implementar |  |  |
| output | salida |  | a build's or a program's |
| console | consola |  |  |
| terminal | terminal |  | also the Terminal window |
| process | proceso |  | a running program's |
| program | programa |  |  |
| app | aplicación |  |  |
| environment variable | variable de entorno |  |  |
| device | dispositivo |  | a phone, tablet or this machine |
| emulator | emulador |  | Android's |
| simulator | simulador |  | an iOS simulator |

### Debugging

| English | Español | Keep | Note |
|---|---|---|---|
| debug | depurar; Depuración (window) |  | the verb; the Debug window |
| debugger | depurador |  |  |
| breakpoint | punto de interrupción |  |  |
| method breakpoint | punto de interrupción de método |  |  |
| data breakpoint | punto de interrupción de datos |  | breaks when a value changes |
| condition | condición |  | a breakpoint's |
| tracepoint | punto de seguimiento |  | a breakpoint that logs a message |
| exception | excepción |  |  |
| exception settings | configuración de excepciones |  |  |
| watch | inspección |  | an expression watched while paused |
| evaluate expression | evaluar expresión |  |  |
| expression | expresión |  |  |
| value | valor |  |  |
| variable | variable |  |  |
| local variable | variable local |  | also the Locals |
| call stack | pila de llamadas |  | the Frames |
| frame (stack) | marco |  | a stack frame |
| thread | subproceso |  |  |
| step over | paso a paso por procedimientos |  |  |
| step into | paso a paso por instrucciones |  |  |
| step out | paso a paso para salir |  |  |
| smart step into | paso a paso por instrucciones inteligente |  | chooses which call to step into |
| run to cursor | ejecutar hasta el cursor |  |  |
| set next statement | establecer instrucción siguiente |  |  |
| Just My Code | Solo mi código |  |  |
| attach to process | asociar al proceso |  |  |
| detach | desasociar |  |  |
| pause | pausar |  | Pause Program |
| resume | reanudar |  | Resume Program |
| stop | detener |  |  |
| restart | reiniciar |  |  |
| Hot Reload | Recarga activa |  | applies code changes to a running app |
| Step Back | paso atrás |  | goes back to a recorded moment |
| Step Forward | paso adelante |  |  |
| Record Calls | grabar llamadas |  | turns step back debugging's recording on |
| step back debugging | depuración con paso atrás |  | the feature's name; never historical debugging |
| decompile | descompilar |  |  |
| Compiled Code | Código compilado |  | tool window: IL and decompiled C# |
| module | módulo |  | a loaded assembly (Modules) |
| symbol | símbolo |  | a code symbol; debug symbols |
| Live Visual Tree | Árbol visual dinámico |  | tool window: a running app's elements |
| Select Element | Seleccionar elemento |  | picks an element in the running app |
| inspector | inspector |  | Passenger's part inside a running app |

### Code

| English | Español | Keep | Note |
|---|---|---|---|
| code | código |  |  |
| refactor | refactorización (n.), refactorizar (v.) |  | Refactor This… |
| rename | cambiar nombre |  |  |
| extract method | extraer método |  |  |
| inline | insertar en línea |  |  |
| change signature | cambiar firma |  |  |
| safe delete | eliminación segura |  |  |
| move | mover |  | Move… (a type, a file) |
| pull members up / push members down | subir miembros / bajar miembros |  |  |
| optimize imports | optimizar importaciones |  | removes and sorts the usings |
| code cleanup | limpieza de código |  |  |
| reformat code | volver a formatear el código |  |  |
| fixes and refactorings | correcciones y refactorizaciones |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | bombilla |  | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | autocompletado |  | the code completion list |
| parameter info | información de parámetros |  |  |
| go to declaration | ir a la declaración |  |  |
| find usages | buscar usos |  |  |
| usage | uso |  |  |
| hierarchy | jerarquía |  | Call Hierarchy, Type Hierarchy |
| declaration | declaración |  |  |
| definition | definición |  |  |
| implementation | implementación |  |  |
| namespace | espacio de nombres |  |  |
| type | tipo |  | a code type (class, struct) |
| class | clase |  |  |
| interface | interfaz |  |  |
| struct | struct | keep |  |
| enum | enumeración |  |  |
| member | miembro |  |  |
| method | método |  |  |
| function | función |  |  |
| property | propiedad |  |  |
| field | campo |  |  |
| event | evento |  |  |
| parameter | parámetro |  |  |
| argument | argumento |  |  |
| attribute | atributo |  | a C# attribute; an XML attribute is the language's own word for one |
| keyword | palabra clave |  |  |
| statement | instrucción |  |  |
| generated code | código generado |  |  |
| source generator | generador de código fuente |  |  |
| analyzer | analizador |  |  |
| language server | servidor de lenguaje |  |  |
| error | error |  |  |
| warning | advertencia |  |  |
| Problems | Problemas |  | tool window |
| solution-wide analysis | análisis de toda la solución |  |  |
| code clones | clones de código |  | Find Code Clones |
| Dependency Map | Mapa de dependencias |  | tool window |

### The editor

| English | Español | Keep | Note |
|---|---|---|---|
| editor | editor |  |  |
| tab | pestaña |  | an editor's tab |
| split | dividir; quitar división |  | Split Right, Unsplit |
| caret | cursor |  | the text cursor |
| selection | selección |  |  |
| line | línea |  | a line of text |
| column | columna |  | a column of text or of a table |
| line break | salto de línea |  |  |
| indent | sangría |  | indentation |
| whitespace | espacio en blanco |  | Show Whitespaces |
| soft wrap | ajuste de línea |  |  |
| collapse, expand | contraer, expandir |  | folding |
| bookmark | marcador |  |  |
| gutter | margen |  | the editor's margin of marks |
| encoding | codificación |  | a file's |
| undo, redo | deshacer, rehacer |  |  |
| copy, paste, cut | copiar, pegar, cortar |  |  |
| save, save all | guardar, guardar todo |  |  |
| open, close | abrir, cerrar |  |  |
| reload | recargar |  |  |
| delete | eliminar |  | a file, a row: gone |
| remove | quitar |  | from a list or a project: kept elsewhere |
| add | agregar |  |  |
| new | nuevo |  | New File, New Project |
| duplicate | duplicar |  |  |
| comment | comentario |  | a code comment |
| find, replace | buscar, reemplazar |  |  |
| find in files | buscar en archivos |  |  |
| find action | buscar acción |  |  |
| go to | ir a |  | Go to File, Go to Line, Go to Symbol |
| navigate | Navegar |  | the menu |
| preview | vista previa |  | XAML, Markdown, HTML preview |
| designer | diseñador |  | View Designer |
| Toolbox | Cuadro de herramientas |  | tool window |
| control | control |  | a UI control |
| element | elemento |  | a XAML or UI element |
| binding | enlace |  | a data binding |
| read-only | de solo lectura |  |  |

### The window

| English | Español | Keep | Note |
|---|---|---|---|
| tool window | ventana de herramientas |  |  |
| Explorer | Explorador |  | tool window: the folder's and solution's files |
| Structure | Estructura |  | tool window: the file's outline |
| stripe | barra lateral |  | the bars of tool window buttons down the window's sides |
| layout | diseño |  |  |
| dock, float, pin | acoplar, hacer flotante, anclar |  |  |
| toolbar | barra de herramientas |  |  |
| title bar | barra de título |  |  |
| status bar | barra de estado |  |  |
| menu | menú |  |  |
| context menu | menú contextual |  |  |
| dialog | cuadro de diálogo |  |  |
| window | ventana |  |  |
| action | acción |  | an IDE command |
| shortcut | método abreviado |  | a key that runs an action |
| keymap | asignación de teclado |  |  |
| Welcome | Bienvenida |  | the start page |
| recent | recientes |  | Recent Files, Recent Solutions |
| What's New | Novedades |  |  |
| update | actualización (n.), actualizar (v.) |  | Passenger's own update |
| Restart to Update | Reiniciar para actualizar |  |  |
| download | descargar |  |  |
| install, uninstall | instalar, desinstalar |  |  |
| sign in | iniciar sesión |  |  |
| password | contraseña |  |  |
| browser | navegador |  |  |

### Settings and the look

| English | Español | Keep | Note |
|---|---|---|---|
| Settings | Configuración |  | the dialog, and its pages |
| setting, option | configuración, opción |  | a row of Settings |
| Apply, Cancel, OK | Aplicar, Cancelar, Aceptar |  | a dialog's buttons |
| Appearance | Apariencia |  | Settings page |
| theme | tema |  |  |
| dark, light | oscuro, claro |  | a theme's variant |
| color scheme | combinación de colores |  | the code's colors |
| icon theme | tema de iconos |  |  |
| font, font size | fuente, tamaño de fuente |  |  |
| display scale | escala de pantalla |  |  |
| high contrast | contraste alto |  |  |
| language | idioma |  | the language a person reads (Settings \| General \| Language) |
| programming language | lenguaje |  | C#, XAML, GDScript |
| system | sistema |  | as in "System follows your system's languages" |

### Trust and agents

| English | Español | Keep | Note |
|---|---|---|---|
| trusted folder | carpeta de confianza |  |  |
| trust | confiar en |  | Trust Folder |
| untrusted | que no es de confianza |  |  |
| agent | agente |  | a coding agent connected over MCP |
| MCP server | servidor MCP |  |  |
| tool | herramienta |  | an agent's MCP tool |
| allow, deny | permitir, denegar |  | an agent's question |
| Local History | Historial local |  |  |
| change set | conjunto de cambios |  | an entry of Local History |
| label | etiqueta |  | Put Label |

### Git

| English | Español | Keep | Note |
|---|---|---|---|
| repository | repositorio |  |  |
| commit | confirmación (n.), confirmar (v.) |  | noun and verb |
| amend | modificar la confirmación |  | change the last commit |
| push | enviar (push) |  |  |
| pull | extraer (pull) |  |  |
| fetch | recuperar (fetch) |  |  |
| branch | rama |  |  |
| tag | etiqueta |  | a Git tag |
| remote | remoto |  |  |
| merge | combinar (merge) |  |  |
| rebase | hacer rebase |  |  |
| cherry-pick | cherry-pick |  |  |
| stash, unstash | hacer stash, aplicar stash |  |  |
| stage, unstage | almacenar provisionalmente, quitar del almacenamiento provisional |  | Git's index |
| conflict | conflicto |  |  |
| resolve | resolver |  |  |
| Accept Yours, Accept Theirs | Aceptar actual, Aceptar entrante |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | árbol de trabajo |  | the files checked out |
| worktree | worktree | keep | git worktree |
| diff | diferencias |  | Show Diff |
| compare | comparar |  | Compare Files, Compare with Branch |
| revision | revisión |  |  |
| history | historial |  | Show History, the log |
| roll back | revertir |  | Rollback Lines: put lines back as committed |
| revert | revertir |  | a commit undone by a new one |
| check out | hacer checkout |  |  |
| clone | clonar |  |  |
| annotate | anotar |  | Annotate with Git Blame |
| submodule | submódulo |  |  |
| detached HEAD | HEAD desasociado |  |  |
| signing | firma |  | Commit Signing |

### Packages and tests

| English | Español | Keep | Note |
|---|---|---|---|
| package | paquete |  | a NuGet package |
| feed | fuente |  | a NuGet feed |
| version | versión |  |  |
| vulnerability | vulnerabilidad |  |  |
| deprecated | en desuso |  |  |
| transitive | transitivo |  | a package another brings in |
| restore | restaurar |  | NuGet's restore |
| user secrets | secretos de usuario |  | Manage User Secrets |
| development certificate | certificado de desarrollo |  | the HTTPS one |
| test | prueba |  |  |
| Unit Tests | Pruebas unitarias |  | tool window |
| test session | sesión de prueba |  |  |
| continuous testing | pruebas continuas |  |  |
| coverage | cobertura |  | Coverage window |
| passed, failed, skipped | superada, con errores, omitida |  | a test's outcome |
| step definition | definición de paso |  | a Reqnroll binding |
| Step Library | Biblioteca de pasos |  | tool window |
| feature file, scenario, step | archivo de característica, escenario, paso |  | Gherkin's |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | Español | Keep | Note |
|---|---|---|---|
| container | contenedor |  |  |
| image | imagen |  | a container image |
| service | servicio |  | a Compose or .NET service |
| replica | réplica |  |  |
| resource | recurso |  | an Aspire resource |
| orchestration | orquestación |  | Add Aspire Orchestration |
| dashboard | panel |  |  |
| logs, traces, metrics | registros, trazas, métricas |  |  |
| structured logs | registros estructurados |  |  |
| telemetry | telemetría |  |  |
| endpoint | punto de conexión |  |  |
| request, response | solicitud, respuesta |  |  |
| port | puerto |  |  |
| volume | volumen |  | a container volume |

### Profiling

| English | Español | Keep | Note |
|---|---|---|---|
| Performance Profiler | Generador de perfiles de rendimiento |  | tool window |
| profile | generar perfiles |  | the verb: run under the profiler |
| snapshot | instantánea |  |  |
| memory snapshot | instantánea de memoria |  | Get Memory Snapshot |
| heap | montón |  |  |
| allocation | asignación |  |  |
| recording | grabación |  |  |

### Databases

| English | Español | Keep | Note |
|---|---|---|---|
| database | base de datos |  |  |
| DB Deck | Cubierta BD |  | Passenger's database tool window: the language's short form for database, and a ship's deck |
| connection | conexión |  | a database connection |
| connection string | cadena de conexión |  |  |
| table, row | tabla, fila |  |  |
| query | consulta |  |  |
| schema | esquema |  |  |
| migration | migración |  | an EF Core migration |

### Godot

| English | Español | Keep | Note |
|---|---|---|---|
| game | juego |  | a Godot game |
| scene, node, script | escena, nodo, script |  | as Godot's editor names them |
| signal | señal |  |  |
| shader | shader |  |  |
| addon | complemento |  | Passenger's Godot addon |
| export, export template | exportación, plantilla de exportación |  |  |
| game loop | bucle de juego |  | Pause Game Loop |
| frame (game) | fotograma |  | a game's frame (Next Frame) |
| Godot's editor | editor de Godot |  | the person's Godot editor |

## Added while translating

| English | Español | Keep | First at (file, key) |
|---|---|---|---|
| Performance Profiler (tool window title) | Generador de perfiles | | ToolWindowTitles, Profiler (the long form passes a title's bound) |
| Find (tool window) | Búsqueda | | ToolWindowTitles, Find |
| X Tool Window (action showing it) | Ventana X | | ActionTitles, ShowBuild (Ventana Compilación) |
| Explorer (Windows' file manager) | Explorador de archivos | | SharedWords, Explorer |
| File Manager (Linux) | Administrador de archivos | | SharedWords, FileManager |
| Switcher | Selector | | ActionTitles, Switcher |
| Search Everywhere | Buscar en todas partes | | ActionTitles, GoToEverything |
| Toggle X (title) | Alternar X | | ActionTitles, ToggleBookmark |
| occurrence | repetición | | ActionTitles, NextOccurrence |
| match (a search's) | coincidencia | | NavigationWords, Matches |
| design-time build | compilación en tiempo de diseño | | WindowWords, WaitingToRename |
| Trash | Papelera | | EditorWords, DeletedOutright |
| unload / reload project | descargar el proyecto / volver a cargar el proyecto | | ActionTitles, UnloadProject |
| region (the window's, Next Region) | área | | ActionTitles, NextRegion |
| region (#region in code) | región | | ActionTitles, GoToRegion |
| stash Pop / Apply / Drop | Aplicar y quitar / Aplicar / Descartar… | | ToolWindowWords, PopStash |
| Stashes (tab) | Stash | | ToolWindowWords, StashesTab |
| staged / partly staged (a changed file's tag) | almacenado provisionalmente / almacenado provisionalmente en parte | | VcsWords, StagedTag |
| Unversioned Files | Archivos sin versionar | | ToolWindowWords, UnversionedGroup |
| severity: Low, Moderate, High, Critical | gravedad: Baja, Moderada, Alta, Crítica | | ToolWindowWords, SeverityLow |
| downgrade | cambiar a versión anterior | | ToolWindowWords, DowngradePackage |
| package source mapping | asignación de orígenes de paquetes | | ToolWindowWords, SourceMapping |
| Sources (NuGet tab) | Orígenes | | ToolWindowWords, SourcesTab |
| Prerelease (check box) | Incluir versión preliminar | | ToolWindowWords, Prerelease |
| Sign-off | Sign-off | keep | ToolWindowWords, SignOff |
| Vim's modes (NORMAL, INSERT, VISUAL…) | as Vim names them | keep | WindowWords, VimNormal |
| regex | expresión regular (Regex on the toggle) | | TextSearch, RegexStopped |
| sound cue | señal sonora | | SettingsWords, SoundCuesLabel |
| signposts (above types and members) | indicadores | | SettingsWords, SignpostsLabel |
| Live Templates | Plantillas dinámicas | | SettingsWords, LiveTemplatesPage |
| Postfix Completion | Autocompletado de postfijo | | SettingsWords, PostfixPage |
| screen reader | lector de pantalla | | SettingsWords, SoundCuesNote |
| folding (Code Folding) | plegado | | MenuTitles, Folding |
| mouse | mouse | | SettingsWords, MouseWheel |
| headless (Godot, a browser) | sin interfaz gráfica | | SettingsWords, GodotTestsWindowedNote |
| popup | ventana emergente (elemento emergente in lists) | | SettingsWords, FindResultsNote |
| untracked (Git) | sin seguimiento | | AssistWords |
| record (C#) | registro | | AssistWords |
| hooks (Reqnroll, startup, update handlers') | hooks | keep (enlace is binding) | AssistWords |
| shading language | lenguaje de sombreado | | AssistWords |
| autoload (Godot) | carga automática | | AssistWords, DebuggerWords Autoloads |
| Suppress (ESLint) | Suprimir | | WebWords |
| fake / test doubles | objeto falso / dobles de prueba | | AssistWords |
| previewer | vista previa | | XamlWords |
| designer (WinForms) | diseñador | | DesignerCode, LiveTreeWords |
| layer | capa | | XamlWords |
| raw string | cadena sin formato | | AssistWords |
| code-behind | código subyacente | | XamlWords |
| source generator | generador de código fuente | | AssistWords |
| hit (a breakpoint's) / hit count | visita / número de visitas | | DebuggingWords HitCount |
| snapshot point | punto de instantánea | | DebuggingWords KindSnapshotPoint |
| log message (tracepoint) | mensaje de registro | | DebuggingWords LogMessage |
| Suspend execution / Suspend If | Suspender la ejecución / Suspender si | | DebuggingWords |
| user code / external code | código de usuario / código externo | | DebuggingWords |
| debuggee | programa depurado | | DebuggerWords |
| relay (device debugging) | relé | | DebuggerWords Relay* |
| boxing / unboxing | conversión boxing / unboxing | | DebuggerWords |
| Edit and Continue | Editar y continuar | | DebuggerWords LoadedWithoutEnc |
| heap | montón | | ProfilingWords, DebuggerWords |
| sample (profiler) | muestra | | ProfilingWords |
| flame graph / hot spots | gráfico de llama / puntos críticos | | ProfilingWords tabs |
| measure / arrange (layout passes) | medición / organización | | ProfilingWords |
| render (Avalonia, Godot) | representación (representador) | | ProfilingWords |
| retained bytes | bytes retenidos | | ProfilingWords |
| binding (XAML) | enlace | | LiveTreeWords |
| overlay (debug overlays) | capa | | LiveTreeWords |
| Build images, as deployed / Fast (container Mode) | Compilar imágenes, como en la implementación / Rápido (modo rápido) | | LaunchWords ImagesMode, FastMode |
| Don't start (a service's Run does) | No iniciar | | LaunchWords StartsNothing |
| Use external console | Usar consola externa | | LaunchWords UseExternalConsole |
| run of several parts / part | varias partes / parte | | LaunchWords SeveralPartsKind |
| deploy (AppHost step) | implementar (implementación) | | LaunchWords, AppHostPipeline |
| publisher (AppHost) | publicador | | BuildWords |
| push (an image, a tag, a branch) | enviar (envío) | | BuildWords, VcsWords |
| fetch (verb, status) | recuperar (recuperación) | | VcsWords |
| force push | forzar envío | | VcsWords ForcePushButton |
| backing services | servicios de respaldo | | LaunchWords KeepBackingServices |
| dashboard (Aspire) | panel | | AspireWords, LaunchWords |
| prune / dangling image | purgar / imagen pendiente | | ContainerWords |
| healthy / health | en buen estado / salud | | ContainerWords, AspireWords |
| production (a connection) | producción | | DatabaseWords |
| time to live (Redis) | período de vida | | DatabaseWords |
| statement (SQL) | instrucción | | DatabaseWords |
| commit / roll back (a transaction) | confirmar / revertir | | DatabaseWords |
| credential store | almacén de credenciales | | DatabaseWords |
| test / continuous testing / coverage | prueba / pruebas continuas / cobertura | | TestingWords |
| migration / startup project / design-time factory | migración / proyecto de inicio / generador en tiempo de diseño | | MigrationsWords |
| scenario outline | esquema del escenario | | BddWords |
| Accept Yours / Accept Theirs | Aceptar la suya / Aceptar la entrante | | VcsWords |
| a diff (the view) | comparación (its content: diferencias) | | VcsWords |
| hit count / feed (NuGet) | número de visitas / fuente | | (as above) |
| Godot addon (Passenger's) / Godot plugin | complemento / plugin | | GodotWording, Refusals NoGodotAddonIn |
| autoload (Godot) | carga automática | | GodotWording |
| helper (Passenger's node in a game) | asistente | | GodotWording HelperFailed |
| headless (a game) | sin interfaz gráfica | | GodotWording HeadlessUnseen |
| uniform (shader) / shading reference | uniform / referencia de sombreado | | GodotWording |
| a mobile head (Mac Catalyst, Android) | destino | as MobileWords | Refusals NothingTrimmed |
| the caret | cursor (never "símbolo de intercalación") | | Refusals, fixed in DebuggingWords/VcsWords |
| seam (a fake's) | punto de inserción | | Refusals FakeNeedsSeam |
| instrumentation (Android tests) | instrumentación | | Refusals NoInstrumentation |
| SSH host key / bastion | clave de host SSH | | Refusals SshHostKeyUnknown |
| Replace Them (the container replace question's button) | Reemplazarlos | | ContainerWords, ReplaceThem |
| a menu path in a sentence | each step's title, " \| " between (Ejecutar \| Editar configuraciones; a title's … kept or left as the English writes it) | | LaunchWords, ConfigurationPlace |
| moment (step back debugging) | momento |  | DebuggingWords, MomentOf |
| past stop | detención pasada |  | DebuggingWords, GoingOnFromLiveStop |
| plot (a column across calls) | trazar; trazado |  | ToolWindowWords, PlotColumn |
| display (X's, which a window opens on); desktop session; X forwarding | pantalla; sesión de escritorio; reenvío de X |  | CommandLineWords, NoDisplaySet |
| class diagram (a .cd file, shown in the Dependency Map) | diagrama de clases |  | MapWords, DiagramHeading |
| compartment (a type's box's group of fields, properties, methods or events) | compartimento |  | MapWords, KindCompartment |
| interceptor (C#, the method that runs in place of a call) | interceptor |  | ActionTitles, GoToInterceptor; Microsoft Learn's Spanish (interceptores) |
