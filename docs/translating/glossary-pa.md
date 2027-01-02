# Glossary: Punjabi (Gurmukhi) (pa)

Passenger's words in ਪੰਜਾਬੀ: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**The file is `pa`**, Punjabi in Gurmukhi: .NET's chain takes pa-IN and pa-Guru to it, and Shahmukhi (pa-Arab, Pakistan)
never reaches it.

**Address: ਤੁਸੀਂ**, with its polite imperative in titles and buttons (*ਖੋਲ੍ਹੋ*, *ਸੁਰੱਖਿਅਤ ਕਰੋ*, *ਮਿਟਾਓ*, *ਚਲਾਓ*),
as Microsoft's Punjabi does; never ਤੂੰ.

**Script and loanwords:** Gurmukhi throughout. A developer's term that Punjabi developers say in English is written in
Gurmukhi as they say it (*ਫ਼ਾਈਲ*, *ਡੀਬੱਗ*, *ਕਮਿਟ*, *ਬ੍ਰੇਕਪੁਆਇੰਟ*: the `translit` rows); a general word takes Microsoft's
Punjabi (*ਸੁਰੱਖਿਅਤ ਕਰੋ*, *ਗਲਤੀ*, *ਚਿਤਾਵਨੀ*, *ਸੈਟਿੰਗਾਂ*). Microsoft's Punjabi terminology is thin for developer
words; where it gives a word no developer would know, the English word in Gurmukhi is used. Product names, code, file
names, acronyms and keys stay in Latin letters. Use the pairin bindi where the English sound needs it (ਫ਼, ਜ਼).

**Punctuation:** a sentence ends with the danda । ; `?`, `!`, `:` and `,` as in English. Quotation marks “…”.

**Word order** is the language's own (subject, object, verb): an `{argument}` moves where Punjabi puts it, with its
postposition after it. Where an argument's gender would change a verb, prefer a phrasing that needs none.

**Plurals:** `one`, `other` (CLDR): `one` is 0 and 1, `other` the rest.

## Using this glossary

- A term here is the translation, wherever the English says it, in every file: the eleven languages each read one way.
  The English column is how Passenger says it; the note says what it is in Passenger where the word alone could mislead.
- **Keep** says `keep` for a word written exactly as in English (Latin letters, its own capitals), `translit` (Hindi,
  Punjabi) for the English word written in the language's script, as the language's developers say it.
- Names of products, programs, formats and code are never translated (README.md, "What stays as written"), and are not
  listed here.
