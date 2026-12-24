# Languages

- `Passenger.Languages`: C# by Roslyn's parser in-process, each open file's one syntax (`OpenDocument.Syntax`), every
  parse through `CSharpParsing.Parse`/`Changed`, never `ParseText` (Roslyn's parser recurses unchecked); the rest by
  TextMate grammars (`TextMateHighlighter`, `ScopeColours`). A new language: one `Language` entry, its grammar and a
  notices entry; compare entries, never names. Server folds only through `ServerFolds.AskAsync`; a recursive reader of
  a person's text goes through `DeepestNesting` and checks `StackLeft`; a finder never tells its answer inside a
  document's `Changed`. Brace folds are `FoldScan`, an outline Passenger reads itself `FileOutline.OfParts`; the app's
  C# runs on the server's Roslyn (`ReferenceRoslynServer`, `RoslynServerFolder.LendCompiler`; a test's analyzer
  `TestProjects.AnalyzersCompiler`).
