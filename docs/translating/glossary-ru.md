# Glossary: Russian (ru)

Use this glossary with the [translator's guide](README.md) and the [shared decisions](decisions.md).
The Russian translation uses the neutral tag `ru`, which also covers `ru-RU` and other regional variants.

This glossary builds on the machine-generated draft. Some terms have been tried in a local Russian build.

## Tone and conventions

**Address.** Use lowercase *вы*, *ваш*, *вам* and *вас* unless they start a sentence. Prefer a direct instruction
(*Выберите файл*, *Откройте папку*) or a short statement (*Файл удалён*, *Проект загружается*).
An infinitive often works best in a question (*Сохранить изменения?*, *Удалить файл {name}?*).

**Titles.** Use the infinitive for commands (*Собрать решение*, *Найти и заменить*) and a noun phrase for a window,
page or debugger step (*Обозреватель*, *Стек вызовов*, *Шаг с заходом*). Use the same form for neighbouring actions,
as in *Запустить*, *Начать отладку*, *Профилировать*. Reserve the polite imperative (*Откройте*) for instructions.
For a toggle, describe what changes. *Поставить или снять закладку* explains both states of *Toggle Bookmark*.
Breakpoint commands keep Visual Studio's shorter *Переключить точку останова*.

**Capitalization and spelling.** Use sentence case in titles and headings. Capitalize the first word and proper names.
Write *ё* consistently (*удалён*, *тёмная*, *Шаг вперёд*, *всё* alongside *все*).

**Names and arguments.** Leave placeholders intact. An argument can be a file name, an identifier or a phrase in
another language. Put the case ending on a noun before it (*в файле {name}*, *к проекту {project}*, *из ветки
{branch}*). Make the verb agree with that noun (*Файл {name} удалён*) or use an impersonal construction (*Не удалось
открыть «{name}»*). When the argument's case or gender is not known, set it apart: after a colon (*Перемещено в
{folder}: {names}*) or in quotation marks after a noun. Keep an agent's English description intact in quotation marks.

An argument can also be a phrase Passenger translates elsewhere. Look that phrase up and read the two together, so its
noun is not said twice (*{registry} не отвечает* where the name is already *Реестр Unity*).

- A command's title is an infinitive. Quote it after its noun: *Действие «{what}» не применено*.
- A menu or settings path never declines. Put it in parentheses after a noun, *в настройках ({place})*, or after a
  colon, *Включить её можно здесь: {place}*.

