using System.Text.Json;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>Rider's keymaps as Passenger's presets follow them: each action's keys, double taps and mouse shortcuts in
/// Rider's seven keymaps, resolved as IntelliJ resolves them (the keymap's own list, the action it takes its shortcuts from,
/// its parent, and plugins' descriptors) by tools/rider-keymaps.py into RiderKeymaps.json; which of Rider's actions each
/// of Passenger's takes the shortcuts of; and where a keymap here differs from Rider's on purpose, with why.</summary>
internal static class RiderKeymaps
{
    public const string Default = "$default";
    public const string MacOS = "Mac OS X 10.5+";
    public const string VisualStudio = "Visual Studio";
    public const string VisualStudioMac = "Visual Studio OSX";
    public const string VSCode = "VSCode";
    public const string VSCodeMac = "VSCode OSX";
    public const string Emacs = "Emacs";

    private static readonly Dictionary<string, Dictionary<string, string[]>> Resolved = Read();

    /// <summary>Each of Passenger's actions Rider has, with the actions of Rider's whose keys and mouse shortcuts it takes
    /// (<see cref="RiderActionMap.Actions"/>).</summary>
    public static readonly (string[] Ours, string[] Riders)[] Actions = RiderActionMap.Actions;

    /// <summary>Where a keymap here differs from Rider's on purpose: a shortcut it keeps that Rider's lacks, or one of Rider's
    /// it leaves to another action (or to the system), each by the first of its row's actions and why.</summary>
    public static readonly (string Keymap, string Action, string Shortcut, bool Kept, string Why)[] Differences =
    [
        (VisualStudioMac, EditorActions.WordRight, "control alt F", false, "Structure's, which the keymap gives it too"),
        (VisualStudioMac, EditorActions.TextStart, "meta UP", true, "macOS's own key to the text's start"),
        (VisualStudioMac, EditorActions.TextEnd, "meta DOWN", true, "macOS's own key to the text's end"),
        (VisualStudioMac, EditorActions.Delete, "BACK_SPACE", false, "Backspace's, which Rider gives Delete in a list alone"),
        (VisualStudioMac, EditorActions.MoveLineUp, "alt UP", true, "Visual Studio's own Move Line Up, Parameter Info's overloads taking it while it shows"),
        (VisualStudioMac, EditorActions.MoveLineDown, "alt DOWN", true, "Visual Studio's own Move Line Down, Parameter Info's overloads taking it while it shows"),
        (VisualStudioMac, EditorActions.ToggleLineComment, "meta SLASH", true, "the comment key every other keymap has"),
        (VisualStudioMac, EditorActions.ToggleLineComment, "meta DIVIDE", true, "the keypad's / beside the comment key"),
        (VisualStudioMac, EditorActions.ToggleLineComment, "meta K , U", true, "Uncomment's chord with its second key alone, as Comment's is"),
        (VisualStudioMac, AppActions.Exit, "meta Q", false, "the application menu's Quit, which macOS gives the key"),
        (VisualStudioMac, AppActions.CloseTab, "meta W", true, "macOS's own Close"),
        (VisualStudioMac, AppActions.BuildSelected, "meta shift F7", false, "Related Symbol's, which the keymap gives it too"),
        (VisualStudioMac, AppActions.ReformatWithPrettier, "meta alt shift P", false, "Previous Change's, which the keymap gives it too"),
        (VisualStudioMac, AppActions.SafeDelete, "alt DELETE", false, "Delete Word Right's in the editor, which the keymap gives it too"),
        (VisualStudioMac, AppActions.ShowContextMenu, "shift F10", true, "the keymap's one key to a place's menu, as VS Code's for macOS has it"),
        (VisualStudioMac, AppActions.MethodUp, "control shift UP", false, "Clone Caret Above's, which the keymap gives it too"),
        (VisualStudioMac, AppActions.MethodDown, "control shift DOWN", false, "Clone Caret Below's, which the keymap gives it too"),
        (VisualStudioMac, AppActions.CodeBlockStart, "meta alt OPEN_BRACKET", false, "Select Containing Declaration's, which Rider's own descriptor gives it"),
        (VisualStudioMac, AppActions.QuickImplementations, "meta Y", false, "Redo's, Visual Studio's own"),
        (VisualStudioMac, EditorActions.ToggleColumnMode, "meta shift 8", false, "Show Tests', which the keymap gives it too"),
        (VSCodeMac, EditorActions.ToggleColumnMode, "alt shift I", false, "Caret Per Line's, which the keymap gives it too"),
        (VisualStudio, AppActions.CancelBuild, "control F9", false, "Toggle Breakpoint Enabled's, which the keymap gives it too"),
        (VisualStudioMac, AppActions.CancelBuild, "meta F9", false, "Toggle Breakpoint Enabled's, which the keymap gives it too"),
        (VisualStudio, EditorActions.MoveLineUp, "alt UP", true, "Visual Studio's own Move Line Up, over Rider's Method Up"),
        (VisualStudio, EditorActions.MoveLineDown, "alt DOWN", true, "Visual Studio's own Move Line Down, over Rider's Method Down"),
        (VisualStudio, AppActions.MethodUp, "alt UP", false, "Move Line Up's, Visual Studio's own"),
        (VisualStudio, AppActions.MethodDown, "alt DOWN", false, "Move Line Down's, Visual Studio's own"),
        (VisualStudio, EditorActions.ToggleLineComment, "control SLASH", true, "the comment key every other keymap has"),
        (VisualStudio, EditorActions.ToggleLineComment, "control DIVIDE", true, "the keypad's / beside the comment key"),
        (VisualStudio, EditorActions.ToggleLineComment, "control K , U", true, "Uncomment's chord with its second key alone, as Comment's is"),
        (VisualStudio, EditorActions.ColumnSelectionDrag, "alt shift button1", false, "Column Selection from Caret's click, a drag going on with it"),
        (VisualStudio, AppActions.NewItem, "alt INSERT", false, "Generate's in the editor, which Rider gives it too"),
        (VisualStudio, AppActions.ReformatWithPrettier, "control alt shift P", false, "Previous Change's, which the keymap gives it too"),
        (VSCodeMac, EditorActions.Delete, "BACK_SPACE", false, "Backspace's, which Rider gives Delete in a list alone"),
        (VSCodeMac, EditorActions.ColumnSelectionDrag, "alt shift button1", false, "Column Selection from Caret's click, a drag going on with it"),
        (VSCodeMac, AppActions.Exit, "meta Q", false, "the application menu's Quit, which macOS gives the key"),
        (VSCodeMac, AppActions.FindPrevious, "meta shift F5", false, "Rerun's, as VS Code's Restart"),
        (VSCodeMac, AppActions.Debug, "F5", false, "Resume's, which starts debugging when nothing is debugged"),
        (VSCodeMac, AppActions.DebugHere, "control shift D", false, "Debug Tests', which Rider gives it at a test"),
        (VSCodeMac, AppActions.SurroundWith, "meta alt T", false, "Close Other Tabs', the keymap's own over the one it inherits"),
        (VSCodeMac, AppActions.AttachToProcess, "alt shift F5", false, "Previous Change's, the keymap's own over the one it inherits"),
        (VSCodeMac, AppActions.RunTests, "control shift R", false, "Refactor This', the keymap's own over the one it inherits"),
        (VSCodeMac, AppActions.RunAllTests, "meta SEMICOLON , L", false, "Rerun's, the keymap's own over the one it inherits"),
        (VSCodeMac, AppActions.CollapseSelection, "meta PERIOD", false, "Quick Fix's, as VS Code's"),
        (VSCodeMac, AppActions.CollapseBlock, "meta alt OPEN_BRACKET", false, "Collapse's, the keymap's own"),
        (VSCode, EditorActions.ColumnSelectionDrag, "alt shift button1", false, "Column Selection from Caret's click, a drag going on with it"),
        (VSCode, AppActions.NextProjectWindow, "control W", false, "Close's, as VS Code's Ctrl+W"),
        (VSCode, AppActions.Debug, "F5", false, "Resume's, which starts debugging when nothing is debugged"),
        (VSCode, AppActions.RunHere, "control shift F10", false, "Run Tests', which Rider gives it at a test"),
        (VSCode, AppActions.ShrinkSelection, "control shift W", false, "Close Solution's, the keymap's own over the one it inherits"),
        (VSCode, AppActions.RunAllTests, "control SEMICOLON , L", false, "Rerun's, the keymap's own over the one it inherits"),
        (VSCode, AppActions.FindPreviousWordAtCaret, "control shift F3", false, "Find Previous', the keymap's own over the one it inherits"),
        (VSCode, AppActions.AppendToTestSession, "control SEMICOLON , A", false, "Choose Run Configuration's, which the keymap gives it too"),
        (VSCodeMac, AppActions.AppendToTestSession, "meta SEMICOLON , A", false, "Choose Run Configuration's, which the keymap gives it too"),
        (MacOS, EditorActions.TextStart, "meta UP", true, "macOS's own key to the text's start"),
        (MacOS, EditorActions.TextEnd, "meta DOWN", true, "macOS's own key to the text's end"),
        (MacOS, EditorActions.Delete, "BACK_SPACE", false, "Backspace's, which Rider gives Delete in a list alone"),
        (MacOS, EditorActions.Delete, "meta BACK_SPACE", false, "Delete Line's in the editor, which the keymap gives it too"),
        (MacOS, EditorActions.ColumnSelectionDrag, "button2", false, "Go to Declaration's, which the keymap gives it over the drag it inherits"),
        (MacOS, AppActions.Exit, "meta Q", false, "the application menu's Quit, which macOS gives the key"),
        (MacOS, AppActions.JumpToNavigationBar, "meta UP", false, "Text Start's, macOS's own"),
        (MacOS, AppActions.RunHere, "control shift R", false, "Run Tests', which Rider gives it at a test"),
        (MacOS, AppActions.DebugHere, "control shift D", false, "Debug Tests', which Rider gives it at a test"),
        (Default, AppActions.RunHere, "control shift F10", false, "Run Tests', which Rider gives it at a test"),
        (VSCode, AppActions.DatabaseRun, "control ENTER", true, "Start New Line's, which a console takes to run its statement"),
        (VSCodeMac, AppActions.DatabaseRun, "meta ENTER", true, "Start New Line's, which a console takes to run its statement"),
        (Emacs, AppActions.RunHere, "control shift F10", false, "Run Tests', which Rider gives it at a test"),
        (Emacs, AppActions.FindInSelection, "control alt E", false, "Method Down's, the keymap's own over the one it inherits"),
        (Emacs, AppActions.DatabaseHistory, "control alt E", false, "Method Down's, the keymap's own over the one it inherits"),
        (Emacs, AppActions.Stage, "control alt A", false, "Method Up's, the keymap's own over the one it inherits"),
        (Emacs, AppActions.CompareFiles, "control D", false, "Delete's, the keymap's own over the one it inherits"),
        (Emacs, AppActions.ShowDiff, "control D", false, "Delete's, the keymap's own over the one it inherits"),
        (Emacs, AppActions.Commit, "control K", false, "Cut to Line End's, the keymap's own over the one it inherits"),
        (Emacs, AppActions.ShowSettings, "control alt S", false, "Find's, the keymap's own over the one it inherits"),
        (Emacs, AppActions.NextOverload, "control DOWN", false, "the paragraph move's, the keymap's own over the one it inherits"),
        (Emacs, AppActions.PreviousOverload, "control UP", false, "the paragraph move's, the keymap's own over the one it inherits"),
        (Emacs, EditorActions.ExpandWord, "alt SLASH", false, "Basic Completion's, the keymap's own over the one it inherits"),
        .. (OperatingSystem.IsMacOS() ? MacEmacs : []),
    ];

