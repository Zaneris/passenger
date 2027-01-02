# Glossary: Hindi (hi)

Passenger's words in हिन्दी: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**Address: आप**, with its polite imperative in titles and buttons (*खोलें*, *सहेजें*, *हटाएँ*, *चलाएँ*), as Microsoft's
Hindi does; never तुम or तू.

**Script and loanwords:** Devanagari throughout. A developer's term that Indian developers say in English is written in
Devanagari as they say it (*फ़ाइल*, *फ़ोल्डर*, *डीबग*, *कमिट*, *ब्रेकपॉइंट*: the `translit` rows), as Microsoft's Hindi
writes *फ़ाइल* and *डीबगर*; a general word takes Microsoft's Hindi (*सहेजें*, *त्रुटि*, *चेतावनी*, *सेटिंग्स*).
Never a Sanskrit coinage a developer would not recognize (Microsoft's *समाधान* for solution, *विराम बिंदु* for
breakpoint, *चर* for variable are passed over for *सॉल्यूशन*, *ब्रेकपॉइंट*, *वेरिएबल*). Product names, code, file
names, acronyms (SDK, JSON, URL) and keys stay in Latin letters. Use the nukta where the English sound needs it (फ़, ज़).

**Punctuation:** a sentence ends with the danda । ; `?`, `!`, `:` and `,` as in English. Quotation marks “…”.

**Word order** is the language's own (subject, object, verb): an `{argument}` moves where Hindi puts it, with its
postposition after it (`{file} को सहेजा नहीं जा सका`). Where an argument's gender would change a verb, prefer a phrasing
that needs none (`सहेजा नहीं जा सका: {file}`).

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

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| solution | सॉल्यूशन | translit | a .sln or .slnx and the projects it lists |
| project | प्रोजेक्ट | translit | a .csproj or other project file |
| solution folder | सॉल्यूशन फ़ोल्डर | translit | a folder inside a solution |
| open folder | खुला फ़ोल्डर |  | the folder the window has open |
| file | फ़ाइल | translit |  |
| folder | फ़ोल्डर | translit |  |
| path | पथ |  | a file's place on disk |
| item | आइटम | translit | a file a project includes (New Item) |
| reference | संदर्भ |  | a project's, package's or assembly's |
| target framework | टारगेट फ़्रेमवर्क | translit | net10.0 and the like |
| template | टेम्पलेट | translit | a project or item template |
| workload | वर्कलोड | translit | a .NET workload (Android, iOS) |
| SDK | SDK | keep | the .NET SDK |
| runtime | रनटाइम | translit | the .NET runtime |

### Build and run

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| build | बिल्ड | translit | noun; and the verb (Build Solution) |
| rebuild | रीबिल्ड करें | translit | Rebuild Solution |
| clean | साफ़ करें |  | Clean Solution |
| run | चलाएँ; रन (window) | translit | the verb; the Run window takes the noun |
| run configuration | रन कॉन्फ़िगरेशन | translit | what Run and Debug start |
| launch profile | लॉन्च प्रोफ़ाइल | translit | launchSettings.json's profiles |
| startup project | स्टार्टअप प्रोजेक्ट | translit |  |
| build configuration | बिल्ड कॉन्फ़िगरेशन | translit | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | प्रकाशित करें |  |  |
| deploy | परिनियोजित करें |  |  |
| output | आउटपुट | translit | a build's or a program's |
| console | कंसोल | translit |  |
| terminal | टर्मिनल | translit | also the Terminal window |
| process | प्रक्रिया |  | a running program's |
| program | प्रोग्राम | translit |  |
| app | ऐप | translit |  |
| environment variable | एनवायरनमेंट वेरिएबल | translit |  |
| device | डिवाइस | translit | a phone, tablet or this machine |
| emulator | एम्युलेटर | translit | Android's |
| simulator | सिम्युलेटर | translit | an iOS simulator |

