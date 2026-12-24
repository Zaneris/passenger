# Glossary: Portuguese (Brazil) (pt)

Passenger's words in Português: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**Brazilian Portuguese** (decisions.md): `pt` is CLDR's Brazilian Portuguese, and pt-PT reaches it
too. Brazilian words and spelling: *arquivo*, *tela*, *usuário*, *aplicativo*, *excluir*, *salvar*; never *ficheiro*,
*ecrã*, *utilizador*, *aplicação* in the European sense.

**Address: você**, as Microsoft's Brazilian Portuguese does.

**Titles** (menus, actions, buttons, tool windows, dialog titles) are an infinitive in Title Case, as Visual Studio's
Brazilian Portuguese writes them: *Abrir Arquivo*, *Ir para Declaração*, *Histórico Local* (articles and prepositions
lower case). Sentences take sentence case.

**Quotation marks** around a name are “…” (CLDR's for Portuguese): `“{name}”`.

**Git:** Visual Studio's Brazilian Portuguese keeps Git's words with a verb before them: *Fazer Commit*, *Efetuar
Push*, *Efetuar Pull*, *Efetuar Fetch*, *Efetuar Rebase*; *Mesclar* for merge.

**Plurals:** `one`, `many`, `other` (CLDR's `pt`, which is Brazil's): `one` is 0 and 1 (and 1.5), `many` round millions (1.000.000 *de* arquivos), `other` the rest. Write `many` wherever a noun follows the count.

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

| English | Português | Keep | Note |
|---|---|---|---|
| solution | Solução |  | a .sln or .slnx and the projects it lists |
| project | Projeto |  | a .csproj or other project file |
| solution folder | Pasta de Solução |  | a folder inside a solution |
| open folder | pasta aberta |  | the folder the window has open |
| file | arquivo |  |  |
| folder | pasta |  |  |
| path | caminho |  | a file's place on disk |
| item | Item |  | a file a project includes (New Item) |
| reference | referência |  | a project's, package's or assembly's |
| target framework | estrutura de destino |  | net10.0 and the like |
| template | modelo |  | a project or item template |
| workload | carga de trabalho |  | a .NET workload (Android, iOS) |
| SDK | SDK | keep | the .NET SDK |
| runtime | runtime |  | the .NET runtime |

### Build and run

| English | Português | Keep | Note |
|---|---|---|---|
| build | Build (n.), Compilar (v.) |  | noun; and the verb (Build Solution) |
| rebuild | Recompilar |  | Rebuild Solution |
| clean | Limpar |  | Clean Solution |
| run | Executar; Execução (window) |  | the verb; the Run window takes the noun |
| run configuration | configuração de execução |  | what Run and Debug start |
| launch profile | perfil de inicialização |  | launchSettings.json's profiles |
| startup project | projeto de inicialização |  |  |
| build configuration | configuração de build |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | Publicar |  |  |
| deploy | Implantar |  |  |
| output | saída |  | a build's or a program's |
| console | console |  |  |
| terminal | terminal |  | also the Terminal window |
| process | processo |  | a running program's |
| program | programa |  |  |
| app | aplicativo |  |  |
| environment variable | variável de ambiente |  |  |
| device | dispositivo |  | a phone, tablet or this machine |
| emulator | emulador |  | Android's |
| simulator | simulador |  | an iOS simulator |

### Debugging

| English | Português | Keep | Note |
|---|---|---|---|
| debug | Depurar; Depuração (window) |  | the verb; the Debug window |
| debugger | depurador |  |  |
| breakpoint | ponto de interrupção |  |  |
| method breakpoint | ponto de interrupção de método |  |  |
| data breakpoint | ponto de interrupção de dados |  | breaks when a value changes |
| condition | condição |  | a breakpoint's |
| tracepoint | ponto de rastreamento |  | a breakpoint that logs a message |
| exception | exceção |  |  |
| exception settings | Configurações de Exceção |  |  |
| watch | inspeção |  | an expression watched while paused |
| evaluate expression | Avaliar Expressão |  |  |
| expression | expressão |  |  |
| value | valor |  |  |
| variable | variável |  |  |
| local variable | variável local |  | also the Locals |
| call stack | pilha de chamadas |  | the Frames |
| frame (stack) | quadro |  | a stack frame |
| thread | thread |  |  |
| step over | Depuração Parcial |  |  |
| step into | Intervir |  |  |
| step out | Depuração Circular |  |  |
| smart step into | Intervir Inteligente |  | chooses which call to step into |
| run to cursor | Executar até o Cursor |  |  |
| set next statement | Definir Próxima Instrução |  |  |
| Just My Code | Apenas Meu Código |  |  |
| attach to process | Anexar ao Processo |  |  |
| detach | Desanexar |  |  |
| pause | Pausar |  | Pause Program |
| resume | Retomar |  | Resume Program |
| stop | Parar |  |  |
| restart | Reiniciar |  |  |
| Hot Reload | Recarga Dinâmica |  | applies code changes to a running app |
| Step Back | Passo Atrás |  | goes back to a recorded moment |
| Step Forward | Passo à Frente |  |  |
| Record Calls | Gravar Chamadas |  | turns step back debugging's recording on |
| step back debugging | depuração com passo atrás |  | the feature's name; never historical debugging |
| decompile | descompilar |  |  |
| Compiled Code | Código Compilado |  | tool window: IL and decompiled C# |
| module | módulo |  | a loaded assembly (Modules) |
| symbol | símbolo |  | a code symbol; debug symbols |
| Live Visual Tree | Árvore Visual Dinâmica |  | tool window: a running app's elements |
| Select Element | Selecionar Elemento |  | picks an element in the running app |
| inspector | inspetor |  | Passenger's part inside a running app |

### Code

| English | Português | Keep | Note |
|---|---|---|---|
| code | código |  |  |
| refactor | Refatoração (n.), Refatorar (v.) |  | Refactor This… |
| rename | Renomear |  |  |
| extract method | Extrair Método |  |  |
| inline | Embutir |  |  |
| change signature | Alterar Assinatura |  |  |
| safe delete | Exclusão Segura |  |  |
| move | Mover |  | Move… (a type, a file) |
| pull members up / push members down | Mover Membros para Cima / Mover Membros para Baixo |  |  |
| optimize imports | Otimizar Importações |  | removes and sorts the usings |
| code cleanup | Limpeza de Código |  |  |
| reformat code | Reformatar Código |  |  |
| fixes and refactorings | Correções e Refatorações |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | lâmpada |  | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | Autocompletar |  | the code completion list |
| parameter info | Informações de Parâmetro |  |  |
| go to declaration | Ir para Declaração |  |  |
| find usages | Localizar Usos |  |  |
| usage | uso |  |  |
| hierarchy | Hierarquia |  | Call Hierarchy, Type Hierarchy |
| declaration | declaração |  |  |
| definition | definição |  |  |
| implementation | implementação |  |  |
| namespace | namespace |  |  |
| type | tipo |  | a code type (class, struct) |
| class | classe |  |  |
| interface | interface |  |  |
| struct | struct | keep |  |
| enum | enumeração |  |  |
| member | membro |  |  |
| method | método |  |  |
| function | função |  |  |
| property | propriedade |  |  |
| field | campo |  |  |
| event | evento |  |  |
| parameter | parâmetro |  |  |
| argument | argumento |  |  |
| attribute | atributo |  | a C# attribute; an XML attribute is the language's own word for one |
| keyword | palavra-chave |  |  |
| statement | instrução |  |  |
| generated code | código gerado |  |  |
| source generator | gerador de origem |  |  |
| analyzer | analisador |  |  |
| language server | servidor de linguagem |  |  |
| error | erro |  |  |
| warning | aviso |  |  |
| Problems | Problemas |  | tool window |
| solution-wide analysis | análise de toda a solução |  |  |
| code clones | clones de código |  | Find Code Clones |
| Dependency Map | Mapa de Dependências |  | tool window |

### The editor

| English | Português | Keep | Note |
|---|---|---|---|
| editor | editor |  |  |
| tab | guia |  | an editor's tab |
| split | Dividir; Desfazer Divisão |  | Split Right, Unsplit |
| caret | cursor |  | the text cursor |
| selection | seleção |  |  |
| line | linha |  | a line of text |
| column | coluna |  | a column of text or of a table |
| line break | quebra de linha |  |  |
| indent | recuo |  | indentation |
| whitespace | espaço em branco |  | Show Whitespaces |
| soft wrap | quebra automática de linha |  |  |
| collapse, expand | Recolher, Expandir |  | folding |
| bookmark | indicador |  |  |
| gutter | margem |  | the editor's margin of marks |
| encoding | codificação |  | a file's |
| undo, redo | Desfazer, Refazer |  |  |
| copy, paste, cut | Copiar, Colar, Recortar |  |  |
| save, save all | Salvar, Salvar Tudo |  |  |
| open, close | Abrir, Fechar |  |  |
| reload | Recarregar |  |  |
| delete | Excluir |  | a file, a row: gone |
| remove | Remover |  | from a list or a project: kept elsewhere |
| add | Adicionar |  |  |
| new | Novo |  | New File, New Project |
| duplicate | Duplicar |  |  |
| comment | comentário |  | a code comment |
| find, replace | Localizar, Substituir |  |  |
| find in files | Localizar nos Arquivos |  |  |
| find action | Localizar Ação |  |  |
| go to | Ir para |  | Go to File, Go to Line, Go to Symbol |
| navigate | Navegar |  | the menu |
| preview | Visualização |  | XAML, Markdown, HTML preview |
| designer | Designer |  | View Designer |
| Toolbox | Caixa de Ferramentas |  | tool window |
| control | controle |  | a UI control |
| element | elemento |  | a XAML or UI element |
| binding | associação |  | a data binding |
| read-only | somente leitura |  |  |

### The window

| English | Português | Keep | Note |
|---|---|---|---|
| tool window | janela de ferramentas |  |  |
| Explorer | Explorador |  | tool window: the folder's and solution's files |
| Structure | Estrutura |  | tool window: the file's outline |
| stripe | barra lateral |  | the bars of tool window buttons down the window's sides |
| layout | layout |  |  |
| dock, float, pin | Encaixar, Flutuar, Fixar |  |  |
| toolbar | barra de ferramentas |  |  |
| title bar | barra de título |  |  |
| status bar | barra de status |  |  |
| menu | menu |  |  |
| context menu | menu de contexto |  |  |
| dialog | caixa de diálogo |  |  |
| window | janela |  |  |
| action | ação |  | an IDE command |
| shortcut | atalho |  | a key that runs an action |
| keymap | mapeamento de teclado |  |  |
| Welcome | Boas-vindas |  | the start page |
| recent | Recentes |  | Recent Files, Recent Solutions |
| What's New | Novidades |  |  |
| update | Atualização (n.), Atualizar (v.) |  | Passenger's own update |
| Restart to Update | Reiniciar para Atualizar |  |  |
| download | Baixar |  |  |
| install, uninstall | Instalar, Desinstalar |  |  |
| sign in | Entrar |  |  |
| password | senha |  |  |
| browser | navegador |  |  |

### Settings and the look

| English | Português | Keep | Note |
|---|---|---|---|
| Settings | Configurações |  | the dialog, and its pages |
| setting, option | configuração, opção |  | a row of Settings |
| Apply, Cancel, OK | Aplicar, Cancelar, OK |  | a dialog's buttons |
| Appearance | Aparência |  | Settings page |
| theme | tema |  |  |
| dark, light | Escuro, Claro |  | a theme's variant |
| color scheme | esquema de cores |  | the code's colors |
| icon theme | tema de ícones |  |  |
| font, font size | fonte, tamanho da fonte |  |  |
| display scale | escala da tela |  |  |
| high contrast | Alto Contraste |  |  |
| language | idioma |  | the language a person reads (Settings \| General \| Language) |
| programming language | linguagem |  | C#, XAML, GDScript |
| system | sistema |  | as in "System follows your system's languages" |

### Trust and agents

| English | Português | Keep | Note |
|---|---|---|---|
| trusted folder | pasta confiável |  |  |
| trust | Confiar |  | Trust Folder |
| untrusted | não confiável |  |  |
| agent | agente |  | a coding agent connected over MCP |
| MCP server | servidor MCP |  |  |
| tool | ferramenta |  | an agent's MCP tool |
| allow, deny | Permitir, Negar |  | an agent's question |
| Local History | Histórico Local |  |  |
| change set | conjunto de alterações |  | an entry of Local History |
| label | rótulo |  | Put Label |

### Git

| English | Português | Keep | Note |
|---|---|---|---|
| repository | repositório |  |  |
| commit | commit (n.), Fazer Commit (v.) |  | noun and verb |
| amend | Alterar Commit |  | change the last commit |
| push | Efetuar Push |  |  |
| pull | Efetuar Pull |  |  |
| fetch | Efetuar Fetch |  |  |
| branch | branch |  |  |
| tag | tag |  | a Git tag |
| remote | remoto |  |  |
| merge | Mesclar |  |  |
| rebase | Efetuar Rebase |  |  |
| cherry-pick | cherry-pick |  |  |
| stash, unstash | Fazer Stash, Aplicar Stash |  |  |
| stage, unstage | Preparar, Cancelar Preparação |  | Git's index |
| conflict | conflito |  |  |
| resolve | Resolver |  |  |
| Accept Yours, Accept Theirs | Aceitar Atual, Aceitar Entrada |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | árvore de trabalho |  | the files checked out |
| worktree | worktree | keep | git worktree |
| diff | Comparação |  | Show Diff |
| compare | Comparar |  | Compare Files, Compare with Branch |
| revision | revisão |  |  |
| history | histórico |  | Show History, the log |
| roll back | Reverter |  | Rollback Lines: put lines back as committed |
| revert | Reverter |  | a commit undone by a new one |
| check out | Fazer Check-out |  |  |
| clone | Clonar |  |  |
| annotate | Anotar |  | Annotate with Git Blame |
| submodule | submódulo |  |  |
| detached HEAD | HEAD desanexado |  |  |
| signing | assinatura |  | Commit Signing |

### Packages and tests

| English | Português | Keep | Note |
|---|---|---|---|
| package | pacote |  | a NuGet package |
| feed | feed |  | a NuGet feed |
| version | versão |  |  |
| vulnerability | vulnerabilidade |  |  |
| deprecated | preterido |  |  |
| transitive | transitivo |  | a package another brings in |
| restore | Restaurar |  | NuGet's restore |
| user secrets | segredos do usuário |  | Manage User Secrets |
| development certificate | certificado de desenvolvimento |  | the HTTPS one |
| test | teste |  |  |
| Unit Tests | Testes de Unidade |  | tool window |
| test session | sessão de teste |  |  |
| continuous testing | Teste Contínuo |  |  |
| coverage | cobertura |  | Coverage window |
| passed, failed, skipped | Aprovado, Com Falha, Ignorado |  | a test's outcome |
| step definition | definição de etapa |  | a Reqnroll binding |
| Step Library | Biblioteca de Etapas |  | tool window |
| feature file, scenario, step | arquivo de funcionalidade, cenário, etapa |  | Gherkin's |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | Português | Keep | Note |
|---|---|---|---|
| container | contêiner |  |  |
| image | imagem |  | a container image |
| service | serviço |  | a Compose or .NET service |
| replica | réplica |  |  |
| resource | recurso |  | an Aspire resource |
| orchestration | orquestração |  | Add Aspire Orchestration |
| dashboard | painel |  |  |
| logs, traces, metrics | logs, rastreamentos, métricas |  |  |
| structured logs | logs estruturados |  |  |
| telemetry | telemetria |  |  |
| endpoint | ponto de extremidade |  |  |
| request, response | solicitação, resposta |  |  |
| port | porta |  |  |
| volume | volume |  | a container volume |

### Profiling

| English | Português | Keep | Note |
|---|---|---|---|
| Performance Profiler | Criador de Perfil de Desempenho |  | tool window |
| profile | Criar Perfil |  | the verb: run under the profiler |
| snapshot | instantâneo |  |  |
| memory snapshot | instantâneo de memória |  | Get Memory Snapshot |
| heap | heap |  |  |
| allocation | alocação |  |  |
| recording | gravação |  |  |

### Databases

| English | Português | Keep | Note |
|---|---|---|---|
| database | banco de dados |  |  |
| DB Deck | Convés BD |  | Passenger's database tool window: the language's short form for database, and a ship's deck |
| connection | conexão |  | a database connection |
| connection string | cadeia de conexão |  |  |
| table, row | tabela, linha |  |  |
| query | consulta |  |  |
| schema | esquema |  |  |
| migration | migração |  | an EF Core migration |

### Godot

| English | Português | Keep | Note |
|---|---|---|---|
| game | jogo |  | a Godot game |
| scene, node, script | cena, nó, script |  | as Godot's editor names them |
| signal | sinal |  |  |
| shader | shader |  |  |
| addon | complemento |  | Passenger's Godot addon |
| export, export template | exportação, modelo de exportação |  |  |
| game loop | loop do jogo |  | Pause Game Loop |
| frame (game) | quadro |  | a game's frame (Next Frame) |
| Godot's editor | editor do Godot |  | the person's Godot editor |

## Added while translating

| English | Português | Keep | First at (file, key) |
|---|---|---|---|
| Show (an action's verb) | Mostrar |  | ActionTitles ShowLog |
| View (the menu; View Code, View Designer) | Exibir |  | MenuTitles View |
| Build (the menu) | Compilação |  | MenuTitles Build |
| Refresh | Atualizar |  | ActionTitles DatabaseRefresh |
| Rerun | Reexecutar |  | ActionTitles Rerun |
| abort (a rebase, a merge, a cherry-pick) | Anular |  | ActionTitles AbortRebase |
| X Tool Window (the action showing it) | Janela de X |  | ActionTitles ShowBuild |
| folding | Dobramento |  | MenuTitles Folding |
| Go to Source | Ir para o Código |  | SharedWords GoToSource |
| unpin | Desafixar |  | ActionTitles UnpinTab |
| log (a program's) | log (o log, os logs) |  | ActionTitles ContainersLog |
| trace | rastreamento |  | ActionTitles ContainersShowTrace |
| graph (Aspire's) | grafo |  | ActionTitles AspireGraph |
| Commit / Roll Back (a database's) | Confirmar / Reverter |  | ActionTitles DatabaseCommit |
| Indent / Outdent (editor actions) | Aumentar Recuo / Diminuir Recuo |  | EditorActionTitles Indent |
| Uncomment | Remover Comentário |  | EditorActionTitles Uncomment |
| Quit Passenger (macOS) | Encerrar Passenger |  | ActionTitles QuitPassenger |
| gender: branch, commit, build, log | masculine (o branch, o commit, o build, o log) |  | ActionTitles NewBranch |
| gender: tag, worktree | feminine (a tag, a worktree) |  | ActionTitles NewTag |
| Auto Hide | Ocultar Automaticamente |  | DockingWords AutoHide |
| (window) edge | borda |  | DockingWords LeftEdge |
| regex | expressão regular |  | TextSearch RegexStopped |
| match (search) / occurrence | correspondência / ocorrência |  | NavigationWords Matches |
| file mask; scope; directory | máscara de arquivo; escopo; diretório |  | NavigationWords FileMask |
| File Nesting | Aninhamento de Arquivos |  | ExplorerWords FileNesting |
| shared project | projeto compartilhado |  | ExplorerWords SharedUnimported |
| Dependencies | Dependências |  | ExplorerWords Dependencies |
| Trash | Lixeira |  | EditorWords DeletedOutright |
| glyph | glifo |  | EditorWords MissingGlyphs |
| byte order mark | marca de ordem de byte |  | TextWords ByteOrderMarkAdded |
| Sort Ascending / Descending | Classificar em Ordem Crescente / Decrescente |  | TableWords SortAscending |
| Note / Unnecessary code (a problem's kind) | Observação / Código desnecessário |  | MarkerWords ToldAt |
| Welcome to Passenger | Boas-vindas ao Passenger |  | WelcomeWords WelcomeTitle |
| Solution Filter | Filtro de Solução |  | WelcomeWords |
| Vim mode; mapping; flag | modo Vim; mapeamento; sinalizador |  | VimWords NotDone |
| outline (Structure) | estrutura de tópicos |  | ToolWindowWords OutlineShowsHere |
| Callers / Callees | Chamadores / Chamados |  | ToolWindowWords Callers |
| Supertypes / Subtypes | Supertipos / Subtipos |  | ToolWindowWords Supertypes |
| token (lexical) | token |  | ToolWindowWords CloneSetTip |
| staged / partly staged (a changed file's tag) | preparado / parcialmente preparado |  | VcsWords StagedTag |
| Unversioned Files | Arquivos Não Versionados |  | ToolWindowWords UnversionedGroup |
| Pop / Apply / Drop (a stash) | Retirar / Aplicar / Descartar |  | ToolWindowWords PopStash |
| advisory (security) | comunicado |  | ToolWindowWords Advisory |
| severity Low / Moderate / High / Critical | Baixa / Moderada / Alta / Crítica |  | ToolWindowWords SeverityLow |
| Downgrade | Fazer Downgrade |  | ToolWindowWords DowngradePackage |
| Prerelease | Pré-lançamento |  | ToolWindowWords Prerelease |
| package source mapping | mapeamento de origem de pacotes |  | ToolWindowWords LeftOutByMapping |
| Health | Integridade |  | ToolWindowWords DetailsHealth |
| Data Inspector | Inspetor de Dados |  | ToolWindowWords DataInspector |
| User code (Just My Code) | Código do usuário |  | ToolWindowWords UserCodeColumn |
| Shell path (Settings row) | Caminho do shell |  | ToolWindowWords ShellPathNamesNone |
| View Designer | Exibir Designer |  | ActionTitles FormDesignOnly |
| IDE (gender in pt) | o IDE (masculine) |  | WindowWords IdeInternalErrors |
| design-time build | build em tempo de design |  | WindowWords WaitingToRename |
| string (code) | cadeia de caracteres |  | WindowWords IndentationAlready |
| code-behind / markup | code-behind / marcação |  | WindowWords NoCodeBehind |
| writable; Make Writable | gravável; Tornar Gravável |  | WindowWords MakeWritable |
| prefix key | tecla de prefixo |  | WindowWords PrefixPressed |
| release notes | notas de versão |  | WindowWords NoReleaseNotes |
| Trust Parent Folder / Open Without Trusting | Confiar na Pasta Pai / Abrir sem Confiar |  | WindowWords TrustParent |
| Restore / Maximize / Minimize (window buttons) | Restaurar / Maximizar / Minimizar |  | WindowWords Restore |
| central package management | gerenciamento central de pacotes |  | WindowWords NotCentralized |
| diagnostic port | porta de diagnóstico |  | WindowWords WaitingForDiagnosticPort |
| Match case / Words / Regex | Diferenciar maiúsculas de minúsculas / Palavras inteiras / Expressão regular |  | WindowWords OptionMatchCase |
| Vim's mode names (NORMAL, INSERT, VISUAL…) | kept as Vim writes them |  | WindowWords VimModes |
| override (n.) | substituição |  | SettingsWords SignpostInheritingLabel |
| popup | pop-up |  | SettingsWords WindowFontFamilyNote |
| ligatures | ligaduras |  | SettingsWords LigaturesLabel |
| fold (v.) | dobrar |  | SettingsWords FoldFileHeaderNote |
| autosave | salvamento automático |  | SettingsWords OptimizeImportsOnSaveNote |
| formatter | formatador |  | SettingsWords CSharpFormatterLabel |
| Docker image tag | tag de imagem |  | SettingsWords DockerHubTagsLabel |
| lockfile | arquivo de lock |  | SettingsWords WebRuntimeFromLockfileChoice |
| container engine | mecanismo de contêiner |  | SettingsWords ContainerEngineLabel |
| Edit and Continue | Editar e Continuar |  | SettingsWords HotReloadWhileDebuggingLabel |
| symbol server | servidor de símbolos |  | SettingsWords SymbolServersLabel |
| headless | em modo headless |  | SettingsWords GodotTestsWindowedNote |
| delegate | delegado |  | SettingsWords CompletionParenthesesNote |
| Always for this folder | Sempre para esta pasta |  | SettingsWords AgentFoldersNote |
| Live Templates / Postfix Completion | Modelos Dinâmicos / Autocompletar Pós-fixado |  | SettingsWords LiveTemplatesPage |
| Languages and Frameworks | Linguagens e Frameworks |  | SettingsWords LanguagesPage |
| Version Control | Controle de Versão |  | SettingsWords VersionControlPage |
| Trusted Folders | Pastas Confiáveis |  | SettingsWords TrustPage |
| Narrator (Windows) | Narrador |  | SettingsWords SoundCuesNote |
| English (a language's own name) | English |  | SettingsWords LanguageEnglish |
| base type; inheritors | tipo base; herdeiros |  | AssistWords SelectBaseAndMembers |
| fix (n.); Quick-fix; Refactoring | correção; Correção rápida; Refatoração |  | AssistWords QuickFixKind |
| severity; diagnostic | gravidade; diagnóstico |  | AssistWords RoslynTakes |
| raw string | cadeia de caracteres bruta |  | AssistWords RawStringCannotSay |
| untracked / tracked (Git) | não rastreado / rastreado |  | AssistWords UntrackedFolder |
| hook (Reqnroll) | hook |  | AssistWords Hooks |
| Scenario Outline; doc string | esquema de cenário; doc string |  | AssistWords GherkinExamples |
| Gherkin tag | tag |  | AssistWords GherkinTag |
| input action; autoload; group (Godot) | ação de entrada; autoload; grupo |  | AssistWords AddInputAction |
| uniform; render mode (shaders) | uniform; modo de renderização |  | AssistWords ShaderRenderMode |
| overload | sobrecarga |  | AssistWords MoreOverloads |
| record; union; local function | registro; união; função local |  | AssistWords TheDeclared |
| type parameter; named argument | parâmetro de tipo; argumento nomeado |  | AssistWords CompletionKind |
| Select None; Next (a dialog's button) | Desmarcar Tudo; Avançar |  | AssistWords SelectNone |
| Rename Anyway / Delete Anyway | Renomear Mesmo Assim / Excluir Mesmo Assim |  | AssistWords RenameAnyway |
| theme source | fonte (de temas) |  | ThemeWords PathsNoList |
| package manager | gerenciador de pacotes |  | UpdatesWords PackagedCommandByNone |
| disk image | imagem de disco |  | UpdatesWords NoBundleIdentifier |
| archive / unpack | arquivo compactado / extrair |  | UpdatesWords UnpackedByHand |
| record (C#) | record (o record), as struct |  | ExtensionWords SignatureOfParameters |
| previewer | visualizador |  | XamlWords StartingPreviewer |
| constructor / modifier | construtor / modificador |  | ExtensionWords ConstructorNamed |
| method group | grupo de métodos |  | ExtensionWords MethodGroup |
| interpolated string | cadeia de caracteres interpolada |  | ExtensionWords InterpolationDiffers |
| handler | manipulador |  | LspWords HandlersMissing |
| listen (on a port) | escutar |  | LspWords NothingListens |
| markup extension | extensão de marcação |  | XamlRefactoringWords MarkupExtensionNoValue |
| data context / data template | contexto de dados / modelo de dados |  | XamlDiagnosticWords CannotResolveInDataContext |
| start tag / end tag (XML) | marca de início / marca de fim |  | XmlWords StartTagNotClosed |
| form (WinForms) / component tray | formulário / bandeja de componentes |  | FormWords InTray |
| throw (an exception) | lançar |  | PostfixTemplates ThrowsExpression |
| stylesheet | folha de estilo |  | WebWords HttpStylesheetsOnly |
| container registry | registro |  | WebWords RegistryByVariable |
| evaluation (n.); implicit evaluation | avaliação; avaliação implícita |  | DebuggerWords AnEvaluation |
| hit (a breakpoint's); hit count | ocorrência; contagem de ocorrências |  | DebuggerWords HitCountUnread |
| snapshot point | ponto de instantâneo |  | DebuggerWords SnapshotLimitOutOfRange |
| bind (a breakpoint) | associar |  | DebuggerWords NoModuleYet |
| stop (n., the debugger's) | parada |  | DebuggerWords FromEarlierStop |
| throw (an exception) | gerar (Exceção gerada) |  | DebuggerWords EvaluationThrew |
| thread (gender) | o thread (masculine) |  | DebuggerWords NeedsThreads |
| managed code / heap | código gerenciado / heap gerenciado |  | DebuggerWords NoAbortOutsideManagedCode |
| debuggee | programa depurado |  | DebuggerWords CastRefusedTo |
| box / unbox | fazer boxing / fazer unboxing |  | DebuggerWords ValueNotBoxed |
| backing field | campo de suporte |  | DebuggerWords DataNoBackingField |
| relay (the device's debugger relay) | retransmissor |  | DebuggerWords RelayClosedBeforeHello |
| array | matriz |  | DebuggerWords NotAnArrayType |
| span (OpenTelemetry) | span |  | TelemetryWords SpanHierarchy |
| dump (heap) | despejo (despejo de heap) |  | ProfilerWords HeapDumpLacks |
| exit code / signal | código de saída / sinal |  | ExitCodes Code |
| socket | soquete |  | LiveTreeWords SocketTooLong |
| Get Snapshot | Obter Instantâneo |  | ProfilingWords GetSnapshot |
| Call Tree / Hot Spots / Flame Graph | Árvore de Chamadas / Pontos Críticos / Gráfico de Chama |  | ProfilingWords CallTreeTab |
| garbage collection / generation | coleta de lixo / geração |  | ProfilingWords NoCollections |
| Unhandled (exception) | Não tratada |  | DebuggingWords Unhandled |
| scope (the debugger's Variables) | escopo |  | DebuggingWords ScopeNoValue |
| debug adapter | adaptador de depuração |  | DebuggingWords AdapterMissing |
| workspace | espaço de trabalho |  | LaunchWords AppHostAlreadyRunning |
| Run/Debug Configurations | Configurações de Execução/Depuração |  | LaunchWords ConfigurationsTitle |
| Use external console | Usar console externo |  | LaunchWords UseExternalConsole |
| Exe path / Working directory | Caminho do executável / Diretório de trabalho |  | LaunchWords WorkingDirectoryLabel |
| self-contained / framework-dependent | Autocontido / Dependente de estrutura |  | LaunchWords FrameworkDependent |
| program arguments | argumentos |  | LaunchWords ArgumentsLabel |
| Compose override file | arquivo de substituição |  | LaunchWords OverrideUnwritten |
| network (Docker) / mount | rede / montagem |  | ContainerWords DetailsMounts |
| health / healthy / unhealthy | integridade / íntegro / não íntegro |  | ContainerWords UnhealthyStreak |
| plugin | plug-in |  | ContainerWords ScoutMissing |
| set aside / put back | pôr de lado / colocar de volta |  | ContainerWords SettingAside |
| MSBuild target / task | destino / tarefa |  | MSBuildWords Target |
| evaluate (MSBuild) | avaliar |  | MSBuildWords CouldNotEvaluate |
| body / header (HTTP) | corpo / cabeçalho |  | EndpointWords Body |
| trim (assemblies) | corte (fazer o corte) |  | DeviceWords BuildTrimmed |
| Accept Yours / Accept Theirs (activity names) | Aceitar Atual / Aceitar Entrada |  | VcsWords AcceptYoursActivity |
| input action / input map | ação de entrada / Mapa de Entrada |  | GodotWording AddActionAsked |
| autoload (Godot) | autoload |  | GodotWording NoAutoload |
| export preset (Godot) | predefinição de exportação |  | GodotWording ExportPresetsSection |
| Play (Godot's editor's) | Play (o Play do Godot) |  | GodotWording BuildingForPlay |
| helper (Passenger's, in a game) | auxiliar |  | GodotWording HelperFailed |
| plugin (Godot) | plug-in |  | GodotWording PluginsSection |
| layer (Godot) | camada |  | GodotWording LayersSection |
| the person (the one at the window, in a refusal) | o usuário |  | Refusals TrustIsThePersons |
| banner (over the editors or the window) | banner |  | Refusals AgentInstalls |
| Debug console | console de depuração |  | Refusals InputFromStarter |
| view (a database's) | exibição |  | Refusals NoDatabaseTable |
| worker (Azure Functions') | worker |  | Refusals FunctionsUnprofiled |
| instrumentation (Android's) | instrumentação |  | Refusals NoInstrumentation |
| seam (where a fake stands in) | ponto de substituição |  | Refusals FakeNeedsSeam |
| sealed / static (a class) | selada / estática |  | Refusals FakeNeedsSeam |
| live stop (the debugger's) | parada atual |  | Refusals LiveStop |
| emulation (x64 on Arm) | emulação |  | Refusals OnlyNativeSdkOn |
| Podman machine | máquina do Podman |  | Refusals X64OnlyUnrunnableOn |
| design-time factory (EF Core) | fábrica em tempo de design |  | Refusals NoEfFactoryConnection |
| Applications (macOS's folder) | Aplicativos |  | Refusals CommandOfTranslocatedCopy |
| another program's own screens and settings (Android Studio's Device Manager and SDK Manager, Xcode's Settings, Docker Desktop's settings) | kept as that program writes them | keep | Refusals NoTargets |
| moment (step back debugging) | momento |  | DebuggingWords MomentOf |
| past stop | parada passada |  | DebuggingWords GoingOnFromLiveStop |
| plot (a column across calls) | Plotar; plotado |  | ToolWindowWords PlotColumn |
| display (X's, which a window opens on); desktop session; X forwarding | tela; sessão da área de trabalho; encaminhamento X |  | CommandLineWords, NoDisplaySet |
| class diagram (a .cd file, shown in the Dependency Map) | diagrama de classes |  | MapWords, DiagramHeading |
| compartment (a type's box's group of fields, properties, methods or events) | compartimento |  | MapWords, KindCompartment |
| interceptor (C#, the method that runs in place of a call) | interceptador |  | ActionTitles, GoToInterceptor; Microsoft Learn's Portuguese (interceptadores) |
