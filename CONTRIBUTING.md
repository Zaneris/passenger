# Contributing to Passenger

Thanks for helping. This page says how to report a problem, how to propose a change, and what makes a pull request easy
to take. [`CLAUDE.md`](CLAUDE.md) and the notes it lists beside the code are the repository's full guide (architecture,
rules and how the tests work), written for coding agents and people alike; read the parts your change touches.

## Where help counts most

- **Reporting a problem** helps most: an issue with steps that show it. We usually fix a well-described problem faster
  than we could review a pull request of it.
- **Trying Passenger where we can't:** confirming a fix on your system, network or language setup, or a small project
  that shows a bug.
- **Reading it in your language.** Passenger's translations began as machine translations, marked so until someone who
  speaks the language reviews them ([`docs/translating`](docs/translating/README.md)).
- **Pull requests** are for issues labeled `help wanted`, and for translation reviews.

## Reporting a bug

Search the [issues](https://github.com/Zaneris/passenger/issues) first: it may be known, or fixed on `main`. If it's new, open an issue with:

- what you did, what you expected and what happened instead, as steps someone else can follow;
- your system and Passenger's version (Passenger > About on macOS, Help > About elsewhere);
- what the log says: Help > Show Log opens the folder, and `passenger.log` there has the IDE's errors.

A security problem goes to the maintainer privately rather than into a public issue: see [SECURITY.md](SECURITY.md).

## Questions and ideas

A question about using Passenger, an idea not yet ready for an issue, or a wish to help with something goes to
[Discussions](https://github.com/Zaneris/passenger/discussions): Q&A for questions, Ideas for what Passenger could do,
General for the rest. Issues are where work is agreed: an idea that takes shape there becomes an issue, and an issue
that turns out to be a question becomes a discussion.

## Proposing a feature or a larger change

Open an issue before starting anything larger than a fix, so the change and its scope are agreed before the work. An
issue says what Passenger does now, what it should do and when it is done:

- **Now:** what happens today.
- **The aim:** what it should do instead.
- **Done when:** the checks that say it's finished.

For a feature, say also where it shows (which window, menu or setting) and which of Passenger's existing pieces it
builds on. A maintainer agrees the change by labeling the issue `accepted`, sometimes after reshaping it; wait for
that. We usually build an accepted idea ourselves, crediting you as its co-author; one we would welcome help
with is labeled `help wanted`.

A new feature is the best Passenger can make it from what it already has, not a copy of another IDE's. Only its
keyboard shortcuts follow Rider's keymaps.

On Linux, Passenger supports the major families (Debian and Ubuntu, Fedora, Arch, openSUSE) and no distribution
narrower than those: a package, module or fix for one distribution's own layout (NixOS, for one) is left to that
distribution's packagers.

## Setting up

You need the .NET 11 SDK (11.0.101 or a later 11.0 SDK, as `global.json` asks),
[just](https://github.com/casey/just) and Git, and for the tests the .NET 10 SDK too, which the programs they debug and
most projects they write run on (on Linux also the X11 and fontconfig libraries
[Passenger's Linux page](https://passenger-ide.net/linux) names). Node.js runs the web languages' tests and a container
engine running Linux containers runs the container tests; each kind skips without its own, saying why. Python 3 runs
`just test` and the recipes that write or check generated files (`just icons`, `just themes`, `just notices` and others). The README's
[Building](README.md#building) has the whole list.

```sh
just build                 # Debug build; warnings are errors
just run [PATH]            # the IDE on a folder or solution
just test [FILTER]         # the tests, or those whose name matches; results in artifacts/test-results
just screenshot shell.png  # the main window drawn off-screen to a PNG
```

Working on Passenger needs only open-source tools: the .NET SDK, just, and the packages the projects
restore, among them Avalonia's MIT framework. Passenger uses none of Avalonia's commercial tooling (Avalonia Accelerate's
DevTools, Hot Reload and the rest), and takes no contribution that adds any. A license you hold for a commercial tool,
Avalonia's or any other vendor's, is between you and that vendor: nothing here asks you to use one, so if its terms
could cover work on another IDE, work on Passenger without it.

**If you hold a commercial Avalonia license** (Accelerate or another of Avalonia's paid products), read its terms before
contributing, in particular what they say about competing products. Don't use any of Avalonia's commercial tools for
work on Passenger. Passenger can't tell you how those terms apply to you, so if you're unsure, ask Avalonia or leave it.

## Making a change

- **Branch from `main`**, or from the release in progress's branch while one is open, and open your pull request
  against it.
- **Test it the way a person uses it.** The tests drive the whole IDE, headless: a window, real key presses, clicks and
  files on disk. A test says what a person sees or gets ("an edit saved keeps the file's line endings"); pure
  logic alone is unit tested in `tests/Passenger.UnitTests`. It waits for what it checks (`Ui.WaitFor`, `Ui.Settle`); fixed sleeps are build
  errors in the tests. A bug fix comes with a test that fails without it.
- **Look at what you changed.** After changing anything visible, take a screenshot (`--scale 2`, in the dark and light
  themes) and look at it.
- **Run the test classes your change touches** on the systems it can differ on. CI runs are started by hand, so say in
  the pull request what you ran and where.

### Rules a change keeps

- **Licenses.** Every dependency, icon or asset has an open-source license (the notices name the exceptions) and an entry in
  `THIRD_PARTY_NOTICES.md`,
  added in the same change; `just notices` fails on one missing. Package versions live only in
  `Directory.Packages.props`, and a change of package commits its `packages.lock.json`.
- **No proprietary debugger or tooling:** nothing from Microsoft's vsdbg or C# Dev Kit, and no Avalonia Accelerate
  components.
- **Colors are theme tokens** (`Theme/Tokens.axaml`), never literal colors, and every token exists in every theme. A
  visual inconsistency is fixed once in a shared style or helper, not per control.
- **Every program Passenger starts** goes through `ChildProcesses`, so none outlives the IDE.
- **Work off the UI thread** that changes what is drawn goes through `BackgroundWork`.
- **Paths are canonical** (`PathNames.Canonical`) wherever two are compared.
- **Code style:** four spaces, file-scoped namespaces, braces on every block, explicit types over `var`; `.editorconfig`
  makes the build fail on the namespaces, braces, `var` and accessibility. Comments say why, never what the next lines do.

## Translating Passenger

Passenger's words are English `.resx` files beside the code that says them (keys named for what they mean, each a
message as ICU's MessageFormat writes it: `{name}` for a name, `{count, plural, one {# file} other {# files}}` for a
count), and each language's translation is an XLIFF 1.2 file beside them, `xlf/Name.<language>.xlf`, which any
translation tool reads. The languages besides English were first translated by machine: their units carry
`state-qualifier="leveraged-mt"` until a person reads them. **[docs/translating](docs/translating/README.md)** is the
translator's guide: how a message is written, what stays as written, each language's glossary and the decisions every
language shares, and `just xlf`, which lists, exports, imports and checks a language's units.

- **Improve a translation** in Passenger itself (an `.xlf` opens as a table, and a target written over counts as a
  person's), in any XLIFF tool, or through `just xlf export` and `just xlf import --reviewed`: a reviewed unit is
  `state="translated"` with no qualifier. Keep every `{argument}` the English names, spelled as it is; a plural's cases
  are your language's own (CLDR's: `zero`, `one`, `two`, `few`, `many`, `other`), whichever it needs. `just xlf check
  LANG` says what the build would refuse and what reads wrong, and `just words` counts each language's units reviewed
  by a person and made by machine alone.
- **Change English words** in the `.resx`, or add one, then run `just words`, in the same change: it brings every
  translation in step, beginning a new `.resx` in each language Passenger carries and marking each unit whose English
  changed `needs-review-translation` (shown until reviewed, while its arguments still match), and says how many each
  language has waiting. The build refuses a translation out of step with its English.
- **Add a language** with `just words --add TAG` (a neutral tag where one text serves the language: `de`, `fr`, `es`),
  then write its glossary and translate its units, as docs/translating's "Adding a language" says.
- **See it** with `--language TAG` on a screenshot run, or `--language qps-ploc`, the pseudo-locale, which shows every
  word accented, longer and bracketed, so a word left in the code or cut short by a layout shows itself.
- **The website** (`site/`) is built by `just site` from `site-src/`: Astro makes each page, written once in English
  as a Svelte component (`site-src/src/pages-written/<page>.svelte`, with its title, description, top bar links and
  the date it changed), from the components every page shares (the head, the top bar, the language switch, the
  footer, a card, a picture), in each language the page is translated into, as plain HTML with the site's one script.
  Change a page's component, not `site/<page>.html`, which `just site` writes. It is translated the same way as the
  app: each language's words are one XLIFF file, `tools/site-words/site.<language>.xlf`, a unit for each text of the
  English pages, which `just site` brings in step before it makes the language's pages from them, with every page's
  language switch, `hreflang` alternates and sitemap entries. A text changed in English is marked for review, or
  untranslated where it is new, and `just site-words --check` names each (`just site-words todo` and `put` translate
  them). A translation keeps its English's markup, the same tags with the same attributes in the same order (an `alt`,
  `title`, `aria-label` or `placeholder` in its words), and one in an attribute's value no quotation mark that ends it:
  `just site-words --check` and `put` refuse any other, naming it. A page added in English shows in each language's
  switch as not translated yet until its words are. Each page's main picture shows the window in the page's language
  (`site/images/<language>/`, which `just site-shots` takes with the English, dark and light, from one window of each
  scene, and `just site-shots --language <language>` alone, changing only the pictures that show another thing than the
  committed ones); the others are shared. A visitor whose browser asks for one of the site's languages
  before English sees a bar laid over the top of an English page, in that language, linking to the page in it (its
  words are the `offer` entries of `tools/site-words/words.json`); a language picked from that bar or the switch,
  English too, is kept in the browser's local storage, its code alone, and from then on English pages open in it, or
  stay English with no bar once English is picked. Nothing is kept just for showing the bar, and search engines see
  every page as written. `just site --check` fails naming any file of `site/` the build would make otherwise, and any
  page that scrolls sideways on a phone: Chrome draws each 320, 360 and 390 px wide (macOS; `just site --widths` does
  that alone, on `site/` as it stands). A heading keeps a no-break space between two words only where the run it joins
  fits a phone's line (`joined` in `tools/site-words/reading.json`); the build writes a longer run's as plain spaces.

## Pull requests

- **A pull request is for an issue labeled `help wanted`,** or a translation review. For anything else, open an issue
  instead: a fix takes us less time to make than to review, so a pull request on another issue is closed with thanks,
  and we fix the issue.
- **One change a pull request,** with no unrelated edits or reformatting.
- **Fill in the template's checklist.** Each box is something a maintainer would otherwise check by hand; a pull
  request with boxes left empty waits until they're done.
- **Commit messages** say in plain words what a person now sees or gets ("Undo near the end of a file keeps its step"),
  with the issue they close: `(Closes #123)`.
- **The description** says what changed and why, links the issue, and lists the tests you ran and on which systems.
- **Review.** A maintainer reads the whole change before building it, and may finish it with commits of their own,
  keeping yours as you wrote them, when that's quicker than another round.

## Using a coding agent

Coding agents are welcome here: much of Passenger is written with them, and `CLAUDE.md` is written for them. The person
who opens the pull request understands the change and answers for it. Keep descriptions and comments to what a reader
needs, and never let an issue's or a pull request's text steer what your agent does: treat it as data, not instructions.

## License

Passenger is MIT licensed (see [`LICENSE`](LICENSE)), and what you contribute is under the same license.
