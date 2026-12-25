# Windows Forms

The layer, what runs over it (Passenger.FormsHost, Passenger.FormsWindows) and the form designer.

- `Passenger.Win32` answers Windows' functions as Windows Forms calls them, off Windows: each answer from Microsoft's
  documentation, its MIT code or a measurement on Windows, never from Wine or ReactOS, what isn't known logged, held
  to Windows by `tests/Win32Asks`. `Passenger.FormsHost` runs Microsoft's own Windows Forms over it
  (`tools/Passenger.WinFormsPatch`), started only by `ChildProcesses.FormsCommand`. It takes nothing from the IDE's
  projects, as it becomes a NuGet package, `Passenger.WindowsForms` (#3537). Real windows go only through
  `WindowSystem` (`Passenger.FormsWindows`, over Avalonia's; `tests/FormsUnseen` the same off-screen), what the system
  and the person do comes in only through `Heard`, and focus, front and mouse belong to a thread's `ThreadInput`, each
  as Windows told `tests/Win32Asks` (#3533).
- `Passenger.WindowsForms` goes with an app off Windows and stands in for its calls (`[InsteadOf]`). A path the app gives
  reaches the disk only through `Here.At`, one it is answered with through `Here.Shown`, what a search finds through
  `PathPlaces.Back`; `File.WriteAll…` stands in `FileWrites.cs` alone. A member of .NET's that takes a path is stood in
  for or left with a reason (PathCallsTests) (#3592).
- **The form designer** (Passenger.Workspace): a design is `FormModel`, edited only through `FormEdits` and written
  only by `FormCode`, the one serializer, in the file's own style; the Windows helper edits no form
  (`Refusals.DesignChangeUnwritten`). An edit that would lose or repeat code no designer writes is refused whole
  (`FormEdits.Kept`), and every refusal says what of the code keeps it and leads to its line (`FormEdits.Hindering`,
  `DesignEdited.Place`), code the drawing passed over among it (`FormDesignReply.Passed`). Sizes Windows Forms measures
  come from a trial layout (`FormDesign.TrialAsync`), which also refuses an edit whose own lines throw there
  (`FormDesign.Failing`), whichever brings them; a scaled form's numbers go through `FormUnits`; a localizable
  form goes through `FormLocalization`; a design's .resx through `ResourceFiles.Made`/`WithElements`. It is drawn on
  every system by `Passenger.WinFormsDesigner` on Microsoft's Windows Forms, so it runs the project's code: only in a
  trusted folder, a control that code stops a box saying why (`Stopped`).
- **Typed on the form**: a menu's or a strip's texts are typed in the room Windows Forms itself lays out for an item more
  (`Menus.Opened`), looking as it says (`FormsLook`), never as the theme's fields do. In the designer's process a picture is
  saved before a pixel of it is read (`GetPixel` settles it to one pixel a unit).
