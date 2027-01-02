using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.App.Testing;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Workspace;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>.NET Framework projects in the format from before the SDK, opened, built and on Windows run as they are, with no
/// Visual Studio: their files unchanged, the reference assemblies and packages.config's packages restored, what can't be
/// built said, and a project of the SDK none the wiser.</summary>
[AboutMacOS("builds .NET Framework's older projects off Windows, as on macOS")]
public sealed class OldFrameworkProjectsTests
{
    /// <summary>A wait's limit in minutes, or what is left of the running test's time within the run's limit on one.</summary>
    private static TimeSpan Within(int minutes) => Limits.WithinHang(TimeSpan.FromMinutes(minutes));

    private const string Legacy = "xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\"";

    /// <summary>A console program with a library of 4.7.2, a Visual Basic program, a WPF app, a web project and NUnit's tests by
    /// packages.config build as one solution on every system, the editor reading them with no error once restored.</summary>
    [AvaloniaFact]
    public void An_older_solution_is_read_and_built_as_it_is_and_on_windows_its_program_is_debugged()
    {
        using IDisposable hang = Limits.BeginHang();
        string folder = Solution();
        Dictionary<string, string> before = Projects(folder);
        // The packages come once the projects have loaded without them, as they do on a machine that loads fast.
        TaskCompletionSource loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using IDisposable late = PackagesFolderRestores.PutOff(loaded.Task);
        MainWindow window = Ui.OpenFolder(Path.Combine(folder, "Old.sln"), languageServer: true);
        try
        {
            Flow.Step("a project whose package is still to come is read without it", () =>
            {
                window.OpenFile(Path.Combine(folder, "Checks/Tests.cs"));
                OpenDocument document = window.EditorArea.Active!;
                Ui.WaitFor(() => window.CSharpService is { IsReady: true } service && service.For(document)?.Diagnostics.Any(d => d.Code?.ToString() == "CS0246") == true,
                    "the package's types missing in the code that uses them", Within(3));
                loaded.SetResult();
            });
            Flow.Step("packages.config's package is laid in the solution's packages folder as NuGet lays it, without what the cache keeps beside it", () =>
            {
                string laid = Path.Combine(folder, "packages", $"NUnit.{TestPackages.NUnit}");
                Ui.WaitFor(() => Directory.Exists(laid), () => $"the package in {laid}: {string.Join(" | ", window.BottomPanel.Problems.ToolsetProblems.Select(p => p.Message))}", Within(2));
                Assert.True(File.Exists(Path.Combine(laid, "lib", "net462", "nunit.framework.dll")), "The package's library isn't where the project's hint path leads");
                Assert.Equal([$"NUnit.{TestPackages.NUnit}.nupkg"], Directory.EnumerateFiles(laid, "*.nupkg*").Select(f => Path.GetFileName(f)!));
            });
            Flow.Step("the editor finds .NET Framework's types and the package's, and no error", () =>
            {
                foreach (string file in (string[])["App/Program.cs", "Checks/Tests.cs"])
                {
                    window.OpenFile(Path.Combine(folder, file));
                    OpenDocument document = window.EditorArea.Active!;
                    // The unused local's warning comes only of code checked with its types.
                    Ui.WaitFor(() => window.CSharpService is { IsReady: true } service && service.For(document)?.Diagnostics is { } said
                        && said.Any(d => d.Code?.ToString() == "CS0219") && said.All(d => d.Severity != Passenger.Lsp.DiagnosticSeverity.Error),
                        () => $"{file} checked with no error: {string.Join(" | ", window.CSharpService?.For(document)?.Diagnostics.Select(d => d.Message) ?? [])}", Within(2));
                }
            });
            Flow.Step("the solution builds, each project where it always did, and no file of a restore's where Visual Studio looks", () =>
            {
                BuildOutcome built = Ui.Await(window.BuildAsync(), "the older solution's build", Within(5));
                Assert.True(built.Succeeded, $"The older solution did not build: {built.Message.English}\n{string.Join("\n", built.Output)}");
                foreach (string made in (string[])["App/bin/Debug/App.exe", "App/bin/Debug/Lib.dll", "Basic/bin/Debug/Basic.exe", "Desk/bin/Debug/Desk.exe", "Web/bin/Web.dll", "Checks/bin/Debug/nunit.framework.dll"])
                {
                    Assert.True(File.Exists(Path.Combine(folder, made)), $"The build made no {made}");
                }
                Assert.DoesNotContain(Directory.EnumerateFiles(folder, "project.assets.json", SearchOption.AllDirectories), f => Path.GetFileName(Path.GetDirectoryName(f)) != "passenger");
                Assert.Equal(before, Projects(folder));
            });
            if (OperatingSystem.IsWindows())
            {
                Flow.Step("its program runs, and stops in the library at a breakpoint", () =>
                {
                    Assert.True(window.SelectConfiguration("App"));
                    Ui.Launched(window, window.RunAsync(), "Run of the older program", Within(2));
                    Ui.WaitFor(() => !window.Runner.IsRunning, "the older program to end");
                    Assert.Contains("old words", window.BottomPanel.Run.Document.Snapshot.ToString(), StringComparison.Ordinal);
                    string path = Path.Combine(folder, "Lib", "Said.cs");
                    window.Debugger.Breakpoints.Toggle(path, Array.FindIndex(File.ReadAllLines(path), l => l.Contains("return said", StringComparison.Ordinal)));
                    Ui.Launched(window, window.DebugAsync(), "Debug of the older program", Within(3));
                    Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, () => $"the older program to stop: {window.Debugger.Output()}", Within(2));
                    Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Name == "said" && r.Value == "\"old words\""), "the local the library's method made");
                    Ui.Run(window, AppActions.Stop);
                    Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program to end at Stop");
                });
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>On Windows an older WPF app's windows are looked into as it is debugged, an element leading to its XAML, and the time
    /// its own method takes is told as it is profiled: both read its symbols, which its project asks for as Visual Studio wrote it.</summary>
    [AvaloniaFact]
    public void On_windows_an_older_wpf_app_is_looked_into_as_it_is_debugged_and_profiled()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        using IDisposable hang = Limits.BeginHang();
        string folder = PathNames.Canonical(TestFolders.Create("old-wpf-"));
        const string names = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
        TestFolders.Write(folder, "Desk/Desk.csproj", Project("Desk", "WinExe", ["System", "System.Core", "System.Xaml", "WindowsBase", "PresentationCore", "PresentationFramework"],
            "<ApplicationDefinition Include=\"App.xaml\" />", "<Page Include=\"Main.xaml\" />", "<Compile Include=\"Main.xaml.cs\" />"));
        TestFolders.Write(folder, "Desk/App.xaml", $"<Application x:Class=\"Desk.App\" {names} StartupUri=\"Main.xaml\" />\n");
        string page = TestFolders.Write(folder, "Desk/Main.xaml", $"<Window x:Class=\"Desk.Main\" {names} Width=\"300\" Height=\"200\">\n    <StackPanel>\n        <Button x:Name=\"Go\" Content=\"Go\" />\n    </StackPanel>\n</Window>\n");
        TestFolders.Write(folder, "Desk/Main.xaml.cs", """
            using System;
            using System.Windows;
            using System.Windows.Threading;

            namespace Desk
            {
                public partial class Main : Window
                {
                    private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };

                    public Main()
                    {
                        InitializeComponent();
                        timer.Tick += (sender, e) => Work();
                        timer.Start();
                    }

                    private static void Work()
                    {
                        for (DateTime ends = DateTime.UtcNow.AddMilliseconds(30); DateTime.UtcNow < ends;)
                        {
                        }
                    }
                }
            }

            """);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Flow.Step("its window's elements are in the Live Visual Tree, and one goes to its line of the page", () =>
            {
                Ui.Launched(window, window.DebugAsync(), "Debug of the app", Within(4));
                Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Go"), () => $"the button in the tree: {window.LiveApp?.State} {window.LiveApp?.Problem}; {window.Status}", Within(2));
                window.LiveTree.Tree.SelectedItem = window.LiveTree.Rows.First(r => r.Element.Name == "Go");
                Ui.WaitFor(() => window.LiveDetails.Details?.Name == "Go" && window.LiveDetails.GoToSource is not null, "the button's details, with its place");
                Ui.Click(window.LiveDetails.GoToSource!);
                Assert.Equal((page, 2), (window.EditorArea.Active?.Path, window.EditorArea.CodeEditor.CaretPosition.Line));
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugging to end at Stop");
            });
            Flow.Step("its own method's time is told", () =>
            {
                Ui.Launched(window, window.ProfileAsync(), "Profile of the app", Within(4));
                Ui.Hold(TimeSpan.FromSeconds(10), "the app being sampled");
                Passenger.Profiler.Snapshot snapshot = Ui.Await(window.SnapshotAsync(), "the snapshot", Within(1)).Snapshot!;
                Assert.True(snapshot.CutShort is null && snapshot.Methods.Any(m => m.Name.Contains("Main.Work(", StringComparison.Ordinal) && m.Total > 0),
                    $"{snapshot.Samples} samples, held {snapshot.HeldShare:P1}, unwalked {snapshot.Unwalked}, {snapshot.CutShort}: {string.Join(", ", snapshot.Methods.Take(20).Select(m => $"{m.Name} {m.Total}"))}\n"
                    + string.Join('\n', File.ReadLines(snapshot.TracePath).Where(l => l.StartsWith("pass", StringComparison.Ordinal)).Take(40).Select(l => string.Join(' ', l.Split('\t').Take(4)))));
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => window.Session.Profiled is null, "the app to end at Stop");
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>On Windows an older program takes edits as it is debugged (a method's body, then a class of its own), its project
    /// saying full for its symbols as Visual Studio writes it. A newer project that says it, whose PDB is then in Windows' own
    /// format, is told why it takes none, the language server living on (Roslyn's native reader ended it).</summary>
    [AvaloniaFact]
    public void On_windows_an_older_program_takes_edits_as_it_is_debugged()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs only on Windows");
        using IDisposable hang = Limits.BeginHang();
        const string greeter = "public class Greeter\n{\n    public string Say()\n    {\n        return \"one\";\n    }\n}\n";
        const string program = "internal static class Program\n{\n    private static void Main()\n    {\n        Greeter greeter = new Greeter();\n        while (true)\n        {\n            System.Console.WriteLine(greeter.Say());\n            System.Threading.Thread.Sleep(200);\n        }\n    }\n}\n";
        foreach ((string name, string project, bool takes) in ((string, string, bool)[])[("Older", Project("Older", "Exe", ["System"], "<Compile Include=\"Program.cs\" />", "<Compile Include=\"Greeter.cs\" />"), true),
            ("Newer", TestProjects.Console("<DebugType>full</DebugType>"), false)])
        {
            string folder = PathNames.Canonical(TestFolders.Create("old-edits-"));
            TestFolders.Write(folder, $"{name}/{name}.csproj", project);
            TestFolders.Write(folder, $"{name}/Program.cs", program);
            string code = TestFolders.Write(folder, $"{name}/Greeter.cs", greeter);
            MainWindow window = Ui.OpenFolder(folder, languageServer: true);
            window.OpenFile(code);
            Assert.True(window.SelectConfiguration(name));
            Ui.Launched(window, window.DebugAsync(), $"Debug of {name}", Within(3));
            Says("one");
            HotReloadOutcome first = Applied("\"one\"", "\"two\"");
            if (takes)
            {
                Assert.True(first.Result == HotReloadResult.Applied, $"The older program took no edit: {first.Said.English}");
                Says("two");
                Assert.Equal(HotReloadResult.Applied, Applied("return \"two\";\n    }\n}\n", "return new Third().Say();\n    }\n}\n\npublic class Third\n{\n    public string Say()\n    {\n        return \"three\";\n    }\n}\n").Result);
                Says("three");
            }
            else
            {
                Assert.Equal((HotReloadResult.Failed, DebuggingWords.HotReloadWindowsPdb(name).English), (first.Result, first.Said.English));
                Assert.True(window.CSharpService is { IsReady: true }, "The language server ended over the program's symbols");
            }
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program to end at Stop");
            window.Close();

            void Says(string line) => Ui.WaitFor(() => window.Debugger.Output().ToString().Contains(line, StringComparison.Ordinal), () => $"{name} to say {line}: {window.Debugger.Output()}", Within(2));

            HotReloadOutcome Applied(string old, string typed)
            {
                HotReloadOutcome? before = window.Debugger.LastApplied;
                Typing.Replace(window, old, typed);
                Ui.Run(window, AppActions.ApplyHotReloadChanges, settle: false);
                Ui.WaitFor(() => window.Debugger.LastApplied is { } now && now != before, "Hot Reload to say what it applied", Within(2));
                return window.Debugger.LastApplied!;
            }
        }
    }

    /// <summary>A form's picture is there as the app runs on Windows, written as .NET Framework itself writes it: no library
    /// comes beside the app. It is compiled again only once a picture or its file of resources changed. Elsewhere the build
    /// says why it can't, in place of an app that ends as it starts.</summary>
    [AvaloniaFact]
    public void A_picture_in_a_resource_file_is_in_the_app_on_windows_and_refused_elsewhere()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-forms-"));
        TestFolders.Write(folder, "Form/Form.csproj", Project("Form", "WinExe", ["System", "System.Drawing", "System.Windows.Forms"],
            "<Compile Include=\"Program.cs\" />", "<EmbeddedResource Include=\"Pictures.resx\" />", "<EmbeddedResource Include=\"Pictures.fr.resx\" />", "<EmbeddedResource Include=\"Properties\\licenses.licx\" />"));
        TestFolders.Write(folder, "Form/Properties/licenses.licx", "");
        string pictures = TestFolders.Write(folder, "Form/Pictures.resx", $"""
            <?xml version="1.0" encoding="utf-8"?>
            <root>
              <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
              <resheader name="version"><value>2.0</value></resheader>
              <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
              <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
              <assembly alias="System.Drawing" name="System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a" />
              <data name="Dot" type="System.Drawing.Bitmap, System.Drawing" mimetype="application/x-microsoft.net.object.bytearray.base64"><value>{Dot}</value></data>
              <data name="Place" type="System.Drawing.Point, System.Drawing"><value>3, 4</value></data>
              <data name="Beside" type="System.Resources.ResXFileRef, System.Windows.Forms"><value>Beside.png;System.Drawing.Bitmap, System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a</value></data>
            </root>

            """);
        string beside = Path.Combine(folder, "Form", "Beside.png");
        Picture(beside, 2);
        // Another language's, as a form laid out for each has it.
        TestFolders.Write(folder, "Form/Pictures.fr.resx", File.ReadAllText(pictures).Replace("3, 4", "5, 6", StringComparison.Ordinal));
        TestFolders.Write(folder, "Form/Program.cs", """
            using System;
            using System.Drawing;
            using System.Globalization;
            using System.Resources;

            internal static class Program
            {
                private static void Main()
                {
                    ResourceManager pictures = new ResourceManager("Form.Pictures", typeof(Program).Assembly);
                    Console.WriteLine("a dot of " + ((Bitmap)pictures.GetObject("Dot")).Width + " at " + ((Point)pictures.GetObject("Place", CultureInfo.InvariantCulture)).Y
                        + ", " + ((Point)pictures.GetObject("Place", new CultureInfo("fr"))).Y
                        + ", beside " + ((Bitmap)pictures.GetObject("Beside")).Width);
                }
            }

            """);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            BuildOutcome built = Ui.Await(window.BuildAsync(), "the build of an app with a picture", TimeSpan.FromMinutes(4));
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(["PNF0002"], built.Problems.Where(p => p.Severity == ProblemSeverity.Error).Select(p => p.Code));
                // Words alone are written here, though the comment Visual Studio begins every such file with shows pictures as its examples.
                string said = TestFolders.Write(folder, "Form/Pictures.resx", """
                    <?xml version="1.0" encoding="utf-8"?>
                    <root>
                      <!--
                        Example:

                        ... ado.net/XML headers & schema ...
                        <data name="Name1"><value>this is my long string</value><comment>this is a comment</comment></data>
                        <data name="Color1" type="System.Drawing.Color, System.Drawing">Blue</data>
                        <data name="Bitmap1" mimetype="application/x-microsoft.net.object.binary.base64">
                            <value>[base64 mime encoded serialized .NET Framework object]</value>
                        </data>
                        -->
                      <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
                      <resheader name="version"><value>2.0</value></resheader>
                      <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
                      <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
                      <data name="Said" xml:space="preserve"><value>it's said; (once)</value></data>
                      <data name="Save" xml:space="preserve"><value>Save &amp; close, then exit</value></data>
                      <data name="Lost" xml:space="preserve"><value>File not found; however, you can retry.</value></data>
                    </root>

                    """);
                TestFolders.Write(folder, "Form/Pictures.fr.resx", File.ReadAllText(said).Replace("it's said", "c'est dit", StringComparison.Ordinal));
                BuildOutcome words = Ui.Await(window.BuildAsync(), "the build of an app whose resources are words", TimeSpan.FromMinutes(4));
                Assert.True(words.Succeeded, $"Resources of words alone weren't built here: {string.Join("; ", words.Problems.Select(p => p.Message))}");
                return;
            }
            Assert.True(built.Succeeded, $"The app with a picture did not build: {built.Message.English}\n{string.Join("\n", built.Output)}");
            Assert.Equal(["Form.exe"], Directory.EnumerateFiles(Path.Combine(folder, "Form", "bin", "Debug"), "*.*").Select(f => Path.GetFileName(f)!).Where(f => f.EndsWith(".exe", StringComparison.Ordinal) || f.EndsWith(".dll", StringComparison.Ordinal)));
            Assert.True(window.SelectConfiguration("Form"));
            Runs("a dot of 1 at 4, 6, beside 2");

