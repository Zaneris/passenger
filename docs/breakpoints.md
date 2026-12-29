# A file of breakpoints

Run | Export Breakpoints… (or Export… in the Breakpoints window) writes a folder's line, method and CLR exception
breakpoints to a JSON file; Run | Import Breakpoints… (or Import…) adds a file's breakpoints to the folder's, so they
move to another machine, another clone of the repository, or a colleague. Import adds only what is not set already: a
line, a method or an exception type that has a breakpoint keeps its own, and "Any exception" stays as the folder has it.
Data and property breakpoints belong to one debugging session and are never written.

## Format 1

```json
{
  "passengerBreakpoints": 1,
  "lines": [
    { "file": "src/Shop/Cart.cs", "line": 42 },
    { "file": "src/Shop/Cart.cs", "line": 57, "condition": "total > 100", "hitCount": ">=2", "temporary": true },
    { "file": "src/Shop/Cart.cs", "line": 61, "column": 30, "suspend": false, "logMessage": "item is {item}" },
    { "file": "src/Shop/MainWindow.axaml", "line": 12, "column": 9, "attribute": "Text" },
    { "file": "src/Shop/Cart.cs", "line": 80, "waitFor": { "file": "src/Shop/Cart.cs", "line": 42 } },
    { "file": "src/Shop/Cart.cs", "line": 88, "condition": "total > 100", "snapshot": { "expressions": ["items.Count"], "limit": 20 } }
  ],
  "methods": [
    { "name": "Shop.Cart.Add(int, string)", "file": "src/Shop/Cart.cs", "line": 30 },
    { "name": "Checkout", "enabled": false, "waitFor": { "method": "Shop.Cart.Add(int, string)" } }
  ],
  "exceptions": [
    { "type": "Any exception" },
    { "type": "System.InvalidOperationException", "scenarios": ["thrownInUserCode", "unhandled"], "condition": "Message.Length > 0" }
  ]
}
```

- `passengerBreakpoints` is the format's version, `1`. A Passenger refuses a file of a later format, saying so.
- `file` is named from the open folder in forward slashes (`../Shared/Util.cs` for one beside it); a full path is taken as
  it stands. `line` and `column` count from 1.
- A line breakpoint's `column` is where a C# lambda's body begins on its line, for a breakpoint inside the lambda, or,
  with `attribute`, where a XAML attribute's name begins.
- A method breakpoint's `name` is the method as C# writes it: `Name`, `Type.Name` or `Namespace.Type.Name`, a generic
  one's arity as `Name<T>`, a constructor as `Type..ctor`, a static constructor as `Type..cctor` and a finalizer as
  `Type.Finalize` (or `Type.~Type`), with its parameters as C# writes them for one overload (`ref string?`, `out int`, a
  type parameter, a tuple), matched to the types the compiled method takes. `file` and `line` are where it was set, for
  the gutter's mark; one without them stands by its name alone.
- Each breakpoint may give `enabled` and `suspend` (both `true` when left out), `condition`, `hitCount` (`==3`, `>=2`,
  `%2`) and `logMessage`; a line or method breakpoint also `temporary` (removed once hit) and `waitFor`, the breakpoint
  whose hit it waits for: a line breakpoint by its `file` and `line` (with its `column` or `attribute`), or a method
  breakpoint by its `method`.
- A line or method breakpoint with `snapshot` is a snapshot point: it never stops the program, and each hit it takes
  (its condition held, its hit count met) captures the thread's frames and the values of its frames of the user's code,
  with its own `expressions`, then lets the program go on. It takes `limit` snapshots in a debugging session (`100` when
  left out, from 1 to 10,000), its later hits passing by.
