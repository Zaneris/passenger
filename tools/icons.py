#!/usr/bin/env python3
"""Writes src/Passenger.App/Theme/Icons.axaml from Microsoft's Fluent UI System Icons (MIT), a few made of two of them,
and, where an icon is taken from Visual Studio Code, its Codicons (CC BY 4.0).

Each icon is fetched once into artifacts/icons/ and kept there (tools/fetched.py); the lists below are the only places an
icon is named.
"""
import importlib.util
import os
import re
import sys
import urllib.parse

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
_spec = importlib.util.spec_from_file_location("fetched", os.path.join(os.path.dirname(os.path.abspath(__file__)), "fetched.py"))
fetched = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = fetched
_spec.loader.exec_module(fetched)

# The repository's commit the icons come from, so every run draws the same ones.
COMMIT = "41089846ad80c5749df505aef35a68712c1561b9"
BASE = f"https://raw.githubusercontent.com/microsoft/fluentui-system-icons/{COMMIT}/assets"
CODICONS_COMMIT = "8d1826a9bce0a52283ecaeb63499c149e97a4f14"
CODICONS_BASE = f"https://raw.githubusercontent.com/microsoft/vscode-codicons/{CODICONS_COMMIT}/src/icons"

# Resource key, the icon's folder in the Fluent repo, and the file's size and style.
ICONS = [
    ("Explorer", "Folder", "20_regular"),
    ("FolderOpen", "Folder Open", "20_regular"),
    ("Structure", "Text Bullet List Tree", "20_regular"),
    ("Branch", "Branch", "20_regular"),
    ("Run", "Play", "20_filled"),
    ("Debug", "Bug", "20_regular"),
    ("Search", "Search", "20_regular"),
    # Back and Forward through the places left, on the title bar.
    ("Back", "Arrow Left", "20_regular"),
    ("Forward", "Arrow Right", "20_regular"),
    # The toolbar row's New Item, Save, Save All, Undo and Redo (its Open is FolderOpen).
    ("NewItem", "Document Add", "20_regular"),
    ("Save", "Save", "20_regular"),
    ("SaveAll", "Save Multiple", "20_regular"),
    ("Undo", "Arrow Undo", "20_regular"),
    ("Redo", "Arrow Redo", "20_regular"),
    ("Terminal", "Window Console", "20_regular"),
    ("Problems", "Warning", "20_regular"),
    ("Notifications", "Alert", "20_regular"),
    ("Settings", "Settings", "20_regular"),
    ("ChevronDown", "Chevron Down", "16_regular"),
    ("ChevronRight", "Chevron Right", "16_regular"),
    ("DocumentText", "Document Text", "20_regular"),
    ("Close", "Dismiss", "16_regular"),
    ("ArrowUp", "Arrow Up", "16_regular"),
    ("ArrowDown", "Arrow Down", "16_regular"),
    ("MatchCase", "Text Case Title", "16_regular"),
    ("WholeWord", "Text Whole Word", "20_regular"),
    ("Build", "Wrench", "20_regular"),
    ("RunOutline", "Play", "20_regular"),
    ("Stop", "Stop", "20_filled"),
    ("Rerun", "Arrow Clockwise", "20_regular"),
    ("Clear", "Delete", "20_regular"),
    ("Solution", "Grid", "20_regular"),
    # A solution folder is in no folder on disk: drawn in the folder look a disk folder is not (FileIcons.FolderLook).
    ("SolutionFolder", "Folder", "20_filled"),
    ("SolutionFolderOpen", "Folder Open", "20_filled"),
    ("Package", "Box Multiple", "20_regular"),
    # The Unity Packages window's stripe button: a Unity project's packages, drawn apart from NuGet's boxes.
    ("UnityPackages", "Cube", "20_regular"),
    ("Reference", "Link", "20_regular"),
    ("Error", "Error Circle", "20_regular"),
    ("Info", "Info", "20_regular"),
    ("Resume", "Play", "20_filled"),
    ("Pause", "Pause", "20_regular"),
    ("StepOver", "Arrow Step Over", "20_regular"),
    ("StepInto", "Arrow Step In", "20_regular"),
    ("StepOut", "Arrow Step Out", "20_regular"),
    ("RunToCursor", "Arrow Step In Right", "20_regular"),
    # Detach, after Stop: the debugger unplugged, the program left running.
    ("Detach", "Plug Disconnected", "20_regular"),
    # Smart Step Into: a call of the line chosen to step into, a target.
    ("SmartStepInto", "Target Arrow", "20_regular"),
    ("Breakpoints", "Record", "20_regular"),
    ("MuteBreakpoints", "Circle Off", "20_regular"),
    ("Evaluate", "Calculator", "20_regular"),
    ("Add", "Add", "16_regular"),
    ("Copy", "Copy", "16_regular"),
    ("Variable", "Braces Variable", "20_regular"),
    ("More", "More Vertical", "16_regular"),
    ("Minimize", "Subtract", "16_regular"),
    ("Tests", "Beaker", "20_regular"),
    ("Commit", "Checkmark", "20_regular"),
    ("Check", "Checkmark", "16_regular"),
    ("Menu", "Line Horizontal 3", "20_regular"),
    ("Rollback", "Arrow Undo", "20_regular"),
    ("Push", "Arrow Upload", "20_regular"),
    ("Diff", "Split Vertical", "20_regular"),
    ("Profile", "Top Speed", "20_regular"),
    ("Bookmark", "Bookmark", "20_regular"),
    ("TestPassed", "Checkmark", "16_filled"),
    ("TestFailed", "Dismiss", "16_filled"),
    ("TestSkipped", "Subtract", "16_filled"),
    ("TestNotRun", "Circle", "16_regular"),
    ("TestRunning", "Circle", "16_filled"),
    # The Unit Tests window's toolbar: every outcome's filter, Expand All, Collapse All and Group By.
    ("TestAll", "Circle Half Fill", "16_regular"),
    ("ExpandAll", "Arrow Expand All", "20_regular"),
    ("CollapseAll", "Arrow Collapse All", "20_regular"),
    ("GroupBy", "Group List", "20_regular"),
    # Its Continuous Testing: the affected tests run again after each change.
    ("ContinuousTesting", "Arrow Repeat All", "20_regular"),
    ("Pin", "Pin", "16_regular"),
    # The merge window's Apply All Non-Conflicting Changes (arrows meeting in the result) and Resolve Simple Conflicts.
    ("ApplyNonConflicts", "Arrow Minimize Vertical", "20_regular"),
    ("Wand", "Wand", "20_regular"),
    # An intercepted call's inlay hint: a path routed elsewhere, as the call goes to the method written in its place.
    ("Intercepted", "Arrow Routing", "20_regular"),
    # Local History's tool window and its labels.
    ("History", "History", "20_regular"),
    ("Label", "Tag", "16_regular"),
    # The gutter's mark where Show Fixes and Refactorings lists something: lit for a fix, unlit for refactorings alone.
    ("Fix", "Lightbulb", "16_filled"),
    ("Refactoring", "Lightbulb", "16_regular"),
    # A change bar's popup's Highlight Words: a highlighter pen.
    ("Highlight", "Highlight", "16_regular"),
    # Git log branches: a favourite's star (filled once marked), Update Selected, Navigate Log to Selected Branch Head.
    ("Star", "Star", "16_regular"),
    ("StarFilled", "Star", "16_filled"),
    ("Update", "Arrow Download", "16_regular"),
    ("Locate", "Target", "16_regular"),
    # A remote's branch in the Git log's label, beside its own name.
    ("Remote", "Cloud", "16_regular"),
    # The NuGet window's Sources tab: a feed's Edit, and the lock of one whose nuget.config holds its credentials.
    ("Edit", "Edit", "16_regular"),
    ("Lock", "Lock Closed", "16_regular"),
    # Settings' Keymap: Find Actions by Shortcut, a keyboard with a magnifier over it (Search drawn on it).
    ("Keyboard", "Keyboard", "20_regular"),
    # The Live Visual Tree: its window's tree of controls, and Select Element, a control picked in the app.
    ("LiveTree", "Organization", "20_regular"),
    ("SelectElement", "Select Object", "20_regular"),
    # A test frame's viewer: Zoom In, Zoom Out, Actual Size and Fit Zoom to Window.
    ("ZoomIn", "Zoom In", "20_regular"),
    ("ZoomOut", "Zoom Out", "20_regular"),
    ("ActualSize", "Ratio One To One", "20_regular"),
    ("ZoomFit", "Zoom Fit", "20_regular"),
    # The Run and Debug windows' Avalonia debug overlays: layers drawn over the app's window.
    ("Overlays", "Layer", "20_regular"),
    # A Godot game's loop stepped one frame while it is held.
    ("NextFrame", "Next", "20_regular"),
    # A debugged Godot game's audio muted from the Debug window's toolbar.
    ("MuteAudio", "Speaker Mute", "20_regular"),
    # Apply Hot Reload Changes on the toolbar and the Run and Debug windows: a flame.
    ("HotReload", "Fire", "20_regular"),
    # The Hierarchy window's stripe button: a type over the types it derives from or that derive from it.
    ("Hierarchy", "Diagram", "20_regular"),
    # The Modules window's stripe button: the pieces a debugged program has loaded.
    ("Modules", "Puzzle Piece", "20_regular"),
    # The Compiled Code window's stripe button: the code a build made of the file shown.
    ("CompiledCode", "Code", "20_regular"),
    # The Syntax Tree window's stripe button: the file's code as its parser reads it, part within part.
    ("SyntaxTree", "Braces", "20_regular"),
    # The Endpoints window's stripe button: the requests of the folder's .http files, sent over the web.
    ("Endpoints", "Globe", "20_regular"),
    # The Requests window's stripe button: what the running web apps are asked and answer.
    ("Requests", "Arrow Swap", "20_regular"),
    # The Containers window's stripe button: the engine's containers, images, volumes and networks, as a ship carries them.
    ("Containers", "Vehicle Ship", "20_regular"),
    # The Aspire window's stripe button: an AppHost over the resources it runs.
    ("Aspire", "Cube Tree", "20_regular"),
    # Attach to a service as it runs: the debugger plugged in, beside Detach's plug unplugged.
    ("Attach", "Plug Connected", "20_regular"),
    # The Database and Migrations windows: the database itself, and changes applied to it.
    ("Database", "Database", "20_regular"),
    ("Migrations", "Database Arrow Right", "20_regular"),
    # The database explorer's rows: a schema, a table, a view, a column, a key, an index, a routine and a SQL console.
    ("DatabaseSchema", "Organization", "20_regular"),
    ("DatabaseTable", "Table", "20_regular"),
    ("DatabaseView", "Table Search", "20_regular"),
    ("DatabaseColumn", "Column", "20_regular"),
    ("DatabaseKey", "Key", "20_regular"),
    ("DatabaseIndex", "Arrow Sort", "20_regular"),
    ("DatabaseRoutine", "Braces", "20_regular"),
    ("SqlConsole", "Window Console", "20_regular"),
    # A table's trigger (what fires as its rows change) and a statement's plan (the steps the database takes, as a tree).
    ("DatabaseTrigger", "Flash", "20_regular"),
    ("DatabasePlan", "Flowchart", "20_regular"),
    # A table tab's pages: its first, the one before, the one after and its last.
    ("FirstPage", "Arrow Previous", "20_regular"),
    ("PreviousPage", "Chevron Left", "20_regular"),
    ("NextPage", "Chevron Right", "20_regular"),
    ("LastPage", "Arrow Next", "20_regular"),
    # A web project's web root (wwwroot) in the Explorer: the folder whose files are served on the web.
    ("WebRootFolder", "Folder Globe", "20_regular"),
    # A signed commit's mark in the Git log: a good signature, one unverified, a bad one and one expired.
    ("SignatureGood", "Shield Checkmark", "16_regular"),
    ("SignatureUnverified", "Shield Question", "16_regular"),
    ("SignatureBad", "Shield Dismiss", "16_regular"),
    ("SignatureExpired", "Shield Error", "16_regular"),
    # A list's Sort and Filter menu (the NuGet window's packages and projects, Attach to Process's processes).
    ("Filter", "Filter", "20_regular"),
    # The Step Library window's stripe button: the shelf of steps a project's features may be written in.
    ("StepLibrary", "Library", "20_regular"),
    # The Dependency Map window's stripe button: nodes joined by what each uses.
    ("DependencyMap", "Flowchart", "20_regular"),
    # The Coverage window's stripe button: the share of the code a run of tests ran.
    ("Coverage", "Data Pie", "20_regular"),
    # The Properties window's stripe button: the list of what is chosen in a design, each value to edit.
    ("Properties", "Text Bullet List Square Edit", "20_regular"),
    # What a window writes out to a file a person names for another tool (the Coverage window's Cobertura report).
    ("Export", "Arrow Export Up", "20_regular"),
    # A project by what it builds, wherever a project is listed, where no window's icon says it.
    ("FunctionsApp", "Flash", "20_regular"),
    ("MauiApp", "Phone Laptop", "20_regular"),
    ("MobileApp", "Phone", "20_regular"),
    ("BlazorApp", "Globe Desktop", "20_regular"),
    ("WebApp", "Document Globe", "20_regular"),
    ("AvaloniaApp", "Desktop", "20_regular"),
    ("WpfApp", "Window", "20_regular"),
    ("FormsApp", "Form", "20_regular"),
    # The order the Tab key goes through a form's controls, on its design's bar.
    ("TabOrder", "Text Number List LTR", "20_regular"),
    ("DesktopApp", "Window Apps", "20_regular"),
    ("ClassLibrary", "Library", "20_regular"),
    ("SharedProject", "Folder Link", "20_regular"),
    # Open Worktree…'s mark of a worktree another window has open, beside this window's tick: a window.
    ("OtherWindow", "Window", "20_regular"),
]

