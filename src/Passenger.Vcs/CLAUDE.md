# Git, the workspace and packages

Passenger.Workspace and Passenger.Packages are here too.

- `Passenger.Vcs`, `Passenger.Workspace`, `Passenger.Packages`: UI-free. Text edited in place: `JsonText`,
  `TomlTables`, `YamlScalars`, `CSharpLiterals`. Every git call but a clone goes through `Git.RunAsync<T>`, paths on
  git's input, never its command line; git in a folder that is gone answers `Git.Gone`, never "git is not installed";
  git's questions `GitAskPass`, GPG's `GpgLoopback`; the repository a path lies in `ProjectSession.RepositoryAtAsync`,
  what Git ignores of many files `ProjectSession.Ignored`; how many
  lines a change adds and removes `LinesChanged`, a list's asked of `VcsController.Lines` between two `FileVersions`, never
  `git diff --numstat`, which counts a last line's break and nothing of UTF-16 where the diff beside it doesn't; a revision's bytes `Git.BytesAtAsync`, never `git show`
  decoded as UTF-8; whether git stores line breaks alike `Git.BreaksStoredAlikeAsync`, never a rule of autocrlf; a
  write of the working tree tells its files first (`Git.Writing`); whether Git's state moved is `Git.StateHeld` over
  `GitState`, by what its files hold, never a time or a length; a commit's own index `Git.PrivateIndexAsync`, never a
  plain `read-tree`; Git's index moves no Commit window file nor box, and a box never stages: a staged file is tagged
  (`ChangedFileRow.ShowStaged`) and goes in as staged (`VcsController.GoesInAsStaged`, through
  `Git.CommitApartAsync`'s private index), for `git_commit` too; moves reach the index of the repository each side lies in through `RepositoryMoves`,
  never one git per file; an agent's commit lines `PartialCommit`; lines
  staged or unstaged beside others staged only through `StagedLines`, never by their place in the last commit alone; branches ordered and found `BranchLists`; changed files listed
  `ChangedFileTree`, under stashes too; what the Commit window holds back `HeldBack` (a
  change by its hash, never its text; through a stash until `KeptUnchanged`; one check, `NowAsync`, for the window,
  `git_commit` and `git_status`; a window keeping no state reads the person's unwritten, `ReadFrom`); changes in the
  way of a checkout, merge, rebase, cherry-pick, revert or update are asked of by one question,
  `MainWindow.PutBackAfterAsync`; a rollback goes through `MainWindow.RollBackAsync`, which Undo takes back, as it does a stash dropped
  (`MainWindow.DropStashAsync`) and a local branch deleted (`MainWindow.DeleteBranchAsync`); what is
  checked out is named by `VcsController.BranchNamed`; a project holding a package of a family
  `ProjectModel.InFamily`. A project that opens as the workspace is `WorkspaceModel.IsProject`
  (C#'s, Visual Basic's, F#'s); what reads C# alone asks `IsCSharpProject`. What git may not have is asked only through `GitAnswers.cs` (`Sure`, `EntryAtAsync`), never
  read from an exit code or git's "missing" (GitAnswersRulesTests), and an action that asks git first is observed by
  `MainWindow.ObserveGit`, never `IdeErrors.Observe`.
- The code a project has made of a file (its item's `<Generator>`, as `Settings.settings` and `Resources.resx`) is made only by an
  entry of `CustomTool.All`, held to files Visual Studio wrote (CustomToolTests), and run only by `MainWindow.CustomTools.cs`, as the
  window writes the file and by Run Custom Tool: it follows its file, so no step of Undo, and what another program wrote makes none.
  A T4 template runs in `Passenger.TextTemplates` alone, never in the IDE, and only in a trusted folder (`CustomTool.RunsCode`); the
  files Entity Framework's make beside their own come back to the window to write (`EntityFiles`), its include files carried unchanged.
