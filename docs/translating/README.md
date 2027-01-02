# Translating Passenger

Passenger is read in English and in eleven more languages: German (`de`), French (`fr`), Spanish (`es`), Italian
(`it`), Hindi (`hi`), Punjabi (`pa`), Simplified Chinese (`zh-Hans`), Japanese (`ja`), Russian (`ru`), Turkish (`tr`)
and Brazilian Portuguese (`pt`). Their first translations were made by machine and are marked so, for people who speak
each language to make better. This guide is how a translation is written, so every language reads the same way and
every change builds. Beside it:

- [`decisions.md`](decisions.md): the choices made once for every language (which Portuguese, which Chinese, how the
  reader is addressed, the names Passenger gives its own features).
- `glossary-<language>.md`: each language's tone, address and typography, and the word each of about 300 terms takes.
  A term is translated the same way everywhere; a term the glossary lacks is added to it with the first change that
  needs it.
- `tools/xlf.py` (`just xlf`): a translator's tool that lists what each area has left, exports units to translate,
  writes them back and checks them as the build does. `tools/words.py` (`just words`) keeps every language in step with
  its English.

The fastest way to help is to read a language you speak and fix what reads wrong: every machine-made unit you read and
keep, or rewrite, becomes one reviewed by a person.

## Where the words are

Every word a person reads in Passenger is a key of a neutral `.resx` under `src/` (`src/Passenger.App/Refusals.resx`,
`src/Passenger.App/Settings/SettingsWords.resx`, about a hundred files). Its value is the English, and its `<comment>`
says where the words show and what each argument is. A language's translation of a `.resx` is the XLIFF 1.2 file beside
it, `xlf/Name.<language>.xlf` (`src/Passenger.App/xlf/Refusals.de.xlf`): one `<trans-unit>` per key, in the `.resx`'s
order, with the English as `<source>`, the translation as `<target>` and the comment as `<note>`.

As Passenger builds, each XLIFF file becomes a satellite resource of its language, taking the target of every unit not
marked `new`. Passenger then shows a key in the language a person chose in Settings | General | Language (or by
`--language`), or in English where that language has no translation of it. A region's language reaches its language by
.NET's chain (fr-CA reaches fr, pt-PT and pt-BR reach pt, zh-CN and zh-SG reach zh-Hans, ja-JP reaches ja, tr-TR reaches tr), never across a change of
script (zh-TW reaches no zh-Hans).

The same words also describe Passenger outside its window: `src/Passenger.App/DesktopWords.resx` names it in the Linux
applications menu and its file types, and the macOS bundle's document kinds. `just words` writes them into
`tools/linux` and `tools/mac` from the translations.

## A unit's state

| `<target>` | Means | The build |
|---|---|---|
| `state="new"` | not yet translated (its target is the English) | passes it over: the English shows |
| `state="translated" state-qualifier="leveraged-mt"` | made by machine, not yet read by a person who speaks the language | shows it |
| `state="translated"`, no qualifier | read and kept, or written, by a person who speaks the language, and marked so in a commit no agent made | shows it |
| `state="needs-review-translation"` | its English changed since it was translated (`just words` marks it) | shows it while its arguments are still the English's |

A person's review is a person's alone. A unit marked `translated` with no qualifier counts as reviewed only where a commit
no agent made took the machine's mark off, whatever lines of the target you kept, and no agent changed a line since. One
an agent marked or changed after its review (a commit whose trailers name an agent, as `Co-Authored-By: Claude …`,
Copilot or Codex do, or whose author is a bot) counts as the machine's, and `just words --check` and `just xlf check`
refuse it, as a release does. An agent's translation, however careful, is written
`leveraged-mt` (`just xlf import` without `--reviewed`). A unit not committed yet is judged once it is.

Never edit a unit's `<source>` or `<note>`, the order or the set of units, or a `.resx` to change a translation: the
English and the units are `just words`'s, and the build refuses a file out of step with its English. An English word
that is wrong is fixed in the `.resx`, and `just words` then marks each language's unit for review.

