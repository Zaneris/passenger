# Tool windows and docking

- **Docking.** The tool-window layout is the person's one (`StateStore.Layout`, `MainWindow.KeepDock`), a folder
  keeping none (#2894); a theme's default (`DockHost.UseDefault`) is never laid over a kept layout or what the person
  placed. A kept layout records windows by `ToolWindowIds`, so a value never changes; one `Dock.Add` per window; a
  window leaves its stripe only through `DockHost.SetOnStripe`, is shown by itself only through `DockHost.Offer`, or for
  what runs `DockHost.Come`, and goes back by `DockHost.Go` (#3686), takes the keys through `ToolWindow.TakeKeys` and
  gives them back as it hides by `DockHost.KeysLeft`; what an attached agent opens waits behind the window the person has
  the keys in, and nothing it does moves them or their caret (`AgentAsks.LeavesKeys`, `EditorArea.GoTo`, #4001); a press of the mouse leaves the keys where they are on every
  button and edge (`PressedKeys`, a control pressed as a button marked `LeavesKeys`); a window asks its split through
  `ToolWindow.Half` and its least width through `IWantsWidth`, never `MinWidth`; a header cuts the name of the view it
  shows last (`ToolPane.NamesView`); the room between panels and their line only through `Panels`; where a dragged
  window will stand `DockHost.LandingOf`, what a drag carries said beside the pointer by its gesture's `DragName`, a place
  between two items a line of `DropZone.Between`; every row of tabs short of room is laid out by `TabsInSight`, a tab cut at
  its end only where its icon shows (`ShrinkingRow.LeadOf`); every property list a `PropertyList<T>`,
  its values written through `ValueEditors` and `TypedRow`. A view is built
  when first shown: what the IDE writes while it's hidden lives in a model; a view letting go on
  `DetachedFromVisualTree` shows itself again on attach. What a view reads only while somebody looks asks
  `DockHost.IsSeen` (an agent looks at one hidden too), its place in the window `IsShown`. A side's two places share its height only through
  `DockShares.Halves`, a view saying what it needs by `IWantsHeight`, the panels' gap between them laid by the same
  `Fit`.
- **A folder left** (#3801): a view is made once and outlives its folder, so each window declares what becomes of what it
  shows (`ToolWindow.Leaves`): what it found or was given it lets go of there (`ToolWindowLeaves.Emptied`), run by
  `DockHost.LeaveFolder` alone, never by a call of its own in `EndSession` or `Bind`; an answer still awaited then is
  held to the session it was asked in.
- **The bar** (#3779) has the icons used all day; the other windows come once used, each declaring what brings it
  (`ToolWindow.Comes`): shown, begun by the person (`DockHost.Used`), or while the folder holds or runs what it stands
  for (`FolderHolds`, asked by `DockHost.Serve`), which no layout keeps. Whether one stands is `ToolWindow.IsOnStripe`,
  never `Unserved` alone, and in the default order none that comes moves one always there (`DockHost.OrderFirst`). Every
  list of the windows is `ToolWindowRows`'. Windows made one keep their former ids in `ToolWindowIds.Joined`, for kept
  layouts and themes; what an earlier version's layout becomes is `DockHost.WithBarNow`.
