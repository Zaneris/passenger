# The editor and its text

Passenger.Text is here too.

- `Passenger.Text`: editing commands are pure functions to an `EditPlan`; an XML value `XmlEntities`, never
  `SecurityElement.Escape`; a place held by an anchor (`AnchorAt`), never your own `TextEditing.Map*`; a line's ends
  and indent `TextNavigation`; what two texts share `TextSnapshot.AlikeWith`; what a text search starts from
  `FindBar.Seeding`, looked for as written, Regex shown off (`FindBar.TakeSeed`); the level a paste lands on `PastedBlock`; Find in Files' reads `FileSearch` (`FileSummaries`,
  `MatchFilter.MayHold`).
- `Passenger.Editor`: a range drawn on a row `CodeEditor.Across`; a tab's width `Advances.TabFrom`, never a fixed
  width; Ctrl+wheel or a pinch over a view that zooms `WheelZoom` (the code's size, or Markdown's through
  `MarkdownSizes` over Shell.axaml's steps); a wheel turn over a view scrolled by rows `WheelSteps.Rows` (its lines
  read by the App's `SystemWheel`, Settings' own number put in the system's place by `SystemWheel.Choose`), never a
  step of the view's own (UiRulesTests); a chip `CodeEditor.DrawChip`; a shortcut's words `Keystroke.Display`; a font
  family named through `FallbackFonts`; the input method `ViewInputMethod`; the editor names no debugger, test or VCS
  concept (`IGutterColumn`, EditorRulesTests); a file's editors draw its one `DocumentDecorations`; a file's blocks
  only through `CodeBlocks` (`Language.Blocks`, `FoldList.Reaching`, `IBraceMatcher.DepthAt`), never counted from
  lines; a word's characters `WordCharacters`, never `char.IsLetterOrDigit` or `\w`; a character's columns
  `WideCharacters.Cells`; a pattern made from a repository's or a person's text runs `RegexOptions.NonBacktracking`, a
  regex's time limit is `TextSearch`'s. Vim mode (`Vim` over `IVimView`, taken by `CodeEditor.PressVim` before any
  keymap; what only the window can do a `VimRequest`, `MainWindow.Vim.cs`), is written from Vim's observed behaviour
  and help alone, never its source, and held to tools/vim.sh's pinned Vim by `VimTests`. A Vim option that is a
  setting is the setting itself (`number`/`relativenumber` are `VimOptions.Numbers` over `LineNumbering`, kept in step
  by `MainWindow.FollowEditorSettings`), never a copy of Vim's own. Where Vim and Neovim differ in a default, Vim mode
  takes Neovim's (the owner's call): Ctrl-A and Ctrl-X read numbers only through `VimNumbers` ('nrformats' bin,hex,
  which VimTests' Vim is set to). What moves the view round the caret in Vim mode (z's keys, 'scrolloff') is
  `CodeEditor.VimScroll.cs`, its rows counted from below the sticky lines, held to the pinned Vim by VimViewTests.
- **A key costs what it changed, not the file's size**: keep it so. Wraps, rows, folds, hints and built lines move
  only where an edit reaches, carried through it (`FoldLines.Through`, `RowMap.Through`, `RangeSums`), never read
  again for a key; a highlighter keeps colours an edit didn't reach (`KeptColours`); a row is a retained visual
  (`CodeEditor.Rows.cs`) drawn again only where its key changed. A view drawn beside the text from it (the code map)
  reads a line only as far as it shows it, its reads counted in `CodeEditor.CharactersMeasured` (LongTextTests).
- **The sticky lines stand over rows of the text** (`CodeEditor.Sticky.cs`, on by default): a place is brought into
  sight only through `GoTo`, `Select`, `Reveal` or `ScrollDownKeeping`, a page turned through `PageRows`, and what is in
  sight begins at `StickyHeight`, never at `scroll.Y`; StickyLinesTests holds every way there. The member's heading is
  always kept: what one is the language tells (`IMemberTeller`, a grammar's by its `Members`), else its folds
  (`FoldKind.Body`).