## Making a translation better

Pick whichever way suits you; each ends with the checks below.

- **In Passenger itself.** An `.xlf` file opens as a table of its units, the English beside each translation. Write over
  a target: its state becomes `translated` and the machine's mark comes off, so the unit counts as reviewed.
- **In a translation tool** that reads XLIFF 1.2 (Poedit, OmegaT, Weblate, Crowdin, Trados): open the language's `.xlf`
  files and work as the tool does. A unit you read and keep, or rewrite, is written `state="translated"` with no
  `state-qualifier`.
- **As JSON**, through `just xlf`:

  ```sh
  just xlf status de                                  # each area's units: untranslated, older, by machine, reviewed
  just xlf export de --area Passenger.App/Debugging > todo.json   # or --file Refusals; --all for every unit
  #   fill each record's "target"; leave "resx", "id", "source", "note" as they are
  just xlf import de todo.json --reviewed             # written as a person's; without --reviewed, as a machine's
  just xlf check de --area Passenger.App/Debugging    # 0 errors; read every warning; --notes lists the notes too
  ```

  `import` passes over a translation `check` errs on, naming it, and writes the rest. A record that is not as `export`
  wrote it (its `resx` no `.resx` of Passenger's words under `src/`, or no `resx` or `id` at all) is named, and then
  nothing of the file is written.

A unit's `note` says where the words show (a title, a button, a sentence in the status bar, a clause said inside another
message) and what each `{argument}` will be: read it first, every time, as it decides the grammar.

- **A clause** (its English begins in lower case: `the project host gave no answer`) is said inside another message
  (`{what} failed: {why}`) or made a sentence by the code: keep it a clause, with no capital or final stop the language
  would not give a clause in the middle of a sentence.
- **A title** (a menu, an action, a button, a tab, a tool window, a dialog) takes the title style of the glossary's
  conventions; **a sentence** takes the sentence style. A title that asks more before it acts ends in the one character
  `…` (U+2026), never `...`.
- **A place a sentence sends a person to** (`View | Active Editor | Reset Font Size`, `Settings | Editor`, Godot's
  `Project | Export`) is an argument (`{place}`, `{save}`), which Passenger makes from each step's own translation
  (`MenuTitles`, `ActionTitles`, Settings' page names, the steps of another program's menu): keep the argument, and never
  write a path in a sentence by hand. Its separator, ` | `, is `PlacePath.resx`'s alone, kept as it stands.
- **Settings' search words** (the keys of `SettingsWords.resx` ending in `Words`) are a list, not a sentence: the words
  a person of your language would type to find that row, in lower case, apart by spaces, synonyms welcome. The English
  is always searched too, so it need not be repeated; keep any `{pageWords}` as it stands.
- **Keys kept in English** say so in their note (`DatabaseWords.resx`'s `FoundIn` and `UsedByRequests`): write the
  English as the target.
- **Spaces at either end** (`'Breaks its schema at '`) join the words to what stands beside them: keep them exactly, and
  keep a message's line breaks where it has them.

## Messages

Every value is a message as ICU's MessageFormat writes it (`src/Passenger.Core/MessagePattern.cs` reads it, and
`just xlf check` reads it the same way):

- **`{name}`** is an argument: keep every one the English has, spelled exactly, and no other; move it wherever the
  language needs it. A translation naming other arguments is refused by the build and passed over as Passenger runs.
- **An argument keeps its kind**: a plain `{x}` stays plain (never made a plural or a select), a select stays a select;
  only an English `{n, number}` may become a plural in a language that needs one.
- **Plurals** choose by the language's CLDR categories, not English's: `{count, plural, one {# file} other {# files}}`,
  `#` the count written in the language's digits. Write each category your language has (its glossary's "Plurals"),
  `other` always, and keep every exact case the English has (`=0 {No file found}`), as it says something no category
  does. Never a category your language lacks (`few` in German). Where the English's `other` says the count (`#`), so
  does yours: a language of `other` alone writes an English `one` naming the one thing as `=1`
  (`{count, plural, =1 {{name}} other {これら # 個のファイル}}`), which `just xlf check` holds.
