# Glossary: Russian (ru)

**A draft, made by machine** from Passenger's other glossaries and Microsoft's published Russian terminology, for its
native-speaking translator to correct, change or replace: every choice here, the tone as much as each term, is theirs.

Passenger's words in Русский: how the language is written, and the word each term takes. Read README.md, beside this file, first.

## Tone and conventions
**The file is `ru`**: .NET's chain takes ru-RU and every other regional Russian to it.

**Address: вы**, written lowercase (*вы*, *ваш*, *вам*, *вас*), as Microsoft's Russian writes to its reader: the
capital *Вы* is a letter's courtesy to one named person, never an interface's (at a sentence's start it is capitalized
as any word is). An instruction in a sentence is the polite imperative (*Выберите файл*, *Откройте папку*, *Повторите
попытку*); a question asks in the infinitive where it can, needing no pronoun (*Сохранить изменения?*, *Удалить файл
{name}?*), else conjugates for *вы* (*Хотите сохранить изменения?*); a clause conjugates for it too (*пока вы ей не
доверяете*). Most of Passenger's words address nobody (*Файл удален*, *Изменения сохранены*, *Проект загружается*).

**Titles** (menus, actions, buttons, tabs, tool windows, dialog titles) are the infinitive for a command, as Visual
Studio's Russian menus write them (*Открыть*, *Сохранить все*, *Собрать решение*, *Найти и заменить*), or a noun phrase
for a window, a page or a debugger's step (*Обозреватель решений*, *Стек вызовов*, *Шаг с заходом*); never the
imperative (*Откройте*), which is a sentence's. A sentence (a message, a note, a tip) ends in its stop; a clause (its
English in lower case) stays a clause.

**Capitals:** sentence case everywhere. A title, a button and a heading capitalize their first word and names alone
(*Найти в файлах*, *Перейти к объявлению*, *Палуба БД*), never each word as English Title Case does; a word after a
colon is lowercase unless it is a name.

**The letter ё** is written е, as Microsoft's Russian writes it (*удален*, *темная*, *Шаг вперед*), and ё only where a
word would misread without it (*всё* beside *все*).

**Case endings after a name, code or an argument.** Russian declines its nouns, adjectives and past-tense verbs, and a
`{name}` can take no ending: Passenger can't see what it will be, nor its gender. Write the sentence so the argument
stands bare:
- a noun before it takes the case, the argument after it in the nominative (*в файле {name}*, *к проекту {project}*,
  *из ветки {branch}*, *в приложении {app}*), never an ending on the argument (`{file}е`, `{branch}у`);
- or it stands after a colon (*Не удалось открыть: {name}*), or in quotation marks after its noun (*файл «{name}»*);
- a verb or adjective that would agree with an argument of unknown gender takes the neuter impersonal form
  (*Удалено: {name}*) or agrees with the noun before it (*Файл {name} удален*);
- names and code kept in Latin letters take no ending either (*в Git*, *для .NET*, *из NuGet*, *в Passenger*: decision
  11).

