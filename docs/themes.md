# Passenger themes, format 1

A theme sets the colors and shapes of Passenger's window and code; a code color scheme sets only the code's colors,
under any theme. Both are JSON data, never code. Passenger's own theme is the default: every theme and scheme is laid
over it, so a file gives only what it changes.

## A source

A source holds `passenger-themes.json` at its root, which lists its files by paths inside it (folders joined by `/`, no
`..`, no absolute path or address, each ending `.json`). A theme's images go beside its file. A source is one of:

- a folder on your machine, by its full path;
- a GitHub repository, as `owner/name` or its github.com address, read through its raw files at its default branch;
- a web address over https, under which `passenger-themes.json` and the files sit.

Passenger lists its own themes repository, [Zaneris/passenger-themes](https://github.com/Zaneris/passenger-themes), from
the start; add another in Settings | Appearance | Theme sources. Passenger reads a source only when you look at its
themes there, choose one or press Refresh, never as it starts; a source that cannot be read, or a file it lists that
cannot, is said in Settings and changes nothing. Add from File beside the Theme and Color scheme lists takes a theme or
scheme file of your own.

```json
{
  "format": 1,
  "themes": ["Harbour.json", "Sakura/theme.json"],
  "codeColours": ["Dusk.json"]
}
```

## A theme

```json
{
  "format": 1,
  "name": "Harbour",
  "description": "Warm and quiet: teal on linen by day, a warm charcoal by night.",
  "tokens": { "ControlRadius": 8, "TabMargin": [1, 6, 1, 0] },
  "dark": { "Frame": "#151311", "Accent": "#2CB5A3" },
  "light": { "Frame": "#EEE8DC", "Accent": "#0F766E" }
}
```

`name` is required, at most 64 characters; `description` is optional, at most 1,000, in English. `descriptions` gives it in
other languages, by each language's tag, each as long at most: `{"de": "Warm und ruhig: …", "pt-BR": "…", "zh-Hans": "…"}`.
A person reading Passenger in a language reads the theme's description in it where the file gives one (a region's tag
first, then its language's: pt-BR, then pt), else the English; where a description shows, the words before its first
colon describe the theme in a few words. `tokens` holds values for both
variants, `dark` and `light` for one each; a token goes in `tokens` or in `dark` and `light`, never both. Any of the
three may be left out, as may `descriptions`, `background`, `fonts`, `languages`, `layout`, `icons`, `iconTheme`, `base` and
`vscode` below.

A token is named as its key in [Tokens.axaml](../src/Passenger.App/Theme/Tokens.axaml) without `Passenger.`:
`Frame`, `Editor.Background`, `Syntax.Keyword`, `SyntaxStyle.Comment`, `ControlRadius`, and the margins
`EditorTextPadding` (between the editor's gutter and its text), `ToolHeaderHeight`, `ToolTitleMargin` and
`DialogFooterPadding`. Tokens.axaml gives every token
and its default value; a token takes the kind of value its default is:

| The default | The value |
|---|---|
| a color (`SolidColorBrush`) | `"#RRGGBB"`, `"#AARRGGBB"`, or `{"colour": "#RRGGBB", "opacity": 0.2}` (opacity 0 to 1) |
| a gradient (`LinearGradientBrush`) | a color, or `{"start": [0, 0], "end": [1, 0], "stops": [{"offset": 0, "colour": "#1B3270"}, {"offset": 1, "colour": "#0E4552"}]}`: points as fractions of the area, 2 to 16 stops with offsets rising from 0 to 1 |
| shadows (`BoxShadows`) | `"X Y BLUR SPREAD #AARRGGBB"` (BLUR and SPREAD may be left out, `inset` may lead), up to 8 joined by commas, or `"none"` |
| a radius (`CornerRadius`) | a number for every corner, or `[top left, top right, bottom right, bottom left]`, 0 to 1000 |
| a thickness (`Thickness`) | a number for every side, or `[left, top, right, bottom]`, -1000 to 1000 |
| a number (`x:Double`) | a number, 0 to 1000 |
| a syntax style (`x:String`) | `"Normal"`, `"Bold"`, `"Italic"` or `"Bold Italic"` |

Beside those, a theme may give three tokens Passenger's own theme leaves out, `Syntax.Brace4`, `Syntax.Brace5` and
`Syntax.Brace6`: rainbow braces take turns in as many colors as a theme gives, three to six, a bracket's depth cycling
through exactly those (`Syntax.Brace5` counts only after `Syntax.Brace4`, `Syntax.Brace6` only after both), so a theme of
five draws the sixth depth in `Syntax.Brace1`'s color; indentation guides colored by level take those colors in turn too,
quieter. It may give the guides' own colors: `Editor.IndentGuide`, a guide in one color, drawn without it in
`Editor.Whitespace`'s; `Editor.ActiveIndentGuide`, the guide of the block the caret is in, drawn without it in
`Editor.LineNumber`'s; and `Editor.Ruler`, the line at the line length, drawn without it in `Editor.Whitespace`'s. It may
also give `SyntaxStyle.Parameter`, how a parameter is set.
`Syntax.Parameter`, `Syntax.Local`, `Syntax.Namespace` and `Syntax.Operator` are drawn in the code's plain words in
Passenger's own theme; a file that leaves them out draws them in its own `Editor.Text`, unless it is laid over a VS Code
theme, whose own they are. A C# documentation comment's markup has colors of its own beside `Syntax.DocComment`, its
words: `Syntax.DocCommentTag` its `///` and tags, `Syntax.DocCommentAttributeName` an attribute's name (`cref`, `name`)
and `Syntax.DocCommentAttributeValue` its value with its quotes (a `cref`'s names keep the colors of what they name), all
set in `SyntaxStyle.DocComment`; a file that leaves them out draws them in its own `Syntax.DocComment`, unless it is laid
over a VS Code theme.
A file that leaves out `ButtonHover`, `ButtonPressed` or `AccentPressed`, a button's grounds under the pointer and
pressed, has them worked out in each variant from its own colors, as Passenger's themes work them out: a plain button's
are its `Hover` and `Selected` laid over its `Button`, and the default button's pressed goes as far past its `AccentHover`
as that is from its `Accent`. One that leaves out `Debug` or `TitleBar.Debug`, the Debug button's own colors, draws it in
its own `Icon` and `TitleBar.Icon`; one that leaves out `Editor.Fine`, a measure's mark on the code where it is fine (a
function's cognitive complexity below yellow), draws it in its own `Test.Passed`; one that leaves out `Debug.Changed`,
a value or a byte in Memory the debugged program changed since it last stopped, draws it in its own `Warning`; one that
leaves out `Banner.Past`, the ground of the banner over a recorded moment shown in step back debugging, draws it on its own `Banner`;
one that leaves out `TitleBar.TextMuted`, the words of a toolbar widget greyed on the title bar (a run configuration that
can't run here), draws them in its own `TitleBar.Text`.

A theme may give more for how its window is laid out, each drawn without it as Passenger's own is. `TabMark` is the edge
the open editor tab's mark stands along in a row across the top, given as a thickness on that edge alone: its top,
`[0, 3, 0, 0]`, for a tab joined to the editor under it, or its foot, `[0, 0, 0, 3]`, the default. `PanelGap` stands the
panels apart, a tool window's place and an editor group each: the pixels between them and round them, where `Frame` shows
(0, the default, has them meet). `PanelEdge` is the color of a line round each panel, its tabs standing on it, and
`TabEdge`, a thickness, the sides of the open tab that line goes round too (`[1, 0, 1, 0]`, its left and right).
`ToolHeader` is the ground of a tool window's header, its page's `Panel` where it is left out, and `ToolHeaderActive` that of
the one with the keys, `Selected` over the `Panel` where it is left out.

The status bar is drawn on the `Frame`, in the theme's own words, icons and marks, unless the theme gives it colors of its
own: `StatusBar`, its ground, and `StatusBar.Paused`, the ground it takes while a debugged program is paused;
`StatusBar.Text`, `StatusBar.TextHover` (its words under the pointer), `StatusBar.Icon`, `StatusBar.Hover`,
`StatusBar.Link`, `StatusBar.Error`, `StatusBar.Warning`, `StatusBar.Passed` and `StatusBar.NotRun` (a file with no
problem and one not yet checked), `StatusBar.Working` (a turning ring), `StatusBar.Focus`, and `StatusBar.Asking`,
`StatusBar.AskingHover` and `StatusBar.AskingText`, an agent's question waiting there. One left out is the color it is
without (`StatusBar.Text` the theme's `TextMuted`, `StatusBar.Error` its `Error`), so a bar on a ground of its own gives all
its words and marks in colors that read there. `StatusBarFaint`, a number, is how much shows of the folders before the file
in the bar's path, 0.55 left out.

A theme may give three more for its icons, each left out of Passenger's own, whose icons are drawn as they are:
`IconSaturation` and `IconBrightness`, numbers working on every icon's colors as CSS's `saturate()` and `brightness()`
filters work on sRGB (1 as drawn; 0 gray, or black; above 1 more vivid, or brighter), and `IconTint`, a color washed over
every icon at its opacity (`{"colour": "#E6C384", "opacity": 0.2}`). Each color of an icon takes them in that order,
saturation, brightness, then the tint, its alpha kept. Every icon in every window follows, wherever it is drawn: the file
and folder icons, the tool windows' and the toolbar's, a tree's chevrons, a tab's close, and the icons a theme brings of
its own (below), all colors of them. Give them in `dark` or `light` to set one variant's icons alone:

```json
"tokens": { "IconSaturation": 0.55, "IconBrightness": 0.9 },
"dark": { "IconTint": { "colour": "#E6C384", "opacity": 0.15 } }
```

### Its background picture

```json
"background": {
  "image": "dusk.webp",
  "opacity": 0.25,
  "tint": { "colour": "#101830", "strength": 0.2 },
  "places": ["editor", "toolWindows", "frame", "welcome"],
  "fit": "cover",
  "align": "bottom right",
  "light": { "image": "day.jpg", "opacity": 0.2 }
}
```

`image` is a picture beside the theme's file (its folders joined by `/`, no `..`): a PNG, JPEG or WebP of at most 8 MB,
at most 8192 pixels along a side and 16 million pixels in all. Passenger reads its size from its
header before anything decodes it, then decodes it with its own decoders. The rest may be left out:

- `opacity`, how much of the picture shows, 0 to 0.3 (0.15 if left out). The picture is drawn over the area, its text and
  its ground alike, so every glyph keeps at least 70% of its contrast with its ground whatever the picture holds.
- `tint`, a color washed over the picture at a `strength` from 0 (none) to 1 (the color alone; 0.5 if left out).
- `places`, where it is drawn: one or more of `editor` (each editor, fitted to it; a preview beside it, of XAML,
  Markdown, SVG or HTML, keeps its own ground), `toolWindows` (each tool window's page), `frame` (the toolbar, the
  stripes, the editor tabs' strip and the status bar, fitted to the whole window so they show one picture) and `welcome`
  (the Welcome screen). `["editor"]` if left out.
- `fit`: `cover` (fills the area, its overflow cut off; the default), `contain` (whole inside the area), `tile` (at its own
  size, repeated) or `centre` (at its own size, once).
- `align`: `centre` (the default), or `top`, `bottom`, `left`, `right`, or one of each, `bottom right`.
- `dark` and `light` give what differs under one variant, the rest as above, or `"none"` for no picture there.

The picture is kept beside the theme when the theme is chosen, so it draws offline too.

### Its fonts

```json
"fonts": { "code": { "family": "Fira Code", "size": 14 }, "window": { "family": "Inter" } }
```

The code's and the window's family, each by its name, and the code's `size` in points (6 to 48). A family or size you
choose in Settings wins wherever you chose one; Reset Font Size goes back to the theme's size. A family not installed
here leaves Passenger's own.

### Its own icons

```json
"icons": {
  "FileIcon.CSharp": "icons/csharp.svg",
  "Icon.Explorer": "icons/folder.svg",
  "Icon.Run": { "dark": "icons/run-dark.svg", "light": "icons/run-light.svg" }
}
```

A theme may draw any of Passenger's icons with an SVG of its own beside its file (its folders joined by `/`, no `..`),
each named by the key Passenger draws it by: `Icon.*` for the window's icons, as
[Icons.axaml](../src/Passenger.App/Theme/Icons.axaml) names them (`Icon.Run`, `Icon.Explorer`, a plain folder's, and
`Icon.FolderOpen`, an open one's), and `FileIcon.*` for a kind of file, as
[FileIconSet.axaml](../src/Passenger.App/Theme/FileIconSet.axaml) names them (`FileIcon.CSharp`, `FileIcon.Npm`,
`FileIcon.Docker`). An icon is the same in both variants, or `{"dark": …, "light": …}`, either of which may be left out.
Every icon it names none for stays Passenger's, and a key this Passenger does not draw is passed over and named.

Its SVG is drawn in its own colors, fitted into the icon's place; where it says `currentColor` it takes the color
Passenger draws that icon in (a file's kind's color, the theme's `Icon`), so a set of one color follows the theme. The
theme's icon saturation, brightness and tint above work on all its colors. An SVG is at most 256 KB, read as data alone:
nothing it names beside it or on the web is read. The icons are fetched and kept with the theme, as its pictures are, so
they draw offline, and a set whose license allows it (Catppuccin's icons, under MIT) can be drawn so, each file mapped to
the key it stands for.

A theme over a carried theme takes the base's icons for the keys it names none for. A theme of your own, added from its
file, may give icons over any base, a VS Code theme's too, so a set of icons goes with whichever colors you like. Settings
| Explorer | Show icons on plain folders, off, leaves a plain folder's row its chevron alone whatever the theme draws,
its name in line with its files'; Fill icons on plain folders draws a plain folder by `Icon.SolutionFolder` and
`Icon.SolutionFolderOpen`, the filled folder, and a solution folder by `Icon.Explorer` and `Icon.FolderOpen`, so the two
never look alike, where a file icon theme leaves plain folders to Passenger.

### Its file icon theme

```json
"iconTheme": { "id": "Catppuccin.catppuccin-vsc-icons", "theme": "Catppuccin Mocha" }
```

```json
"iconTheme": {
  "dark": { "id": "Catppuccin.catppuccin-vsc-icons", "theme": "Catppuccin Mocha", "version": "1.26.0" },
  "light": { "id": "Catppuccin.catppuccin-vsc-icons", "theme": "Catppuccin Latte" }
}
```

```json
"iconTheme": { "file": "icons/theme.json" }
```

`iconTheme` names a VS Code file icon theme (one an extension contributes as `iconThemes`) that draws the theme's files and
folders: by its extension's Open VSX id (`publisher.name`), its label in that extension (or its id there), and the version
pinned, which may be left out; or as a file icon theme's JSON beside the theme's file (`file`, its folders joined by `/`, no
`..`), its SVGs where it names them beside it. One is the same in both variants, or `{"dark": …, "light": …}` gives each its
own, either of which may be left out. It is fetched with the theme, from Open VSX or beside the theme's file, with every SVG
it draws, and kept beside it (`iconTheme/` in its folder), so it draws offline; Refresh takes the extension's newest version
unless `version` pins one. Nothing of the extension runs: Passenger reads its JSON as VS Code does, comments and trailing
commas allowed, and draws its SVGs as data, as a theme's own icons are drawn (each at most 256 KB, 5,000 icons a theme).

A file takes the icon theme's icon for its whole name, else for each extension its name ends in, the longest first
(`d.ts` before `ts`, and one given under a folder's name, `workflows/yml`, first for a file in that folder), else for its
language as Passenger knows it by its name (VS Code's ids: `csharp`, `typescript`, `markdown`, …); a folder for its name,
open or closed; names and extensions in any letter case. Where the icon theme names none of these, a file or folder
Passenger draws apart keeps Passenger's icon (a project file, a Dockerfile, `.github`, a project's `Properties`), and every
other takes the icon theme's file or folder icon; Passenger's own where it gives none. Its `light` section draws under
Light, laid over what it gives for both. An icon of a font's character, or a picture that is no SVG, is passed over and
named, its files keeping Passenger's icons. Projects keep their kinds' icons, and the window's other icons stay
Passenger's or the theme's own `icons`. The theme's icon saturation, brightness and tint work on the icon theme's colors
too, and with Show icons on plain folders off, a folder the icon theme draws by its name keeps its icon while every other
plain folder shows its chevron alone.

A theme of your own, added from its file, pairs any colors with any icon theme, naming a carried theme or a VS Code theme
as its base beside its `iconTheme`:

```json
{
  "format": 1,
  "name": "Mocha with its icons",
  "vscode": { "id": "Catppuccin.catppuccin-vsc", "theme": "Catppuccin Mocha" },
  "iconTheme": { "id": "Catppuccin.catppuccin-vsc-icons", "theme": "Catppuccin Mocha" }
}
```

### The code's colors by language

```json
"languages": {
  "csharp": { "dark": { "Syntax.Keyword": "#FF7AB8" }, "light": { "Syntax.Keyword": "#B0306A" } },
  "json": { "tokens": { "SyntaxStyle.Comment": "Italic" } }
}
```

A language is named by its id as Passenger knows it (`csharp`, `xaml`, `msbuild`, `xml`, `json`, `aspnetcorerazor`, `gdscript`, `typescript`,
`css`, `markdown`, …), and gives the code's tokens (`Editor.*`, `Syntax.*`, `SyntaxStyle.*`, `Diff.*`) in `tokens`,
`dark` and `light` as a theme gives its own. They are laid over the file's own tokens in that language's editors. A
language this Passenger does not know is passed over and named.

### Its default layout

```json
"layout": {
  "places": { "rightTop": ["explorer", "commit"], "bottomLeft": ["build", "run"], "bottomRight": ["problems"] },
  "open": ["explorer", "build", "problems"],
  "sizes": { "left": 260, "right": 320, "bottom": 220 },
  "mainMenu": "bar",
  "toolbar": "row",
  "editorTabs": "left",
  "toolWindows": "tabs",
  "closedWindows": "leave",
  "findResults": "window"
}
```

Where the tool windows dock when nobody has arranged them: what a window opens on before any layout is kept, and what
Window | Layout Settings | Restore Default Layout goes back to. A layout you arrange yourself always wins, and is kept as
yours whatever theme you choose; choosing another theme moves, window by window, each one still standing where the theme
before put it, opens or hides it as the new theme says unless you opened or hid it yourself, and gives an area you never
resized the new theme's size. What you moved, floated, put among the editors, opened, hid or resized stays as you left it.

- `places` names, for any of `leftTop`, `leftBottom`, `rightTop`, `rightBottom`, `bottomLeft` and `bottomRight`, the tool
  windows docked there in their order, before those the theme leaves where Passenger puts them. A window docks in one
  place. The windows are named by their ids: `explorer`, `structure`, `bookmarks`, `commit`, `run`, `debug`, `tests`,
  `build`, `problems`, `find`, `git`, `nuget`, `terminal`, `localHistory`, `containers`, `profiler`, `hierarchy`,
  `endpoints`, `requests`, `liveTree`, `game`, `aspire` and `migrations`. `editor` names those shown as tabs among the
  editors instead, their icons on the stripes where Passenger puts them.
- `open` lists the windows open at the start, every other closed; left out, Passenger's own open (the Explorer). A place
  shows one window, the first in its order.
- `sizes` gives the left and right areas' widths and the bottom one's height, each 100 to 2000 pixels; one left out is
  Passenger's own.
- `mainMenu` stands the main menu on the toolbar behind its `button`, or as a `bar` of its menus side by side, those the
  toolbar has no room for behind the button after them; left out, behind its button. On macOS, whose own menu bar holds it,
  it says nothing.
- `toolbar` stands the toolbar's buttons at the two ends of the `titleBar`, or in a `row` starting at the left, with New
  Item, Open, Save, Undo and Redo among them: a row of its own under the title bar, which keeps the menus, the search and
  the solution's name, or on macOS, where the system has the menus, the title bar itself; left out, at the title bar's ends.
- `editorTabs` stands each editor's tabs in a row across its `top`, or in a column down its `left` or `right` side; left
  out, across the top.
- `toolWindows` names and switches the tool windows by their `icons` on the stripes alone, or by `tabs`, no stripe
  standing: titled tabs along the foot of each place where several dock, and a hidden window's tab along the window's
  edge, which opens it over the editors; left out, by icons. A file still giving `stripeIcons`, which once chose the
  icons kept beside titled tabs, reads as though it gave none.
- `closedWindows` says what closing a tool window by its × does to its icon or tab: `keep` it, as hiding it does, or
  `leave` until the window is opened again from View | Tool Windows, Find Action or its keys; left out, keep.
- `findResults` keeps Find in Files' matches in its `popup` alone, or in the Find `window` as well once one is gone to,
  a tab to go back to, where the places Go to Declaration and the like find to choose from are listed too; left out, the
  popup.

What the layout arranges beyond where the windows dock (`mainMenu`, `toolbar`, `editorTabs`, `toolWindows`, `closedWindows`, `findResults`) is each a setting of Settings | Appearance | Layout: the
theme's is the default there, and the place you choose wins over it whatever theme you choose, until you choose Theme
default again.

A window or place this Passenger does not have is passed over and named.

## A VS Code color theme

Settings | Appearance | VS Code themes searches [Open VSX](https://open-vsx.org), the Eclipse Foundation's open registry of
VS Code extensions, for color themes: the most downloaded first, by rating, the newest or by name on request, or by words
naming a theme, its extension or its publisher. Passenger asks Open VSX only while the explorer is open, or as you choose
or refresh a theme. Each row is a color theme an extension contributes (icon themes and the rest are left out), with its
extension, publisher, downloads and rating. Choosing one fetches the extension's `.vsix` and reads only its `package.json`
and the theme's files: data held to their limits (a `.vsix` of at most 32 MB and 5,000 files, each theme file 1 MB, eight
files a theme through `include`), nothing of the extension run. It shows at once, before Apply, and is kept so it draws
offline; one that cannot be read is said, changing nothing.

A VS Code theme is one variant, dark or light (its `uiTheme`), and shows in it whatever Dark or light says. Passenger reads
its JSON as VS Code does, comments and trailing commas allowed, a file it `include`s laid first. Its token colors
(`tokenColors`, matched to TextMate scopes as VS Code matches them) and semantic token colors (`semanticTokenColors`,
where it turns `semanticHighlighting` on) color the code; its workbench colors (`colors`) color the window where they
correspond; everything else is worked out from what it gives, its grounds kept a step apart. Every word and mark is held
to WCAG AA on what it is drawn on (text 4.5:1, icons, focus rings and the caret 3:1): a color the theme gives too faint
is moved in lightness, its hue kept, only as far as it must. A theme whose token colors are a TextMate `.tmTheme` file is
refused, saying so.

| The code's kind | Semantic token type | TextMate scope |
|---|---|---|
| `Syntax.Keyword` | `keyword` | `keyword.other`, `storage.modifier`, `keyword` |
| `Syntax.ControlKeyword` | `controlKeyword` | `keyword.control`, else `Syntax.Keyword` |
| `Syntax.Comment` | `comment` | `comment.line.double-slash`, `comment` |
| `Syntax.DocComment` | – | `comment.block.documentation`, `comment.documentation`, else `Syntax.Comment` |
| `Syntax.DocCommentTag` | `xmlDocCommentName`, `xmlDocCommentDelimiter` | `comment.documentation.name`, `comment.documentation.delimiter`, a documentation comment's `entity.name.tag`, else `Syntax.DocComment` |
| `Syntax.DocCommentAttributeName` | `xmlDocCommentAttributeName` | `comment.documentation.attribute.name`, a documentation comment's `entity.other.attribute-name`, else `Syntax.DocComment` |
| `Syntax.DocCommentAttributeValue` | `xmlDocCommentAttributeValue` | `comment.documentation.attribute.value`, a documentation comment's `string.quoted.double`, else `Syntax.DocComment` |
| `Syntax.String` | `string` | `string.quoted.double`, `string` |
| `Syntax.StringEscape` | `stringEscapeCharacter` | `constant.character.escape`, else `Syntax.String` |
| `Syntax.Number` | `number` | `constant.numeric` |
| `Syntax.Preprocessor` | `preprocessorKeyword` | `keyword.preprocessor`, `meta.preprocessor`, else `Syntax.Keyword` |
| `Syntax.Class` | `class` | `entity.name.type.class`, `entity.name.type`, `support.class` |
| `Syntax.Interface` | `interface` | `entity.name.type.interface`, else `Syntax.Class` |
| `Syntax.Struct` | `struct` | `entity.name.type.struct`, else `Syntax.Class` |
| `Syntax.Enum` | `enum` | `entity.name.type.enum`, else `Syntax.Class` |
| `Syntax.Delegate` | `delegate` | `entity.name.type.delegate`, else `Syntax.Class` |
| `Syntax.TypeParameter` | `typeParameter` | `entity.name.type.type-parameter`, `entity.name.type.parameter`, else `Syntax.Class` |
| `Syntax.Method` | `method`, `function` | `entity.name.function`, `support.function` |
| `Syntax.Property` | `property` | `variable.other.property`, `variable.other.object.property`, `support.variable.property` |
| `Syntax.Event` | `event` | `variable.other.event`, else `Syntax.Property` |
| `Syntax.Field` | `field` | `entity.name.variable.field`, `variable.other.object.property`, else `Syntax.Property` |
| `Syntax.Constant` | `constant` | `variable.other.constant`, `constant.other`, else `Syntax.Field` |
| `Syntax.EnumMember` | `enumMember` | `variable.other.enummember`, `constant.other.enum`, else `Syntax.Constant` |
| `Syntax.Tag` | – | `entity.name.tag.xml`, `entity.name.tag.html` |
| `Syntax.AttributeName` | – | `entity.other.attribute-name.localname.xml`, `entity.other.attribute-name.html` |
| `Syntax.AttributeValue` | – | `string.quoted.double.xml`, `string.quoted.double.html`, else `Syntax.String` |
| `Syntax.Entity` | – | `constant.character.entity.xml`, `constant.character.entity`, else `Syntax.StringEscape` |
| `Syntax.JsonKey` | – | `support.type.property-name.json`, else `Syntax.Property` |
| `Syntax.YamlKey` | – | `entity.name.tag.yaml`, else `Syntax.Tag` |
| `Syntax.Heading` | – | `entity.name.section.markdown`, `markup.heading.markdown`, else `Syntax.Keyword` |
| `Syntax.Code` | – | `markup.inline.raw.string.markdown`, `markup.fenced_code.block.markdown`, else `Syntax.String` |
| `Syntax.Quote` | – | `markup.quote.markdown`, else `Syntax.Comment` |
| `Syntax.LinkDestination` | – | `markup.underline.link.markdown` |
| `Syntax.Parameter` | `parameter` | `variable.parameter` (its italics or bold as `SyntaxStyle.Parameter`) |
| `Syntax.Local` | `variable` | `variable.other.readwrite`, `variable.other.local` |
| `Syntax.Namespace` | `namespace` | `entity.name.namespace`, `entity.name.type.namespace` |
| `Syntax.Operator` | `operator` | `keyword.operator` |
| `Syntax.Brace1` to `Syntax.Brace6` | – | the workbench's `editorBracketHighlight.foreground1` to `6`: the first three always, the rest as far as it gives them in turn |

A kind a theme colors no way takes the one after "else", then Passenger's palette from the theme's own colors.

| Passenger's token | VS Code's colors, the first given winning |
|---|---|
| `Frame` | `editorGroupHeader.tabsBackground`, `statusBar.background`, `activityBar.background` |
| `Panel` | `sideBar.background`, `panel.background` |
| `Field` | `input.background`, `dropdown.background` |
| `FieldBorder` | `input.border`, `dropdown.border` |
| `Popup` | `menu.background`, `editorWidget.background`, `quickInput.background` |
| `PopupBorder` | `menu.border`, `editorWidget.border`, `widget.border` |
| `Separator` | `menu.separatorBackground`, `sideBarSectionHeader.border` |
| `Text` | `foreground`, `sideBar.foreground` |
| `TextMuted` | `descriptionForeground` |
| `Icon` | `icon.foreground` |
| `Link` | `textLink.foreground` |
| `LinkHover` | `textLink.activeForeground` |
| `Error` | `errorForeground`, `editorError.foreground` |
| `Warning` | `editorWarning.foreground`, `list.warningForeground` |
| `TextSelection` | `selection.background`, `editor.selectionBackground` |
| `RowSelected` | `list.activeSelectionBackground`, `list.inactiveSelectionBackground` |
| `Accent` | `button.background`, `focusBorder`, `activityBarBadge.background` |
| `AccentText` | `button.foreground`, `activityBarBadge.foreground` |
| `AccentHover` | `button.hoverBackground` |
| `Focus` | `focusBorder` |
| `ScrollThumb` | `scrollbarSlider.background` |
| `ScrollThumbHover` | `scrollbarSlider.hoverBackground` |
| `Menu.Selected` | `menu.selectionBackground`, `list.activeSelectionBackground` |
| `Menu.SelectedText` | `menu.selectionForeground`, `list.activeSelectionForeground` |
| `TitleBar` | `titleBar.activeBackground` |
| `TitleBar.Text` | `titleBar.activeForeground` |
| `Stripe.Selected` | `activityBar.activeBackground` |
| `Stripe.SelectedIcon` | `activityBar.foreground` |
| `Tab.Active` | `tab.activeBackground` |
| `Tab.ActiveText` | `tab.activeForeground` |
| `ChosenMark` | `activityBar.activeBorder`, `tab.activeBorderTop`, `tab.activeBorder` |
| `Modified` | `editorCursor.foreground` |
| `Run` | `debugIcon.startForeground`, `testing.iconPassed` |
| `Test.Passed` | `testing.iconPassed` |
| `Test.Failed` | `testing.iconFailed` |
| `Test.Skipped` | `testing.iconSkipped` |
| `Vcs.Added` | `editorGutter.addedBackground` |
| `Vcs.Modified` | `editorGutter.modifiedBackground` |
| `Vcs.Deleted` | `editorGutter.deletedBackground` |
| `Vcs.File.Modified` | `gitDecoration.modifiedResourceForeground` |
| `Vcs.File.Added` | `gitDecoration.addedResourceForeground`, `gitDecoration.untrackedResourceForeground` |
| `Vcs.File.Deleted` | `gitDecoration.deletedResourceForeground` |
| `Vcs.File.Unversioned` | `gitDecoration.untrackedResourceForeground` |
| `Vcs.File.Conflicted` | `gitDecoration.conflictingResourceForeground` |
| `Terminal.Background` | `terminal.background`, `panel.background` |
| `Terminal.Foreground` | `terminal.foreground` |
| `Terminal.Cursor` | `terminalCursor.foreground`, `editorCursor.foreground` |
| `Terminal.Selection` | `terminal.selectionBackground` |
| `Terminal.Ansi0` | `terminal.ansiBlack` |
| `Terminal.Ansi1` | `terminal.ansiRed` |
| `Terminal.Ansi2` | `terminal.ansiGreen` |
| `Terminal.Ansi3` | `terminal.ansiYellow` |
| `Terminal.Ansi4` | `terminal.ansiBlue` |
| `Terminal.Ansi5` | `terminal.ansiMagenta` |
| `Terminal.Ansi6` | `terminal.ansiCyan` |
| `Terminal.Ansi7` | `terminal.ansiWhite` |
| `Terminal.Ansi8` | `terminal.ansiBrightBlack` |
| `Terminal.Ansi9` | `terminal.ansiBrightRed` |
| `Terminal.Ansi10` | `terminal.ansiBrightGreen` |
| `Terminal.Ansi11` | `terminal.ansiBrightYellow` |
| `Terminal.Ansi12` | `terminal.ansiBrightBlue` |
| `Terminal.Ansi13` | `terminal.ansiBrightMagenta` |
| `Terminal.Ansi14` | `terminal.ansiBrightCyan` |
| `Terminal.Ansi15` | `terminal.ansiBrightWhite` |
| `Editor.Gutter` | `editorGutter.background` |
| `Editor.PopupBorder` | `editorWidget.border`, `editorHoverWidget.border` |
| `Editor.Text` | `editor.foreground` |
| `Editor.LineNumber` | `editorLineNumber.foreground` |
| `Editor.LineNumberCurrent` | `editorLineNumber.activeForeground` |
| `Editor.CurrentLine` | `editor.lineHighlightBackground` |
| `Editor.Selection` | `editor.selectionBackground` |
| `Editor.SelectionInactive` | `editor.inactiveSelectionBackground` |
| `Editor.Caret` | `editorCursor.foreground` |
| `Editor.SearchMatch` | `editor.findMatchHighlightBackground` |
| `Editor.SearchCurrent` | `editor.findMatchBackground` |
| `Editor.Error` | `editorError.foreground` |
| `Editor.Warning` | `editorWarning.foreground` |
| `Editor.Info` | `editorInfo.foreground` |
| `Editor.Breakpoint` | `debugIcon.breakpointForeground` |
| `Editor.ExecutionLine` | `editor.stackFrameHighlightBackground` |
| `Editor.InlayHint` | `editorInlayHint.foreground` |
| `Editor.InlayHintBack` | `editorInlayHint.background` |
| `Editor.UsageRead` | `editor.wordHighlightBackground` |
| `Editor.UsageWrite` | `editor.wordHighlightStrongBackground` |
| `Editor.MatchedBrace` | `editorBracketMatch.background` |
| `Editor.Whitespace` | `editorWhitespace.foreground` |
| `Editor.LinkUnderline` | `editorLink.activeForeground` |
| `Diff.Added` | `diffEditor.insertedLineBackground`, `diffEditor.insertedTextBackground` |
| `Diff.Deleted` | `diffEditor.removedLineBackground`, `diffEditor.removedTextBackground` |
| `Diff.AddedWord` | `diffEditor.insertedTextBackground` |
| `Diff.DeletedWord` | `diffEditor.removedTextBackground` |

## A theme over one Passenger carries

```json
{
  "format": 1,
  "name": "Cubicle in rose",
  "base": "Cubicle",
  "tokens": { "Accent": "#C0306A", "ControlRadius": 4 }
}
```

`base` names a theme Passenger carries as the theme's base: `Cubicle` or `High Contrast`, or `Passenger`, its own, which is
under every theme already, so naming it is the same as leaving `base` out. The theme shows the base with only what it
gives changed: the base gives every token the theme leaves out (a token the theme gives one variant alone keeps the base's
for the other), its fonts where the theme names none, its picture where the theme gives no `background`, its default
layout where the theme gives no `layout`, and its colors for a language beneath the theme's own for it. The base is
carried with Passenger, so it needs no fetching and draws offline, and a later Passenger's base is the theme's base from
then on. A theme gives `base` or `vscode`, never both. A code color scheme may name a carried theme as its base too,
taking that theme's code colors (`Editor.*`, `Syntax.*`, `SyntaxStyle.*`, `Diff.*` and its languages) alone.

## A theme over a VS Code theme

```json
{
  "format": 1,
  "name": "Dusk over Dracula",
  "vscode": { "id": "dracula-theme.theme-dracula", "theme": "Dracula Theme", "version": "2.25.1" },
  "tokens": { "ControlRadius": 0, "Accent": "#FF79C6" },
  "fonts": { "code": { "family": "Fira Code" } }
}
```

```json
"vscode": { "file": "dracula.json" }
```

`vscode` names a VS Code color theme as the theme's base, by its Open VSX id or as a VS Code theme's JSON beside the
theme's file (`file`, its folders joined by `/`, no `..`, the files it includes beside it): `id` is its extension's Open VSX id (`publisher.name`), `theme`
its label in that extension, and `version`, which may be left out, pins the extension's version. The VS Code theme gives
every color as above, and the theme's own tokens, background, fonts, languages and layout are laid over it, so a theme
gives only what it changes; it shows in the base's variant. The base is fetched with the theme, from Open VSX or beside the
theme's file, and kept beside it (`vscode/` in its folder), so it draws offline; Refresh takes the extension's newest
version unless `version` pins one.

A code color scheme may name a VS Code theme as its base too, giving the code its token and semantic colors alone under
any theme: in the VS Code theme's own variant as it draws them, and under a theme of the other variant moved in lightness,
their hue kept, until they read at AA.

Add from File beside Theme takes a Passenger theme file, a VS Code theme's JSON (the files it includes beside it) or a
`.vsix`, every color theme it contributes added and the first chosen; beside Color scheme it takes the same as code color
schemes. A VS Code theme added so is kept as a theme laid over it, with its files, so it draws offline.

## A code color scheme

The same shape as a theme, giving only the code's tokens: `Editor.*`, `Syntax.*`, `SyntaxStyle.*` and `Diff.*`, and
`languages` as a theme gives them. It is laid over the theme in force; `dark` gives its colors under a dark theme and
`light` under a light one. In order: the theme's tokens, the theme's for a language, the scheme's, then the scheme's for
the language, the last laid winning.

## How Passenger reads a file

- Plain JSON in UTF-8: no comments, no trailing commas, no member given twice, at most 1 MB, nested at most 10 deep.
- A file that is not JSON, gives no `format` or another than 1, or gives a value of the wrong kind is refused whole,
  saying the file, the token and what it takes; nothing of it is used.
- A member or token this Passenger does not know is passed over and named, so a typo shows and a file written for a
  later Passenger still reads.

## Keep your main branch current

A source's maintainer keeps one main branch, current, and nothing for older Passengers. A Passenger that refuses a file
there (one of a later format, a value of a kind it does not take, a broken file) looks in the source's git history for
the newest copy of it that it reads, and uses that one, saying under Settings' list which day's copy is in use; the
index is followed the same way. A token a Passenger does not know is still passed over, never a reason to look back.

A GitHub repository's history is fetched into Passenger's cache with its commits and trees alone, each copy's bytes only
as it is read, and the walk is kept for the main branch's commit, so a later refresh fetches only new commits. A folder in
a git checkout reads its own history. A web address has none: a file there that Passenger refuses stays refused. No
program of the repository runs as its history is read (no hook, filter or fsmonitor). Passenger needs git for it; without
git, the refusal says so.

## A theme chosen is kept

A theme or scheme you choose is kept as its file was read, under Passenger's state folder in `themes/` (a folder for each
source, then one for each theme), so it draws at every start and offline without its source. Passenger takes a newer
copy only when you press Refresh. A theme you chose that is not kept yet (one chosen before Passenger moved its themes
to their repository) is fetched as Passenger starts, said in the status bar while it comes; Passenger's own theme shows
until then, and one that cannot be fetched is said, never dropped from your settings.

## Passenger's themes

Passenger carries its own theme, `Tokens.axaml`, and beside it two in its built-in source
(`src/Passenger.App/Theme/BuiltIn`): Cubicle, square, dense and calm, its panels apart in a cool blue frame, with a menu
bar, a toolbar in a row of its own, its own default layout and a smaller code size, to show what a theme can set; and High Contrast, every word at WCAG AAA's 7:1 on what it is read
on, marks and edges at 4.5:1 and stronger rules, comments in italics, which Passenger shows in the chosen theme's place,
dark or light as the system is, while the system asks for high contrast (a Windows contrast theme, macOS's Increase
contrast, GNOME's High Contrast) and Settings | Accessibility | Use High Contrast while the system asks for it is on;
Settings | Accessibility | Colors of states lays a color-blind safe palette (blue, orange, vermilion and purple, after Okabe
and Ito) over any theme for tests' results, changes and signatures, worked out from its grounds to read as its own do. Harbour, the ten generated themes and the Reef code color scheme live in
Passenger's themes repository, whose copy the tests carry in `tests/Passenger.Tests/Themes`. Harbour.json and Reef.json
are written by hand; Cubicle, High Contrast and the ten are written by `tools/themes.py` from its palettes (`just themes
FOLDER`, the ten into a checkout of the repository or the tests' copy, the two into the built-in source), so change a palette there rather
than its file. The same recipe draws the repository's pictures (`tools/theme-pictures.py`, into its `pictures/`) from plain
geometry and seeded randomness, and three of the ten, Nocturne, Slate and Nightjar, are laid over VS Code themes by their
Open VSX ids (Dracula Theme, One Dark Pro and Night Owl), giving their shapes, fonts, pictures and layouts over the base's
colors; the tests lay those over their own small VS Code theme, Lantern, as they cannot reach Open VSX.

Each color in `Tokens.axaml` says what it is read on: `read:Text` the grounds its words stand on, `read:Mark` those an
icon, a focus ring or the caret does, and `read:Edge` those a field's or a check box's edge stands between, or `read:None`
why it needs none (what cannot be used now, a color a program in the terminal asks for). Passenger's own themes are held
to WCAG 2.2 AA on those grounds, text at 4.5:1 and marks and edges at 3:1, High Contrast's text to AAA's 7:1, and
`themes.py` writes its themes to them.
