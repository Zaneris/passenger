# Language servers

Passenger.Roslyn.Extension is here too.

- `Passenger.Lsp`: the LSP client (StreamJsonRpc, whose types never leave the project); `LspDocument` (never a change
  between a "\r\n"'s halves; sends in turn, `LanguageServer.NotifyApart`); a request a server cancels by itself is
  asked again only in `LanguageServer.RequestAsync`; F#'s server takes messages sent together in any order, so its
  texts go whole, a save or close through `LanguageServer.NotifyAlone`, and a check ends at its own word
  (`PushPace.SaysWhenDone`); a server's file URI `DocumentUris.WrittenPath`; Roslyn's server's language
  `ServerLocales`, its load and restore lines read only through `LoaderWords` (in its own words, never its English
  alone; a reload settled by `LoadsEnded` too, a restore by `RestoreEnded`); a server title matched through
  `ServerTitles`, never by its English, its words to an agent `LspDocument.EnglishAsync`; a project-wide pull waits
  its project's turn (`RoslynSession.ProjectWideTurnAsync`); Roslyn's server (`RoslynServer.targets`); the web servers
  under `web/` (to move a pin: edit `WebServers/package.json`, `npm install --package-lock-only --ignore-scripts`, the
  notices' "Inside web/"). Visual Basic is carried beside the server at `RoslynVisualBasicVersion`
  (`tools/Passenger.RoslynPatch`'s `Carried`) and answered by the protocol alone (`LspDocument.IsVisualBasic`): what
  is C#'s own asks `IsCSharp`, never "not Razor". The server's languages are those `ServerLocales.NeverSpoken` leaves.
- `Passenger.Roslyn.Extension`: Passenger's handlers inside Roslyn's server (`src/Publicize.targets`); a handler reads
  the solution, never changes it; a root and its semantic model `SyntaxReads.BoundAsync`, a document by path
  `SyntaxReads.DocumentIdsOf`.
- **Roslyn's server is carried patched** (`tools/Passenger.RoslynPatch`): until a carried build holds
  dotnet/roslyn#86130 it starts Visual Studio Telemetry's session even with telemetry off (#234); drop that part of the
  patch then. The other part stays: the server builds a loose C# file by itself only where Passenger named it (`LooseFiles`, its own
  folder trusted), as it would run that folder's MSBuild files.
  Until one holds dotnet/roslyn#86640, a rename and back has its Razor call every component with a scoped stylesheet
  wrong (RZ10007): `ScopeAttributes` drops those as a report is read; drop it then.
  After moving its version, delete `artifacts/bin/*/debug/roslyn*`, or a mixed server won't start. It writes MEF
  caches beside its DLLs, so in a bundle or read-only folder it runs from a copy (`RoslynServerFolder`): nothing
  Passenger runs may write inside the app (#450); a helper's temporary folder is given by `HelperTemporary.Give`,
  never TMPDIR (#2832).
- **Roslyn's server answers Passenger's extension in its host workspace alone**: a Miscellaneous File's or library
  code's document messages are refused (`LanguageServerFailed.InNoProject`), then refused locally until projects load
  again (`LspDocument.ExtensionAsync`, `LanguageServer.ProjectLoads`). A server's own temporary folder goes as it ends
  (`LanguageServer.LetGoOfTemporary`). Every per-process kind (sockets, the language servers', the SDK's, dotnet's) is
  made through `UserTemporary.OfThisProcess` only when used and swept at the next start (`UserTemporary.LetGoOfLeft`);
  a path is asked whether it lies in one by name alone (`RoslynServerFolder.TemporariesNamed`, `UserTemporary.Found`).
- **Roslyn's server loading.** A C# file opened before its project loads is a Miscellaneous File, so files open only
  once their project loaded (`CSharpService.Arrivals`), a project is loaded again only through `CSharpService.Reload`,
  and an agent's code tool waits for the load, a first restore and the generators' rerun, refusing with what it waited
  for (`Refusals.StillLoading`), never answering as of the load before; references come from
  `CSharpService.ProjectsNow`, never the start-time `workspace`. It takes nothing of a load that met an error
  (`ProjectLoadProblem.FailedLoad`) and restores only what it loaded, after its load batch, in the folder's
  configuration given through its environment (`BuildChoice.Restored`), never a `-c`. It reruns generators 1.5 s after
  a load changes its analyzers, answering from the old code until then: ask the extension
  (`RoslynSession.GeneratorsRunAsync`, `CSharpService.GeneratorsReadAsync`), never a diagnostics refresh.
- **Roslyn's server answering.** It answers Passenger's check on its work threads, so an unanswered check is judged by
  its work (`LanguageServer.Working`): a busy server is waited for, never replaced. StreamJsonRpc drops a faulted
  answer (`LanguageServer.IsDroppedAnswer`); a request nobody waits on goes in a `LanguageServer.NobodyWaits` flow. It
  runs a project's whole analysis again for each NonLocal pull under way at once (#2975), and a type's every file for
  a code action there (`CodeActions.ShowFixes`). Each analysis's copy of a compilation stays alive through the library
  symbols every copy shares, with all its semantic models in Roslyn's process-wide `CachingSemanticModelProvider`
  (dotnet/roslyn#77220): `AsBuilt` lets go of its copy's models as each project's analysis ends, and `IdleCollection`
  empties the cache and collects once the server falls quiet (`ServerNotes.Collected`), as an idle process never
  collects. `LanguageServer.Changes` moves only for what changes its answers (`AnswersMoved`); it refreshes colours,
  never diagnostics, as an open file changes (`CSharpService.OthersMayHaveMoved`); `lsp.log` is written up to 250 ms
  late. It keeps what it first read of a reference (`ReferencesOnDisk`, `CSharpService.Built`), passes over an option
  answered empty (send the default's value, `CSharpService.OwnScope`), cuts a completion list at 1,000 items
  (`WholeCompletionLists`), gives half of a partial member's references and calls (`RoslynSession.ReferencesAsync`,
  `PartialHalf`), finds a type's subtypes in one of the projects compiling its file (the extension's `LinkedSubtypes`
  asks them all), and writes a Razor component as `X_razor.g.cs` and `X_razor.decl.g.cs`.
- **Roslyn's server watching.** It takes file watching all or nothing (`WatchedFiles`, `ServerWatches`): a deleted
  file reaches it only once its projects loaded again without it (`ProjectMethods.Deleted`, dotnet/roslyn#86236). It
  loads every analyzer again, never unloading, whenever one changes at a path it loaded: a solution's own analyzer
  reaches it only as a copy by content (`AnalyzerCopies`, #2820).
- **Roslyn's incremental parser takes no async member from the tree before** (dotnet/roslyn#86760): what is kept per
  member also takes one of the same kind and length (`CognitiveComplexity`, `FoldRegions`).
