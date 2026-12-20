# Glossary: Russian (ru)

Use this glossary with the [translator's guide](README.md) and the [shared decisions](decisions.md).
The Russian translation uses the neutral tag `ru`, which also covers `ru-RU` and other regional variants.

This proposal builds on the machine-generated draft. Some terms have been tried in a local Russian build.
The two naming choices for DB Deck and Hot Reload are open for review.

## Tone and conventions

**Address.** Use lowercase *вы*, *ваш*, *вам* and *вас* unless they start a sentence. Prefer a direct instruction
(*Выберите файл*, *Откройте папку*) or a short statement (*Файл удалён*, *Проект загружается*).
An infinitive often works best in a question (*Сохранить изменения?*, *Удалить файл {name}?*).

**Titles.** Use the infinitive for commands (*Собрать решение*, *Найти и заменить*) and a noun phrase for a window,
page or debugger step (*Обозреватель*, *Стек вызовов*, *Шаг с заходом*). Use the same form for neighbouring actions,
as in *Запустить*, *Начать отладку*, *Профилировать*. Reserve the polite imperative (*Откройте*) for instructions.
For a toggle, describe what changes. *Поставить или снять закладку* explains both states of *Toggle Bookmark*.

**Capitalization and spelling.** Use sentence case in titles and headings. Capitalize the first word and proper names.
Write *ё* consistently (*удалён*, *тёмная*, *Шаг вперёд*, *всё* alongside *все*).

**Names and arguments.** Leave placeholders intact. An argument can be a file name, an identifier or a phrase in
another language. Put the case ending on a noun before it (*в файле {name}*, *к проекту {project}*, *из ветки
{branch}*). Make the verb agree with that noun (*Файл {name} удалён*) or use an impersonal construction
(*Не удалось открыть «{name}»*). Keep an agent's English description intact in quotation marks.

Keep product names in Latin letters unchanged (*в Passenger*, *для .NET*, *из NuGet*). A name often follows its noun
(*пакет NuGet*, *файл C#*). Use a hyphen in established compounds such as *Git-репозиторий*, *MCP-сервер* and
*HTTP-запрос*. Only the Russian part declines (*в Git-репозитории*).

**Punctuation.** Use «…» around names and „…“ for nested quotations. Use a single ellipsis (…) when a command asks
for more input, as in *Переименовать…*. Keep fragments that form part of a longer message in the right case.

**Length.** Check short labels in the actual menu, button or tab. Prefer *Запустить* to *Начать выполнение*.
A tab beside *Изменения* can say *Отложенные*, while the command that puts changes there says *Отложить изменения…*.
Check project templates with long option labels too. These leave less room for every field in the same form.

**Numbers and plurals.** Let `{n, number}` supply the separators. Write all four Russian plural categories.

- `one` covers integers ending in 1 except those ending in 11 (*1 файл*, *21 файл*, *101 файл*).
- `few` covers integers ending in 2–4 except those ending in 12–14 (*2 файла*, *23 файла*).
- `many` covers the remaining integers (*0 файлов*, *5 файлов*, *11 файлов*, *111 файлов*).
- `other` covers fractions (*1,5 файла*).

Keep every word that changes with the number inside the plural, including the verb when needed.

```text
{count, plural, one {Удалён # файл} few {Удалено # файла} many {Удалено # файлов} other {Удалено # файла}}
```

Use `=1` when only a single selection can be named. For 21 files, `one` still needs the count. Otherwise a
confirmation can name just one file even though the operation affects all 21.

```text
Откатить изменения в {count, plural, =1 {файле {name}} one {# файле} few {# файлах} many {# файлах} other {# файлах}}?
```

For a command with no visible count, use *Удалить строку* for `=1` and *Удалить строки* for all larger selections,
including `one`. Preserve exact cases in the source such as `=0`. Inside a plural, `#` stands for the count.
Keep names such as `C#` outside the plural when possible.

## Using this glossary

- Follow Visual Studio for familiar .NET concepts such as *решение*, *точка останова* and *стек вызовов*.
  For Git, prefer the terms developers recognize in a short command, as allowed by decision 9. Use the other
  product's own terminology for its concepts, such as Godot's *сцена*, *узел* and *скрипт*.
- Use the Russian term for the sense in the note. For example, a Git commit and a database transaction have
  different commands. Keep code, command lines, identifiers and product names as written.
- The **Keep** column marks terms left in Latin letters. Respect the spelling of product names and code.
  An ordinary borrowed word can start with a capital in a title and take lowercase in a sentence.
- When choosing a familiar developer term over Visual Studio's wording, explain the choice in the note.
  Mention the alternative when the choice is close.
- Add a missing term under **Added while translating** with the resource file and key where it first occurs.

## Terms (304)

### Solutions and projects

| English | Русский | Keep | Note |
|---|---|---|---|
| solution | решение |  | a .sln or .slnx and the projects it lists; Visual Studio terminology (Обозреватель решений) |
| Solution (the Explorer's view) | Решение |  | The Explorer view that lists projects, next to Файлы. |
| project | проект |  | a .csproj or other project file |
| solution folder | папка решения |  | a folder inside a solution |
| open folder | открытая папка |  | the folder the window has open |
| file | файл |  |  |
| folder | папка |  |  |
| path | путь |  | a file's place on disk |
| item | элемент |  | a file a project includes (New Item: Новый элемент, as Visual Studio's Добавить новый элемент) |
| reference | ссылка |  | A reference to a project, package or assembly, as in Добавить ссылку. |
| target framework | целевой фреймворк |  | A .NET target such as net10.0. Целевая платформа can also suggest an operating system or CPU architecture. |
| template | шаблон |  | a project or item template |
| workload | набор компонентов .NET |  | A set of SDK components for a target such as Android. Рабочая нагрузка can suggest runtime load. |
| SDK | SDK | keep | the .NET SDK |
| runtime | среда выполнения |  | the .NET runtime |

### Build and run

| English | Русский | Keep | Note |
|---|---|---|---|
| build | сборка / собрать |  | Собрать решение is the action. Сборка can mean the build process or a .NET assembly. |
| rebuild | пересобрать |  | Rebuild Solution: Пересобрать решение |
| clean | очистить |  | Clean Solution: Очистить решение |
| run | запустить / Запуск |  | Use Запустить for the action and Запуск for the tool window. |
| run configuration | конфигурация запуска |  | what Run and Debug start |
| launch profile | профиль запуска |  | launchSettings.json's profiles |
| startup project | стартовый проект |  | The project chosen to start when you press Run. Запускаемый проект can suggest one already starting. |
| build configuration | конфигурация сборки |  | Debug or Release, and the platform |
| Debug, Release | Debug, Release | keep | the configurations' own names |
| publish | опубликовать |  |  |
| deploy | развернуть |  | Deploy to a device or host. The noun is развёртывание. In a tree view развернуть means expand. |
| output | вывод |  | a build's or a program's; Visual Studio's Output window (Вывод) |
| console | консоль |  |  |
| terminal | терминал |  | also the Terminal window. Its Local tabs take Локальный, Локальный (2), agreeing with терминал. |
| process | процесс |  | a running program's |
| program | программа |  |  |
| app | приложение |  |  |
| environment variable | переменная окружения |  | Use the same noun as in окружение for the environment passed to a process. Windows also uses переменная среды. |
| device | устройство |  | a phone, tablet or this machine |
| emulator | эмулятор |  | Android's |
| simulator | симулятор |  | an iOS simulator |

### Debugging

| English | Русский | Keep | Note |
|---|---|---|---|
| debug | Начать отладку / Отладка |  | Use Начать отладку for the toolbar and menu action, Отладка for the tool window, and отлаживать for the activity. |
| debugger | отладчик |  |  |
| breakpoint | точка останова |  | Visual Studio terminology |
| method breakpoint | точка останова в методе |  |  |
| data breakpoint | точка останова по данным |  | breaks when a value changes |
| condition | условие |  | a breakpoint's |
| tracepoint | точка трассировки |  | a breakpoint that logs a message; Visual Studio's Russian |
| exception | исключение |  |  |
| exception settings | параметры исключений |  | Visual Studio terminology (Параметры исключений) |
| watch | отслеживаемое выражение |  | An expression in the Watches window. |
| evaluate expression | вычислить выражение |  |  |
| expression | выражение |  |  |
| value | значение |  |  |
| variable | переменная |  |  |
| local variable | локальная переменная |  | also the Locals: Локальные |
| call stack | стек вызовов |  | Visual Studio terminology for the list of stack frames |
| frame (stack) | кадр стека |  | a stack frame; developers also write фрейм |
| thread | поток |  | A thread of execution, as in Visual Studio’s Потоки window. Поток can also mean a data stream. |
| step over | Шаг с обходом |  | Visual Studio terminology |
| step into | Шаг с заходом |  | Visual Studio terminology |
| step out | Шаг с выходом |  | Visual Studio terminology |
| smart step into | Шаг с выбором вызова |  | Choose which call to enter on a line. |
| run to cursor | Выполнить до курсора |  |  |
| set next statement | Перенести точку выполнения |  | Move the execution point in the debugger. |
| Just My Code | Только мой код |  | Visual Studio's Russian (Отладка \| Параметры) |
| attach to process | Подключиться к процессу |  |  |
| detach | отключиться |  |  |
| pause | приостановить |  | Pause Program |
| resume | продолжить |  | Resume Program |
| stop | остановить |  |  |
| restart | перезапустить |  |  |
| Hot Reload | Hot Reload | keep | Proposed for review under decision 8. Keep the .NET feature name in English in place of горячая перезагрузка. |
| Step Back | Шаг назад |  | goes back to a recorded moment |
| Step Forward | Шаг вперёд |  |  |
| Record Calls | Записывать вызовы |  | turns step back debugging's recording on |
| step back debugging | отладка с шагом назад |  | the feature's name; never историческая отладка, Visual Studio's Russian name for IntelliTrace's (decision 6) |
| decompile | декомпилировать |  |  |
| Compiled Code | Скомпилированный код |  | tool window: IL and decompiled C# |
| module | модуль |  | a loaded assembly (Модули) |
| symbol | символ |  | a code symbol; debug symbols |
| Live Visual Tree | Визуальное дерево |  | The visual tree of a running application. |
| Select Element | Выбрать элемент |  | picks an element in the running app |
| inspector | инспектор |  | Passenger's part inside a running app |

### Code

| English | Русский | Keep | Note |
|---|---|---|---|
| code | код |  |  |
| refactor | рефакторинг |  | Refactor This…: Рефакторинг…; Visual Studio's Быстрые действия и рефакторинг, and developers' word |
| rename | переименовать |  |  |
| extract method | Вынести в метод |  |  |
| inline | встроить |  |  |
| change signature | Изменить сигнатуру |  |  |
| safe delete | Безопасное удаление |  | Use Безопасно удалить… for the action and Безопасное удаление for the feature. |
| move | переместить |  | Move… (a type, a file) |
| pull members up / push members down | Перенести в базовый тип / Перенести в наследники |  | Move type members in the inheritance hierarchy. |
| optimize imports | Оптимизировать импорты |  | removes and sorts the usings |
| code cleanup | очистка кода |  | Visual Studio's Russian (Очистка кода) |
| reformat code | Отформатировать код |  |  |
| fixes and refactorings | исправления и рефакторинг |  | Show Fixes and Refactorings, whose list is titled so (AssistWords, FixesAndRefactorings) |
| light bulb | значок быстрых действий |  |  |
| completion | автодополнение |  | the code completion list; Russian developers' word |
| parameter info | Подсказка по параметрам |  |  |
| go to declaration | Перейти к объявлению |  |  |
| find usages | Найти использования |  | Visual Studio's Найти все ссылки would read as this glossary's reference |
| usage | использование |  |  |
| hierarchy | иерархия |  | Call Hierarchy, Type Hierarchy |
| declaration | объявление |  |  |
| definition | определение |  |  |
| implementation | реализация |  |  |
| namespace | пространство имён |  |  |
| type | тип |  | a code type (class, struct) |
| class | класс |  |  |
| interface | интерфейс |  | Visual Studio's Russian (Извлечь интерфейс) |
| struct | структура |  | Microsoft's Russian; the keyword stays struct |
| enum | перечисление |  | Microsoft's Russian; the keyword stays enum |
| member | член типа |  |  |
| method | метод |  |  |
| function | функция |  |  |
| property | свойство |  |  |
| field | поле |  |  |
| event | событие |  |  |
| parameter | параметр |  |  |
| argument | аргумент |  |  |
| attribute | атрибут |  | a C# attribute; an XML attribute is the language's own word for one |
| keyword | ключевое слово |  |  |
| statement | инструкция |  | A statement in code. Reserve оператор for an operator such as + or ==. |
| generated code | сгенерированный код |  |  |
| source generator | генератор исходного кода |  | Microsoft Learn's Russian |
| analyzer | анализатор |  | Visual Studio terminology (a project's Анализаторы node) |
| language server | языковой сервер |  |  |
| error | ошибка |  |  |
| warning | предупреждение |  |  |
| Problems | Проблемы |  | tool window |
| solution-wide analysis | анализ всего решения |  |  |
| code clones | дубликаты кода |  |  |
| Dependency Map | Карта зависимостей |  | tool window |

### The editor

| English | Русский | Keep | Note |
|---|---|---|---|
| editor | редактор |  |  |
| tab | вкладка |  | an editor's tab |
| split | Разделить |  |  |
| caret | курсор |  | the text cursor |
| selection | выделение |  |  |
| line | строка |  | a line of text |
| column | столбец |  | a column of text or of a table |
| line break | перевод строки |  |  |
| indent | отступ |  | indentation |
| whitespace | пробельные символы |  |  |
| soft wrap | перенос длинных строк |  | Wrap long lines without inserting line breaks. |
| collapse, expand | свернуть, развернуть |  | folding |
| bookmark | закладка |  |  |
| gutter | боковое поле редактора |  |  |
| encoding | кодировка |  | a file's |
| undo, redo | отменить, повторить |  |  |
| copy, paste, cut | копировать, вставить, вырезать |  |  |
| save, save all | сохранить, сохранить всё |  |  |
| open, close | открыть, закрыть |  |  |
| reload | перезагрузить |  |  |
| delete | удалить |  | a file, a row: gone |
| remove | убрать |  | Use убрать when the item remains on disk, as in Убрать из проекта. Use удалить when deleting it. |
| add | добавить |  |  |
| new | создать |  | New File: Создать файл, as Visual Studio's Файл \| Создать |
| duplicate | дублировать |  |  |
| comment | комментарий |  | a code comment |
| find, replace | найти, заменить |  |  |
| find in files | Найти в файлах |  | Visual Studio's Russian |
| find action | Найти действие |  |  |
| go to | Перейти к |  | Go to File: Перейти к файлу, Go to Line: к строке, Go to Symbol: к символу |
| navigate | Навигация |  | the menu |
| preview | предпросмотр |  |  |
| designer | конструктор |  | View Designer: Открыть в конструкторе; Visual Studio's Russian |
| Toolbox | Панель элементов |  | tool window; Visual Studio terminology |
| control | элемент управления |  | a UI control |
| element | элемент |  | a XAML or UI element |
| binding | привязка данных |  | Use Привязки данных for the Problems tab. Shorten to привязка when the context is clear. |
| read-only | только для чтения |  |  |

### The window

| English | Русский | Keep | Note |
|---|---|---|---|
| tool window | окно инструментов |  |  |
| Explorer | Обозреватель |  | tool window: the folder's and solution's files; as Visual Studio's Обозреватель решений |
| Structure | Структура |  | tool window: the file's outline |
| stripe | боковая панель |  | The strip of tool window buttons. |
| layout | расположение окон |  |  |
| dock, float, pin | Пристыковать / Поверх главного окна / Закрепить |  | View Mode uses На панели, Поверх главного окна, В отдельном окне and Во вкладке редактора. |
| toolbar | панель инструментов |  |  |
| status bar | строка состояния |  |  |
| menu | меню |  |  |
| context menu | контекстное меню |  |  |
| dialog | диалоговое окно |  |  |
| window | окно |  |  |
| action | действие |  | an IDE command |
| shortcut | сочетание клавиш |  | a key that runs an action; Microsoft's Russian |
| keymap | Схема сочетаний клавиш |  |  |
| Welcome | Добро пожаловать |  | the start page |
| recent | Недавние |  |  |
| What's New | Что нового |  |  |
| update | Обновить |  |  |
| Restart to Update | Перезапустить и обновить |  |  |
| download | скачать |  | Microsoft's Russian |
| install, uninstall | установить, удалить |  |  |
| sign in | войти |  |  |
| password | пароль |  |  |
| browser | браузер |  |  |

### Settings and the look

| English | Русский | Keep | Note |
|---|---|---|---|
| Settings | Настройки |  | Use Настройки for the dialog and its pages. Параметр can also mean a parameter in code. |
| setting, option | настройка, параметр |  | a row of Settings |
| Apply, Cancel, OK | Применить, Отмена, ОК |  | a dialog's buttons; ОК in Cyrillic letters, as Microsoft's Russian writes it |
| Appearance | Внешний вид |  | Settings page |
| theme | тема |  |  |
| dark, light | тёмная, светлая |  |  |
| color scheme | цветовая схема |  | the code's colors |
| icon theme | тема иконок |  |  |
| font, font size | шрифт, размер шрифта |  |  |
| display scale | масштаб интерфейса |  |  |
| high contrast | высокая контрастность |  | Microsoft's Russian |
| language | язык |  | the language a person reads (Настройки \| Общие \| Язык) |
| programming language | язык программирования |  |  |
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
| repository | репозиторий |  | Git repository → Git-репозиторий. Only the Russian part declines, as in *в Git-репозитории*. |
| commit | коммит / закоммитить |  | Use Закоммитить… in a menu, Закоммитить on the button, Коммит for the tool window and создать коммит in prose. |
| amend | Изменить последний коммит |  | Use Дополнить on the Commit checkbox. It amends the last commit. |
| push | Запушить |  | Use Закоммитить и запушить… for Commit and Push… and Запушить принудительно for Force Push. In prose, отправить коммиты. |
| pull | Спуллить |  | Reserved for a Git Pull action. Keep Обновить проект… for Update Project and Скачать for a container image. |
| fetch | Получить изменения (Fetch) |  | Keep Fetch in the label to distinguish it from Pull. Fetch alone is fine in status messages. |
| branch | ветка |  | decision 9: Russian developers' word, where Visual Studio's Russian writes ветвь |
| tag | тег |  | a Git tag |
| remote | удалённый репозиторий |  | In the remotes dialog, Убрать из списка… removes the local reference. The repository itself stays intact. |
| merge | Слияние |  | Use Слить «{branch}» в «{current}» for a branch action and выполнить слияние in prose. |
| rebase | rebase | keep | Keep the Git command recognizable alongside cherry-pick. Use Rebase at the start of a title, Продолжить rebase and Прервать rebase in commands. |
| cherry-pick | cherry-pick | keep | as Russian developers write it |
| stash, unstash | Отложить изменения / Вернуть отложенные |  | Use Отложенные for the Stashes tab beside Изменения. Keep git stash in code. |
| stage, unstage | Добавить в индекс / Убрать из индекса |  | В индекс and Из индекса for short actions. |
| conflict | конфликт |  |  |
| resolve | Разрешить конфликт |  |  |
| Accept Yours, Accept Theirs | Принять текущую версию / Принять входящую версию |  | Use Принять текущую and Принять входящую on buttons. |
| working tree | рабочая копия |  | The files on disk, including uncommitted changes. Сравнить с рабочей копией makes the comparison target clear beside commands for a separate worktree. |
| worktree | worktree | keep | Use for Git worktree management, as in Новый worktree, Открыть worktree and Удалить worktree. |
| diff | различия |  | Show Diff: Показать различия |
| compare | сравнить |  | Compare Files, Compare with Branch |
| revision | ревизия |  |  |
| history | история |  | Show History, the log |
| roll back | Откатить изменения |  |  |
| revert | Отменить изменения коммита |  | Creates an inverse commit. Distinguish from reset and roll back. |
| check out | Переключиться на ветку |  |  |
| clone | клонировать |  |  |
| annotate | Показать авторов строк |  | Display the author of each line using git blame. |
| submodule | подмодуль |  |  |
| detached HEAD | detached HEAD | keep | Keep the state as Git reports it so the label matches the terminal. |
| signing | подпись коммитов |  |  |

### Packages and tests

| English | Русский | Keep | Note |
|---|---|---|---|
| package | пакет |  | a NuGet package |
| feed | источник пакетов |  | A NuGet source. |
| version | версия |  |  |
| vulnerability | уязвимость |  |  |
| deprecated | устаревший |  |  |
| transitive | транзитивный |  | a package another brings in |
| restore | восстановить |  | NuGet's restore |
| user secrets | секреты пользователя |  | Visual Studio's Russian (Управление секретами пользователей) |
| development certificate | сертификат разработки |  | the HTTPS one |
| test | тест |  |  |
| Unit Tests | Юнит-тесты |  | A short tool window title. Use юнит-тест in the singular to match the project template. |
| test session | тестовая сессия |  | Unit Test Session → сессия юнит-тестов. |
| continuous testing | непрерывное тестирование |  |  |
| coverage | покрытие кода |  |  |
| passed, failed, skipped | пройден, не пройден, пропущен |  | a test's outcome |
| step definition | определение шага |  | a Reqnroll binding |
| Step Library | Библиотека шагов |  | tool window |
| feature file, scenario, step | файл сценариев (.feature), сценарий, шаг |  |  |
| Given, When, Then | Given, When, Then | keep | Gherkin's keywords |

### Containers, services and the web

| English | Русский | Keep | Note |
|---|---|---|---|
| container | контейнер |  |  |
| image | образ |  | a container image |
| service | сервис |  | A Compose or .NET service. Use служба for a Windows service. |
| replica | реплика |  |  |
| resource | ресурс |  | an Aspire resource |
| orchestration | оркестрация |  | Add Aspire Orchestration |
| dashboard | Дашборд |  | The Aspire Dashboard. The short label fits on a tab and distinguishes it from the IDE’s own panels. |
| logs, traces, metrics | логи, трейсы, метрики |  | The three Aspire telemetry signals. Use these short labels together. Reserve журнал for the IDE log and трассировка for tracing as an activity. |
| structured logs | структурированные логи |  |  |
| telemetry | телеметрия |  |  |
| endpoint | эндпоинт |  | An address or route exposed by a service. Эндпоинт fits the tool window stripe and is recognizable in API discussions. |
| request, response | запрос, ответ |  | a database's query is запрос too |
| port | порт |  |  |
| volume | том |  | a container volume |

### Profiling

| English | Русский | Keep | Note |
|---|---|---|---|
| Performance Profiler | Профилировщик |  |  |
| profile | профилировать |  | the verb: run under the profiler |
| snapshot | снимок |  |  |
| memory snapshot | снимок памяти |  | Get Memory Snapshot |
| heap | куча |  | Visual Studio's Russian and developers' word (управляемая куча) |
| allocation | выделение памяти |  | Visual Studio's Выделение объектов .NET; selection is выделение too, so памяти stays where the place doesn't tell them apart |
| recording | запись |  |  |

### Databases

| English | Русский | Keep | Note |
|---|---|---|---|
| database | база данных |  |  |
| DB Deck | Панель БД |  | Proposed exception to decision 5. Палуба suggests a ship in Russian. Use в окне «Панель БД» in prose. |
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
| Pop / Apply / Drop | Применить и удалить / Применить / Удалить |  | VcsWords.resx, PopStash, ApplyStash, DropStash. Pop removes the stash after applying it successfully. |
| Yours / Theirs | Текущая / Входящая |  | GitWords.resx, ColumnYours, ColumnTheirs. The conflict dialog uses the same sides as Accept Yours and Accept Theirs. |
| Healthy / Unhealthy / Degraded | Исправен / Неисправен / Работает с ограничениями |  | ToolWindowWords.resx, HealthHealthy, HealthUnhealthy, HealthDegraded. Running describes a separate process state. |
| Commit / Roll Back | Зафиксировать / Откатить |  | ActionTitles.resx, DatabaseCommit, DatabaseRollback. These commands apply to SQL transactions. |
| test double | тестовый двойник |  | ActionTitles.resx, FillArgumentsWithDoubles. |
| Signposts | Подсказки над кодом |  | SettingsWords.resx, SignpostsLabel. The rows above C# declarations. Individual settings name the information shown. |
| Production Connection | Боевая база данных |  | ActionTitles.resx, DatabaseProduction. Use боевая БД on compact badges and Боевая БД — подтверждать запись in the access selector. |
| Live Templates | Шаблоны кода |  | SettingsWords.resx, LiveTemplatesPage. Editor snippets with editable fields. |
| Quit Passenger | Выйти из Passenger |  | ActionTitles.resx, QuitPassenger. The macOS application menu. File → Exit remains Выход on other platforms. |
| design-time build | сборка во время разработки |  | BuildWords.resx, WaitingForDesignTime. Project evaluation for the IDE. |
| Native AOT | Native AOT | keep | AssistWords.resx, RequiredAheadOfTime. Keep the .NET feature name and word order. |
| snapshot point | точка захвата состояния |  | DebuggingWords.resx, KindSnapshotPoint. Use Делать снимки на этой строке for Toggle Snapshot Point. |
| record | запись |  | AssistWords.resx, TemplateRecord. C# type, as in Microsoft Learn. The keyword stays record. |
| Generated by the Build | Сгенерированные файлы |  | ExplorerWords.resx, BuildsCode. The group under Dependencies. The file tip explains when it is generated. |
| Folding | Сворачивание кода |  | MenuTitles.resx, Folding. Use the same name for the submenu and the Code Folding settings page. |
| Unwrap | Убрать внешнюю конструкцию |  | ActionTitles.resx, Unwrap. Keep the body at the caret. For nested choices use Оставить содержимое «{name}». |
| Sign-off | Sign-off | keep | ToolWindowWords.resx, SignOff. The checkbox adds a `Signed-off-by` line. Reserve Подпись for signing with a key. |
| New Branch… | Создать ветку… |  | ActionTitles.resx, NewBranch. |
| Reset Current Branch to Here | Откатить ветку до этого коммита |  | ToolWindowWords.resx, ResetToHere. Git log submenu only. Keep сброс for reset modes and the confirmation dialog. |
| IDE log | журнал IDE |  | WindowWords.resx, ErrorsCaught. Use Журнал for the tab. |
| Go to Everything / Search Everywhere | Поиск везде |  | NavigationWords.resx, GoToEverything and ActionTitles.resx, GoToEverything. The popup and the action share a name. |
| Inspect This… | Анализ символа… |  | ActionTitles.resx, InspectThis. Shows a choice of calls, types and value flow at the caret. |
| Toggle Bookmark | Поставить или снять закладку |  | ActionTitles.resx, ToggleBookmark. |
| Bindings | Привязки данных |  | ToolWindowWords.resx, BindingsTab. The Problems tab for data binding failures. |
| terminal session | сессия терминала |  | ActionTitles.resx, NewTerminalSession. |
| Allow for This Session | Разрешить на эту сессию |  | McpWords.resx, AllowForSession. An MCP permission. |
| debugging session | сеанс отладки |  | DebuggingWords.resx, DebuggingSessionEnded. |