            string compiled = Path.Combine(folder, "Form", "obj", "Debug", "Form.exe");
            DateTime first = File.GetLastWriteTimeUtc(compiled);
            Assert.True(Ui.Await(window.BuildAsync(), "a second build", TimeSpan.FromMinutes(4)).Succeeded);
            Assert.True(first == File.GetLastWriteTimeUtc(compiled), "An app with a picture is compiled again at every build, though nothing of it changed");
            Picture(beside, 3);
            Runs("a dot of 1 at 4, 6, beside 3");
            File.WriteAllText(pictures, File.ReadAllText(pictures).Replace("3, 4", "3, 9", StringComparison.Ordinal));
            Runs("a dot of 1 at 9, 6, beside 3");
            window.Perform(AppActions.CleanSolution);
            Ui.WaitFor(() => !window.IsBuilding, "the clean", TimeSpan.FromMinutes(2));
            Assert.False(File.Exists(compiled), "The app wasn't cleaned, so nothing says that a build after a clean is whole");
            Runs("a dot of 1 at 9, 6, beside 3");
        }
        finally
        {
            window.Close();
        }

        static void Picture(string path, int width)
        {
            using SKBitmap picture = new(width, 1);
            using SKData png = picture.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(path, png.ToArray());
        }

        void Runs(string said)
        {
            Ui.Launched(window, window.RunAsync(), "Run of the app with a picture", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => !window.Runner.IsRunning, "the app with a picture to end");
            Assert.Contains(said, window.BottomPanel.Run.Document.Snapshot.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>Older projects' tests are known by what their packages.config lists and run on Windows by the adapter it brings,
    /// whether the build puts it beside the tests, as the props Visual Studio imported do (xUnit's here), or leaves it in the
    /// packages folder, where Visual Studio found it. A list with a framework and nothing that runs it is said.</summary>
    [AvaloniaFact]
    public void Older_test_projects_are_known_by_their_packages_and_run_by_the_adapter_those_bring()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-tests-"));
        void Tests(string name, string source, (string Id, string Version)[] packages, params string[] items)
        {
            TestFolders.Write(folder, $"{name}/{name}.csproj", Project(name, "Library", ["System"], [.. items, "<Compile Include=\"Tests.cs\" />", "<None Include=\"packages.config\" />"]));
            TestFolders.Write(folder, $"{name}/packages.config", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<packages>\n"
                + string.Concat(packages.Select(p => $"  <package id=\"{p.Id}\" version=\"{p.Version}\" targetFramework=\"net48\" />\n")) + "</packages>\n");
            TestFolders.Write(folder, $"{name}/Tests.cs", source);
        }
        string Library(string package, string version, string at, string library) => $"<Reference Include=\"{library}\"><HintPath>..\\packages\\{package}.{version}\\lib\\{at}{library}.dll</HintPath></Reference>";
        const string nunit = "using NUnit.Framework;\n\npublic class {0}\n{{\n    [Test]\n    public void {0}Adds()\n    {{\n        Assert.That(1 + 1, Is.EqualTo(2));\n    }}\n}}\n";
        (string four, string adapter, string two, string runner, string ms) = (TestPackages.NUnitFour, TestPackages.NUnitFourAdapter, TestPackages.XunitTwo, TestPackages.XunitTwoRunner, TestPackages.MSTestOnVSTest);
        Tests("Units", string.Format(CultureInfo.InvariantCulture, nunit, "Units"), [("NUnit", four), ("NUnit3TestAdapter", adapter)], Library("NUnit", four, "net462\\", "nunit.framework"));
        Tests("Alone", string.Format(CultureInfo.InvariantCulture, nunit, "Alone"), [("NUnit", four)], Library("NUnit", four, "net462\\", "nunit.framework"));
        Tests("Facts", "using Xunit;\n\npublic class Facts\n{\n    [Fact]\n    public void FactsAdds()\n    {\n        Assert.Equal(2, 1 + 1);\n    }\n}\n",
            [("xunit.abstractions", "2.0.3"), ("xunit.assert", two), ("xunit.extensibility.core", two), ("xunit.extensibility.execution", two), ("xunit.runner.visualstudio", runner), ("xunit", two)],
            Library("xunit.assert", two, "netstandard1.1\\", "xunit.assert"), Library("xunit.extensibility.core", two, "netstandard1.1\\", "xunit.core"),
            Library("xunit.extensibility.execution", two, "net452\\", "xunit.execution.desktop"), Library("xunit.abstractions", "2.0.3", "net35\\", "xunit.abstractions"));
        string facts = Path.Combine(folder, "Facts", "Facts.csproj");
        File.WriteAllText(facts, File.ReadAllText(facts).Replace("  <Import Project=\"$(MSBuildExtensionsPath)", $"  <Import Project=\"..\\packages\\xunit.runner.visualstudio.{runner}\\build\\net472\\xunit.runner.visualstudio.props\" "
            + $"Condition=\"Exists('..\\packages\\xunit.runner.visualstudio.{runner}\\build\\net472\\xunit.runner.visualstudio.props')\" />\n  <Import Project=\"$(MSBuildExtensionsPath)", StringComparison.Ordinal));
        Tests("Methods", "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\n[TestClass]\npublic class Methods\n{\n    [TestMethod]\n    public void MethodsAdds()\n    {\n        Assert.AreEqual(2, 1 + 1);\n    }\n}\n",
            [("MSTest.TestAdapter", ms), ("MSTest.TestFramework", ms)], Library("MSTest.TestFramework", ms, "net462\\", "Microsoft.VisualStudio.TestPlatform.TestFramework"));
        (string one, string oneRunner, string second, string third) = (TestPackages.XunitOne, TestPackages.XunitOneRunner, TestPackages.NUnitTwo, TestPackages.NUnitThree);
        Tests("Early", "using Xunit;\nusing Xunit.Extensions;\n\npublic class Early\n{\n    [Theory]\n    [InlineData(2)]\n    public void EarlyAdds(int sum)\n    {\n        Assert.Equal(sum, 1 + 1);\n    }\n}\n",
            [("xunit", one), ("xunit.extensions", one), ("xunit.runner.visualstudio", oneRunner)], Library("xunit", one, "net20\\", "xunit"), Library("xunit.extensions", one, "net20\\", "xunit.extensions"));
        Tests("Second", string.Format(CultureInfo.InvariantCulture, nunit, "Second"), [("NUnit", second), ("NUnitTestAdapter", TestPackages.NUnitTwoAdapter)],
            Library("NUnit", second, string.Empty, "nunit.framework"));
        Tests("Third", string.Format(CultureInfo.InvariantCulture, nunit, "Third"), [("NUnit", third), ("NUnit3TestAdapter", TestPackages.NUnitThreeAdapter)], Library("NUnit", third, "net45\\", "nunit.framework"));
        TestFolders.Write(folder, "Lib/Lib.csproj", Project("Lib", "Library", ["System"], "<Compile Include=\"Calc.cs\" />"));
        TestFolders.Write(folder, "Lib/Calc.cs", "public static class Calc\n{\n    public static int Add(int a, int b)\n    {\n        return a + b;\n    }\n\n    public static int Never()\n    {\n        return 1;\n    }\n}\n");
        Tests("Covers", string.Format(CultureInfo.InvariantCulture, nunit, "Covers").Replace("1 + 1", "Calc.Add(1, 1)", StringComparison.Ordinal), [("NUnit", four), ("NUnit3TestAdapter", adapter)],
            Library("NUnit", four, "net462\\", "nunit.framework"), "<ProjectReference Include=\"..\\Lib\\Lib.csproj\" />");
        string[] projects = ["Units", "Alone", "Facts", "Methods", "Early", "Second", "Third", "Covers"];
        TestFolders.Write(folder, "Tests.sln", "\nMicrosoft Visual Studio Solution File, Format Version 12.00\n"
            + string.Concat(projects.Select((p, i) => $"Project(\"{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}\") = \"{p}\", \"{p}\\{p}.csproj\", \"{{0E7A1D55-1111-4222-8333-44445555671{i}}}\"\nEndProject\n"))
            + "Global\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\n\t\tDebug|Any CPU = Debug|Any CPU\n\tEndGlobalSection\n\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\n"
            + string.Concat(projects.Select((_, i) => $"\t\t{{0E7A1D55-1111-4222-8333-44445555671{i}}}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\n\t\t{{0E7A1D55-1111-4222-8333-44445555671{i}}}.Debug|Any CPU.Build.0 = Debug|Any CPU\n"))
            + "\tEndGlobalSection\nEndGlobal\n");
        MainWindow window = Ui.OpenFolder(Path.Combine(folder, "Tests.sln"), languageServer: false);
        try
        {
            Ui.WaitFor(() => projects.All(p => window.Tests.Tree.Methods.Any(m => m.Name == p + "Adds")),
                () => $"each project's test read from its code: {string.Join(", ", window.Tests.Tree.Methods.Select(m => m.Name))}", TimeSpan.FromMinutes(2));
            if (!OperatingSystem.IsWindows())
            {
                return;
            }
            Words? said = Ui.Await(window.Tests.RunAsync(window.Folder!), "the older projects' tests", TimeSpan.FromMinutes(6));
            Assert.All(window.Tests.Tree.Methods.Where(m => m.Name != "AloneAdds"), m => Assert.True(m.State == TestState.Passed, $"{m.Name} is {m.State}: {m.Details}\n{said?.English}\n{Ui.Said(window)}"));
            Words lacking = TestingWords.NoRunnerListed(project: "Alone", framework: $"NUnit {four}", list: "packages.config", adapter: "NUnit3TestAdapter");
            Assert.Contains(lacking.English, window.Tests.Summary?.English ?? said?.English ?? string.Empty, StringComparison.Ordinal);

            // Coverage is measured in .NET Framework's test host as in .NET's, line by line.
            Assert.Null(Ui.Await(window.Tests.RunMatchingAsync(window.Folder!, n => n.Name == "CoversAdds", _ => lacking, cover: true), "the covered run", TimeSpan.FromMinutes(6)));
            KeyValuePair<string, IReadOnlyList<CoveredLine>> measured = Assert.Single(window.Tests.Coverage!.Files);
            Assert.Equal("Calc.cs", Path.GetFileName(measured.Key));
            Assert.Equal([(5, 1), (10, 0)], measured.Value.Where(l => l.Line is 5 or 10).Select(l => (l.Line, l.Hits)));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A project read before its restore landed, whose reading ends after it, is read again: taken for read after it, the project would
    /// say for good that .NET Framework's reference assemblies aren't there. It reads a pipe here as its last property, so its reading waits
    /// for the restore's files.</summary>
    [AvaloniaFact]
    public void An_older_project_whose_restore_lands_as_it_is_read_is_read_again()
    {
        // Windows has no such pipe among its files, and on macOS one of two readers may miss its writer and wait for good.
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux's pipes surely let go of every reader once written");
        string folder = PathNames.Canonical(TestFolders.Create("old-landing-")), held = Path.Combine(folder, "held"), landed = TestFolders.Create("old-landed-");
        string project = TestFolders.Write(folder, "App/App.csproj", Project("App", "Exe", ["System"], "<Compile Include=\"Program.cs\" />")
            .Replace("</Project>", "<PropertyGroup Condition=\"Exists('..\\held')\"><Held>$([System.IO.File]::ReadAllText('$(MSBuildProjectDirectory)/../held'))</Held></PropertyGroup></Project>", StringComparison.Ordinal));
        TestFolders.Write(folder, "App/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n    }\n}\n");
        ChildResult restore = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["restore", project], folder), limit: Restore.Limit), "the project's restore");
        Assert.True(restore.Succeeded, restore.Output + restore.Error);
        string apart = Path.Combine(folder, "App", "obj", MSBuildNames.RestoredApart);
        string[] files = [.. Directory.GetFiles(apart).OrderBy(f => Path.GetFileName(f) == "project.assets.json")];
        Array.ForEach(files, f => File.Move(f, Path.Combine(landed, Path.GetFileName(f))));
        Assert.Equal(0, Libc.MakePipe(held, 0b110_000_000));
        // Opened once the project's reading has come to it, past where the restore's files would have been imported.
        Task<FileStream> read = Waiting.Apart(() => Task.FromResult(new FileStream(held, FileMode.Open, FileAccess.Write)));
        MainWindow window = new() { Width = 1200, Height = 800 };
        try
        {
            window.Show();
            window.OpenFolder(folder);
            Ui.PumpUntil(() => read.IsCompleted, "the project's reading to come to the pipe", Within(2));
            Array.ForEach(files, f => File.Move(Path.Combine(landed, Path.GetFileName(f)), f));
            File.Delete(held);
            Ui.Await(read, "the pipe opened").Dispose();
            Ui.WaitFor(() => window.CSharpService?.IsReady == true && window.Projects is [{ Evaluated.IsClassic: true }], "the project read", Within(3));
            Ui.WaitFor(() => window.CSharpService!.ProjectProblems.Count == 0,
                () => $"the project to be known with its references, where it says {string.Join("; ", window.CSharpService!.ProjectProblems.Select(p => $"{p.Code} {p.Message}"))}", Within(1));
            string written = Path.Combine(apart, "App.csproj.nuget.g.props");
            Assert.Contains(window.Projects[0].Evaluated!.Inputs, i => PathNames.Same(i.Path, written) && i.Length >= 0);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A solution never restored, of an older project and one of the SDK's with a package, is restored by the C# language server twice, the second time
    /// bringing nothing: no question waits for a load after it, as every project's builds stand, and never only until the server has been quiet.
    /// What only the first restore brings is not said to be missing before it, a project that loads twice until then included.</summary>
    [AvaloniaFact]
    public void A_first_restore_is_waited_for_no_longer_than_it_brings_something_and_nothing_is_said_to_be_wrong_before_it()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-twice-"));
        TestFolders.Write(folder, "Lib/Lib.csproj", Project("Lib", "Library", ["System"], "<Compile Include=\"Said.cs\" />"));
        TestFolders.Write(folder, "Lib/Said.cs", "namespace Lib\n{\n    public static class Said\n    {\n        public const string Words = \"said\";\n    }\n}\n");
        TestFolders.Write(folder, "App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>net48</TargetFramework>\n  </PropertyGroup>\n"
            + $"  <ItemGroup>\n    <PackageReference Include=\"NUnit\" Version=\"{TestPackages.NUnit}\" />\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n</Project>\n");
        string program = TestFolders.Write(folder, "App/Program.cs", "internal static class Program\n{\n    private static void Main() => System.Console.Write(Lib.Said.Words);\n}\n");
        // Each lists its package in a packages.config, as whose packages come it is loaded again, before the server restores any.
        string[] parts = [.. Enumerable.Range(1, 6).Select(i => $"Part{i}")];
        foreach (string part in parts)
        {
            TestFolders.Write(folder, $"{part}/{part}.csproj", Project(part, "Library", ["System"], "<Compile Include=\"Part.cs\" />", "<None Include=\"packages.config\" />", "<ProjectReference Include=\"..\\Lib\\Lib.csproj\" />",
                $"<Reference Include=\"nunit.framework\"><HintPath>..\\packages\\NUnit.{TestPackages.NUnitFour}\\lib\\net462\\nunit.framework.dll</HintPath></Reference>"));
            TestFolders.Write(folder, $"{part}/packages.config", $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<packages>\n  <package id=\"NUnit\" version=\"{TestPackages.NUnitFour}\" targetFramework=\"net48\" />\n</packages>\n");
            TestFolders.Write(folder, $"{part}/Part.cs", $"namespace {part}\n{{\n    public static class Part\n    {{\n    }}\n}}\n");
        }
        TestFolders.Write(folder, "Both.slnx", "<Solution>\n" + string.Concat(((string[])["Lib", .. parts, "App"]).Select(p => $"  <Project Path=\"{p}/{p}.csproj\" />\n")) + "</Solution>\n");
        using IDisposable leftToServer = Passenger.App.Workspace.FirstRestore.LeftToServer();
        MainWindow window = new() { Width = 1200, Height = 800 };
        List<string> said = [];
        try
        {
            window.Show();
            window.OpenFolder(folder);
            Ui.PumpUntil(() => window.CSharpService is not null, "the C# language server to be asked for", Within(1));
            window.CSharpService!.Said += (_, told) => said.Add(told.Text.English);
            window.CSharpService.ProjectProblemsChanged += (_, _) => said.AddRange(window.CSharpService.ProjectProblems.Select(p => $"{p.Code} {p.Message}"));
            Ui.WaitFor(() => window.CSharpService is { IsReady: true } csharp && csharp.ReloadingWhat(null) is null && csharp.RestoreAwaited() is null && csharp.RestoresLetGo != default,
                () => $"a restore's load to be waited for no longer: {Ui.Said(window)}", Within(3));
            Assert.Equal(0, window.CSharpService!.RestoresLetGo.Quiet);
            Assert.True(said.Count == 0, $"A solution its first restore sets right was said to have problems until then: {string.Join("; ", said)}");
            string told = System.Text.Json.JsonSerializer.Serialize(Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Diagnostics(program), "what is wrong with the program", Within(1)));
            Assert.False(told.Contains("CS0", StringComparison.Ordinal), $"The program was answered for as before its restore: {told}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A WPF page that uses a control of a project not built yet is marked with nothing, as its code knows the control by
    /// its name; once a build made the control, the page's code is the markup compiler's own, with nothing asked of the person.</summary>
    [AvaloniaFact]
    public void A_wpf_page_using_a_control_of_a_project_not_built_yet_is_marked_with_nothing()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-unbuilt-"));
        const string names = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
        string[] wpf = ["System", "System.Xaml", "WindowsBase", "PresentationCore", "PresentationFramework"];
        static string Code(string type, string from, string body) => $"namespace {type.Split('.')[0]}\n{{\n    public partial class {type.Split('.')[1]} : {from}\n    {{\n        public {type.Split('.')[1]}()\n        {{\n"
            + $"            InitializeComponent();\n{body}        }}\n    }}\n}}\n";
        TestFolders.Write(folder, "Parts/Parts.csproj", Project("Parts", "Library", wpf, "<Page Include=\"Box.xaml\" />", "<Compile Include=\"Box.xaml.cs\" />"));
        TestFolders.Write(folder, "Parts/Box.xaml", $"<UserControl x:Class=\"Parts.Box\" {names}>\n    <TextBlock x:Name=\"Words\" />\n</UserControl>\n");
        TestFolders.Write(folder, "Parts/Box.xaml.cs", Code("Parts.Box", "System.Windows.Controls.UserControl", "            Words.Text = \"box\";\n"));
        // Several, so that some are read by another of MSBuild's processes than the host's own.
        string[] desks = [.. Enumerable.Range(1, 6).Select(i => $"Desk{i}")];
        foreach (string desk in desks)
        {
            TestFolders.Write(folder, $"{desk}/{desk}.csproj", Project(desk, "Library", wpf, "<Page Include=\"Main.xaml\" />", "<Compile Include=\"Main.xaml.cs\" />", "<ProjectReference Include=\"..\\Parts\\Parts.csproj\"><Name>Parts</Name></ProjectReference>"));
            TestFolders.Write(folder, $"{desk}/Main.xaml", $"<Window x:Class=\"{desk}.Main\" {names} xmlns:p=\"clr-namespace:Parts;assembly=Parts\">\n    <p:Box x:Name=\"Own\" />\n</Window>\n");
            TestFolders.Write(folder, $"{desk}/Main.xaml.cs", Code($"{desk}.Main", "System.Windows.Window", "            Own.Width = 20;\n"));
        }
        // An error of its own shows that the solution was looked through.
        TestFolders.Write(folder, "Wrong/Wrong.csproj", Project("Wrong", "Library", ["System"], "<Compile Include=\"Wrong.cs\" />"));
        TestFolders.Write(folder, "Wrong/Wrong.cs", "public class Wrong\n{\n    public int Count = \"none\";\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: true);
        string[] Pages() => [.. desks.Select(d => string.Join(", ", window.Session.DesignTimeBuilds.MadeBy(Path.Combine(folder, d, $"{d}.csproj"))
            .Where(m => Path.GetFileName(m.Path) == "Main.g.cs").Select(m => PathNames.Relative(m.Path, Path.Combine(folder, d)))))];
        try
        {
            window.ApplySettings(window.Settings with { SolutionWideAnalysis = true });
            Ui.WaitFor(() => window.CSharpService is { IsReady: true, IsAnalysing: false } && window.BottomPanel.Problems.SolutionProblems is { Count: > 0 }, () => $"the solution to be looked through: {Ui.Said(window)}", Within(3));
            OnlyItsOwn("before a build");
            Assert.All(Pages(), page => Assert.Equal("obj/Debug/passenger/Main.g.cs", page));
            Ui.Await(window.BuildAsync(), "the build", Within(4));
            Assert.All(desks, d => Assert.True(File.Exists(Path.Combine(folder, d, "bin", "Debug", $"{d}.dll")), window.BottomPanel.Build.Document.Snapshot.ToString()));
            Ui.WaitFor(() => Pages().All(p => p == "obj/Debug/Main.g.cs"), () => $"the pages' own code once their control was built, not {string.Join("; ", Pages())}", Within(1));
            Ui.WaitFor(() => window.CSharpService is { IsReady: true, IsChecking: false }, "the solution to be looked through again", Within(2));
            OnlyItsOwn("after the build");
        }
        finally
        {
            window.Close();
        }

        void OnlyItsOwn(string when)
        {
            Assert.Equal(["CS0029"], window.BottomPanel.Problems.SolutionProblems!.Where(p => p.Severity == ProblemSeverity.Error).Select(p => p.Code));
            Assert.True(window.CSharpService!.ProjectProblems.Count == 0, $"Said of the projects {when}: {string.Join("; ", window.CSharpService.ProjectProblems.Select(p => $"{p.Code} {p.Message}"))}");
        }
    }

    /// <summary>What only .NET Framework itself makes of a project is made on Windows, by Passenger's own program, and the project's
    /// runs with it; anywhere else its build says that it needs Windows.</summary>
    [AvaloniaFact]
    public void What_only_net_framework_makes_of_an_older_project_is_built_on_windows_and_needs_it_elsewhere()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-kinds-"));
        TestFolders.Write(folder, "Vendor/Vendor.csproj", Project("Vendor", "Library", ["System"], "<Compile Include=\"Gauge.cs\" />")
            .Replace("</Project>", "<Target Name=\"Licence\" AfterTargets=\"Build\"><Copy SourceFiles=\"Vendor.Gauge.lic\" DestinationFolder=\"$(OutDir)\" /></Target></Project>", StringComparison.Ordinal));
        TestFolders.Write(folder, "Vendor/Vendor.Gauge.lic", "Vendor.Gauge is a licensed component.\n");
        TestFolders.Write(folder, "Vendor/Gauge.cs", "using System.ComponentModel;\n\nnamespace Vendor\n{\n    [LicenseProvider(typeof(LicFileLicenseProvider))]\n    public class Gauge : Component\n    {\n"
            + "        public readonly License Held;\n\n        public Gauge()\n        {\n            Held = LicenseManager.Validate(typeof(Gauge), this);\n        }\n    }\n}\n");
        TestFolders.Write(folder, "Licensed/Licensed.csproj", Project("Licensed", "Exe", ["System"], "<Compile Include=\"Program.cs\" />", "<EmbeddedResource Include=\"licenses.licx\" />", "<ProjectReference Include=\"..\\Vendor\\Vendor.csproj\" />"));
        TestFolders.Write(folder, "Licensed/licenses.licx", "Vendor.Gauge, Vendor, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null\n");
        TestFolders.Write(folder, "Licensed/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n        System.Console.Write(new Vendor.Gauge().Held.LicenseKey);\n    }\n}\n");
        TestFolders.Write(folder, "Components/Components.csproj", Project("Components", "Exe", ["System", "System.Windows.Forms"], "<Compile Include=\"Program.cs\" />",
            "<COMReference Include=\"Scripting\"><Guid>{420B2830-E718-11CF-893D-00A0C9054228}</Guid><VersionMajor>1</VersionMajor><VersionMinor>0</VersionMinor><Lcid>0</Lcid><WrapperTool>tlbimp</WrapperTool><EmbedInteropTypes>True</EmbedInteropTypes></COMReference>",
            "<COMReference Include=\"AxSHDocVw\"><Guid>{EAB22AC0-30C1-11CF-A7EB-0000C05BAE0B}</Guid><VersionMajor>1</VersionMajor><VersionMinor>1</VersionMinor><Lcid>0</Lcid><WrapperTool>aximp</WrapperTool></COMReference>"));
        TestFolders.Write(folder, "Components/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n        System.Console.Write(new Scripting.FileSystemObject().FolderExists(System.Environment.SystemDirectory)\n"
            + "            + \" \" + typeof(System.Windows.Forms.AxHost).IsAssignableFrom(typeof(AxSHDocVw.AxWebBrowser)));\n    }\n}\n");
        // A control's wrapper of .NET's own Windows Forms.
        TestFolders.Write(folder, "Player/Player.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>net{Environment.Version.Major}.0-windows</TargetFramework>\n    <UseWindowsForms>true</UseWindowsForms>\n"
            + "    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>\n  </PropertyGroup>\n  <ItemGroup>\n    <COMReference Include=\"AxSHDocVw\"><Guid>{EAB22AC0-30C1-11CF-A7EB-0000C05BAE0B}</Guid><VersionMajor>1</VersionMajor><VersionMinor>1</VersionMinor>"
            + "<Lcid>0</Lcid><WrapperTool>aximp</WrapperTool></COMReference>\n  </ItemGroup>\n</Project>\n");
        TestFolders.Write(folder, "Player/Program.cs", "internal static class Program\n{\n    private static void Main() => System.Console.Write(typeof(System.Windows.Forms.AxHost).IsAssignableFrom(typeof(AxSHDocVw.AxWebBrowser)));\n}\n");
        TestFolders.Write(folder, "Fonts/Fonts.csproj", Project("Fonts", "Exe", ["stdole, Version=7.0.3300.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a", "System", "System.Drawing", "System.Windows.Forms"], "<Compile Include=\"Program.cs\" />",
            "<COMReference Include=\"AxSystemMonitor\"><Guid>{1B773E42-2509-11CF-942F-008029004347}</Guid><VersionMajor>3</VersionMajor><VersionMinor>7</VersionMinor><Lcid>0</Lcid><WrapperTool>aximp</WrapperTool></COMReference>",
            "<COMFileReference Include=\"Named.tlb\" />"));
        File.WriteAllBytes(Path.Combine(folder, "Fonts", "Named.tlb"), Convert.FromBase64String(NamedLibrary));
        TestFolders.Write(folder, "Fonts/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n        System.Console.Write(typeof(AxSystemMonitor.AxSystemMonitor).GetProperty(\"Font\").PropertyType.FullName\n"
            + "            + \" \" + typeof(stdole.IFontDisp).Assembly.GetName().Name + \" \" + typeof(Vendor.Interop.Named.Sort).Name);\n    }\n}\n");
        TestFolders.Write(folder, "Cached/Cached.csproj", Project("Cached", "Exe", ["System", "System.Management.Automation"], "<Compile Include=\"Program.cs\" />"));
        TestFolders.Write(folder, "Cached/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n        System.Console.Write(typeof(System.Management.Automation.PSObject).Name);\n    }\n}\n");
        TestFolders.Write(folder, "Flows/Flows.csproj", Project("Flows", "Exe", ["System", "System.Core", "System.Activities", "System.Xaml", "System.Xml", "Microsoft.CSharp"], "<Compile Include=\"Program.cs\" />", "<XamlAppDef Include=\"Said.xaml\" />"));
        TestFolders.Write(folder, "Flows/Program.cs", "using System.Activities;\n\nnamespace Flows\n{\n    public sealed class Says : CodeActivity\n    {\n        public InArgument<string> Text { get; set; }\n\n"
            + "        protected override void Execute(CodeActivityContext context) => System.Console.Write(Text.Get(context));\n    }\n\n    internal static class Program\n    {\n        private static void Main() => WorkflowInvoker.Invoke(new Said());\n    }\n}\n");
        TestFolders.Write(folder, "Flows/Said.xaml", """
            <Activity x:Class="Flows.Said" xmlns="http://schemas.microsoft.com/netfx/2009/xaml/activities" xmlns:own="clr-namespace:Flows"
                      xmlns:mca="clr-namespace:Microsoft.CSharp.Activities;assembly=System.Activities" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <own:Says>
                <own:Says.Text><InArgument x:TypeArguments="x:String"><mca:CSharpValue x:TypeArguments="x:String">"expression " + (6 * 7)</mca:CSharpValue></InArgument></own:Says.Text>
              </own:Says>
            </Activity>

            """);
        // Windows Update's own library in both formats and in .NET's own, its types in the program or in a wrapper beside it; its history is counted alone.
        string modern = $"net{Environment.Version.Major}.0-windows";
        foreach ((string name, string? framework, bool embeds) in ((string, string?, bool)[])[("Updates", null, true), ("UpdatesBeside", null, false), ("UpdatesSdk", "net48", true), ("UpdatesSdkBeside", "net48", false),
            ("UpdatesModern", modern, true), ("UpdatesModernBeside", modern, false)])
        {
            string reference = "<COMReference Include=\"WUApiLib\"><Guid>{B596CC9F-56E5-419E-A622-E01BB457431E}</Guid><VersionMajor>2</VersionMajor><VersionMinor>0</VersionMinor><Lcid>0</Lcid><WrapperTool>tlbimp</WrapperTool>"
                + $"<EmbedInteropTypes>{embeds}</EmbedInteropTypes></COMReference>";
            TestFolders.Write(folder, $"{name}/{name}.csproj", framework is null ? Project(name, "Exe", ["System"], "<Compile Include=\"Program.cs\" />", reference)
                : $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{framework}</TargetFramework>\n    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>\n  </PropertyGroup>\n  <ItemGroup>\n    {reference}\n  </ItemGroup>\n</Project>\n");
            TestFolders.Write(folder, $"{name}/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n        WUApiLib.IUpdateSearcher searcher = new WUApiLib.UpdateSession().CreateUpdateSearcher();\n"
                + $"        System.Console.Write((searcher.GetTotalHistoryCount() >= 0) + \" \" + System.IO.File.Exists(System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, \"Interop.WUApiLib.dll\")));\n    }}\n}}\n");
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Made("Updates", "PNF0006", "True False");
            Made("UpdatesBeside", "PNF0006", "True True");
            Made("UpdatesSdk", "PNF0006", "True False");
            Made("UpdatesSdkBeside", "PNF0006", "True True");
            // What else builds such a project can't make them, which its build says once.
            Assert.Equal(OperatingSystem.IsWindows(), Made("UpdatesModern", "PNF0006", "True False").Output.Any(l => l.Contains("MSB4803", StringComparison.Ordinal)));
            Assert.DoesNotContain(Made("UpdatesModern", "PNF0006", "True False").Output, l => l.Contains("MSB4803", StringComparison.Ordinal));
            Made("UpdatesModernBeside", "PNF0006", "True True");
            if (OperatingSystem.IsWindows())
            {
                // Elsewhere Windows Forms' own references would come from a feed first.
                Made("Player", "PNF0006", "True");
            }
            Made("Licensed", "PNF0005", "Vendor.Gauge is a licensed component.");
            Made("Components", "PNF0006", "True True");
            // The wrapper of fonts is made here on a machine that has Visual Studio's too, and one is named as its library says.
            Made("Fonts", "PNF0006", "System.Drawing.Font Interop.stdole Sort");
            Made("Flows", "PNF0007", "expression 42");
            // Windows' own library of its assembly cache, which no package brings, is found there.
            Made("Cached", "CS0234", "PSObject");
        }
        finally
        {
            window.Close();
        }

        // Built, a project's program says what it was made with; off Windows the build says why not, by its code.
        BuildOutcome Made(string project, string needsWindows, string says)
        {
            BuildOutcome built = Ui.Await(window.Builds.BuildTestsAsync([Path.Combine(folder, project, project + ".csproj")], TestContext.Current.CancellationToken), $"the build of {project}", TimeSpan.FromMinutes(3));
            string[] errors = [.. built.Problems.Where(p => p.Severity == ProblemSeverity.Error).Select(p => $"{p.Code} {p.Message}")];
            if (!OperatingSystem.IsWindows())
            {
                Assert.StartsWith(needsWindows, Assert.Single(errors), StringComparison.Ordinal);
                return built;
            }
            Assert.True(built.Succeeded, $"{project} did not build: {string.Join("\n", errors)}");
            ChildResult ran = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.Command(Path.Combine(folder, project, "bin", "Debug", project + ".exe"), []), limit: Restore.Limit), $"{project} to run");
            Assert.Equal((0, says), (ran.ExitCode, ran.Output.Trim()));
            return built;
        }
    }

    /// <summary>A web project is published to the folder its Visual Studio profile names, its pages beside its bin, each Web.config
    /// by its configuration's transform and then its profile's; its dialog offers none of the SDK's choices, and a new profile
    /// is one Visual Studio reads.</summary>
    [AvaloniaFact]
    public void An_older_web_project_is_published_by_its_profile_with_its_transforms()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-publish-"));
        const string transform = "xmlns:xdt=\"http://schemas.microsoft.com/XML-Document-Transform\"";
        string project = TestFolders.Write(folder, "Site/Site.csproj", Project("Site", "Library", ["System", "System.Web"], "<Compile Include=\"Page.cs\" />", "<Content Include=\"Default.aspx\" />", "<Content Include=\"Web.config\" />",
            "<None Include=\"Web.Release.config\" />", "<Content Include=\"Web.Here.config\" />", "<Content Include=\"..\\Shared\\logo.txt\"><Link>Images\\logo.txt</Link></Content>",
            "<Content Include=\"..\\Shared\\site.css\" />", "<Content Include=\"..\\Shared\\odd.txt\"><Link>..\\..\\odd.txt</Link></Content>")
            .Replace("<OutputType>", "<ProjectTypeGuids>{349c5851-65df-11da-9384-00065b846f21};{fae04ec0-301f-11d3-bf4b-00c04f79efbc}</ProjectTypeGuids><OutputPath>bin\\</OutputPath><OutputType>", StringComparison.Ordinal)
            .Replace("bin\\Debug\\", "bin\\", StringComparison.Ordinal));
        TestFolders.Write(folder, "Site/Page.cs", "public class Page : System.Web.UI.Page\n{\n}\n");
        TestFolders.Write(folder, "Site/Default.aspx", "<%@ Page Language=\"C#\" %>\n");
        TestFolders.Write(folder, "Shared/logo.txt", "logo\n");
        TestFolders.Write(folder, "Shared/site.css", "body {}\n");
        TestFolders.Write(folder, "Shared/odd.txt", "odd\n");
        // Another site's, where the style sheet's own path would lead from the folder published to.
        string beside = TestFolders.Write(folder, "out/Shared/site.css", "theirs\n");
        TestFolders.Write(folder, "Site/Web.config", "<configuration>\n  <appSettings>\n    <add key=\"Where\" value=\"debugging\" />\n    <add key=\"Secret\" value=\"1\" />\n  </appSettings>\n</configuration>\n");
        TestFolders.Write(folder, "Site/Web.Release.config", $"<configuration {transform}>\n  <appSettings>\n    <add key=\"Secret\" xdt:Transform=\"Remove\" xdt:Locator=\"Match(key)\" />\n  </appSettings>\n</configuration>\n");
        TestFolders.Write(folder, "Site/Web.Here.config", $"<configuration {transform}>\n  <appSettings>\n    <add key=\"Where\" value=\"published\" xdt:Transform=\"SetAttributes\" xdt:Locator=\"Match(key)\" />\n  </appSettings>\n</configuration>\n");
        TestFolders.Write(folder, "Site/Properties/PublishProfiles/Here.pubxml", "<Project ToolsVersion=\"4.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n  <PropertyGroup>\n    <WebPublishMethod>FileSystem</WebPublishMethod>\n"
            + "    <LastUsedBuildConfiguration>Release</LastUsedBuildConfiguration>\n    <publishUrl>..\\out\\site</publishUrl>\n  </PropertyGroup>\n</Project>\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects is [{ Evaluated.IsClassic: true }], "the project read", Within(2));
            PublishDialog dialog = window.ShowPublish(project)!;
            Ui.WaitFor(() => !dialog.IsReading, "how the project publishes read", Within(1));
            string landing = Path.Combine(folder, "out", "site");
            Assert.Equal(("Here", "Release", landing), (dialog.Chosen?.Name, dialog.Configuration, dialog.Destination));
            // The profile and the configuration to choose, and nothing to tick.
            Assert.Equal(2, dialog.GetVisualDescendants().OfType<ComboBox>().Count(c => c.IsEffectivelyVisible));
            Assert.DoesNotContain(dialog.GetVisualDescendants().OfType<CheckBox>(), c => c.IsEffectivelyVisible);
            Task<string?> asked = dialog.PublishAsync();
            Ui.WaitFor(() => window.LastPublish is not null || (asked.IsCompleted && asked.Result is not null), "the publish to begin", Within(1));
            Assert.True(window.LastPublish is not null, $"The publish did not start: {(asked.IsCompleted ? asked.Result : window.Status)}");
            BuildOutcome ended = Ui.Await(window.LastPublish!, "the publish", Within(3));
            Assert.True(ended.Succeeded, $"The older web project was not published: {ended.Message.English}\n{string.Join('\n', ended.Output)}");
            Assert.Equal(["Default.aspx", "Images/logo.txt", "Web.config", "bin/Site.dll", "odd.txt", "site.css"],
                Directory.EnumerateFiles(landing, "*", SearchOption.AllDirectories).Select(f => PathNames.Relative(f, landing)!).Order(StringComparer.Ordinal));
            Assert.Equal("theirs\n", File.ReadAllText(beside));
            Assert.False(File.Exists(Path.Combine(folder, "odd.txt")), "A file linked above its project was published above the folder published to");
            string config = File.ReadAllText(Path.Combine(landing, "Web.config"));
            Assert.True(config.Contains("published", StringComparison.Ordinal) && !config.Contains("Secret", StringComparison.Ordinal), $"The transforms were not made:\n{config}");

            // Two files from outside of one name: neither takes the other's place, and what is published stands.
            TestFolders.Write(folder, "Other/site.css", "other {}\n");
            File.WriteAllText(project, File.ReadAllText(project).Replace("<Content Include=\"..\\Shared\\site.css\" />", "<Content Include=\"..\\Shared\\site.css\" /><Content Include=\"..\\Other\\site.css\" />", StringComparison.Ordinal));
            BuildOutcome met = Ui.Await(window.Builds.PublishAsync(new PublishRequest(project, "Here")), "the publish of two files of one name", Within(3));
            Assert.True(!met.Succeeded && met.Output.Any(line => line.Contains("PNF0022", StringComparison.Ordinal) && line.Contains("site.css", StringComparison.Ordinal)),
                $"Two files from outside of one name were published as one:\n{string.Join('\n', met.Output)}");
            Assert.Equal("body {}\n", File.ReadAllText(Path.Combine(landing, "site.css")));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A program Visual Studio published by ClickOnce once builds as any other, on every system. A new profile publishes it for
    /// ClickOnce on Windows, and says elsewhere that it is made there: signed by the project's own certificate file, whose password
    /// is asked for, tried and, kept, asked for no more; no line of the build holds it, and one with nothing to sign with is refused.</summary>
    [AvaloniaFact]
    public void An_older_program_is_published_for_ClickOnce_to_install()
    {
        using IDisposable hang = Limits.BeginHang();
        const string password = "Grüße 1|2";
        string folder = PathNames.Canonical(TestFolders.Create("old-once-"));
        string project = TestFolders.Write(folder, "Tool/Tool.csproj", Project("Tool", "WinExe", ["System"], "<Compile Include=\"Program.cs\" />", "<Content Include=\"words.txt\" />")
            .Replace("<OutputType>", "<PublishUrl>publish\\</PublishUrl><Install>true</Install><UpdateEnabled>true</UpdateEnabled><MapFileExtensions>true</MapFileExtensions><ApplicationRevision>3</ApplicationRevision>"
                + "<ApplicationVersion>1.0.0.%2a</ApplicationVersion><BootstrapperEnabled>true</BootstrapperEnabled><GenerateManifests>true</GenerateManifests><OutputPath>bin\\Release\\</OutputPath><OutputType>", StringComparison.Ordinal));
        TestFolders.Write(folder, "Tool/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n    }\n}\n");
        TestFolders.Write(folder, "Tool/words.txt", "words\n");
        using (RSA key = RSA.Create(2048))
        {
            CertificateRequest asked = new("CN=Tests", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using X509Certificate2 made = asked.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
            File.WriteAllBytes(Path.Combine(folder, "Tool", "own.pfx"), made.Export(X509ContentType.Pfx, password));
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects is [{ Evaluated.IsClassic: true }], "the project read", Within(2));
            BuildOutcome built = Ui.Await(window.Builds.BuildAsync(CancellationToken.None), "the build", Within(3));
            Assert.True(built.Succeeded, $"A program once published by ClickOnce does not build: {string.Join('\n', built.Output)}");
            // What a publish says of its folder is of that publish alone: Rerun works out anew the request worked out last.
            string told = TestFolders.Write(folder, "Tool/Properties/PublishProfiles/Told.pubxml",
                "<Project>\n  <PropertyGroup>\n    <PublishProtocol>ClickOnce</PublishProtocol>\n    <PublishDir>..\\told\\</PublishDir>\n    <ApplicationVersion>1.0.0.3</ApplicationVersion>\n  </PropertyGroup>\n</Project>\n");
            Directory.CreateDirectory(Path.Combine(folder, "told", "Application Files", "Tool_1_0_0_3"));
            PublishRequest first = Resolved(new PublishRequest(project, "Told"));
            Assert.Equal([LaunchWords.ClickOnceVersionThere("1.0.0.3").English], first.Told.Select(t => t.English));
            Assert.Equal([LaunchWords.ClickOnceVersionThere("1.0.0.3").English], Resolved(first with { Folder = null }).Told.Select(t => t.English));
            File.WriteAllText(told, File.ReadAllText(told).Replace("1.0.0.3", "1.0.0.4", StringComparison.Ordinal));
            Assert.Empty(Resolved(first with { Folder = null }).Told);
            File.Delete(told);

            PublishRequest Resolved(PublishRequest request)
            {
                (PublishRequest? resolved, Words? problem) = Ui.Await(PublishProfiles.ResolveAsync(folder, window.Session.Workspace, window.Projects[0], request, CancellationToken.None), "the publish worked out", Within(1));
                return resolved ?? throw new Xunit.Sdk.XunitException($"The publish was not worked out: {problem?.English}");
            }

            PublishDialog dialog = window.ShowPublish(project)!;
            Ui.WaitFor(() => !dialog.IsReading, "how the project publishes read", Within(1));
            ComboBoxItem offered = Assert.Single(dialog.GetVisualDescendants().OfType<ComboBox>().SelectMany(c => c.Items.OfType<ComboBoxItem>()), i => Equals(i.Content, LaunchWords.ClickOnceTarget.Shown));
            Assert.Equal(OperatingSystem.IsWindows(), offered.IsEnabled);
            dialog.ClickOnce = true;
            Assert.Equal("1.0.0.3", dialog.AppVersion);
            Assert.Equal(LaunchWords.ClickOnceNeedsCertificate.Shown, dialog.Problem);
            dialog.Certificate = "own.pfx";
            dialog.OutputFolder = "../out/";
            Ui.WaitFor(() => dialog.Problem.Length == 0, () => $"the dialog to take the certificate, where it says {dialog.Problem}");
            // A version the folder has already is said there, and only of that folder and version.
            Directory.CreateDirectory(Path.Combine(folder, "had", "Application Files", "Tool_1_0_0_3"));
            bool Says(Words words) => dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == words.Shown);
            foreach ((string into, string version, bool there) in ((string, string, bool)[])[("../had/", "1.0.0.3", true), ("../had/", "1.0.0.4", false), ("../had/", "1.0.0.3", true), ("../out/", "1.0.0.3", false)])
            {
                (dialog.OutputFolder, dialog.AppVersion) = (into, version);
                Ui.WaitFor(() => Says(LaunchWords.ClickOnceVersionThere("1.0.0.3")) == there && Says(LaunchWords.ClickOnceInstalls) != there, $"the dialog to say whether {into} has version {version}");
            }
            string profile = dialog.ProfileName;
            Task<string?> asks = dialog.PublishAsync();
            Ui.WaitFor(() => window.LastPublish is not null || (asks.IsCompleted && asks.Result is not null), "the publish to begin", Within(1));
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(LaunchWords.ClickOnceOnWindows.English, Ui.Await(window.LastPublish!, "the publish").Message.English);
                return;
            }
            Ui.WaitFor(() => window.SigningQuestion is not null, "the certificate's password to be asked for", Within(1));
            SigningPasswordDialog question = window.SigningQuestion!;
            question.Password = "n0t-the-1";
            Ui.Await(question.AcceptAsync(), "the password tried");
            Assert.True(question.IsVisible && question.Problem.Length > 0, "A wrong password was taken");
            question.Password = password;
            question.Keeps = true;
            Ui.Await(question.AcceptAsync(), "the password tried");
            BuildOutcome published = Ui.Await(window.LastPublish!, "the publish", Within(3));
            Assert.True(published.Succeeded, $"The program was not published: {published.Message.English}\n{string.Join('\n', published.Output)}");
            window.BottomPanel.Build.Flush();
            string log = window.BottomPanel.Build.Document.Snapshot.ToString();
            Assert.True(log.Contains("Tool.application", StringComparison.Ordinal) && !log.Contains(password, StringComparison.Ordinal), $"The build says where its app is installed from, and never the password:\n{log}");
            string landing = Path.Combine(folder, "out");
            Assert.Equal(["Application Files/Tool_1_0_0_3/Tool.exe.deploy", "Application Files/Tool_1_0_0_3/Tool.exe.manifest", "Application Files/Tool_1_0_0_3/words.txt.deploy", "Tool.application"],
                Directory.EnumerateFiles(landing, "*", SearchOption.AllDirectories).Select(f => PathNames.Relative(f, landing)!).Order(StringComparer.Ordinal));
            Assert.All((string[])["Tool.application", "Application Files/Tool_1_0_0_3/Tool.exe.manifest"], file =>
                Assert.Contains(XDocument.Load(Path.Combine(landing, file)).Descendants(), e => e.Name.LocalName == "X509Certificate"));

            // Kept, it is asked for no more; with nothing named to sign with, nothing is published.
            published = Ui.Await(window.Builds.PublishAsync(new PublishRequest(project, profile)), "the publish again", Within(3));
            Assert.True(published.Succeeded && window.SigningQuestion is null, $"With its password kept, the program was not published: {published.Message.English}");
            string file = Path.Combine(folder, "Tool", "Properties", "PublishProfiles", $"{profile}.pubxml");
            // Its version counts by itself, one higher at each publish, so that it reaches those who have the one before.
            Assert.True(Directory.Exists(Path.Combine(landing, "Application Files", "Tool_1_0_0_4")), "Published again, a version that counts was the one before");
            Assert.Contains("<ApplicationRevision>5</ApplicationRevision>", File.ReadAllText(file), StringComparison.Ordinal);
            // A version whose signing fails, here for its timestamp, leaves what people install from as it was, and says where its files are.
            string own = File.ReadAllText(file), installed = File.ReadAllText(Path.Combine(landing, "Tool.application"));
            File.WriteAllText(file, own.Replace("</PropertyGroup>", "<ApplicationVersion>1.0.0.9</ApplicationVersion><ManifestTimestampUrl>http://127.0.0.1:1/</ManifestTimestampUrl></PropertyGroup>", StringComparison.Ordinal));
            published = Ui.Await(window.Builds.PublishAsync(new PublishRequest(project, profile)), "the publish with no timestamp", Within(3));
            window.BottomPanel.Build.Flush();
            Assert.False(published.Succeeded, "A publish whose signing failed was said to have succeeded");
            Assert.Equal(installed, File.ReadAllText(Path.Combine(landing, "Tool.application")));
            Assert.Contains(window.Session.Problems, p => p.Message.Contains(Path.Combine(landing, "Application Files", "Tool_1_0_0_9"), StringComparison.Ordinal));
            File.WriteAllText(file, own.Replace("own.pfx", string.Empty, StringComparison.Ordinal));
            Assert.Equal(LaunchWords.ClickOnceUnsigned(name: "Tool", publish: ActionTitles.Publish).English, Ui.Await(window.Builds.PublishAsync(new PublishRequest(project, profile)), "the publish refused", Within(1)).Message.English);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A profile that says DeleteExistingFiles takes nothing of the person's: published onto its own project, however that
    /// folder is spelled, or over a folder holding it, nothing is written; a folder's own files stay, and what an earlier publish
    /// put there goes only once it is published no more, unless changed since. All in the test's own folder.</summary>
    [AvaloniaFact]
    public void Publishing_an_older_project_never_takes_the_persons_files_away()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-kept-"));
        const string aspx = "<Content Include=\"Default.aspx\" />", logo = "<Content Include=\"logo.txt\" />";
        string project = TestFolders.Write(folder, "Site/Site.csproj", Project("Site", "Library", ["System", "System.Web"], "<Compile Include=\"Page.cs\" />", aspx, logo, "<Content Include=\"Web.config\" />", "<Content Include=\"Sub\\Web.config\" />")
            .Replace("<OutputType>", "<ProjectTypeGuids>{349c5851-65df-11da-9384-00065b846f21};{fae04ec0-301f-11d3-bf4b-00c04f79efbc}</ProjectTypeGuids><OutputPath>bin\\</OutputPath><OutputType>", StringComparison.Ordinal)
            .Replace("bin\\Debug\\", "bin\\", StringComparison.Ordinal));
        TestFolders.Write(folder, "Site/Page.cs", "public class Page : System.Web.UI.Page\n{\n}\n");
        TestFolders.Write(folder, "Site/Default.aspx", "<%@ Page Language=\"C#\" %>\n");
        TestFolders.Write(folder, "Site/logo.txt", "logo\n");
        TestFolders.Write(folder, "Site/Web.config", "<configuration />\n");
        TestFolders.Write(folder, "Site/Sub/Web.config", "<configuration><!-- the folder's own --></configuration>\n");
        TestFolders.Write(folder, "Site/notes.txt", "in no item of the project\n");
        TestFolders.Write(folder, "Other/mine.txt", "mine\n");
        string own = Path.Combine(folder, "Site"), to = Path.Combine(folder, "out");
        List<string> spelled = [".", "Sub", "..\\Site\\..\\Site", "..\\"];
        if (Directory.Exists(Path.Combine(folder, "SITE")))
        {
            spelled.AddRange(["..\\SITE", Path.Combine(folder.ToUpperInvariant(), "SITE")]);
        }
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(folder, "Linked"), own);
            spelled.Add("..\\Linked");
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            // Windows makes a link only for one who may.
        }
        Profile("..\\out");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects is [{ Evaluated.IsClassic: true }], "the project read", Within(2));
            foreach (string onto in spelled)
            {
                string[] before = Sources();
                Profile(onto);
                BuildOutcome refused = Publish();
                Assert.True(before.SequenceEqual(Sources()), $"Published to {onto}, the project's own folder lost or changed: {string.Join(", ", before.Except(Sources()))}\n{refused.Message.English}");
                Assert.False(refused.Succeeded, $"Publishing to {onto}, which has its files, was not refused");
            }
            TestFolders.Write(folder, "out/theirs.txt", "theirs\n");
            Profile("..\\out");
            Assert.True(Publish() is { Succeeded: true } first, "The site was not published to a folder of its own");
            Assert.Equal(["Default.aspx", "Sub/Web.config", "Web.config", "bin/Site.dll", "logo.txt", "theirs.txt"], There());

            File.WriteAllText(project, File.ReadAllText(project).Replace(aspx, string.Empty, StringComparison.Ordinal).Replace(logo, string.Empty, StringComparison.Ordinal));
            File.WriteAllText(Path.Combine(to, "logo.txt"), "changed where it was published\n");
            Ui.WaitFor(() => window.Projects is [{ Evaluated: { } read }] && !read.Items.Any(i => i.Path.EndsWith("Default.aspx", StringComparison.Ordinal)), "the project read again", Within(2));
            Assert.True(Publish() is { Succeeded: true } second, "The site was not published again");
            Assert.Equal(["Sub/Web.config", "Web.config", "bin/Site.dll", "logo.txt", "theirs.txt"], There());
        }
        finally
        {
            window.Close();
        }

        BuildOutcome Publish() => Ui.Await(window.Builds.PublishAsync(new PublishRequest(project, "Here")), "the publish", Within(3));

        void Profile(string onto) => TestFolders.Write(folder, "Site/Properties/PublishProfiles/Here.pubxml", "<Project ToolsVersion=\"4.0\" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n  <PropertyGroup>\n"
            + $"    <WebPublishMethod>FileSystem</WebPublishMethod>\n    <LastUsedBuildConfiguration>Release</LastUsedBuildConfiguration>\n    <publishUrl>{onto}</publishUrl>\n    <DeleteExistingFiles>True</DeleteExistingFiles>\n  </PropertyGroup>\n</Project>\n");

        // What the person wrote, by its text: neither the build's folders nor the profile the test writes.
        string[] Sources() => [.. new[] { own, Path.Combine(folder, "Other") }.Where(Directory.Exists).SelectMany(f => Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories))
            .Select(f => (File: f, Relative: PathNames.Relative(f, folder)!)).Where(f => !f.Relative.StartsWith("Site/bin/", StringComparison.Ordinal) && !f.Relative.StartsWith("Site/obj/", StringComparison.Ordinal) && !f.Relative.EndsWith(".pubxml", StringComparison.Ordinal))
            .Select(f => $"{f.Relative} {File.ReadAllText(f.File)}").Order(StringComparer.Ordinal)];

        string[] There() => [.. Directory.EnumerateFiles(to, "*", SearchOption.AllDirectories).Select(f => PathNames.Relative(f, to)!).Order(StringComparer.Ordinal)];
    }

    /// <summary>What isn't built is said: an Entity Framework model without all its parts, which is built in whole, reference
    /// assemblies no source has, with no download's address, and packages.config's package no source has. A .NET Framework
    /// older than is supported is told once.</summary>
    [AvaloniaFact]
    public void What_an_older_project_lacks_is_said_and_an_unsupported_framework_is_told()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-lacks-"));
        TestFolders.Write(folder, "Model/Model.csproj", Project("Model", "Library", ["System"], "<Compile Include=\"Code.cs\" />", "<EntityDeploy Include=\"Shop.edmx\" />")
            .Replace("<OutputType>", "<RegisterForComInterop>true</RegisterForComInterop><OutputType>", StringComparison.Ordinal));
        TestFolders.Write(folder, "Model/Code.cs", "public class Code { }\n");
        TestFolders.Write(folder, "Model/Shop.edmx", "<edmx:Edmx Version=\"3.0\" xmlns:edmx=\"http://schemas.microsoft.com/ado/2009/11/edmx\" />\n");
        TestFolders.Write(folder, "Older/Older.csproj", Project("Older", "Library", ["System"], "<Compile Include=\"Code.cs\" />").Replace("v4.8", "v4.5.2", StringComparison.Ordinal));
        TestFolders.Write(folder, "Older/Code.cs", "public class Code { }\n");
        const string studios = "Microsoft.VisualStudio.QualityTools.UnitTestFramework";
        TestFolders.Write(folder, "Studio/Studio.csproj", Project("Studio", "Library", ["System", studios], "<Compile Include=\"Code.cs\" />"));
        TestFolders.Write(folder, "Studio/Code.cs", "public class Code { }\n");
        TestFolders.Write(folder, "Three/Three.csproj", Project("Three", "Library", ["System"], "<Compile Include=\"Code.cs\" />")
            .Replace("<OutputType>", "<ProjectTypeGuids>{14822709-B5A1-4724-98CA-57A101D1B079};{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}</ProjectTypeGuids><OutputType>", StringComparison.Ordinal)
            .Replace("</Project>", "<Import Project=\"$(MSBuildToolsPath)\\Workflow.Targets\" /></Project>", StringComparison.Ordinal));
        TestFolders.Write(folder, "Three/Code.cs", "public class Code { }\n");
        // One names what Visual Studio alone puts on a machine, the other a package's library of such a name, not restored yet.
        TestFolders.Write(folder, "Shell/Shell.csproj", Project("Shell", "Library", ["System", "envdte80, Version=8.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a"], "<Compile Include=\"Code.cs\" />"));
        TestFolders.Write(folder, "Shell/Code.cs", "public class Code { }\n");
        TestFolders.Write(folder, "Later/Later.csproj", Project("Later", "Library", ["System"], "<Compile Include=\"Code.cs\" />", "<Reference Include=\"Microsoft.VisualStudio.Later\"><HintPath>..\\packages\\Later.1.0.0\\lib\\Later.dll</HintPath></Reference>"));
        TestFolders.Write(folder, "Later/Code.cs", "public class Code { }\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.BottomPanel.Problems.ToolsetProblems.Any(p => p.Worded is not null && p.Project == "Older"), "the older framework told in Problems");
            Problem tests = Assert.Single(window.BottomPanel.Problems.ToolsetProblems, p => p.Project == "Studio");
            Assert.Equal((ProblemSeverity.Error, ProjectWords.TestsOfVisualStudio("Studio", studios, "MSTest.TestFramework", "MSTest.TestAdapter").English), (tests.Severity, tests.Message));
            Problem told = Assert.Single(window.BottomPanel.Problems.ToolsetProblems, p => p.Project == "Older");
            Assert.Equal((ProblemSeverity.Message, ProjectWords.NetFrameworkUnsupported("Older", "4.5.2", SupportedVersions.NetFramework.Least).English), (told.Severity, told.Message));
            Assert.DoesNotContain(window.BottomPanel.Problems.ToolsetProblems, p => p.Project == "Model");
            string workflows = ProjectWords.WorkflowsUnbuilt("Three").English;
            Assert.Equal((ProblemSeverity.Error, workflows), Assert.Single(window.BottomPanel.Problems.ToolsetProblems, p => p.Project == "Three") is var three ? (three.Severity, three.Message) : default);
            BuildOutcome unbuilt = Ui.Await(window.Builds.BuildTestsAsync([Path.Combine(folder, "Three", "Three.csproj")], TestContext.Current.CancellationToken), "the build of a project of Workflow 3", TimeSpan.FromMinutes(3));
            Assert.Equal([workflows], unbuilt.Problems.Select(p => p.Message));

            BuildOutcome shell = Ui.Await(window.Builds.BuildTestsAsync([Path.Combine(folder, "Shell", "Shell.csproj")], TestContext.Current.CancellationToken), "the build of a project that names Visual Studio's own library", TimeSpan.FromMinutes(3));
            Assert.Equal(["PNF0010"], shell.Problems.Select(p => p.Code));
            BuildOutcome later = Ui.Await(window.Builds.BuildTestsAsync([Path.Combine(folder, "Later", "Later.csproj")], TestContext.Current.CancellationToken), "the build of a project whose package isn't there yet", TimeSpan.FromMinutes(3));
            Assert.DoesNotContain(later.Problems, p => p.Code == "PNF0010");

            BuildOutcome model = Ui.Await(window.Builds.BuildTestsAsync([Path.Combine(folder, "Model", "Model.csproj")], TestContext.Current.CancellationToken), "the build of a project with a model", TimeSpan.FromMinutes(3));
            Assert.Equal(["PNF0003"], model.Problems.Where(p => p.Severity == ProblemSeverity.Error).Select(p => p.Code));
            TestFolders.Write(folder, "Model/Shop.edmx", Model);
            model = Ui.Await(window.Builds.BuildTestsAsync([Path.Combine(folder, "Model", "Model.csproj")], TestContext.Current.CancellationToken), "the build of a project with a whole model", TimeSpan.FromMinutes(3));
            Assert.True(model.Succeeded, $"A whole Entity Framework model did not build: {string.Join("\n", model.Problems.Select(p => p.Message))}");
            // Registering its library for COM is left out, as it takes an administrator, and said.
            Assert.Equal(["PNF0009"], model.Problems.Select(p => p.Code));
            Assert.Equal(["Shop.csdl", "Shop.msl", "Shop.ssdl"], Resources(Path.Combine(folder, "Model", "bin", "Debug", "Model.dll")));

            BuildOutcome older = Ui.Await(window.Builds.BuildTestsAsync([Path.Combine(folder, "Older", "Older.csproj")], TestContext.Current.CancellationToken), "the build of a project whose reference assemblies nobody has", TimeSpan.FromMinutes(3));
            Problem lacks = Assert.Single(older.Problems, p => p.Severity == ProblemSeverity.Error);
            Assert.True(lacks.Message.Contains("Microsoft.NETFramework.ReferenceAssemblies.net452", StringComparison.Ordinal) && Problem.LinkIn(lacks.Message) is null,
                $"What is missing isn't named by its package alone: {lacks.Code} {lacks.Message}");

            string list = TestFolders.Write(folder, "Model/packages.config", "<packages>\n  <package id=\"Passenger.Nowhere\" version=\"1.0.0\" targetFramework=\"net48\" />\n</packages>\n");
            BuildOutcome unbrought = Ui.Await(window.Builds.BuildTestsAsync([Path.Combine(folder, "Model", "Model.csproj")], TestContext.Current.CancellationToken), "the build of a project whose package nobody has", TimeSpan.FromMinutes(3));
            Assert.Equal(BuildStatus.NotStarted, unbrought.Status);
            Ui.WaitFor(() => window.BottomPanel.Problems.ToolsetProblems.Any(p => p.Path == list && p.Severity == ProblemSeverity.Error && p.Message == unbrought.Message.English),
                "packages.config's failed restore listed in Problems, where its file is");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A project of the SDK evaluates the same with what older projects are given as without it, but for the names of
    /// the files themselves; and an older project that names a file of its own there has it read beside Passenger's, and gets
    /// the reference assemblies from its own feed.</summary>
    [Fact]
    public async Task A_project_of_the_sdk_sees_no_difference_and_a_projects_own_file_is_read_too()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string folder = PathNames.Canonical(TestFolders.Create("old-beside-"));
        TestFolders.Write(folder, "New/New.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFrameworks>net48;{TestProjects.Framework}</TargetFrameworks>\n  </PropertyGroup>\n  <Target Name=\"Nothing\" />\n</Project>\n");
        TestFolders.Write(folder, "New/Code.cs", "public class Code { }\n");
        string sdk = Path.Combine(folder, "New", "New.csproj");
        foreach (string framework in (string[])["net48", TestProjects.Framework])
        {
            string[] given = await Evaluated(sdk, framework, bare: false);
            string[] bare = await Evaluated(sdk, framework, bare: true);
            Assert.True(bare.Length > 300, $"MSBuild wrote only {bare.Length} lines of what it evaluated");
            Assert.Equal(bare, given);
        }

        TestFolders.Write(folder, "Own/Own.csproj", Project("Own", "Library", ["System"], "<Compile Include=\"Code.cs\" />"));
        TestFolders.Write(folder, "Own/Code.cs", "public class Code { }\n");
        TestFolders.Write(folder, "Own/Directory.Build.props", "<Project><PropertyGroup><CustomAfterMicrosoftCommonTargets>$(MSBuildThisFileDirectory)own.targets</CustomAfterMicrosoftCommonTargets></PropertyGroup></Project>\n");
        TestFolders.Write(folder, "Own/own.targets", "<Project><PropertyGroup><OwnRead>yes</OwnRead></PropertyGroup></Project>\n");
        ChildResult said = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["msbuild", Path.Combine(folder, "Own", "Own.csproj"), "-getProperty:OwnRead,PassengerNetFramework"], folder), limit: Restore.Limit, cancel: cancel);
        using System.Text.Json.JsonDocument answered = System.Text.Json.JsonDocument.Parse(said.Output);
        Assert.Equal(("yes", "true"), (JsonMembers.Text(JsonMembers.Value(answered.RootElement, "Properties"), "OwnRead"), JsonMembers.Text(JsonMembers.Value(answered.RootElement, "Properties"), "PassengerNetFramework")));

        // Into a package folder that holds nothing yet, as on a person's machine: the run's own would hide a download never asked for.
        string id = "microsoft.netframework.referenceassemblies.net48";
        string cached = Assert.Single(Directory.EnumerateFiles(Path.Combine(TestRun.Packages, id), "*.nupkg", SearchOption.AllDirectories));
        Directory.CreateDirectory(Path.Combine(folder, "Own", "feed"));
        File.Copy(cached, Path.Combine(folder, "Own", "feed", Path.GetFileName(cached)));
        TestFolders.Write(folder, "Own/nuget.config", "<configuration>\n  <packageSources><clear /><add key=\"here\" value=\"feed\" /></packageSources>\n  <config><add key=\"globalPackagesFolder\" value=\"own\" /></config>\n</configuration>\n");
        ChildResult built = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", Path.Combine(folder, "Own", "Own.csproj"), "-nologo"], Path.Combine(folder, "Own")), limit: Restore.Limit, cancel: cancel);
        Assert.True(built.Succeeded, built.Output);
        Assert.True(Directory.Exists(Path.Combine(folder, "Own", "own", id)), $"The reference assemblies did not come from the project's own feed:\n{built.Output}");

        async Task<string[]> Evaluated(string project, string framework, bool bare)
        {
            ProcessStartInfo start = ChildProcesses.DotnetCommand(["msbuild", project, "-nologo", "-v:diag", "-t:Nothing", $"-p:TargetFramework={framework}"], folder);
            string[] names = [MSBuildNames.AfterCommonProps, MSBuildNames.BeforeCommonTargets, MSBuildNames.AfterCommonTargets];
            Assert.All(names, n => Assert.True(File.Exists(start.Environment[n]) && File.GetLastWriteTimeUtc(start.Environment[n]!).Year == 2000,
                $"{n} names no file, or one written since the projects it is given to were built, which would build them all again"));
            foreach (string name in bare ? names : [])
            {
                start.Environment.Remove(name);
            }
            ChildResult ran = await ChildProcesses.RunAsync(start, limit: Restore.Limit, cancel: cancel);
            Assert.True(ran.Succeeded, ran.Output);
            // Each line of a state as it stands, between the time-stamped ones that begin it and the project.
            return [.. ran.Output.ReplaceLineEndings("\n").Split('\n').SkipWhile(l => !l.EndsWith(">Initial Properties:", StringComparison.Ordinal)).Skip(1)
                .TakeWhile(l => !l.Contains(">Project \"", StringComparison.Ordinal)).Select(l => l.Trim())
                .Where(l => !l.EndsWith(">Initial Items:", StringComparison.Ordinal) && !names.Any(n => l.StartsWith($"{n} = ", StringComparison.Ordinal)))];
        }
    }

    /// <summary>A project of the SDK's for .NET Framework takes the reference assemblies' package on a machine that has some of its
    /// own, as on one that has none: here a folder the SDK looks in stands for Visual Studio's.</summary>
    [Fact]
    public async Task Reference_assemblies_a_machine_has_are_never_taken_for_a_project_of_the_sdk()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-packs-"));
        TestFolders.Write(folder, "pack/.NETFramework/v4.8/RedistList/FrameworkList.xml", "<FileList Name=\".NET Framework 4.8\" />\n");
        string project = TestFolders.Write(folder, "New/New.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n"
            + "    <TargetFrameworkFallbackSearchPaths>$(MSBuildThisFileDirectory)../pack</TargetFrameworkFallbackSearchPaths>\n  </PropertyGroup>\n</Project>\n");
        ChildResult asked = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["msbuild", project, "-t:CollectPackageReferences", "-getItem:PackageReference"], folder), limit: Restore.Limit,
            cancel: TestContext.Current.CancellationToken);
        Assert.True(asked.Output.Contains("\"Microsoft.NETFramework.ReferenceAssemblies\"", StringComparison.Ordinal), $"The project was to be built with what the machine has: {asked.Output}");
    }

    /// <summary>A type library, Named, that says another name in .NET, as Office's do (Vendor.Interop.Named), with an enum, Sort.</summary>
    private const string NamedLibrary = "TVNGVAIAAQAAAAAACQQAAAAAAABBAAAAAQAAAAAAAAABAAAA/////wAAAAAAAAAAAwAAAA4AAAAAAAAA/////wAAAAAgAAAAgAAAAP////8AAAAAAAAAAEgBAABkAAAA/////w8AAAD/////AAAAAP////8PAAAA/////wAAAAD/////DwAAAP////8AAAAA/////w8AAACsAQAAgAAAAP////8PAAAALAIAAEgAAAD/////DwAAAHQCAAAAAgAA/////w8AAAB0BAAAOAAAAP////8PAAAA/////wAAAAD/////DwAAAP////8AAAAA/////w8AAAD/////AAAAAP////8PAAAArAQAABwAAAD/////DwAAAMgEAAAMAAAA/////w8AAAD/////AAAAAP////8PAAAA/////wAAAAD/////DwAAACAhAADUBAAAAAAAAAAAAAADAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAMAAAAAAAAAAUAAAAAAAAAP////8AAAAAAAAAAP////8AAAAABAAAAP////8AAAAAAAAAAP////8AAAAAMAAAAP///////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////xgAAAD//////////////////////////xAKnntXTgtMnlMLHy08SlX+/////////1nzIQ+Eq+hBmng20RDm0vn//////////xEKnntXTgtMnlMLHy08SlUAAAAA////////////////////////////////////////////////////////////////////////////////////////////////////////////////JAAAAP//////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////FAAAAP///////////////////////////////////////////////////////////////////////////////////////////////wAAAAD///////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////////8FAL+/TmFtZWRXV1cAAAAA/////wQ4rBpTb3J0AAAAAP////8FMJR6Rmlyc3RXV1cIABQAAABWZW5kb3IuSW50ZXJvcC5OYW1lZFdXGAAAAAAAAAD/////FAAAABQAAAADAAOAAAAAAAIANAABAACMAAAAACQAAAAAAAAA";

    /// <summary>A PNG of one pixel.</summary>
    private const string Dot = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    private static Dictionary<string, string> Projects(string folder) =>
        Directory.EnumerateFiles(folder, "*.*proj", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}packages{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).ToDictionary(f => f, File.ReadAllText);

    private static string Solution()
    {
        string folder = PathNames.Canonical(TestFolders.Create("old-"));
        string[] desktop = ["System", "System.Core", "System.Xaml", "WindowsBase", "PresentationCore", "PresentationFramework"];
        TestFolders.Write(folder, "Lib/Lib.csproj", Project("Lib", "Library", ["System"], "<Compile Include=\"Said.cs\" />").Replace("v4.8", "v4.7.2", StringComparison.Ordinal));
        TestFolders.Write(folder, "Lib/Said.cs", "namespace Lib\n{\n    public static class Said\n    {\n        public static string Words()\n        {\n            string said = \"old \" + \"words\";\n            return said;\n        }\n    }\n}\n");
        TestFolders.Write(folder, "App/App.csproj", Project("App", "Exe", ["System", "System.Configuration"], "<Compile Include=\"Program.cs\" />", "<ProjectReference Include=\"..\\Lib\\Lib.csproj\"><Name>Lib</Name></ProjectReference>"));
        TestFolders.Write(folder, "App/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n        int idle = 0;\n        System.Console.WriteLine(Lib.Said.Words() + System.Configuration.ConfigurationManager.AppSettings[\"none\"]);\n    }\n}\n");
        TestFolders.Write(folder, "Basic/Basic.vbproj", Project("Basic", "Exe", ["System"], "<Compile Include=\"Module1.vb\" />", "<Import Include=\"System\" />").Replace("CSharp.targets", "VisualBasic.targets", StringComparison.Ordinal));
        TestFolders.Write(folder, "Basic/Module1.vb", "Module Module1\n    Sub Main()\n        Console.WriteLine(\"basic\")\n    End Sub\nEnd Module\n");
        TestFolders.Write(folder, "Desk/Desk.csproj", Project("Desk", "WinExe", desktop, "<ApplicationDefinition Include=\"App.xaml\" />", "<Page Include=\"Main.xaml\" />", "<Compile Include=\"Main.xaml.cs\" />"));
        TestFolders.Write(folder, "Desk/App.xaml", "<Application x:Class=\"Desk.App\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" StartupUri=\"Main.xaml\" />\n");
        // A class of its own in its page has WPF compile the project twice, the first time as one that WPF writes.
        TestFolders.Write(folder, "Desk/Main.xaml", "<Window x:Class=\"Desk.Main\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:own=\"clr-namespace:Desk\">\n    <own:Sign x:Name=\"Go\" />\n</Window>\n");
        TestFolders.Write(folder, "Desk/Main.xaml.cs", "namespace Desk\n{\n    public partial class Main : System.Windows.Window\n    {\n        public Main()\n        {\n            InitializeComponent();\n            Go.Content = \"went\";\n        }\n    }\n\n    public class Sign : System.Windows.Controls.Button\n    {\n    }\n}\n");
        TestFolders.Write(folder, "Web/Web.csproj", Project("Web", "Library", ["System", "System.Web"], "<Compile Include=\"Page.cs\" />", "<Content Include=\"Web.config\" />").Replace("bin\\Debug\\", "bin\\", StringComparison.Ordinal)
            .Replace("</Project>", "  <PropertyGroup>\n    <VSToolsPath Condition=\"'$(VSToolsPath)' == ''\">$(MSBuildExtensionsPath32)\\Microsoft\\VisualStudio\\v$(VisualStudioVersion)</VSToolsPath>\n  </PropertyGroup>\n"
                + "  <Import Project=\"$(VSToolsPath)\\WebApplications\\Microsoft.WebApplication.targets\" Condition=\"'$(VSToolsPath)' != ''\" />\n</Project>", StringComparison.Ordinal));
        TestFolders.Write(folder, "Web/Web.config", "<configuration />\n");
        TestFolders.Write(folder, "Web/Page.cs", "public class Page : System.Web.UI.Page\n{\n}\n");
        TestFolders.Write(folder, "Checks/Checks.csproj", Project("Checks", "Library", ["System"], "<Compile Include=\"Tests.cs\" />", "<None Include=\"packages.config\" />",
            $"<Reference Include=\"nunit.framework\"><HintPath>..\\packages\\NUnit.{TestPackages.NUnit}\\lib\\net462\\nunit.framework.dll</HintPath></Reference>"));
        TestFolders.Write(folder, "Checks/packages.config", $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<packages>\n  <package id=\"NUnit\" version=\"{TestPackages.NUnit}\" targetFramework=\"net48\" />\n</packages>\n");
        TestFolders.Write(folder, "Checks/Tests.cs", "using NUnit.Framework;\n\npublic class Tests\n{\n    [Test]\n    public void Adds()\n    {\n        int idle = 0;\n        Assert.That(1 + 1, Is.EqualTo(2));\n    }\n}\n");
        (string Name, string Extension)[] projects = [("Lib", "csproj"), ("App", "csproj"), ("Basic", "vbproj"), ("Desk", "csproj"), ("Web", "csproj"), ("Checks", "csproj")];
        string[] ids = [.. projects.Select((_, i) => $"{{0E7A1D55-1111-4222-8333-44445555660{i}}}")];
        TestFolders.Write(folder, "Old.sln", "\nMicrosoft Visual Studio Solution File, Format Version 12.00\n"
            + string.Concat(projects.Select((p, i) => $"Project(\"{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}\") = \"{p.Name}\", \"{p.Name}\\{p.Name}.{p.Extension}\", \"{ids[i]}\"\nEndProject\n"))
            + "Global\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\n\t\tDebug|Any CPU = Debug|Any CPU\n\tEndGlobalSection\n\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\n"
            + string.Concat(ids.Select(id => $"\t\t{id}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\n\t\t{id}.Debug|Any CPU.Build.0 = Debug|Any CPU\n")) + "\tEndGlobalSection\nEndGlobal\n");
        return folder;
    }

    /// <summary>An older program signed by its key file is signed by it, its languages' libraries too, over a library it finds by path;
    /// one that delays its signing holds the public key alone; and on Windows it runs, each part loaded by its strong name.</summary>
    [AvaloniaFact]
    public void An_older_project_is_built_with_its_strong_name_and_the_library_its_reference_leads_to()
    {
        using IDisposable hang = Limits.BeginHang();
        string folder = PathNames.Canonical(TestFolders.Create("old-signed-"));
        using RSACryptoServiceProvider key = new(1024);
        byte[] publicKey = StrongNameKey(key);
        string token = Convert.ToHexStringLower([.. SHA1.HashData(publicKey)[^8..].Reverse()]);
        File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "keys")).FullName, "own.snk"), KeyFile(key, whole: true));
        File.WriteAllBytes(Path.Combine(folder, "keys", "public.snk"), publicKey);
        string Signed(string project, string by) => project.Replace("<OutputType>", $"<SignAssembly>true</SignAssembly>{by}<OutputType>", StringComparison.Ordinal);
        const string own = "<AssemblyOriginatorKeyFile>..\\keys\\own.snk</AssemblyOriginatorKeyFile>";
        // Built once, then only its library is left, which nothing but the path of the reference names.
        TestFolders.Write(folder, "Vendor/Vendor.csproj", Signed(Project("Vendor", "Library", ["System"], "<Compile Include=\"Part.cs\" />"), own));
        TestFolders.Write(folder, "Vendor/Part.cs", "[assembly: System.Reflection.AssemblyVersion(\"3.1.0.0\")]\n\npublic static class Part\n{\n    public static string Name()\n    {\n        return \"part\";\n    }\n}\n");
        TestFolders.Write(folder, "Late/Late.csproj", Signed(Project("Late", "Library", ["System"], "<Compile Include=\"Late.cs\" />"), "<AssemblyOriginatorKeyFile>..\\keys\\public.snk</AssemblyOriginatorKeyFile><DelaySign>true</DelaySign>"));
        TestFolders.Write(folder, "Late/Late.cs", "public class Late\n{\n}\n");
        TestFolders.Write(folder, "Inner/Inner.csproj", Signed(Project("Inner", "Library", ["System"], "<Compile Include=\"Inner.cs\" />"), own));
        TestFolders.Write(folder, "Inner/Inner.cs", $"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"App, PublicKey={Convert.ToHexStringLower(publicKey)}\")]\n\ninternal static class Inner\n{{\n    internal const string Word = \"inner\";\n}}\n");
        TestFolders.Write(folder, "App/App.csproj", Signed(Project("App", "Exe", ["System"], "<Compile Include=\"Program.cs\" />", "<EmbeddedResource Include=\"Words.resx\" />", "<EmbeddedResource Include=\"Words.fr.resx\" />",
            $"<Reference Include=\"Vendor, Version=3.1.0.0, Culture=neutral, PublicKeyToken={token}\"><SpecificVersion>False</SpecificVersion><HintPath>..\\libs\\Vendor.dll</HintPath></Reference>",
            "<ProjectReference Include=\"..\\Inner\\Inner.csproj\" />"), own));
        foreach ((string file, string word) in ((string, string)[])[("Words.resx", "word"), ("Words.fr.resx", "mot")])
        {
            TestFolders.Write(folder, $"App/{file}", $"<root><resheader name=\"resmimetype\"><value>text/microsoft-resx</value></resheader><resheader name=\"version\"><value>2.0</value></resheader><resheader name=\"reader\"><value>System.Resources.ResXResourceReader, System.Windows.Forms</value></resheader><resheader name=\"writer\"><value>System.Resources.ResXResourceWriter, System.Windows.Forms</value></resheader><data name=\"Word\"><value>{word}</value></data></root>\n");
        }
        TestFolders.Write(folder, "App/Program.cs", "[assembly: System.Reflection.AssemblyVersion(\"2.5.0.0\")]\n\ninternal static class Program\n{\n    private static void Main()\n    {\n        System.Resources.ResourceManager words = new System.Resources.ResourceManager(\"App.Words\", typeof(Program).Assembly);\n"
            + "        System.Console.Write(Part.Name() + \" \" + Inner.Word + \" \" + words.GetString(\"Word\", new System.Globalization.CultureInfo(\"fr\")));\n    }\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Built("Vendor");
            Directory.CreateDirectory(Path.Combine(folder, "libs"));
            File.Move(Path.Combine(folder, "Vendor", "bin", "Debug", "Vendor.dll"), Path.Combine(folder, "libs", "Vendor.dll"));
            Directory.Delete(Path.Combine(folder, "Vendor"), recursive: true);
            Built("App");
            Built("Late");
            foreach (string made in (string[])["App/bin/Debug/App.exe", "App/bin/Debug/Inner.dll", "App/bin/Debug/Vendor.dll", "App/bin/Debug/fr/App.resources.dll"])
            {
                Assert.Equal((made, token, true), (made, NameOf(made).Token, NameOf(made).Signed));
            }
            Assert.Equal((token, false), NameOf("Late/bin/Debug/Late.dll"));
            if (OperatingSystem.IsWindows())
            {
                ChildResult ran = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.Command(Path.Combine(folder, "App", "bin", "Debug", "App.exe"), []), limit: Restore.Limit), "the signed program to run");
                Assert.Equal((0, "part inner mot"), (ran.ExitCode, ran.Output.Trim()));
            }
        }
        finally
        {
            window.Close();
        }

        void Built(string project)
        {
            BuildOutcome built = Ui.Await(window.Builds.BuildTestsAsync([Path.Combine(folder, project, project + ".csproj")], TestContext.Current.CancellationToken), $"the build of {project}", Within(3));
            Assert.True(built.Succeeded, $"{project} did not build: {string.Join('\n', built.Problems.Select(p => $"{p.Code} {p.Message}"))}\n{string.Join('\n', built.Output)}");
        }

        (string Token, bool Signed) NameOf(string made) => StrongNameOf(Path.Combine(folder, made));
    }

    /// <summary>A project whose strong name is a key in a certificate's file is built once the person gives the file's password, one of
    /// the SDK's by the same answer: asked for once, tried on the file, in no line of the build, and the key gone from the disk as the
    /// build ends. Canceled, nothing is built; a build with nobody to ask says why.</summary>
    [AvaloniaFact]
    public void A_project_signed_by_a_certificates_file_is_built_once_its_password_is_given()
    {
        using IDisposable hang = Limits.BeginHang();
        const string password = "Grüße 1|2", signed = "<SignAssembly>true</SignAssembly><AssemblyOriginatorKeyFile>..\\own.pfx</AssemblyOriginatorKeyFile>";
        string folder = PathNames.Canonical(TestFolders.Create("old-pfx-"));
        string token;
        using (RSA pair = RSA.Create(2048))
        {
            CertificateRequest asked = new("CN=Tests", pair, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using X509Certificate2 made = asked.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
            File.WriteAllBytes(Path.Combine(folder, "own.pfx"), made.Export(X509ContentType.Pfx, password));
            using RSACryptoServiceProvider key = new();
            key.ImportParameters(pair.ExportParameters(includePrivateParameters: true));
            token = Convert.ToHexStringLower([.. SHA1.HashData(StrongNameKey(key))[^8..].Reverse()]);
        }
        // On Windows a COM component's wrapper too, which a signed assembly takes only signed.
        string component = OperatingSystem.IsWindows() ? "<COMReference Include=\"Scripting\"><Guid>{420B2830-E718-11CF-893D-00A0C9054228}</Guid><VersionMajor>1</VersionMajor><VersionMinor>0</VersionMinor><Lcid>0</Lcid></COMReference>" : string.Empty;
        string old = TestFolders.Write(folder, "Old/Old.csproj", Project("Old", "Library", ["System"], "<Compile Include=\"Part.cs\" />", component).Replace("<OutputType>", signed + "<OutputType>", StringComparison.Ordinal));
        string sdks = TestFolders.Write(folder, "New/New.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>{TestProjects.Framework}</TargetFramework>{signed}</PropertyGroup></Project>\n");
        TestFolders.Write(folder, "Old/Part.cs", "public class Part\n{\n}\n");
        TestFolders.Write(folder, "New/Part.cs", "public class Part\n{\n}\n");
        // What a Passenger that ended as it built left, in a folder of a process that runs no more.
        string kept = UserTemporary.Own(UserTemporary.Of(Passenger.App.State.StateStore.DefaultRoot, UserTemporary.SigningKeys));
        string left = TestFolders.Write(kept, $"{int.MaxValue}/some/own.snk", "a key");
        string keys = Path.Combine(kept, Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects.Count == 2 && window.Projects.All(p => p.Evaluated is not null), "the projects read", Within(2));
            Task<BuildOutcome> building = Building(old);
            Asked().Close(null);
            BuildOutcome canceled = Ui.Await(building, "the build canceled");
            Assert.Equal((BuildStatus.NotStarted, LaunchWords.BuildPasswordNotGiven("own.pfx")), (canceled.Status, canceled.Message));

            building = Building(old);
            SigningPasswordDialog question = Asked();
            question.Password = "n0t-the-1";
            Ui.AwaitPumped(question.AcceptAsync(), "the password tried");
            Assert.True(question.IsVisible && question.Problem.Length > 0, "A wrong password was taken");
            question.Password = password;
            Ui.AwaitPumped(question.AcceptAsync(), "the password tried");
            BuildOutcome built = Done(building);
            string library = Path.Combine(folder, "Old", "bin", "Debug", "Old.dll");
            Assert.Equal((token, true), StrongNameOf(library));
            Assert.DoesNotContain(built.Output, line => line.Contains(password, StringComparison.Ordinal));
            // The folder its key lay in is this process's own, and holds nothing now; the project's holds no key either.
            Assert.True(Directory.Exists(keys), $"The key was never in {keys}, so nothing here says that it went");
            Ui.WaitFor(() => !Directory.EnumerateFileSystemEntries(keys).Any(), "the key gone as the build ended");
            Assert.False(File.Exists(left), "The key a Passenger left as it ended while it built stays");
            Assert.Empty(Directory.EnumerateFiles(folder, "*.snk", SearchOption.AllDirectories));
            Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(folder, "Old", "obj"), "*.txt", SearchOption.AllDirectories), file => File.ReadAllText(file).Contains(keys, StringComparison.OrdinalIgnoreCase));
            string compiler = $"csc /keyfile:{Path.Combine(keys, FileNames.Hash(folder, 16), "own.snk")}";
            Assert.DoesNotContain(keys, Passenger.App.Containers.ContainerSecrets.Masking()(compiler), StringComparison.Ordinal);
            if (OperatingSystem.IsWindows())
            {
                Assert.Equal((token, true), StrongNameOf(Path.Combine(folder, "Old", "bin", "Debug", "Interop.Scripting.dll")));
            }

            DateTime compiled = File.GetLastWriteTimeUtc(Path.Combine(folder, "Old", "obj", "Debug", "Old.dll"));
            Done(Building(old));
            Assert.Equal(compiled, File.GetLastWriteTimeUtc(Path.Combine(folder, "Old", "obj", "Debug", "Old.dll")));
            Done(Building(sdks));
            Assert.Equal((token, true), StrongNameOf(Path.Combine(folder, "New", "bin", "Debug", TestProjects.Framework, "New.dll")));

            // As a build of an agent's or a terminal of Passenger's own is, with no key given it.
            ChildResult unasked = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", old, "--no-incremental"], folder), limit: Restore.Limit), "a build with nobody to ask");
            Assert.True(!unasked.Succeeded && unasked.Output.Contains("PNF0020", StringComparison.Ordinal), $"A build with no password said:\n{unasked.Output}");

            // The folder closed as it builds, its key goes with the build it ends.
            string begun = Path.Combine(folder, "begun");
            TestFolders.Write(folder, "New/Directory.Build.targets", $"<Project>\n  <Target Name=\"Waits\" AfterTargets=\"Build\">\n    <WriteLinesToFile File=\"{begun}\" />\n"
                + $"    <Exec Command=\"{(OperatingSystem.IsWindows() ? "ping -n 300 127.0.0.1" : "sleep 300")}\" />\n  </Target>\n</Project>\n");
            Task<BuildOutcome> ended = Building(sdks);
            Ui.PumpUntil(() => File.Exists(begun) || ended.IsCompleted, "the build to reach its wait", Within(3));
            Assert.True(!ended.IsCompleted && Directory.EnumerateFileSystemEntries(keys).Any(), "The key is not there while the build runs");
        }
        finally
        {
            window.Close();
        }
        Ui.WaitFor(() => !Directory.EnumerateFileSystemEntries(keys).Any(), "the key gone with the build that the closed folder ended");

        Task<BuildOutcome> Building(string project) => window.Builds.BuildTestsAsync([project], TestContext.Current.CancellationToken);

        SigningPasswordDialog Asked()
        {
            // The build that asks is under way all along.
            Ui.PumpUntil(() => window.SigningQuestion is not null, "the certificate's password to be asked for", Within(2));
            return DialogButtonsTests.Check(window.SigningQuestion!);
        }

        BuildOutcome Done(Task<BuildOutcome> building)
        {
            BuildOutcome built = Ui.Await(building, "the build", Within(3));
            Assert.True(built.Succeeded, $"A project signed by a certificate's file did not build: {built.Message.English}\n{string.Join('\n', built.Output)}");
            return built;
        }
    }

    /// <summary>An assembly's public key token, and whether it was signed rather than given the key alone.</summary>
    private static (string Token, bool Signed) StrongNameOf(string made)
    {
        using PEReader image = new(File.OpenRead(made));
        MetadataReader reader = image.GetMetadataReader();
        byte[] held = reader.GetBlobBytes(reader.GetAssemblyDefinition().PublicKey);
        return (held.Length == 0 ? string.Empty : Convert.ToHexStringLower([.. SHA1.HashData(held)[^8..].Reverse()]), image.PEHeaders.CorHeader!.Flags.HasFlag(CorFlags.StrongNameSigned));
    }

    /// <summary>A key as a .snk file holds it, one for signing (CALG_RSA_SIGN) in the blob of Windows' own form.</summary>
    private static byte[] KeyFile(RSACryptoServiceProvider key, bool whole)
    {
        byte[] blob = key.ExportCspBlob(whole);
        BitConverter.GetBytes(0x2400).CopyTo(blob, 4);
        return blob;
    }

    /// <summary>A key's public half as a strong name holds it: its algorithms and its length, then its blob.</summary>
    private static byte[] StrongNameKey(RSACryptoServiceProvider key)
    {
        byte[] blob = KeyFile(key, whole: false);
        return [.. BitConverter.GetBytes(0x2400), .. BitConverter.GetBytes(0x8004), .. BitConverter.GetBytes(blob.Length), .. blob];
    }

    /// <summary>The names of the resources built into an assembly, sorted.</summary>
    private static string[] Resources(string assembly)
    {
        using PEReader image = new(File.OpenRead(assembly));
        MetadataReader reader = image.GetMetadataReader();
        return [.. reader.ManifestResources.Select(r => reader.GetString(reader.GetManifestResource(r).Name)).Order(StringComparer.Ordinal)];
    }

    /// <summary>An Entity Framework model with nothing in its three parts.</summary>
    private const string Model = """
        <edmx:Edmx Version="3.0" xmlns:edmx="http://schemas.microsoft.com/ado/2009/11/edmx">
          <edmx:Runtime>
            <edmx:StorageModels><Schema Namespace="M.Store" Alias="Self" Provider="System.Data.SqlClient" ProviderManifestToken="2008" xmlns="http://schemas.microsoft.com/ado/2009/11/edm/ssdl"><EntityContainer Name="S" /></Schema></edmx:StorageModels>
            <edmx:ConceptualModels><Schema Namespace="M" Alias="Self" xmlns="http://schemas.microsoft.com/ado/2009/11/edm"><EntityContainer Name="C" /></Schema></edmx:ConceptualModels>
            <edmx:Mappings><Mapping Space="C-S" xmlns="http://schemas.microsoft.com/ado/2009/11/mapping/cs"><EntityContainerMapping StorageEntityContainer="S" CdmEntityContainer="C" /></Mapping></edmx:Mappings>
          </edmx:Runtime>
        </edmx:Edmx>

        """;

    /// <summary>A project file as Visual Studio wrote it for .NET Framework 4.8.</summary>
    internal static string Project(string name, string output, string[] references, params string[] items) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Project ToolsVersion="15.0" DefaultTargets="Build" {Legacy}>
          <Import Project="$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props" Condition="Exists('$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props')" />
          <PropertyGroup>
            <Configuration Condition=" '$(Configuration)' == '' ">Debug</Configuration>
            <Platform Condition=" '$(Platform)' == '' ">AnyCPU</Platform>
            <OutputType>{output}</OutputType>
            <RootNamespace>{name}</RootNamespace>
            <AssemblyName>{name}</AssemblyName>
            <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>
          </PropertyGroup>
          <PropertyGroup Condition=" '$(Configuration)|$(Platform)' == 'Debug|AnyCPU' ">
            <DebugSymbols>true</DebugSymbols>
            <DebugType>full</DebugType>
            <OutputPath>bin\Debug\</OutputPath>
          </PropertyGroup>
          <ItemGroup>
            {string.Concat(references.Select(r => $"<Reference Include=\"{r}\" />"))}
          </ItemGroup>
          <ItemGroup>
            {string.Join("\n    ", items)}
          </ItemGroup>
          <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets" />
        </Project>

        """;
}