### Debugging

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| debug | डीबग करें; डीबग (window) | translit | the verb; the Debug window |
| debugger | डीबगर | translit |  |
| breakpoint | ब्रेकपॉइंट | translit |  |
| method breakpoint | मेथड ब्रेकपॉइंट | translit |  |
| data breakpoint | डेटा ब्रेकपॉइंट | translit | breaks when a value changes |
| condition | शर्त |  | a breakpoint's |
| tracepoint | ट्रेसपॉइंट | translit | a breakpoint that logs a message |
| exception | अपवाद |  |  |
| exception settings | अपवाद सेटिंग्स |  |  |
| watch | वॉच | translit | an expression watched while paused |
| evaluate expression | एक्सप्रेशन का मूल्यांकन करें | translit |  |
| expression | एक्सप्रेशन | translit |  |
| value | मान |  |  |
| variable | वेरिएबल | translit |  |
| local variable | लोकल वेरिएबल | translit | also the Locals |
| call stack | कॉल स्टैक | translit | the Frames |
| frame (stack) | फ़्रेम | translit | a stack frame |
| thread | थ्रेड | translit |  |
| step over | स्टेप ओवर | translit |  |
| step into | स्टेप इनटू | translit |  |
| step out | स्टेप आउट | translit |  |
| smart step into | स्मार्ट स्टेप इनटू | translit | chooses which call to step into |
| run to cursor | कर्सर तक चलाएँ | translit |  |
| set next statement | अगला स्टेटमेंट सेट करें | translit |  |
| Just My Code | Just My Code | keep |  |
| attach to process | प्रोसेस से अटैच करें | translit |  |
| detach | डिटैच करें | translit |  |
| pause | विराम दें |  | Pause Program |
| resume | फिर से शुरू करें |  | Resume Program |
| stop | रोकें |  |  |
| restart | पुनरारंभ करें |  |  |
| Hot Reload | Hot Reload | keep | applies code changes to a running app |
| Step Back | स्टेप बैक | translit | goes back to a recorded moment |
| Step Forward | स्टेप फ़ॉरवर्ड | translit |  |
| Record Calls | कॉल रिकॉर्ड करें |  | turns step back debugging's recording on |
| step back debugging | स्टेप बैक डीबगिंग | translit | the feature's name; never historical debugging |
| decompile | डीकंपाइल करें | translit |  |
| Compiled Code | कंपाइल किया गया कोड | translit | tool window: IL and decompiled C# |
| module | मॉड्यूल | translit | a loaded assembly (Modules) |
| symbol | सिंबल | translit | a code symbol; debug symbols |
| Live Visual Tree | लाइव विज़ुअल ट्री | translit | tool window: a running app's elements |
| Select Element | एलिमेंट चुनें | translit | picks an element in the running app |
| inspector | इंस्पेक्टर | translit | Passenger's part inside a running app |

