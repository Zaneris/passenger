using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.WinForms;
using Passenger.Core;
using Passenger.Languages.WinForms;
using Passenger.TestTables;

namespace Passenger.Tests;

/// <summary>Forms whose project references a library built for .NET Framework that reaches for what only that has, or for another library that isn't there, asked of the designer as Passenger
/// asks it, on a build of each of its bitnesses: what can't be read is named, the rest is drawn and listed, and the designer goes on (#4361).</summary>
public sealed partial class WinFormsUnloadableTests
{
    /// <summary>The controls that can't be drawn: a box says why in the place of each.</summary>
    private static readonly string[] Boxed =
    [
        "InConstructor", "InInitializer", "OfProperty", "OfList", "InPaint", "InWindow", "InProcedure", "InSite", "ByDesigner", "ByFilter", "ByAdornments",
        "ByWebDesigner", "ByAttribute", "ByTouchingAttribute", "ByPicture", "DirectPaint", "DirectProcedure", "DirectProperties", "ChildPaint", "ChildProcedure",
        "ChildDirect", "ChildWindow", "OfExtensions", "OfAbsent", "OnAbsent", "ByAbsent", "AbsentProperty", "OfInterface", "OnOfInterface",
    ];

    /// <summary>Those drawn for all that fails in them, no line of the form's being at fault.</summary>
    private static readonly string[] Drawn =
    [
        "OfField", "OfGetter", "OfMethod", "OfEvent", "InDispose", "InTimer", "InPosted", "InIdle", "InThread", "ChildThread", "ByNewDesigner", "ByConverter", "ByMadeConverter",
        "ByWebConverter", "ByEditor", "BySerialize", "BySerializer", "ByPropertyAttribute", "ByEventAttribute", "ByToolboxItem",
    ];

    /// <summary>Those of which a line of the form's fails, which a note says: components, forms built on, and controls that are drawn all the same.</summary>
    private static readonly string[] Noted =
    [
        "InLayout", "InResize", "InInit", "DirectLayout", "TrayOfAbsent", "DirectProvides", "Provides", "InTray", "TrayOfInterface", "BaseForm", "BaseOfInterface",
        "LoadingForm",
    ];

    /// <summary>A control that fails at each tick of its timer, which may come before the form is drawn or after: answered either way.</summary>
    private const string Ticking = "DirectTick";

    [Fact]
    public async Task A_library_whose_types_cannot_all_be_read_ends_no_designer()
    {
        using IDisposable hang = Limits.BeginHang();
        string folder = await BuiltAsync();
        await Cases.EachAsync(Bitnesses(), async bitness =>
        {
            string root = OperatingSystem.IsWindows() && bitness == X86 ? X86Programs.Root(new Dictionary<string, string>()) : string.Empty;
            Assert.SkipWhen(bitness == X86 && !File.Exists(Path.Combine(root, Dotnet.HostName)), "No x86 .NET is here, which the designer of a project built for x86 runs on: install it, or name one with DOTNET_ROOT_X86");
            await using WinFormsAnswersTests.Designer designer = new(assembly: Path.Combine(folder, bitness, "App48.dll"), x86: bitness == X86 ? root : null);
            FormDesignReply listed = await designer.AskAsync(Form("Plain") with { Toolbox = true });
            Assert.Equal(PreviewKinds.Frame, listed.Kind);
            string[] theirs = [.. listed.Toolbox!.Where(e => e.Group.English == DesignerSays.AssemblyComponents("Web48").English).Select(e => e.Name)];
            Assert.Contains("Plain", theirs);
            Assert.DoesNotContain("WebBased", theirs);
            Assert.DoesNotContain("OnAbsent", theirs);
            Assert.Contains(listed.Toolbox!, e => e.Name == "Button");
            ToolboxLack lacks = Assert.Single(listed.ToolboxLacks!);
            Assert.Equal(DesignerSays.AssemblyComponents("Web48").English, lacks.Group.English);
            Assert.Contains(lacks.Why.Key, Lacking);
            await Cases.EachAsync((IEnumerable<string>)[.. Boxed, .. Drawn, .. Noted, Ticking], each => DrawsAsync(designer, each), each => $"{each} ({bitness})");
        }, bitness => bitness);
    }