- An exception breakpoint's `type` is its full name, or `Any exception`. `scenarios` lists where it stops, as
  `breakpoint_set` takes them: `thrownInUserCode`, `thrownInExternalCode`, `handledInUserCode`, `handledInExternalCode`,
  `unhandled`; left out, a type's stops in all of them. `Any exception` passes over the exceptions a test framework
  throws to end a test without failing it (MSTest's `Assert.Inconclusive`, NUnit's `Assert.Inconclusive`, `Assert.Ignore`
  and `Assert.Pass`, xUnit's `Assert.Skip`, TUnit's `Skip.Test`), stopping at a failed assertion as at any exception a
  test leaves to its framework; a breakpoint on one of those types stops at it.
- What a breakpoint does by default is left out of an exported file. Comments and trailing commas are read.

## Snapshot points

A snapshot point (Run | Toggle Snapshot Point, Add Snapshot Point in the gutter's menu, or Take a snapshot in a
breakpoint's popup) reads a running program's state at a line without stopping it, through Passenger's own .NET debugger,
in a program launched, attached to or running in a container. At each hit it takes, the debugger reads the thread's frames
and, for its ten top frames of the user's code, their locals and arguments and their members two levels down, as a stop's
Variables reads them, a thousand values at most; it runs none of the program's code for them, so a getter that is not an
auto-property, a ToString or a debugger view is not read, and says so. The runtime's lists, dictionaries, sets, queues and
stacks show their counts and items, and a record its members as it prints them, each read from what it stores (one only
its code gives, as a property its getter computes, written …). The point's own expressions are read in its top
frame as a watch's are, running the code they call within the time any evaluation is given. Then the program goes on: it
was held only while the debugger read, which each snapshot says.

The Debug window's Snapshots tab (Run | Snapshots) lists the folder's snapshots, the newest first, through its debugging
sessions and after them; Enter or a double click shows one in Frames and Variables as a past stop, its values as they were
then. An agent
sets one with `breakpoint_set`'s `snapshot` and reads them with `debug_state` of `snapshots`.

## Recorded calls

Every program Passenger's own .NET debugger starts records the calls of its own code from its start, so at any stop, an
unhandled exception's included, Step Back goes back through what led there with nothing turned on. Settings | Build, Run
and Debug | Debugger | Record calls (on at first) turns it off for work where its cost counts, and a program takes it as
it starts; an agent's `debug_start` with `record` false starts one recording nothing, Settings left as it is. The program
loads Passenger's recorder (`src/Passenger.Recorder`, a profiler written in Rust, carried under `debugger/recorder/`),
which copies each call of the person's code into memory the debugger shares with it, inside the program and with no
stop. Measured in a two-processor Arm Linux VM, a recorded call costs about 0.27 µs (0.5 µs where it copies an object it
was given or returns, 0.8 µs where it copies a struct it is called on that lies in an array or an object, read through
the system as memory that may not be readable, 0.9 µs for an async method's call and its runs), an exception thrown and
caught 1.1 ms where it takes 0.86 ms recording nothing (the debugger hears every exception either way), a web request
through five recorded methods took 0.07 ms where it took 0.04 ms unrecorded (5,000 in a row, their methods past the
limit, answered in a median 0.16 ms either way), and a Godot game whose 1,000 movers make 6,000 calls a frame took 2.4
ms a frame where it took 2.1 ms unrecorded. A call of a method past Settings' limit costs about 0.03 µs, and one while
recording is turned off as much, for the hooks the program started with: .NET's own hooks take 0.018 µs of it however
little they do, which no recorder escapes (.NET compiles the person's code for debugging, never again at a faster tier,
so a method keeps the hooks it was first compiled with), and the recorder counts the call against its limit by a coarse
clock and opens it on its thread only where an earlier call of its method is open there. 50 million calls of a method
adding two numbers took 1.6 s where they took 0.12 s unrecorded (0.9 s with hooks that do nothing). Recording takes more
of a thread's stack too: .NET gives a hooked method that returns a value a slot more in its frame, 16 bytes on Arm, and
the hooks take about 1.2 KB at the deepest call, so a recursion of `n == 0 ? 0 : 1 + Down(n - 1)` went 21,680 levels
deep on a 1 MB thread recorded (48 bytes a level) where it went 32,558 unrecorded (32 bytes), and a program that runs
near its stack's end can overflow recorded alone. Recording costs a program's start too, as .NET runs none of its
precompiled (ReadyToRun) code while a profiler hooks calls, so the program compiles all it runs: in the same VM, from
Debug's start,
a console program finished its first work (JSON, LINQ, a regex) after 0.41 s where it took 0.29 s unrecorded (0.39 s
unrecorded with ReadyToRun off), and an ASP.NET minimal API answered its first request after 0.84 s where it took 0.52 s
(0.76 s) and its second, a new route, in 54 ms where it took 24 ms; each reached Main at about the same moment either way,
0.23 to 0.29 s in, the debugger's own start. A program started with recording off records nothing until it starts again:
the Timeline offers Restart to Record, which starts it again recording, Settings left as it is.

Only a program Passenger starts on this machine for its .NET debugger records, and only where nothing else profiles it:
one Debug launches, a Godot game among them, and one started held at its start until the debugger attaches to it, a
debugged test run's test host, an AppHost's resource started debugged, a game Godot's editor plays while Settings debugs
what it plays, or a Windows app package. What starts it makes the recorder's region before it starts (the debugger for its
own launch, Passenger for the rest, which names it as the debugger attaches), and each module of the person's own code is
planned as it loads, before any of its code runs. On Linux the region's memory is taken whole from /dev/shm as it is made,
its ring smaller where /dev/shm is short (a container's 64 MB), and a program none fits records nothing, its Timeline
saying why. A program whose runtime does not load the recorder (the system refuses its library, say) records nothing too,
its Timeline, a step back and an agent's stop saying the recorder did not load, where a program that has recorded nothing
yet says only that. A program attached to as it ran (Attach to Process, a service attached
to as it runs), one run with Hot Reload, or one on a device or simulator or in a container records none of its calls, its
Timeline saying why, and neither does one whose environment loads a profiler of its own (`CORECLR_ENABLE_PROFILING`, its
launch profile's or Passenger's own), as .NET loads one alone, which its Timeline, a step back and an agent's stop say too.
An Azure Functions app's worker records none either, its own project's Debug or an AppHost's: func starts it with startup
hooks of its own in place of Passenger's, which a recorded program on .NET 9 or 10 takes as it starts, so the debugger's
trace of each new thread's start finds the entry threads start through where .NET can read before it (dotnet/runtime's
`PrecodeStubManager::DoTraceStub` reads the bytes before that entry, and recording, which compiles every method the
program runs, moves where it falls). A Godot game, whose .NET Godot starts with no startup hooks, is given that entry by
the debugger instead: as Godot first calls into the game's .NET (GodotPlugins' entry), before any of the game's code
runs, the debugger stops there unseen and has Passenger's hook make it, on .NET 9 and 10, then lets the game go on.
Restart to Record starts the program again recording: Debug's own program as
Debug starts it, a run's service through its run; a test host or a game Godot's editor plays starts again only as the
tests run or the game plays again. Recording turned off while such a program runs costs it a check at each call of its
code.

