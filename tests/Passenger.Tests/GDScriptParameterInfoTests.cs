using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>A GDScript's Parameter Info from Passenger's own reading, Godot's server held at its start where a Godot is
/// found (never started where none is): after a call's bracket the signature of what it calls, a script's function as
/// written, a signal's emit, with the parameter the caret is at marked in it as every card marks it, moving on at each
/// comma, to a rest parameter past the last, and gone at the closing bracket; and after a function put in by completion,
/// its parentheses holding the caret. A Godot editor of its own each where one is found, so run in ProcessAlone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class GDScriptParameterInfoTests
{
    private const string Script = "extends Node\n\nsignal scored(points: int, by: String)\n\n\n"
        + "## Grows the count.\nfunc grow(by: int = 1, times := 2) -> int:\n\treturn by * times\n\n\n"
        + "func total(first: int, ...more: Array) -> int:\n\treturn first + more.size()\n\n\n"
        + "func _ready() -> void:\n\tpass\n";

    private readonly string folder;
    private readonly GodotFound? godot = GodotExecutables.Find(null);

    public GDScriptParameterInfoTests()
    {
        folder = TestFolders.Create("gdscript-parameters-");
        TestFolders.Write(folder, "project.godot", "; Engine configuration file.\nconfig_version=5\n\n[application]\n\nconfig/name=\"Parameters\"\n");
        TestFolders.Write(folder, "main.gd", Script);
    }

    /// <summary>A script's function and signal show their signature and the parameter at the caret.</summary>
    [AvaloniaFact]
    public void A_calls_signature_shows_its_parameter_at_the_caret()
    {
        Flow.StepApart<GDScriptParameterInfoTests>(nameof(A_scripts_function_and_signal_show_their_signature_and_the_parameter_the_caret_is_at),
            test => test.A_scripts_function_and_signal_show_their_signature_and_the_parameter_the_caret_is_at());
    }

    private void A_scripts_function_and_signal_show_their_signature_and_the_parameter_the_caret_is_at()
    {
        (MainWindow window, TaskCompletionSource release, List<(string Words, AutomationLiveSetting Live)> heard) = Open();
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PlaceAfter(editor, "\tpass");
            editor.Focus();
            Ui.Press(window, "ENTER", settle: false);
            window.KeyTextInput("grow");
            Ui.Press(window, "ESCAPE", settle: false);
            window.KeyTextInput("(");
            Signed(window, "func grow(by: int = 1, times = 2) -> int", "by: int = 1");
            Assert.Contains("Grows the count.", window.Assist.SignatureText, StringComparison.Ordinal);
            string first = "Parameter Info, func grow(by: int = 1, times = 2) -> int";
            bool told = Ui.Pumped(() => heard.Any(h => h.Words.StartsWith(first, StringComparison.Ordinal)
                && h.Words[first.Length..].Contains("by: int = 1", StringComparison.Ordinal) && h.Words.Contains("Grows the count.", StringComparison.Ordinal)), TimeSpan.FromSeconds(10));
            Assert.True(told, $"A screen reader heard {AccessibilityTests.Said(heard)}, not the signature, then the parameter at the caret and the function's words");
            window.KeyTextInput("3");
            window.KeyTextInput(",");
            Signed(window, "func grow(", "times = 2");
            window.KeyTextInput("4");
            window.KeyTextInput(")");
            bool gone = Ui.Pumped(() => window.Assist.SignatureText is null, TimeSpan.FromSeconds(10));
            Assert.True(gone, $"The signature to go at the closing bracket: {window.Assist.SignatureText}");

            Ui.Press(window, "ENTER", settle: false);
            window.KeyTextInput("scored.emit");
            Ui.Press(window, "ESCAPE", settle: false);
            window.KeyTextInput("(");
            Signed(window, "signal scored(points: int, by: String)", "points: int");

            Ui.Press(window, "END", settle: false);
            Ui.Press(window, "ENTER", settle: false);
            window.KeyTextInput("self.scored.emit");
            Ui.Press(window, "ESCAPE", settle: false);
            window.KeyTextInput("(");
            Signed(window, "signal scored(points: int, by: String)", "points: int");

            Ui.Press(window, "END", settle: false);
            Ui.Press(window, "ENTER", settle: false);
            window.KeyTextInput("total");
            Ui.Press(window, "ESCAPE", settle: false);
            window.KeyTextInput("(1, 2,");
            Signed(window, "func total(first: int, ...more: Array) -> int", "...more: Array");

            Ui.Press(window, "END", settle: false);
            Ui.Press(window, "ENTER", settle: false);
            window.KeyTextInput("g");
            window.KeyTextInput("row");
            bool listed = Ui.Pumped(() => window.Assist.CompletionLabels.FirstOrDefault() == "grow", TimeSpan.FromSeconds(30));
            Assert.True(listed, $"grow first in the list: {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
            Ui.Press(window, "ENTER", settle: false);
            Signed(window, "func grow(", "by: int = 1");
            Assert.True(window.Session.Web?.For(window.EditorArea.Active!) is not { Serving: true }, "Godot's server answered: the test's hold of its start did not hold");
        }
        finally
        {
            window.Close();
            release.SetResult();
        }
    }

    /// <summary>Parameter Info showing a signature with the parameter the caret is at marked in it, waited for with the
    /// window's loop run: marked as every card marks it (<see cref="ColouredCode.Marked"/>), never a line of its own.</summary>
    private static void Signed(MainWindow window, string signature, string parameter)
    {
        bool signed = Ui.Pumped(() => window.Assist.SignatureText is { } shown && shown.Contains(signature, StringComparison.Ordinal)
            && Marked(window) is [var marked] && marked == parameter, TimeSpan.FromSeconds(60));
        Assert.True(signed, $"Parameter Info to show {signature} with {parameter} marked in it, not {string.Join(", ", Marked(window))}: {window.Assist.SignatureText}");
        Assert.True(!window.Assist.SignatureText!.Split('\n').Skip(1).Contains(parameter),
            $"Parameter Info writes {parameter} again as a line of its own under the signature, where every other card marks it in the signature alone: {window.Assist.SignatureText}");
    }

    /// <summary>The stretch of each signature Parameter Info marks.</summary>
    private static string[] Marked(MainWindow window) => [.. window.Assist.SignatureCard?.GetVisualDescendants().OfType<ColouredCode>().Where(c => c.Marked is not null)
        .Select(c => c.Code.Substring(c.Marked!.Value.Start, c.Marked.Value.Length)) ?? []];

    /// <summary>The window on the folder, what a screen reader hears from before its script opens, and the hold of Godot's
    /// server, which no settle outlasts while it holds.</summary>
    private (MainWindow Window, TaskCompletionSource Release, List<(string Words, AutomationLiveSetting Live)> Heard) Open()
    {
        MainWindow window = new()
        {
            Width = 1200,
            Height = 800,
            StartsLanguageServer = false,
            GodotEnvironment = GodotTests.Game.Home(folder + "-home"),
            GodotHeadlessAtOpen = true,
        };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        List<(string Words, AutomationLiveSetting Live)> heard = AccessibilityTests.Listen(window);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<int>? held = godot is { Exists: true } ? window.Session.Web?.HoldNextConfigure(release.Task) : null;
        Assert.Null(window.OpenFile(Path.Combine(folder, "main.gd")));
        if (held is not null)
        {
            Ui.AwaitPumped(held, "Godot's GDScript server held at its start", TimeSpan.FromMinutes(1));
        }
        return (window, release, heard);
    }
}