### Code

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| code | कोड | translit |  |
| refactor | रीफ़ैक्टर करें | translit | Refactor This… |
| rename | नाम बदलें |  |  |
| extract method | मेथड एक्सट्रैक्ट करें | translit |  |
| inline | इनलाइन करें | translit |  |
| change signature | सिग्नेचर बदलें | translit |  |
| safe delete | सुरक्षित रूप से हटाएँ |  |  |
| move | ले जाएँ |  | Move… (a type, a file) |
| pull members up / push members down | मेंबर ऊपर ले जाएँ / नीचे ले जाएँ | translit |  |
| optimize imports | इम्पोर्ट ऑप्टिमाइज़ करें | translit | removes and sorts the usings |
| code cleanup | कोड क्लीनअप | translit |  |
| reformat code | कोड फिर से फ़ॉर्मेट करें | translit |  |
| fixes and refactorings | फ़िक्स और रीफ़ैक्टरिंग | translit | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | बल्ब | translit | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | कोड कम्प्लीशन | translit | the code completion list |
| parameter info | पैरामीटर जानकारी | translit |  |
| go to declaration | डिक्लेरेशन पर जाएँ | translit |  |
| find usages | उपयोग ढूँढें |  |  |
| usage | उपयोग |  |  |
| hierarchy | पदानुक्रम |  | Call Hierarchy, Type Hierarchy |
| declaration | डिक्लेरेशन | translit |  |
| definition | परिभाषा |  |  |
| implementation | इम्प्लीमेंटेशन | translit |  |
| namespace | नेमस्पेस | translit |  |
| type | टाइप | translit | a code type (class, struct) |
| class | क्लास | translit |  |
| interface | इंटरफ़ेस | translit |  |
| struct | struct | keep |  |
| enum | एनम | translit |  |
| member | सदस्य |  |  |
| method | मेथड | translit |  |
| function | फ़ंक्शन | translit |  |
| property | प्रॉपर्टी | translit |  |
| field | फ़ील्ड | translit |  |
| event | इवेंट | translit |  |
| parameter | पैरामीटर | translit |  |
| argument | आर्ग्युमेंट | translit |  |
| attribute | एट्रिब्यूट | translit | a C# attribute; an XML attribute is the language's own word for one |
| keyword | कीवर्ड | translit |  |
| statement | स्टेटमेंट | translit |  |
| generated code | जेनरेट किया गया कोड | translit |  |
| source generator | सोर्स जेनरेटर | translit |  |
| analyzer | एनालाइज़र | translit |  |
| language server | लैंग्वेज सर्वर | translit |  |
| error | त्रुटि |  |  |
| warning | चेतावनी |  |  |
| Problems | समस्याएँ |  | tool window |
| solution-wide analysis | पूरे सॉल्यूशन का विश्लेषण | translit |  |
| code clones | कोड क्लोन | translit | Find Code Clones |
| Dependency Map | डिपेंडेंसी मैप | translit | tool window |

### The editor

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| editor | एडिटर | translit |  |
| tab | टैब | translit | an editor's tab |
| split | स्प्लिट करें | translit | Split Right, Unsplit |
| caret | कर्सर | translit | the text cursor |
| selection | चयन |  |  |
| line | पंक्ति |  | a line of text |
| column | कॉलम | translit | a column of text or of a table |
| line break | लाइन ब्रेक | translit |  |
| indent | इंडेंट | translit | indentation |
| whitespace | व्हाइटस्पेस | translit | Show Whitespaces |
| soft wrap | सॉफ़्ट रैप | translit |  |
| collapse, expand | संक्षिप्त करें, विस्तृत करें |  | folding |
| bookmark | बुकमार्क | translit |  |
| gutter | गटर | translit | the editor's margin of marks |
| encoding | एन्कोडिंग | translit | a file's |
| undo, redo | पूर्ववत करें, फिर से करें |  |  |
| copy, paste, cut | कॉपी करें, चिपकाएँ, काटें |  |  |
| save, save all | सहेजें, सभी सहेजें |  |  |
| open, close | खोलें, बंद करें |  |  |
| reload | रीलोड करें | translit |  |
| delete | हटाएँ |  | a file, a row: gone |
| remove | निकालें |  | from a list or a project: kept elsewhere |
| add | जोड़ें |  |  |
| new | नया |  | New File, New Project |
| duplicate | डुप्लिकेट करें | translit |  |
| comment | टिप्पणी |  | a code comment |
| find, replace | ढूँढें, बदलें |  |  |
| find in files | फ़ाइलों में ढूँढें |  |  |
| find action | एक्शन ढूँढें | translit |  |
| go to | … पर जाएँ |  | Go to File, Go to Line, Go to Symbol |
| navigate | नेविगेट | translit | the menu |
| preview | पूर्वावलोकन |  | XAML, Markdown, HTML preview |
| designer | डिज़ाइनर | translit | View Designer |
| Toolbox | टूलबॉक्स | translit | tool window |
| control | कंट्रोल | translit | a UI control |
| element | एलिमेंट | translit | a XAML or UI element |
| binding | बाइंडिंग | translit | a data binding |
| read-only | केवल-पठन |  |  |

