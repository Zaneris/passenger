# The terminal

- `Passenger.Terminal` (Porta.Pty): Find through `FindBar.Attach(TerminalView)`, matches drawn only through
  `FindMarks` (EditorRulesTests); command marks `ShellMarks`, this machine's prompt told only by its own mark
  (`ShellMarks.IsOwn`), never a host name; a prompt's folder and a command's
  line in them (`ShellMarks.FolderIn`, `LineIn`), which name a shell's tab (`TerminalTab.Own`, `TerminalPrograms.CommandOf`); lines as a program wrote them `TerminalScreen.TextOf`; a program's own link
  judged by `MainWindow.ProgramLink`; a cell's x `TerminalView.Area`/`PlaceOf`/`ColumnAt` over `TerminalLine.Order`,
  never a column times the cell's width; Arabic joined by `Kashidas`, never a stretched glyph; a key's bytes
  `TerminalKeys`.
- **The terminal** reuses a line once it leaves the screen: nothing keeps a `TerminalLine` past its line number, and
  cells are written only through `TerminalLine.Writing()`. A pseudo-terminal's close on macOS waits 0.6 s for its
  output to be read, then drops it (`IPseudoTerminal.LetRun`, `TerminalSession.HungUp`).
