using System.Diagnostics;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Settings;
using Passenger.App.Templates;
using Passenger.App.Unity;
using Passenger.Core;
using Passenger.Workspace;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>The Unity 7 editor installed here, in batch mode on a project of the test's own, linked to a window through
/// Passenger's package: Debug in Unity Editor stopping at a breakpoint with its locals and at one in a package's source, the
/// Live Visual Tree showing the scene it plays with a GameObject's properties set there, its loop paused, stepped and muted
/// from here, an agent's key and click reaching the game, a GameObject picked there selected in the editor's Hierarchy too,
/// and Apply Hot Reload Changes taking a line added as it plays, Unity's MSBuild compilation off; with it on, its tests run
/// from here and a breakpoint hit; a project New Solution has it make, its new scripts compiled and played; and values set
/// as it plays with typed editors kept in the saved scene, its counters charted. Skips where no Unity 7 is installed. Unity
/// imports the project first, a minute or more, reading its licence as the person's editor does. Its preferences, caches and
/// application support go to a home of the test's (<see cref="FixedHome"/>); its preferences domains can't (macOS keeps
/// them by the user whatever the home), so the project names a company and product of its own, one domain every run reuses.</summary>
[Collection(ProcessAlone.Name)]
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

    /// <summary>Keeps the editor up until the stop file is there or the time passes, writes the name of the GameObject its
    /// Hierarchy selects to the selection file as the selection changes, and once its code is up asks Passenger's External
    /// Script Editor to write the project's solution and projects, as the editor asks the one a person chose.</summary>
    private const string Keep = """
        using System;
        using System.IO;
        using System.Linq;
        using Unity.CodeEditor;
        using Unity.Scripting.LifecycleManagement;
        using UnityEditor;

        public static partial class LiveKeep
        {
            [OnCodeInitializing]
            private static void Keep()
            {
                string stop = Environment.GetEnvironmentVariable("LIVE_KEEP_STOP") ?? "";
                long until = long.TryParse(Environment.GetEnvironmentVariable("LIVE_KEEP_UNTIL"), out long given) ? given : 0;
                if (stop.Length > 0)
                {
                    if (!SessionState.GetBool("LiveKeep.Synced", false))
                    {
                        SessionState.SetBool("LiveKeep.Synced", true);
                        EditorApplication.delayCall += () =>
                        {
                            foreach (Type passenger in TypeCache.GetTypesDerivedFrom<IExternalCodeEditor>().Where(t => t.FullName == "Passenger.Unity.PassengerCodeEditor"))
                            {
                                ((IExternalCodeEditor)Activator.CreateInstance(passenger)).SyncAll();
                            }
                        };
                    }
                    string selected = Path.Combine(Path.GetDirectoryName(stop), "selected");
                    string written = null;
                    EditorApplication.update += () =>
                    {
                        if (File.Exists(stop) || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > until)
                        {
                            EditorApplication.Exit(0);
                        }
                        string now = Selection.activeGameObject != null ? Selection.activeGameObject.name : "";
                        if (now != written)
                        {
                            written = now;
                            File.WriteAllText(selected, now);
                        }
                    };
                }
            }
        }
        """;

    /// <summary>Calls the Visual Studio Editor package's GeneratorFactory.GetInstance every half second, a package's code
    /// the editor runs, which Unity compiles with its paths named from the project.</summary>
    private const string CallsPackage = """
        using System;
        using System.Reflection;
        using Unity.Scripting.LifecycleManagement;
        using UnityEditor;

        public static partial class LivePackage
        {
            [OnCodeInitializing]
            private static void Call()
            {
                double next = 0;
                EditorApplication.update += () =>
                {
                    if (EditorApplication.timeSinceStartup < next)
                    {
                        return;
                    }
                    next = EditorApplication.timeSinceStartup + 0.5;
                    MethodInfo instance = Type.GetType("Microsoft.Unity.VisualStudio.Editor.GeneratorFactory, Unity.VisualStudio.Editor")
                        ?.GetMethod("GetInstance", BindingFlags.Public | BindingFlags.Static);
                    instance?.Invoke(null, new[] { Enum.ToObject(instance.GetParameters()[0].ParameterType, 1) });
                };
            }
        }
        """;

    /// <summary>Presses the mouse's left button at the scene's middle, moves it and lets go each time the press file comes beside
    /// the stop file, as events of the mouse's own, the way the Input System hands on what a person does; the game takes them though no
    /// Game view has the focus.</summary>
    private const string Presses = """
        using System;
        using System.IO;
        using Unity.Scripting.LifecycleManagement;
        using UnityEditor;
        using UnityEngine;
        using UnityEngine.InputSystem;
        using UnityEngine.InputSystem.LowLevel;

        public static partial class LivePress
        {
            [OnCodeInitializing]
            private static void Follow()
            {
                string stop = Environment.GetEnvironmentVariable("LIVE_KEEP_STOP") ?? "";
                if (stop.Length == 0)
                {
                    return;
                }
                string press = Path.Combine(Path.GetDirectoryName(stop), "press");
                EditorApplication.update += () =>
                {
                    if (!EditorApplication.isPlaying || Mouse.current == null || Camera.main == null || !File.Exists(press))
                    {
                        return;
                    }
                    File.Delete(press);
                    InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                    InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    MouseState over = new MouseState { position = Camera.main.WorldToScreenPoint(Vector3.zero) };
                    InputSystem.QueueStateEvent(Mouse.current, over);
                    InputSystem.QueueStateEvent(Mouse.current, over.WithButton(MouseButton.Left));
                    over.position += Vector2.one;
                    InputSystem.QueueStateEvent(Mouse.current, over.WithButton(MouseButton.Left));
                    InputSystem.QueueStateEvent(Mouse.current, over);
                };
            }
        }
        """;

    /// <summary>Opens a scene holding a Mover, a Player and a camera, which the Universal Render Pipeline draws.</summary>
    private const string Scene = """
        using System.IO;
        using UnityEditor;
        using UnityEditor.SceneManagement;
        using UnityEngine;
        using UnityEngine.Rendering;
        using UnityEngine.Rendering.Universal;

        public static partial class LiveKeep
        {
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

    /// <summary>Opens a scene holding a Mover alone.</summary>
    private const string MoverScene = """
        using System.IO;
        using UnityEditor.SceneManagement;
        using UnityEngine;

        public static partial class LiveKeep
        {
            public static void Open()
            {
                const string path = "Assets/Scenes/Main.unity";
                if (File.Exists(path))
                {
                    EditorSceneManager.OpenScene(path);
                    return;
                }
                Directory.CreateDirectory("Assets/Scenes");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("Mover").AddComponent<Mover>();
                EditorSceneManager.SaveScene(scene, path);
            }
        }
        """;

    /// <summary>An editor test assembly of the Unity Test Framework's, one test passing and one failing.</summary>
    private const string Tests = """
        using NUnit.Framework;

        public class MoverTests
        {
            [Test]
            public void Doubles()
            {
                Assert.AreEqual(4, 2 * 2);
            }

            [Test]
            public void Fails()
            {
                Assert.AreEqual(5, 2 * 2, "two and two make four");
            }
        }
        """;

    private const string TestsDefinition = """
        { "name": "Live.Tests", "references": ["UnityEngine.TestRunner", "UnityEditor.TestRunner"], "includePlatforms": ["Editor"], "overrideReferences": true,
          "precompiledReferences": ["nunit.framework.dll"], "autoReferenced": false, "defineConstraints": ["UNITY_INCLUDE_TESTS"] }
        """;

    /// <summary>The home CoreFoundation gives the editor in place of the person's, which its folders under Library follow.</summary>
    internal const string FixedHome = "CFFIXED_USER_HOME";

    /// <summary>The company and product the project names, which Unity keeps its preferences domain by (unity.Passenger.UnityLiveTests on macOS).</summary>
    internal const string Settings = """
        %YAML 1.1
        %TAG !u! tag:unity3d.com,2011:
        --- !u!129 &1
        PlayerSettings:
          companyName: Passenger
          productName: UnityLiveTests
          activeInputHandler: 1
        """;

    /// <summary>The editor's settings of a project Unity compiles on its own, the Visual Studio Editor package writing its
    /// projects, where Unity would otherwise compile it through MSBuild with projects of its own.</summary>
    internal const string OwnCompilation = """
        %YAML 1.1
        %TAG !u! tag:unity3d.com,2011:
        --- !u!159 &1
        EditorSettings:
          m_DisableMsBuildCompilationPipeline: 1
        """;

    [AvaloniaFact]
    public void The_Unity_Editor_debugged_from_here_shows_its_scene_and_reloads_an_edit_with_its_breakpoint_bound()
    {
        UnityEditor unity = Installed();
        string project = Made(unity, """{ "dependencies": { "com.unity.ide.visualstudio": "2.0.31", "com.unity.inputsystem": "7.0.0", "com.unity.render-pipelines.universal": "17.7.0" } }""");
        TestFolders.Write(project, "ProjectSettings/EditorSettings.asset", OwnCompilation + "\n");
        string mover = Path.Combine(project, "Assets", "Scripts", "Mover.cs");
        TestFolders.Write(project, "Assets/Scripts/Player.cs", Player + "\n");
        TestFolders.Write(project, "Assets/Editor/LiveScene.cs", Scene + "\n");
        TestFolders.Write(project, "Assets/Editor/LivePackage.cs", CallsPackage + "\n");
        TestFolders.Write(project, "Assets/Editor/LivePress.cs", Presses + "\n");
        string name = Path.GetFileName(project);
        (MainWindow window, Process started, string stop) = Linked(unity, project);
        using Process editor = started;
        try
        {
            // Debug in Unity Editor: the code compiled for debugging, the debugger attached, the editor played, the breakpoint hit.
            window.Debugger.Breakpoints.Toggle(mover, 9);
            Assert.True(window.SelectConfiguration($"{name}: {App.Run.RunConfiguration.UnityEditorName}"));
            Ui.Launched(window, window.DebugAsync(), "Debug in Unity Editor", TimeSpan.FromMinutes(8));
            Ui.WaitFor(() => window.Debugger.Stop is { Top.Line: 10 }, () => $"the editor to stop at Mover.cs:10: {window.Debugger.Stop?.Top?.Line} {Ui.Said(window)}", TimeSpan.FromMinutes(3));
            Assert.Equal("1", Evaluate(window, "Frames"));
            window.Debugger.Breakpoints.Toggle(mover, 9);
            Assert.Null(window.Actions.Run(App.AppActions.Resume)?.Shown);

            // A package's code, loaded from memory with its symbols named from the project: its breakpoint bound and hit, its frame in the package's file.
            string factory = Path.Combine(Directory.GetDirectories(Path.Combine(project, "Library", "PackageCache"), "com.unity.ide.visualstudio@*").Single(),
                "Editor", "ProjectGeneration", "GeneratorFactory.cs");
            window.Debugger.Breakpoints.Toggle(factory, 23);
            Ui.WaitFor(() => window.Debugger.Stop is { Top: { Line: 24, Source.Path: { } at } } && PathNames.Same(at, factory),
                () => $"the editor to stop in the package's GeneratorFactory.cs:24: {window.Debugger.Stop?.Top?.Source?.Path}:{window.Debugger.Stop?.Top?.Line} {Ui.Said(window)}", TimeSpan.FromMinutes(2));
            window.Debugger.Breakpoints.Toggle(factory, 23);
            Assert.Null(window.Actions.Run(App.AppActions.Resume)?.Shown);

            // The scene it plays in the Live Visual Tree, the Mover's properties read from it into the Properties window.
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Mover"),
                () => $"the Live Visual Tree to show the scene the editor plays: {string.Join(", ", window.LiveTree.Rows.Select(r => r.Element.Name))}; {window.LiveTree.StatusLine}", TimeSpan.FromMinutes(1));
            window.LiveTree.Tree.SelectedItem = window.LiveTree.Rows.First(r => r.Element.Name == "Mover");
            Ui.WaitFor(() => window.LiveDetails.PropertyRows.Any(p => p.Name == "Frames"),
                () => $"the Mover's Frames to show: {string.Join(", ", window.LiveDetails.PropertyRows.Select(p => p.Name))}", TimeSpan.FromMinutes(1));
            Assert.True(window.DockHost.IsShown(App.ToolWindowIds.Properties) && window.PropertiesWindow.Shown == window.LiveDetails,
                $"The Mover's properties are not in the Properties window beside the scene's tree (it lists {window.PropertiesWindow.Shown?.GetType().Name})");
            // Frames typed in its number's field, as Unity's SerializedObject says its type, set in the playing editor, which counts on from it.
            window.LiveDetails.PropertyList.SelectedItem = window.LiveDetails.PropertyRows.First(p => p.Name == "Frames");
            Ui.WaitFor(() => RowEditor<App.LiveTree.ScrubField>(window, "Frames") is not null,
                () => $"the Mover's Frames to show a number's field ({window.LiveDetails.Cells?.GetType().Name ?? "no typed editors"}): {string.Join(" ", RowEditors(window, "Frames"))}", TimeSpan.FromMinutes(1));
            Avalonia.Controls.TextBox frames = RowEditor<App.LiveTree.ScrubField>(window, "Frames")!.Box;
            frames.Focus();
            frames.SelectAll();
            window.KeyTextInput("100000");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.LiveDetails.PropertyRows.Any(p => p.Name == "Frames" && int.TryParse(p.Value, CultureInfo.InvariantCulture, out int now) && now >= 100000),
                () => $"the editor to take Frames as typed ({window.LiveDetails.Cells?.GetType().Name ?? "no typed editors"}, its row holding {string.Join(" ", RowEditors(window, "Frames"))}): "
                    + $"{string.Join(", ", window.LiveDetails.PropertyRows.Select(p => $"{p.Name}={p.Value}"))}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));

            // Its loop paused, run a frame and let go from the Live Visual Tree, its audio muted and let play from the Debug window.
            string game = window.Session.LiveSource!.Name;
            Assert.Null(window.Actions.Run(App.AppActions.PauseGameLoop)?.Shown);
            System.Text.RegularExpressions.Regex pausedAt = new($"{System.Text.RegularExpressions.Regex.Escape(game)}'s loop is paused at frame ([0-9,]+)");
            Ui.WaitFor(() => window.Session.LiveSource is App.LiveTree.ILiveGame { LoopHeld: true } && pausedAt.IsMatch(Ui.Said(window)), () => $"the editor's Play mode to pause: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            long at = long.Parse(pausedAt.Match(Ui.Said(window)).Groups[1].Value.Replace(",", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
            Assert.Null(window.Actions.Run(App.AppActions.NextFrame)?.Shown);
            string ran = App.LiveTree.LiveTreeWords.RanOneFrame(game, at + 1).Shown;
            Ui.WaitFor(() => Ui.Said(window).Contains(ran, StringComparison.Ordinal), () => $"the paused editor to run one frame, saying '{ran}': {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Assert.Null(window.Actions.Run(App.AppActions.PauseGameLoop)?.Shown);
            Ui.WaitFor(() => window.Session.LiveSource is App.LiveTree.ILiveGame { LoopHeld: false }, () => $"the editor's Play mode to go on: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            foreach (bool muted in (bool[])[true, false])
            {
                Assert.Null(window.Actions.Run(App.AppActions.MuteGameAudio)?.Shown);
                Ui.WaitFor(() => window.Session.LiveSource is App.LiveTree.ILiveGame { AudioMuted: var now } && now == muted, () => $"the editor's audio to be muted {muted}: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            }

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

            // Select Element: an agent's click at the cube as the camera draws it picks it, which the tree chooses and the picture outlines.
            Assert.Null(window.Actions.Run(App.AppActions.SelectElement)?.Shown);
            Ui.WaitFor(() => window.Session.LiveSource is App.LiveTree.ILiveGame { Picking: true }, () => $"Select Element to have the editor pick: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            string picked = Ui.Await(tools.AppClick(control: "#Cube"), "app_click to pick the cube", TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => picked.Contains("Select Element picked", StringComparison.Ordinal) && window.LiveTree.Tree.SelectedItem is App.LiveTree.LiveTreeRow { Element.Name: "Cube" },
                () => $"the click to pick the Cube and the tree to choose it ({picked}; {string.Concat(picture.Content.OfType<TextContentBlock>().Select(t => t.Text))}): {(window.LiveTree.Tree.SelectedItem as App.LiveTree.LiveTreeRow)?.Element.Name}", TimeSpan.FromMinutes(1));
            // The editor's own Hierarchy selects the Cube picked, as the person would find it there.
            string selection = Path.Combine(Path.GetDirectoryName(stop)!, "selected");
            Ui.WaitFor(() => File.Exists(selection) && File.ReadAllText(selection) == "Cube",
                () => $"the Unity Editor's Hierarchy to select the Cube picked: it selects '{(File.Exists(selection) ? File.ReadAllText(selection) : "nothing")}'", TimeSpan.FromMinutes(1));
            Avalonia.Media.Color accent = Avalonia.Controls.ResourceNodeExtensions.TryFindResource(window, TokenKeys.Accent, window.ActualThemeVariant, out object? found)
                && found is Avalonia.Media.ISolidColorBrush brush ? brush.Color : throw new InvalidOperationException("The theme gives no accent");
            CallToolResult outlined = Ui.Await(tools.AppScreenshot(), "app_screenshot of the cube outlined", TimeSpan.FromMinutes(1));
            using (SKBitmap drawn = SKBitmap.Decode(Assert.Single(outlined.Content.OfType<ImageContentBlock>()).DecodedData.ToArray()))
            {
                int marked = drawn.Pixels.Count(p => Math.Abs(p.Red - accent.R) <= 3 && Math.Abs(p.Green - accent.G) <= 3 && Math.Abs(p.Blue - accent.B) <= 3);
                Assert.True(marked > 100, $"The picture of the Game view shows {marked} pixels of the accent, so no outline marks the Cube picked");
            }
            // A person's click, the mouse's own events, picks as an agent's does, and the game never reads it.
            window.LiveTree.Tree.SelectedItem = window.LiveTree.Rows.First(r => r.Element.Name == "Mover");
            Assert.Null(window.Actions.Run(App.AppActions.SelectElement)?.Shown);
            Ui.WaitFor(() => window.Session.LiveSource is App.LiveTree.ILiveGame { Picking: true }, () => $"Select Element to have the editor pick again: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            string press = Path.Combine(Path.GetDirectoryName(stop)!, "press");
            File.WriteAllText(press, "press");
            Ui.WaitFor(() => !File.Exists(press) && window.LiveTree.Tree.SelectedItem is App.LiveTree.LiveTreeRow { Element.Name: "Cube" } && window.Session.LiveSource is App.LiveTree.ILiveGame { Picking: false },
                () => $"a person's click to pick the Cube: {(window.LiveTree.Tree.SelectedItem as App.LiveTree.LiveTreeRow)?.Element.Name}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            player = (AppElementDetails)Ui.Await(tools.AppDetails("#Player"), "app_details of the Player after the pick", TimeSpan.FromMinutes(1));
            Assert.True(player.Properties.Any(p => p.Name == "Clicks" && p.Value == "1"),
                $"The game read the click a person picked with: {string.Join(", ", player.Properties.Select(p => $"{p.Name}={p.Value}"))}");
            Ui.WaitFor(() => window.LiveDetails.Details?.Name == "Cube", () => $"the picked Cube's properties to show: {window.LiveDetails.Details?.Name}", TimeSpan.FromMinutes(1));
            // Its Active a check box as Unity's SerializedObject says its type, unchecked there and set in the playing editor.
            window.LiveDetails.PropertyList.SelectedItem = window.LiveDetails.PropertyRows.First(p => p.Name == "Active");
            Ui.WaitFor(() => RowEditor<Avalonia.Controls.CheckBox>(window, "Active") is { IsChecked: true },
                () => $"the Cube's Active to show as a check box ({window.LiveDetails.Cells?.GetType().Name ?? "no typed editors"}, its row holding "
                    + $"{string.Join(" ", RowEditors(window, "Active"))}): {string.Join(", ", window.LiveDetails.PropertyRows.Select(p => $"{p.Name}={p.Value}"))}", TimeSpan.FromMinutes(1));
            RowEditor<Avalonia.Controls.CheckBox>(window, "Active")!.IsChecked = false;
            Ui.WaitFor(() => window.LiveDetails.Details?.Name == "Cube" && window.LiveDetails.PropertyRows.Any(p => p.Name == "Active" && p.Value == "False"),
                () => $"the Cube unchecked to go inactive in the editor, read back: {string.Join(", ", window.LiveDetails.PropertyRows.Select(p => $"{p.Name}={p.Value}"))}", TimeSpan.FromMinutes(1));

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
            Quit(window, editor, stop);
        }
        Assert.True(File.ReadAllText(Path.Combine(project, "ProjectSettings", "ProjectSettings.asset")).Contains("productName: UnityLiveTests", StringComparison.Ordinal),
            "Unity took the project's settings for a product of its own, so its preferences domain is named for the folder, one more each run");
        PackageSaidNothing(project);
    }

    /// <summary>A Spinner of two values, which a Spawner adds to a GameObject it makes as the game starts.</summary>
    private const string Spinner = """
        using UnityEngine;

        public class Spinner : MonoBehaviour
        {
            public float Speed = 1;
            public int Count = 2;
        }
        """;

    private const string Spawner = """
        using UnityEngine;

        public class Spawner : MonoBehaviour
        {
            private void Start() => new GameObject("Spawned").AddComponent<Spinner>();
        }
        """;

    /// <summary>Opens a scene of a Wheel and a Gear, each with a Spinner, and the Spawner.</summary>
    private const string SpinnerScene = """
        using System.IO;
        using UnityEditor.SceneManagement;
        using UnityEngine;

        public static partial class LiveKeep
        {
            public static void Open()
            {
                const string path = "Assets/Scenes/Main.unity";
                if (File.Exists(path))
                {
                    EditorSceneManager.OpenScene(path);
                    return;
                }
                Directory.CreateDirectory("Assets/Scenes");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("Wheel").AddComponent<Spinner>();
                new GameObject("Gear").AddComponent<Spinner>();
                new GameObject("Spawner").AddComponent<Spawner>();
                EditorSceneManager.SaveScene(scene, path);
            }
        }
        """;

    /// <summary>Takes one step of Unity's Undo each time the undo file comes beside the stop file, writing the name of each
    /// step undone to the undone file.</summary>
    private const string Undoes = """
        using System;
        using System.IO;
        using Unity.Scripting.LifecycleManagement;
        using UnityEditor;

        public static partial class LiveUndo
        {
            [OnCodeInitializing]
            private static void Follow()
            {
                string stop = Environment.GetEnvironmentVariable("LIVE_KEEP_STOP") ?? "";
                if (stop.Length == 0)
                {
                    return;
                }
                string folder = Path.GetDirectoryName(stop);
                Undo.undoRedoEvent += (in UndoRedoInfo undone) => File.AppendAllText(Path.Combine(folder, "undone"), undone.undoName + "\n");
                EditorApplication.update += () =>
                {
                    string undo = Path.Combine(folder, "undo");
                    if (File.Exists(undo))
                    {
                        File.Delete(undo);
                        Undo.PerformUndo();
                    }
                };
            }
        }
        """;

    /// <summary>Values set from the Live Visual Tree in Play mode kept in the scene: Keep on the Wheel's Speed as it plays
    /// shows the value as it was and is and has the editor write it as Play mode stops, a value of a GameObject the game made
    /// as it ran refused saying why; the Gear's two values, left unkept, are listed as Play stops, and Keep All there writes
    /// both at once, the made one refused again. The saved scene holds all three, and Unity's Undo takes back each keep as
    /// one named step.</summary>
    [AvaloniaFact]
    public void Play_modes_values_are_kept_in_the_saved_scene_each_keep_one_step_of_Unitys_Undo()
    {
        UnityEditor unity = Installed();
        string project = Made(unity, """{ "dependencies": { "com.unity.ide.visualstudio": "2.0.30" } }""");
        TestFolders.Write(project, "ProjectSettings/EditorSettings.asset", OwnCompilation + "\n");
        TestFolders.Write(project, "Assets/Scripts/Spinner.cs", Spinner + "\n");
        TestFolders.Write(project, "Assets/Scripts/Spawner.cs", Spawner + "\n");
        TestFolders.Write(project, "Assets/Editor/LiveScene.cs", SpinnerScene + "\n");
        TestFolders.Write(project, "Assets/Editor/LiveUndo.cs", Undoes + "\n");
        string scene = Path.Combine(project, "Assets", "Scenes", "Main.unity");
        (MainWindow window, Process started, string stop) = Linked(unity, project);
        using Process editor = started;
        try
        {
            Assert.Null(window.Actions.Run(App.AppActions.UnityPlay)?.Shown);
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Spawned"),
                () => $"the Live Visual Tree to show the scene the editor plays: {string.Join(", ", window.LiveTree.Rows.Select(r => r.Element.Name))}; {window.LiveTree.StatusLine}", TimeSpan.FromMinutes(2));

            // Keep as it plays: the preview, then waiting for Play mode's end.
            Typed(window, "Wheel", "Speed", "5");
            Kept(window, "Speed", "− Spinner.Speed: 1", "+ Spinner.Speed: 5");
            string waits = App.Unity.UnityWording.KeepsAsPlayStops(1, Plural.Listed(Words.Names(["Main.unity"]))).Shown;
            Ui.WaitFor(() => Ui.Said(window) == waits, () => $"Keep to wait for Play mode's end, saying '{waits}': {Ui.Said(window)}", TimeSpan.FromMinutes(1));

            // A GameObject the game made: Keep refused, saying why.
            Typed(window, "Spawned", "Speed", "9");
            Ui.Click(KeepLink(window, "Speed")!);
            string made = App.Godot.GodotWording.NotKept("Spawned.Spinner.Speed", App.Unity.UnityWording.MadeAtRunTime).Shown;
            Ui.WaitFor(() => Ui.Said(window) == made, () => $"Keep of a value of the GameObject made as the game ran to be refused, saying '{made}': {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Assert.Null(window.KeepPreview);

            Typed(window, "Gear", "Speed", "7");
            Typed(window, "Gear", "Count", "3");
            Assert.Equal("Keep All (2)…", window.LiveDetails.HeadingLink?.Content as string);

            // Play mode stops: the Wheel's Speed written and saved, the Gear's values and the made one's listed.
            Assert.Null(window.Actions.Run(App.AppActions.UnityStop)?.Shown);
            Ui.WaitFor(() => File.ReadAllText(scene).Contains("Speed: 5", StringComparison.Ordinal),
                () => $"the Wheel's Speed to be kept in the saved scene as Play mode stopped ({Ui.Said(window)}):\n{File.ReadAllText(scene)}", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Unkept is { Values.Count: 3 }, () => $"the values left unkept to be listed as Play mode stopped: {window.Unkept?.Values.Count} ({Ui.Said(window)})", TimeSpan.FromMinutes(1));
            Ui.Click(window.Unkept!.KeepAllButton);
            Ui.WaitFor(() => window.KeepPreview is not null, "Keep All to show what it writes");
            Assert.Contains("+ Spinner.Count: 3", window.KeepPreview!.Lines);
            Assert.Contains("+ Spinner.Speed: 7", window.KeepPreview.Lines);
            Ui.Click(window.KeepPreview.KeepButton);
            string kept = App.Godot.GodotWording.KeptMany(2, Plural.Listed(Words.Names(["Main.unity"]))).Shown;
            Ui.WaitFor(() => File.ReadAllText(scene) is { } saved && saved.Contains("Speed: 7", StringComparison.Ordinal) && saved.Contains("Count: 3", StringComparison.Ordinal),
                () => $"Keep All to keep the Gear's two values in the saved scene ({Ui.Said(window)}):\n{File.ReadAllText(scene)}", TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => Ui.Said(window) == kept && window.Unkept is { Values.Count: 1 }, () => $"Keep All to say '{kept}', the made one's value left listed: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.Unkept!).OfType<Avalonia.Controls.Button>().First(b => Equals(b.Content, App.Godot.GodotWording.Discard.Shown)));
            Ui.WaitFor(() => window.Unkept is null, "Discard to let go of the value left");
            Assert.False(File.ReadAllText(scene).Contains("Speed: 9", StringComparison.Ordinal), "A value of the GameObject made as the game ran reached the scene");

            // Each keep one named step of Unity's Undo, the last first.
            string undone = Path.Combine(Path.GetDirectoryName(stop)!, "undone");
            foreach (string step in (string[])["Passenger: keep 2 values of Gear", "Passenger: keep Spinner.Speed of Wheel"])
            {
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(stop)!, "undo"), "undo\n");
                Ui.WaitFor(() => File.Exists(undone) && File.ReadAllLines(undone).Contains(step),
                    () => $"Unity's Undo to take back '{step}' as one step: it undid '{(File.Exists(undone) ? File.ReadAllText(undone) : string.Empty)}'", TimeSpan.FromMinutes(1));
            }
        }
        finally
        {
            Quit(window, editor, stop);
        }
        PackageSaidNothing(project);
    }

    /// <summary>A Rig of a reference to a GameObject, one to a Palette asset and a list of numbers.</summary>
    private const string Rig = """
        using UnityEngine;

        public class Rig : MonoBehaviour
        {
            public GameObject Target;
            public Palette Look;
            public int[] Steps = { 1, 2, 3 };
            private float turned;

            private void Update()
            {
                for (int i = 0; i < 20000; i++)
                {
                    turned += Mathf.Sin(i);
                }
            }
        }
        """;

    private const string Palette = """
        using UnityEngine;

        public class Palette : ScriptableObject
        {
        }
        """;

    /// <summary>Writes whether Unity's own profiler records to a file beside the stop file, each time that changes.</summary>
    private const string Recorded = """
        using System;
        using System.IO;
        using Unity.Scripting.LifecycleManagement;
        using UnityEditor;
        using UnityEditorInternal;

        public static partial class LiveRecorded
        {
            [OnCodeInitializing]
            private static void Follow()
            {
                string stop = Environment.GetEnvironmentVariable("LIVE_KEEP_STOP") ?? "";
                if (stop.Length > 0)
                {
                    bool? written = null;
                    EditorApplication.update += () =>
                    {
                        if (written != ProfilerDriver.enabled)
                        {
                            written = ProfilerDriver.enabled;
                            File.AppendAllText(Path.Combine(Path.GetDirectoryName(stop), "recorded"), written == true ? "on " : "off ");
                        }
                    };
                }
            }
        }
        """;

    /// <summary>Opens a scene of a Wheel with a Rig, a Hub and a camera, beside two Palettes, Red and Blue.</summary>
    private const string RigScene = """
        using System.IO;
        using UnityEditor;
        using UnityEditor.SceneManagement;
        using UnityEngine;

        public static partial class LiveKeep
        {
            public static void Open()
            {
                const string path = "Assets/Scenes/Main.unity";
                if (File.Exists(path))
                {
                    EditorSceneManager.OpenScene(path);
                    return;
                }
                Directory.CreateDirectory("Assets/Scenes");
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<Palette>(), "Assets/Red.asset");
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<Palette>(), "Assets/Blue.asset");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("Wheel").AddComponent<Rig>();
                new GameObject("Hub");
                new GameObject("Main Camera").AddComponent<Camera>();
                EditorSceneManager.SaveScene(scene, path);
            }
        }
        """;

    /// <summary>The Live Visual Tree's typed editors over Play mode, each value written through Unity's serialization: a
    /// transform's rotation as Euler angles, a reference to a GameObject and one to an asset chosen from what their types
    /// take, and a list's items added, set, moved and removed; Keep All then keeps them in the saved scene. Unity's counters
    /// show on the line under the tree and chart once asked, an agent's telemetry reads them, and the profiler attached shows
    /// the frames Unity records for it alone.</summary>
    [AvaloniaFact]
    public void Play_modes_rotations_references_and_lists_are_set_with_typed_editors_and_its_counters_charted()
    {
        UnityEditor unity = Installed();
        string project = Made(unity, """{ "dependencies": { "com.unity.ide.visualstudio": "2.0.30" } }""");
        TestFolders.Write(project, "ProjectSettings/EditorSettings.asset", OwnCompilation + "\n");
        TestFolders.Write(project, "Assets/Scripts/Rig.cs", Rig + "\n");
        TestFolders.Write(project, "Assets/Scripts/Palette.cs", Palette + "\n");
        TestFolders.Write(project, "Assets/Editor/LiveScene.cs", RigScene + "\n");
        TestFolders.Write(project, "Assets/Editor/LiveRecorded.cs", Recorded + "\n");
        string scene = Path.Combine(project, "Assets", "Scenes", "Main.unity");
        (MainWindow window, Process started, string stop) = Linked(unity, project);
        using Process editor = started;
        try
        {
            Assert.Null(window.Actions.Run(App.AppActions.UnityPlay)?.Shown);
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Hub"),
                () => $"the Live Visual Tree to show the scene the editor plays: {string.Join(", ", window.LiveTree.Rows.Select(r => r.Element.Name))}; {window.LiveTree.StatusLine}", TimeSpan.FromMinutes(2));

            // Unity's counters on the line under the tree, then charted, and read by an agent.
            Ui.WaitFor(() => window.LiveTree.MonitorsLine?.Contains(" FPS · ", StringComparison.Ordinal) == true && window.LiveTree.MonitorsLine.Contains(" ms ", StringComparison.Ordinal),
                () => $"the editor's counters to show under the tree: '{window.LiveTree.MonitorsLine}'", TimeSpan.FromMinutes(1));
            Ui.Click(window.LiveTree.ChartsLink);
            Ui.WaitFor(() => window.LiveTree.Charts?.Charted.GetValueOrDefault("Main thread time") > 1,
                () => $"the counters to chart: {string.Join(", ", window.LiveTree.Charts?.Charted.Select(c => $"{c.Key} {c.Value}") ?? [])}", TimeSpan.FromMinutes(1));
            Assert.Equal(UnityWording.CountersRead(window.Session.LiveSource!.Name).Shown, window.LiveTree.Charts!.Said);
            Passenger.App.Mcp.TelemetryInfo read = Ui.Await(new PassengerTools(window).GetTelemetry("metrics"), "an agent's telemetry of the counters", TimeSpan.FromMinutes(1));
            Assert.True(read.Metrics?.Any(m => m.Meter == "Unity" && m.Instrument == "Main thread time") == true,
                $"An agent's telemetry did not read the editor's counters: {string.Join(", ", read.Metrics?.Select(m => $"{m.Meter}/{m.Instrument}") ?? [])}");

            FramesProfiled(window, project, Path.Combine(Path.GetDirectoryName(stop)!, "recorded"));

            window.LiveTree.Tree.SelectedItem = window.LiveTree.Rows.First(r => r.Element.Name == "Wheel");
            // A rotation's Euler angles, its Y typed.
            window.LiveDetails.PropertyFilter.Text = "Local Rotation";
            Ui.WaitFor(() => window.LiveDetails.Details?.Name == "Wheel" && Fields<App.LiveTree.ScrubField>(window, "Local Rotation").Count == 3,
                () => $"the Wheel's rotation to show three angles: {string.Join(" ", RowEditors(window, "Local Rotation"))}", TimeSpan.FromMinutes(1));
            Avalonia.Controls.TextBox y = Fields<App.LiveTree.ScrubField>(window, "Local Rotation")[1].Box;
            y.Focus();
            y.SelectAll();
            window.KeyTextInput("90");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.LiveDetails.PropertyRows.Any(p => p.Name == "Local Rotation" && p.Value == "(0.00, 90.00, 0.00)"),
                () => $"the editor to turn the Wheel 90° about Y: {string.Join(", ", window.LiveDetails.PropertyRows.Select(p => $"{p.Name}={p.Value}"))}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));

            // References chosen from what their types take: a GameObject of the scene, an asset of the project.
            Referenced(window, "Target", "Hub", "Hub (GameObject)");
            Referenced(window, "Look", "Red", "Red (Palette)");

            // A list's items: one added and typed, moved up, the first removed.
            window.LiveDetails.PropertyFilter.Text = "Steps";
            Ui.WaitFor(() => ItemsButton(window, "Steps") is not null, () => $"the Steps' items to show: {string.Join(" ", RowEditors(window, "Steps"))}", TimeSpan.FromMinutes(1));
            Ui.Click(ItemsButton(window, "Steps")!);
            Ui.WaitFor(() => Popup<App.Godot.GodotItemsEditor>(window) is not null, "the Steps' items over its row");
            App.Godot.GodotItemsEditor steps = Popup<App.Godot.GodotItemsEditor>(window)!;
            Ui.Click(steps.Add);
            Ui.WaitFor(() => steps.Fields.Count == 4, () => $"an item added: {string.Join(", ", steps.Fields.Select(f => f.Text))}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Avalonia.Controls.TextBox added = steps.Fields[3];
            added.Focus();
            added.SelectAll();
            window.KeyTextInput("7");
            Ui.Press(window, "ENTER", settle: false);
            // Its arrow clicked at once, the change still on its way: the move acts on the list as changed.
            Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(steps).OfType<Avalonia.Controls.Button>()
                .Where(b => Equals(Avalonia.Controls.ToolTip.GetTip(b), SettingsWords.MoveUp.Shown)).ElementAt(3), settle: false);
            Ui.WaitFor(() => steps.Fields.Select(f => f.Text).SequenceEqual(["1", "2", "7", "3"]), () => $"the item typed, then moved up by its arrow: {string.Join(", ", steps.Fields.Select(f => f.Text))}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => ItemsButton(window, "Steps")?.Content is Avalonia.Controls.TextBlock { Text: "[1, 2, 7, 3]" },
                () => $"the Steps' row to show the item moved: {(ItemsButton(window, "Steps")?.Content as Avalonia.Controls.TextBlock)?.Text}", TimeSpan.FromMinutes(1));
            Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(steps).OfType<Avalonia.Controls.Button>()
                .First(b => Equals(Avalonia.Controls.ToolTip.GetTip(b), App.Godot.GodotWording.RemoveItem(0).Shown)));
            Ui.WaitFor(() => steps.Fields.Select(f => f.Text).SequenceEqual(["2", "7", "3"]), () => $"the first item removed: {string.Join(", ", steps.Fields.Select(f => f.Text))}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Ui.Press(window, "ESCAPE");

            // Keep All keeps each in the scene as Play mode stops.
            window.LiveDetails.PropertyFilter.Text = string.Empty;
            Ui.WaitFor(() => window.LiveDetails.HeadingLink is not null, "the Wheel's heading to offer Keep All");
            Ui.Click(window.LiveDetails.HeadingLink!);
            Ui.WaitFor(() => window.KeepPreview is not null, "Keep All to show what it keeps");
            Assert.Contains("+ Rig.Steps: [2, 7, 3]", window.KeepPreview!.Lines);
            Assert.Contains("+ Rig.Target: Hub (GameObject)", window.KeepPreview.Lines);
            Ui.Click(window.KeepPreview.KeepButton);
            Ui.WaitFor(() => window.KeepPreview is null, "Keep All to be taken");
            Assert.Null(window.Actions.Run(App.AppActions.UnityStop)?.Shown);
            string red = File.ReadLines(Path.Combine(project, "Assets", "Red.asset.meta")).First(l => l.StartsWith("guid: ", StringComparison.Ordinal))[6..];
            Ui.WaitFor(() => File.ReadAllText(scene) is { } saved && saved.Contains("m_LocalEulerAnglesHint: {x: 0, y: 90, z: 0}", StringComparison.Ordinal)
                    && saved.Contains($"guid: {red}", StringComparison.Ordinal) && !saved.Contains("Target: {fileID: 0}", StringComparison.Ordinal),
                () => $"the rotation, the asset and the GameObject named to be kept in the saved scene ({Ui.Said(window)}):\n{File.ReadAllText(scene)}", TimeSpan.FromMinutes(2));
        }
        finally
        {
            Quit(window, editor, stop);
        }
        PackageSaidNothing(project);
    }

    /// <summary>Attach Profiler as the editor plays: Unity's frames with the time of the scripts it calls, in order within the
    /// run, on the timeline and the Frames page, a script's row opening its source; Unity recording only until the snapshot.</summary>
    private static void FramesProfiled(MainWindow window, string project, string recorded)
    {
        Assert.Equal("off", File.ReadAllText(recorded).Trim());
        Assert.Null(Ui.Await(window.AttachProfilerAsync(), "the profiler to attach to the editor", TimeSpan.FromMinutes(1))?.Shown);
        Ui.WaitFor(() => window.Session.Profiling?.Game is { Count: > 100 }, () => $"Unity's frames to come: {window.Session.Profiling?.Game?.Count}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));
        App.Profiling.SnapshotRead read = Ui.Await(window.SnapshotAsync(), "the editor's snapshot", TimeSpan.FromMinutes(2));
        Ui.WaitFor(() => File.ReadAllText(recorded).Trim() == "off on off", () => $"Unity's profiler to record for the run alone: {File.ReadAllText(recorded)}", TimeSpan.FromSeconds(30));

        Passenger.Profiler.Snapshot run = read.Snapshot ?? throw new Xunit.Sdk.XunitException($"The editor's run has no snapshot: {read.Message}");
        Assert.True(run is { Game.Kind: Passenger.Profiler.FrameEngine.Unity, GameFrames.Count: > 100 }, $"The run holds {run.GameFrames.Count} of Unity's frames: {run.Game?.Why?.English}");
        Assert.All(run.GameFrames.Zip(run.GameFrames.Skip(1)), pair => Assert.True(pair.First.EndMs <= pair.Second.StartMs + 0.01,
            $"Frame {pair.First.Number} ends at {pair.First.EndMs}, after frame {pair.Second.Number} began at {pair.Second.StartMs}"));
        Passenger.Profiler.MarkerSpot? update = run.Game!.MarkerSpots(run.GameFrames).FirstOrDefault(s => s.Marker is { IsMethod: true, Shown: "Rig.Update()" });
        Assert.True(update is { Thread: Passenger.Profiler.EngineThread.Main, SelfMs: > 0 } && Math.Abs(update.Calls - run.GameFrames.Count) <= 2,
            $"Unity timed Rig.Update {update?.Calls} times in {run.GameFrames.Count} frames");
        Assert.DoesNotContain(run.HotSpots, h => h.Name.StartsWith("Passenger.Unity.", StringComparison.Ordinal));

        App.Profiling.ProfilerView view = window.ProfilerView;
        Assert.Contains(Enumerable.Range(0, view.Timeline.Lanes.Count), lane => view.Timeline.Lanes.NameOf(lane).Shown == App.Profiling.ProfilingWords.FramesTab.Shown);
        view.ShowPage(App.Profiling.ProfilerPage.Frames);
        Ui.WaitFor(() => view.UnityPage.IsEffectivelyVisible, "the Frames page to show Unity's frames");
        // The window's bottom pane leaves the table too short to click a row in, so the row is chosen and given the keys.
        App.ToolWindows.MeasuredRow<App.Profiling.GameWork> timed = view.UnityPage.Rows.First(r => r.Node.Name.Shown == "Rig.Update()");
        view.UnityPage.Table.SelectedItem = timed;
        view.UnityPage.Table.ScrollIntoView(timed);
        view.UnityPage.Table.UpdateLayout();
        view.UnityPage.Table.ContainerFromItem(timed)?.Focus(Avalonia.Input.NavigationMethod.Pointer);
        Ui.Settle();
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.EditorArea.ActiveFile is { } shown && PathNames.Same(shown.Path, Path.Combine(project, "Assets", "Scripts", "Rig.cs")),
            () => $"Rig.Update's row to open its source: {window.EditorArea.ActiveFile?.Path}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));
    }

    /// <summary>A reference's button clicked, what its type takes filtered by a name, the one listed chosen, which the
    /// playing editor takes.</summary>
    private static void Referenced(MainWindow window, string property, string name, string shown)
    {
        window.LiveDetails.PropertyFilter.Text = property;
        Ui.WaitFor(() => ReferenceButton(window, property) is not null, () => $"{property} to show a reference's button: {string.Join(" ", RowEditors(window, property))}", TimeSpan.FromMinutes(1));
        Ui.Click(ReferenceButton(window, property)!);
        Ui.WaitFor(() => Popup<App.Godot.GodotResourcePicker>(window) is { Listed.Count: > 1 }, () => $"what {property} may name to be listed ({Ui.Said(window)})", TimeSpan.FromMinutes(1));
        App.Godot.GodotResourcePicker picker = Popup<App.Godot.GodotResourcePicker>(window)!;
        Avalonia.Controls.TextBox filter = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(picker).OfType<Avalonia.Controls.TextBox>().First();
        filter.Text = name;
        Ui.WaitFor(() => picker.Listed.Count == 1, () => $"{name} alone to be listed for {property}: {string.Join(", ", picker.Listed)}");
        picker.Choose(picker.Listed[0]);
        Ui.WaitFor(() => window.LiveDetails.PropertyRows.Any(p => p.Name == property && p.Value == shown),
            () => $"the editor to take {name} for {property}: {string.Join(", ", window.LiveDetails.PropertyRows.Select(p => $"{p.Name}={p.Value}"))}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));
    }

    /// <summary>The button a reference's row opens what it may name with.</summary>
    private static Avalonia.Controls.Button? ReferenceButton(MainWindow window, string property) =>
        Fields<Avalonia.Controls.Button>(window, property).FirstOrDefault(b => b.Content is ShrinkingRow);

    /// <summary>The button a list's row opens its items with.</summary>
    private static Avalonia.Controls.Button? ItemsButton(MainWindow window, string property) =>
        Fields<Avalonia.Controls.Button>(window, property).FirstOrDefault(b => b.Content is Avalonia.Controls.TextBlock);

    /// <summary>The controls of a kind a property's row shows, in order.</summary>
    private static List<T> Fields<T>(MainWindow window, string property) where T : Avalonia.Controls.Control =>
        [.. (window.LiveDetails.PropertyRowOf(property) is { } row ? Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(row) : []).OfType<T>().Where(c => c.IsEffectivelyVisible)];

    private static T? Popup<T>(MainWindow window) where T : Avalonia.Controls.Control =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<T>().FirstOrDefault(p => p.IsEffectivelyVisible);

    /// <summary>A GameObject chosen in the Live Visual Tree, a number typed in its property's field, which the playing editor
    /// takes, its row then noting what it was.</summary>
    private static void Typed(MainWindow window, string gameObject, string property, string value)
    {
        if (window.LiveDetails.Details?.Name != gameObject)
        {
            window.LiveTree.Tree.SelectedItem = window.LiveTree.Rows.First(r => r.Element.Name == gameObject);
        }
        window.LiveDetails.PropertyFilter.Text = property;
        Ui.WaitFor(() => window.LiveDetails.Details?.Name == gameObject && RowEditor<App.LiveTree.ScrubField>(window, property) is not null,
            () => $"{gameObject}'s {property} to show a number's field: {string.Join(" ", RowEditors(window, property))}", TimeSpan.FromMinutes(1));
        Avalonia.Controls.TextBox field = RowEditor<App.LiveTree.ScrubField>(window, property)!.Box;
        field.Focus();
        field.SelectAll();
        window.KeyTextInput(value);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.LiveDetails.PropertyRows.Any(p => p.Name == property && p.Value == value) && KeepLink(window, property) is not null,
            () => $"the editor to take {gameObject}'s {property} as typed, its row noting the change: {string.Join(", ", window.LiveDetails.PropertyRows.Select(p => $"{p.Name}={p.Value}"))}; {Ui.Said(window)}", TimeSpan.FromMinutes(1));
    }

    /// <summary>The Keep link under a property's row, while its value is changed and not kept.</summary>
    private static Avalonia.Controls.Button? KeepLink(MainWindow window, string property) =>
        (window.LiveDetails.PropertyRowOf(property) is { } row ? Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(row) : []).OfType<Avalonia.Controls.Button>()
            .FirstOrDefault(b => b.IsEffectivelyVisible && Equals(b.Content, App.Godot.GodotWording.Keep.Shown));

    /// <summary>Keep on a property's row, its preview showing the lines given, and Keep there.</summary>
    private static void Kept(MainWindow window, string property, params string[] lines)
    {
        Ui.Click(KeepLink(window, property)!);
        Ui.WaitFor(() => window.KeepPreview is not null, () => $"Keep to show what it keeps of {property} ({Ui.Said(window)})");
        foreach (string line in lines)
        {
            Assert.Contains(line, window.KeepPreview!.Lines);
        }
        Ui.Click(window.KeepPreview!.KeepButton);
        Ui.WaitFor(() => window.KeepPreview is null && KeepLink(window, property) is null, () => $"Keep of {property} to be taken, its note gone ({Ui.Said(window)})");
    }

    /// <summary>The editor in Unity's MSBuild compilation (its default, -enable-msbuild where it is not), its projects written
    /// beside each assembly's sources on Unity's SDK, Passenger's package among them: it links, Passenger builds none of the
    /// projects, finds the test assembly's tests and runs them in the editor, and Debug in Unity Editor stops at a
    /// breakpoint.</summary>
    [AvaloniaFact]
    public void The_Unity_Editor_in_MSBuild_mode_links_runs_its_tests_from_here_and_stops_at_a_breakpoint()
    {
        UnityEditor unity = Installed();
        string project = Made(unity, """{ "dependencies": { "com.unity.test-framework": "1.9.0" } }""");
        string mover = Path.Combine(project, "Assets", "Scripts", "Mover.cs");
        TestFolders.Write(project, "Assets/Editor/LiveScene.cs", MoverScene + "\n");
        TestFolders.Write(project, "Assets/Tests/Live.Tests.asmdef", TestsDefinition + "\n");
        TestFolders.Write(project, "Assets/Tests/MoverTests.cs", Tests + "\n");
        string name = Path.GetFileName(project);
        (MainWindow window, Process started, string stop) = Linked(unity, project, "-enable-msbuild");
        using Process editor = started;
        try
        {
            Ui.WaitFor(() => window.Session.Workspace?.Projects.Any(p => p.Path.EndsWith(".gen.csproj", StringComparison.Ordinal) && p.IsUnityTests) == true,
                () => $"the folder to be read with the projects Unity wrote: {string.Join(", ", window.Session.Workspace?.Projects.Select(p => p.Path) ?? [])}", TimeSpan.FromMinutes(2));
            Assert.Equal(Refusals.UnityCompiles.Shown, window.Actions.WhyNot(App.AppActions.Build, window.Actions.Context())?.Shown);

            // The test assembly's tests, found from its code, run in the editor.
            Ui.WaitFor(() => window.Tests.Tree.Methods.Count(m => m.FullName?.StartsWith("MoverTests.", StringComparison.Ordinal) == true) == 2,
                () => $"the Unity tests to be found from the code: {string.Join(", ", window.Tests.Tree.Methods.Select(m => m.FullName))}; {window.Tests.Tree.EmptyText}", TimeSpan.FromMinutes(2));
            Assert.True(window.Perform(App.AppActions.RunAllTests));
            Ui.WaitFor(() => !window.Tests.IsBusy && window.Tests.Tree.Methods.FirstOrDefault(m => m.FullName == "MoverTests.Fails")?.State == App.Testing.TestState.Failed,
                () => $"the editor to run the tests ({window.BottomPanel.Tests.Status}): {Ui.Said(window)}", TimeSpan.FromMinutes(3));
            Assert.Equal(App.Testing.TestState.Passed, window.Tests.Tree.Methods.First(m => m.FullName == "MoverTests.Doubles").State);

            window.Debugger.Breakpoints.Toggle(mover, 9);
            Assert.True(window.SelectConfiguration($"{name}: {App.Run.RunConfiguration.UnityEditorName}"));
            Ui.Launched(window, window.DebugAsync(), "Debug in Unity Editor", TimeSpan.FromMinutes(8));
            Ui.WaitFor(() => window.Debugger.Stop is { Top.Line: 10 }, () => $"the editor to stop at Mover.cs:10: {window.Debugger.Stop?.Top?.Line} {Ui.Said(window)}", TimeSpan.FromMinutes(3));
            Assert.Equal("1", Evaluate(window, "Frames"));
            window.Debugger.Breakpoints.Toggle(mover, 9);
            Ui.Run(window, App.AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the editor's debugging to end", TimeSpan.FromMinutes(1));
        }
        finally
        {
            Quit(window, editor, stop);
        }
        PackageSaidNothing(project);
    }

    /// <summary>A scene as an empty one's first document, which Unity takes as the scene it is.</summary>
    private const string EmptyScene = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!29 &1\nOcclusionCullingSettings:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n";

    /// <summary>A script whose method the player runs once its first scene has loaded, wherever no GameObject runs a script.</summary>
    private const string Boot = """
        using UnityEngine;

        public static class Boot
        {
            public static int Begun;

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
            private static void Begin()
            {
                Begun++;
                Debug.Log("Boot began");
            }
        }
        """;

    /// <summary>Publish of a Unity project no editor has open: its build's scenes listed, each platform Unity 7 builds no
    /// CoreCLR player of here refused as the editor's files say (Android and iOS among them), every one it does exported
    /// headless through Passenger's package, its log in the Build window; this machine's, of the scenes in the order given,
    /// debugged once built as its Unity Player configuration debugs it, stops at a breakpoint in its scripts; and the folder's
    /// next window opens the dialog on the choices it closed with.</summary>
    [AvaloniaFact]
    public void A_Unity_projects_players_export_where_Unity_builds_them_on_CoreCLR_and_this_machines_debugs_once_built()
    {
        UnityEditor unity = Installed();
        string project = Made(unity, """{ "dependencies": {} }""");
        string boot = TestFolders.Write(project, "Assets/Scripts/Boot.cs", Boot + "\n");
        WriteScenes(project);
        IReadOnlyList<UnityPlatformSupport> judged = UnityPlatforms.Of(unity);
        Assert.True(judged.Where(p => p.Platform.Name is "Android" or "iOS").All(p => p.Support != UnityPlayerSupport.Builds),
            $"Unity {unity.Version} was judged to build a CoreCLR player for a phone, which its build support names none of");
        UnityPlatform here = UnityPlatforms.All.First(p => p.RunsHere);
        string settings = TestFolders.Create("unity-live-export-state-");
        // The editors Passenger starts keep their preferences and caches under a home of the test's, as the linked ones do.
        string? home = Environment.GetEnvironmentVariable(FixedHome);
        Environment.SetEnvironmentVariable(FixedHome, TestFolders.Create("unity-live-home-"));
        MainWindow window = Ui.Keeping(project, settings);
        try
        {
            App.Run.UnityExportDialog dialog = Exporting(window);
            Assert.Equal([("Assets/Scenes/Main.unity", true), ("Assets/Scenes/Menu.unity", false)], dialog.Scenes);
            foreach (UnityPlatformSupport refused in judged.Where(p => p.Support != UnityPlayerSupport.Builds))
            {
                Assert.True(dialog.Choose(refused.Platform.Name));
                Ui.Settle();
                Assert.Equal(Refusals.UnityPlayerRefused(refused, unity.Version)!.Shown, dialog.Problem);
            }
            foreach (UnityPlatformSupport builds in judged.Where(p => p.Support == UnityPlayerSupport.Builds && !p.Platform.RunsHere))
            {
                App.Run.BuildOutcome other = Ui.Await(window.Builds.ExportUnityAsync(new App.Run.UnityExportRequest(project, builds.Platform, null, true,
                    UnityPlatforms.DefaultFolder(project, builds.Platform))), $"the export of {builds.Platform.Name}'s player", TimeSpan.FromMinutes(10));
                Assert.True(other.Succeeded, $"{builds.Platform.Name}'s player, which Unity {unity.Version} builds on CoreCLR here, was not exported: {other.Message.English}");
            }

            // This machine's player, of both scenes with the second first, debugged once built: Debug takes a development build.
            Assert.True(dialog.Choose(here.Name));
            Ui.Settle();
            Assert.Null(dialog.Problem);
            Assert.Equal(App.Run.LaunchWords.UnityBuildsPlayer(version: unity.Version, platform: here.Name).Shown, dialog.PlatformSaid);
            Ui.Click(CheckRows.BoxOf(dialog.SceneList, 1)!);
            dialog.SceneList.SelectedIndex = 1;
            Ui.Click(dialog.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == SettingsWords.MoveUp.Shown));
            Assert.Equal([("Assets/Scenes/Menu.unity", true), ("Assets/Scenes/Main.unity", true)], dialog.Scenes);
            dialog.OnceBox.SelectedIndex = (int)App.Run.UnityAfterExport.Debug;
            Ui.Click(dialog.DevelopmentBox);
            Assert.Equal(App.Run.LaunchWords.DebugNeedsDevelopment.Shown, dialog.Problem);
            Ui.Click(dialog.DevelopmentBox);
            Assert.Null(dialog.Problem);
            // A player of another system starts nothing here: the greyed box shows Nothing, and this machine's gives Debug back.
            UnityPlatform elsewhere = UnityPlatforms.All.First(p => !p.RunsHere);
            Assert.True(dialog.Choose(elsewhere.Name));
            Ui.Settle();
            Assert.True(!dialog.OnceBox.IsEnabled && dialog.OnceBox.SelectedIndex == (int)App.Run.UnityAfterExport.Nothing,
                $"Once built, greyed for {elsewhere.Name}'s player, still showed {dialog.OnceBox.SelectedItem} where nothing will start");
            Assert.True(dialog.Choose(here.Name));
            Ui.Settle();
            Assert.Equal(App.Run.UnityAfterExport.Debug, dialog.Then);
            window.Debugger.Breakpoints.Toggle(boot, 9);
            Ui.ClickButton(dialog, App.Run.LaunchWords.ExportButton.Shown);
            Ui.WaitFor(() => window.LastPublish is not null, () => $"the export to start ({window.Status})");
            App.Run.BuildOutcome exported = Ui.Await(window.LastPublish!, "the export of this machine's player and its debugging", TimeSpan.FromMinutes(10));
            window.BottomPanel.Build.Flush();
            string built = window.BottomPanel.Build.Document.Snapshot.ToString();
            Assert.True(exported.Succeeded, $"This machine's player was not exported: {exported.Message.English}\n{string.Join('\n', built.Split('\n').TakeLast(30))}");
            Assert.Contains("Passenger's player: ", built, StringComparison.Ordinal);
            Assert.True(PathNames.Same(exported.Published!, UnityPlatforms.DefaultFolder(project, here)), $"The player went to {exported.Published}");
            Ui.WaitFor(() => window.Debugger.Stop is { Top.Line: 10 }, () => $"the exported player to stop at Boot.cs:10: {window.Debugger.Stop?.Top?.Line} {Ui.Said(window)}",
                TimeSpan.FromMinutes(2));
            Assert.Equal("0", Evaluate(window, "Begun"));
            Ui.Run(window, App.AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the player's debugging to end", TimeSpan.FromMinutes(1));
        }
        finally
        {
            window.Close();
            Ui.Settle();
        }

        // The folder's next window opens the dialog on what this one's closed with.
        MainWindow next = Ui.Keeping(project, settings);
        try
        {
            App.Run.UnityExportDialog again = Exporting(next);
            Assert.True(again.Platform == here && again.Then == App.Run.UnityAfterExport.Debug && again.DevelopmentBox.IsChecked == true
                && again.FolderBox.Text == PathNames.Relative(UnityPlatforms.DefaultFolder(project, here), project),
                $"The folder's next window opened the Export dialog on {again.Platform?.Name}, {again.Then}, {again.FolderBox.Text}, not on the export it closed with");
            Assert.Equal([("Assets/Scenes/Menu.unity", true), ("Assets/Scenes/Main.unity", true)], again.Scenes);
            again.Close();
        }
        finally
        {
            next.Close();
            Ui.Settle();
            Environment.SetEnvironmentVariable(FixedHome, home);
        }
    }

    /// <summary>Two empty scenes, Main and Menu, in the build's list in that order, Main alone enabled.</summary>
    internal static void WriteScenes(string project)
    {
        TestFolders.Write(project, "Assets/Scenes/Main.unity", EmptyScene);
        TestFolders.Write(project, "Assets/Scenes/Main.unity.meta", "fileFormatVersion: 2\nguid: 4e4508acddf1a4db3975c1aa8e47a182\nDefaultImporter:\n  externalObjects: {}\n");
        TestFolders.Write(project, "Assets/Scenes/Menu.unity", EmptyScene);
        TestFolders.Write(project, "Assets/Scenes/Menu.unity.meta", "fileFormatVersion: 2\nguid: 880b40399baa34d8fb6e2291fbc50af2\nDefaultImporter:\n  externalObjects: {}\n");
        TestFolders.Write(project, "ProjectSettings/EditorBuildSettings.asset", "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1045 &1\nEditorBuildSettings:\n  m_ObjectHideFlags: 0\n"
            + "  serializedVersion: 2\n  m_Scenes:\n  - enabled: 1\n    path: Assets/Scenes/Main.unity\n    guid: 4e4508acddf1a4db3975c1aa8e47a182\n"
            + "  - enabled: 0\n    path: Assets/Scenes/Menu.unity\n    guid: 880b40399baa34d8fb6e2291fbc50af2\n  m_configObjects: {}\n");
    }

    /// <summary>Publish's Export dialog over the window's Unity project, once Unity's build support is read, held to the
    /// dialogs' rule.</summary>
    private static App.Run.UnityExportDialog Exporting(MainWindow window)
    {
        Assert.True(window.Perform(App.AppActions.Publish));
        Ui.WaitFor(() => window.UnityExportDialog is { IsRead: true }, "the Export dialog, Unity's build support read", TimeSpan.FromMinutes(1));
        return DialogButtonsTests.Check(window.UnityExportDialog!);
    }

    /// <summary>A package of a registry the manifest names, stood in for here over npm's protocol: fetched by the editor as it
    /// opens the project, its update from the Unity Packages window written into the manifest and resolved by the editor
    /// linked, which fetches the new version, and Undo putting the manifest back, which the editor resolves again.</summary>
    [AvaloniaFact]
    public void A_package_updated_from_the_Unity_Packages_window_is_resolved_and_fetched_by_the_editor_and_Undo_takes_it_back()
    {
        UnityEditor unity = Installed();
        using StandInPackages registry = new("com.passenger-test.kit", "1.0.0", "1.1.0");
        string project = Made(unity, $$"""
            {
              "dependencies": { "com.passenger-test.kit": "1.0.0" },
              "scopedRegistries": [ { "name": "Stand-in", "url": "{{registry.Root}}", "scopes": [ "com.passenger-test" ] } ]
            }
            """);
        TestFolders.Write(project, "Assets/Editor/LiveScene.cs", KeepNew + "\n");
        string manifest = Path.Combine(project, "Packages", UnityManifest.File);
        string written = File.ReadAllText(manifest);
        (MainWindow window, Process started, string stop) = Linked(unity, project);
        using Process editor = started;
        try
        {
            Ui.WaitFor(() => Locked(project) == "1.0.0", () => $"the editor to fetch the kit 1.0.0 as it opened the project: {Locked(project) ?? "not locked"}; asked {string.Join(", ", registry.Asked)}", TimeSpan.FromMinutes(2));
            Assert.True(window.Perform(App.AppActions.ShowUnityPackages));
            App.ToolWindows.UnityPackagesView view = window.UnityPackages;
            view.ShowTab(updates: true);
            Ui.WaitFor(() => view.Rows is [{ MovesTo: "1.1.0" }], () => $"the Updates tab to offer the kit 1.1.0: {string.Join(", ", view.Rows.Select(r => $"{r.Name} {r.MovesTo}"))}; {view.ListSays}; {view.Status}");
            Assert.True(window.Perform(App.AppActions.UnityPackagesUpdateAll));
            Ui.WaitFor(() => view.Status == App.Packages.UnityPackagesWords.Resolved.Shown, () => $"the editor to resolve the update: {view.Status}");
            Ui.WaitFor(() => Locked(project) == "1.1.0" && registry.Asked.Any(a => a.EndsWith("-1.1.0.tgz", StringComparison.Ordinal)),
                () => $"the editor to fetch the kit 1.1.0: {Locked(project) ?? "not locked"}; asked {string.Join(", ", registry.Asked)}", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => view.Rows.Count == 0 && view.ListSays == App.ToolWindows.ToolWindowWords.EveryPackageUpToDate.Shown,
                () => $"the Updates tab to list nothing once the editor resolved: {string.Join(", ", view.Rows.Select(r => $"{r.Name} {r.Version}"))}; {view.ListSays}");

            // Undo in the manifest's own editor, which has no step of its own, reaches the change.
            Assert.Null(window.OpenFile(manifest));
            Ui.Settle();
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllText(manifest) == written && Locked(project) == "1.0.0",
                () => $"Undo to put the kit back at 1.0.0 and the editor to resolve it: {Locked(project) ?? "not locked"}\n{File.ReadAllText(manifest)}", TimeSpan.FromMinutes(2));
        }
        finally
        {
            Quit(window, editor, stop);
        }
        PackageSaidNothing(project);
    }

    /// <summary>The version the project's lock file says the editor resolved the kit at, or null.</summary>
    private static string? Locked(string project) => File.Exists(UnityManifest.LockIn(project))
        ? UnityPackagesLock.Read(File.ReadAllText(UnityManifest.LockIn(project))).GetValueOrDefault("com.passenger-test.kit")?.Version : null;

    /// <summary>A registry of one package at some versions over npm's protocol, as Unity's Package Manager reads one: its
    /// document naming each version's tarball and its SHA-1, and each tarball a package.json under package/; each path
    /// asked recorded.</summary>
    private sealed class StandInPackages : IDisposable
    {
        private readonly StandInHttp http;
        private readonly string name;
        private readonly Dictionary<string, byte[]> tarballs = [];
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> asked = new();

        public StandInPackages(string name, params string[] versions)
        {
            this.name = name;
            foreach (string version in versions)
            {
                tarballs[$"/{name}/-/{name}-{version}.tgz"] = Tarball(name, version);
            }
            http = new StandInHttp(AnswerAsync, keepAlive: true);
        }

        public string Root => http.Root;

        public IReadOnlyList<string> Asked => [.. asked];

        public void Dispose() => http.Dispose();

        private Task AnswerAsync(StandInHttp.Exchange exchange)
        {
            asked.Enqueue(exchange.Path);
            string path = exchange.Path.Split('?')[0];
            if (tarballs.TryGetValue(path, out byte[]? tarball))
            {
                // Unity's Package Manager asks a tarball's length first, which has no body.
                return exchange.Method == "HEAD" ? exchange.HeadAsync(200, "application/octet-stream", tarball.Length) : exchange.ReplyAsync(200, "application/octet-stream", tarball);
            }
            if (path != "/" + name)
            {
                return exchange.ReplyAsync(404, "application/json", "{}");
            }
            System.Text.Json.Nodes.JsonObject versions = [];
            foreach ((string at, byte[] bytes) in tarballs)
            {
                string version = at[(at.LastIndexOf('-') + 1)..^".tgz".Length];
                versions[version] = new System.Text.Json.Nodes.JsonObject
                {
                    ["name"] = name, ["version"] = version, ["displayName"] = "Kit", ["description"] = "A kit", ["unity"] = "7000.0",
                    ["dist"] = new System.Text.Json.Nodes.JsonObject { ["tarball"] = Root + at, ["shasum"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(bytes)) },
                };
            }
            System.Text.Json.Nodes.JsonObject document = new() { ["name"] = name, ["dist-tags"] = new System.Text.Json.Nodes.JsonObject { ["latest"] = versions.Last().Key }, ["versions"] = versions };
            return exchange.ReplyAsync(200, "application/json", document.ToJsonString());
        }

        /// <summary>A package's tarball as npm packs one: its package.json under package/, gzipped.</summary>
        private static byte[] Tarball(string name, string version)
        {
            using MemoryStream packed = new();
            using (System.IO.Compression.GZipStream zipped = new(packed, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            using (System.Formats.Tar.TarWriter tar = new(zipped, System.Formats.Tar.TarEntryFormat.Ustar, leaveOpen: true))
            {
                byte[] json = System.Text.Encoding.UTF8.GetBytes($$"""{ "name": "{{name}}", "version": "{{version}}", "displayName": "Kit", "description": "A kit", "unity": "7000.0" }""");
                tar.WriteEntry(new System.Formats.Tar.UstarTarEntry(System.Formats.Tar.TarEntryType.RegularFile, "package/package.json") { DataStream = new MemoryStream(json) });
            }
            return packed.ToArray();
        }
    }

    /// <summary>Keeps the editor up as <see cref="Keep"/> does, opening the scene a template's project starts with.</summary>
    private const string KeepNew = """
        using System.IO;
        using UnityEditor.SceneManagement;

        public static partial class LiveKeep
        {
            public static void Open()
            {
                const string path = "Assets/Scenes/SampleScene.unity";
                if (File.Exists(path))
                {
                    EditorSceneManager.OpenScene(path);
                }
            }
        }
        """;

    /// <summary>New Solution's Unity 7 Project, made by the Unity editor installed here from its first template with nothing
    /// shown: it opens as its folder with Passenger's package and Unity's MSBuild projects, which Passenger leaves Unity to
    /// build; each script New Item offers in it is written with a .meta of an id of its own, one command of Undo, and the
    /// editor compiles them all; the editor linked plays the template's scene from here; and Settings' Unity page shows the
    /// editor and the package installed.</summary>
    [AvaloniaFact]
    public void A_Unity_project_made_from_New_Project_opens_compiles_each_new_script_and_plays_from_here()
    {
        UnityEditor unity = Installed();
        string place = PathNames.Canonical(TestFolders.Create("unity-new-"));
        MainWindow window = new() { Width = 1400, Height = 900, StateFolder = TestFolders.Create("unity-new-state-"), Autosaves = false };
        window.Show();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.KeepLayout();
        window.ApplySettings(window.Settings with { UnityEditor = unity.Executable });
        Process? started = null;
        string stop = Path.Combine(TestFolders.Create("unity-new-stop-"), "stop");
        try
        {
            NewProjectDialog dialog = window.ShowNewSolution();
            Ui.WaitFor(() => dialog.TemplatesRead.IsCompleted, "dotnet new's templates to be read", TimeSpan.FromMinutes(3));
            dialog.Folder = place;
            dialog.SolutionName = "Orbit";
            Ui.Click(dialog.FamilyRow("Unity 7 Project") ?? throw new InvalidOperationException($"New Solution lists no Unity 7 Project: [{string.Join(", ", dialog.Families.Select(f => f.Name))}]"));
            Ui.WaitFor(() => dialog.Command.Contains(unity.Version, StringComparison.Ordinal), () => $"the dialog to say Unity {unity.Version} makes the project: {dialog.Command}");
            Assert.False(dialog.AsksProjectName, "A Unity project, its folder alone, asked a project's name");
            Assert.Contains("Template", dialog.OptionLabels);
            DialogButtonsTests.Check(dialog);
            // Unity makes the project for a minute or more, which the window is never quiet through.
            Ui.Click(dialog.CreateButton, settle: false);
            Ui.PumpUntil(() => !dialog.IsVisible || dialog.Problem is not null, "Unity to make the project", TimeSpan.FromMinutes(20));
            Assert.True(dialog.Problem is null, $"Unity made no project: {dialog.Problem}");

            string project = Path.Combine(place, "Orbit");
            Ui.WaitFor(() => window.Folder == project, () => $"the Unity project to open ({window.Folder}; {window.Status})", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Session.Workspace?.Unity == project, () => $"the folder to be read as a Unity project: {window.Status}", TimeSpan.FromMinutes(2));
            Assert.True(File.Exists(Path.Combine(UnityPackage.FolderIn(project), UnityPackage.Manifest)) && File.Exists(Path.Combine(UnityPackage.FolderIn(project), UnityPackage.Manifest + ".meta")),
                "Unity made the project without Passenger's package taken in as its own");
            Assert.True(File.Exists(Path.Combine(project, "Orbit.slnx")), "Unity made the project without the solution its MSBuild compilation writes");
            Assert.Equal(Refusals.UnityCompiles.Shown, window.Actions.WhyNot(App.AppActions.Build, window.Actions.Context())?.Shown);

            // Each script New Item offers, with its .meta, one command; those for the editor alone in an Editor folder made for them.
            string scripts = Path.Combine(project, "Assets", "Scripts");
            string editors = Path.Combine(scripts, "Editor");
            Directory.CreateDirectory(scripts);
            IReadOnlyList<ProjectTemplate> offered = App.Templates.OwnTemplates.UnityScriptsIn(project);
            (string Kind, string Name, string Folder)[] made = [("MonoBehaviour", "Orbiter", scripts), ("ScriptableObject", "OrbitStats", scripts), ("Editor", "OrbiterEditor", editors),
                ("EditorWindow", "OrbitWindow", editors)];
            foreach ((string kind, string name, string folder) in made)
            {
                Assert.Null(window.CreateOwn(scripts, name, offered.Single(t => t.Name == kind).Own!)?.Shown);
                string file = Path.Combine(folder, name + ".cs");
                Assert.True(File.Exists(file), $"The {kind} script was not made at {file}");
                Assert.Matches("^fileFormatVersion: 2\\nguid: [0-9a-f]{32}$", File.ReadAllText(file + ".meta"));
                App.Editors.CommandHistory.Command? command = window.EditorArea.Commands.ToUndo(null);
                Assert.Equal(App.WindowWords.NewFileCommand(name + ".cs").English, command?.Name.English);
                Assert.Equal([file, file + ".meta"], command!.Created.Select(c => c.Path).Order(StringComparer.Ordinal));
                if (kind == "Editor")
                {
                    Assert.True(command.Created.Single(c => c.Path == file).Folders.Contains(editors),
                        "The Editor folder made for the script is no part of its command, so Undo leaves it behind");
                }
            }
            // A place the person names outside an Editor folder is taken, the status bar saying what a player build leaves out.
            Assert.Null(window.CreateOwn(Path.Combine(project, "Assets"), "Tools/ToolWindow", offered.Single(t => t.Name == "EditorWindow").Own!)?.Shown);
            Assert.True(File.Exists(Path.Combine(project, "Assets", "Tools", "ToolWindow.cs")), "The EditorWindow was not made where its name said");
            Assert.Equal(App.WindowWords.EditorScriptOutsideEditor(name: "ToolWindow.cs", folder: UnityScripts.EditorFolder).Shown, window.Status);
            Directory.Delete(Path.Combine(project, "Assets", "Tools"), recursive: true);

            // The editor linked: it compiles every script with no error, and Run plays the template's scene from here.
            TestFolders.Write(project, "Assets/Editor/LiveKeep.cs", Keep + "\n");
            TestFolders.Write(project, "Assets/Editor/LiveScene.cs", KeepNew + "\n");
            string log = Path.Combine(project, "Logs", "live.log");
            started = Ui.Await(ChildProcesses.StartAsync(LiveStart(unity, project, stop, log)), "the Unity Editor to start");
            Ui.WaitFor(() => window.UnityEditorsLinked == 1 || !DotnetProcesses.Runs(started), () => $"the Unity Editor to link: {Ui.Said(window)}", TimeSpan.FromMinutes(10));
            Assert.True(window.UnityEditorsLinked == 1, "The Unity Editor quit before it linked");
            string[] errors = [.. File.ReadLines(log).Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"\.cs\(\d+,\d+\): error ")).Distinct()];
            Assert.True(errors.Length == 0, $"A script New Item made does not compile in Unity:\n{string.Join('\n', errors)}");
            Assert.True(window.SelectConfiguration($"Orbit: {App.Run.RunConfiguration.UnityEditorName}"));
            Ui.Launched(window, window.RunAsync(), "Run in Unity Editor", TimeSpan.FromMinutes(5));
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Main Camera"),
                () => $"the editor to play the template's scene: {string.Join(", ", window.LiveTree.Rows.Select(r => r.Element.Name))}; {Ui.Said(window)}", TimeSpan.FromMinutes(3));
            Ui.Run(window, App.AppActions.Stop);

            // Settings' Unity page: the editor and Passenger's package as the project has it.
            SettingsDialog settings = window.ShowSettings();
            settings.Page = SettingsDialog.UnityPage;
            Ui.Settle();
            Assert.Equal([SettingsWords.UnityEditorLabel.Shown, SettingsWords.UnityPackageLabel.Shown], settings.Shown);
            string installed = SettingsWords.UnityPackageInstalled(project: "Orbit", version: UnityPackage.VersionIn(UnityPackageFiles.Carried.Single(c => c.Name == UnityPackage.Manifest).Text) ?? "?").Shown;
            Ui.WaitFor(() => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(settings).OfType<Avalonia.Controls.TextBlock>().Any(t => t.Text == installed),
                $"the Unity page to say '{installed}'");
            DialogButtonsTests.Check(settings).Close();
        }
        finally
        {
            if (started is not null)
            {
                Quit(window, started, stop);
                started.Dispose();
            }
            else
            {
                window.Close();
            }
        }
    }

    /// <summary>The editor's start in batch mode on a project, keeping on until its stop file is there, its log where given.</summary>
    private static ProcessStartInfo LiveStart(UnityEditor unity, string project, string stop, string log, params string[] flags)
    {
        ProcessStartInfo start = ChildProcesses.Command(unity.Executable, ["-batchmode", UnityPrograms.ProjectFlag, project, "-executeMethod", "LiveKeep.Open", "-logFile", log, .. flags], project);
        start.Environment[FixedHome] = TestFolders.Create("unity-live-home-");
        start.Environment["LIVE_KEEP_STOP"] = stop;
        start.Environment["LIVE_KEEP_UNTIL"] = DateTimeOffset.UtcNow.AddMinutes(40).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return start;
    }

    /// <summary>The editor's log, once it quit, holds no compiler warning or error of Passenger's package and none of its
    /// warnings that the project has no Visual Studio Editor package to write its projects, where Unity writes them itself.</summary>
    internal static void PackageSaidNothing(string project)
    {
        string[] said = [.. File.ReadLines(Path.Combine(project, "Logs", "live.log")).Where(line =>
            (line.Contains(UnityPackage.Name, StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(line, @"\.cs\(\d+,\d+\): (warning|error) "))
            || line.Contains("Passenger reads the solution and projects", StringComparison.Ordinal)).Distinct()];
        Assert.True(said.Length == 0, $"Passenger's package left the person's Unity console its own warnings:\n{string.Join('\n', said)}");
    }

    /// <summary>The Unity 7 editor installed here; the test skips where there is none.</summary>
    internal static UnityEditor Installed()
    {
        UnityEditor? unity = UnityEditors.Installed().FirstOrDefault(e => e.Version.StartsWith("7000.", StringComparison.Ordinal));
        if (unity is null)
        {
            Assert.Skip($"No Unity 7 editor is installed in {string.Join(" or ", UnityEditors.Folders)}");
        }
        return unity;
    }

    /// <summary>A project of the test's own for the editor, its packages those <paramref name="manifest"/> names and Passenger's,
    /// a Mover among its scripts and the script keeping the editor up.</summary>
    private static string Made(UnityEditor unity, string manifest)
    {
        string project = PathNames.Canonical(TestFolders.Create("unity-live-"));
        TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {unity.Version}\n");
        TestFolders.Write(project, "ProjectSettings/ProjectSettings.asset", Settings + "\n");
        TestFolders.Write(project, "Packages/manifest.json", manifest);
        foreach ((string file, string text) in UnityPackageFiles.Carried)
        {
            TestFolders.Write(UnityPackage.FolderIn(project), file, text);
        }
        TestFolders.Write(project, "Assets/Scripts/Mover.cs", Mover + "\n");
        TestFolders.Write(project, "Assets/Editor/LiveKeep.cs", Keep + "\n");
        return project;
    }

    /// <summary>A window open on the project and the editor started on it in batch mode with <paramref name="flags"/>, once it
    /// has linked to the window; its stop file, which ends it.</summary>
    private static (MainWindow Window, Process Editor, string Stop) Linked(UnityEditor unity, string project, params string[] flags)
    {
        string stop = Path.Combine(TestFolders.Create("unity-live-stop-"), "stop");
        MainWindow window = new() { Width = 1400, Height = 900, StateFolder = TestFolders.Create("unity-live-state-"), Autosaves = false };
        window.Show();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.KeepLayout();
        window.OpenFolder(project);
        Ui.Settle();
        string log = Path.Combine(project, "Logs", "live.log");
        Process editor = Ui.Await(ChildProcesses.StartAsync(LiveStart(unity, project, stop, log, flags)), "the Unity Editor to start");
        Ui.WaitFor(() => window.UnityEditorsLinked == 1 || !DotnetProcesses.Runs(editor), () => $"the Unity Editor to import the project and link: {Ui.Said(window)}", TimeSpan.FromMinutes(10));
        if (window.UnityEditorsLinked != 1)
        {
            Quit(window, editor, stop);
            editor.Dispose();
            Assert.Fail($"The Unity Editor quit before it linked: {string.Join('\n', File.ReadLines(log).Where(l => l.Contains("error", StringComparison.Ordinal)).Distinct().Take(5))}");
        }
        return (window, editor, stop);
    }

    /// <summary>The editor told to quit by its stop file, ended where it has not within two minutes, and the window closed.</summary>
    private static void Quit(MainWindow window, Process editor, string stop)
    {
        File.WriteAllText(stop, "stop");
        if (!Ui.Await(Waiting.Within(editor.WaitForExitAsync(), TimeSpan.FromMinutes(2)), "the Unity Editor to quit"))
        {
            ChildProcesses.Kill(editor);
        }
        window.Close();
    }

    /// <summary>The typed editor of a kind a property's row shows in the Live Visual Tree, or null.</summary>
    private static T? RowEditor<T>(MainWindow window, string property) where T : Avalonia.Controls.Control =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.LiveDetails.PropertyList).OfType<Avalonia.Controls.Control>()
            .Where(row => row.DataContext is Passenger.Inspector.PropertyValue { Name: var name } && name == property)
            .SelectMany(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants).OfType<T>().FirstOrDefault(c => c.IsEffectivelyVisible);

    /// <summary>What a property's row in the Live Visual Tree shows, each control's kind and whether it is seen.</summary>
    private static IEnumerable<string> RowEditors(MainWindow window, string property) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.LiveDetails.PropertyList).OfType<Avalonia.Controls.Control>()
            .Where(row => row.DataContext is Passenger.Inspector.PropertyValue { Name: var name } && name == property)
            .Select(c => $"{c.GetType().Name}{(c.IsEffectivelyVisible ? "" : "(hidden)")}").Distinct();

    private static string Evaluate(MainWindow window, string expression) =>
        Ui.Await(window.Debugger.Session!.EvaluateAsync(expression, (Passenger.App.Debugging.LiveFrame)window.BottomPanel.Debug.Frames[0], Dap.EvaluateContexts.Watch), expression).Result;
}
