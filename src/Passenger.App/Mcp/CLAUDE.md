# Agents and MCP

- **An agent's paths are the open folder's** and, trusted, its solution's projects beside it
  (`ProjectSession.Reached`): every tool's path goes through `PassengerTools.Resolve` (`AgentReach`,
  `Refusals.OutOfReach`), its project through `PassengerTools.NamedProject`; only `ide_open` and the debugger's places
  take any path, never a share's; a setting naming a program or a server, and whether Passenger checks for updates, is
  the person's (`AppSettings.PersonsAlone`).
- **An agent never takes the person's keys or brings a window forward** (`ActionRegistry.RunForAgent`,
  `DockHost.ShowBehind`); `AgentAsks` cancels an attached agent's focus moves and refuses its popups and modal dialogs
  (`Refusals.AsksThePerson`); a file it opens comes in a tab behind.
- **MCP.** `PassengerTools` (every tool on the UI thread), `McpHost`, `McpProxy` (`--mcp-attach`'s relay keeps the
  folder the agent works in, `McpProxy.working`, moved only by its own open, joins a window holding it, else the
  nearest inside it, and sends an open of what another window is on to that window, `McpProxy.Taking`, never a folder
  open twice; a window counted only within the agent's own Git work tree, `WorkspaceTrust.WorkTreeOf`, as
  `MainWindow.IsOn`; its open through `AppSocket` bringing nothing forward, `OpenProject`'s `forward`, a window
  letting no agent in answering `held`; the connection judged ended only through `McpProxy.GoneAsync`),
  `AgentConnection`; a call naming a place (`McpTools.Places`, a new path parameter added there) in another worktree
  of the open repository is sent by `WorktreeRouter` alone, to the person's window there, else to a Passenger of its
  own (`WorktreePassengers`, claimed in `WorktreeClaims`, where only its owner lets one go); what an answer left out
  or isn't of is `AgentCall.LeftOut`, a tool about no folder's code in `McpTools.OfNoFolder`; a tool that changes
  files answers once its saves landed (`SaveLandedAsync`). An agent's setup is its `AgentSurface` entry's
  `AgentSetupShown`, which Settings › Agents lists in order, written from the agent's own documentation, the site's
  agents page held to the entries and its name in the site's `reading.json`; where each agent keeps its servers is
  `AgentSurface.All` alone, read through `AgentStates`, changed only through `AgentPlans` and `AgentConnector`, which
  asks first and is the person's alone (#2858). `engine_edit` acts in the person's Godot or Unity editor
  (`MainWindow.EditsGodot`, one `EngineEditorAnswer`), each change one Undo there; `McpHost.Lean` drops false defaults
  from the tool list.
- **A tool's name is `area_what`**, and one that does several kinds of work says which by one parameter, read by
  `PassengerTools.Chosen`, which refuses what that kind doesn't take; its words by the kind are `ToolsInWords.Work`, and a person's yes is for that kind alone (`ToolsInWords.AllowedAs`). A
  tool that only reads is never one with a tool that changes, nor one that asks with one that doesn't.
- **A tool given another name** is in `McpTools.Former`, its old name answered with the new one and what moved
  (`McpHost.AnswerFormer`), never run, and where it asked the person in `McpTools.FormerlyAsked`, by a step of
  `AgentToolsAllowedState.Upgrades`. A person's rules in
  the agents themselves go by the names too: they are found and written anew by `AgentRules` alone, over the files each
  `AgentSurface.Rules` names from its maker's documentation, never unasked (`MainWindow.AgentRules.cs`). What code reaches (`code_usages`' callers, tests and changes) is climbed by the
  extension's `DependencyMap.ReachAsync` alone, over what the dependency map keeps.
- **What an app shows** (Passenger's own windows too) reaches an agent only through `AppSecrets`: a tree by `Told`, a
  value by `Value`, a picture painted over by `Cover`, never as the inspector gave it. A control that draws its own text
  is an `IDrawsText`; code of a file the agent reads is left as it is.
- **A file's picture for an agent** (`ui_show`) is drawn by `MainWindow.DrawApartAsync` alone, a kind of file an entry of
  its `ShownKinds`: never through a pane, a tab or the window's own preview, so nothing of the person's moves. One a
  program draws is an `IShownView` kept by `ShownViews`; a control of Passenger's own is drawn in an `UnseenRoot`, a
  web page in an `UnseenBrowser`, its requests answered by `ServedPage`, never on the person's profile. A tool window
  is told and drawn by `ShownControls` where it stands, or in an `UnseenRoot` for the look alone (`DrawToolWindowAsync`),
  where it counts as seen (`ToolWindow.IsSeen`), never as shown; a dialog only in an agent's own Passenger. ui_design's
  changes are made one on another over `DraftTexts` (`ShownForm.ChangeAsync`) and written at once, never one by one. How
  an element is drawn its previewer tells as an `ElementLook` (each framework's own `Looks`); what is wrong with it is
  `ShownFacts`' alone, facts and never taste.
- **MCP's tool list** is paid for by every agent session (held under 60.5 KB by McpDebuggingTests): say each thing
  once (`McpHost.Instructions`, whole within 4,096 characters in either mode, where Claude Code cuts it,
  `McpRig.Told`), add no tool another covers (`McpTools.Covered`, `AttachedOnly`); a refusal reaches the agent in
  Passenger's words alone (`PassengerTools.RefusalWords`); a long answer goes through `AgentAnswers`, saying what it
  left out; a `Destructive` tool asks the person (`ConnectedTool.Asks`), a question closing unanswered after 2
  minutes; an allowance lasts until the window closes or leaves its folder, or always in the folder
  (`AgentToolsAllowedState`, taken back in Settings › Agents), given only by the person; a tool or argument a person
  reads (an agent's question, the status bar, Settings) is named only through `ToolsInWords` (`AgentToolWords`,
  `AgentArgumentWords`), agents keeping the tools' titles and parameter names; `code_save_all` stays a tool of its own
  (#278).
- A window the IDE opens of its own accord shows with `ShowActivated` false; an agent's question has no default
  button.