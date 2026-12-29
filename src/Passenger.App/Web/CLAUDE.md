# Web languages and browsers

- **Web languages.** `WebLanguages`: one Node.js server per kind but GDScript's, each one `WebServer` entry in
  `WebServers.All` beside its `Language` and `WebServerKind`, never a per-kind switch (a family grows by one entry,
  RegistrationRulesTests: an agent `AgentSurface.All`, a device platform `DevicePlatforms.All`, a carried theme
  `tools/themes.py`'s `BUILT_IN`); a schema's file only through `JsonSchemas.ContentAsync`; `JsonSchemas` and
  `PageStylesheets` reach the web only for what is trusted, while Settings allows; servers start from `WebLanguages.Modules`, never
  `web/node_modules`; one tsserver (`WebLanguages.OwnTypeScript`), never `useSyntaxServer`; `typescript` stays on 6.x
  (7 carries no `tsserver`; a project on 7 runs its own `tsc --lsp`, `ProjectTypeScript.Native`); Razor's HTML copies
  `RazorHtmlCopies`; .NET's configuration JSON is JSON with comments (`WebDocument.Configuration`). F#'s server is
  FsAutoComplete, an entry in `WebServers.All` as the rest (`FSharpServer.targets`, `Elsewhere`), started only in a
  trusted folder; Fantomas is the folder's own, never installed. FsAutoComplete ends at
  its start where DOTNET_ROOT is set but empty (`FSharpServer`).
- **Browsers and the cloud.** Chrome runs a new-document script only once `Page.enable` came, writes no
  DevToolsActivePort for a fixed port, wakes the machine's updater unless `--disable-updater-scheduler`
  (`BrowserRun.Quiet`) and waits on a keychain where HOME has none (`--use-mock-keychain`); .NET's browser proxy drops
  a breakpoint's condition (`BreakpointRequest.Clone`).