Keep product names in Latin letters unchanged (*в Passenger*, *для .NET*, *из NuGet*). A name often follows its noun
(*пакет NuGet*, *файл C#*). Use a hyphen in established compounds such as *Git-репозиторий*, *MCP-сервер* and
*HTTP-запрос*. Only the Russian part declines (*в Git-репозитории*).

**Punctuation.** Use «…» around names and „…“ for nested quotations. Quote a command, setting or window by its exact
title, with its noun before it (*команда «Найти в файлах»*, *в окне «Обозреватель»*); only the noun declines. Use a
single ellipsis (…) when a command asks for more input, as in *Переименовать…*. Keep fragments that form part of a
longer message in the right case.

**Length.** Check short labels in the actual menu, button or tab. Prefer *Запустить* to *Начать выполнение*.
A tab beside *Изменения* can say *Отложенные*, while the command that puts changes there says *Отложить изменения…*.
Check project templates with long option labels too. These leave less room for every field in the same form.
A narrow column title can be abbreviated when its tip explains it (*Цикл. сложность*, *Глубина наслед.*).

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

A duration comes with its unit abbreviated (*5 с*, *1 мин*, *2 ч*), so it can follow any preposition (*за {limit}*,
*спустя {waited}*). `tools/cldr.py` writes these units.

## Using this glossary

- Take the word Russian developers say. Visual Studio's Russian is one source, not the standard: keep its word where
  developers use it too, such as *решение*, *точка останова* and *стек вызовов*, and pass over one that reads as a
  literal translation.
  For Git, prefer the terms developers recognize in a short command, as allowed by decision 9. Use the other
  product's own terminology for its concepts, such as Godot's *сцена*, *узел* and *скрипт*.
- Use the Russian term for the sense in the note. For example, a Git commit and a database transaction have
  different commands. Keep code, command lines, identifiers and product names as written.
- The **Keep** column marks terms left in Latin letters. Respect the spelling of product names and code.
  An ordinary borrowed word can start with a capital in a title and take lowercase in a sentence.
- Where the chosen word is not Visual Studio's, explain the choice in the note.
  Mention the alternative when the choice is close.
- Add a missing term under **Added while translating** with the resource file and key where it first occurs.
  Choose the table of its area. One English word can have a row in several areas, one for each sense.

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
| SDK | SDK | keep | the .NET SDK; write .NET SDK in this order, never SDK .NET |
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
| stop | остановить |  | Detach is отключиться, abort (a merge) прервать, cancel отмена. |
| restart | перезапустить |  |  |
| Hot Reload | горячая перезагрузка |  | Microsoft's Russian name for the .NET feature (decision 8). Use Горячая перезагрузка in a heading and при горячей перезагрузке in prose. |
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
| member | член типа |  | Not элемент, which is an item and a XAML element. Never член alone: its forms are under Added while translating (Code, Databases, Godot). |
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
| gutter | боковое поле |  | The strip beside the text. Add редактора only where a reader could take it for another panel. |
| encoding | кодировка |  | a file's |
| undo, redo | отменить, повторить |  |  |
| copy, paste, cut | копировать, вставить, вырезать |  |  |
| save, save all | сохранить, сохранить всё |  |  |
| open, close | открыть, закрыть |  |  |
| reload | перезагрузить |  |  |
| delete | удалить |  | a file, a row: gone |
| remove | убрать |  | Use убрать when the item remains on disk, as in Убрать из проекта. Use удалить when deleting it, a saved connection, a breakpoint and a migration included. |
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
| layout | расположение окон |  | The tool windows' places. A UI framework's layout pass is компоновка. |
| dock, float, pin | Пристыковать / Поверх главного окна / Закрепить |  | View Mode uses На панели, Поверх главного окна, В отдельном окне and Во вкладке редактора. |
| toolbar | панель инструментов |  |  |
| title bar | заголовок окна |  |  |
| status bar | строка состояния |  |  |
| menu | меню |  |  |
| context menu | контекстное меню |  |  |
| dialog | диалоговое окно |  |  |
| window | окно |  |  |
| action | действие |  | an IDE command |
| shortcut | сочетание клавиш |  | a key that runs an action; Microsoft's Russian |
| keymap | Схема сочетаний клавиш |  | One named set, such as Visual Studio. The Settings page is Сочетания клавиш. |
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
| cherry-pick | cherry-pick | keep | Git's own command name, kept beside rebase. Developers also say черри-пик. |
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
| logs, traces, metrics | логи, трейсы, метрики |  | The three Aspire telemetry signals. Use these short labels together. Use журнал for one program's output in a tab or file (the IDE, a container, an Aspire resource, Git) and трассировка for tracing as an activity. |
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
| snapshot | снимок |  | A state kept at one moment: the debugger's, the memory's, EF Core's model. The profiler's own is запись; see Added while translating. |
| memory snapshot | снимок памяти |  | Get Memory Snapshot: Сделать снимок памяти |
| heap | куча |  | Visual Studio's Russian and developers' word (управляемая куча) |
| allocation | выделение памяти |  | Visual Studio's Выделение объектов .NET; selection is выделение too, so памяти stays where the place doesn't tell them apart |
| recording | запись |  |  |

### Databases

| English | Русский | Keep | Note |
|---|---|---|---|
| database | база данных |  |  |
| DB Deck | Панель БД |  | Russian follows the same exception to decision 5 as Chinese. Палуба suggests a ship in Russian. Use в окне «Панель БД» in prose. |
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

### General

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| Pop / Apply / Drop | Применить и удалить / Применить / Удалить |  | VcsWords.resx, PopStash, ApplyStash, DropStash. Pop removes the stash after applying it successfully. |
| Yours / Theirs | Текущая / Входящая |  | GitWords.resx, ColumnYours, ColumnTheirs. The conflict dialog uses the same sides as Accept Yours and Accept Theirs. |
| Healthy / Unhealthy / Degraded | Исправен / Неисправен / Работает с ограничениями |  | ToolWindowWords.resx, HealthHealthy, HealthUnhealthy, HealthDegraded. Running describes a separate process state. |
| Commit / Roll Back | Зафиксировать / Откатить |  | ActionTitles.resx, DatabaseCommit, DatabaseRollback. These commands apply to SQL transactions. |
| test double | тестовый двойник |  | ActionTitles.resx, FillArgumentsWithDoubles. What a mocking library makes; in a command's name just двойник. A fake is фейк. |
| Signposts | Подсказки над кодом |  | SettingsWords.resx, SignpostsLabel. The rows above C# declarations. Individual settings name the information shown. |
| Production Connection | Боевая база данных |  | ActionTitles.resx, DatabaseProduction. Use боевая БД on compact badges and Боевая БД — подтверждать запись in the access selector. |
| Live Templates | Шаблоны кода |  | SettingsWords.resx, LiveTemplatesPage. Editor snippets with editable fields. |
| Quit Passenger | Выйти из Passenger |  | ActionTitles.resx, QuitPassenger. The macOS application menu. File → Exit remains Выход on other platforms. |
| design-time build | design-time сборка |  | BuildWords.resx, WaitingForDesignTime. MSBuild run for the IDE to learn a project's files and references, with no output. Design-time stays in English, as in design-time фабрика. Not сборка во время разработки, which reads as any build a developer makes. |
| Native AOT | Native AOT | keep | AssistWords.resx, RequiredAheadOfTime. Keep the .NET feature name and word order. |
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
| Allow Once / Allow until Close / Allow Always | Разрешить один раз / Разрешить до закрытия / Разрешить всегда |  | McpWords.resx, AllowUntilClose. The answers to an agent's tool question, four buttons in one row. Until this window closes; the text under the question says so in full. |
| debugging session | сеанс отладки |  | DebuggingWords.resx, DebuggingSessionEnded. |
| Trash | Корзина |  | EditorWords.resx, DeletedOutright. Capitalized, as macOS and Windows write it. |
| Toggle Breakpoint | Переключить точку останова |  | ActionTitles.resx, ToggleBreakpoint. Visual Studio's wording, shorter than the bookmark's. |
| agent session | сессия агента |  | AgentWords.resx, ConnectedAgents. See session. |
| tenant | тенант |  | DatabaseWords.resx, TenantLabel. Microsoft Entra ID's. |
| resource service | служба ресурсов |  | AspireWords.resx, LoopbackOnly. Aspire's own; other services are сервисы. |
| container engine | движок контейнеров |  | ContainerWords.resx, EngineDidNotAnswer. Docker or Podman. Not механизм. |
| host | хост |  | DatabaseWords.resx, TrustHostKey. SSH's host key and Passenger's project host. Not узел, which is a Godot node. |
| hit (a breakpoint) | срабатывание |  | DebuggingWords.resx, RemoveOnceHit. Not попадание. |
| severity | уровень серьёзности |  | AssistWords.resx, SeverityMayFollow. A diagnostic's. Not важность. A vulnerability has a word of its own below. |
| highlighted error | подсвеченная ошибка |  | ActionTitles.resx, NextError. выделение is the selection. |
| Timeline | Хронология |  | ToolWindowWords.resx, TimelineTab. The Debug window's tab. |
| region (the window's) | область окна |  | ActionTitles.resx, NextRegion. The part of the window that has the keys. |
| region (code) | область #region |  | ActionTitles.resx, GoToRegion. регион is a cloud region, such as AWS. |
| schema diagram | диаграмма схемы |  | ActionTitles.resx, DatabaseDiagram. схема alone is the schema itself. |
| extract interface | извлечь интерфейс |  | ActionTitles.resx, ExtractInterface. Visual Studio's Russian. A method is вынести в метод. |
| Surround With… | Обернуть… |  | ActionTitles.resx, SurroundWith. |
| mobile edits | мобильные правки |  | ActionTitles.resx, MakeMobileEdits. A mobile project's missing settings, not any change. |
| explicit test | явный тест (Explicit) |  | TestingWords.resx, ExplicitNotRun. NUnit's and xUnit's mark. Keep the English word beside it. |
| test runner | средство запуска тестов |  | TestingWords.resx, RunnerGaveNoReason. |
| the person | пользователь |  | VcsWords.resx, PersonGaveNot. Passenger's user, as agents' messages name them. Not человек. |
| this machine | этот компьютер |  | DebuggingWords.resx, OnThisMachine. Podman keeps its own машина (podman machine). |
| icon | значок / иконка |  | SettingsWords.resx, PlainFolderIconsLabel. Use значок in the interface and иконка for an icon theme's icons. |
| session | сессия / сеанс |  | ToolWindowWords.resx, CloseSession; DebuggingWords.resx, DebuggingSessionEnded. Use сессия for a workspace the user opens and returns to (a terminal, a set of unit tests, an agent's work). Use сеанс for one run of a tool or a connection, from its start to its end (debugging, profiling, a sign-in, the desktop, Passenger's own run). |
| uniform (a shader's) | uniform-переменная |  | GodotDefinedWords.resx, UniformOf. Not униформа, which is clothing. A shader parameter is параметр шейдера. |
| paused (a program) | приостановлено |  | ToolWindowWords.resx, PartPaused. The same neuter form in the toolbar, the tab and the status bar. A container is Приостановлен. |
| Desktop | Десктоп |  | TemplateWords.resx, FamilyDesktop. A kind of app beside Веб, and this computer as a place to run. In prose, настольное приложение. Рабочий стол is only the system's desktop. |
| Postfix Completion | постфиксное автодополнение |  | SettingsWords.resx, EnablePostfix. The settings page is Постфиксные шаблоны, which fits the page list. |
| autoload | автозагрузка |  | GodotWording.resx, AutoloadsSection. Godot's. Put the noun before a name: Автозагрузка {name} оставлена глобальной. |
| cyclomatic complexity | цикломатическая сложность |  | CodeMetricsWords.resx, CyclomaticComplexity. Цикл. сложность in the column title. |
| class coupling | связанность классов |  | CodeMetricsWords.resx, ClassCoupling. Связанность in the column title. |
| screenshot | снимок экрана |  | CommandLineWords.resx, McpNoScreenshot. Not снимок alone. |

### Debugging

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| moment (step back) | момент |  | ToolWindowWords.resx, MomentColumn. A recorded point of the run that Step Back goes to. Прошлый момент for a past one; шаг stays for the debugger's steps. |
| live stop | текущая остановка |  | ActionTitles.resx, ShowLiveStop. Where the program really stands, as opposed to a past moment (прошлый момент). Not живая. |
| log message (a tracepoint's) | сообщение журнала |  | DebuggingWords.resx, LogMessage. What a tracepoint writes to the console. |
| hit count | число срабатываний |  | DebuggingWords.resx, HitCount. A breakpoint's. Microsoft Learn writes счётчик попаданий; follow hit (срабатывание). |
| bind (a breakpoint) | привязать |  | DebuggerWords.resx, PageNotLoadedCode. A breakpoint finds its code. A XAML binding is привязка данных, a Gherkin step's is определение шага. |
| mute breakpoints | Отключить точки останова |  | ActionTitles.resx, MuteBreakpoints. All of them at once. Not заглушить. The game's sound is выключить звук. |
| user code / external code | код пользователя / внешний код |  | DebuggingWords.resx, UserCode. Just My Code's terms. Address the person as ваш код in messages. Not пользовательский, which reads as custom. An exception breakpoint asks where: Исключение возникло / Исключение обработано, then В коде пользователя, Во внешнем коде, Нигде. |
| caught / unhandled (exception) | перехвачено / необработанное |  | DebuggingWords.resx, Unhandled. Not поймано. A raw string literal is необработанный too: keep its noun beside it. |
| throw (an exception) | выбросить / выброс |  | ActionTitles.resx, StepBackToThrow. Исключение выброшено, Шаг назад к выбросу исключения. The debugger's console keeps Visual Studio's Вызвано исключение, the exception settings возникло. Not брошено. |
| managed code | управляемый код |  | DebuggerWords.resx, NoAbortOutsideManagedCode. Runs under the CLR. Pairs with машинный код (native code). |
| native code | машинный код |  | DebuggerWords.resx, FrameManagedToNative. Microsoft's Russian. A native app or window is нативное; Native AOT stays. |
| evaluate / evaluation | вычислить / вычисление |  | DebuggerWords.resx, AnEvaluation. An expression's, and MSBuild's of a project. Not оценка. Implicit evaluation is неявное вычисление. |
| box, unbox | упаковать, распаковать |  | DebuggerWords.resx, ValueNotBoxed. Value types, as in Microsoft Learn. A packaged Windows app is упакованное приложение, an archive распаковать too. |
| debuggee | отлаживаемая программа |  | DebuggerWords.resx, StringNotMade. Not отлаживаемый процесс where a program is meant. |
| debug relay | ретранслятор отладки |  | DeviceWords.resx, NoRelayPort. Passenger's part inside an app on a device. Not реле. |
| hook | хук |  | BddWords.resx, Hooks. Reqnroll's hooks, Git's, .NET startup hooks (хук запуска). Not перехватчик or обработчик, which is an event handler. |
| update handler (Hot Reload) | обработчик обновлений |  | DebuggingWords.resx, UpdateHandlerFailed. MetadataUpdateHandler's code in the app. Not an event handler and not the app's updater. |
| Edit and Continue | «Изменить и продолжить» |  | SettingsWords.resx, HotReloadWhileDebuggingLabel. The Visual Studio feature under Hot Reload while debugging. Learn's wording varies; keep this one. |
| symbol server | сервер символов |  | SettingsWords.resx, SymbolServersLabel. Serves PDB files. PDB stays in Latin letters. |
| assembly | сборка |  | WindowWords.resx, Assemblies. A .dll. Build is сборка too: write сборка .NET, файл сборки or собрать where both could be read. |
| top-level statements | инструкции верхнего уровня |  | CompilerNames.resx, TopLevelStatements. C#'s. Learn writes операторы верхнего уровня, but a statement is инструкция in this glossary. |
| stack trace | трассировка стека |  | DebuggingWords.resx, StackTraceCaption. An exception's text as .NET writes it. The debugger's window is Стек вызовов. |
| snapshot (the debugger's) | снимок |  | DebuggingWords.resx, SnapshotSaid. The stack and values read at a hit while the program goes on. |
| snapshot point, method snapshot point | точка снимка, точка снимка в методе |  | DebuggingWords.resx, KindSnapshotPoint. Beside точка останова and точка трассировки. Use Делать снимки на этой строке for Toggle Snapshot Point. Not точка захвата состояния. |
| take a snapshot | сделать снимок |  | DebuggingWords.resx, TakeSnapshot. Создание снимка for the work under way. Получить is for data asked of another program. |

### Code

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| fake | фейк |  | ActionTitles.resx, CreateFake. A class Create Fake writes to stand in for an interface or class in tests; the word developers say. Not подделка; двойник is a test double. The Fakes folder keeps its name. |
| callers, callees | вызывающие, вызываемые |  | ToolWindowWords.resx, Callers. Call Hierarchy's tabs. Not абоненты. |
| supertypes, subtypes | базовые типы, производные типы |  | ToolWindowWords.resx, Supertypes. Type Hierarchy. Not супертипы, подтипы. |
| inheritors | наследники |  | AssistWords.resx, Inheritors. Same noun as in Перенести в наследники; a type itself is производный. |
| override, overload | переопределение, перегрузка |  | ActionTitles.resx, NextOverload. Two different things; never swap them. A setting that overrides another also переопределяет. |
| members (a title), members of {type} | Члены типа, члены типа {type} |  | AssistWords.resx, Members. Also члены класса, члены интерфейса where the kind is known. Not Члены, not члены {type}. |
| enum member | член перечисления |  | AssistWords.resx, CompletionKindEnumMember. Not элемент перечисления. |
| static, public, instance member | статический член, открытый член, член экземпляра |  | DebuggerWords.resx, StaticMembersRow. An adjective is enough: типа may be left out. |
| virtual member, a member that can be overridden | виртуальный член, переопределяемый член |  | ExtensionWords.resx, CreateFakeWhere. |
| members to pull up, to push down, to form interface | что перенести в базовый тип, что перенести в наследники, что включить в интерфейс |  | AssistWords.resx, MembersToPullUp. Where the person chooses members, name the act and leave члены out. |
| already has a member {name} | имя {name} уже занято |  | ExtensionWords.resx, MemberNamedAlready. В типе {type}, в скрипте. Not уже есть член. |
| code-behind | code-behind | keep | WindowWords.resx, NoCodeBehind. Keep: файл code-behind. Not код программной части, which Visual Studio's Russian writes and nobody says. |
| usings | директивы using |  | AssistWords.resx, SortedUsings. using stays in Latin letters. The action's name keeps импорты (Оптимизировать импорты). |
| raw string literal | необработанный строковый литерал |  | AssistWords.resx, RawStringCannotSay. Microsoft Learn's Russian. Not сырая строка. |
| primary constructor | первичный конструктор |  | ExtensionWords.resx, PrimaryParameterOf. C#'s. Learn uses both первичный and основной; keep первичный, as основной reads as main. |
| type parameter | параметр типа |  | AssistWords.resx, CompletionKindTypeParameter. A generic's. Not типовой параметр. |
| sealed | запечатанный |  | Refusals.resx, FakeNeedsSeam. A class or member that cannot be overridden. Not закрытый: that is private or closed. |
| occurrence | вхождение |  | ActionTitles.resx, NextOccurrence. Next/Previous Occurrence, Select All Occurrences. A search result is совпадение (match). |
| cognitive complexity | когнитивная сложность |  | SettingsWords.resx, SignpostComplexityLabel. Not the same metric as цикломатическая сложность. |
| Maintainability Index | индекс сопровождаемости |  | CodeMetricsWords.resx, Maintainability. Сопровождаемость in the column title. Learn has no settled word (индекс поддерживаемости, ремонтопригодности). |
| parameter name hints, type hints | подсказки имён параметров, подсказки типов |  | SettingsWords.resx, ParameterHintsLabel. Drawn inside the code. Signposts are Подсказки над кодом, a tip is подсказка too. |
| start tag, end tag | начальный тег, конечный тег |  | XmlWords.resx, EndTagUnmatched. XML and HTML. A Git tag and an image's are тег too. |
| Value Origins, Value Destinations | Источники значения, Получатели значения |  | WindowWords.resx, ValueOrigins. Where a value comes from and where it goes. A NuGet feed is источник пакетов. |
| resolve (a name) | разрешить |  | XamlDiagnosticWords.resx, CannotResolveSymbol. Не удаётся разрешить символ «{name}», as Visual Studio writes it. A Git conflict's is разрешить too; allow also. |

### XAML, designers and diagrams

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| markup extension | расширение разметки |  | XamlWords.resx, MarkupExtension. {Binding}, {StaticResource}. Not an IDE extension. |
| converter | преобразователь |  | XamlDiagnosticWords.resx, CreateConverterFix. A binding's IValueConverter; Microsoft's Russian. Not конвертер. |
| data template, data context | шаблон данных, контекст данных |  | XamlDiagnosticWords.resx, CannotResolveInDataContext. A control template is шаблон элемента управления; a project template is шаблон alone. |
| attached property | присоединённое свойство |  | AssistWords.resx, FilterAttachedProperties. Microsoft's Russian. Not прикреплённое or подключённое: attach to a process is подключиться. |
| previewer | средство предпросмотра |  | XamlWords.resx, StartingPreviewer. The program that draws the XAML preview. The pane is предпросмотр. |
| binding error | ошибка привязки |  | DebuggingWords.resx, BindingError. A XAML binding's at run time. A compile error of a reference is ошибка сборки. |
| UI thread | поток интерфейса |  | ProfilingWords.resx, AvaloniaFramesSummary. Not UI-поток. |
| stylesheet | таблица стилей |  | WebWords.resx, NoClassDefined. CSS. A worksheet is лист. |
| debug overlay | отладочный оверлей |  | MenuTitles.resx, AvaloniaDebugOverlays. Drawn over a running app, such as the FPS counter. Developers' word. Наложение reads as a literal translation. |
| class diagram | диаграмма классов |  | MapWords.resx, DiagramHeading. A .cd file. A chart over time is график, a commit or dependency graph is граф. |
| edge, link (a map's) | связь |  | MapWords.resx, KindsShown. Between two nodes. Not ребро or край. |
| component tray | область компонентов |  | FormWords.resx, InTray. Visual Studio's Russian. Not лоток, and not панель, which is the Toolbox's word. |
| interceptor (C#, the method that runs in place of a call) | перехватчик |  | ActionTitles.resx, GoToInterceptor. Intercepted by, over its name, is Перехватчик too. Not обработчик, which is an event handler. |
| event handler | обработчик события |  | FormWords.resx, GoToHandler. Обработчик alone where the event is named beside it. |
| Bring to Front, Send to Back | На передний план, На задний план |  | ActionTitles.resx, FormBringToFront. Visual Studio's Формат menu. |

### The editor

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| column selection | выделение столбцом |  | EditorActionTitles.resx, ColumnSelectionDrag. A rectangular selection. Not выделение столбца, which is a table's column. |
| add a caret (Clone Caret) | Добавить курсор выше / ниже |  | EditorActionTitles.resx, CloneCaretAbove. Multiple carets. Not клонировать. |
| split (an editor's half) | панель |  | ActionTitles.resx, NextSplit. Next Split: Следующая панель. The action is Разделить; a stripe is боковая панель. |
| indentation guides | направляющие отступов |  | SettingsWords.resx, IndentGuidesLabel. The vertical lines down each block. |
| line length guide | граница длины строки |  | SettingsWords.resx, ShowRulerLabel. The line at `max_line_length`. Beside правая граница, the column where Reformat Code wraps. |
| wheel notch | шаг колеса мыши |  | SettingsWords.resx, WheelLinesLabel. Not щелчок, which is a click. |
| right margin | правая граница |  | SettingsWords.resx, RightMarginLabel. The editor's guide line. A XAML Margin is внешний отступ, Padding внутренний отступ, indent отступ. |

### Vim

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| mapping | привязка |  | VimWords.resx, MappingNamesKeys. vimrc's map commands. NuGet's mapping is сопоставление. |
| Vim mode names | INSERT, VISUAL, REPLACE | keep | WindowWords.resx, VimVisualBlock. As Vim's own status line. In prose режим вставки, визуальный режим. |

### The window

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| popup | всплывающее окно |  | SettingsWords.resx, FindResultsPopupChoice. Not попап. A tip is подсказка, a card is карточка. |
| sound cue | звуковой сигнал |  | SettingsWords.resx, SoundCuesLabel. Not подсказка. Godot's signal is сигнал. |
| screen reader | программа чтения с экрана |  | SettingsWords.resx, SoundCuesWithScreenReaderChoice. VS Code writes средство чтения с экрана. Not экранный диктор: Narrator is one such program. |
| File Explorer | Проводник |  | SharedWords.resx, Explorer. Windows' own. Passenger's Explorer window is Обозреватель. On macOS Finder stays. |

### Trust and agents

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| shell (a terminal's) | оболочка |  | SettingsWords.resx, TerminalShellLabel. zsh, PowerShell. Not командная строка. |
| security update | обновление безопасности |  | UpdatesWords.resx, SecurityUpdate. A release that fixes a vulnerability. |

### Git

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| staged, partly staged | в индексе, частично в индексе |  | VcsWords.resx, StagedTag. Tags of a changed file in the Commit window, after stage. Not подготовленные, Visual Studio's word. |
| Held Back | Исключённые из коммитов |  | ToolWindowWords.resx, HeldBackGroup. The Commit window's group of unticked files, left out of every commit until ticked again. Not Отложенные, which are the stashes. |
| unversioned, untracked | неотслеживаемые |  | ToolWindowWords.resx, UnversionedGroup. Git's name for both. Not неверсионированные. |
| track (a branch) | отслеживать |  | VcsWords.resx, TrackFromNow. A local branch tracks a remote one. A debugger's watch is отслеживаемое выражение. |
| discard | отбросить |  | VcsWords.resx, DiscardChangesTitle. Changes that are lost. Not сбросить (reset) or отменить (cancel, undo). |
| abort | прервать |  | ActionTitles.resx, AbortMerge. Abort Merge, Abort Revert. Cancel is Отмена, stop остановить. |
| soft, mixed, hard reset | мягкий, смешанный, жёсткий сброс |  | ToolWindowWords.resx, ResetHard. git reset's modes. |
| annotated, lightweight tag | аннотированный, легковесный тег |  | VcsWords.resx, Annotated. As Git's Russian documentation. Annotate (blame) is Показать авторов строк. |
| interactive rebase | интерактивный rebase |  | VcsWords.resx, InteractiveRebaseTitle. Squash, fixup, reword keep their Git names with an explanation in the tip. |
| squash, fixup | squash, fixup | keep | VcsWords.resx, SquashTip. Git's own names, as in the todo list. |
| force push | принудительная отправка |  | VcsWords.resx, ForcePushTitle. Запушить принудительно for the command. Developers say форс-пуш, but its spelling varies and it gives no verb for a button. |
| passphrase | парольная фраза |  | VcsWords.resx, PassphraseLabel. An SSH or GPG key's. A password is пароль. |
| credentials, credential store | учётные данные, хранилище учётных данных |  | ToolWindowWords.resx, CredentialsHere. The system's: macOS Keychain, Windows Credential Manager. A credential helper is помощник учётных данных. |
| uncommitted changes | незакоммиченные изменения |  | VcsWords.resx, UncommittedChanges. Local changes are локальные изменения. In a database a change waits as ожидающее. |
| committer | коммитер |  | GitWords.resx, CommittersKey. As Git's Russian writes it, with one т. Not автор коммита: Git keeps an author and a committer, and the signature is the committer's. |
| signature | подпись / сигнатура |  | GitWords.resx, SignatureGood. A commit's or package's is подпись, a method's is сигнатура. |
| commit graph | граф коммитов |  | ToolWindowWords.resx, GraphTab. A graph of nodes is граф; a chart over time is график (Layout Time Graph). |

### Packages and tests

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| prerelease | предварительная версия |  | ToolWindowWords.resx, Prerelease. Visual Studio's Включить предварительные версии. Not предрелиз. |
| downgrade | понизить версию |  | ToolWindowWords.resx, DowngradePackage. Pairs with обновить. Not откатить, which undoes a change. |
| package source mapping | сопоставление источников пакетов |  | ToolWindowWords.resx, SourceMapping. Microsoft Learn's. Vim's mapping is привязка. |
| central package management | централизованное управление пакетами |  | WindowWords.resx, NotCentralized. Directory.Packages.props, Microsoft Learn's Централизованное управление пакетами. |
| advisory | бюллетень безопасности |  | ToolWindowWords.resx, Advisory. A published vulnerability's page. Not рекомендация or совет. |
| severity (a vulnerability's) | степень опасности / уровень |  | MSBuildWords.resx, SeverityVulnerability. Низкой, средней, высокой, критической степени опасности in a sentence. In the NuGet window уровень {severity}, whose words are masculine (Низкий, Высокий). A diagnostic's is уровень серьёзности. |
| package manager | менеджер пакетов |  | UpdatesWords.resx, PackagedByNone. apt, Homebrew, npm. Visual Studio's диспетчер пакетов is not used. |
| registry | реестр |  | LaunchWords.resx, RegistryLabel. A container, npm or Unity registry. Windows' registry is реестр Windows. |
| scenario outline, examples | структура сценария, примеры |  | AssistWords.resx, GherkinExamples. Gherkin's Russian keywords. The editor's outline is структура файла. |
| branch (coverage) | ветвь |  | ToolWindowWords.resx, BranchesColumn. Of an if or switch. A Git branch is ветка. |

### Containers, services and the web

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| health, health check | работоспособность, проверка работоспособности |  | ToolWindowWords.resx, DetailsHealth. Not здоровье. The states are Исправен and Неисправен. |
| prune | очистка |  | ActionTitles.resx, ContainerPrune. Docker's removal of unused objects. Not обрезка. |
| dangling image | висячий образ |  | ContainerWords.resx, PruneWhat. No tag and no container uses it. |
| mount | точка монтирования |  | ContainerWords.resx, DetailsMounts. A container's. A mounted route is another sense. |
| exit code | код выхода |  | ExitCodes.resx, Code. Not код завершения or код возврата. |
| self-contained, framework-dependent | автономное, зависимое от фреймворка |  | LaunchWords.resx, SelfContained. An app's deployment mode. Microsoft writes зависимое от платформы; the glossary's фреймворк wins. |
| trimming | обрезка |  | AssistWords.resx, RequiredTrimmed. Removing unused code at publish, Microsoft Learn's. The Publish check box says it in full: Удалять неиспользуемый код. Not усечение. |
| packaged, unpackaged app | упакованное, неупакованное приложение |  | TemplateWords.resx, WinUIPackaged. MSIX. |
| publisher (Aspire's) | средство публикации |  | LaunchWords.resx, PublishersWrite. Writes files of an AppHost as it publishes. Like средство запуска тестов. Not публикатор, which nobody says. Beside Публикация leave it out where the sentence is clear. An extension's publisher is издатель. |
| AppHost | AppHost | keep | AspireWords.resx, AppHostLabel. Masculine: этот AppHost, проект AppHost. Not хост приложения. |
| environment | окружение |  | EndpointWords.resx, Environment. A process's variables, an .http file's or ASP.NET Core's. Среда only in среда выполнения and среда рабочего стола. |
| timeout | тайм-аут |  | EndpointWords.resx, Timeout. With a hyphen. Not таймаут or время ожидания on a label. |
| release, release notes | выпуск, заметки о выпуске |  | WorkspaceWords.resx, OriginReleaseNotes. Not релиз. Release as a build configuration stays in Latin letters. |
| span | спан |  | TelemetryWords.resx, SpanTitle. One operation of a trace (трейс). Span links are связи. |
| resource snapshot, telemetry snapshot | список ресурсов, данные телеметрии |  | AspireWords.resx, RefreshingSnapshot. Aspire's, read once. Снимок says nothing here. |

### Profiling

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| Call Tree | Дерево вызовов |  | ProfilingWords.resx, CallTreeTab. The profiler's tab. A stack is стек вызовов; Call Hierarchy is иерархия вызовов. |
| Hot Spots | Горячие точки |  | ProfilingWords.resx, HotSpotsTab. Methods that took the most time. Unrelated to Hot Reload. |
| Flame Graph | Граф пламени |  | ProfilingWords.resx, FlameGraphTab. A graph, not a chart over time. Developers also say флейм-граф. |
| retained (memory) | удерживаемый |  | ProfilingWords.resx, RetainedBytesColumn. What an object keeps alive: удерживаемая память, удерживаемые байты. A kept log or trace is сохранённый. |
| shortest paths to roots | кратчайшие пути к корням |  | ProfilingWords.resx, PathsToRootsTab. GC roots. A folder's or element's root is корневая папка, корневой элемент. |
| survived / dead objects | выжившие / освобождённые объекты |  | ProfilingWords.resx, SurvivedObjectsColumn. Between two snapshots. Not мёртвые. |
| garbage collection, generation | сборка мусора, поколение |  | ProfilingWords.resx, CollectionNumbered. A database's collection is коллекция. GC stays on the tab. |
| heap dump | дамп кучи |  | ProfilerWords.resx, StageDumping. A file. The view made from it is снимок памяти. |
| sample (the profiler's) | выборка |  | ProfilingWords.resx, FileSamples. Not образец or пример. Sampling as an activity is сэмплирование. |
| diagnostic port | диагностический порт |  | WindowWords.resx, WaitingForDiagnosticPort. The .NET runtime's channel for tools, not a network port. |
| layout, measure, arrange, render | компоновка, измерение, размещение, отрисовка |  | ProfilingWords.resx, MeasureLegend. A UI frame's stages. The layout of tool windows is расположение окон. |
| snapshot (the profiler's), Snapshots | запись, Записи |  | ProfilingWords.resx, SnapshotsTab. What was recorded over a while, so not снимок, which beside it is the memory's. |
| Get Snapshot | Завершить запись |  | ProfilingWords.resx, GetSnapshot. It ends the recording and shows it; the program may go on. |

### Databases

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| statement (SQL) | инструкция |  | DatabaseWords.resx, RunStatement. Run Statement: Выполнить инструкцию. A query (запрос) returns rows. |
| submit (a table's changes) | применить |  | ActionTitles.resx, DatabaseSubmit. Writes a table's edited rows. Not отправить, which is an HTTP request. |
| auto-commit, manual commit | автофиксация, ручная фиксация |  | DatabaseWords.resx, AutoCommit. A console's transaction mode, after Зафиксировать. |
| query console | консоль запросов |  | ActionTitles.resx, DatabaseConsole. DB Deck's SQL tab. |
| query plan, Explain Plan | план запроса, Показать план выполнения |  | ActionTitles.resx, DatabaseExplain. Not объяснить план. |
| view (a database's) | представление |  | DatabaseWords.resx, ViewsGroup. Not вид or просмотр. |
| partition | партиция |  | DatabaseWords.resx, PartitionsGroup. A partitioned table's, партиционированная таблица. Developers' word; Microsoft and Postgres Pro write секция. |
| foreign key | внешний ключ |  | DatabaseWords.resx, DiagramTableTip. |
| sign-in (what is sent) | данные для входа |  | DatabaseWords.resx, LoginChangedTitle. What Passenger sends to a server. The act is вход. |
| routines | процедуры и функции |  | DatabaseWords.resx, RoutinesGroup. Stored procedures and functions together. |
| time to live | время жизни |  | ActionTitles.resx, DatabaseExpire. A Redis key's or DynamoDB item's. |
| sorted set | сортированное множество |  | DatabaseWords.resx, RedisSortedSets. Redis's set is множество, not набор. |
| pending (migration) | не применена |  | MigrationsWords.resx, Pending. Not ожидающая. A table's pending changes are ожидающие изменения. |
| design-time factory | design-time фабрика |  | MigrationsWords.resx, FactoryFix. EF Core's IDesignTimeDbContextFactory, by which dotnet ef makes a DbContext. Design-time stays in English, as developers write it and as the interface is named. Not фабрика времени разработки. |
| authentication | проверка подлинности |  | DatabaseWords.resx, AwsIam. Microsoft's Russian, and VS Code's. Developers also say аутентификация, but keep one word. Sign in is войти. |
| member (a Redis set's) | элемент множества |  | DatabaseWords.resx, RedisSmembers. A sorted set's: элемент сортированного множества. Not член. |
| model snapshot | снимок модели |  | MigrationsWords.resx, RemoveQuestion. EF Core's file the next migration is made from. |

### Godot

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| main scene | главная сцена |  | GodotWording.resx, MainSceneSection. As Godot's Russian editor names it. Not основная. |
| Input Map, input action | Список действий, действие ввода |  | GodotWording.resx, InputMapSection. Godot's Russian names for the Project Settings tab and its entries. An IDE action is действие alone. |
| plugin | плагин |  | GodotWording.resx, PluginsSection. Godot's own. Its Russian editor says модуль, but a module here is a loaded assembly. Passenger's addon is дополнение, an IDE extension расширение. |
| Passenger's helper (in a game) | вспомогательный узел |  | GodotWording.resx, HelperFailed. The node Passenger adds to a running game. A credential helper is помощник. |
| collision shape | форма столкновений |  | GodotWording.resx, NoCollisionShape. As Godot's Russian editor names it. CollisionShape2D stays as a type's name. |
| instance (a scene's) | экземпляр |  | GodotWording.resx, InstancePart. Not инстанс. A second Passenger is другой экземпляр Passenger too. |
| export preset | предустановка экспорта |  | LaunchWords.resx, NoExportPresets. Chosen to match Godot's official Russian translation, so the user finds the same word in its Export dialog. Developers also say пресет, but keep Godot's word. |
| headless | без окна (headless) |  | GodotWording.resx, HeadlessUnseen. A game with no picture. Avalonia's headless-платформа keeps the word. Not безголовый. |
| Game window | окно «Игра» |  | LaunchWords.resx, GodotStartInPane. Passenger's tool window. Окно игры would be the game's own window. |
| member (a script's) | объявление скрипта |  | GDScriptWords.resx, ItsMembers. A variable, function, signal, constant, enum or inner class declared in the script itself. Never член скрипта. |
| member (whose value is shown or set) | переменная |  | DebuggerWords.resx, SelfNotSettable. Переменные и свойства where the English says members and properties. |

### Unity

| English | Русский | Keep | First at (file, key) |
|---|---|---|---|
| Play mode | режим Play |  | UnityWording.resx, Plays. Unity's; Play stays as on the editor's button. Not режим игры. |
| player | плеер |  | UnityWording.resx, PlayerProgram. The built program. Not игрок. A program playing sound is проигрыватель. |
| prefab | префаб |  | UnityWording.resx, PrefabInstance. Unity's own Russian word. Not шаблон or заготовка. |
| asset | ассет |  | ActionTitles.resx, UnityRefresh. Unity developers' word, and Godot's Russian editor's. Not ресурс, which is an Aspire resource and Godot's Resource. |
| Unity Editor | редактор Unity |  | UnityWording.resx, Linked. Lowercase, like редактор Godot. A code editor is редактор alone. |
