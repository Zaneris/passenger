# Glossary: Ukrainian (uk)

Passenger's words in українська: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**Address: ви.** Passenger speaks to the reader as Ukrainian software does (Windows, Office, Firefox, Google): *ви*,
written lowercase (*ви*, *ваш*, *вам*), never *ти* and never a capital *Ви*, which reads as a letter's courtesy. An
instruction is the plural imperative (*Виберіть*, *Відкрийте*, *Збережіть*, *Додайте*); a question asks *ви*
(*Скасувати зміни?*, *Хочете довіряти цій папці?*); a clause conjugates for it (*доки ви не довірятимете їй*). Most of
Passenger's words address nobody and need no pronoun.

**Titles** (menus, actions, buttons, tool windows, dialog titles) are an infinitive phrase, sentence case, as Microsoft's
Ukrainian writes them: *Відкрити файл*, *Зберегти все*, *Знайти використання*; never an imperative (*Відкрийте*), which
is a sentence's. A tool window's or a tab's title is a noun (*Проблеми*, *Термінал*).
Only the first word and proper names take a capital: no English Title Case.

**No Russian calques.** Ukrainian's own developer words, as Microsoft's, Mozilla's and KDE's Ukrainian write them:
*налагодження* (never *отладка*), *файл*, *папка*, *вкладка*, *налаштування*, *змінна*, *потік*. A developer's term that
Ukrainian developers say in English and Ukrainian software borrows is written in Cyrillic (*коміт*, *репозиторій*,
*збірка*), the rows below deciding.

**Grammatical gender and case:** Ukrainian declines nouns in seven cases and agrees adjectives and past-tense verbs in
gender. An `{argument}` cannot be declined: put it after a noun in the nominative that carries the case (*у файлі
{name}*, *для проєкту {project}*), or after a colon (*Не знайдено: {name}*), never with an ending of its own and never
with a past-tense verb agreeing with it. A past-tense verb whose subject Passenger names is phrased with a noun of known
gender (*Файл {name} видалено*), or impersonally in *-но/-то* (*Збережено*, *Видалено*), which agrees with nothing.

**Quotation marks** around a name are «…» (U+00AB, U+00BB), CLDR's for Ukrainian: `«{name}»`; „…“ inside them. Number
formatting is the culture's own (the `{n, number}` arguments write it: a no-break space between thousands and a comma
before decimals); never type a number's separators.

**The apostrophe** inside a word (*п’ять*, *комп’ютер*, *об’єкт*, *пам’ять*) is the typographic ’ (U+2019), never `'`:
a straight apostrophe before `{`, `}` or a plural's `#` begins an ICU quotation (README.md, "Messages"), and ’ is never
special.

**The dash and spaces:** an em dash — with spaces around it; a no-break space after a one-letter word that begins a
line badly is not written by hand.

**Length:** Ukrainian runs about 20–30% longer than English. Titles are tight: of two right words take the shorter
(*Запустити* rather than *Почати виконання*), and a common abbreviation the language's interfaces write is fine (*БД*,
*ОС*); never one they would not.

**Plurals:** `one`, `few`, `many`, `other` (CLDR): `one` is 1, 21, 31… (not 11), `few` 2–4, 22–24… (not 12–14),
`many` 0, 5–20, 25–30…, `other` a fraction. Write all four: `{count, plural, one {# файл} few {# файли} many {# файлів}
other {# файлу}}`. Keep every exact case the English has (`=0 {…}`).

## Using this glossary

- A term here is the translation, wherever the English says it, in every file: the eleven languages each read one way.
  The English column is how Passenger says it; the note says what it is in Passenger where the word alone could mislead.
- **Keep** says `keep` for a word written exactly as in English (Latin letters, its own capitals).
- Names of products, programs, formats and code are never translated (README.md, "What stays as written"), and are not
  listed here.
