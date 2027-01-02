# Looks and controls

Read before making or changing anything a person sees: the shared pieces, by name, and what Avalonia does unasked.

- **Colours are tokens** (`Passenger.*` in `Theme/Tokens.axaml`, laid under every theme through `ThemeResources`),
  given in every theme (the others in Zaneris/passenger-themes, the tests' copy in `tests/Passenger.Tests/Themes`;
  `just themes`; one a theme may leave out in `ThemeFiles.Optional`, one that then takes another's in
  `ThemeFiles.Follows`). A theme file is read only through `ThemeFiles` (`docs/themes.md`), a VS Code theme as data
  only (`VsCodeThemes`), Open VSX only through `OpenVsx`, never Microsoft's Marketplace. A control drawing its own
  colours reads `Tokens.Brush`/`Find` as it draws and follows `Tokens.Follow`, its words' family
  `TextElement.GetFontFamily`, never a named one; the typefaces are `WindowFonts.Key` and `CodeFonts.Key`, the code's
  size `AppSettings.CodeSize()`, never `EditorFontSize`; no access keys; no font is carried for a language's script,
  and a language no installed face draws (`ScriptFonts.Lacking`) is never in force. The forms of letters languages
  share follow the language in force alone (`UiLanguage.Letters`, `LetterForms`), never a culture named beside them. A
  theme file this Passenger refuses is looked for in its source's history only through `ThemeHistory`; a title-bar
  widget's greyed words take `TitleBar.TextMuted`.