# Resource key, then two icons (folder and size and style, as above) whose parts make it: the first's shape outside its
# badge (the corner right of and below its middle, where Fluent puts every badge), the second's badge inside it.
COMPOSED = [
    # A project's Properties in the Explorer: Folder Globe's folder, cut round its badge, with Calendar Settings' gear.
    ("PropertiesFolder", ("Folder Globe", "20_regular"), ("Calendar Settings", "20_regular")),
]

# Resource key, then an icon (as above) drawn mirrored left to right: the twin of one going the other way.
MIRRORED = []

# Resource key, an icon (as above), and how far across its figures after its first are moved: its dot, where an arc lands.
SHIFTED = [
    # Step back debugging: Step Over's arc turned back, and its own, each landing on the moment it steps to, not over a call.
    ("StepBack", ("Arrow Step Back", "20_regular"), -6),
    ("StepForward", ("Arrow Step Over", "20_regular"), 6),
]

# Resource key and the Codicon's name.
CODICONS = [
    # A XAML or Markdown file's preview beside its editor, shown or hidden from the editor's tab strip.
    ("Preview", "open-preview"),
    # Find's In Selection, the find bar's option looking only inside the stretch it was turned on over.
    ("Selection", "list-selection"),
    # A Blazor Web App's client, whose code runs in the browser: a page in one, beside its server's globe.
    ("BlazorClient", "browser"),
]


