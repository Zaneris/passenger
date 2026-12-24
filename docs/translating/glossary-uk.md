# Glossary: Ukrainian (uk)

**A draft, made by machine** from Passenger's other glossaries and Microsoft's published Ukrainian terminology, for its
native-speaking translator to correct, change or replace: every choice here, the tone as much as each term, is theirs.

Passenger's words in Українська: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**The file is `uk`**: .NET's chain takes uk-UA to it.

**Address: ви**, written lowercase (*ви*, *ваш*, *вам*, *вас*), as Ukrainian software writes to its reader: the capital
*Ви* is a letter's courtesy to one named person, never an interface's. An instruction in a sentence is the plural
imperative (*Виберіть файл*, *Відкрийте папку*, *Повторіть спробу*); a question asks in the infinitive where it can,
needing no pronoun (*Зберегти зміни?*, *Видалити файл {name}?*), else conjugates for *ви* (*Хочете зберегти зміни?*);
a clause conjugates for it too (*поки ви їй не довіряєте*). Most of Passenger's words address nobody: the impersonal
*-но*/*-то* form says what happened (*Файл видалено*, *Зміни збережено*, *Проєкт завантажується*).

**Titles** (menus, actions, buttons, tabs, tool windows, dialog titles) are the infinitive for a command, as Ukrainian
Windows' menus write them (*Відкрити*, *Зберегти все*, *Зібрати рішення*, *Знайти й замінити*), or a noun phrase for a
window, a page or a debugger's step (*Стек викликів*, *Локальна історія*, *Крок через*); never the imperative
(*Відкрийте*), which is a sentence's. A sentence (a message, a note, a tip) ends in its stop; a clause (its English in
lower case) stays a clause.

**Capitals:** sentence case everywhere. A title, a button and a heading capitalize their first word and names alone
(*Знайти у файлах*, *Перейти до оголошення*, *Панель БД*), never each word as English Title Case does; a word after a
colon is lowercase unless it is a name.

**Spelling** is the current orthography (2019): *проєкт*, *проєктний*. The apostrophe is a letter's mark in Ukrainian
(*під’єднати*, *пам’ять*, *об’єкт*, *з’єднання*): write the typographic ’ (U+2019), as decision 10 does for French,
Italian and Turkish, never the straight ', which before a brace quotes it (README.md, "Messages").

**Euphony:** *у*/*в*, *і*/*й* and *з*/*із*/*зі* alternate by the sounds beside them (*у файлі*, *в іншому файлі*;
*Знайти й замінити*, *Зберегти і закрити*). Before an argument, whose first sound Passenger can't see, a noun stands
between (*у файлі {name}*), as the next rule asks anyway.

**Case endings after a name, code or an argument.** Ukrainian declines its nouns, adjectives and past-tense verbs, and
a `{name}` can take no ending: Passenger can't see what it will be, nor its gender. Write the sentence so the argument
stands bare:
- a noun before it takes the case, the argument after it in the nominative (*у файлі {name}*, *до проєкту {project}*,
  *з гілки {branch}*, *у застосунку {app}*), never an ending on the argument (`{file}і`, `{branch}у`);
- or it stands after a colon (*Не вдалося відкрити: {name}*), or in quotation marks after its noun (*файл «{name}»*);
- a verb or adjective that would agree with an argument of unknown gender takes the impersonal *-но*/*-то* form
  (*Видалено: {name}*) or agrees with the noun before it (*Файл {name} видалено*);
- names and code kept in Latin letters take no ending either (*у Git*, *для .NET*, *з NuGet*, *у Passenger*: decision
  11).

