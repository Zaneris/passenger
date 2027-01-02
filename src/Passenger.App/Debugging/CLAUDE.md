# Debugging in the App

The engine is src/Passenger.Debugger.

- **Debugging.** Every breakpoint goes through one pipeline (`BreakpointHits`): what waits for a stop asks
  `CodeBreakpoint.Stops`, never `Suspend`; one Passenger sets for a while is its session's (`LineBreakpoint.Session`),
  so it is kept nowhere and goes with it; a toggle `DebugController.ToggleAt`, the breakpoint at the caret `BreakpointAt`, its mark, why and words `BreakpointStates.LookOf`; a Debug window tab is shown only through
  `MainWindow.ShowDebugTab`; only a `LiveFrame` is asked of the program, a past stop's frame is read by
  `TakenSnapshot.Read`, and what an await brings back is dropped once `DebugController.Showing` changed; what moves a
  thread moves `ThreadChosen`; a tab is found by its name, one attached to told apart by `TellApart`; a hover evaluates
  only inside the stopped frame's method (`MethodBounds`), nothing that needs code to run. A row's expression is the
  debugger's `evaluateName`; a type is written through `TypeNames.Short`, a frame `FrameNames` (`FrameRow.IsOwn`,
  `NameOf`), both in a Visual Basic file by `VisualBasicNames`, a place `DebugModel.PlaceShown`, its line held to a file changed with no edit followed by `BuiltTexts` (a stop waits for its top frame's file alone, and never for a search of Local History or Git), a thread `ThreadNames`,
  a value's text `ManagedDebugger_ValueTexts`, a value with its name `InlineValues`, a [DebuggerDisplay] `DisplayFormat`
  (DebuggerRulesTests); own code is `ModuleInfo.IsOwn`; an exception is read from what it stores, a getter or `ToString`
  only where that can't be; a step through a recording goes by `MomentSteps`, where Step Back goes said by its tip, over
  the values only where `QuietFrame.Surprises`, its time by `RecorderClock` and `ProgramHolds`; when a
  value last changed is `LastChange`'s alone, which never guesses (two sightings that can't be compared are no change); a
  library's types are
  shown as `DapTypePresentation` says, never by engine code naming a library, a debugger view made through the
  constructor taking the value (`ManagedDebugger.ConstructorTaking`), never the first `.ctor` by name, as the runtime
  runs a constructor on any object given it; which of its runs a Blazor component stopped in only from its renderer's
  type (`BlazorPass`); a program's Debug and Trace lines reach its Debug tab only as `DapOutputCategories.ProgramLog`
  (`ConsoleSink.ProgramLogged`, a log entry its console has too left out by `LoggedCopies`); a decompiled document
  `DecompiledDocuments`, a library's file a breakpoint is set in `LibraryCode.SourceOf`; a symbol server only through
  `SymbolKey`; an HTTPS dev certificate is only read; what launch and attach share `SessionArguments`; the front a stop
  took goes back only as the person's own Resume Program runs the program on (`MainWindow.GiveFrontBack`,
  `FrontWindow`).
- **Hot Reload**: the server's `EditAndContinueService` from the extension; update handlers through Passenger's hook
  (`UpdateHandlerHook`, by the system's socket calls, never .NET's Socket, #1495), never the runtime's agent, which
  refuses under a debugger. It applies only to a program built as the language server reads the code
  (`HotReload.Builds`); CoreCLR lets no debugger go once Edit and Continue changed a program
  (`DebugController.LetsNoDebuggerGo`); `StaleCallers` blocks an update leaving loaded code calling a deleted body; a
  XAML edit reaches a running app through its inspector after C#'s (`XamlHotReload`). dotnet watch replaces its app's
  `DOTNET_STARTUP_HOOKS`, so an Avalonia or WPF app is attached quietly; it takes `-p` as `--project`
  (`BuildChoice.ArgumentsFor(watched)`) and Ctrl+R only from a console's keys; a save's temporary file ends in `.user`
  (`FileText.SaveSuffix`), or it hears it as added. A Blazor app's browser half (`ProjectModel.InBrowser`) takes
  the server's update only through `BrowserHalf` over the SDK's browser refresh, once both halves run on, and is called
  applied only at the page's own word, told as it comes (from the .NET 11 SDK through the app, so once the server goes on); one missed leaves its files `HotReload.KeptInBrowser` until a restart.