def fetch(folder, stem, cache):
    name = f"ic_fluent_{folder.lower().replace(' ', '_')}_{stem}.svg"
    return fetched.text(f"{BASE}/{urllib.parse.quote(folder)}/SVG/{name}", os.path.join(cache, name))


def main():
    root = fetched.ROOT
    cache = os.path.join(root, "artifacts", "icons", COMMIT)
    codicons = os.path.join(root, "artifacts", "icons", "codicons-" + CODICONS_COMMIT)
    lines = [
        '<ResourceDictionary xmlns="https://github.com/avaloniaui"',
        '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">',
        "    <!-- Written by tools/icons.py from Fluent UI System Icons (MIT) and Codicons (CC BY 4.0), Microsoft's; see",
        "         THIRD_PARTY_NOTICES.md. F1 is the nonzero fill rule the SVGs are drawn for. -->",
    ]
    for key, folder, stem in ICONS:
        lines.append(geometry(key, f"{folder} {stem}", fetch(folder, stem, cache)))
    for key, name in CODICONS:
        lines.append(geometry(key, name, fetched.text(f"{CODICONS_BASE}/{name}.svg", os.path.join(codicons, name + ".svg"))))
    for key, (folder, stem), (badged, badge_stem) in COMPOSED:
        shape = [p for p in parts(f"{folder} {stem}", fetch(folder, stem, cache)) if not in_badge(p, stem)]
        badge = [p for p in parts(f"{badged} {badge_stem}", fetch(badged, badge_stem, cache)) if in_badge(p, badge_stem)]
        if not shape or not badge or stem != badge_stem:
            sys.exit(f"icons: {key} has no shape of {folder} or no badge of {badged} at its size")
        lines.append(f'    <StreamGeometry x:Key="Icon.{key}">F1 {"".join(shape + badge)}</StreamGeometry>')
    for key, (folder, stem) in MIRRORED:
        lines.append(f'    <StreamGeometry x:Key="Icon.{key}">F1 {mirrored(f"{folder} {stem}", fetch(folder, stem, cache), stem)}</StreamGeometry>')
    for key, (folder, stem), across in SHIFTED:
        figures = parts(f"{folder} {stem}", fetch(folder, stem, cache))
        if len(figures) < 2:
            sys.exit(f"icons: {key}'s {folder} has no figure after its first to move")
        lines.append(f'    <StreamGeometry x:Key="Icon.{key}">F1 {"".join([figures[0]] + [moved(f, across) for f in figures[1:]])}</StreamGeometry>')
    lines.append("</ResourceDictionary>")
    target = os.path.join(root, "src", "Passenger.App", "Theme", "Icons.axaml")
    with open(target, "w", encoding="utf-8") as out:
        out.write("\n".join(lines) + "\n")
    print(f"icons: {len(ICONS) + len(CODICONS) + len(COMPOSED) + len(MIRRORED) + len(SHIFTED)} written to {os.path.relpath(target, root)}")