**A name beside its noun** stands after it (*пакет NuGet*, *репозиторій Git*, *файл C#*); an abbreviation read as an
adjective is joined by a hyphen (*MCP-сервер*, *HTTP-запит*).

**An agent's tool words** (`AgentToolWords.resx`) are an infinitive phrase in lowercase (*змінити файл*), the one form
both *{agent} хоче {what}* and *Дозволити йому {what}?* take.

**Quotation marks** around a name are «…» (U+00AB, U+00BB), CLDR's for Ukrainian, with „…“ (U+201E, U+201C) inside
them: `«{name}»`. Number formatting is the culture's own (a space between thousands, a comma before a fraction), which
the `{n, number}` arguments write; never type a number's separators.

**Ellipsis:** a title that asks more ends in the one character … (U+2026) (*Перейменувати…*).

**Length:** Ukrainian runs about 20–30% longer than English, in longer words and their endings. Titles are tight: of
two right words take the shorter (*Запустити* rather than *Розпочати виконання*), never an abbreviation a Ukrainian
interface would not write (*Налашт.*).

**Plurals:** `one`, `few`, `many`, `other` (CLDR), every one written:
- `one`: 1, 21, 31, 101 (a last digit 1, but not 11): *1 файл*, *21 файл*;
- `few`: 2–4, 22–24, 102 (a last digit 2–4, but not 12–14): *2 файли*, *23 файли*;
- `many`: 0, 5–20, 25–30, 111: *0 файлів*, *5 файлів*, *11 файлів*;
- `other`: a fraction: *1,5 файлу*.

`{count, plural, one {# файл} few {# файли} many {# файлів} other {# файлу}}`. A word agreeing with the count goes
inside each case, where the impersonal form keeps one verb for all four (`one {Знайдено # збіг} few {Знайдено # збіги}
many {Знайдено # збігів} other {Знайдено # збігу}`). `one` holds 21 and 101 as well as 1, so it always says `#`: an
English `one` naming the one thing without its count (`one {the file}`) becomes `=1 {файл}` beside `one {# файл}`, and
every exact case the English has is kept (`=0 {Файлів не знайдено}`).

## Using this glossary

- A term here is the translation, wherever the English says it, in every file: every language reads one way. The
  English column is how Passenger says it; the note says what it is in Passenger where the word alone could mislead.
- **Keep** says `keep` for a word written exactly as in English (Latin letters, its own capitals); it takes no
  Ukrainian ending (*у worktree*).
- Names of products, programs, formats and code are never translated (README.md, "What stays as written"), and are not
  listed here.
- **How each term is weighed:** Visual Studio has no Ukrainian of its own, so a term takes Microsoft's Ukrainian
  terminology where Windows and Microsoft's other Ukrainian products show it every day (*папка*, *Провідник*,
  *параметр*, *сполучення клавіш*, *інсталювати*), else the plain Ukrainian for the English (*точка зупину*,
  *налагоджувач*, *Крок через*), and the word Ukrainian developers write where they write their own (*коміт*, *гілка*,
  *рефакторинг*, *фреймворк*, *застосунок*), each such row's note saying why, and saying so where it's a close call.
  Every word is Ukrainian's own, never another language's respelled or calqued (*виняток*, *рядок*, *налаштування*,
  *елемент керування*). Another program's own Ukrainian wins for its own things: Godot's Ukrainian editor says
  *сцена*, *вузол*, *скрипт*.
- A term that is missing: choose it by the same sources and rules, and add it under "Added while translating" at the
  end of this file, with the file and key where it first appears, in the change that first uses it, so every
  translation after uses it too.
- Plural forms, quotation marks and endings follow the conventions above; a title follows the title style above, a
  sentence the sentence style.

## Terms (304)


### Solutions and projects