- **How each term is weighed:** Visual Studio has no Ukrainian, so Microsoft's Ukrainian terminology (Windows, Office,
  Microsoft Learn's Ukrainian pages) comes first, then Ukrainian developer writing and the long-standing Ukrainian of
  Mozilla, GNOME and KDE (KDevelop's debugger words), and the English word in Cyrillic where Ukrainian developers say
  it so and the Ukrainian alternative is a coinage nobody reads (*коміт*, *ребейз*, *черрі-пік*). Another program's own
  Ukrainian wins for its own things: Godot's Ukrainian editor says *вузол*, *сцена*, *скрипт*.
- A term that is missing: choose it by the same sources and rules, and add it under "Added while translating" at the end
  of this file, with the file and key where it first appears, in the change that first uses it, so every translation
  after uses it too.
- Plural forms, quotation marks and spacing follow the conventions above; a title (a menu, an action, a tool window, a
  button) follows the title style above, a sentence the sentence style.

## Terms (302)


### Solutions and projects

| English | Українська | Keep | Note |
|---|---|---|---|
| solution | рішення |  | a .sln or .slnx and the projects it lists; Microsoft's Ukrainian terminology for Visual Studio |
| Solution (the Explorer's view) | Рішення |  | the view switch beside Файли |
| project | проєкт |  | 2019 orthography: *проєкт*, never *проект* |
| solution folder | папка рішення |  |  |
| open folder | відкрита папка |  | the folder the window has open |
| file | файл |  |  |
| folder | папка |  | Windows' Ukrainian; never *каталог* or *директорія* in the window |
| path | шлях |  |  |
| item | елемент |  | a file a project includes (New Item: Новий елемент) |
| reference | посилання |  | a project's, package's or assembly's (Add Reference: Додати посилання) |
| target framework | цільова платформа |  | net10.0 and the like |
| template | шаблон |  |  |
| workload | робоче навантаження |  | Visual Studio Installer's Ukrainian-speaking docs; a .NET workload (Android, iOS) |
| SDK | SDK | keep |  |
| runtime | середовище виконання |  | the .NET runtime |

### Build and run

| English | Українська | Keep | Note |
|---|---|---|---|
| build | збірка (n.), зібрати (v.) |  | Build Solution: Зібрати рішення |
| rebuild | перезібрати |  |  |
| clean | очистити |  |  |
| run | запустити; Запуск (window) |  | the Run window takes the noun |
| run configuration | конфігурація запуску |  | feminine |
| launch profile | профіль запуску |  | launchSettings.json's |
| startup project | запускний проєкт |  |  |
| build configuration | конфігурація збірки |  |  |
| Debug, Release | Debug, Release | keep | configuration names |
| publish | опублікувати; публікація |  |  |
| deploy | розгорнути; розгортання |  |  |
| output | вивід |  | a program's or build's output; the Output window: Вивід |
| console | консоль |  |  |
| terminal | термінал |  |  |
| process | процес |  |  |
| program | програма |  |  |
| app | застосунок |  | Ukrainian's word for an application; never *додаток* (an appendix) |
| environment variable | змінна середовища |  |  |
| device | пристрій |  |  |
| emulator | емулятор |  |  |
| simulator | симулятор |  |  |

### Debugging

| English | Українська | Keep | Note |
|---|---|---|---|
| debug | налагодити; налагодження |  | never *дебаг* in a title, never *отладка* |
| debugger | налагоджувач |  | Microsoft's Ukrainian |
| breakpoint | точка зупину |  |  |
| method breakpoint | точка зупину методу |  |  |
| data breakpoint | точка зупину за даними |  |  |
| condition | умова |  |  |
| tracepoint | точка трасування |  |  |
| exception | виняток |  |  |
| exception settings | параметри винятків |  |  |
| watch | спостереження |  | Add Watch: Додати спостереження |
| evaluate expression | обчислити вираз |  |  |
| expression | вираз |  |  |
| value | значення |  |  |
| variable | змінна |  |  |
| local variable | локальна змінна |  |  |
| call stack | стек викликів |  |  |
| frame (stack) | кадр |  | a stack frame |
| thread | потік |  |  |
| step over | крок з обходом |  |  |
| step into | крок із заходом |  |  |
| step out | крок із виходом |  |  |
| smart step into | розумний крок із заходом |  |  |
| run to cursor | виконати до курсора |  |  |
| set next statement | установити наступну інструкцію |  |  |
| Just My Code | Лише мій код |  |  |
| attach to process | під’єднатися до процесу |  |  |
| detach | від’єднатися |  |  |
| pause | призупинити |  |  |
| resume | продовжити |  |  |
| stop | зупинити |  |  |
| restart | перезапустити |  |  |
| Hot Reload | гаряче перезавантаження |  | decisions.md |
| Step Back | Крок назад |  |  |
| Step Forward | Крок уперед |  |  |
| Record Calls | Записувати виклики |  |  |
| step back debugging | налагодження з кроком назад |  | decisions.md: never *історичне налагодження* |
| decompile | декомпілювати |  |  |
| Compiled Code | Скомпільований код |  |  |
| module | модуль |  |  |
| symbol | символ |  | debugging symbols; a code symbol |
| Live Visual Tree | Живе візуальне дерево |  |  |
| Select Element | Вибрати елемент |  |  |
| inspector | інспектор |  |  |

### Code

| English | Українська | Keep | Note |
|---|---|---|---|
| code | код |  |  |
| refactor | рефакторинг; рефакторити |  |  |
| rename | перейменувати |  |  |
| extract method | виокремити метод |  |  |
| inline | вбудувати |  |  |
| change signature | змінити сигнатуру |  |  |
| safe delete | безпечне видалення |  |  |
| move | перемістити |  |  |
| pull members up / push members down | підняти члени / опустити члени |  |  |
| optimize imports | оптимізувати імпорти |  |  |
| code cleanup | очищення коду |  |  |
| reformat code | переформатувати код |  |  |
| fixes and refactorings | виправлення й рефакторинги |  |  |
| light bulb | лампочка |  |  |
| completion | автодоповнення |  |  |
| parameter info | відомості про параметри |  |  |
| go to declaration | перейти до оголошення |  |  |
| find usages | знайти використання |  |  |
| usage | використання |  |  |
| hierarchy | ієрархія |  |  |
| declaration | оголошення |  |  |
| definition | визначення |  |  |
| implementation | реалізація |  |  |
| namespace | простір імен |  |  |
| type | тип |  |  |
| class | клас |  |  |
| interface | інтерфейс |  |  |
| struct | структура |  |  |
| enum | перелік |  |  |
| member | член |  |  |
| method | метод |  |  |
| function | функція |  |  |
| property | властивість |  |  |
| field | поле |  |  |
| event | подія |  |  |
| parameter | параметр |  |  |
| argument | аргумент |  |  |
| attribute | атрибут |  |  |
| keyword | ключове слово |  |  |
| statement | інструкція |  |  |
| generated code | згенерований код |  |  |
| source generator | генератор коду |  |  |
| analyzer | аналізатор |  |  |
| language server | мовний сервер |  |  |
| error | помилка |  |  |
| warning | попередження |  |  |
| Problems | Проблеми |  | the tool window |
| solution-wide analysis | аналіз усього рішення |  |  |
| code clones | клони коду |  |  |
| Dependency Map | Карта залежностей |  |  |

### The editor

| English | Українська | Keep | Note |
|---|---|---|---|
| editor | редактор |  |  |
| tab | вкладка |  |  |
| split | розділити |  |  |
| caret | курсор |  | the text caret; *каретка* is a typewriter's |
| selection | виділення |  |  |
| line | рядок |  |  |
| column | стовпець |  |  |
| line break | розрив рядка |  |  |
| indent | відступ |  |  |
| whitespace | пробіли |  |  |
| soft wrap | м’яке перенесення |  |  |
| collapse, expand | згорнути, розгорнути |  |  |
| bookmark | закладка |  |  |
| gutter | поле редактора |  |  |
| encoding | кодування |  |  |
| undo, redo | скасувати, повторити |  |  |
| copy, paste, cut | копіювати, вставити, вирізати |  |  |
| save, save all | зберегти, зберегти все |  |  |
| open, close | відкрити, закрити |  |  |
| reload | перезавантажити |  |  |
| delete | видалити |  |  |
| remove | вилучити |  | taking out of a list or project, not deleting from disk |
| add | додати |  |  |
| new | новий |  | agrees with its noun (Новий файл, Нова папка) |
| duplicate | дублювати |  |  |
| comment | коментар; закоментувати |  |  |
| find, replace | знайти, замінити |  |  |
| find in files | знайти у файлах |  |  |
| find action | знайти дію |  |  |
| go to | перейти до |  |  |
| navigate | навігація; перейти |  |  |
| preview | попередній перегляд |  |  |
| designer | конструктор |  | a form's or page's |
| Toolbox | Панель елементів |  |  |
| control | елемент керування |  |  |
| element | елемент |  |  |
| binding | прив’язка |  |  |
| read-only | лише для читання |  |  |

### The window

| English | Українська | Keep | Note |
|---|---|---|---|
| tool window | вікно інструментів |  |  |
| Explorer | Провідник |  | Windows' Ukrainian |
| Structure | Структура |  |  |
| stripe | бокова панель |  |  |
| layout | макет |  |  |
| dock, float, pin | закріпити, відкріпити, прикріпити |  |  |
| toolbar | панель інструментів |  |  |
| status bar | рядок стану |  |  |
| menu | меню |  |  |
| context menu | контекстне меню |  |  |
| dialog | діалогове вікно |  |  |
| window | вікно |  |  |
| action | дія |  |  |
| shortcut | сполучення клавіш |  |  |
| keymap | розкладка клавіш |  |  |
| Welcome | Вітання |  |  |
| recent | недавні |  |  |
| What's New | Що нового |  |  |
| update | оновлення; оновити |  |  |
| Restart to Update | Перезапустити, щоб оновити |  |  |
| download | завантажити |  |  |
| install, uninstall | інсталювати, видалити |  |  |
| sign in | увійти |  |  |
| password | пароль |  |  |
| browser | браузер |  |  |

### Settings and the look

| English | Українська | Keep | Note |
|---|---|---|---|
| Settings | Налаштування |  |  |
| setting, option | параметр |  |  |
| Apply, Cancel, OK | Застосувати, Скасувати, OK |  | OK as Windows' Ukrainian writes it |
| Appearance | Вигляд |  |  |
| theme | тема |  |  |
| dark, light | темна, світла |  | agree with тема |
| color scheme | колірна схема |  |  |
| icon theme | тема значків |  |  |
| font, font size | шрифт, розмір шрифту |  |  |
| display scale | масштаб відображення |  |  |
| high contrast | висока контрастність |  |  |
| language | мова |  |  |
| programming language | мова програмування |  |  |
| system | система |  |  |

### Trust and agents

| English | Українська | Keep | Note |
|---|---|---|---|
| trusted folder | довірена папка |  |  |
| trust | довіряти; довіра |  |  |
| untrusted | ненадійна |  | a folder not trusted (agrees with папка) |
| agent | агент |  | a coding agent connected over MCP; decisions.md 14 |
| MCP server | сервер MCP |  |  |
| tool | інструмент |  | an MCP tool |
| allow, deny | дозволити, заборонити |  |  |
| Local History | Локальна історія |  |  |
| change set | набір змін |  |  |
| label | мітка |  |  |

### Git

| English | Українська | Keep | Note |
|---|---|---|---|
| repository | репозиторій |  |  |
| commit | коміт; зробити коміт |  | Ukrainian developers' word |
| amend | доповнити коміт |  |  |
| push | надіслати (push) |  | a title: Надіслати; developers say *пуш* |
| pull | отримати (pull) |  | a title: Отримати |
| fetch | завантажити зміни (fetch) |  | a title: Завантажити зміни |
| branch | гілка |  |  |
| tag | тег |  |  |
| remote | віддалений репозиторій |  |  |
| merge | злиття; злити |  |  |
| rebase | ребейз; перебазувати |  |  |
| cherry-pick | черрі-пік |  |  |
| stash, unstash | сховати зміни, повернути зміни |  | the stash itself: сховок |
| stage, unstage | індексувати, скасувати індексування |  |  |
| conflict | конфлікт |  |  |
| resolve | розв’язати |  |  |
| Accept Yours, Accept Theirs | Прийняти ваші, Прийняти їхні |  |  |
| working tree | робоче дерево |  |  |
| worktree | робоче дерево (worktree) |  | git's linked worktree; the noun alone where clear |
| diff | порівняння |  |  |
| compare | порівняти |  |  |
| revision | ревізія |  |  |
| history | історія |  |  |
| roll back | відкотити |  |  |
| revert | скасувати коміт (revert) |  |  |
| check out | перейти на (checkout) |  | Check Out a branch: Перейти на гілку |
| clone | клонувати |  |  |
| annotate | анотувати |  | the blame column |
| submodule | підмодуль |  |  |
| detached HEAD | від’єднаний HEAD |  |  |
| signing | підписування |  |  |

### Packages and tests

| English | Українська | Keep | Note |
|---|---|---|---|
| package | пакет |  |  |
| feed | джерело пакетів |  |  |
| version | версія |  |  |
| vulnerability | вразливість |  |  |
| deprecated | застарілий |  |  |
| transitive | транзитивний |  |  |
| restore | відновити; відновлення |  |  |
| user secrets | секрети користувача |  |  |
| development certificate | сертифікат розробника |  |  |
| test | тест |  |  |
| Unit Tests | Модульні тести |  |  |
| test session | сеанс тестування |  |  |
| continuous testing | безперервне тестування |  |  |
| coverage | покриття |  |  |
| passed, failed, skipped | пройдено, не пройдено, пропущено |  | impersonal forms agree with nothing |
| step definition | визначення кроку |  |  |
| Step Library | Бібліотека кроків |  |  |
| feature file, scenario, step | файл функції, сценарій, крок |  |  |
| Given, When, Then | Given, When, Then | keep | as keywords |

### Containers, services and the web

| English | Українська | Keep | Note |
|---|---|---|---|
| container | контейнер |  |  |
| image | образ |  |  |
| service | служба |  |  |
| replica | репліка |  |  |
| resource | ресурс |  |  |
| orchestration | оркестрація |  |  |
| dashboard | панель моніторингу |  |  |
| logs, traces, metrics | журнали, трасування, метрики |  |  |
| structured logs | структуровані журнали |  |  |
| telemetry | телеметрія |  |  |
| endpoint | кінцева точка |  |  |
| request, response | запит, відповідь |  |  |
| port | порт |  |  |
| volume | том |  |  |

### Profiling

| English | Українська | Keep | Note |
|---|---|---|---|
| Performance Profiler | Профілювальник продуктивності |  |  |
| profile | профілювати |  |  |
| snapshot | знімок |  |  |
| memory snapshot | знімок пам’яті |  |  |
| heap | купа |  |  |
| allocation | виділення пам’яті |  |  |
| recording | запис |  |  |

### Databases

| English | Українська | Keep | Note |
|---|---|---|---|
| database | база даних (БД) |  |  |
| DB Deck | Палуба БД |  | decisions.md 5 |
| connection | підключення |  |  |
| connection string | рядок підключення |  |  |
| table, row | таблиця, рядок |  |  |
| query | запит |  |  |
| schema | схема |  |  |
| migration | міграція |  |  |

### Godot

| English | Українська | Keep | Note |
|---|---|---|---|
| game | гра |  | feminine |
| scene, node, script | сцена, вузол, скрипт |  | Godot's Ukrainian |
| signal | сигнал |  |  |
| shader | шейдер |  |  |
| addon | додаток |  | Godot's Ukrainian |
| export, export template | експорт, шаблон експорту |  |  |
| game loop | ігровий цикл |  |  |
| frame (game) | кадр |  |  |
| Godot's editor | редактор Godot |  |  |

## Added while translating

| English | Українська | Keep | Note |
|---|---|---|---|