Each call of a method the program's symbols place (a lambda's and a local function's too, none the compiler wrote, as an
auto-property's accessor) is kept as
it begins, its arguments copied as they stand, a method's first sixteen where it takes more, the rest said not kept
(a string's characters and an object's first bytes, read later by the
object's type as a snapshot reads it, running none of the program's code, a record as it prints, its numbers in the
culture the program holds on the call's thread at the stop, a value given as an
object, boxed, as the value itself, an enum by its names), and again as it returns with the value it
returned; one that returns nothing is kept as it begins. A loop that calls none of the person's code leaves a moment each
turn all the same: the few library methods a main loop calls once a turn (Console's ReadLine, ReadKey and KeyAvailable,
TextReader's ReadLine, Thread.Sleep, Task.Delay, PeriodicTimer's WaitForNextTickAsync, a channel's ReadAsync, the accepts of
TcpListener, Socket and HttpListener, and Raylib-cs's, SFML.Net's, OpenTK's and Silk.NET's calls that take a window's
events or end its frame, listed in the debugger's `LoopTurns`) are kept where the person's own code calls them, each at
the line calling it with its arguments and what it returned (an async one's call alone), so Step Back goes a turn at a
time (`Console.ReadLine() returned "add 5"`); one any other code calls is neither kept nor counted. An async method's call is kept where it begins and where it
completes, with the value it completes with, on whichever thread it went on on after an await; an async iterator's too,
and each item it yields at its `yield return`. A runtime-async method (.NET 11), which has no state machine, is kept the
same way, its resumptions followed by the continuation the runtime resumes them with. An exception is kept where it is
thrown in the user's code (or reaches it) and where the user's code catches it, and a hit of one of the person's
breakpoints that went on (its condition false, its hit count not reached, a tracepoint's message logged, a snapshot
taken) with its frame's values. A method called more than Settings' Calls recorded per method a second (10,000 at
first) records no more until the next second, and a recording follows a thread's calls 512 deep, one inside another,
recording none deeper: the Timeline says how many calls each left out. A recording follows 262,144 of the program's methods as they are compiled
(each instantiation of a generic method over a value type one of them, a method a Hot Reload update compiles again still
the one), room for a solution's own 150,000 methods; the calls of any compiled past them are not recorded, which the
Timeline says. A recording keeps 10,000 moments and the newest 64 MB of calls the program
wrote; past them the methods holding the most moments let their oldest go first, the room shared alike, so a query's
lambda called thousands of times leaves every call of a method called a few times (the service method that ran the
query, the request before) within reach, which its timeline says.

Each recorded call's lines are recorded too, with its locals at each, on .NET 9 and later in a 64-bit program: as .NET
compiles a method of the person's code the recorder has the code hand over what the debugger can't work out for itself
(what a call returned, a field read, the way a condition went), and at a stop the debugger follows the code by it from
what the call was given. Nothing is guessed: a line or a value that isn't surely that moment's is said not to be known,
and why. A method keeps the first 10,000 such reads of each second whole; past them its loops hand theirs over for a
tenth of the time, running in a plain copy of their code meanwhile, and the lines between say they ran too often. A loop
holding a breakpoint always hands them over. Where the person sets a value or moves the next statement, the calls
running are told up to there, and from what their code reads next. The reads have 16 MB of their own, so no number of
them lets a call go. A method Hot Reload changed, one of .NET 11's runtime async, and one of more than 20,000 bytes of
IL, which only a tool writes, have their calls recorded alone, as does one with anything in its code or in the signatures it
names that the recorder doesn't know, or a call through a function pointer: such a method's code is left as it was built. A program
that reads its own code as it runs is given the code as it was compiled: `MethodBody.GetILAsByteArray` of a method recorded so, or a
library that patches methods by it, sees what hands the reads over too. It sees the code as built with Record calls off in Settings,
or in an agent's `debug_start` with `record` false. On top of recording calls it cost loops that only
compute, or call methods, or read collections, nothing that could be measured, text up to 3 % and async calls up to 10
%, and Passenger's own start, nearly all of it methods run for the first time, 11 % more processor time (7.7 s to 8.6 s)
and 6 % more memory.

At a stop, Run | Step Back and Step Forward (or `debug_step`'s `back` and `forward`) go one step at a time through what
was recorded of the run the stop is in (its thread's, and an async call's on whichever thread it went on on), on the
shown method's own lines: each line it came to, its locals as they were before it ran, and past lines that aren't known
to the next that is, saying why; Step Into at a line goes into the call it made. Where a method's lines aren't recorded
the steps are its calls: each call it made, at the line making it, what the call returned beside it as a step over shows
it; an exception thrown or caught there, a breakpoint passed; its start, with its arguments; past its start, the line of
its caller that called it. Step Back from the live stop goes to the last of these the stopped method recorded (a
caller's, where its frame is chosen), and on back, caller by caller, to Main's start, before which nothing is recorded;
a method's start the stop follows with no call of the person's code between them says so where its lines aren't
recorded. Step Back's tip says where it goes from the stop shown and how long before ("Goes to SetUp(), 4 min earlier").
Where that is further than it looks, one line over the live stop's values says it before any step ("Step Back goes 4 min
back, to SetUp(): no calls of yours in this loop since it began"): in a loop a second or more under way with nothing of
the person's recorded since it began, and in a method as long under way with nothing since its call began, where its
start is out of sight in the editor. Step Forward goes the other way, over a call made at a line but into the calls
running still at the stop, the way back to the live stop past the newest step; at the live stop it greys, beside Step
Back. Each step is shown in Frames and Variables as a past stop, a snapshot's way: the recorded frames as they were (a
call's own above the one it was called from, at the line calling it), the step's frame chosen, its line marked apart
from the live stop's, its values as they were then, which the editor's lines show as a stop's show its own; a frame
chosen there is marked at its line, and a muted line over Variables says, at a moment that is no line, that it keeps a
call's arguments and what it returned, its locals unrecorded. A return names its call's arguments ("Add(2, 3) returned
5"), so returns of one method at one line tell apart. A moment stands at one place however it is reached: chosen in the
Timeline, by an agent's number or by a step, a return stands at the line that called it, as a step over shows it, a call
at its start. While a step is shown, Step Over goes on as Step Forward does, Step Into into the call made at the line
shown, to its start, then through it to its return at its last line, Smart Step Into offers the calls recorded at the
line shown in the editor as it offers a live line's (one alone stepped into at once, none greying it), Step Out to the
line that called the method shown (the live stop for one running still), and Run to Cursor (and Force Run to Cursor) to
the next moment recorded ahead at the caret's line, the live stop where the caret is at it, greyed saying so where none
is; all running nothing. Set Next Statement greys there, only the live stop taking it, as an agent's
`debug_set_next_statement` is refused, and Resume Program goes on from the live stop, saying so; each button's tip says
what it does from a past moment, Step Back's and Step Forward's what a step passes, and the Back to Live Stop link over
Variables names its keys, Show Execution Point's, which show the live stop again from a past moment. A key pressed as a
step through the recording goes on means what it would once that step has shown where it went. The keys are Passenger's
own, in every keymap:

| Action | Windows and Linux | macOS |
|---|---|---|
| Step Back, Step Forward | Alt+[, Alt+] | Ctrl+Cmd+[, Ctrl+Cmd+] |

Stopped on an exception (one left unhandled, or one an exception breakpoint stops at as it is thrown), the exception's
card under the line that threw it offers first the moments that led to it, where the recording holds its throw: Step
Back to the Throw shows the moment it was thrown, and Step Back to the Call That Threw the recorded call it was thrown
in, with its arguments as they were (actions Find Action and an agent's `ide_action` run too,
`app.debug.stepBackToThrow` and `app.debug.stepBackToThrowingCall`). Thrown where the program stopped, at the stop's own
statement, the stop is the throw, showing the frame's values as it was thrown: there Step Back to the Throw greys saying
so, and from a moment stepped back to it shows the throw's.

When Did This Change? asks the recording when a value last changed, and shows the moment it did. It stands in the menu
of a value wherever one shows at a stop (Variables, a watch, a hover's or Quick Evaluate's card), in the Run menu and in
the editor's own menu for the expression at the caret (`app.debug.whenDidThisChange`, which has no key until one is
given in Settings), and an agent asks by `debug_step`'s `changed`. It is answered for a field of an object a recorded
call was given (`this.total`, `order.Customer.Name`, an auto-property by its name), an argument, what a call returned,
and a local, whose answer is the line that set it, with its value before. A field's answer is the last moment that saw
another value, so the change was made between it and the next one, which the line over the values names with both
values; an argument's is the first call given the present one. Asked again there, it goes to the change before. Where
the recording can't tell, it goes nowhere and the status bar says why: the value was the same in every call recorded,
older calls were let go to make room, a garbage collection moved the object and no open frame holds it as its `this`,
the value lies deeper than a recording copies, some of a local's lines aren't known, or it is a static or an expression
that computes, which no recording keeps.

While a program records, the Debug window's Timeline (Run | Timeline) stands in the right half of the Debugger tab, beside
the stop's thread, frames and values on the left, or under them where the tab is narrower than 900 pixels, as a call's
columns need the width, unless it is too short there for a row under them and at least 760 wide (a 1000 by 700 window's);
each pane keeps the share its divider is dragged to. This Method lists
every recorded call of the method the caret is in, a lambda's or a local function's own where it is in one, named as its
frames name it (a moment's menu has Show Calls of This Method for another's), a row
each: its moment, where it was called from, each argument in a column of its own, what it returned (or the exception that
went out of it, or that it runs still at the stop) and how long it ran. A call's time, and how long before the stop a
moment was, are the program's own: the time the debugger held the program meanwhile (a stop, a breakpoint's condition or
message, an evaluation) is left out, and a call it held is marked so beside its time, its tip saying how long. Over the rows an overview of the run draws the
method's calls by how dense they are, a lane of the breakpoints passed and one of the exceptions thrown or caught in the
error's color, the moment shown and the live stop marked: a click there shows the call nearest it (the live stop at its
right edge), and Left, Right, Home and End walk the calls. A numeric column's title, or a row's menu, plots that column
across the calls on the overview's axis, its range beside it, over the rows where the window has the height, else beside
them under the overview; a point clicked shows its call, and the plot's keys walk them as the overview's do. All Moments
lists the moments that led to the stop, each under the call it ran in (which Left closes over them and Right opens),
marked by its kind, with where it ran and how long before the stop, the live stop last. In
either the row chosen is the moment shown, a return's or a throw's choosing its call's row: choosing one shows it, and Up
and Down walk them, Variables and the editor following, as each step back or forward chooses its row. Each reads 200 rows
at a time round the moment shown, an earlier or later row standing for the rest, which choosing reads; its filter leaves
the calls or moments whose words or place fit. A stop of a recording says how many moments it holds, a moment shown says
which of them it is and how long before the stop it was, and a return's moment shows what it returned on its line. An
agent lists them with `debug_state` of `timeline`, and a method's calls as This Method does with `debug_state` of
`calls` (the stop's method, or `calls Helper.cs:3` for the one at that line).

## The code ahead of a stop

At a stop, Passenger's .NET debugger reads its top frame's method on from where it stands with the values the frame
holds (locals, arguments, fields, constants and operators, read as a snapshot reads them, running none of the program's
code), each branch taken as those values decide, and the editor fades the code it won't run: an if's other branch, a
switch's other sections, a loop that won't turn, what an early return or a throw skips. The values its locals will take
on the lines ahead are shown after those lines, as inline values are, and on the stop's own line after an arrow: after
the value a local has now where the line assigns it again (`total: 10 → 15`), in its place where the line declares it
(`score → 60`), as a local has no value of its own until its declaration runs. A value ahead is told for a local of a bool, a
char, a number, an enum, a decimal or a string, or a nullable of one, in an async method or an iterator too, whose locals are
its state machine's (but for null set to one there, which is also how the compiler clears it); a struct of another kind, an
object made, a call's result and anything read through a reference given away is not. A condition only a call could answer (a method, a
property with a body) leaves the rest of the method as it is, never guessed. It is read again at every stop and step and
cleared once the program runs on; Settings | Build, Run and Debug | Debugger's Gray the code a stop won't run turns it off. An agent's `debug_state`
names the lines in `wontRun` and the values in `valuesAhead`.