- A term that is missing: choose it by the same sources and rules (Microsoft's terminology for Visual Studio first,
  then what the language's developers say), and add it under "Added while translating" at the end of this file, with
  the file and key where it first appears, in the change that first uses it, so every translation after uses it too.
- Plural forms, quotation marks and spacing follow the conventions above; a title (a menu, an action, a tool window, a
  button) follows the title style above, a sentence the sentence style.

## Terms (302)


### Solutions and projects

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| solution | ਸੋਲਿਊਸ਼ਨ | translit | a .sln or .slnx and the projects it lists |
| project | ਪ੍ਰੋਜੈਕਟ | translit | a .csproj or other project file |
| solution folder | ਸੋਲਿਊਸ਼ਨ ਫੋਲਡਰ | translit | a folder inside a solution |
| open folder | ਖੁੱਲ੍ਹਾ ਫੋਲਡਰ |  | the folder the window has open |
| file | ਫ਼ਾਈਲ | translit |  |
| folder | ਫੋਲਡਰ | translit |  |
| path | ਰਸਤਾ |  | a file's place on disk |
| item | ਆਈਟਮ | translit | a file a project includes (New Item) |
| reference | ਸੰਦਰਭ |  | a project's, package's or assembly's |
| target framework | ਟਾਰਗੈੱਟ ਫ੍ਰੇਮਵਰਕ | translit | net10.0 and the like |
| template | ਟੈਮਪਲੇਟ | translit | a project or item template |
| workload | ਵਰਕਲੋਡ | translit | a .NET workload (Android, iOS) |
| SDK | SDK | keep | the .NET SDK |
| runtime | ਰਨਟਾਈਮ | translit | the .NET runtime |

### Build and run

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| build | ਬਿਲਡ | translit | noun; and the verb (Build Solution) |
| rebuild | ਰੀਬਿਲਡ ਕਰੋ | translit | Rebuild Solution |
| clean | ਸਾਫ਼ ਕਰੋ |  | Clean Solution |
| run | ਚਲਾਓ; ਰਨ (window) | translit | the verb; the Run window takes the noun |
| run configuration | ਰਨ ਕੌਨਫਿਗਰੇਸ਼ਨ | translit | what Run and Debug start |
| launch profile | ਲਾਂਚ ਪ੍ਰੋਫਾਈਲ | translit | launchSettings.json's profiles |
| startup project | ਸਟਾਰਟਅੱਪ ਪ੍ਰੋਜੈਕਟ | translit |  |
| build configuration | ਬਿਲਡ ਕੌਨਫਿਗਰੇਸ਼ਨ | translit | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | ਪ੍ਰਕਾਸ਼ਿਤ ਕਰੋ |  |  |
| deploy | ਡਿਪਲੌਏ ਕਰੋ | translit |  |
| output | ਆਉਟਪੁੱਟ | translit | a build's or a program's |
| console | ਕੰਸੋਲ | translit |  |
| terminal | ਟਰਮੀਨਲ | translit | also the Terminal window |
| process | ਪ੍ਰਕਿਰਿਆ |  | a running program's |
| program | ਪ੍ਰੋਗਰਾਮ | translit |  |
| app | ਐਪ | translit |  |
| environment variable | ਇਨਵਾਇਰਨਮੈਂਟ ਵੇਰੀਏਬਲ | translit |  |
| device | ਡਿਵਾਈਸ | translit | a phone, tablet or this machine |
| emulator | ਇਮੂਲੇਟਰ | translit | Android's |
| simulator | ਸਿਮੂਲੇਟਰ | translit | an iOS simulator |

### Debugging

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| debug | ਡੀਬੱਗ ਕਰੋ; ਡੀਬੱਗ (window) | translit | the verb; the Debug window |
| debugger | ਡੀਬੱਗਰ | translit |  |
| breakpoint | ਬ੍ਰੇਕਪੁਆਇੰਟ | translit |  |
| method breakpoint | ਮੈਥਡ ਬ੍ਰੇਕਪੁਆਇੰਟ | translit |  |
| data breakpoint | ਡਾਟਾ ਬ੍ਰੇਕਪੁਆਇੰਟ | translit | breaks when a value changes |
| condition | ਸ਼ਰਤ |  | a breakpoint's |
| tracepoint | ਟ੍ਰੇਸਪੁਆਇੰਟ | translit | a breakpoint that logs a message |
| exception | ਅਪਵਾਦ |  |  |
| exception settings | ਅਪਵਾਦ ਸੈਟਿੰਗਾਂ |  |  |
| watch | ਵਾਚ | translit | an expression watched while paused |
| evaluate expression | ਐਕਸਪ੍ਰੈਸ਼ਨ ਦਾ ਮੁਲਾਂਕਣ ਕਰੋ | translit |  |
| expression | ਐਕਸਪ੍ਰੈਸ਼ਨ | translit |  |
| value | ਮੁੱਲ |  |  |
| variable | ਵੇਰੀਏਬਲ | translit |  |
| local variable | ਲੋਕਲ ਵੇਰੀਏਬਲ | translit | also the Locals |
| call stack | ਕਾਲ ਸਟੈਕ | translit | the Frames |
| frame (stack) | ਫਰੇਮ | translit | a stack frame |
| thread | ਥ੍ਰੈੱਡ | translit |  |
| step over | ਸਟੈੱਪ ਓਵਰ | translit |  |
| step into | ਸਟੈੱਪ ਇਨਟੂ | translit |  |
| step out | ਸਟੈੱਪ ਆਊਟ | translit |  |
| smart step into | ਸਮਾਰਟ ਸਟੈੱਪ ਇਨਟੂ | translit | chooses which call to step into |
| run to cursor | ਕਰਸਰ ਤੱਕ ਚਲਾਓ | translit |  |
| set next statement | ਅਗਲੀ ਸਟੇਟਮੈਂਟ ਸੈੱਟ ਕਰੋ | translit |  |
| Just My Code | Just My Code | keep |  |
| attach to process | ਪ੍ਰੋਸੈੱਸ ਨਾਲ ਅਟੈਚ ਕਰੋ | translit |  |
| detach | ਡਿਟੈਚ ਕਰੋ | translit |  |
| pause | ਵਿਰਾਮ ਦਿਓ |  | Pause Program |
| resume | ਮੁੜ ਸ਼ੁਰੂ ਕਰੋ |  | Resume Program |
| stop | ਰੋਕੋ |  |  |
| restart | ਮੁੜ-ਚਾਲੂ ਕਰੋ |  |  |
| Hot Reload | Hot Reload | keep | applies code changes to a running app |
| Step Back | ਸਟੈੱਪ ਬੈਕ | translit | goes back to a recorded moment |
| Step Forward | ਸਟੈੱਪ ਫਾਰਵਰਡ | translit |  |
| Record Calls | ਕਾਲਾਂ ਰਿਕਾਰਡ ਕਰੋ |  | turns step back debugging's recording on |
| step back debugging | ਸਟੈੱਪ ਬੈਕ ਡੀਬੱਗਿੰਗ | translit | the feature's name; never historical debugging |
| decompile | ਡੀਕੰਪਾਈਲ ਕਰੋ | translit |  |
| Compiled Code | ਕੰਪਾਈਲ ਕੀਤਾ ਕੋਡ | translit | tool window: IL and decompiled C# |
| module | ਮੋਡੀਊਲ | translit | a loaded assembly (Modules) |
| symbol | ਸਿੰਬਲ | translit | a code symbol; debug symbols |
| Live Visual Tree | ਲਾਈਵ ਵਿਜ਼ੂਅਲ ਟ੍ਰੀ | translit | tool window: a running app's elements |
| Select Element | ਐਲੀਮੈਂਟ ਚੁਣੋ | translit | picks an element in the running app |
| inspector | ਇੰਸਪੈਕਟਰ | translit | Passenger's part inside a running app |

### Code

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| code | ਕੋਡ | translit |  |
| refactor | ਰੀਫੈਕਟਰ ਕਰੋ | translit | Refactor This… |
| rename | ਨਾਂ ਬਦਲੋ |  |  |
| extract method | ਮੈਥਡ ਐਕਸਟ੍ਰੈਕਟ ਕਰੋ | translit |  |
| inline | ਇਨਲਾਈਨ ਕਰੋ | translit |  |
| change signature | ਸਿਗਨੇਚਰ ਬਦਲੋ | translit |  |
| safe delete | ਸੁਰੱਖਿਅਤ ਮਿਟਾਓ |  | the action's title within its menu width; ਢੰਗ ਨਾਲ adds nothing a reader needs |
| move | ਭੇਜੋ |  | Move… (a type, a file) |
| pull members up / push members down | ਮੈਂਬਰ ਉੱਪਰ ਭੇਜੋ / ਹੇਠਾਂ ਭੇਜੋ | translit |  |
| optimize imports | ਇੰਪੋਰਟ ਔਪਟੀਮਾਈਜ਼ ਕਰੋ | translit | removes and sorts the usings |
| code cleanup | ਕੋਡ ਕਲੀਨਅੱਪ | translit |  |
| reformat code | ਕੋਡ ਮੁੜ ਫਾਰਮੈਟ ਕਰੋ | translit |  |
| fixes and refactorings | ਫਿਕਸ ਅਤੇ ਰੀਫੈਕਟਰਿੰਗ | translit | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | ਬਲਬ | translit | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | ਕੋਡ ਕੰਪਲੀਸ਼ਨ | translit | the code completion list |
| parameter info | ਪੈਰਾਮੀਟਰ ਜਾਣਕਾਰੀ | translit |  |
| go to declaration | ਡਿਕਲੇਰੇਸ਼ਨ 'ਤੇ ਜਾਓ | translit |  |
| find usages | ਵਰਤੋਂ ਲੱਭੋ |  |  |
| usage | ਵਰਤੋਂ |  |  |
| hierarchy | ਦਰਜਾਬੰਦੀ |  | Call Hierarchy, Type Hierarchy |
| declaration | ਡਿਕਲੇਰੇਸ਼ਨ | translit |  |
| definition | ਪਰਿਭਾਸ਼ਾ |  |  |
| implementation | ਇੰਪਲੀਮੈਂਟੇਸ਼ਨ | translit |  |
| namespace | ਨੇਮਸਪੇਸ | translit |  |
| type | ਟਾਈਪ | translit | a code type (class, struct) |
| class | ਕਲਾਸ | translit |  |
| interface | ਇੰਟਰਫੇਸ | translit |  |
| struct | struct | keep |  |
| enum | ਇਨਮ | translit |  |
| member | ਸਦੱਸ |  |  |
| method | ਮੈਥਡ | translit |  |
| function | ਫੰਕਸ਼ਨ | translit |  |
| property | ਪ੍ਰਾਪਰਟੀ | translit |  |
| field | ਫੀਲਡ | translit |  |
| event | ਇਵੈਂਟ | translit |  |
| parameter | ਪੈਰਾਮੀਟਰ | translit |  |
| argument | ਆਰਗੂਮੈਂਟ | translit |  |
| attribute | ਐਟਰੀਬਿਊਟ | translit | a C# attribute; an XML attribute is the language's own word for one |
| keyword | ਕੀਵਰਡ | translit |  |
| statement | ਸਟੇਟਮੈਂਟ | translit |  |
| generated code | ਜਨਰੇਟ ਕੀਤਾ ਕੋਡ | translit |  |
| source generator | ਸੋਰਸ ਜਨਰੇਟਰ | translit |  |
| analyzer | ਐਨਾਲਾਈਜ਼ਰ | translit |  |
| language server | ਲੈਂਗੂਏਜ ਸਰਵਰ | translit |  |
| error | ਗਲਤੀ |  |  |
| warning | ਚਿਤਾਵਨੀ |  |  |
| Problems | ਸਮੱਸਿਆਵਾਂ |  | tool window |
| solution-wide analysis | ਪੂਰੇ ਸੋਲਿਊਸ਼ਨ ਦਾ ਵਿਸ਼ਲੇਸ਼ਣ | translit |  |
| code clones | ਕੋਡ ਕਲੋਨ | translit | Find Code Clones |
| Dependency Map | ਡਿਪੈਂਡੈਂਸੀ ਮੈਪ | translit | tool window |

### The editor

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| editor | ਐਡੀਟਰ | translit |  |
| tab | ਟੈਬ | translit | an editor's tab |
| split | ਸਪਲਿਟ ਕਰੋ | translit | Split Right, Unsplit |
| caret | ਕਰਸਰ | translit | the text cursor |
| selection | ਚੋਣ |  |  |
| line | ਲਾਈਨ |  | a line of text |
| column | ਕਾਲਮ | translit | a column of text or of a table |
| line break | ਲਾਈਨ ਬ੍ਰੇਕ | translit |  |
| indent | ਇੰਡੈਂਟ | translit | indentation |
| whitespace | ਵ੍ਹਾਈਟਸਪੇਸ | translit | Show Whitespaces |
| soft wrap | ਸਾਫਟ ਰੈਪ | translit |  |
| collapse, expand | ਸਮੇਟੋ, ਫੈਲਾਓ |  | folding |
| bookmark | ਬੁੱਕਮਾਰਕ | translit |  |
| gutter | ਗਟਰ | translit | the editor's margin of marks |
| encoding | ਐਨਕੋਡਿੰਗ | translit | a file's |
| undo, redo | ਪਹਿਲੇ ਵਰਗਾ ਕਰੋ, ਦੁਬਾਰਾ ਕਰੋ |  |  |
| copy, paste, cut | ਕਾਪੀ ਕਰੋ, ਚਿਪਕਾਓ, ਕੱਟੋ |  |  |
| save, save all | ਸੁਰੱਖਿਅਤ ਕਰੋ, ਸਾਰੇ ਸੁਰੱਖਿਅਤ ਕਰੋ |  |  |
| open, close | ਖੋਲ੍ਹੋ, ਬੰਦ ਕਰੋ |  |  |
| reload | ਰੀਲੋਡ ਕਰੋ | translit |  |
| delete | ਮਿਟਾਓ |  | a file, a row: gone |
| remove | ਹਟਾਓ |  | from a list or a project: kept elsewhere |
| add | ਜੋੜੋ |  |  |
| new | ਨਵਾਂ |  | New File, New Project |
| duplicate | ਡੁਪਲੀਕੇਟ ਕਰੋ | translit |  |
| comment | ਟਿੱਪਣੀ |  | a code comment |
| find, replace | ਲੱਭੋ, ਬਦਲੋ |  |  |
| find in files | ਫ਼ਾਈਲਾਂ ਵਿੱਚ ਲੱਭੋ |  |  |
| find action | ਐਕਸ਼ਨ ਲੱਭੋ | translit |  |
| go to | … 'ਤੇ ਜਾਓ |  | Go to File, Go to Line, Go to Symbol |
| navigate | ਨੈਵੀਗੇਟ | translit | the menu |
| preview | ਪੂਰਵਦਰਸ਼ਨ |  | XAML, Markdown, HTML preview |
| designer | ਡਿਜ਼ਾਈਨਰ | translit | View Designer |
| Toolbox | ਟੂਲਬਾਕਸ | translit | tool window |
| control | ਕੰਟਰੋਲ | translit | a UI control |
| element | ਐਲੀਮੈਂਟ | translit | a XAML or UI element |
| binding | ਬਾਈਂਡਿੰਗ | translit | a data binding |
| read-only | ਸਿਰਫ਼-ਪੜ੍ਹਨਯੋਗ |  |  |

### The window

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| tool window | ਟੂਲ ਵਿੰਡੋ | translit |  |
| Explorer | ਐਕਸਪਲੋਰਰ | translit | tool window: the folder's and solution's files |
| Structure | ਢਾਂਚਾ |  | tool window: the file's outline |
| stripe | ਪੱਟੀ |  | the bars of tool window buttons down the window's sides |
| layout | ਲੇਆਉਟ | translit |  |
| dock, float, pin | ਡੌਕ ਕਰੋ, ਫਲੋਟ ਕਰੋ, ਪਿੰਨ ਕਰੋ | translit |  |
| toolbar | ਟੂਲਬਾਰ | translit |  |
| title bar | ਸਿਰਲੇਖ ਬਾਰ |  |  |
| status bar | ਸਥਿਤੀ ਪੱਟੀ |  |  |
| menu | ਮੀਨੂ | translit |  |
| context menu | ਪ੍ਰਸੰਗਿਕ ਮੀਨੂ |  |  |
| dialog | ਡਾਇਲਾਗ ਬਾਕਸ | translit |  |
| window | ਵਿੰਡੋ | translit |  |
| action | ਐਕਸ਼ਨ | translit | an IDE command |
| shortcut | ਸ਼ਾਰਟਕੱਟ | translit | a key that runs an action |
| keymap | ਕੀਮੈਪ | translit |  |
| Welcome | ਜੀ ਆਇਆਂ ਨੂੰ |  | the start page |
| recent | ਹਾਲੀਆ |  | Recent Files, Recent Solutions |
| What's New | ਨਵਾਂ ਕੀ ਹੈ |  |  |
| update | ਅੱਪਡੇਟ | translit | Passenger's own update |
| Restart to Update | ਅੱਪਡੇਟ ਕਰਨ ਲਈ ਮੁੜ-ਚਾਲੂ ਕਰੋ |  |  |
| download | ਡਾਊਨਲੋਡ ਕਰੋ | translit |  |
| install, uninstall | ਇੰਸਟਾਲ ਕਰੋ, ਅਣਇੰਸਟਾਲ ਕਰੋ | translit |  |
| sign in | ਸਾਈਨ ਇਨ ਕਰੋ | translit |  |
| password | ਪਾਸਵਰਡ | translit |  |
| browser | ਬ੍ਰਾਊਜ਼ਰ | translit |  |

### Settings and the look

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| Settings | ਸੈਟਿੰਗਾਂ | translit | the dialog, and its pages |
| setting, option | ਸੈਟਿੰਗ, ਵਿਕਲਪ | translit | a row of Settings |
| Apply, Cancel, OK | ਲਾਗੂ ਕਰੋ, ਰੱਦ ਕਰੋ, ਠੀਕ ਹੈ |  | a dialog's buttons |
| Appearance | ਦਿੱਖ |  | Settings page |
| theme | ਥੀਮ | translit |  |
| dark, light | ਡਾਰਕ, ਲਾਈਟ | translit | a theme's variant |
| color scheme | ਕਲਰ ਸਕੀਮ | translit | the code's colors |
| icon theme | ਆਈਕਨ ਥੀਮ | translit |  |
| font, font size | ਫੌਂਟ, ਫੌਂਟ ਆਕਾਰ | translit |  |
| display scale | ਡਿਸਪਲੇ ਸਕੇਲ | translit |  |
| high contrast | ਉੱਚ ਕੰਟ੍ਰਾਸਟ |  |  |
| language | ਭਾਸ਼ਾ |  | the language a person reads (Settings \| General \| Language) |
| programming language | ਪ੍ਰੋਗਰਾਮਿੰਗ ਭਾਸ਼ਾ | translit | C#, XAML, GDScript |
| system | ਸਿਸਟਮ | translit | as in "System follows your system's languages" |

### Trust and agents

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| trusted folder | ਭਰੋਸੇਯੋਗ ਫੋਲਡਰ |  |  |
| trust | ਭਰੋਸਾ ਕਰੋ |  | Trust Folder |
| untrusted | ਗ਼ੈਰ-ਭਰੋਸੇਯੋਗ |  |  |
| agent | ਏਜੰਟ | translit | a coding agent connected over MCP |
| MCP server | MCP ਸਰਵਰ | translit |  |
| tool | ਟੂਲ | translit | an agent's MCP tool |
| allow, deny | ਇਜਾਜ਼ਤ ਦਿਓ, ਇਨਕਾਰ ਕਰੋ |  | an agent's question |
| Local History | ਸਥਾਨਕ ਇਤਿਹਾਸ |  |  |
| change set | ਤਬਦੀਲੀ ਸੈੱਟ |  | an entry of Local History |
| label | ਲੇਬਲ | translit | Put Label |

### Git

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| repository | ਰਿਪੋਜ਼ਟਰੀ | translit |  |
| commit | ਕਮਿਟ | translit | noun and verb |
| amend | ਕਮਿਟ ਅਮੈਂਡ ਕਰੋ | translit | change the last commit |
| push | ਪੁਸ਼ ਕਰੋ | translit |  |
| pull | ਪੁੱਲ ਕਰੋ | translit |  |
| fetch | ਫੈੱਚ ਕਰੋ | translit |  |
| branch | ਬ੍ਰਾਂਚ | translit |  |
| tag | ਟੈਗ | translit | a Git tag |
| remote | ਰਿਮੋਟ | translit |  |
| merge | ਮਰਜ ਕਰੋ | translit |  |
| rebase | ਰੀਬੇਸ | translit |  |
| cherry-pick | ਚੈਰੀ-ਪਿਕ | translit |  |
| stash, unstash | ਸਟੈਸ਼, ਅਨਸਟੈਸ਼ | translit |  |
| stage, unstage | ਸਟੇਜ ਕਰੋ, ਅਨਸਟੇਜ ਕਰੋ | translit | Git's index |
| conflict | ਟਕਰਾਅ |  |  |
| resolve | ਹੱਲ ਕਰੋ |  |  |
| Accept Yours, Accept Theirs | ਆਪਣਾ ਸਵੀਕਾਰ ਕਰੋ, ਉਨ੍ਹਾਂ ਦਾ ਸਵੀਕਾਰ ਕਰੋ |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | ਵਰਕਿੰਗ ਟ੍ਰੀ | translit | the files checked out |
| worktree | worktree | keep | git worktree |
| diff | ਡਿਫ | translit | Show Diff |
| compare | ਤੁਲਨਾ ਕਰੋ |  | Compare Files, Compare with Branch |
| revision | ਰਿਵੀਜ਼ਨ | translit |  |
| history | ਇਤਿਹਾਸ |  | Show History, the log |
| roll back | ਰੋਲਬੈਕ ਕਰੋ | translit | Rollback Lines: put lines back as committed |
| revert | ਰਿਵਰਟ ਕਰੋ | translit | a commit undone by a new one |
| check out | ਚੈੱਕਆਊਟ ਕਰੋ | translit |  |
| clone | ਕਲੋਨ ਕਰੋ | translit |  |
| annotate | ਐਨੋਟੇਟ ਕਰੋ | translit | Annotate with Git Blame |
| submodule | ਸਬਮੋਡੀਊਲ | translit |  |
| detached HEAD | ਡਿਟੈਚਡ HEAD | translit |  |
| signing | ਸਾਈਨਿੰਗ | translit | Commit Signing |

### Packages and tests

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| package | ਪੈਕੇਜ | translit | a NuGet package |
| feed | ਫੀਡ | translit | a NuGet feed |
| version | ਵਰਜ਼ਨ | translit |  |
| vulnerability | ਕਮਜ਼ੋਰੀ |  |  |
| deprecated | ਅਪ੍ਰਚਲਿਤ |  |  |
| transitive | ਟ੍ਰਾਂਜ਼ਿਟਿਵ | translit | a package another brings in |
| restore | ਰੀਸਟੋਰ ਕਰੋ | translit | NuGet's restore |
| user secrets | ਯੂਜ਼ਰ ਸੀਕ੍ਰੇਟ | translit | Manage User Secrets |
| development certificate | ਡਿਵੈਲਪਮੈਂਟ ਪ੍ਰਮਾਣ-ਪੱਤਰ |  | the HTTPS one |
| test | ਟੈਸਟ | translit |  |
| Unit Tests | ਯੂਨਿਟ ਟੈਸਟ | translit | tool window |
| test session | ਟੈਸਟ ਸੈਸ਼ਨ | translit |  |
| continuous testing | ਕੰਟੀਨਿਊਅਸ ਟੈਸਟਿੰਗ | translit |  |
| coverage | ਕਵਰੇਜ | translit | Coverage window |
| passed, failed, skipped | ਪਾਸ, ਫੇਲ੍ਹ, ਛੱਡਿਆ |  | a test's outcome |
| step definition | ਸਟੈੱਪ ਡੈਫੀਨੇਸ਼ਨ | translit | a Reqnroll binding |
| Step Library | ਸਟੈੱਪ ਲਾਇਬ੍ਰੇਰੀ | translit | tool window |
| feature file, scenario, step | ਫੀਚਰ ਫ਼ਾਈਲ, ਸੀਨੇਰੀਓ, ਸਟੈੱਪ | translit | Gherkin's |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| container | ਕੰਟੇਨਰ | translit |  |
| image | ਇਮੇਜ | translit | a container image |
| service | ਸੇਵਾ |  | a Compose or .NET service |
| replica | ਰੈਪਲੀਕਾ | translit |  |
| resource | ਸੰਸਾਧਨ |  | an Aspire resource |
| orchestration | ਆਰਕੈਸਟ੍ਰੇਸ਼ਨ | translit | Add Aspire Orchestration |
| dashboard | ਡੈਸ਼ਬੋਰਡ | translit |  |
| logs, traces, metrics | ਲੌਗ, ਟ੍ਰੇਸ, ਮੈਟ੍ਰਿਕਸ | translit |  |
| structured logs | ਸਟ੍ਰਕਚਰਡ ਲੌਗ | translit |  |
| telemetry | ਟੈਲੀਮੈਟਰੀ | translit |  |
| endpoint | ਐਂਡਪੁਆਇੰਟ | translit |  |
| request, response | ਬੇਨਤੀ, ਜਵਾਬ |  |  |
| port | ਪੋਰਟ | translit |  |
| volume | ਵੌਲਿਊਮ | translit | a container volume |

### Profiling

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| Performance Profiler | ਪਰਫਾਰਮੈਂਸ ਪ੍ਰੋਫਾਈਲਰ | translit | tool window |
| profile | ਪ੍ਰੋਫਾਈਲ ਕਰੋ | translit | the verb: run under the profiler |
| snapshot | ਸਨੈਪਸ਼ਾਟ | translit |  |
| memory snapshot | ਮੈਮਰੀ ਸਨੈਪਸ਼ਾਟ | translit | Get Memory Snapshot |
| heap | ਹੀਪ | translit |  |
| allocation | ਐਲੋਕੇਸ਼ਨ | translit |  |
| recording | ਰਿਕਾਰਡਿੰਗ | translit |  |

### Databases

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| database | ਡਾਟਾਬੇਸ | translit |  |
| DB Deck | DB ਡੈੱਕ |  | Passenger's database tool window: the language's short form for database, and a ship's deck |
| connection | ਕਨੈਕਸ਼ਨ | translit | a database connection |
| connection string | ਕਨੈਕਸ਼ਨ ਸਟ੍ਰਿੰਗ | translit |  |
| table, row | ਤਾਲਿਕਾ, ਕਤਾਰ |  |  |
| query | ਕਵੇਰੀ | translit |  |
| schema | ਸਕੀਮਾ | translit |  |
| migration | ਮਾਈਗ੍ਰੇਸ਼ਨ | translit | an EF Core migration |

### Godot

| English | ਪੰਜਾਬੀ | Keep | Note |
|---|---|---|---|
| game | ਗੇਮ | translit | a Godot game |
| scene, node, script | ਸੀਨ, ਨੋਡ, ਸਕ੍ਰਿਪਟ | translit | as Godot's editor names them |
| signal | ਸਿਗਨਲ | translit |  |
| shader | ਸ਼ੇਡਰ | translit |  |
| addon | ਐਡਆਨ | translit | Passenger's Godot addon |
| export, export template | ਨਿਰਯਾਤ, ਨਿਰਯਾਤ ਟੈਮਪਲੇਟ | translit |  |
| game loop | ਗੇਮ ਲੂਪ | translit | Pause Game Loop |
| frame (game) | ਫਰੇਮ | translit | a game's frame (Next Frame) |
| Godot's editor | Godot ਐਡੀਟਰ | translit | the person's Godot editor |

## Added while translating

| English | ਪੰਜਾਬੀ | Keep | First at (file, key) |
|---|---|---|---|
| process | ਪ੍ਰੋਸੈੱਸ | translit | ActionTitles AttachToProcess: replaces ਪ੍ਰਕਿਰਿਆ, as developers say it and the attach row writes it |
| exception | ਐਕਸੈਪਸ਼ਨ | translit | ActionTitles ExceptionSettings: replaces ਅਪਵਾਦ, which developers do not say of a thrown exception |
| publish | ਪਬਲਿਸ਼ ਕਰੋ | translit | ActionTitles Publish: dotnet publish is named in English by developers |
| export (Godot, data) | ਐਕਸਪੋਰਟ | translit | ActionTitles InstallGodotExportTemplates: ਨਿਰਯਾਤ is trade's word |
| member | ਮੈਂਬਰ | translit | replaces ਸਦੱਸ, as the pull-members row already writes it |
| table (database, CSV) | ਟੇਬਲ | translit | ActionTitles OpenTableData: ਤਾਲਿਕਾ is rare in Punjabi; row stays ਕਤਾਰ |
| path | ਪਾਥ | translit | ActionTitles CopyPath: ਰਸਤਾ is a road |
| conflict | ਕੌਨਫ਼ਲਿਕਟ | translit | ActionTitles ResolveConflicts: Git's word, as Hindi's row |
| undo | ਅਣਕੀਤਾ ਕਰੋ | | EditorActionTitles Undo: Google's Punjabi; ਪਹਿਲੇ ਵਰਗਾ ਕਰੋ is no menu word |
| save, save all | ਸੰਭਾਲੋ, ਸਾਰੇ ਸੰਭਾਲੋ | | ActionTitles Save: Mozilla's and Google's Punjabi; ਸੁਰੱਖਿਅਤ ਕਰੋ ran past the bound and reads as "make safe" |
| occurrence | ਮੇਲ | | ActionTitles NextOccurrence: a match |
| refresh | ਰੀਫ੍ਰੈਸ਼ ਕਰੋ | translit | ActionTitles RefreshDatabaseConnections |
| edit (verb) | ਸੋਧੋ | | ActionTitles EditDatabaseConnection |
| change (noun) | ਤਬਦੀਲੀ | | ActionTitles SubmitChanges |
| Trash | ਟ੍ਰੈਸ਼ | translit | WindowWords MoveToTrash |
| assembly | ਅਸੈਂਬਲੀ | translit | ActionTitles KeepAssembliesWhole |
| document (OpenAPI, a database's) | ਡੌਕਯੂਮੈਂਟ | translit | ActionTitles NameOpenApiDocument |
| shared project | ਸ਼ੇਅਰਡ ਪ੍ਰੋਜੈਕਟ | translit | WindowWords RemoveSharedProject |
| has the keys (focus) | ਫੋਕਸ ਵਿੱਚ | translit | WindowWords: a window that has the keys has the focus |
| Exit, Quit | ਬਾਹਰ ਜਾਓ | | ActionTitles Exit |
| Rerun | ਮੁੜ ਚਲਾਓ | | ActionTitles Rerun: within the bound |
| NORMAL, INSERT, VISUAL (Vim's modes) | NORMAL, INSERT, VISUAL | keep | WindowWords VimNormal: Vim's own words for its modes |
| Resume Program, Continue | ਪ੍ਰੋਗਰਾਮ ਜਾਰੀ ਰੱਖੋ | | not ਮੁੜ ਸ਼ੁਰੂ ਕਰੋ, which reads as Restart (ਮੁੜ-ਚਾਲੂ ਕਰੋ) |
| implicit evaluation | ਇੰਪਲਿਸਿਟ ਮੁਲਾਂਕਣ | translit + Punjabi | the debugger's evaluations that run code (getters, ToString) |
| a stop (the debugger's) | ਠਹਿਰਾਅ | | where a paused program stands ("an earlier stop") |
| exit code | ਐਗਜ਼ਿਟ ਕੋਡ | translit | ExitCodes: how a program ended |
| Kill (a profiled program) | ਕਿੱਲ ਕਰੋ | translit | ProfilingWords Kill: apart from Stop (ਰੋਕੋ) |
| row (of a list or table) | ਕਤਾਰ | | apart from a line of text (ਲਾਈਨ) |
| certificate (dev cert) | ਸਰਟੀਫਿਕੇਟ; trusted ਭਰੋਸੇਯੋਗ | translit | LaunchWords: Create and Trust ਬਣਾਓ ਅਤੇ ਭਰੋਸੇਯੋਗ ਕਰੋ |
| a part (of a run of several parts) | ਹਿੱਸਾ | | LaunchWords: Add Part ਹਿੱਸਾ ਜੋੜੋ, Several Parts ਕਈ ਹਿੱਸੇ |
| Fast / Build images, as deployed (container mode) | ਤੇਜ਼ / ਇਮੇਜਾਂ ਬਿਲਡ ਕਰੋ, ਜਿਵੇਂ ਡਿਪਲੌਏ ਹੁੰਦੀਆਂ ਹਨ | | LaunchWords ModeFast, ModeImages |
| Rebuild, Clean | ਰੀਬਿਲਡ, ਕਲੀਨ | translit | BuildWords: a build's kinds |
| configuration (gender) | ਕੌਨਫਿਗਰੇਸ਼ਨ (feminine) | | LaunchWords: a run configuration's name takes feminine verbs in Punjabi |
| service (a Compose file's) | ਸਰਵਿਸ | translit | ContainerWords: a Compose service; a .NET or Aspire service stays ਸੇਵਾ |
| edit (noun) | ਸੋਧ | | WorkspaceWords: an edit of a file, plural ਸੋਧਾਂ |
| response (HTTP) | ਜਵਾਬ | | EndpointWords: an endpoint's answer |
| body, header (HTTP) | ਬਾਡੀ, ਹੈਡਰ | translit | EndpointWords |
| key (SSH, GPG, Redis) | ਕੁੰਜੀ; SSH ਹੋਸਟ ਕੁੰਜੀ | | GitWords, DatabaseWords, Refusals SshHostKeyUnknown; a keyboard key stays ਕੀ, a primary key ਪ੍ਰਾਇਮਰੀ ਕੀ |
| criterion | ਮਾਪਦੰਡ | | TestingWords: a filter's criterion |
| force push | ਫੋਰਸ ਪੁਸ਼ | translit | VcsWords |
| engine (container) | ਇੰਜਣ | translit | ContainerWords |
| registry (container) | ਰਜਿਸਟਰੀ | translit | ContainerWords |
| transaction | ਟ੍ਰਾਂਜ਼ੈਕਸ਼ਨ (feminine) | translit | DatabaseWords |
| submit | ਸਬਮਿਟ ਕਰੋ | translit | DatabaseWords: a table's changes |
| discard | ਛੱਡੋ | | VcsWords: uncommitted changes |
| difference | ਫ਼ਰਕ | | VcsWords: a diff's |
| message | ਸੁਨੇਹਾ | | VcsWords: a commit's message, a program's |
| Accept Left, Accept Right | ਖੱਬਾ ਸਵੀਕਾਰ ਕਰੋ, ਸੱਜਾ ਸਵੀਕਾਰ ਕਰੋ | | VcsWords: a merge's sides |
| credentials, secret (AWS) | ਕ੍ਰੈਡੈਂਸ਼ੀਅਲ, ਸੀਕ੍ਰੇਟ | translit | DatabaseWords; AWS's own file names (credentials, config) stay Latin |
| region (AWS) | ਖੇਤਰ | | DatabaseWords |
| addon's helper (Godot) | ਹੈਲਪਰ | translit | GodotWording HelperFailed: the node Passenger adds to a game |
| headless | ਹੈੱਡਲੈੱਸ | translit | GodotWording: a game drawing nothing |
| game (gender) | ਗੇਮ (feminine) | | GodotWording: a game takes feminine verbs in Punjabi (masculine in Hindi) |
| Godot's own UI names (Play, Project, Export, Editor Settings, Attach Script, Game view, Output) | as written | keep | GodotWording: named as the person sees them in Godot |
| Tools (menu) | ਟੂਲ | | Refusals AgentInstalls: the menu's title as MenuTitles writes it, in a menu path "ਟੂਲ \| …" |
| DB Deck | DB ਡੈੱਕ | | Refusals NoDatabaseOf: the tool window's title, as xlf.py checks |
| moment (step back debugging) | ਪਲ |  | DebuggingWords MomentOf |
| past stop | ਪਿਛਲਾ ਠਹਿਰਾਅ |  | DebuggingWords GoingOnFromLiveStop |
| plot (a column across calls) | ਪਲੌਟ ਕਰਨਾ | translit | ToolWindowWords PlotColumn |
| {stage} before ਦੌਰਾਨ | the stage in the oblique (ਪੜ੍ਹਨ, ਕਰਵਾਉਣ, ਦੇ ਡੰਪ) |  | ProfilerWords TimedOutWhile |
| display (X's, which a window opens on); desktop session; X forwarding | ਡਿਸਪਲੇ; ਡੈਸਕਟਾਪ ਸੈਸ਼ਨ; X ਫਾਰਵਰਡਿੰਗ | translit | CommandLineWords, NoDisplaySet |
| class diagram (a .cd file, shown in the Dependency Map) | ਕਲਾਸ ਡਾਇਗ੍ਰਾਮ |  | MapWords, DiagramHeading |
| compartment (a type's box's group of fields, properties, methods or events) | ਖੰਡ |  | MapWords, KindCompartment |
| interceptor (C#, the method that runs in place of a call) | ਇੰਟਰਸੈਪਟਰ | translit | ActionTitles, GoToInterceptor |