    /// <summary>Passenger's own keys for actions none of Rider's keymaps has, each a key no other action of the keymap has:
    /// step back debugging's, brackets for time (the Mac's Option with a bracket types a character, and off the Mac every
    /// other bracket is a keymap's own, so Out and Into take the keys below them), each with its keys off the Mac and on it.</summary>
    public static (string Action, string[] Others, string[] MacOS)[] Own =>
    [
        (AppActions.StepBack, ["alt OPEN_BRACKET"], ["control meta OPEN_BRACKET"]),
        (AppActions.StepForward, ["alt CLOSE_BRACKET"], ["control meta CLOSE_BRACKET"]),
    ];

    /// <summary>The Mac's own keys Emacs's keymap keeps there, which Rider's Emacs keymap leaves out, as Visual Studio OSX's.</summary>
    private static (string Keymap, string Action, string Shortcut, bool Kept, string Why)[] MacEmacs =>
    [
        (Emacs, EditorActions.Copy, "meta C", true, "macOS's own Copy"), (Emacs, EditorActions.Paste, "meta V", true, "macOS's own Paste"),
        (Emacs, EditorActions.Cut, "meta X", true, "macOS's own Cut"), (Emacs, EditorActions.Undo, "meta Z", true, "macOS's own Undo"),
        (Emacs, EditorActions.Redo, "meta shift Z", true, "macOS's own Redo"), (Emacs, EditorActions.SelectAll, "meta A", true, "macOS's own Select All"),
        (Emacs, AppActions.Save, "meta S", true, "macOS's own Save"), (Emacs, AppActions.CloseTab, "meta W", true, "macOS's own Close"),
        (Emacs, AppActions.ShowSettings, "meta COMMA", true, "macOS's own Settings"),
    ];