### The window

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| tool window | टूल विंडो | translit |  |
| Explorer | एक्सप्लोरर | translit | tool window: the folder's and solution's files |
| Structure | संरचना |  | tool window: the file's outline |
| stripe | पट्टी |  | the bars of tool window buttons down the window's sides |
| layout | लेआउट | translit |  |
| dock, float, pin | डॉक करें, फ़्लोट करें, पिन करें | translit |  |
| toolbar | टूलबार | translit |  |
| title bar | शीर्षक पट्टी |  |  |
| status bar | स्थिति पट्टी |  |  |
| menu | मेनू | translit |  |
| context menu | प्रसंग मेनू |  |  |
| dialog | संवाद बॉक्स |  |  |
| window | विंडो | translit |  |
| action | एक्शन | translit | an IDE command |
| shortcut | शॉर्टकट | translit | a key that runs an action |
| keymap | कीमैप | translit |  |
| Welcome | स्वागत है |  | the start page |
| recent | हाल ही के |  | Recent Files, Recent Solutions |
| What's New | नया क्या है |  |  |
| update | अपडेट | translit | Passenger's own update |
| Restart to Update | अपडेट करने के लिए पुनरारंभ करें |  |  |
| download | डाउनलोड करें | translit |  |
| install, uninstall | इंस्टॉल करें, अनइंस्टॉल करें | translit |  |
| sign in | साइन इन करें | translit |  |
| password | पासवर्ड | translit |  |
| browser | ब्राउज़र | translit |  |

### Settings and the look

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| Settings | सेटिंग्स | translit | the dialog, and its pages |
| setting, option | सेटिंग, विकल्प | translit | a row of Settings |
| Apply, Cancel, OK | लागू करें, रद्द करें, ठीक है |  | a dialog's buttons |
| Appearance | रूप |  | Settings page |
| theme | थीम | translit |  |
| dark, light | डार्क, लाइट | translit | a theme's variant |
| color scheme | कलर स्कीम | translit | the code's colors |
| icon theme | आइकन थीम | translit |  |
| font, font size | फ़ॉन्ट, फ़ॉन्ट आकार | translit |  |
| display scale | डिस्प्ले स्केल | translit |  |
| high contrast | उच्च कॉन्ट्रास्ट |  |  |
| language | भाषा |  | the language a person reads (Settings \| General \| Language) |
| programming language | प्रोग्रामिंग भाषा | translit | C#, XAML, GDScript |
| system | सिस्टम | translit | as in "System follows your system's languages" |

### Trust and agents

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| trusted folder | विश्वसनीय फ़ोल्डर |  |  |
| trust | विश्वास करें |  | Trust Folder |
| untrusted | अविश्वसनीय |  |  |
| agent | एजेंट | translit | a coding agent connected over MCP |
| MCP server | MCP सर्वर | translit |  |
| tool | टूल | translit | an agent's MCP tool |
| allow, deny | अनुमति दें, अस्वीकार करें |  | an agent's question |
| Local History | स्थानीय इतिहास |  |  |
| change set | परिवर्तन सेट |  | an entry of Local History |
| label | लेबल | translit | Put Label |

### Git

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| repository | रिपॉज़िटरी | translit |  |
| commit | कमिट | translit | noun and verb |
| amend | कमिट अमेंड करें | translit | change the last commit |
| push | पुश करें | translit |  |
| pull | पुल करें | translit |  |
| fetch | फ़ेच करें | translit |  |
| branch | ब्रांच | translit |  |
| tag | टैग | translit | a Git tag |
| remote | रिमोट | translit |  |
| merge | मर्ज करें | translit |  |
| rebase | रीबेस | translit |  |
| cherry-pick | चेरी-पिक | translit |  |
| stash, unstash | स्टैश, अनस्टैश | translit |  |
| stage, unstage | स्टेज करें, अनस्टेज करें | translit | Git's index |
| conflict | कॉन्फ़्लिक्ट | translit |  |
| resolve | हल करें |  |  |
| Accept Yours, Accept Theirs | अपना स्वीकार करें, उनका स्वीकार करें |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | वर्किंग ट्री | translit | the files checked out |
| worktree | worktree | keep | git worktree |
| diff | डिफ़ | translit | Show Diff |
| compare | तुलना करें |  | Compare Files, Compare with Branch |
| revision | रिविज़न | translit |  |
| history | इतिहास |  | Show History, the log |
| roll back | रोलबैक करें | translit | Rollback Lines: put lines back as committed |
| revert | रिवर्ट करें | translit | a commit undone by a new one |
| check out | चेकआउट करें | translit |  |
| clone | क्लोन करें | translit |  |
| annotate | एनोटेट करें | translit | Annotate with Git Blame |
| submodule | सबमॉड्यूल | translit |  |
| detached HEAD | डिटैच्ड HEAD | translit |  |
| signing | साइनिंग | translit | Commit Signing |

