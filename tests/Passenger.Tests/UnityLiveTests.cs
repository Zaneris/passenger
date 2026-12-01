using System.Diagnostics;
using System.Globalization;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Unity;
using Passenger.Core;
using Passenger.Workspace;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>The Unity 7 editor installed here, in batch mode on a project of the test's own, linked to a window through
/// Passenger's package: Debug in Unity Editor switching its code to Debug and stopping at a breakpoint with its locals, the
/// Live Visual Tree showing the scene it plays with a GameObject's properties and setting one typed there, an agent's key
/// and click reaching the game and its picture drawn, and Apply Hot Reload Changes taking a line added as it plays, a
/// breakpoint on that line bound and hit. Skips where no Unity 7 is installed. Unity imports the project first, a minute or
/// more, reading its licence as the person's editor does. Its preferences folder, caches and application support go to a
/// home of the test's (<see cref="FixedHome"/>); its preferences domains can't (macOS keeps them by the user whatever the
/// home), so the project names a company and product of its own, one domain every run reuses.</summary>
[Collection(Alone.Name)]
public sealed class UnityLiveTests
{
    private const string Mover = """
        using UnityEngine;

        public class Mover : MonoBehaviour
        {
            public int Frames;

            private void Update()
            {
                Frames++;
                int doubled = Frames * 2;
            }
        }
        """;

    /// <summary>Counts the space bar's presses and the mouse's left clicks the game reads through the Input System.</summary>
    private const string Player = """
        using UnityEngine;
        using UnityEngine.InputSystem;

        public class Player : MonoBehaviour
        {
            public int Presses;
            public int Clicks;

            private void Update()
            {
                if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
                {
                    Presses++;
                }
                if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                {
                    Clicks++;
                }
            }
        }
        """;

    /// <summary>Keeps the editor up until the stop file is there or the time passes, and opens a scene holding a Mover, a
    /// Player and a camera, which the Universal Render Pipeline draws.</summary>
    private const string Keep = """
        using System;
        using System.IO;
        using Unity.Scripting.LifecycleManagement;
        using UnityEditor;
        using UnityEditor.SceneManagement;
        using UnityEngine;
        using UnityEngine.Rendering;
        using UnityEngine.Rendering.Universal;

        public static partial class LiveKeep
        {
            [OnCodeInitializing]
            private static void Keep()
            {
                string stop = Environment.GetEnvironmentVariable("LIVE_KEEP_STOP") ?? "";
                long until = long.TryParse(Environment.GetEnvironmentVariable("LIVE_KEEP_UNTIL"), out long given) ? given : 0;
                if (stop.Length > 0)
                {
                    EditorApplication.update += () =>
                    {
                        if (File.Exists(stop) || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > until)
                        {
                            EditorApplication.Exit(0);
                        }
                    };
                }
            }

            public static void Open()
            {
                const string path = "Assets/Scenes/Main.unity";
                if (File.Exists(path))
                {
                    EditorSceneManager.OpenScene(path);
                    return;
                }
                Directory.CreateDirectory("Assets/Scenes");
                UniversalRendererData renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, "Assets/Renderer.asset");
                UniversalRenderPipelineAsset pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, "Assets/Pipeline.asset");
                GraphicsSettings.defaultRenderPipeline = pipeline;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("Mover").AddComponent<Mover>();
                new GameObject("Player").AddComponent<Player>();
                GameObject camera = new GameObject("Main Camera") { tag = "MainCamera" };
                camera.AddComponent<Camera>().transform.position = new Vector3(0, 0, -5);
                GameObject.CreatePrimitive(PrimitiveType.Cube);
                EditorSceneManager.SaveScene(scene, path);
            }
        }
        """;

    /// <summary>The home CoreFoundation gives the editor in place of the person's, which its folders under Library follow.</summary>
    private const string FixedHome = "CFFIXED_USER_HOME";

    /// <summary>The company and product the project names, which Unity keeps its preferences domain by (unity.Passenger.UnityLiveTests on macOS).</summary>
    private const string Settings = """
        %YAML 1.1
        %TAG !u! tag:unity3d.com,2011:
        --- !u!129 &1
        PlayerSettings:
          companyName: Passenger
          productName: UnityLiveTests
          activeInputHandler: 1
        """;