    /// <summary>The keymap of Rider's that a preset is on this platform.</summary>
    public static string Of(KeymapPreset preset) => (preset, OperatingSystem.IsMacOS()) switch
    {
        (KeymapPreset.VSCode, true) => VSCodeMac,
        (KeymapPreset.VSCode, false) => VSCode,
        (KeymapPreset.IntelliJ, true) => MacOS,
        (KeymapPreset.IntelliJ, false) => Default,
        (KeymapPreset.Emacs, _) => Emacs,
        (_, true) => VisualStudioMac,
        _ => VisualStudio,
    };

    /// <summary>An action's keys and double taps in one of Rider's keymaps, in the keymap notation.</summary>
    public static IReadOnlyList<string> Resolve(string keymap, string action) =>
        [.. Listed(keymap, action).Where(t => !MouseShortcut.IsMouse(t)).Select(t => Shortcut.Parse(t).Notation())];

    /// <summary>An action's mouse shortcuts in one of Rider's keymaps, in the keymap notation.</summary>
    public static IReadOnlyList<string> ResolveMouse(string keymap, string action) =>
        [.. Listed(keymap, action).Where(MouseShortcut.IsMouse).Select(t => MouseShortcut.Parse(t).Notation())];

    private static string[] Listed(string keymap, string action) =>
        Resolved.TryGetValue(action, out Dictionary<string, string[]>? keymaps) && keymaps.TryGetValue(keymap, out string[]? listed) ? listed : [];

    private static Dictionary<string, Dictionary<string, string[]>> Read()
    {
        using JsonDocument file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "RiderKeymaps.json")));
        return file.RootElement.GetProperty("actions").Deserialize<Dictionary<string, Dictionary<string, string[]>>>()!;
    }
}