### Packages and tests

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| package | पैकेज | translit | a NuGet package |
| feed | फ़ीड | translit | a NuGet feed |
| version | संस्करण |  |  |
| vulnerability | भेद्यता |  |  |
| deprecated | अप्रचलित |  |  |
| transitive | ट्रांज़िटिव | translit | a package another brings in |
| restore | पुनर्स्थापित करें |  | NuGet's restore |
| user secrets | यूज़र सीक्रेट | translit | Manage User Secrets |
| development certificate | डेवलपमेंट प्रमाणपत्र |  | the HTTPS one |
| test | टेस्ट | translit |  |
| Unit Tests | यूनिट टेस्ट | translit | tool window |
| test session | टेस्ट सेशन | translit |  |
| continuous testing | कंटीन्यूअस टेस्टिंग | translit |  |
| coverage | कवरेज | translit | Coverage window |
| passed, failed, skipped | पास हुआ, विफल, छोड़ा गया |  | a test's outcome |
| step definition | स्टेप डेफ़िनिशन | translit | a Reqnroll binding |
| Step Library | स्टेप लाइब्रेरी | translit | tool window |
| feature file, scenario, step | फ़ीचर फ़ाइल, परिदृश्य, स्टेप | translit | Gherkin's |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| container | कंटेनर | translit |  |
| image | इमेज | translit | a container image |
| service | सेवा |  | a Compose or .NET service |
| replica | रेप्लिका | translit |  |
| resource | संसाधन |  | an Aspire resource |
| orchestration | ऑर्केस्ट्रेशन | translit | Add Aspire Orchestration |
| dashboard | डैशबोर्ड | translit |  |
| logs, traces, metrics | लॉग, ट्रेस, मेट्रिक्स | translit |  |
| structured logs | स्ट्रक्चर्ड लॉग | translit |  |
| telemetry | टेलीमेट्री | translit |  |
| endpoint | एंडपॉइंट | translit |  |
| request, response | अनुरोध, प्रतिसाद |  |  |
| port | पोर्ट | translit |  |
| volume | वॉल्यूम | translit | a container volume |

### Profiling

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| Performance Profiler | परफ़ॉर्मेंस प्रोफ़ाइलर | translit | tool window |
| profile | प्रोफ़ाइल करें | translit | the verb: run under the profiler |
| snapshot | स्नैपशॉट | translit |  |
| memory snapshot | मेमोरी स्नैपशॉट | translit | Get Memory Snapshot |
| heap | हीप | translit |  |
| allocation | आबंटन |  |  |
| recording | रिकॉर्डिंग | translit |  |

### Databases

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| database | डेटाबेस | translit |  |
| DB Deck | DB डेक |  | Passenger's database tool window: the language's short form for database, and a ship's deck |
| connection | कनेक्शन | translit | a database connection |
| connection string | कनेक्शन स्ट्रिंग | translit |  |
| table, row | तालिका, पंक्ति |  |  |
| query | क्वेरी | translit |  |
| schema | स्कीमा | translit |  |
| migration | माइग्रेशन | translit | an EF Core migration |

### Godot