**A name beside its noun** stands after it (*пакет NuGet*, *репозиторий Git*, *файл C#*); an abbreviation read as an
adjective is joined by a hyphen (*MCP-сервер*, *HTTP-запрос*).

**An agent's tool words** (`AgentToolWords.resx`) are an infinitive phrase in lowercase (*изменить файл*), the one form
both *{agent} хочет {what}* and *Разрешить ему {what}?* take.

**Quotation marks** around a name are «…» (U+00AB, U+00BB), CLDR's for Russian, with „…“ (U+201E, U+201C) inside
them: `«{name}»`. Number formatting is the culture's own (a space between thousands, a comma before a fraction), which
the `{n, number}` arguments write; never type a number's separators.

**Ellipsis:** a title that asks more ends in the one character … (U+2026) (*Переименовать…*).

**Length:** Russian runs about 20–30% longer than English, in longer words and their endings. Titles are tight: of two
right words take the shorter (*Запустить* rather than *Начать выполнение*), never an abbreviation Microsoft's Russian
would not write (*Настр.*).

**Plurals:** `one`, `few`, `many`, `other` (CLDR), every one written:
- `one`: 1, 21, 31, 101 (a last digit 1, but not 11): *1 файл*, *21 файл*;
- `few`: 2–4, 22–24, 102 (a last digit 2–4, but not 12–14): *2 файла*, *23 файла*;
- `many`: 0, 5–20, 25–30, 111: *0 файлов*, *5 файлов*, *11 файлов*;
- `other`: a fraction: *1,5 файла*.

`{count, plural, one {# файл} few {# файла} many {# файлов} other {# файла}}`. A word agreeing with the count goes
inside each case, as a verb does too (`one {Удален # файл} few {Удалено # файла} many {Удалено # файлов} other
{Удалено # файла}`). `one` holds 21 and 101 as well as 1, so it always says `#`: an English `one` naming the one thing
without its count (`one {the file}`) becomes `=1 {файл}` beside `one {# файл}`, and every exact case the English has is
kept (`=0 {Файлы не найдены}`).

## Using this glossary

- A term here is the translation, wherever the English says it, in every file: every language reads one way. The
  English column is how Passenger says it; the note says what it is in Passenger where the word alone could mislead.
- **Keep** says `keep` for a word written exactly as in English (Latin letters, its own capitals); it takes no Russian
  ending (*в worktree*).
- Names of products, programs, formats and code are never translated (README.md, "What stays as written"), and are not
  listed here.
- **How each term is weighed:** Visual Studio's Russian where Visual Studio shows it every day (*решение*, *точка
  останова*, *Шаг с заходом*, *стек вызовов*, *поток*, *сборка*), Microsoft's Russian terminology for general words
  (*сохранить*, *скачать*, *сочетание клавиш*), and the word Russian .NET developers write where Visual Studio's reads
  against their use (*коммит*, *ветка*, *автодополнение*, *Настройки*), each such row's note saying why, and saying so
  where it's a close call (decision 9 for Git). Another program's own Russian wins for its own things: Godot's Russian
  editor says *сцена*, *узел*, *скрипт*.
- A term that is missing: choose it by the same sources and rules, and add it under "Added while translating" at the
  end of this file, with the file and key where it first appears, in the change that first uses it, so every
  translation after uses it too.
- Plural forms, quotation marks and endings follow the conventions above; a title follows the title style above, a
  sentence the sentence style.

## Terms (304)


### Solutions and projects