- XAML: one style per selector in `Theme/Shell.axaml`, restyling Fluent's states on its `PART_ContentPresenter`.
  Shell.axaml's base styles give every Button, TextBox, ComboBox, NumericUpDown, CheckBox and MenuItem its look
  (`Passenger.ControlHeight`; radii only Tokens.axaml's `Passenger.*Radius`); a class style says only how it differs,
  and code names a class from `StyleClasses`, never as text (UiRulesTests). A style on a template part Fluent sets
  under a property trigger (`^[AllowAutoHide=True]`) needs a trigger of its own.
- A visual inconsistency is fixed once, in a shared place, never per control. The shared pieces, by name (UiRulesTests
  holds them): dialogs `DialogFooter`, `DialogWidths.Fix`, `DialogSide.Of`, `IdeWindow.FirstKeys` (a dialog's keys as
  it opens, as by Tab: what it names, its default button where its fields come filled as most people take them, its
  Cancel where Enter must not agree, else its first field, its default button, its first tab stop, never an answer
  that agrees; following the rule until the person acts; never a `Focus` of its own; a popup's the same, `KeysRule`),
  `ConfirmDialog` (`Lasting`, asked by `AskAsync`, which answers where nobody is there), `FormRows` (`Read`, `Asked`), `CheckRows` (a list's
  rows broken alike, `FlowsAlike`); menus `MenuChoice`, `ListMenus`,
  `RowMenuItem`, `FilterMenu`, `MenuRows` (a menu's width), `MenuTrimming` (a name in it by `Words.NameIn`, never its
  quotes), `ChoicePopup`; tabs `ToolTabs` (a Strip lays its tabs in `ToolTabs.Row` wherever it stands, a window's
  pages in its header through `ToolWindow.Tools`, never a bar of their own), `Segments`, `TabStrips` (an editor
  group's file tabs alone); popups `PopupFrame` (`HoldKeys`; a key it takes is the keymap's, `AppActions.Presses`;
  its shadow, the room for it and its corners only by their tokens, which `BlurredPopups` lays plain under Hyprland),
  `PopupHost`, `PopupPlacement.Place` (`SpotOn`, `HideBeside`, `OverWindow`; a card beside the list never narrower
  than its code reads, `InfoCard.CodeLinesBroken`), `InfoCard` (its code `CodeLines`, at the code size in force
  through `.code.atCodeSize`, `CodeFonts.SizeKey`; Parameter Info giving way to its signature, `IGivesWayToItsHead`);
  rows `ListRow` (`Height` 24, cut only as `ListRow.CutOf` says), `PartsRow` (what a row hides goes through its
  `Show`, out of Tab's and a reader's reach), `ShrinkingRow` (a row's parts side by side, never a horizontal
  StackPanel; a part's least `ShrinkingRow.Least`, never `MinWidth`; what stands where one has gone `StandsInFor`; `KeptLeast`, `Readable`), `ReusedRows`, `RowIcon`
  and `RowGlyphs` (never `PathIcon`), `ChangedFileRow`, `ChangedFileList`, `LinesText`
  ("+12 −3"), `RunRows`, `MarkedCode`, `FoundName` (a name in a list a query narrows, what found it bold), `FilePlace.Of`,
  `SymbolBadge`, `Tags`, `FilterChip`, `ChosenMark`; a bar's or popup's search with its replacement `ReplaceBoxes`
  (`Lead`, Tab's way through them, as a part docked at the right is made, and met by Tab, before the field); lists `ListKeys` (`Move`, `Act`, `Removes`, `Change`; Copy, the last of every row's menu, takes `ListActs.Copied`; what can be done with a file, `MainWindow.FileMenu.cs` alone, comes of `ListActs.Files`, but for an action an item above says it does, `ListMenus.Does`), `LettersTyped`
  (letters typed on a list or menu with no field narrow it), a list to choose a project from `ListedProject.Of` (by name, two
  of one name told apart), `ListFilter.Over`, Expand All `TreeList.ExpandAll` as far as its `Reach`,
  `ColumnTitles`, a tool window's table `CellGrid.Under` its titles over a `ListedTable` of `TableColumn`s, never a
  ListBox under titles (`ListsKeptUnderTitles` says why one keeps its own), `EditableTable` (`Adder`, `Remover`), `ListTable`,
  `DetailsTables`, `MeasuredTree`, `TablePage` in a `GridPlace`; a chart a `ValueChart` on a `ValueScale` (Charts/), a
  pane's charts sharing one `AxisColumn`; a timeline's time `TimeAxis` (`Across`/`Back`, the stretch shown and chosen,
  `KeyOf`, zoom and pan), its lanes `TimeLanes`, heard through `ChartPeer`; `ToolWindow.ExpandAll`/`CollapseAll`;
  buttons and bars `ToolButtons` (`Of`, `Toggle`, `Tip`, `Grey`, `Word`), `RowKeys.Step` (arrows along a row of
  buttons), `ToolBars` (`Filter` for one alone in its bar), `ToolFlow`, `ToolColumn`, `CopyButton`, `Banner`,
  `GroupByButton`; fields `SearchBox`, `DropDown` (`FormDropDown`, `ToolDropDown`, `CellDropDown`, `DropDownSearch`),
  `BrowseRow`; words `TypeRamp` (every size), `MutedText`, `EmptyState` (`SayNone`: failed, looking, then none), `Plural`, `FewNames.Of`, `WrappingWords`,
  `SelectableWords` (a name broken only at its parts, `SelectableWords(breaksAtParts)`), an exception out of a program's words `ThrownView`; panes `PaneSplit`; pictures
  `ZoomedPicture`, `ZoomBar`, `FileIcons`, `AppIcon`; `ControlThemes.axaml`, `FocusRing`, `ElementOutline`,
  `FoldPlaceholder`, `Border.box`, `Border.framed`, `Passenger.Separator`, `Passenger.Divider`.
- `MainWindow.SmallestWidth` is 960, half a 1920-wide screen: layouts are judged on their looks from there up and
  nothing is out of reach at it; every window is an `IdeWindow`, which fits its owner's screen as it shows and as it
  is rescaled (`IdeWindow.Rescaled`), its least size its content's (`HoldAtLeast`), never set per dialog.
- **Avalonia's lists and input.** Lists re-attach every recycled container and style every row of new items again:
  rows go through `ReusedRows` (UiRulesTests), a search popup's through `SearchPopup`. ListBox takes Enter and Space
  before a bubbling `KeyDown` and re-points its keys' row (`ListKeys.Act`, `TreeKeys.Attach`). An open drop-down's
  item scrolls the page under it (`DropDown.Install`); a Button lets go of its press when it greys; Tapped is raised
  whatever handled the press (`TakenPress`); overlay popups lie outside their window's pointer route and a flipped
  tooltip keeps its offset (`PointerTips`); a drag of any kind begins a `HeldDrag`, which
  Escape ends, putting back what it moved; a run of clicks counts per button; every scrollbar's thumb is a
  `ScrollThumb` (#2914; Track's own drag still drifts, AvaloniaUI/Avalonia#23103; UiRulesTests); a headless
  `KeyTextInput`, `KeyPress` or `MouseUp` runs the window's queued work first. On Windows it makes an input context at
  each focus of a text field and lets go of none (`InputContexts` keeps one a window, AvaloniaUI/Avalonia#22958).
- **Avalonia's layout and drawing.** A closed window is still found above its controls by `TopLevel.GetTopLevel`: ask
  `IsAttachedToVisualTree` (#3503). Bounds are set only after `ArrangeOverride` (`OnSizeChanged`); `Measure` returns a
  control's last size while its measure is valid (`PopupPlacement.Measured`, #3042); a visual renders again when its
  Bounds, ZIndex or RenderTransform change, and two invalidated in one frame draw all between them (`FrameApart`);
  `LayoutUpdated` is raised inside the layout pass, so a handler never measures or lays out there but posts it, once
  (`CodeCompletion.PlaceSoon`); `ResourcesChanged` is raised as a control gets another parent, so what moves a control
  follows the look through one that stays put; a Skia context of a bitmap above 96 DPI scales a later transform twice
  (`Pictures.Take`); `FormattedText` lays out again at every draw (keep a `TextLayout`); SelectableTextBlock reads its
  whole text at each inline (`MarkdownText`) and shapes it again at every arrange and selection change, as it passes
  no `TextRunCache` (`MarkdownLines` keeps one); a `TextLayout` paragraph's last line counts the end-of-paragraph
  marker in its length; TextBlock breaks a word wider than its line (`WrappingWords`); `BidiReorderer` gives a
  drawable run the level before it (a level-0 `ShapedTextRun`); `SKSvg` disposes its picture.
- **Fonts and accessibility.** Avalonia's font fallback sweeps every loaded font before asking the platform
  (`FallbackFonts` is an `IFontCollection`); HarfBuzz applies a font's 'trak' itself (`FaceTracking`); SkiaSharp and
  HarfBuzzSharp are taken newer than Avalonia names, so a move checks every member Avalonia calls still resolves.
  Avalonia has no text pattern for a screen reader: Passenger bridges each system over Avalonia internals
  (`UiaTextWindow`, `MacTextElements`, held by UiaTextTests and MacTextElementsTests), where an exception out of a
  peer ends Passenger. On Windows its peer for a native window takes the window holding its handle
  (`UiaTextWindow.Inner`), hears no control (`UiaTextElement.Hearing`) and names nothing beside it (`UiaWindowPeer`);
  Avalonia's peer of a control hidden and shown again has no parent until its parent's list is read (`PeerPlaces`);
  Windows' bridge passes on only what a reader asked for (`PeerChanges.PassOn`), and a reader drops what is told as it
  takes a window in (`Announcer.TellOnceStood`).