def path_of(named, svg):
    paths = re.findall(r'<path[^>]*\sd="([^"]+)"', svg)
    if len(paths) != 1 or re.search(r"<(rect|circle|line|polygon|g)\b", svg):
        sys.exit(f"icons: {named} is not a single path")
    return paths[0]


def geometry(key, named, svg):
    return f'    <StreamGeometry x:Key="Icon.{key}">F1 {path_of(named, svg)}</StreamGeometry>'


def parts(named, svg):
    """An icon's path split where each of its figures begins, every command absolute, so a figure is placed by its start."""
    data = path_of(named, svg)
    if re.search(r"[a-df-z]", data):
        sys.exit(f"icons: {named} has relative commands, whose figures cannot be taken apart")
    return [part for part in re.split(r"(?=M)", data) if part]


def mirrored(named, svg, stem):
    """An icon's path flipped left to right about its middle, each x taken from its size: one of absolute moves, lines and
    curves alone, as an arc's sweep would turn too."""
    data = path_of(named, svg)
    if re.search(r"[^MLCHVZ\d\s.,-]", data):
        sys.exit(f"icons: {named} has relative commands or arcs, which a mirror cannot take as they are")
    size = int(stem.split("_")[0])
    out = []
    for command, numbers in re.findall(r"([MLCHVZ])([^MLCHVZ]*)", data):
        values = [float(n) for n in re.findall(r"-?\d*\.?\d+(?:e-?\d+)?", numbers)]
        flipped = [size - v if command == "H" or command != "V" and i % 2 == 0 else v for i, v in enumerate(values)]
        out.append(command + " ".join(f"{v:.5f}".rstrip("0").rstrip(".") for v in flipped))
    return "".join(out)


def moved(part, across):
    """A figure of absolute moves, lines and curves moved across by <across>, each x and H's value taken; nothing else."""
    if re.search(r"[^MLCHVZ\d\s.,-]", part):
        sys.exit("icons: a figure to move has relative commands or arcs")
    out = []
    for command, numbers in re.findall(r"([MLCHVZ])([^MLCHVZ]*)", part):
        values = [float(n) for n in re.findall(r"-?\d*\.?\d+(?:e-?\d+)?", numbers)]
        values = [v + across if command == "H" or command != "V" and i % 2 == 0 else v for i, v in enumerate(values)]
        out.append(command + " ".join(f"{v:.5f}".rstrip("0").rstrip(".") for v in values))
    return "".join(out)


def in_badge(part, stem):
    """Whether a figure begins in the badge's corner: right of and below the icon's middle."""
    x, y = (float(n) for n in re.findall(r"-?\d*\.?\d+", part)[:2])
    middle = int(stem.split("_")[0]) / 2
    return x >= middle and y >= middle


if __name__ == "__main__":
    main()