| English | Русский | Keep | Note |
|---|---|---|---|
| solution | решение |  | a .sln or .slnx and the projects it lists; Visual Studio's Russian, shown every day (Обозреватель решений) |
| Solution (the Explorer's view) | Решение |  | the view switch naming the view of the solution's projects, beside Файлы |
| project | проект |  | a .csproj or other project file |
| solution folder | папка решения |  | a folder inside a solution |
| open folder | открытая папка |  | the folder the window has open |
| file | файл |  |  |
| folder | папка |  |  |
| path | путь |  | a file's place on disk |
| item | элемент |  | a file a project includes (New Item: Новый элемент, as Visual Studio's Добавить новый элемент) |
| reference | ссылка |  | a project's, package's or assembly's; Visual Studio's Russian, shown every day (Добавить ссылку) |
| target framework | целевая платформа |  | net10.0 and the like; Visual Studio's Russian (a project's Целевая платформа); close call with developers' целевой фреймворк |
| template | шаблон |  | a project or item template |
| workload | рабочая нагрузка |  | a .NET workload (Android, iOS); Visual Studio Installer's Russian |
| SDK | SDK | keep | the .NET SDK |
| runtime | среда выполнения |  | the .NET runtime |

### Build and run

| English | Русский | Keep | Note |
|---|---|---|---|
| build | сборка (n.), собрать (v.) |  | noun; and the verb; Visual Studio's Russian, shown every day (Собрать решение); a .NET assembly is сборка too, which its place tells apart |
| rebuild | пересобрать |  | Rebuild Solution: Пересобрать решение |
| clean | очистить |  | Clean Solution: Очистить решение |
| run | запустить; Запуск (window) |  | the verb; the Run window takes the noun |
| run configuration | конфигурация запуска |  | what Run and Debug start |
| launch profile | профиль запуска |  | launchSettings.json's profiles |
| startup project | запускаемый проект |  | Visual Studio's Russian (Назначить запускаемым проектом) |
| build configuration | конфигурация сборки |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | опубликовать |  |  |
| deploy | развернуть |  | to a device or a host (развертывание, the noun); expand is развернуть too, which its place tells apart |
| output | вывод |  | a build's or a program's; Visual Studio's Output window (Вывод) |
| console | консоль |  |  |
| terminal | терминал |  | also the Terminal window |
| process | процесс |  | a running program's |
| program | программа |  |  |
| app | приложение |  |  |
| environment variable | переменная среды |  | Microsoft's Russian; developers also say переменная окружения |
| device | устройство |  | a phone, tablet or this machine |
| emulator | эмулятор |  | Android's |
| simulator | симулятор |  | an iOS simulator |

### Debugging

| English | Русский | Keep | Note |
|---|---|---|---|
| debug | отлаживать (v.); Отладка (window) |  | the verb; the Debug window; Visual Studio's Russian (Начать отладку) |
| debugger | отладчик |  |  |
| breakpoint | точка останова |  | Visual Studio's Russian, shown every day |
| method breakpoint | точка останова метода |  |  |
| data breakpoint | точка останова по данным |  | breaks when a value changes |
| condition | условие |  | a breakpoint's |
| tracepoint | точка трассировки |  | a breakpoint that logs a message; Visual Studio's Russian |
| exception | исключение |  |  |
| exception settings | параметры исключений |  | Visual Studio's Russian, shown every day (Параметры исключений) |
| watch | контрольное значение |  | an expression watched while paused; Visual Studio's Russian (the Контрольные значения windows) |
| evaluate expression | вычислить выражение |  |  |
| expression | выражение |  |  |
| value | значение |  |  |
| variable | переменная |  |  |
| local variable | локальная переменная |  | also the Locals: Локальные |
| call stack | стек вызовов |  | the Frames; Visual Studio's Russian, shown every day |
| frame (stack) | кадр стека |  | a stack frame; developers also write фрейм |
| thread | поток |  | Visual Studio's Threads window (Потоки); a stream is поток too, which its place tells apart |
| step over | Шаг с обходом |  | Visual Studio's Russian, shown every day |
| step into | Шаг с заходом |  | Visual Studio's Russian, shown every day |
| step out | Шаг с выходом |  | Visual Studio's Russian, shown every day |
| smart step into | Умный шаг с заходом |  | chooses which call to step into |
| run to cursor | Выполнить до текущей позиции |  | Visual Studio's Russian |
| set next statement | Установить следующий оператор |  | Visual Studio's Russian |
| Just My Code | Только мой код |  | Visual Studio's Russian (Отладка \| Параметры) |
| attach to process | Присоединиться к процессу |  | Visual Studio's Russian |
| detach | отсоединить |  | Visual Studio's Отсоединить все |
| pause | приостановить |  | Pause Program |
| resume | продолжить |  | Resume Program |
| stop | остановить |  |  |
| restart | перезапустить |  |  |
| Hot Reload | горячая перезагрузка |  | applies code changes to a running app; decision 8: Microsoft's Russian name |
| Step Back | Шаг назад |  | goes back to a recorded moment |
| Step Forward | Шаг вперед |  |  |
| Record Calls | Записывать вызовы |  | turns step back debugging's recording on |
| step back debugging | отладка с шагом назад |  | the feature's name; never историческая отладка, Visual Studio's Russian name for IntelliTrace's (decision 6) |
| decompile | декомпилировать |  |  |
| Compiled Code | Скомпилированный код |  | tool window: IL and decompiled C# |
| module | модуль |  | a loaded assembly (Модули) |
| symbol | символ |  | a code symbol; debug symbols |
| Live Visual Tree | Динамическое визуальное дерево |  | tool window: a running app's elements; Visual Studio's Russian |
| Select Element | Выбрать элемент |  | picks an element in the running app |
| inspector | инспектор |  | Passenger's part inside a running app |

### Code

| English | Русский | Keep | Note |
|---|---|---|---|
| code | код |  |  |
| refactor | рефакторинг |  | Refactor This…: Рефакторинг…; Visual Studio's Быстрые действия и рефакторинг, and developers' word |
| rename | переименовать |  |  |
| extract method | Извлечь метод |  | Visual Studio's Russian |
| inline | встроить |  |  |
| change signature | Изменить сигнатуру |  |  |
| safe delete | Безопасное удаление |  |  |
| move | переместить |  | Move… (a type, a file) |
| pull members up / push members down | Поднять члены / Опустить члены |  |  |
| optimize imports | Оптимизировать импорты |  | removes and sorts the usings |
| code cleanup | очистка кода |  | Visual Studio's Russian (Очистка кода) |
| reformat code | Переформатировать код |  |  |
| fixes and refactorings | исправления и рефакторинг |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | лампочка |  | the gutter's mark of fixes; SettingsWords, MarkFixesLabel |
| completion | автодополнение |  | the code completion list; Russian developers' word |
| parameter info | сведения о параметрах |  | Visual Studio's Russian |
| go to declaration | Перейти к объявлению |  |  |
| find usages | Найти использования |  | Visual Studio's Найти все ссылки would read as this glossary's reference |
| usage | использование |  |  |
| hierarchy | иерархия |  | Call Hierarchy, Type Hierarchy |
| declaration | объявление |  |  |
| definition | определение |  |  |
| implementation | реализация |  |  |
| namespace | пространство имен |  |  |
| type | тип |  | a code type (class, struct) |
| class | класс |  |  |
| interface | интерфейс |  | Visual Studio's Russian (Извлечь интерфейс) |
| struct | структура |  | Microsoft's Russian; the keyword stays struct |
| enum | перечисление |  | Microsoft's Russian; the keyword stays enum |
| member | член |  | Microsoft's Russian (члены типа) |
| method | метод |  |  |
| function | функция |  |  |
| property | свойство |  |  |
| field | поле |  |  |
| event | событие |  |  |
| parameter | параметр |  |  |
| argument | аргумент |  |  |
| attribute | атрибут |  | a C# attribute; an XML attribute is the language's own word for one |
| keyword | ключевое слово |  |  |
| statement | оператор |  | Visual Studio's Установить следующий оператор; close call: инструкция, as newer Russian C# writing has it, leaves оператор to an operator |
| generated code | сгенерированный код |  |  |
| source generator | генератор исходного кода |  | Microsoft Learn's Russian |
| analyzer | анализатор |  | Visual Studio's Russian, shown every day (a project's Анализаторы node) |
| language server | языковой сервер |  |  |
| error | ошибка |  |  |
| warning | предупреждение |  |  |
| Problems | Проблемы |  | tool window |
| solution-wide analysis | анализ всего решения |  |  |
| code clones | клоны кода |  | Find Code Clones |
| Dependency Map | Карта зависимостей |  | tool window |

