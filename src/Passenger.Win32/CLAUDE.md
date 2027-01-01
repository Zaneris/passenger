# Windows Forms

The layer, what runs over it (Passenger.FormsHost, Passenger.FormsWindows) and the form designer.

- `Passenger.Win32` answers Windows' functions as Windows Forms calls them, off Windows: each answer from Microsoft's
  documentation, its MIT code or a measurement on Windows, never from Wine or ReactOS, what isn't known logged, held
  to Windows by `tests/Win32Asks`. `Passenger.FormsHost` runs Microsoft's own Windows Forms over it
  (`tools/Passenger.WinFormsPatch`), started only by `ChildProcesses.FormsCommand`. It takes nothing from the IDE's
  projects, as it goes into a NuGet package, `Passenger.WindowsForms` (#3537, `Passenger.FormsPackage`, `just pack-forms`): an
  app that has it is its own program, which starts the layer itself (`App.Run`, `Passenger.FormsLayer`) from one folder beside
  it, so nothing of ours goes elsewhere there; what goes along is what lies in the host's `winforms/` and in FormsWindows'
  output. Its parts are of .NET 10, the oldest served, but for `Passenger.FormsBrowser`. A build for Windows has nothing of it
  (FormsPackageTests). An app that may not write beside itself, as in a Mac's bundle, has a folder of the person's for its own
  (`OwnFolder`, `BesideFiles`): a new way to ask .NET where an app lies gets its helper there. Real windows go only through
  `WindowSystem` (`Passenger.FormsWindows`, over Avalonia's; `tests/FormsUnseen` the same off-screen), what the system
  and the person do comes in only through `Heard`, and focus, front and mouse belong to a thread's `ThreadInput`, each
  as Windows told `tests/Win32Asks` (#3533).
- What an app's own code throws while an answer calls it (`Desk.Call`) is never an answer's failure: it goes on out of a
  function marked `[HandsOn]`, which Windows does in the app's own mode, and ends the app out of any other, as there
  (`Failures.Leaves`, FormsExceptionsTests, asked of Windows on a runner).
- A function with a text in it is answered for both kinds of letters: the one of two bytes (W), and its twin of one (A) in
  `OneByte/`, which the build step gives an import that takes its text apart itself (`Answered.TakesApart`, by our own
  declaration's types: a text is `char*`, and a `nint` or `void*` behind which one may lie is `[HasText]`). A place
  a one-byte function gives a text in is `[GivesText]`, or an app whose `StringBuilder` takes it reads it garbled (#4302). A
  new one comes with its twin, its room watched (OneByteRoomTests) (#4015).
- **Windows inside an app's window** (MDI, #3755) are the layer's own, frame and all, as no system draws them: which is
  active, large or closed is `MdiClient`'s, how a child stands `ChildStand`'s, its title bar's parts are placed once, in
  `ChildFrame`, and pressed through `ChildPress`; its own menu is `WindowMenu`'s. Windows 11 still frames them as
  Windows 7 did, light in a dark app too: that is measured, not a fault.
- `Passenger.WindowsForms` goes with an app off Windows and stands in for its calls (`[InsteadOf]`). A path the app gives
  reaches the disk only through `Here.At`, one it is answered with through `Here.Shown`, what a search finds through
  `PathPlaces.Back`; `File.WriteAll…` stands in `FileWrites.cs` alone. A member of .NET's that takes a path is stood in
  for or left with a reason (PathCallsTests) (#3592). Visual Basic's file numbers stay .NET's, kept apart by the calling
  assembly: `FileOpen` alone is stood in for, its call made in that assembly's name (`VisualBasicNumbers`) (#3701).
- An app's own code ends its lines as on Windows (`LineEnds`, `XmlLines`, `WholeLines`): a new call of .NET's that ends one gets
  its helper there and its row in LineEndsTests, asked of Windows. Text .NET or a package makes inside keeps the
  system's ends, so `Split` and `Replace` take either where they are given the very object `LineEnds.New` is, while a
  search for a place by it stays .NET's, as the app counts on from there by two letters; what goes to a program the app
  starts goes through `ProgramInput`.
- `Passenger.Identity` is System.Security.Principal.Windows for a program off Windows (#3760): the same types, in the place of
  .NET's, which refuses there, by the host's `.deps.json` and a file version past any of Microsoft's. Its surface is held to
  .NET's (IdentityTests), what it answers to Windows (FormsIdentityTests). A machine's id is used only as the key of a hash;
  an administrator is root alone.
- `Passenger.WindowsForms.SqlServer` stands for SQL Server LocalDB in an app off Windows (#3748): a server inside the
  app's process that speaks TDS to Microsoft's own clients over a socket file, its databases SQLite files. Nothing it
  answers is a guess: `tests/SqlServerAsks` asks a real server its `Cases/`, `Told/` keeps what that said, and
  SqlServerAnswersTests holds every answer to it; a new function or conversion begins with its cases asked
  (`PASSENGER_SQL_SERVER`), and what isn't answered is refused through `Refusals.Unanswered`, listed in
  `Told/Refused.txt`. A value's form in the store is `Numbers`' and `Moments`' alone, never a binary fraction for an
  exact number; how texts compare `Collation`'s (`SqlServerAsks --letters` measures its table); SQLite is called by its
  own functions (`Store/Native`), so no package of the app's can meet ours. A database lies in the very file CREATE
  DATABASE names, as apps ask File.Exists for it. C# names `ConnectionString` where DbConnection declares it, so the
  helper for it meets every kind of database and leaves the others' as given. A database that names no file lies in the
  person's data, one folder for every app (`ConnectionText.Folder`); a test gives its own (`PASSENGER_FORMS_DATABASES`,
  `FormsAppRun.AtHome`). A server on this machine is stood for only where none answers (`ThisMachine`); a connection a
  library opens by itself, whose assembly is signed (Entity Framework's), is led here as the client tells of it
  (`Openings`, from `App.Run`), and several questions at once on one are `Lanes`'; a database nobody made is made by the
  app's one script that says so, whole or not at all (`Scripts`), which the build gathers (`ScriptFiles`) and a publish
  leaves out, saying so (`PublishedScripts`). A procedure is kept as it was written, one with a refused part too, and
  refused as it is called (`Session.Procedures.cs`); a trigger runs inside its statement (`Session.Writing`, `Fires`),
  and what fails in it undoes all of it. A file SQL Server made (`DataFiles/`) is only read, and brought over once,
  whole or not at all, to one beside it; what isn't proven of it (a version, a type of a version, a checksum) refuses
  it, and nothing of it is taken from others' code. `SqlServerAsks --file` has a server make one and tell what is in it,
  for SqlServerFilesTests. Traps of its store, each held by SqlServerTransactionsTests:
  - SQLite undoes a whole transaction by itself where a statement that writes is interrupted, the disk is full or can't
    be read: a writing statement is stopped only between its rows (`Sqlite.Heed`), and whether the transaction is still
    there is asked of SQLite (`Session.IsLost`), never of `Depth`; a COMMIT answers only for one that is.
  - The order of letters stands in the indexes of people's files: a change of `Letters.gz` or of how `Collation`
    compares raises `Collation.Version`, by which `Catalog` writes them anew, twice, as one REINDEX leaves ties in a
    table kept by its key in the old order.
  - Another connection changes tables while one waits for its turn to write: what `Catalog.Keep` writes leaves a new
    mark every connection reads, and a statement bound before it is bound again.
  - `PRAGMA defer_foreign_keys=OFF` forgets what is missing: `Session.Loosely` asks first.
  - What SQLite's own ALTER TABLE can't change of a table is written into its declaration by `Session.Redeclare` alone,
    from the catalog (`Composed`); a script's question of what is there is answered by `Binder.List`, from the same.
  - Another connection may end a session where it stands (SET SINGLE_USER, `Session.Ending`): its store is touched only by who holds `Session.Work`.
  - A text's units are kept as they are, half a pair too: text and bytes meet only in `Units`, never in .NET's encodings.
- **The form designer** (Passenger.Workspace): a design is `FormModel`, edited only through `FormEdits` and written
  only by `FormCode`, the one serializer, in the file's own style; the Windows helper edits no form
  (`Refusals.DesignChangeUnwritten`). An edit that would lose or repeat code no designer writes is refused whole
  (`FormEdits.Kept`), and every refusal says what of the code keeps it and leads to its line (`FormEdits.Hindering`,
  `DesignEdited.Place`), code the drawing passed over among it (`FormDesignReply.Passed`). Sizes Windows Forms measures
  come from a trial layout (`FormDesign.TrialAsync`), which also refuses an edit whose own lines throw there
  (`FormDesign.Failing`), whichever brings them; a scaled form's numbers go through `FormUnits`; a localizable
  form goes through `FormLocalization`; a design's .resx through `ResourceFiles.Made`/`WithElements`. It is drawn on
  every system by `Passenger.WinFormsDesigner` on Microsoft's Windows Forms, so it runs the project's code: only in a
  trusted folder, a control that code stops a box saying why (`Stopped`). What several chosen share the designer says
  (`Inspecting.Together`), merged by `SharedListing`; a value given to them is one edit (`FormDesign.ValuedTogether`), all
  or none, never a loop of single ones.
- **A form's language** is its `DesignerLanguage` alone (C#'s `DesignerCode` and `FormCode`, Visual Basic's `BasicDesignerCode` and
  `BasicFormCode`): one model for both, its statements saying types and names as C# does. What handles an event in Visual Basic
  stands in the method's own `Handles` (`FormHandled`), never in the designer file, but for a local's `AddHandler`. A copied
  control is C# whichever form it is of.
- **Typed on the form**: a menu's or a strip's texts are typed in the room Windows Forms itself lays out for an item more
  (`Menus.Opened`), looking as it says (`FormsLook`), never as the theme's fields do. In the designer's process a picture is
  saved before a pixel of it is read (`GetPixel` settles it to one pixel a unit).
- **WebView2**: `Passenger.WebView2` is `Microsoft.Web.WebView2.Core` for an app off Windows (#3593): what is answered is written by
  hand, `Face.g.cs` and `Lacking.txt` come only from `just webview2-face`, and a new answer begins with its question in
  `tests/WebView2App`, asked on Windows.