| English | Українська | Keep | Note |
|---|---|---|---|
| solution | рішення |  | a .sln or .slnx and the projects it lists |
| Solution (the Explorer's view) | Рішення |  | the view switch naming the view of the solution's projects, beside Файли |
| project | проєкт |  | a .csproj or other project file; the current spelling, with є |
| solution folder | папка рішення |  | a folder inside a solution |
| open folder | відкрита папка |  | the folder the window has open |
| file | файл |  | genitive файлу |
| folder | папка |  | Windows' Ukrainian word |
| path | шлях |  | a file's place on disk |
| item | елемент |  | a file a project includes (New Item: Новий елемент) |
| reference | посилання |  | a project's, package's or assembly's |
| target framework | цільовий фреймворк |  | net10.0 and the like; фреймворк as Ukrainian developers write it; close call with цільова платформа, which reads as a platform (x64, Android) |
| template | шаблон |  | a project or item template |
| workload | робоче навантаження |  | a .NET workload (Android, iOS); close call: developers may keep workload |
| SDK | SDK | keep | the .NET SDK |
| runtime | середовище виконання .NET |  | the .NET runtime |

### Build and run

| English | Українська | Keep | Note |
|---|---|---|---|
| build | збірка (n.), зібрати (v.) |  | noun; and the verb (Build Solution: Зібрати рішення); a .NET assembly is збірка too, which its place tells apart |
| rebuild | перезібрати |  | Rebuild Solution: Перезібрати рішення |
| clean | очистити |  | Clean Solution: Очистити рішення |
| run | запустити; Запуск (window) |  | the verb; the Run window takes the noun |
| run configuration | конфігурація запуску |  | what Run and Debug start |
| launch profile | профіль запуску |  | launchSettings.json's profiles |
| startup project | стартовий проєкт |  |  |
| build configuration | конфігурація збірки |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | опублікувати |  |  |
| deploy | розгорнути |  | to a device or a host (розгортання, the noun); expand is розгорнути too, which its place tells apart |
| output | виведення |  | a build's or a program's; the Output window (Вікно виводу), as Ukrainian's введення/виведення for input and output |
| console | консоль |  |  |
| terminal | термінал |  | also the Terminal window |
| process | процес |  | a running program's |
| program | програма |  |  |
| app | застосунок |  | Ukrainian developers' word; програма is program's |
| environment variable | змінна середовища |  |  |
| device | пристрій |  | a phone, tablet or this machine |
| emulator | емулятор |  | Android's |
| simulator | симулятор |  | an iOS simulator |

### Debugging

| English | Українська | Keep | Note |
|---|---|---|---|
| debug | налагоджувати (v.); Налагодження (window) |  | the verb; the Debug window |
| debugger | налагоджувач |  |  |
| breakpoint | точка зупину |  |  |
| method breakpoint | точка зупину методу |  |  |
| data breakpoint | точка зупину за даними |  | breaks when a value changes |
| condition | умова |  | a breakpoint's |
| tracepoint | точка трасування |  | a breakpoint that logs a message |
| exception | виняток |  | genitive винятку |
| exception settings | налаштування винятків |  |  |
| watch | спостереження |  | an expression watched while paused (the Спостереження windows) |
| evaluate expression | обчислити вираз |  |  |
| expression | вираз |  |  |
| value | значення |  |  |
| variable | змінна |  |  |
| local variable | локальна змінна |  | also the Locals: Локальні |
| call stack | стек викликів |  | the Frames |
| frame (stack) | кадр стеку |  | a stack frame; developers also write фрейм |
| thread | потік |  | a stream is потік too, which its place tells apart |
| step over | Крок через |  | as the English says it |
| step into | Крок усередину |  |  |
| step out | Крок назовні |  |  |
| smart step into | Розумний крок усередину |  | chooses which call to step into |
| run to cursor | Виконати до курсора |  |  |
| set next statement | Задати наступну інструкцію |  |  |
| Just My Code | Лише мій код |  |  |
| attach to process | Приєднатися до процесу |  |  |
| detach | від’єднатися |  |  |
| pause | призупинити |  | Pause Program |
| resume | продовжити |  | Resume Program |
| stop | зупинити |  |  |
| restart | перезапустити |  |  |
| Hot Reload | гаряче перезавантаження |  | applies code changes to a running app; close call: decision 8 takes Microsoft's own name, and no Ukrainian Visual Studio gives one, so this is the plain Ukrainian; Hot Reload kept in English is the other choice |
| Step Back | Крок назад |  | goes back to a recorded moment |
| Step Forward | Крок уперед |  |  |
| Record Calls | Записувати виклики |  | turns step back debugging's recording on |
| step back debugging | налагодження з кроком назад |  | the feature's name; never історичне налагодження (decision 6) |
| decompile | декомпілювати |  |  |
| Compiled Code | Скомпільований код |  | tool window: IL and decompiled C# |
| module | модуль |  | a loaded assembly (Модулі) |
| symbol | символ |  | a code symbol; debug symbols |
| Live Visual Tree | Динамічне візуальне дерево |  | tool window: a running app's elements |
| Select Element | Вибрати елемент |  | picks an element in the running app |
| inspector | інспектор |  | Passenger's part inside a running app |

### Code

| English | Українська | Keep | Note |
|---|---|---|---|
| code | код |  |  |
| refactor | рефакторинг |  | Refactor This…: Рефакторинг…; the word Ukrainian developers write |
| rename | перейменувати |  |  |
| extract method | Винести в окремий метод |  | or "Виділити метод" if the string has to be shorter |
| inline | вбудувати |  |  |
| change signature | Змінити сигнатуру |  |  |
| safe delete | Безпечне видалення |  |  |
| move | перемістити |  | Move… (a type, a file) |
| pull members up / push members down | Перенести члени до базового класу / Перенести члени до похідних класів |  |  |
| optimize imports | Оптимізувати імпорти |  | removes and sorts the usings |
| code cleanup | очищення коду |  |  |
| reformat code | Переформатувати код |  |  |
| fixes and refactorings | виправлення й рефакторинг |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | лампочка |  | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | автодоповнення |  | the code completion list |
| parameter info | відомості про параметри |  |  |
| go to declaration | Перейти до оголошення |  |  |
| find usages | Знайти використання |  |  |
| usage | використання |  |  |
| hierarchy | ієрархія |  | Call Hierarchy, Type Hierarchy |
| declaration | оголошення |  |  |
| definition | визначення |  |  |
| implementation | реалізація |  |  |
| namespace | простір імен |  |  |
| type | тип |  | a code type (class, struct) |
| class | клас |  |  |
| interface | інтерфейс |  |  |
| struct | структура |  | the keyword stays struct |
| enum | перелік |  | the keyword stays enum; close call with перелічуваний тип, the longer form |
| member | член |  | a type's member (члени класу) |
| method | метод |  |  |
| function | функція |  |  |
| property | властивість |  |  |
| field | поле |  |  |
| event | подія |  |  |
| parameter | параметр |  |  |
| argument | аргумент |  |  |
| attribute | атрибут |  | a C# attribute; an XML attribute is the language's own word for one |
| keyword | ключове слово |  |  |
| statement | інструкція |  | close call: оператор, as older Ukrainian textbooks write it, is an operator's word too |
| generated code | згенерований код |  |  |
| source generator | генератор вихідного коду |  | close call: сирцевий код is the other Ukrainian for source code |
| analyzer | аналізатор |  |  |
| language server | мовний сервер |  |  |
| error | помилка |  |  |
| warning | попередження |  |  |
| Problems | Проблеми |  | tool window |
| solution-wide analysis | аналіз усього рішення |  |  |
| code clones | клони коду |  | Find Code Clones |
| Dependency Map | Карта залежностей |  | tool window |

### The editor

| English | Українська | Keep | Note |
|---|---|---|---|
| editor | редактор |  |  |
| tab | вкладка |  | an editor's tab |
| split | розділити; Скасувати розділення |  | Split Right, Unsplit |
| caret | курсор |  | the text cursor |
| selection | виділення |  |  |
| line | рядок |  | a line of text |
| column | стовпець |  | a column of text or of a table |
| line break | розрив рядка |  |  |
| indent | відступ |  | indentation |
| whitespace | пробіли |  | Show Whitespaces: Показувати пробіли |
| soft wrap | м’яке перенесення |  | lines wrapped at the editor's edge, not in the file |
| collapse, expand | згорнути, розгорнути |  | folding |
| bookmark | закладка |  |  |
| gutter | поле позначок |  | the editor's margin of marks |
| encoding | кодування |  | a file's |
| undo, redo | скасувати, повторити |  | Cancel is Скасувати too, which its place tells apart |
| copy, paste, cut | копіювати, вставити, вирізати |  |  |
| save, save all | зберегти, зберегти все |  |  |
| open, close | відкрити, закрити |  |  |
| reload | перезавантажити |  |  |
| delete | видалити |  | a file, a row: gone |
| remove | вилучити |  | from a list or a project: kept elsewhere |
| add | додати |  |  |
| new | новий |  | New File: Новий файл, New Project: Новий проєкт |
| duplicate | дублювати |  |  |
| comment | коментар |  | a code comment |
| find, replace | знайти, замінити |  |  |
| find in files | Знайти у файлах |  |  |
| find action | Знайти дію |  |  |
| go to | Перейти до |  | Go to File: Перейти до файлу, Go to Line: до рядка, Go to Symbol: до символу |
| navigate | Навігація |  | the menu |
| preview | попередній перегляд |  | XAML, Markdown, HTML preview |
| designer | конструктор |  | View Designer; close call with дизайнер, as some developers say it |
| Toolbox | Панель елементів |  | tool window |
| control | елемент керування |  | a UI control |
| element | елемент |  | a XAML or UI element |
| binding | прив’язка |  | a data binding (прив’язка даних) |
| read-only | лише для читання |  |  |

### The window

| English | Українська | Keep | Note |
|---|---|---|---|
| tool window | вікно інструментів |  |  |
| Explorer | Провідник |  | tool window: the folder's and solution's files; as Windows' Ukrainian names its file explorer |
| Structure | Структура |  | tool window: the file's outline |
| stripe | смуга |  | the bars of tool window buttons down the window's sides |
| layout | макет |  | розкладка is a keyboard's |
| dock, float, pin | прикріпити, відкріпити, закріпити |  | close call: Ukrainian software pins a tab with закріпити, so docking takes прикріпити |
| toolbar | панель інструментів |  |  |
| status bar | рядок стану |  |  |
| menu | меню |  |  |
| context menu | контекстне меню |  |  |
| dialog | діалогове вікно |  |  |
| window | вікно |  |  |
| action | дія |  | an IDE command |
| shortcut | сполучення клавіш |  | a key that runs an action |
| keymap | схема клавіш |  | which keys run which actions; розкладка is a keyboard's |
| Welcome | Вітаємо |  | the start page |
| recent | останні |  | Recent Files: Останні файли |
| What's New | Що нового |  |  |
| update | оновлення (n.), оновити (v.) |  | Passenger's own update |
| Restart to Update | Перезапустити й оновити |  | an action title, shorter than Перезапустити для оновлення |
| download | завантажити |  |  |
| install, uninstall | інсталювати, видалити |  | as Windows' Ukrainian writes them; close call with встановити, which many Ukrainian apps write |
| sign in | увійти |  |  |
| password | пароль |  |  |
| browser | браузер |  |  |

### Settings and the look

| English | Українська | Keep | Note |
|---|---|---|---|
| Settings | Налаштування |  | the dialog, and its pages; as most Ukrainian software names them |
| setting, option | налаштування, параметр |  | a row of Settings; a code parameter is параметр too, which its place tells apart |
| Apply, Cancel, OK | Застосувати, Скасувати, OK |  | a dialog's buttons; close call: Гаразд, as some Ukrainian desktops write OK |
| Appearance | Зовнішній вигляд |  | Settings page; the View menu is Вигляд |
| theme | тема |  |  |
| dark, light | темна, світла |  | a theme's variant |
| color scheme | колірна схема |  | the code's colors |
| icon theme | тема значків |  |  |
| font, font size | шрифт, розмір шрифту |  |  |
| display scale | масштаб екрана |  |  |
| high contrast | висока контрастність |  |  |
| language | мова |  | the language a person reads (Налаштування \| Загальні \| Мова) |
| programming language | мова |  | C#, XAML, GDScript |
| system | система |  | as in "System follows your system's languages" |

### Trust and agents

| English | Українська | Keep | Note |
|---|---|---|---|
| trusted folder | довірена папка |  |  |
| trust | довіряти |  | Trust Folder: Довіряти папці |
| untrusted | недовірений |  |  |
| agent | агент |  | a coding agent connected over MCP |
| MCP server | MCP-сервер |  |  |
| tool | інструмент |  | an agent's MCP tool |
| allow, deny | дозволити, заборонити |  | an agent's question |
| Local History | Локальна історія |  |  |
| change set | набір змін |  | an entry of Local History |
| label | мітка |  | Put Label |

### Git

| English | Українська | Keep | Note |
|---|---|---|---|
| repository | репозиторій |  |  |
| commit | коміт (n.), зробити коміт (v.) |  | noun and verb; Ukrainian developers' word (decision 9) |
| amend | виправити коміт |  | change the last commit |
| push | надіслати |  | close call: developers also say пуш |
| pull | підтягнути |  | as Ukrainian developers say it of changes (підтягнути зміни); close call |
| fetch | отримати |  |  |
| branch | гілка |  | Ukrainian developers' word |
| tag | тег |  | a Git tag |
| remote | віддалений репозиторій |  |  |
| merge | злити; злиття (n.) |  |  |
| rebase | перебазувати; перебазування (n.) |  |  |
| cherry-pick | cherry-pick | keep | as Ukrainian developers write it |
| stash, unstash | сховати, застосувати сховане |  | the noun схованка; close call: developers also keep stash |
| stage, unstage | додати до індексу, вилучити з індексу |  | Git's index |
| conflict | конфлікт |  |  |
| resolve | розв’язати |  | a conflict |
| Accept Yours, Accept Theirs | Прийняти поточні, Прийняти вхідні |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | робоче дерево |  | the files checked out |
| worktree | worktree | keep | git worktree |
| diff | різниця |  | Show Diff: Показати різницю |
| compare | порівняти |  | Compare Files, Compare with Branch |
| revision | ревізія |  |  |
| history | історія |  | Show History, the log |
| roll back | відкотити |  | Rollback Lines: put lines back as committed |
| revert | скасувати коміт |  | a commit undone by a new one |
| check out | перемкнутися |  | a branch: Перемкнутися на гілку |
| clone | клонувати |  |  |
| annotate | анотувати |  | Annotate with Git Blame |
| submodule | підмодуль |  |  |
| detached HEAD | від’єднаний HEAD |  |  |
| signing | підписування |  | Commit Signing: Підписування комітів |

### Packages and tests

| English | Українська | Keep | Note |
|---|---|---|---|
| package | пакет |  | a NuGet package |
| feed | канал |  | a NuGet feed; close call: developers also write фід |
| version | версія |  |  |
| vulnerability | вразливість |  |  |
| deprecated | застарілий |  |  |
| transitive | транзитивний |  | a package another brings in |
| restore | відновити |  | NuGet's restore |
| user secrets | секрети користувача |  | Manage User Secrets |
| development certificate | сертифікат розробки |  | the HTTPS one |
| test | тест |  |  |
| Unit Tests | Модульні тести |  | tool window |
| test session | сеанс тестування |  |  |
| continuous testing | безперервне тестування |  |  |
| coverage | покриття |  | Coverage window |
| passed, failed, skipped | пройдено, не пройдено, пропущено |  | a test's outcome |
| step definition | визначення кроку |  | a Reqnroll binding |
| Step Library | Бібліотека кроків |  | tool window |
| feature file, scenario, step | файл функціоналу, сценарій, крок |  | Gherkin's, after its Ukrainian keywords (Функціонал, Сценарій); close call with feature-файл |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | Українська | Keep | Note |
|---|---|---|---|
| container | контейнер |  |  |
| image | образ |  | a container image |
| service | сервіс |  | a Compose or .NET service; close call: служба is first a Windows service |
| replica | репліка |  |  |
| resource | ресурс |  | an Aspire resource |
| orchestration | оркестрація |  | Add Aspire Orchestration |
| dashboard | панель моніторингу |  |  |
| logs, traces, metrics | журнали, трасування, метрики |  | developers also say логи |
| structured logs | структуровані журнали |  |  |
| telemetry | телеметрія |  |  |
| endpoint | кінцева точка |  |  |
| request, response | запит, відповідь |  | a database's query is запит too |
| port | порт |  |  |
| volume | том |  | a container volume |

### Profiling

| English | Українська | Keep | Note |
|---|---|---|---|
| Performance Profiler | Профілювальник продуктивності |  | tool window; developers also say профайлер |
| profile | профілювати |  | the verb: run under the profiler |
| snapshot | знімок |  |  |
| memory snapshot | знімок пам’яті |  | Get Memory Snapshot |
| heap | купа |  | as Ukrainian developers write it (керована купа) |
| allocation | виділення пам’яті |  | selection is виділення too, so пам’яті stays where the place doesn't tell them apart |
| recording | запис |  |  |

### Databases

| English | Українська | Keep | Note |
|---|---|---|---|
| database | база даних |  |  |
| DB Deck | Панель БД |  | Passenger's database tool window: БД, the language's short form for database, and a panel, as палуба is only a ship's deck (decision 5) |
| connection | підключення |  | a database connection |
| connection string | рядок підключення |  |  |
| table, row | таблиця, рядок |  |  |
| query | запит |  |  |
| schema | схема |  |  |
| migration | міграція |  | an EF Core migration |

### Godot

| English | Українська | Keep | Note |
|---|---|---|---|
| game | гра |  | a Godot game |
| scene, node, script | сцена, вузол, скрипт |  | as Godot's Ukrainian editor names them; a dependency map's node is вузол too |
| signal | сигнал |  |  |
| shader | шейдер |  |  |
| addon | додаток |  | Passenger's Godot addon |
| export, export template | експорт, шаблон експорту |  |  |
| game loop | ігровий цикл |  | Pause Game Loop |
| frame (game) | кадр |  | a game's frame (Next Frame: Наступний кадр) |
| Godot's editor | редактор Godot |  | the person's Godot editor |

## Added while translating

| English | Українська | Keep | First at (file, key) |
|---|---|---|---|