    [AvaloniaFact]
    public void The_Unity_Editor_debugged_from_here_shows_its_scene_and_reloads_an_edit_with_its_breakpoint_bound()
    {
        UnityEditor? unity = UnityEditors.Installed().FirstOrDefault(e => e.Version.StartsWith("7000.", StringComparison.Ordinal));
        if (unity is null)
        {
            Assert.Skip($"No Unity 7 editor is installed in {string.Join(" or ", UnityEditors.Folders)}");
        }
        string project = PathNames.Canonical(TestFolders.Create("unity-live-"));
        TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {unity.Version}\n");
        TestFolders.Write(project, "ProjectSettings/ProjectSettings.asset", Settings + "\n");
        TestFolders.Write(project, "Packages/manifest.json", """{ "dependencies": { "com.unity.ide.visualstudio": "2.0.29", "com.unity.inputsystem": "7.0.0", "com.unity.render-pipelines.universal": "17.7.0" } }""");
        foreach ((string file, string text) in UnityPackageFiles.Carried)
        {
            TestFolders.Write(UnityPackage.FolderIn(project), file, text);
        }
        string mover = TestFolders.Write(project, "Assets/Scripts/Mover.cs", Mover + "\n");
        TestFolders.Write(project, "Assets/Scripts/Player.cs", Player + "\n");
        TestFolders.Write(project, "Assets/Editor/LiveKeep.cs", Keep + "\n");
        string stopping = TestFolders.Create("unity-live-stop-");
        string stop = Path.Combine(stopping, "stop");
        string name = Path.GetFileName(project);

        MainWindow window = new() { Width = 1400, Height = 900, StateFolder = TestFolders.Create("unity-live-state-"), Autosaves = false };
        window.Show();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.KeepLayout();
        window.OpenFolder(project);
        Ui.Settle();
        string log = Path.Combine(project, "Logs", "live.log");
        ProcessStartInfo start = ChildProcesses.Command(unity.Executable, ["-batchmode", UnityPrograms.ProjectFlag, project, "-executeMethod", "LiveKeep.Open", "-logFile", log], project);
        start.Environment[FixedHome] = TestFolders.Create("unity-live-home-");
        start.Environment["LIVE_KEEP_STOP"] = stop;
        start.Environment["LIVE_KEEP_UNTIL"] = DateTimeOffset.UtcNow.AddMinutes(40).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        using Process editor = Ui.Await(ChildProcesses.StartAsync(start), "the Unity Editor to start");
        try
        {
            Ui.WaitFor(() => window.UnityEditorsLinked == 1 || !DotnetProcesses.Runs(editor), () => $"the Unity Editor to import the project and link: {Ui.Said(window)}", TimeSpan.FromMinutes(10));
            Assert.True(window.UnityEditorsLinked == 1, $"The Unity Editor quit before it linked: {string.Join('\n', File.ReadLines(log).Where(l => l.Contains("error", StringComparison.Ordinal)).Distinct().Take(5))}");

            // Debug in Unity Editor: the code compiled for debugging, the debugger attached, the editor played, the breakpoint hit.
            window.Debugger.Breakpoints.Toggle(mover, 9);
            Assert.True(window.SelectConfiguration($"{name}: {App.Run.RunConfiguration.UnityEditorName}"));
            Ui.Launched(window, window.DebugAsync(), "Debug in Unity Editor", TimeSpan.FromMinutes(8));
            Ui.WaitFor(() => window.Debugger.Stop is { Top.Line: 10 }, () => $"the editor to stop at Mover.cs:10: {window.Debugger.Stop?.Top?.Line} {Ui.Said(window)}", TimeSpan.FromMinutes(3));
            Assert.Equal("1", Evaluate(window, "Frames"));
            window.Debugger.Breakpoints.Toggle(mover, 9);
            Assert.Null(window.Actions.Run(App.AppActions.Resume)?.Shown);

            // The scene it plays in the Live Visual Tree, the Mover's properties read from it.
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Mover"),
                () => $"the Live Visual Tree to show the scene the editor plays: {string.Join(", ", window.LiveTree.Rows.Select(r => r.Element.Name))}; {window.LiveTree.StatusLine}", TimeSpan.FromMinutes(1));
            window.LiveTree.Tree.SelectedItem = window.LiveTree.Rows.First(r => r.Element.Name == "Mover");
            Ui.WaitFor(() => window.LiveTree.PropertyRows.Any(p => p.Name == "Frames"),
                () => $"the Mover's Frames to show: {string.Join(", ", window.LiveTree.PropertyRows.Select(p => p.Name))}", TimeSpan.FromMinutes(1));
            // Frames typed there, set in the playing editor through its SerializedObject, which counts on from it.
            App.LiveTree.LiveTreeView tree = window.LiveTree;
            tree.PropertyList.SelectedItem = tree.PropertyRows.First(p => p.Name == "Frames");
            tree.Edit(tree.PropertyRows.First(p => p.Name == "Frames"));
            Ui.WaitFor(() => tree.Editing is { IsVisible: true }, "the Frames' value to become a box to type in");
            tree.Editing!.Focus();
            tree.Editing.SelectAll();
            window.KeyTextInput("100000");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => tree.PropertyRows.Any(p => p.Name == "Frames" && int.TryParse(p.Value, CultureInfo.InvariantCulture, out int now) && now >= 100000),
                () => $"the editor to take Frames as typed: {string.Join(", ", tree.PropertyRows.Select(p => $"{p.Name}={p.Value}"))}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));

            // An agent's key and click reaching the game through the Input System, and the Game view as its camera draws it.
            PassengerTools tools = new(window);
            string pressed = Ui.Await(tools.AppKey("Space"), "app_key's Space to reach the game", TimeSpan.FromMinutes(1));
            string clicked = Ui.Await(tools.AppClick(x: 10, y: 10), "app_click to reach the game", TimeSpan.FromMinutes(1));
            AppElementDetails player = (AppElementDetails)Ui.Await(tools.AppDetails("#Player"), "app_details of the Player", TimeSpan.FromMinutes(1));
            Assert.True(player.Properties.Any(p => p.Name == "Presses" && p.Value == "1") && player.Properties.Any(p => p.Name == "Clicks" && p.Value == "1"),
                $"The game did not read the key and the click given it once each ({pressed}; {clicked}): {string.Join(", ", player.Properties.Select(p => $"{p.Name}={p.Value}"))}");
            CallToolResult picture = Ui.Await(tools.AppScreenshot(), "app_screenshot of the Game view", TimeSpan.FromMinutes(1));
            using (SKBitmap drawn = SKBitmap.Decode(Assert.Single(picture.Content.OfType<ImageContentBlock>()).DecodedData.ToArray()))
            {
                Assert.True(drawn.Width > 0 && drawn.Pixels.Distinct().Skip(1).Any(), $"The Game view's picture is {drawn.Width}x{drawn.Height} of one colour, which its camera drew nothing of");
            }

            // A line added as it plays, taken by Unity's own reload, its breakpoint bound in the code loaded and hit.
            TestFolders.Write(project, "Assets/Scripts/Mover.cs", Mover.Replace("        Frames++;\n", "        Frames++;\n        int tripled = Frames * 3;\n", StringComparison.Ordinal) + "\n");
            Assert.Null(window.Actions.Run(App.AppActions.ApplyHotReloadChanges)?.Shown);
            Ui.WaitFor(() => Ui.Said(window).Contains(UnityWording.Reloaded(name).Shown, StringComparison.Ordinal),
                () => $"Unity to compile the edit and load it again: {Ui.Said(window)}", TimeSpan.FromMinutes(5));
            window.Debugger.Breakpoints.Toggle(mover, 9);
            Ui.WaitFor(() => window.Debugger.Stop is { Top.Line: 10 }, () => $"the editor to stop at the added line: {window.Debugger.Stop?.Top?.Line} {Ui.Said(window)}", TimeSpan.FromMinutes(3));
            Assert.Equal("0", Evaluate(window, "tripled"));
            window.Debugger.Breakpoints.Toggle(mover, 9);
            Ui.Run(window, App.AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the editor's debugging to end", TimeSpan.FromMinutes(1));
            Assert.True(DotnetProcesses.Runs(editor), "Stop ended the Unity Editor, where it lets the editor go on");
        }
        finally
        {
            TestFolders.Write(stopping, "stop", "stop");
            if (!Ui.Await(Waiting.Within(editor.WaitForExitAsync(), TimeSpan.FromMinutes(2)), "the Unity Editor to quit"))
            {
                ChildProcesses.Kill(editor);
            }
            window.Close();
        }
        Assert.True(File.ReadAllText(Path.Combine(project, "ProjectSettings", "ProjectSettings.asset")).Contains("productName: UnityLiveTests", StringComparison.Ordinal),
            "Unity took the project's settings for a product of its own, so its preferences domain is named for the folder, one more each run");
    }

    private static string Evaluate(MainWindow window, string expression) =>
        Ui.Await(window.Debugger.Session!.EvaluateAsync(expression, window.BottomPanel.Debug.Frames[0].Id, Dap.EvaluateContexts.Watch), expression).Result;
}
