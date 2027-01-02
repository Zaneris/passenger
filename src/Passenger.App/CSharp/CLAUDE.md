# C# and code help

Roslyn's server itself is src/Passenger.Lsp.

- **C#.** Each language's answers are a `LanguageAssist` in `LanguageAssists`' one order (Go to Declaration finds, and
  hands back what goes there); an ask holding an offset over a wait goes through `AssistContext.AsAskedAsync`, or maps
  it (`ChangeTracker`), what its answer says of the place read from an `AskedPlace`. A check of Passenger's own on an open file derives from `OpenFileChecks`; a reformat ends
  through `CodeActions.Reformatted`, and Code Cleanup lays out only by it (`ReformatAsync`, `Takes`); a type's short name `TypeNames.Short`, a declaration's `DeclaredNames.Of`; a C#
  name's characters are Roslyn's (`SyntaxFacts`, Core's `CSharpNames`); a settings file's keys `ConfigurationKeys`
  (ConfigurationRulesTests; those an app's code adds `ProjectSession.SettingsLoaded` and the extension's
  `ConfigurationSource`, which also tells code that gives configuration unseen, where nothing is said to be missing;
  a .env file `DotEnvFiles`; OpenTelemetry's `OtlpEnvironment.Configured` over `ConfigurationFiles.ReadInRun`); a server's
  documentation reaches a card through `InfoCard.AddDocumentation`, a symbol's whole one is `WholeDocumentations`; a
  Rename box opens only through `CodeActions.AskRename`, and what a rename carries beyond the code (XAML,
  scenes, assets, a generator's names) is added in `CodeActions.CarriedAsync` alone, which every way of renaming asks; a list or card a person asks for at a place is
  a `LatestAsk`
  (a later ask of its kind lets the waiting one go; it opens only while its place stands), Show Fixes opening at once
  in a project `CSharpService.HasCompiled` hasn't seen compile, its server's parts joining; a completion list worked
  out over a wait ends in `LanguageAssist.OvertakenAsync`, and answers a Tab held for it (`CodeCompletion.HoldTab`); a refactoring's check of what it is asked
  `RefactoringChecks`; every Go to list ranks through `GoToRank`, completion through `CompletionRanking`
  (CompletionRankingTests), what an item of Passenger's own is said by `CompletionItem.Said` (`Detail` is a server's
  alone); what Show Fixes, the bulb and `code_fixes` offer `CodeActions.OffersAsync` (a fix by the problem it
  answers, never the server's `quickfix` kind), an action's edit `CodeActions.ApplyEditAsync`, a server's command
  `ServerCommands`, its edits `WorkspaceEdits`; a fix Passenger adds to a compiler's or an analyzer's problem is a Roslyn
  `CodeFixProvider` in the extension (`JsonFixes`, `AotFixes`), so Fix All and Undo are the server's, its title one of
  `Wordings`, said in the window's language by `ServerTitles.Shown`; one that only has a warning said no more stands last
  (`CodeActionKinds.Silences`); a file's usings tidied only by the extension's `TidyUsings`, never the
  server's code-action lists; what Problems lists of a C# diagnostic `DiagnosticMarks.Kind` alone, and how a person reads its words, types short, `CSharpService.Names` alone (`KnownNamespaces`; `Message` stays the compiler's own, for a copy and an agent). A generated
  document is never opened in the server (`GeneratedCode`, `RoslynSession.Unopened`; Go to Declaration from a copy
  `CSharpAssist.DeclaredAsync` over `GeneratedCode.AskableAsync`); a place in a generator's code goes back to its
  source only through `MadeCode`, whether a place is generated `GeneratedCode.SetApartAsync`, never a file-name rule;
  a library's code `CSharpService.LibraryDeclaredAsync`, else `LibrarySources.Decompile`, a framework's from
  `RuntimeAssemblies`, never the reference pack, and asked no diagnostics (`LspDocument.IsLibraryCode`); a reported
  file and line opens through `MainWindow.GoToReportedAsync`. Usages are counted as `Usage.Counted`, the person's own
  code's apart from generated code's (`SignpostCount.Generated`, an agent's `inGenerated`), a count of none said by
  `SignpostDeclarations.Usages` alone (`OutsideCalls`); signposts count a
  file written on disk again only once the server took it in (`Signposts.Written`), following it through
  `CSharpService.FollowWrittenAsync` (asking again at the server's word, never polling, never settling
  `WatchedFiles.Changing`, which only commands' `TakeInWrittenAsync` settles), and say why where a project that may
  use a file's code failed to load (`ProjectSession.WhyUsesUncounted`), never a partial count, and every list of its
  usages or callers, every one of which there is to find `LanguageAssists.UsesAsync` gives (Find Usages', Safe Delete's), says what it went without (`UsesWithout`; a change that goes by them `ChangedWithout`), of its subtypes or implementations `DeclaredWithout`, a
  choice list under its rows (`ChoicePopup.Note`). A multi-targeted project's framework is one choice
  (`TargetFrameworkChoices`), read, run and debugged alike: what runs is `ProjectModel.RunFramework`, what a tool of
  .NET's alone takes `DotnetFor`, never `TargetFrameworks[0]`; solution-wide analysis pulls through the
  extension (`ChosenFrameworksHandler`, `AsBuilt`, a project's last two analyses kept by a checksum of its state, its
  generators' code and its references', so a round re-analyses only what changed), never Roslyn's FullSolutionAnalysis
  or `workspace/diagnostic`, at once only for files on screen (`EditorArea.OnScreen`), a later round said through
  `CSharpService.IsChecking` (Refresh `AnalyseAnew`). A list asked before its project has compiled opens on the
  extension's `UnboundRefactorings` and the kept type index's usings (`ImportIndex`, `ImportableNames`), the providers
  found binding kept in `BindingRefactorings`; the projects of files on screen compile first (`AskedFirst.Shown`).
  Search Everywhere's text is `TextGroup`'s, a popup's group heading `SearchPopup.IsHeading`, completion's kind
  filters `Completion.KindOf`; signposts count what lies beside the server through `Signposts.CountBesideAsync`;
  where a Blazor component runs only through the extension's `BlazorModes`, from the C# Razor's generator makes and the
  projects `ProjectModel.InBrowser` names, unknown (so nothing said) at any way of showing it that can't be read;
  what uses a component moved follows it only through `CSharpAssist.ComponentsMovingAsync`, asked before the move, and
  `ComponentsFollowAsync`, in its command, a copy's too, what its old folder's _Imports.razor gave it with it, or a
  page's _ViewImports.cshtml, tag helpers too (`ComponentMoves.CarriedAsync`, `HelpersAsync`), and its
  protection lost or gained warned of (`MainWindow.WarnOfMoved`);
  the strings that name a moved script follow it after that, through `ScriptsFollowAsync` (`JsModuleMoves`);
  a Razor file's outline is `RazorOutline`, its markup read by Razor's own parser through the extension
  (`CSharpService.RazorPartsAsync`), never by a reader of Passenger's, and the C# of its `@code`, for signposts too, `RazorCode`;
  a Razor tag's place in its file is `RazorTags`', used only where the file's tags and those of the C# made of it match
  one for one.