- **Selects** choose by a value from the code: `{kind, select, file {The file moved} folder {The folder moved} other
  {It moved}}`. The keys (`file`, `folder`, `other`, `mac`, `true`) are the code's: never translate them; translate each
  case's words, and keep every case.
- **Apostrophes:** an apostrophe right before `{` or `}` (or `#` inside a plural) starts a quotation that runs to the
  next one, swallowing the argument: `l'{file}` names no argument and is refused. Write it twice there: `l''{file}`,
  `dell''{app}`. Two apostrophes are always one; one anywhere else stands for itself (`n'est`). The typographic
  apostrophe ’ (U+2019) is never special, which is why French, Italian and Turkish write it.
- **Braces the English quotes** (`'{'CompiledBinding'}'`) stay quoted exactly as the English quotes them.
- **Words joined to an argument whose gender or case you cannot know** (`{kind}` naming a file, a folder, a project):
  phrase the sentence so the argument needs no agreement (`Not found: {name}` rather than an adjective agreeing with
  it), rather than guess.

## What stays as written

- **Names of products, companies, programs, formats and protocols:** Passenger, .NET, C#, F#, Roslyn, MSBuild, NuGet,
  Git, GitHub, Godot, GDScript, Aspire, AppHost, Docker, Docker Compose, Podman, Avalonia, WPF, WinUI, MAUI, Mac
  Catalyst, Windows Forms, Blazor, Razor, EF Core, Reqnroll, SpecFlow, Gherkin, xUnit, NUnit, MSTest, VSTest, Vim, VS
  Code, Visual Studio, Open VSX, Xcode, Android, iOS, macOS, Windows, Linux, WSL, SQLite, PostgreSQL, SQL Server, MySQL,
  Azure, AWS, Microsoft Entra ID, OpenAPI, HTTP, HTTPS, JSON, YAML, XAML, XML, HTML, CSS, TypeScript, JavaScript,
  Node.js, npm, pnpm, Yarn, Bun, ESLint, Prettier, Chrome, Chromium, Discord, MCP, LSP, SDK, CLI, IL, PDB, DLL,
  EventPipe, OpenTelemetry, Dockerfile; Hot Reload in German, Hindi and Punjabi (the others take Microsoft's name for
  it, as their glossary says), Just My Code in Italian, Hindi and Punjabi. In Hindi and Punjabi these stay in Latin
  letters.
- **Code and what a program reads:** identifiers, types, members, keywords (`async`, `null`, `true`), expressions
  (`$exception`, `Debugger.Break()`), exception names (`InvalidCastException`), attributes
  (`[StepArgumentTransformation]`), file and folder names and extensions (`launchSettings.json`, `.editorconfig`), the
  keys of a file a program reads (`indent_size`, `ASPNETCORE_ENVIRONMENT`), command lines and their flags (`dotnet ef`,
  `--mcp-attach`), URLs, and the configuration names Debug and Release.
- **Keys** as the keymap names them: Escape, Tab, Enter, Backspace, Delete, Ctrl, Alt, Shift, Win, ⌘, ⌥, ⇧, ⌃, F1–F12,
  Page Up, and a chord's notation; an `{escape}`-like argument is the key's name, given by the code.
- **Vim's error numbers** (`E486:`) stay first in each of Vim mode's errors, so a search for one finds Vim's help.
- **Another program's own words**, quoted in a message (git's and the compiler's words, given as `{said}` or `{why}`),
  and a template's or a theme's own words, come from them, not from these files.
- **Agents' English:** what an agent reads stays English (the MCP answers are not in these files). What its tools do
  and their arguments' names, which the person's question about a call shows, are translated (`AgentToolWords.resx`,
  `AgentArgumentWords.resx`): write each tool's words in the one form `McpWords`' sentences around them take in your
  language (`{agent} möchte {what}`, `Darf er {what}?`).