| English | हिन्दी | Keep | Note |
|---|---|---|---|
| game | गेम | translit | a Godot game |
| scene, node, script | सीन, नोड, स्क्रिप्ट | translit | as Godot's editor names them |
| signal | सिग्नल | translit |  |
| shader | शेडर | translit |  |
| addon | ऐडऑन | translit | Passenger's Godot addon |
| export, export template | निर्यात, निर्यात टेम्पलेट | translit |  |
| game loop | गेम लूप | translit | Pause Game Loop |
| frame (game) | फ़्रेम | translit | a game's frame (Next Frame) |
| Godot's editor | Godot एडिटर | translit | the person's Godot editor |

## Added while translating

| English | हिन्दी | Keep | First at (file, key) |
|---|---|---|---|
| process | प्रोसेस | translit | ActionTitles AttachToProcess: replaces प्रक्रिया, as developers say it and the glossary's own attach row writes it |
| exception | एक्सेप्शन | translit | ActionTitles ExceptionSettings: replaces अपवाद, which developers do not say of a thrown exception |
| publish | पब्लिश करें | translit | ActionTitles Publish: dotnet publish is named in English by developers; replaces प्रकाशित करें |
| deploy | डिप्लॉय करें | translit | replaces परिनियोजित करें, a coinage; as Punjabi's row |
| restore (NuGet) | रीस्टोर करें | translit | WindowWords Restoring: as developers say NuGet's restore; replaces पुनर्स्थापित करें (kept for a window's Restore button) |
| allocation | एलोकेशन | translit | replaces आबंटन; as Punjabi's row |
| export (Godot, data) | एक्सपोर्ट | translit | ActionTitles InstallGodotExportTemplates: निर्यात is trade's word |
| member | मेंबर | translit | replaces सदस्य, as the glossary's pull-members row already writes it |
| table (database, CSV) | टेबल | translit | ActionTitles OpenTableData: as developers say a database's table; row stays पंक्ति |
| occurrence | मिलान | | ActionTitles NextOccurrence: a match, not an event (घटना) |
| vulnerable | असुरक्षित | | ToolWindowWords: भेद्य is unknown to developers; the noun stays भेद्यता |
| refresh | रीफ़्रेश करें | translit | ActionTitles RefreshDatabaseConnections |
| edit (verb), Edit menu | संपादित करें; संपादन (menu) | | MenuTitles Edit: संपादन, as Windows' Hindi menus, within the bound |
| change (noun) | बदलाव | | ActionTitles SubmitChanges; परिवर्तन stays in change set |
| Trash | ट्रैश | translit | WindowWords MoveToTrash |
| assembly | असेंबली | translit | ActionTitles KeepAssembliesWhole |
| document (OpenAPI, a database's) | डॉक्यूमेंट | translit | ActionTitles NameOpenApiDocument |
| shared project | शेयर्ड प्रोजेक्ट | translit | WindowWords RemoveSharedProject |
| has the keys (focus) | फ़ोकस में | translit | WindowWords: a window that has the keys has the focus |
| Exit, Quit | निकास, बाहर निकलें | | ActionTitles Exit: निकास as Windows' Hindi File menu, within the bound |
| Rerun | पुनः चलाएँ | | ActionTitles Rerun: within the bound |
| NORMAL, INSERT, VISUAL (Vim's modes) | NORMAL, INSERT, VISUAL | keep | WindowWords VimNormal: Vim's own words for its modes, as Vim writes them |
| Resume Program, Continue | प्रोग्राम जारी रखें | | not फिर से शुरू करें, which reads as Restart (पुनरारंभ करें) |
| implicit evaluation | इम्प्लिसिट मूल्यांकन | translit + Hindi | the debugger's evaluations that run code (getters, ToString); Hindi developers keep "implicit" |
| a stop (the debugger's) | ठहराव | | where a paused program stands ("an earlier stop"); रुकाव reads as an obstacle |
| exit code | एग्ज़िट कोड | translit | ExitCodes: how a program ended |
| Kill (a profiled program) | किल करें | translit | ProfilingWords Kill: apart from Stop (रोकें) |
| row (of a list or table) | पंक्ति | | as a line; the context tells them apart |
| certificate (dev cert) | सर्टिफ़िकेट; trusted विश्वसनीय | translit | LaunchWords: the HTTPS development certificate, Create and Trust बनाएँ और विश्वसनीय करें |
| a part (of a run of several parts) | हिस्सा | | LaunchWords: Add Part हिस्सा जोड़ें, Several Parts कई हिस्से |
| Fast / Build images, as deployed (container mode) | तेज़ / इमेज बिल्ड करें, जैसे डिप्लॉय होती हैं | | LaunchWords ModeFast, ModeImages; fast mode stays Latin where the words name it so |
| Rebuild, Clean | रीबिल्ड, क्लीन | translit | BuildWords: a build's kinds, beside बिल्ड and पब्लिश |
| service (a Compose file's) | सर्विस | translit | ContainerWords: a Compose service; a .NET or Aspire service stays सेवा |
| response (HTTP) | प्रतिसाद | | EndpointWords: an endpoint's answer |
| body, header (HTTP) | बॉडी, हेडर | translit | EndpointWords |
| key (SSH, GPG, Redis) | कुंजी; SSH होस्ट कुंजी | | GitWords, DatabaseWords, Refusals SshHostKeyUnknown; a keyboard key stays की, a primary key प्राइमरी की |
| criterion | मानदंड | | TestingWords: a filter's criterion |
| force push | फ़ोर्स पुश | translit | VcsWords |
| engine (container) | इंजन | translit | ContainerWords |
| registry (container) | रजिस्ट्री | translit | ContainerWords |
| transaction | ट्रांज़ैक्शन | translit | DatabaseWords |
| submit | सबमिट करें | translit | DatabaseWords: a table's changes |
| discard | त्यागें | | VcsWords: uncommitted changes |
| difference | अंतर | | VcsWords: a diff's |
| message | संदेश | | VcsWords: a commit's message, a program's |
| Accept Left, Accept Right | बायाँ स्वीकार करें, दायाँ स्वीकार करें | | VcsWords: a merge's sides |
| credentials, secret (AWS) | क्रेडेंशियल, सीक्रेट | translit | DatabaseWords; AWS's own file names (credentials, config) stay Latin |
| region (AWS) | क्षेत्र | | DatabaseWords |
| addon's helper (Godot) | हेल्पर | translit | GodotWording HelperFailed: the node Passenger adds to a game |
| headless | हेडलेस | translit | GodotWording: a game drawing nothing |
| Godot's own UI names (Play, Project, Export, Editor Settings, Attach Script, Game view, Output) | as written | keep | GodotWording: Godot is not translated into Hindi by Passenger, so its menus are named as the person sees them |
| Tools (menu) | टूल | | Refusals AgentInstalls: the menu's title as MenuTitles writes it, in a menu path "टूल \| …" |
| DB Deck | DB डेक | | Refusals NoDatabaseOf: the tool window's title, as xlf.py checks |
| moment (step back debugging) | पल |  | DebuggingWords MomentOf: never क्षण, so one word counts them |
| past stop | पिछला ठहराव |  | DebuggingWords GoingOnFromLiveStop |
| plot (a column across calls) | प्लॉट करना | translit | ToolWindowWords PlotColumn |
| {stage} before के दौरान | the stage in the oblique (पढ़ने, करवाने, के डंप) |  | ProfilerWords TimedOutWhile |
| display (X's, which a window opens on); desktop session; X forwarding | डिस्प्ले; डेस्कटॉप सेशन; X फ़ॉरवर्डिंग | translit | CommandLineWords, NoDisplaySet |
| class diagram (a .cd file, shown in the Dependency Map) | क्लास डायग्राम |  | MapWords, DiagramHeading |
| compartment (a type's box's group of fields, properties, methods or events) | खंड |  | MapWords, KindCompartment |
| interceptor (C#, the method that runs in place of a call) | इंटरसेप्टर | translit | ActionTitles, GoToInterceptor |