### The editor

| English | Русский | Keep | Note |
|---|---|---|---|
| editor | редактор |  |  |
| tab | вкладка |  | an editor's tab |
| split | разделить; Отменить разделение |  | Split Right, Unsplit |
| caret | курсор |  | the text cursor |
| selection | выделение |  |  |
| line | строка |  | a line of text |
| column | столбец |  | a column of text or of a table |
| line break | разрыв строки |  |  |
| indent | отступ |  | indentation |
| whitespace | пробелы |  | Show Whitespaces: Показать пробелы, as Visual Studio's Russian |
| soft wrap | перенос по словам |  | Visual Studio's Word Wrap (Перенос по словам); close call with developers' мягкий перенос |
| collapse, expand | свернуть, развернуть |  | folding |
| bookmark | закладка |  |  |
| gutter | поле индикаторов |  | the editor's margin of marks; Visual Studio's Russian, shown every day |
| encoding | кодировка |  | a file's |
| undo, redo | отменить, повторить |  |  |
| copy, paste, cut | копировать, вставить, вырезать |  |  |
| save, save all | сохранить, сохранить все |  |  |
| open, close | открыть, закрыть |  |  |
| reload | перезагрузить |  |  |
| delete | удалить |  | a file, a row: gone |
| remove | убрать |  | from a list or a project: kept elsewhere; close call: Microsoft's Russian writes удалить for both, and убрать keeps them apart |
| add | добавить |  |  |
| new | создать |  | New File: Создать файл, as Visual Studio's Файл \| Создать |
| duplicate | дублировать |  |  |
| comment | комментарий |  | a code comment |
| find, replace | найти, заменить |  |  |
| find in files | Найти в файлах |  | Visual Studio's Russian |
| find action | Найти действие |  |  |
| go to | Перейти к |  | Go to File: Перейти к файлу, Go to Line: к строке, Go to Symbol: к символу |
| navigate | Навигация |  | the menu |
| preview | предварительный просмотр |  | XAML, Markdown, HTML preview |
| designer | конструктор |  | View Designer: Открыть в конструкторе; Visual Studio's Russian |
| Toolbox | Панель элементов |  | tool window; Visual Studio's Russian, shown every day |
| control | элемент управления |  | a UI control |
| element | элемент |  | a XAML or UI element |
| binding | привязка |  | a data binding |
| read-only | только для чтения |  |  |

### The window

