using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.App.Unity;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A Unity project and Passenger's package in its Unity Editor, stood in for here as the package speaks its link (no
/// Unity needed): Install Passenger's Unity Package writes the package into the project's Packages folder; the editor links
/// to the window, which then plays, pauses and stops it from the actions and from the toolbar's Unity Editor configuration,
/// shows its console in the Run window once it played it and whenever asked, refuses to profile that configuration, builds
/// and runs the project's player through it, runs the project's tests in it, and opens a script the editor asks it to at
/// its line.</summary>
public sealed class UnityEditorLinkTests
{
    [AvaloniaFact]
    public void The_Unity_Editor_linked_through_Passengers_package_plays_pauses_and_stops_from_here_and_opens_its_scripts_here()
    {
        string project = PathNames.Canonical(TestFolders.Create("unity-link-"));
        Directory.CreateDirectory(Path.Combine(project, UnityProject.Assets, "Scripts"));
        Directory.CreateDirectory(Path.Combine(project, UnityProject.Packages));
        TestFolders.Write(project, UnityProject.VersionFile, "m_EditorVersion: 7000.0.0a22\n");
        TestFolders.Write(project, "Assets/Scripts/Mover.cs", "using UnityEngine;\n\npublic class Mover : MonoBehaviour\n{\n    private void Update()\n    {\n    }\n}\n");
        // A test assembly of the editor's as Unity's Visual Studio Editor package writes its project.
        TestFolders.Write(project, "Assets/Tests/Probe.Tests.asmdef", """{ "name": "Probe.Tests", "precompiledReferences": ["nunit.framework.dll"], "includePlatforms": ["Editor"] }""");
        TestFolders.Write(project, "Assets/Tests/MoverTests.cs",
            "using NUnit.Framework;\n\npublic class MoverTests\n{\n    [Test]\n    public void Moves()\n    {\n    }\n\n    [Test]\n    public void Stops()\n    {\n    }\n}\n");
        TestFolders.Write(project, "Probe.Tests.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <ProjectCapability Include="Unity" />
              </ItemGroup>
              <PropertyGroup>
                <TargetFramework>netstandard2.1</TargetFramework>
                <EnableDefaultItems>false</EnableDefaultItems>
                <DefineConstants>UNITY_EDITOR;UNITY_EDITOR_ONLY_COMPILATION</DefineConstants>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="Assets/Tests/MoverTests.cs" />
                <None Include="Assets/Tests/Probe.Tests.asmdef" />
              </ItemGroup>
            </Project>
            """);
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = TestFolders.Create("unity-link-state-"), Autosaves = false, StartsLanguageServer = false };
        window.Show();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.KeepLayout();
        window.OpenFolder(project);
        Ui.Settle();
        try
        {
            Ui.WaitFor(() => window.Session.Workspace?.Unity is { } unity && PathNames.Same(unity, project),
                () => $"the folder to be read as a Unity project ({window.Session.Workspace?.Unity ?? "none"}): {Ui.Said(window)}");
            Assert.Null(window.Actions.Run(AppActions.UnityPackage)?.Shown);
            string package = UnityPackage.FolderIn(project);
            Ui.WaitFor(() => UnityPackageFiles.Carried.All(f => File.Exists(Path.Combine(package, f.Name))),
                () => $"Install Passenger's Unity Package to write every file it carries into {package}: {Ui.Said(window)}");
            Assert.Contains("PassengerCodeEditor", File.ReadAllText(Path.Combine(package, "Editor", "PassengerCodeEditor.cs")), StringComparison.Ordinal);

            Ui.WaitFor(() => StandIn.ListingOf(project) is not null, () => $"the window to list itself for the Unity project's editors: {Ui.Said(window)}");
            using StandIn editor = Ui.Await(Waiting.Apart(() => StandIn.ConnectAsync(StandIn.ListingOf(project)!.Value, project)), "the Unity Editor's package to link");
            Ui.WaitFor(() => window.UnityEditorsLinked == 1, () => $"the Unity Editor to be taken: {Ui.Said(window)}");

            Assert.Null(window.Actions.Run(AppActions.UnityPause)?.Shown);
            Ui.WaitFor(() => editor.Asked.Contains("pause"), () => $"Pause in Unity Editor to reach the editor; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");

            string configuration = $"{Path.GetFileName(project)}: {App.Run.RunConfiguration.UnityEditorName}";
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == configuration),
                () => $"the Unity Editor configuration to be made; there are {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            Assert.True(window.SelectConfiguration(configuration));
            Assert.Equal(Refusals.UnityEditorProfiled(configuration).Shown, window.Actions.WhyNot(AppActions.Profile, window.Actions.Context())?.Shown);
            Assert.Null(window.Actions.Run(AppActions.RunProgram)?.Shown);
            Ui.WaitFor(() => editor.Asked.Contains("play") && window.Actions.WhyNot(AppActions.Stop, window.Actions.Context()) is null,
                () => $"Run of {configuration} to play the editor and Stop to stop it; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");
            Ui.Await(Waiting.Apart(() => editor.TellAsync("log", new JsonObject { ["type"] = "Error", ["message"] = "Mover broke", ["stack"] = "Mover.Update () (at Assets/Scripts/Mover.cs:6)\n" })),
                "the editor to tell its console's error");
            Ui.WaitFor(() => Output(window).Contains("Mover broke\nMover.Update () (at Assets/Scripts/Mover.cs:6)", StringComparison.Ordinal),
                () => $"the editor's console error to show in the Run window with its stack: {Output(window)}");
            Assert.Null(window.Actions.Run(AppActions.Stop)?.Shown);
            Ui.WaitFor(() => editor.Asked.Contains("stop"), () => $"Stop to stop the editor's Play; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");

            // The editor's console in the Run window whenever asked: its last messages, then each as it comes.
            editor.Results["console"] = () => new JsonObject { ["messages"] = new JsonArray(new JsonObject { ["type"] = "Log", ["message"] = "Mover woke" }) };
            Assert.Null(window.Actions.Run(AppActions.UnityConsole)?.Shown);
            Ui.WaitFor(() => Output(window).Contains("Mover woke", StringComparison.Ordinal),
                () => $"Show Unity Editor Console to show the editor's last messages in the Run window: {Output(window)}: {Ui.Said(window)}");
            Ui.Await(Waiting.Apart(() => editor.TellAsync("log", new JsonObject { ["type"] = "Warning", ["message"] = "Mover slowed" })), "the editor to tell its console's warning");
            Ui.WaitFor(() => Output(window).Contains("Mover slowed", StringComparison.Ordinal), () => $"the editor's next message to follow in the Run window: {Output(window)}");

            // Its player built by the editor, then run with its log in the Run window.
            string player = Player(project);
            editor.Results["buildPlayer"] = () => new JsonObject { ["program"] = player, ["backend"] = "CoreCLR" };
            string players = $"{Path.GetFileName(project)}: {App.Run.RunConfiguration.UnityPlayerName}";
            Assert.True(window.SelectConfiguration(players), $"no {players} among {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            Assert.Null(window.Actions.Run(AppActions.RunProgram)?.Shown);
            Ui.WaitFor(() => Output(window).Contains("player ran: -logFile -", StringComparison.Ordinal),
                () => $"Run of {players} to build the player in the editor and run it, its log to its output; the editor heard {string.Join(", ", editor.Asked)}: "
                    + $"{Output(window)}: {window.BottomPanel.Build.Document.Snapshot}: {Ui.Said(window)}");
            Assert.True(editor.Params.TryGetValue("buildPlayer", out JsonElement asked) && JsonMembers.Text(asked, "output") is { } output
                && PathNames.IsUnder(output, Path.Combine(project, UnityPlayers.Folder)), $"The player was not asked into {UnityPlayers.Folder}");
            Assert.Contains(BuildWords.UnityPlayerBuilt(Path.GetFileName(project), player).Shown, window.BottomPanel.Build.Document.Snapshot.ToString(), StringComparison.Ordinal);

            // The project's tests, found from its code, run by the editor: each case's end lands on its test.
            editor.Told["runTests"] = asked => [
                ("testFinished", new JsonObject { ["name"] = "MoverTests.Moves", ["status"] = "Passed", ["duration"] = 0.01 }),
                ("testFinished", new JsonObject { ["name"] = "MoverTests.Stops", ["status"] = "Failed", ["message"] = "Mover did not stop", ["stack"] = "at MoverTests.Stops () [0x0] in Assets/Tests/MoverTests.cs:12" }),
                ("runFinished", new JsonObject { ["status"] = "Failed" })];
            Ui.WaitFor(() => window.Tests.Tree.Methods.Count(m => m.FullName?.StartsWith("MoverTests.", StringComparison.Ordinal) == true) == 2,
                () => $"the Unity tests to be found from the code: {string.Join(", ", window.Tests.Tree.Methods.Select(m => m.FullName))}; {window.Tests.Tree.EmptyText}", TimeSpan.FromMinutes(2));
            Assert.True(window.Perform(AppActions.RunAllTests));
            Ui.WaitFor(() => !window.Tests.IsBusy && window.Tests.Tree.Methods.FirstOrDefault(m => m.FullName == "MoverTests.Stops")?.State == Passenger.App.Testing.TestState.Failed,
                () => $"the run to tell each test as the editor told it ({window.BottomPanel.Tests.Status}; heard {string.Join(", ", editor.Asked)}): {Ui.Said(window)}", TimeSpan.FromMinutes(2));
            Assert.True(window.Tests.Tree.Methods.First(m => m.FullName == "MoverTests.Moves").State == Passenger.App.Testing.TestState.Passed, "The passing Unity test was not told passed");
            Assert.Contains("Mover did not stop", window.Tests.Tree.Methods.First(m => m.FullName == "MoverTests.Stops").Details, StringComparison.Ordinal);
            Assert.True(editor.Params.TryGetValue("runTests", out JsonElement run) && JsonMembers.Text(run, "mode") == "EditMode"
                && JsonMembers.Texts(run, "names").Order(StringComparer.Ordinal).SequenceEqual(["MoverTests.Moves", "MoverTests.Stops"]),
                $"The editor was asked {run}, not both tests by name in Edit Mode");

            // A player on IL2CPP, which no .NET debugger reaches, is refused to Debug, saying why.
            editor.Results["buildPlayer"] = () => new JsonObject { ["program"] = player, ["backend"] = "IL2CPP" };
            Assert.Null(window.Actions.Run(AppActions.Debug)?.Shown);
            Ui.WaitFor(() => Ui.Said(window).Contains(Refusals.UnityPlayerUndebuggable(players, "IL2CPP").Shown, StringComparison.Ordinal),
                () => $"Debug of an IL2CPP player to be refused, saying why: {Ui.Said(window)}");

            string mover = Path.Combine(project, "Assets", "Scripts", "Mover.cs");
            JsonElement? taken = Ui.Await(Waiting.Apart(() => editor.AskAsync("open", new JsonObject { ["file"] = mover, ["line"] = 5, ["column"] = 18 })),
                "the window to answer the editor's open");
            Assert.True(taken is { ValueKind: JsonValueKind.Object }, "The window refused the editor's open of a script");
            Ui.WaitFor(() => window.EditorArea.Active?.Path is { } shown && PathNames.Same(shown, mover) && window.EditorArea.CodeEditor.CaretPosition.Line == 4,
                () => $"Mover.cs to show at line 5, as the editor asked; {window.EditorArea.Active?.Path} shows at line {window.EditorArea.CodeEditor.CaretPosition.Line + 1}");
        }
        finally
        {
            window.Close();
        }
    }

    private static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

    /// <summary>A stand-in for the project's player, which says the arguments it was run with.</summary>
    private static string Player(string project)
    {
        if (OperatingSystem.IsWindows())
        {
            return TestFolders.Write(project, "StandIn/player.cmd", "@echo player ran: %*\r\n");
        }
        string script = TestFolders.Write(project, "StandIn/player.sh", "#!/bin/sh\necho \"player ran: $*\"\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return script;
    }

    /// <summary>Passenger's package in one Unity Editor as the window hears it: linked by the listing naming its project, its
    /// secret and hello said, every request of Passenger's recorded and answered, and its own asked.</summary>
    private sealed class StandIn : IDisposable
    {
        private readonly TcpClient client;
        private readonly StreamReader reader;
        private readonly StreamWriter writer;
        private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement?>> answers = new();
        private readonly Task reading;
        private int asked = 100;

        private StandIn(TcpClient client)
        {
            this.client = client;
            NetworkStream stream = client.GetStream();
            reader = new StreamReader(stream, Encoding.UTF8, false, 4096, leaveOpen: true);
            writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen: true) { NewLine = "\n", AutoFlush = true };
            reading = Waiting.Apart(ReadAsync);
        }

        /// <summary>The methods Passenger asked, in turn.</summary>
        public ConcurrentQueue<string> Asked { get; } = new();

        /// <summary>What Passenger last asked each method with.</summary>
        public ConcurrentDictionary<string, JsonElement> Params { get; } = new();

        /// <summary>The result each method is answered with, an empty object by default.</summary>
        public ConcurrentDictionary<string, Func<JsonObject>> Results { get; } = new();

        /// <summary>What the editor tells after answering a method, in turn, given what it was asked.</summary>
        public ConcurrentDictionary<string, Func<JsonElement, IReadOnlyList<(string Method, JsonObject Params)>>> Told { get; } = new();

        /// <summary>The listing this process wrote naming the project among its folders; null before there is one.</summary>
        public static JsonElement? ListingOf(string project)
        {
            string listings = Path.Combine(StateStore.DefaultRoot, "unity-editors");
            if (!Directory.Exists(listings))
            {
                return null;
            }
            foreach (string file in Directory.EnumerateFiles(listings, "*.json"))
            {
                using JsonDocument read = JsonDocument.Parse(File.ReadAllText(file));
                if (JsonMembers.Number(read.RootElement, "process") == Environment.ProcessId
                    && JsonMembers.Texts(read.RootElement, "folders").Any(f => PathNames.Same(f, project)))
                {
                    return read.RootElement.Clone();
                }
            }
            return null;
        }

        public static async Task<StandIn> ConnectAsync(JsonElement listing, string project)
        {
            TcpClient connected = new();
            await connected.ConnectAsync(System.Net.IPAddress.Loopback, JsonMembers.Number(listing, "port") ?? 0);
            NetworkStream stream = connected.GetStream();
            await stream.WriteAsync(Encoding.UTF8.GetBytes(JsonMembers.Text(listing, "token") + "\n"));
            List<byte> reply = [];
            for (int next = stream.ReadByte(); next is not ('\n' or -1); next = stream.ReadByte())
            {
                reply.Add((byte)next);
            }
            Assert.Equal(JsonMembers.Text(listing, "reply"), Encoding.UTF8.GetString([.. reply]));
            StandIn standIn = new(connected);
            JsonElement? hello = await standIn.AskAsync("hello", new JsonObject
            {
                ["folder"] = project,
                ["editor"] = 1,
                ["unity"] = "7000.0.0a22",
                ["package"] = 1,
                ["playing"] = false,
                ["paused"] = false,
            });
            Assert.True(hello is not null, $"The window refused the Unity Editor's hello for {project}");
            return standIn;
        }

        /// <summary>Tells the window what needs no answer.</summary>
        public Task TellAsync(string method, JsonObject parameters) => writer.WriteLineAsync(new JsonObject { ["method"] = method, ["params"] = parameters }.ToJsonString());

        /// <summary>Asks the window: its answer's result, or null where it refused or went.</summary>
        public async Task<JsonElement?> AskAsync(string method, JsonObject parameters)
        {
            int id = Interlocked.Increment(ref asked);
            TaskCompletionSource<JsonElement?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            answers[id] = answer;
            await writer.WriteLineAsync(new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters }.ToJsonString());
            return await answer.Task;
        }

        private async Task ReadAsync()
        {
            try
            {
                while (await reader.ReadLineAsync() is { } line)
                {
                    using JsonDocument read = JsonDocument.Parse(line);
                    JsonElement message = read.RootElement;
                    int? id = JsonMembers.Number(message, "id");
                    if (JsonMembers.Text(message, "method") is { } method)
                    {
                        Params[method] = JsonMembers.Object(message, "params")?.Clone() ?? default;
                        Asked.Enqueue(method);
                        JsonObject result = Results.TryGetValue(method, out Func<JsonObject>? made) ? made() : new JsonObject();
                        await writer.WriteLineAsync(new JsonObject { ["id"] = id, ["result"] = result }.ToJsonString());
                        foreach ((string told, JsonObject parameters) in Told.TryGetValue(method, out Func<JsonElement, IReadOnlyList<(string Method, JsonObject Params)>>? after) ? after(Params[method]) : [])
                        {
                            await TellAsync(told, parameters);
                        }
                    }
                    else if (id is int answered && answers.TryRemove(answered, out TaskCompletionSource<JsonElement?>? waiting))
                    {
                        waiting.TrySetResult(JsonMembers.Object(message, "result")?.Clone());
                    }
                }
            }
            catch (Exception ended) when (ended is IOException or ObjectDisposedException)
            {
                // The window let go of the link.
            }
            finally
            {
                foreach (TaskCompletionSource<JsonElement?> waiting in answers.Values)
                {
                    waiting.TrySetResult(null);
                }
            }
        }

        public void Dispose()
        {
            client.Dispose();
            reader.Dispose();
            writer.Dispose();
            Ui.Await(reading, "the stand-in's reading to end with its link");
        }
    }
}