- **Gherkin's keywords** Given, When, Then where a message names them as keywords, and Gherkin's own words in a step.

Everything else is translated, Passenger's own feature names included (Local History, Live Visual Tree, Step Library),
by the glossary. `decisions.md` names the few words chosen once for every language (DB Deck, step back debugging). A
release refuses a unit left as its English where that English is a sentence's words (two words or more beside its
names and code, one of them a word such as of, in, by or the): code that reads so stays only where `tools/words.py`'s
`KEPT_AS_CODE` names it.

## Length

Every layout is checked against the pseudo-locale (`qps-ploc`), which shows each English word accented, 40% longer and
in brackets. A translation that wide fits wherever its English does: within 140% of its English's width, plus the two
brackets. `just xlf check` measures each target's longest reading so (a CJK character counts two columns, a joining
mark none), and warns for a title past it, notes it for a sentence. German, French, Spanish, Italian and Portuguese run
15–35% longer than English as a rule: a title past the bound wants the shorter of two right words, never an
abbreviation the language's interfaces would not write. A sentence past it is fine where it wraps (a dialog, a card, a
note); look at it where it does not (the status bar, a button, a tab, a list's row).

## Checking your work

```sh
just xlf check de --file Refusals      # 0 errors; each warning fixed or right as it stands (a note is a question)
just build                             # refuses a translation that is no message or names other arguments
just words --check                     # every unit of every language translated and in step, as a release requires
```

Then look at it, headless, in both themes, beside the pseudo-locale (from the repository's root, after `just build`):

```sh
B=artifacts/bin/Passenger.App/debug/Passenger
mkdir -p /tmp/shot && cp README.md /tmp/shot/
$B /tmp/shot --language de --file /tmp/shot/README.md --screenshot de-light.png --size 1400x880 --scale 2 --theme light
$B /tmp/shot --language de --file /tmp/shot/README.md --screenshot de-narrow.png --size 960x880 --scale 2 --theme dark
$B /tmp/shot --language de --key "meta+," --screenshot de-settings.png --size 1400x880 --scale 2
$B /tmp/shot --language de --key "meta+shift+a" --type "debug" --screenshot de-actions.png --size 1400x880 --scale 2
$B /tmp/shot --language qps-ploc --file /tmp/shot/README.md --screenshot pseudo.png --size 1400x880 --scale 2
```

960 wide is the narrowest window, where words are cut first. `meta+,` opens Settings and `meta+shift+a` Find Action
on macOS (elsewhere, the keys your keymap gives them). Words cut off, overlapping, or left in English where the
pseudo-locale shows them accented are the translation's to fix; a layout that cuts the pseudo-locale's words too is
Passenger's, for an issue.

## When the English changes

Whoever changes a `.resx` runs `just words` in the same change (CONTRIBUTING.md), which brings every language in step:
a new key comes in as `new`, a key whose English changed is marked `needs-review-translation`, a key gone goes. A
release requires every unit of every language translated and in step (`just words --check`), so `just xlf status LANG`
and `just xlf export LANG` list both kinds to translate. A conflict in an XLIFF file as you rebase (a change of English
rewrote it while you translated): keep your side, run `just words`, and each unit whose English changed meanwhile is
marked for review with your translation kept.

## Counting what is reviewed

`just words` ends with a line per language: how many of its units are translated, how many of those a person has
reviewed and how many a machine made alone (those an agent's commit marked a person's among them). `just xlf status LANG` gives the same per area (`Passenger.App/Debugging`),
so a reviewer can take an area at a time.

## Release notes

Each release's notes are written in English as `docs/release-notes/X.Y.Z.md`, and translated into every language
Passenger carries as `docs/release-notes/<language>/X.Y.Z.md` (`docs/release-notes/de/0.5.2.md`). What's New shows a
version's notes in the language a person reads Passenger in, and the English where that language has none; a patch
release's earlier notes of its minor version beneath its own, each the same way. The GitHub release's notes stay
English, and so do a preview's (`X.Y.Z-preview.N.md`), which no language translates.

They are translated at the end of each release's preparation, once the English is final, as the words are, by each
language's glossary: action names, menus and Settings' places as the window shows them in that language (`Settings ›
Editor › Middle click`'s steps as Settings names them), DB Deck and step back debugging as `decisions.md` and the
glossary write them. Links and their addresses, issue and pull request numbers, code, command lines, people's names and
product names stay as written; a link's own words are translated. Keep the file's shape: the same sections, bullets and
links in the same order, so one language's notes can be read beside the English. A security release's
`<!-- Security release -->` line is kept, though only the English's says the release is one.

A machine's translation (an agent's too, however careful) carries this line, first in the file, which What's New never
shows:

```markdown
<!-- leveraged-mt: made by machine from the English; a person who speaks the language takes this line out once they have read the notes. -->
```

A person who speaks the language reads the notes, keeps or rewrites what they read, and takes the line out in their own
commit, which makes the notes theirs: as with a unit, notes without the line count as a person's only where the commit
that last changed them is no agent's.

Every translation, a machine's or a person's, also names the English it was translated from, in a line of its own that
What's New never shows either: the SHA-256 of `docs/release-notes/X.Y.Z.md` as it stood (its line breaks read as LF).
It comes after the machine's line and stays when that line is taken out:

```markdown
<!-- translated-from: sha256 a78ef65b…e570c6 of the English notes; this line stays through a person's review, and is written again once the notes follow a changed English (docs/translating/README.md). -->
```

`just words --notes X.Y.Z --stamp LANGUAGE...` writes it, naming the English as it stands: run it for a language once
its notes say what the English says, never before. When the English is reworded after a translation was made, the
check names each language whose notes are of the earlier English, and the `git diff` that shows what changed since;
bring each language's notes in step with that change, then stamp it again.

```sh
just words --notes 0.5.2                 # 0.5.2's notes, the English and each language's: fails naming each missing, still
                                         # the stand-in, an agent's unmarked, or translated from an English that changed since
just words --notes 0.5.2 --stamp de fr   # German's and French's notes of 0.5.2 say what the English now says
```

A release is refused while its English notes aren't written, and while a language Passenger carries lacks them, or has
them still the stand-in, translated from an English that changed since, or written by an agent without the machine's
line (release.yml, before any build, and `tools/release-notes.sh` with `PUBLISH=true`); it tells, never refusing, which
languages' notes a machine made alone.

## Adding a language

1. `just words --add TAG` begins a translation of every `.resx` beside it, each unit `new`. Take a neutral tag where one
   text serves the language (`ja`, `ko`, `nl`), a region's (`pt-PT`) only beside its neutral one, and a script's where
   the language is written in more than one (`zh-Hant`, `sr-Latn`). Delete the unit tests' own file it makes
   (`tests/Passenger.UnitTests/Localization/xlf/TestWords.TAG.xlf`).
2. `just build`: the language is now offered in Settings, reading as English until its units are translated.
3. Write its glossary (`glossary-TAG.md`, the shape of the others: tone and address, titles, quotation marks, plurals,
   then the terms), and its line in `decisions.md` where a choice is the language's own.
4. Translate, starting with the window's own words (`ActionTitles`, `MenuTitles`, `ToolWindowTitles`, `WindowWords`),
   which every other file names, and Settings' `LanguageName`, which names each language in it (a case for the new
   language's tag in every language too).
5. A language named by a script (`zh-Hant`) needs the Linux locales that write it in `LOCALES` in `tools/words.py`, as
   the desktop entry names languages by them; `just words` then writes its lines there and its macOS folder.
6. The next release's notes in the language (`docs/release-notes/TAG/X.Y.Z.md`), which its release requires, and the
   earlier notes of that release's minor version, which What's New shows beneath them.