| English | Русский | Keep | Note |
|---|---|---|---|
| tool window | окно инструментов |  |  |
| Explorer | Обозреватель |  | tool window: the folder's and solution's files; as Visual Studio's Обозреватель решений |
| Structure | Структура |  | tool window: the file's outline |
| stripe | полоса |  | the bars of tool window buttons down the window's sides |
| layout | макет |  | Visual Studio's Russian (Макет окна) |
| dock, float, pin | пристыковать, открепить, закрепить |  | close call: Visual Studio's Russian docks with закрепить, as it pins a tab |
| toolbar | панель инструментов |  |  |
| status bar | строка состояния |  |  |
| menu | меню |  |  |
| context menu | контекстное меню |  |  |
| dialog | диалоговое окно |  |  |
| window | окно |  |  |
| action | действие |  | an IDE command |
| shortcut | сочетание клавиш |  | a key that runs an action; Microsoft's Russian |
| keymap | схема клавиш |  | which keys run which actions; Visual Studio's схема сопоставления клавиатуры runs long |
| Welcome | Добро пожаловать |  | the start page |
| recent | последние |  | Recent Files: Последние файлы |
| What's New | Что нового |  |  |
| update | обновление (n.), обновить (v.) |  | Passenger's own update |
| Restart to Update | Перезапустить для обновления |  |  |
| download | скачать |  | Microsoft's Russian |
| install, uninstall | установить, удалить |  |  |
| sign in | войти |  |  |
| password | пароль |  |  |
| browser | браузер |  |  |

### Settings and the look

| English | Русский | Keep | Note |
|---|---|---|---|
| Settings | Настройки |  | the dialog, and its pages; close call: Microsoft's Russian names settings and options Параметры, here a code parameter's word all day |
| setting, option | настройка, параметр |  | a row of Settings |
| Apply, Cancel, OK | Применить, Отмена, ОК |  | a dialog's buttons; ОК in Cyrillic letters, as Microsoft's Russian writes it |
| Appearance | Внешний вид |  | Settings page |
| theme | тема |  |  |
| dark, light | темная, светлая |  | a theme's variant |
| color scheme | цветовая схема |  | the code's colors |
| icon theme | тема значков |  |  |
| font, font size | шрифт, размер шрифта |  |  |
| display scale | масштаб экрана |  |  |
| high contrast | высокая контрастность |  | Microsoft's Russian |
| language | язык |  | the language a person reads (Настройки \| Общие \| Язык) |
| programming language | язык |  | C#, XAML, GDScript |
| system | система |  | as in "System follows your system's languages" |

### Trust and agents

| English | Русский | Keep | Note |
|---|---|---|---|
| trusted folder | доверенная папка |  |  |
| trust | доверять |  | Trust Folder: Доверять папке |
| untrusted | недоверенный |  |  |
| agent | агент |  | a coding agent connected over MCP |
| MCP server | MCP-сервер |  |  |
| tool | инструмент |  | an agent's MCP tool |
| allow, deny | разрешить, запретить |  | an agent's question |
| Local History | Локальная история |  |  |
| change set | набор изменений |  | an entry of Local History |
| label | метка |  | Put Label |

### Git

| English | Русский | Keep | Note |
|---|---|---|---|
| repository | репозиторий |  |  |
| commit | коммит (n.), сделать коммит (v.) |  | noun and verb; decision 9: Russian developers' word, where Visual Studio's Russian writes фиксация and зафиксировать; close call |
| amend | исправить коммит |  | change the last commit |
| push | отправить |  | Visual Studio's Russian Git word (Отправить) |
| pull | извлечь |  | Visual Studio's Russian Git word (Извлечь); close call: Extract Method takes извлечь too, and developers also say пулл |
| fetch | получить |  | Visual Studio's Russian Git word (Получить) |
| branch | ветка |  | decision 9: Russian developers' word, where Visual Studio's Russian writes ветвь |
| tag | тег |  | a Git tag |
| remote | удаленный репозиторий |  |  |
| merge | слить; слияние (n.) |  |  |
| rebase | перебазировать; перебазирование (n.) |  | Visual Studio's Russian Git word |
| cherry-pick | cherry-pick | keep | as Russian developers write it |
| stash, unstash | спрятать, применить спрятанное |  | Visual Studio's Russian Git word (Спрятать все); close call: developers also keep stash |
| stage, unstage | индексировать, отменить индексирование |  | Git's index; Visual Studio's Russian (Индексированные изменения) |
| conflict | конфликт |  |  |
| resolve | разрешить |  | a conflict; allow is разрешить too, which its place tells apart |
| Accept Yours, Accept Theirs | Принять текущее, Принять входящее |  | a conflict's sides: the branch checked out, the one coming in |
| working tree | рабочее дерево |  | the files checked out |
| worktree | worktree | keep | git worktree |
| diff | различия |  | Show Diff: Показать различия |
| compare | сравнить |  | Compare Files, Compare with Branch |
| revision | ревизия |  |  |
| history | история |  | Show History, the log |
| roll back | откатить |  | Rollback Lines: put lines back as committed |
| revert | отменить коммит |  | a commit undone by a new one |
| check out | переключиться |  | a branch: Переключиться на ветку |
| clone | клонировать |  |  |
| annotate | аннотировать |  | Annotate with Git Blame |
| submodule | подмодуль |  |  |
| detached HEAD | отсоединенный HEAD |  |  |
| signing | подписывание |  | Commit Signing: Подписывание коммитов |

