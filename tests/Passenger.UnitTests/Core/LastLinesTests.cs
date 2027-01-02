using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A program's last lines as its end is told: the exception .NET reports as it ends the program named whatever
/// number of frames follows it, its inner ones with it, and what the program last said otherwise.</summary>
public class LastLinesTests
{
    [Fact]
    public void A_programs_last_lines_name_the_exception_that_ended_it_with_its_inner_ones() => Cases.All(
        ("An exception that ended the program is named above however many frames its trace has", An_exception_that_ended_the_program_is_named_above_however_many_frames_its_trace_has),
        ("An exceptions inner ones are named with it and the end of an inner trace is one of its frames", An_exceptions_inner_ones_are_named_with_it_and_the_end_of_an_inner_trace_is_one_of_its_frames),
        ("An exception whose head has several lines is told from its first", An_exception_whose_head_has_several_lines_is_told_from_its_first),
        ("A line after a trace is what the program last said", A_line_after_a_trace_is_what_the_program_last_said),
        ("A program that said nothing has no last line", A_program_that_said_nothing_has_no_last_line),
        ("A stack overflow is told with where it stands", A_stack_overflow_is_told_with_where_it_stands));

    private void An_exception_that_ended_the_program_is_named_above_however_many_frames_its_trace_has()
    {
        LastLines lines = new(5);
        lines.Heard("Initializing application in design mode");
        lines.Heard("Unhandled exception. System.InvalidOperationException: The calling thread cannot access this object");
        foreach (string frame in (string[])["Avalonia.Threading.Dispatcher.VerifyAccess()", "Avalonia.Rendering.UiThreadRenderTimer..ctor(Int32 fps)",
            "Avalonia.AppBuilder.SetupUnsafe()", "Avalonia.AppBuilder.Setup()", "Avalonia.AppBuilder.SetupWithoutStarting()",
            "Avalonia.Designer.HostApp.Program.Main(String[] args)"])
        {
            lines.Heard("   at " + frame);
        }

        Assert.Equal("Unhandled exception. System.InvalidOperationException: The calling thread cannot access this object", lines.Last);
        Assert.Equal(6, lines.Kept.Count);
        Assert.Equal("Unhandled exception. System.InvalidOperationException: The calling thread cannot access this object", lines.Kept[0]);
        Assert.Equal("   at Avalonia.Designer.HostApp.Program.Main(String[] args)", lines.Kept[^1]);
    }

    private void An_exceptions_inner_ones_are_named_with_it_and_the_end_of_an_inner_trace_is_one_of_its_frames()
    {
        LastLines lines = new(3);
        lines.Heard("Unhandled exception. System.TypeInitializationException: The type initializer for 'SkiaSharp.SkiaApi' threw an exception.");
        lines.Heard(" ---> System.DllNotFoundException: Unable to load shared library 'libSkiaSharp'");
        lines.Heard("   at SkiaSharp.SkiaApi..cctor()");
        lines.Heard("   --- End of inner exception stack trace ---");
        lines.Heard("   at Avalonia.Skia.SkiaPlatform.Initialize()");
        lines.Heard("   at Avalonia.AppBuilder.Setup()");

        Assert.Equal("Unhandled exception. System.TypeInitializationException: The type initializer for 'SkiaSharp.SkiaApi' threw an exception. "
            + "---> System.DllNotFoundException: Unable to load shared library 'libSkiaSharp'", lines.Last);
        Assert.Equal(5, lines.Kept.Count);
    }

    /// <summary>A file that won't load, which .NET reports with a line of its own, and a message of more lines than are kept (#4294).</summary>
    private void An_exception_whose_head_has_several_lines_is_told_from_its_first()
    {
        const string Unloaded = "Unhandled exception. System.IO.FileNotFoundException: Could not load file or assembly 'Microsoft.Build'.";
        foreach ((string expected, string[] report) in ((string, string[])[])
        [
            ($"{Unloaded} File name: 'Microsoft.Build'", [Unloaded, "File name: 'Microsoft.Build'"]),
            ($"{Unloaded} File name: 'Microsoft.Build' ---> System.IO.IOException: gone", [Unloaded, "File name: 'Microsoft.Build'", " ---> System.IO.IOException: gone"]),
            ("Unhandled exception. System.Exception: one two three four five", ["Unhandled exception. System.Exception: one", "two", "", "three", "four", "five", "six", " ---> seven"]),
        ])
        {
            LastLines lines = new(3);
            lines.Heard("said before");
            foreach (string line in (string[])[.. report, "   at Passenger.Host.Program.Main()"])
            {
                lines.Heard(line);
            }
            Assert.Equal((expected, expected), (lines.Crash, lines.Last));
        }

        // One the program caught and wrote itself is no crash, its file named with it.
        LastLines caught = new(3);
        caught.Heard("System.IO.FileLoadException: Could not load");
        caught.Heard("File name: 'Shop'");
        caught.Heard("   at Shop.Program.Main()");
        Assert.Equal((null, "System.IO.FileLoadException: Could not load File name: 'Shop'"), (caught.Crash, caught.Last));
    }