    /// <summary>A control whose own code waits for something, as one that asks for its licence may, holds its designer: the design says so after a while and waits on, as a large form on a slow machine is
    /// drawn at last; a press starts another.</summary>
    [AvaloniaFact]
    public void A_designer_that_answers_nothing_is_said_to_waited_for_and_started_again_by_a_press()
    {
        string folder = PathNames.Canonical(TestFolders.Create("silent-")), held = TestFolders.Write(folder, "held.txt", string.Empty);
        TestFolders.Write(folder, "Waits/Waits.csproj", Project(string.Empty));
        TestFolders.Write(folder, "Waits/Gauge.cs", "namespace Waits\n{\n    public class Gauge : System.Windows.Forms.Control\n    {\n        public Gauge()\n        {\n"
            + $"            while (System.IO.File.Exists(@\"{held}\"))\n            {{\n                System.Threading.Thread.Sleep(50);\n            }}\n        }}\n    }}\n}}\n");
        string form = TestFolders.Write(folder, "Waits/Form1.cs", "namespace Waits\n{\n    public partial class Form1 : System.Windows.Forms.Form\n    {\n        public Form1()\n        {\n            InitializeComponent();\n        }\n    }\n}\n");
        TestFolders.Write(folder, "Waits/Form1.Designer.cs", "namespace Waits\n{\n    partial class Form1\n    {\n        private void InitializeComponent()\n        {\n            this.gauge1 = new Waits.Gauge();\n"
            + "            this.gauge1.Name = \"gauge1\";\n            this.Controls.Add(this.gauge1);\n            this.Name = \"Form1\";\n        }\n\n        private Waits.Gauge gauge1;\n    }\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            BuildOutcome built = Ui.Await(window.BuildAsync(), "the form's build", TimeSpan.FromMinutes(4));
            Assert.True(built.Succeeded, string.Join("\n", built.Output));
            window.OpenFile(form);
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is FormDesignPane, "the form's design");
            FormDesignPane pane = (FormDesignPane)window.EditorArea.ActiveGroup.Side!;
            pane.Design.AnswerLimit = TimeSpan.FromSeconds(3);
            Silent();
            File.Delete(held);
            Drawn("by the designer that was waited for");

            File.WriteAllText(held, string.Empty);
            IdeErrors.Observe(pane.Design.RestartAsync());
            Silent();
            File.Delete(held);
            Ui.ClickButton(pane, FormWords.StartItAgain.English);
            Drawn("by another designer");

            void Silent() => Ui.WaitFor(() => pane.Design.IsSilent, () => $"the design to say that its designer is silent, not \"{pane.Design.Status}\"", TimeSpan.FromMinutes(3));

            void Drawn(string how) => Ui.WaitFor(() => pane.Design is { IsSilent: false, Frame: not null } && pane.Design.Status.English != FormWords.DesignerSilent.English && pane.Design.Answers,
                () => $"the form drawn {how}, not \"{pane.Design.Status}\"", TimeSpan.FromMinutes(2));
            Assert.Contains(pane.Design.Components, c => c is { Field: "gauge1", Stopped: null });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What the designer says of what can't be loaded.</summary>
    private static readonly string[] Lacking = [nameof(DesignerSays.FrameworkOnly), nameof(DesignerSays.NeedsLibrary)];

    /// <summary>A form with one of them is drawn, with what it says of itself listed, one more made as the Toolbox makes it, its .resx's values asked, and laid out as it runs; and a form without it after that.</summary>
    private static async Task DrawsAsync(WinFormsAnswersTests.Designer designer, string name)
    {
        bool isForm = name is "BaseForm" or "BaseOfInterface" or "LoadingForm";
        FormDesignRequest form = isForm ? Form(null) with { Base = $"Web48.{name}" } : Form(name), inspected = form with { Inspect = isForm ? string.Empty : "x1" };
        FormDesignReply drawn = await designer.AskAsync(form);
        Assert.True(drawn is { Kind: PreviewKinds.Frame, Png.Length: > 0 } && drawn.Components!.Any(c => c is { Field: "button1", Stopped: null }), $"The form with {name} is not drawn: {drawn.Message?.English}");
        DesignedBox? box = drawn.Components!.FirstOrDefault(c => c.Field == "x1");
        string[] notes = [.. drawn.Notes!.Select(n => n.Message.Key ?? n.Message.English)];
        if (Boxed.Contains(name))
        {
            Assert.True(box is { Stopped.Key: { } why } && Lacking.Contains(why) && box.Type == name, $"{name} is not said to be stopped by what it lacks: {box?.Stopped?.English}");
        }
        else if (name != Ticking)
        {
            Assert.Null(box?.Stopped);
            Assert.Equal(Noted.Contains(name), notes.Any(Lacking.Contains));
        }
        foreach (FormDesignRequest more in new[]
                 {
                     inspected, inspected with { Trial = true, Making = $"Web48.{name}, Web48", ReadingResources = true }, form with { Trial = true, Localizing = [string.Empty, $"Web48.{name}"] },
                 })
        {
            FormDesignReply answered = await designer.AskAsync(more);
            Assert.Equal(PreviewKinds.Frame, answered.Kind);
            Assert.DoesNotContain(answered.Properties ?? [], p => p.Name == "Stands");
        }
        // What only a judge of the design asks may be refused, and is answered.
        await designer.AskAsync(inspected with { Written = true, Looks = true });
        await designer.AskAsync(form with { Running = true });
        Assert.Contains((await designer.AskAsync(Form("Plain"))).Components!, c => c is { Field: "x1", Stopped: null });
    }

    private const string X86 = "x86";

    /// <summary>The builds asked of: any processor's, and on Windows 32-bit x86's too, which a 32-bit designer draws.</summary>
    private static string[] Bitnesses() => OperatingSystem.IsWindows() ? ["any", X86] : ["any"];

    /// <summary>A form holding a button, and one of the library's controls or components where one is given.</summary>
    private static FormDesignRequest Form(string? held)
    {
        bool isControl = held is not (null or "InTray" or "TrayOfInterface" or "TrayOfAbsent" or "Provides" or "DirectProvides");
        string placed = !isControl ? string.Empty : "            this.x1.Name = \"x1\";\n            this.x1.Size = new System.Drawing.Size(100, 30);\n            this.Controls.Add(this.x1);\n";
        string code = "namespace App48\n{\n    partial class Form1\n    {\n        private void InitializeComponent()\n        {\n"
            + (held is null ? string.Empty : $"            this.x1 = new Web48.{held}();\n") + "            this.button1 = new System.Windows.Forms.Button();\n"
            + (held == "InInit" ? "            ((System.ComponentModel.ISupportInitialize)(this.x1)).BeginInit();\n" : string.Empty) + placed
            + "            this.button1.Name = \"button1\";\n            this.Controls.Add(this.button1);\n        }\n\n"
            + (held is null ? string.Empty : $"        private Web48.{held} x1;\n") + "        private System.Windows.Forms.Button button1;\n    }\n}\n";
        DesignerSource source = DesignerCode.Read(code, "App48.Form1") ?? throw new InvalidOperationException($"The form's code was not read:\n{code}");
        return new FormDesignRequest
        {
            Sequence = 0, Class = "App48.Form1", Base = "System.Windows.Forms.Form", Usings = source.Usings, Fields = source.Fields, Statements = source.Statements, Qualified = source.Layout.Qualified,
        };
    }

    /// <summary>A program that references the library, built for each bitness, the library's own reference missing beside it.</summary>
    private static async Task<string> BuiltAsync()
    {
        string folder = PathNames.Canonical(TestFolders.Create("unloadable-"));
        TestFolders.Write(folder, "Absent48/Absent48.csproj", Project(string.Empty));
        TestFolders.Write(folder, "Absent48/Gone.cs", "namespace Absent48\n{\n    public class Gone : System.Windows.Forms.Control\n    {\n    }\n\n    public interface IGone\n    {\n    }\n}\n");
        TestFolders.Write(folder, "Web48/Web48.csproj", Project("<Reference Include=\"System.Web\" /><Reference Include=\"System.Design\" /><Reference Include=\"System.Web.Extensions\" /><ProjectReference Include=\"../Absent48/Absent48.csproj\" />"));
        TestFolders.Write(folder, "Web48/Controls.cs", Library);
        TestFolders.Write(folder, "App48/Form1.cs", "namespace App48\n{\n    public class Form1 : System.Windows.Forms.Form\n    {\n        public readonly object Plain = new Web48.Plain();\n    }\n}\n");
        string app = TestFolders.Write(folder, "App48/App48.csproj", Project("<ProjectReference Include=\"../Web48/Web48.csproj\" />"));
        foreach (string bitness in Bitnesses())
        {
            string output = Path.Combine(folder, bitness);
            ChildResult built = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", app, "-nologo", "-o", output, .. bitness == X86 ? new[] { "-p:AppPlatform=x86" } : []], folder), limit: Restore.Limit, cancel: TestContext.Current.CancellationToken);
            Assert.True(built.Succeeded, built.Output);
            File.Delete(Path.Combine(output, "Absent48.dll"));
        }
        return folder;
    }

    private static string Project(string items) => "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n    <OutputType>Library</OutputType>\n"
        + "    <UseWindowsForms>true</UseWindowsForms>\n    <PlatformTarget Condition=\"'$(AppPlatform)' != '' And '$(MSBuildProjectName)' == 'App48'\">$(AppPlatform)</PlatformTarget>\n"
        + $"  </PropertyGroup>\n  <ItemGroup>{items}</ItemGroup>\n</Project>\n";
}
