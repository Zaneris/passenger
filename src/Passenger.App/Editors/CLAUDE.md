# Files, tabs and editors in the App

The editor itself is src/Passenger.Editor.

- **Editors.** `EditorArea`: a file in two windows is one `OpenDocument`; one whose folder was removed under it is in
  `EditorArea.LeftBehind`, written only by its own Save, and holds back no build, run or commit; a file opens through
  `MainWindow.OpenFile(path, opened)`, one on a share, a mapped drive or a mount (`ShareFiles.Is`) looked for and read by `ShareFiles.Find` off the
  window's thread and saved by `FileText.SaveOnShare`, its path never asked of the disk on that thread; what another program wrote in the open
  files is taken before a server is asked of the code for an agent or a change of several files (`EditorArea.TakeDiskTextsAsync`), never left to
  the folder's watcher; a jump is `CodeEditor.GoTo`; every editor through `ForEachEditor`; the one
  close `CloseTab`; tabs of one name told apart only through `EditorArea.ToldApart`, a list of the tabs `ListedTab.Of`, files of one name `NamesApart`
  (`FilePlace.Name`);
  the file shown `EditorArea.ActiveFile`, the one a shown tab is of `OpenDocument.FilePath`, never `Active?.Path`,
  Recent Files following every file brought to the front (`Editors.ActiveChanged`), never `OpenFile` alone, a tab of
  no file `OpenDocument.OfNoFile` (a diff only through `MainWindow.ShowDiff`, one whose versions are read first
  through `ReadDiffAsync`, never after an await of its own, a `DiffNotice` in its place meanwhile, its sides' places
  only through `DiffPanes.ForFile`'s `places`, every place with lines written by `LinePlaces`; a tool window only
  through `DockHost.EditorTabs`; neither in `Documents`); editor settings taken through
  `MainWindow.TakeEditorSettings` (`EditorSettingsTaken`); a pause after a key only in `TypingPauses`; a colour's
  swatch is an inline hint of its own (`InlayHintKind.Swatch`, `DocumentDecorations.Swatches`, from `ColourSwatches`),
  opened through `CodeEditor.SwatchClicked` or Choose Color… (`EditorFix.Opens`, never offered to agents), a web
  colour written in its server's form (`textDocument/colorPresentation`); code shown to read a `ColouredCode`; a
  file's own pane by `EditorArea.LayoutOf`/`SetLayout` over `PaneKind`, one file opened to be read by `OpenToRead`,
  resting through `RestingViews`. An SVG preview
  is a `ZoomedPicture`, never a bitmap; an HTML preview is never made in a window nobody sees, its page never leaves
  itself (`HtmlPreview.Leaving`), its white the web view's own (`DrawGround`), never CSS, every web view's keys followed by `PageKeys`; a Markdown
  preview leads the editor only after the person's own input in it, a block's words past `LongMarkdownText.Longest` drawn as
  `MarkdownLines` parts from `MarkdownWords`, its selection and accessible text whole across them, and a changed
  block's control takes its new version through `Markdown.Retake`. A Mermaid block is a
  `MarkdownDiagram`, its text a repository's: drawn only by `MermaidDrawings` off the window's thread, what its layout
  measures bounded by `MermaidMeasurer`, its colours the theme's through `MermaidTheme`, its words held to AA on what is
  under them by `MermaidContrast`.