    private void A_line_after_a_trace_is_what_the_program_last_said()
    {
        LastLines lines = new(5);
        lines.Heard("Unhandled exception. System.Exception: handled and logged");
        lines.Heard("   at Gallery.App.Initialize()");
        lines.Heard("the previewer's last words");
        lines.Heard("   ");

        Assert.Equal("the previewer's last words", lines.Last);
        Assert.Null(lines.Crash);
        Assert.Equal(["Unhandled exception. System.Exception: handled and logged", "   at Gallery.App.Initialize()", "the previewer's last words"], lines.Kept);
    }

    private void A_program_that_said_nothing_has_no_last_line()
    {
        LastLines lines = new(5);
        lines.Heard("");

        Assert.Null(lines.Last);
        Assert.Empty(lines.Kept);
    }

    /// <summary>Reports as .NET 8 to 11 write them, the designer's cut to the frames that matter.</summary>
    private void A_stack_overflow_is_told_with_where_it_stands()
    {
        const string Dashes = "--------------------------------";
        foreach ((string expected, string[] report) in ((string, string[])[])
        [
            ("Stack overflow. at Shop.Tree.Measure",
                ["Stack overflow.", "Repeated 261326 times:", Dashes, "   at Shop.Tree.Measure(Int32)", Dashes, "   at Program.<Main>$(System.String[])"]),
            ("Stack overflow. at Shop.Tree.Pong",
                ["Stack overflow.", "Repeat 130663 times:", Dashes, "   at System.Object.ToString()", "   at Shop.Tree.Pong(Int32)", "   at Shop.Tree.Ping(Int32)", Dashes, "   at Shop.Program.Main()"]),
            ("Stack overflow. at System.Windows.Forms.TreeView.WndProc",
                ["Stack overflow.", "   at System.Windows.Forms.Design.ControlDesigner.WndProc(System.Windows.Forms.Message ByRef)", "   at Passenger.Win32.Move..ctor(Passenger.Win32.Window, IntPtr)",
                    "Repeated 315 times:", Dashes, "   at Passenger.Win32.TreeView.<Moved>g__Down|72_0()",
                    "   at Windows.Win32.PInvokeCore.CallWindowProc[[Windows.Win32.Foundation.HWND, System.Private.Windows.Core, Version=11.0.0.0]](Void*, UInt32)",
                    "   at System.Windows.Forms.Control.DefWndProc(System.Windows.Forms.Message ByRef)", "   at System.Windows.Forms.TreeView.WndProc(System.Windows.Forms.Message ByRef)",
                    "   at System.Windows.Forms.Control+ControlNativeWindow.OnMessage(System.Windows.Forms.Message ByRef)", Dashes, "   at Shop.MainForm.InitializeComponent()"]),
            ("Stack overflow. at Shop.MainForm..ctor",
                ["Stack overflow.", "Repeated 9 times:", Dashes, "   at System.Text.Json.JsonSerializer.Write(System.Object)", Dashes, "   at Shop.MainForm..ctor()"]),
            ("Stack overflow.", ["Stack overflow."]),
            ("Stack overflow.", ["Stack overflow.", "Repeated 9 times:", Dashes, "   at System.Text.Json.JsonSerializer.Write(System.Object)", Dashes, "   at Program.<Main>$(System.String[])"]),
        ])
        {
            LastLines lines = new(3);
            lines.Heard("drawn");
            foreach (string line in report)
            {
                lines.Heard(line);
            }
            Assert.Equal((expected, expected), (lines.Last, lines.Crash));
            Assert.Equal(expected, lines.Kept.Contains(report[0]) ? expected : lines.Kept[0]);

            lines.Heard("said after it");
            Assert.Equal(("said after it", null), (lines.Last, lines.Crash));
        }
    }
}