### Packages and tests

| English | Русский | Keep | Note |
|---|---|---|---|
| package | пакет |  | a NuGet package |
| feed | канал |  | a NuGet feed; Microsoft Learn's веб-канал, shortened; close call: developers also write фид |
| version | версия |  |  |
| vulnerability | уязвимость |  |  |
| deprecated | устаревший |  |  |
| transitive | транзитивный |  | a package another brings in |
| restore | восстановить |  | NuGet's restore |
| user secrets | секреты пользователя |  | Visual Studio's Russian (Управление секретами пользователей) |
| development certificate | сертификат разработки |  | the HTTPS one |
| test | тест |  |  |
| Unit Tests | Модульные тесты |  | tool window |
| test session | сеанс тестирования |  |  |
| continuous testing | непрерывное тестирование |  |  |
| coverage | покрытие |  | Coverage window |
| passed, failed, skipped | пройден, не пройден, пропущен |  | a test's outcome |
| step definition | определение шага |  | a Reqnroll binding |
| Step Library | Библиотека шагов |  | tool window |
| feature file, scenario, step | файл функционала, сценарий, шаг |  | Gherkin's, after its Russian keywords (Функционал, Сценарий); close call with feature-файл |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | Русский | Keep | Note |
|---|---|---|---|
| container | контейнер |  |  |
| image | образ |  | a container image |
| service | сервис |  | a Compose or .NET service; close call: Microsoft's Russian служба is first a Windows service |
| replica | реплика |  |  |
| resource | ресурс |  | an Aspire resource |
| orchestration | оркестрация |  | Add Aspire Orchestration |
| dashboard | панель мониторинга |  | Microsoft's Russian |
| logs, traces, metrics | журналы, трассировки, метрики |  | Microsoft's Russian; developers also say логи |
| structured logs | структурированные журналы |  |  |
| telemetry | телеметрия |  |  |
| endpoint | конечная точка |  |  |
| request, response | запрос, ответ |  | a database's query is запрос too |
| port | порт |  |  |
| volume | том |  | a container volume |

### Profiling

| English | Русский | Keep | Note |
|---|---|---|---|
| Performance Profiler | Профилировщик производительности |  | tool window; Visual Studio's Russian |
| profile | профилировать |  | the verb: run under the profiler |
| snapshot | моментальный снимок |  | Visual Studio's Russian |
| memory snapshot | снимок памяти |  | Get Memory Snapshot |
| heap | куча |  | Visual Studio's Russian and developers' word (управляемая куча) |
| allocation | выделение памяти |  | Visual Studio's Выделение объектов .NET; selection is выделение too, so памяти stays where the place doesn't tell them apart |
| recording | запись |  |  |

### Databases

| English | Русский | Keep | Note |
|---|---|---|---|
| database | база данных |  |  |
| DB Deck | Палуба БД |  | Passenger's database tool window: БД, the language's short form for database, and a ship's deck (decision 5) |
| connection | подключение |  | a database connection |
| connection string | строка подключения |  | Microsoft's Russian |
| table, row | таблица, строка |  |  |
| query | запрос |  |  |
| schema | схема |  |  |
| migration | миграция |  | an EF Core migration |

### Godot

| English | Русский | Keep | Note |
|---|---|---|---|
| game | игра |  | a Godot game |
| scene, node, script | сцена, узел, скрипт |  | as Godot's Russian editor names them; a dependency map's node is узел too |
| signal | сигнал |  |  |
| shader | шейдер |  |  |
| addon | дополнение |  | Passenger's Godot addon |
| export, export template | экспорт, шаблон экспорта |  |  |
| game loop | игровой цикл |  | Pause Game Loop |
| frame (game) | кадр |  | a game's frame (Next Frame: Следующий кадр) |
| Godot's editor | редактор Godot |  | the person's Godot editor |

## Added while translating

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
