using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A Unity project's scenes and prefabs read as Unity reads them, written here as Unity 7 wrote them (no Unity
/// needed), its engine stood in for by the few classes its scripts name: Find Usages of a script lists each object running
/// it by its .meta's guid, Go to Declaration from a scene's reference opens the script, a stored field's rename keeps its
/// values under the old name with [FormerlySerializedAs] or, asked, writes the scene and prefab anew, a method a UnityEvent
/// calls renamed follows into its calls, each one step of Undo, and Structure shows a scene's GameObjects and components;
/// a base class's field found on a derived script's objects, a nested field's key reached and renamed, an animation event's
/// and a prefab instance's change of a call followed, a fetched package's script opened read-only, and a scene coloured.</summary>
public sealed class UnityAssetTests(UnityAssetTests.Project project) : IClassFixture<UnityAssetTests.Project>
{
    private const string MoverGuid = "17d3ec1c2fd9541fba4eb0331ef754dd";
    private const string EnemyGuid = "d06d275d75aec4cb0a761ffdd6cd7f49";

    private const string Mover = """
        using UnityEngine;
        using UnityEngine.Events;

        public class Mover : MonoBehaviour
        {
            public int speed = 3;

            public UnityEvent onLanded;

            public void Jump()
            {
            }
        }

        """;

    /// <summary>The few classes of Unity's the scripts name, so the project compiles without Unity.</summary>
    private const string Engine = """
        namespace UnityEngine
        {
            public class Component
            {
                public bool CompareTag(string tag) => false;
            }

            public class MonoBehaviour : Component
            {
            }
        }

        namespace UnityEngine.Events
        {
            public class UnityEvent
            {
            }
        }

        namespace UnityEngine.Serialization
        {
            [System.AttributeUsage(System.AttributeTargets.Field, AllowMultiple = true)]
            public sealed class FormerlySerializedAsAttribute(string oldName) : System.Attribute
            {
                public string OldName { get; } = oldName;
            }
        }

        """;

    /// <summary>A script naming a tag its project lacks.</summary>
    private const string Spotter = """
        using UnityEngine;

        public class Spotter : MonoBehaviour
        {
            public bool Sees() => CompareTag("Enemyy");
        }

        """;

    private const string HeroGuid = "a1b2c3d4e5f60718293a4b5c6d7e8f90";
    private const string RunGuid = "0f1e2d3c4b5a69788796a5b4c3d2e1f0";
    private const string ControllerGuid = "11112222333344445555666677778888";
    private const string ButtonGuid = "4e29b1a8efbd4b44bb3f3716e73f07ff";
    private const string ActionsGuid = "81d86b491b4e64a5193f2414736d6310";

    /// <summary>A base class of scripts, a [Serializable] class of data, and a script deriving from the first holding the second.</summary>
    private const string Actor = """
        using UnityEngine;

        public class Actor : MonoBehaviour
        {
            public int health = 5;

            public void Die()
            {
            }
        }

        """;

    private const string Stats = """
        [System.Serializable]
        public class Stats
        {
            public int hp = 10;
        }

        """;

    private const string Hero = """
        public class Hero : Actor
        {
            public Stats stats;
        }

        """;

    /// <summary>A fetched package's script, as Unity keeps it under Library/PackageCache.</summary>
    private const string Button = """
        namespace UnityEngine.UI
        {
            public class Button : UnityEngine.MonoBehaviour
            {
            }
        }

        """;

    /// <summary>An Input System actions asset of one action, Player/Jump.</summary>
    private const string Actions = """{ "name": "Controls", "maps": [ { "name": "Player", "id": "a1", "actions": [ { "name": "Jump", "type": "Button", "id": "11111111-1111-4111-8111-111111111111" } ], "bindings": [] } ], "controlSchemes": [] }""";

    private const string Head = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n";

    /// <summary>A Hero storing its base class's field and a Stats, its UnityEvent calling Die, its Animator playing Run, a
    /// button of a fetched package, and an Enemy prefab's instance changing a call's method and its target.</summary>
    private const string Arena = Head + $$"""
        --- !u!1 &100
        GameObject:
          m_Component:
          - component: {fileID: 101}
          - component: {fileID: 102}
          - component: {fileID: 103}
          - component: {fileID: 104}
          m_Name: Hero
          m_TagString: Untagged
        --- !u!4 &101
        Transform:
          m_GameObject: {fileID: 100}
          m_Children: []
          m_Father: {fileID: 0}
        --- !u!114 &102
        MonoBehaviour:
          m_GameObject: {fileID: 100}
          m_Script: {fileID: 11500000, guid: {{HeroGuid}}, type: 3}
          m_Name:
          m_EditorClassIdentifier: Assembly-CSharp::Hero
          health: 5
          stats:
            hp: 10
          jump: {fileID: 5887583268848220854, guid: {{ActionsGuid}}, type: 3}
          fire: {fileID: -42, guid: {{ActionsGuid}}, type: 3}
          onFell:
            m_PersistentCalls:
              m_Calls:
              - m_Target: {fileID: 102}
                m_TargetAssemblyTypeName: Hero, Assembly-CSharp
                m_MethodName: Die
        --- !u!95 &103
        Animator:
          m_GameObject: {fileID: 100}
          m_Controller: {fileID: 9100000, guid: {{ControllerGuid}}, type: 2}
        --- !u!114 &104
        MonoBehaviour:
          m_GameObject: {fileID: 100}
          m_Script: {fileID: 11500000, guid: {{ButtonGuid}}, type: 3}
          m_Name:
          m_EditorClassIdentifier: UnityEngine.UI::UnityEngine.UI.Button
        --- !u!1001 &200
        PrefabInstance:
          m_Modification:
            m_TransformParent: {fileID: 0}
            m_Modifications:
            - target: {fileID: 2847316308664064229, guid: {{EnemyGuid}}, type: 3}
              propertyPath: onLanded.m_PersistentCalls.m_Calls.Array.data[0].m_MethodName
              value: Jump
              objectReference: {fileID: 0}
            - target: {fileID: 2847316308664064229, guid: {{EnemyGuid}}, type: 3}
              propertyPath: onLanded.m_PersistentCalls.m_Calls.Array.data[0].m_Target
              value:
              objectReference: {fileID: 2847316308664064229, guid: {{EnemyGuid}}, type: 3}
          m_SourcePrefab: {fileID: 100100000, guid: {{EnemyGuid}}, type: 3}

        """;

    /// <summary>An asset with comments, words, escapes, and a single-quoted and a plain value Unity wrapped over two lines.</summary>
    private const string Notes = Head + """
        --- !u!114 &11400000
        MonoBehaviour:
          m_Name: Notes
          # a note kept beside the values
          speed: 3 # trailing
          ready: true
          owner: null
          line: "Tab\tthen \"quoted\""
          text: 'A long line Unity wraps
            word: goes on here'
          plain: A plain value Unity wraps
            onto a line that says key: value
          after: 1

        """;

    private const string Run = Head + """
        --- !u!74 &7400000
        AnimationClip:
          m_Name: Run
          m_Events:
          - time: 0.5
            functionName: Die
            data:

        """;

    private const string Controller = Head + $$"""
        --- !u!91 &9100000
        AnimatorController:
          m_Name: Hero
        --- !u!1102 &110200000
        AnimatorState:
          m_Name: Run
          m_Motion: {fileID: 7400000, guid: {{RunGuid}}, type: 2}

        """;

    private const string Scene = Head + """
        --- !u!1 &22739350
        GameObject:
          m_Component:
          - component: {fileID: 22739351}
          m_Name: Eye
          m_TagString: Untagged
        --- !u!4 &22739351
        Transform:
          m_GameObject: {fileID: 22739350}
          m_Children: []
          m_Father: {fileID: 655319631}
        --- !u!1 &655319629
        GameObject:
          m_Component:
          - component: {fileID: 655319631}
          - component: {fileID: 655319630}
          m_Name: Player
          m_TagString: Untagged
        --- !u!114 &655319630
        MonoBehaviour:
          m_GameObject: {fileID: 655319629}
          m_Enabled: 1
          m_Script: {fileID: 11500000, guid: 17d3ec1c2fd9541fba4eb0331ef754dd, type: 3}
          m_Name:
          m_EditorClassIdentifier: Assembly-CSharp::Mover
          speed: 3
          onLanded:
            m_PersistentCalls:
              m_Calls:
              - m_Target: {fileID: 655319630}
                m_TargetAssemblyTypeName: Mover, Assembly-CSharp
                m_MethodName: Jump
                m_Mode: 0
        --- !u!4 &655319631
        Transform:
          m_GameObject: {fileID: 655319629}
          m_Children:
          - {fileID: 22739351}
          m_Father: {fileID: 0}
        --- !u!1001 &1060317208
        PrefabInstance:
          m_Modification:
            m_TransformParent: {fileID: 0}
            m_Modifications:
            - target: {fileID: 2847316308664064229, guid: d06d275d75aec4cb0a761ffdd6cd7f49, type: 3}
              propertyPath: speed
              value: 7
              objectReference: {fileID: 0}
          m_SourcePrefab: {fileID: 100100000, guid: d06d275d75aec4cb0a761ffdd6cd7f49, type: 3}
        --- !u!1660057539 &9223372036854775807
        SceneRoots:
          m_Roots:
          - {fileID: 655319631}
          - {fileID: 1060317208}

        """;

    private const string Prefab = Head + """
        --- !u!1 &4496289987747284826
        GameObject:
          m_Component:
          - component: {fileID: 1345916479221313670}
          - component: {fileID: 2847316308664064229}
          m_Name: Enemy
          m_TagString: Untagged
        --- !u!4 &1345916479221313670
        Transform:
          m_GameObject: {fileID: 4496289987747284826}
          m_Children: []
          m_Father: {fileID: 0}
        --- !u!114 &2847316308664064229
        MonoBehaviour:
          m_GameObject: {fileID: 4496289987747284826}
          m_Script: {fileID: 11500000, guid: 17d3ec1c2fd9541fba4eb0331ef754dd, type: 3}
          m_Name:
          m_EditorClassIdentifier: Assembly-CSharp::Mover
          speed: 5

        """;

    public sealed class Project : SharedProject
    {
        public Project() : base("unity-assets-")
        {
            TestFolders.Write(Folder, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
            TestFolders.Write(Folder, "Assembly-CSharp.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>{TestProjects.Framework}</TargetFramework>
                    <EnableDefaultItems>false</EnableDefaultItems>
                  </PropertyGroup>
                  <ItemGroup>
                    <Compile Include="Assets/**/*.cs" />
                  </ItemGroup>
                </Project>
                """);
            TestFolders.Write(Folder, "Assets/Scripts/Mover.cs", Mover);
            TestFolders.Write(Folder, "Assets/Scripts/Mover.cs.meta", $"fileFormatVersion: 2\nguid: {MoverGuid}");
            TestFolders.Write(Folder, "Assets/Engine/Engine.cs", Engine);
            TestFolders.Write(Folder, "Assets/Scripts/Spotter.cs", Spotter);
            TestFolders.Write(Folder, UnityProjectNames.TagManager, Head + "--- !u!78 &1\nTagManager:\n  serializedVersion: 3\n  tags:\n  - Enemy\n  layers:\n  - Default\n  - \n");
            TestFolders.Write(Folder, "Assets/Scenes/Main.unity", Scene);
            TestFolders.Write(Folder, "Assets/Scenes/Main.unity.meta", "fileFormatVersion: 2\nguid: 12625db4b32ea420ca800c3cb197e3da\nDefaultImporter:\n  externalObjects: {}\n");
            TestFolders.Write(Folder, "Assets/Prefabs/Enemy.prefab", Prefab);
            TestFolders.Write(Folder, "Assets/Prefabs/Enemy.prefab.meta", $"fileFormatVersion: 2\nguid: {EnemyGuid}\nPrefabImporter:\n  externalObjects: {{}}\n");
            TestFolders.Write(Folder, "Assets/Scripts/Actor.cs", Actor);
            TestFolders.Write(Folder, "Assets/Scripts/Actor.cs.meta", "fileFormatVersion: 2\nguid: 9a8b7c6d5e4f30211203f4e5d6c7b8a9");
            TestFolders.Write(Folder, "Assets/Scripts/Stats.cs", Stats);
            TestFolders.Write(Folder, "Assets/Scripts/Stats.cs.meta", "fileFormatVersion: 2\nguid: 5f4e3d2c1b0a99887766554433221100");
            TestFolders.Write(Folder, "Assets/Scripts/Hero.cs", Hero);
            TestFolders.Write(Folder, "Assets/Scripts/Hero.cs.meta", $"fileFormatVersion: 2\nguid: {HeroGuid}");
            TestFolders.Write(Folder, "Assets/Scenes/Arena.unity", Arena);
            TestFolders.Write(Folder, "Assets/Scenes/Big.unity", Big(10000));
            TestFolders.Write(Folder, "Assets/Data/Notes.asset", Notes);
            TestFolders.Write(Folder, "Assets/Scenes/Arena.unity.meta", "fileFormatVersion: 2\nguid: 77776666555544443333222211110000\n");
            TestFolders.Write(Folder, "Assets/Animations/Run.anim", Run);
            TestFolders.Write(Folder, "Assets/Animations/Run.anim.meta", $"fileFormatVersion: 2\nguid: {RunGuid}\n");
            TestFolders.Write(Folder, "Assets/Animations/Hero.controller", Controller);
            TestFolders.Write(Folder, "Assets/Animations/Hero.controller.meta", $"fileFormatVersion: 2\nguid: {ControllerGuid}\n");
            TestFolders.Write(Folder, "Assets/Input/Controls.inputactions", Actions);
            TestFolders.Write(Folder, "Assets/Input/Controls.inputactions.meta", $"fileFormatVersion: 2\nguid: {ActionsGuid}\n");
            TestFolders.Write(Folder, "Library/PackageCache/com.unity.ugui@1.0.0/Runtime/UI/Core/Button.cs", Button);
            TestFolders.Write(Folder, "Library/PackageCache/com.unity.ugui@1.0.0/Runtime/UI/Core/Button.cs.meta", $"fileFormatVersion: 2\nguid: {ButtonGuid}");
        }
    }

    /// <summary>A scene of many objects, each running a script the project lacks and storing a field of its own.</summary>
    private static string Big(int objects) => Head + string.Concat(Enumerable.Range(0, objects).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"--- !u!114 &{1000 + i}\nMonoBehaviour:\n  m_GameObject: {{fileID: 0}}\n  m_Script: {{fileID: 11500000, guid: 0000000000000000000000000000beef, type: 3}}\n  m_Name:\n  m_EditorClassIdentifier: Assembly-CSharp::Crate\n  crate: {i}\n")));

    private string ScenePath => project.PathOf("Assets/Scenes/Main.unity");

    private string PrefabPath => project.PathOf("Assets/Prefabs/Enemy.prefab");

    private string MoverPath => project.PathOf("Assets/Scripts/Mover.cs");

    private string ArenaPath => project.PathOf("Assets/Scenes/Arena.unity");

    private string RunPath => project.PathOf("Assets/Animations/Run.anim");

    [AvaloniaFact]
    public void A_Unity_projects_scenes_and_prefabs_are_read_as_Unity_reads_them()
    {
        // Its state kept, as a window does that lists itself for the project's Unity editors.
        MainWindow window = project.Open(MoverPath, state: TestFolders.Create("unity-assets-state-"), keepsLayout: true);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Flow.Step("Find Usages of a script lists each object running it by its metas guid", () => Find_Usages_of_a_script_lists_each_object_running_it_by_its_metas_guid(window));
            Flow.Step("Go to Declaration from a scenes script reference opens the script at its class", () => Go_to_Declaration_from_a_scenes_script_reference_opens_the_script_at_its_class(window));
            Flow.Step("Structure shows a scenes GameObjects with their components and a prefab instance", () => Structure_shows_a_scenes_GameObjects_with_their_components_and_a_prefab_instance(window));
            Flow.Step("A stored fields rename keeps its values under the old name by default", () => A_stored_fields_rename_keeps_its_values_under_the_old_name_by_default(window));
            Flow.Step("A stored fields rename asked to writes the scene and prefab anew in one step of Undo", () => A_stored_fields_rename_asked_to_writes_the_scene_and_prefab_anew_in_one_step_of_Undo(window));
            Flow.Step("A rename over a scene Unity holds unsaved asks the person and an agents is refused", () => A_rename_over_a_scene_Unity_holds_unsaved_asks_the_person_and_an_agents_is_refused(window));
            Flow.Step("A method a UnityEvent calls renamed follows into the call", () => A_method_a_UnityEvent_calls_renamed_follows_into_the_call(window));
            Flow.Step("A tag the project lacks is marked and the projects tags are offered", () => A_tag_the_project_lacks_is_marked_and_the_projects_tags_are_offered(window));
            Flow.Step("A members signpost waits for the scenes uses and never says no usages before", () => A_members_signpost_waits_for_the_scenes_uses_and_never_says_no_usages_before(window));
            Flow.Step("A field a base class declares is found on the objects of a script deriving from it", () => A_field_a_base_class_declares_is_found_on_the_objects_of_a_script_deriving_from_it(window));
            Flow.Step("A nested fields key leads to its field and its rename follows into the key", () => A_nested_fields_key_leads_to_its_field_and_its_rename_follows_into_the_key(window));
            Flow.Step("A method an animation event calls renamed follows into the clip and Go to Declaration leads back", () => A_method_an_animation_event_calls_renamed_follows_into_the_clip_and_Go_to_Declaration_leads_back(window));
            Flow.Step("Go to Declaration from a fetched packages script opens its source read only", () => Go_to_Declaration_from_a_fetched_packages_script_opens_its_source_read_only(window));
            Flow.Step("A scene is coloured as Unity writes it with no language server", () => A_scene_is_coloured_as_Unity_writes_it_with_no_language_server(window));
            Flow.Step("An actions reference is checked through the linked Unity Editor and left unsaid without one", () => An_actions_reference_is_checked_through_the_linked_Unity_Editor_and_left_unsaid_without_one(window));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Fix name violation at a method a UnityEvent calls writes the call's new name, and at a stored field keeps its
    /// values under the old one, as Rename there does (#3750).</summary>
    [AvaloniaFact]
    public void A_code_action_renaming_a_scripts_method_or_field_carries_it_into_the_assets_that_name_it()
    {
        project.Reset();
        string code = Mover.Replace("Jump", "jump", StringComparison.Ordinal);
        string scene = Scene.Replace("m_MethodName: Jump", "m_MethodName: jump", StringComparison.Ordinal);
        project.Write(".editorconfig", PascalNames);
        project.Rewrite("Assets/Scripts/Mover.cs", code);
        project.Rewrite("Assets/Scenes/Main.unity", scene);
        MainWindow window = project.Open(MoverPath);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string Code() => window.EditorArea.CodeEditor.Document.Snapshot.ToString();

        Assert.Equal("Jump", TypeRenameTests.FixName(window, "void ju"));
        Ui.WaitFor(() => Code() == Mover, () => $"the fix to rename the method ({window.Status}): {Code()}");
        Ui.Settle();
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        Assert.True(File.ReadAllText(ScenePath) == Scene, $"the UnityEvent calls the method by its old name ({window.Status}): {File.ReadAllText(ScenePath)}");

        Assert.Equal("Speed", TypeRenameTests.FixName(window, "int spe"));
        Ui.WaitFor(() => Code().Contains("public int Speed = 3;", StringComparison.Ordinal), () => $"the fix to rename the field ({window.Status}): {Code()}");
        Ui.Settle();
        Assert.True(Code().Contains("    [FormerlySerializedAs(\"speed\")]\n    public int Speed = 3;", StringComparison.Ordinal), $"the field renamed lost the values the scenes store under its old name: {Code()}");
        window.Close();
        project.Reset();
    }

    /// <summary>A naming rule by which a field's and a method's names begin in upper case.</summary>
    private const string PascalNames = """
        root = true

        [*.cs]
        dotnet_naming_symbols.named.applicable_kinds = field, method
        dotnet_naming_style.pascal.capitalization = pascal_case
        dotnet_naming_rule.pascal_named.symbols = named
        dotnet_naming_rule.pascal_named.style = pascal
        dotnet_naming_rule.pascal_named.severity = suggestion

        """;

    /// <summary>The line (from zero) of a text where a piece of it stands.</summary>
    private static int LineOf(string text, string piece) => text[..text.IndexOf(piece, StringComparison.Ordinal)].Count(c => c == '\n');

    private static string Listed(MainWindow window) => string.Join("; ", window.Find.Rows.Select(r => r.Usage).OfType<Usage>().Select(u => $"{Path.GetFileName(u.Path)}:{u.Line + 1}"));

    private void Find_Usages_of_a_script_lists_each_object_running_it_by_its_metas_guid(MainWindow window)
    {
        window.OpenFile(MoverPath);
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "class Mo");
        Ui.FindUsagesAtCaret(window);
        Ui.WaitFor(() => window.Find.Rows.Select(r => r.Usage).OfType<Usage>().Count(u => u.Path.EndsWith(".unity", StringComparison.Ordinal) || u.Path.EndsWith(".prefab", StringComparison.Ordinal)) == 2,
            () => $"Find Usages of Mover to list the scene's and the prefab's objects running it, by its .meta's guid ({window.Status}): {Listed(window)}");
        Usage[] inAssets = [.. window.Find.Rows.Select(r => r.Usage).OfType<Usage>().Where(u => !u.Path.EndsWith(".cs", StringComparison.Ordinal)).OrderBy(u => u.Path, StringComparer.Ordinal)];
        Assert.True(inAssets is [{ } prefab, { } scene] && PathNames.Same(prefab.Path, PrefabPath) && PathNames.Same(scene.Path, ScenePath)
            && prefab.Line == LineOf(Prefab, "m_Script") && scene.Line == LineOf(Scene, "m_Script"),
            $"Find Usages of Mover listed its uses in the assets at other places than their m_Script lines: {Listed(window)}");
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "class Mo");
        CodeEditsTests.AsksBeforeDeleting(window, Path.GetFileName(ScenePath));
    }

    private void Go_to_Declaration_from_a_scenes_script_reference_opens_the_script_at_its_class(MainWindow window)
    {
        window.OpenFile(ScenePath);
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "guid: 17d3ec");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => window.EditorArea.Active?.Path is { } open && PathNames.Same(open, MoverPath),
            () => $"Go to Declaration from the scene's m_Script to open Mover.cs ({window.Status}), at {window.EditorArea.Active?.Name}");
        Assert.True(window.EditorArea.CodeEditor.Selections.Primary.Caret is var caret && window.EditorArea.CodeEditor.Document.Snapshot.GetPosition(caret).Line == 3,
            $"Go to Declaration from the scene's reference opened Mover.cs away from its class: {window.EditorArea.CodeEditor.Document.Snapshot.GetPosition(window.EditorArea.CodeEditor.Selections.Primary.Caret)}");
    }

    private void Structure_shows_a_scenes_GameObjects_with_their_components_and_a_prefab_instance(MainWindow window)
    {
        window.OpenFile(ScenePath);
        Ui.Run(window, AppActions.ShowStructure, settle: false);
        StructureView structure = window.StructureView;
        (string, int)[] expected = [("Player", 0), ("Mover", 1), ("Eye", 1), ("Enemy", 0)];
        Ui.WaitFor(() => structure.Rows.Select(r => (r.Name, r.Depth)).SequenceEqual(expected),
            () => $"Structure to show the scene's Hierarchy: {string.Join(", ", structure.Rows.Select(r => $"{new string(' ', r.Depth)}{r.Name}{r.Detail?.English}"))} ({structure.Said})");
        Assert.True(structure.Rows[1].Detail?.English == ": MonoBehaviour" && structure.Rows[3].Detail?.English == Passenger.App.Unity.UnityWording.PrefabInstance.English,
            $"Structure did not say what the script's component and the prefab's instance are: {string.Join(", ", structure.Rows.Select(r => r.Detail?.English))}");
    }

    /// <summary>Rename's box on a field the assets store: its option, checked by default (Unity's own way of renaming one), and the box's.</summary>
    private static CheckBox Renaming(MainWindow window, string field)
    {
        Ui.PlaceAfter(window.EditorArea.CodeEditor, field);
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, AppActions.Rename, settle: false);
        Ui.PumpUntil(() => window.Assist.Renaming is not null, "Rename's box");
        string offered = AssistWords.KeepStoredValues.Shown;
        Ui.PumpUntil(() => window.GetVisualDescendants().OfType<CheckBox>().Any(c => c.IsEffectivelyVisible && (string?)c.Content == offered), "Rename's box to offer keeping the stored values");
        return window.GetVisualDescendants().OfType<CheckBox>().First(c => c.IsEffectivelyVisible && (string?)c.Content == offered);
    }

    private void A_stored_fields_rename_keeps_its_values_under_the_old_name_by_default(MainWindow window)
    {
        window.OpenFile(MoverPath);
        CheckBox option = Renaming(window, "int spe");
        Assert.True(option.IsChecked == true, "Keeping a stored field's values under its old name is not the default, as Unity's documentation renames one");
        window.KeyTextInput("pace");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        string code = window.EditorArea.Active?.Text.Snapshot.ToString() ?? string.Empty;
        Assert.True(code.Contains("using UnityEngine.Serialization;\n", StringComparison.Ordinal) && code.Contains("    [FormerlySerializedAs(\"speed\")]\n    public int pace = 3;", StringComparison.Ordinal),
            $"The field renamed did not keep its stored values under its old name: {code}");
        Assert.True(File.ReadAllText(ScenePath) == Scene && File.ReadAllText(PrefabPath) == Prefab, "The scene or prefab was written though their values were kept under the old name");
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Assert.True(window.EditorArea.Active?.Text.Snapshot.ToString() == Mover, $"Undo did not take the rename back whole: {window.EditorArea.Active?.Text.Snapshot}");
    }

    private void A_stored_fields_rename_asked_to_writes_the_scene_and_prefab_anew_in_one_step_of_Undo(MainWindow window)
    {
        window.OpenFile(MoverPath);
        CheckBox option = Renaming(window, "int spe");
        Ui.Click(option);
        window.KeyTextInput("pace");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        Assert.True(File.ReadAllText(ScenePath) == Scene.Replace("speed:", "pace:", StringComparison.Ordinal).Replace("propertyPath: speed", "propertyPath: pace", StringComparison.Ordinal)
            && File.ReadAllText(PrefabPath) == Prefab.Replace("speed:", "pace:", StringComparison.Ordinal),
            $"The scene and prefab were not written anew under the field's new name:\n{File.ReadAllText(ScenePath)}\n{File.ReadAllText(PrefabPath)}");
        Assert.DoesNotContain("FormerlySerializedAs", window.EditorArea.Active?.Text.Snapshot.ToString() ?? string.Empty, StringComparison.Ordinal);
        window.OpenFile(MoverPath);
        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        Assert.True(File.ReadAllText(ScenePath) == Scene && File.ReadAllText(PrefabPath) == Prefab && window.EditorArea.Active?.Text.Snapshot.ToString() == Mover,
            "Undo did not take the rename back in the code, the scene and the prefab at once");
        window.Assist.RenameSettings = window.Assist.RenameSettings with { KeepStoredValues = true };
    }

    /// <summary>With the scene unsaved in the linked Unity Editor, as its package tells, a stored field's rename asks before anything is
    /// written: declined, the code, scene and prefab are as they were; an agent's is refused, asking nobody; once Unity saved it
    /// nothing is asked. The editor says so in its hello too (#4260).</summary>
    private void A_rename_over_a_scene_Unity_holds_unsaved_asks_the_person_and_an_agents_is_refused(MainWindow window)
    {
        Func<string, string, string, Task<bool>> agrees = window.Confirm;
        List<string> asked = [];
        window.Confirm = (title, _, _) =>
        {
            asked.Add(title);
            return Task.FromResult(false);
        };
        string question = Passenger.App.Unity.UnityWording.WriteOverAsked.Shown;
        Ui.WaitFor(() => UnityEditorStandIn.ListingOf(project.Folder) is not null, () => $"the window to list itself for the Unity project's editors: {Ui.Said(window)}");
        try
        {
            using (UnityEditorStandIn editor = Linked("Assets/Scenes/Main.unity"))
            {
                Ui.WaitFor(() => window.EditorArea.HeldElsewhere(ScenePath) is not null, "the scene to be held by the editor linked");
                Renamed();
                Ui.WaitFor(() => asked.Count > 0, () => $"the rename to ask before it writes what Unity holds ({window.Status})");
                Ui.Settle();
                Assert.True(asked.SequenceEqual([question]) && AsItWas(), $"The rename declined asked [{string.Join("; ", asked)}] and left ({window.Status}):\n{File.ReadAllText(ScenePath)}\n{File.ReadAllText(PrefabPath)}\n{File.ReadAllText(MoverPath)}");

                Passenger.App.Mcp.AgentCall call = Passenger.App.Mcp.AgentCall.Begin(null, null, null, "rename", "Rename", "a test's agent", "the test", traced: false);
                try
                {
                    Task<string> renamed = new Passenger.App.Mcp.PassengerTools(window).Rename("pace", symbol: "Mover.speed");
                    Ui.WaitFor(() => renamed.IsCompleted, "an agent's rename to be answered", TimeSpan.FromMinutes(1));
                    string refused = Refusals.HeldInUnity(Passenger.App.Unity.UnityWording.UnsavedIn("Main.unity")).English;
                    Assert.True(renamed.IsFaulted && renamed.Exception!.InnerException!.Message.Contains(refused, StringComparison.Ordinal),
                        $"An agent's rename over the scene Unity holds was not refused saying why: {(renamed.IsFaulted ? renamed.Exception!.InnerException!.Message : Ui.Await(renamed, "the rename's answer"))}");
                }
                finally
                {
                    Ui.Await(call.DisposeAsync().AsTask().ContinueWith(_ => true, TaskScheduler.Default), "the agent's call to end");
                }
                Assert.True(asked.Count == 1 && AsItWas(), $"The agent's rename asked [{string.Join("; ", asked)}] or changed a file");

                // Saved in Unity, nothing is held any more.
                Ui.Await(Waiting.Apart(async () =>
                {
                    await editor.TellAsync("unsaved", new System.Text.Json.Nodes.JsonObject { ["paths"] = new System.Text.Json.Nodes.JsonArray() });
                    return true;
                }), "the editor to tell its scene saved");
                Ui.WaitFor(() => window.EditorArea.HeldElsewhere(ScenePath) is null, "the scene saved in Unity to be held no more");
                Renamed();
                Ui.Settle();
                Ui.Run(window, AppActions.SaveAll);
                Ui.WaitFor(() => File.ReadAllText(ScenePath).Contains("pace:", StringComparison.Ordinal), () => $"the rename to write the scene Unity saved ({window.Status}; asked {string.Join("; ", asked)})");
                window.Confirm = agrees;
                Ui.Run(window, AppActions.FocusExplorer);
                Ui.Run(window, EditorActions.Undo);
                Ui.Settle();
                Ui.Run(window, AppActions.SaveAll);
                Ui.Settle();
                Assert.True(asked.Count == 1 && AsItWas(), $"A rename of a scene Unity saved asked [{string.Join("; ", asked)}], or Undo left it ({window.Status})");
            }
        }
        finally
        {
            window.Confirm = agrees;
            window.Assist.RenameSettings = window.Assist.RenameSettings with { KeepStoredValues = true };
        }

        UnityEditorStandIn Linked(string unsaved) => Ui.Await(Waiting.Apart(() => UnityEditorStandIn.ConnectAsync(UnityEditorStandIn.ListingOf(project.Folder)!.Value, project.Folder, unsaved: [unsaved])),
            "the Unity Editor's package to link");

        void Renamed()
        {
            window.OpenFile(MoverPath);
            CheckBox option = Renaming(window, "int spe");
            if (option.IsChecked == true)
            {
                Ui.Click(option);
            }
            window.KeyTextInput("pace");
            Ui.Press(window, "ENTER");
        }

        bool AsItWas() => File.ReadAllText(ScenePath) == Scene && File.ReadAllText(PrefabPath) == Prefab && window.EditorArea.Find(MoverPath)?.Text.Snapshot.ToString() == Mover;
    }

    private void A_method_a_UnityEvent_calls_renamed_follows_into_the_call(MainWindow window)
    {
        window.OpenFile(MoverPath);
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "void Ju");
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, AppActions.Rename, settle: false);
        Ui.PumpUntil(() => window.Assist.Renaming is not null, "Rename's box");
        window.KeyTextInput("Leap");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        Assert.True(File.ReadAllText(ScenePath) == Scene.Replace("m_MethodName: Jump", "m_MethodName: Leap", StringComparison.Ordinal),
            $"The UnityEvent's call did not follow its method's rename: {File.ReadAllText(ScenePath)}");
        Assert.True(File.ReadAllText(ArenaPath) == Arena.Replace("value: Jump", "value: Leap", StringComparison.Ordinal),
            $"A prefab instance's change of a call's method did not follow its rename: {File.ReadAllText(ArenaPath)}");
        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        Assert.True(File.ReadAllText(ScenePath) == Scene && File.ReadAllText(ArenaPath) == Arena, "Undo did not take the calls' rename back with the method's");
    }

    private void A_tag_the_project_lacks_is_marked_and_the_projects_tags_are_offered(MainWindow window)
    {
        window.OpenFile(project.PathOf("Assets/Scripts/Spotter.cs"));
        string lacking = Passenger.App.Unity.UnityWording.NoTag(Words.Verbatim("Enemyy")).Shown;
        Ui.WaitFor(() => window.EditorArea.Active!.Markers.Any(m => m.Kind == Passenger.Editor.MarkerKind.Warning && m.Message == lacking
                && window.EditorArea.Active.Text.Snapshot.GetText(m.Range.Start, m.Range.Length) == "Enemyy"),
            () => $"the tag TagManager.asset lacks to be marked: {string.Join("; ", window.EditorArea.Active!.Markers.Select(m => m.Message))}", TimeSpan.FromMinutes(1));
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "CompareTag(\"");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Enemy") && window.Assist.CompletionLabels.Contains("Untagged"),
            () => $"the project's tags and Unity's own to be offered in CompareTag's string: {string.Join(", ", window.Assist.CompletionLabels)}");
        Ui.Press(window, "ESCAPE");
    }

    private void A_field_a_base_class_declares_is_found_on_the_objects_of_a_script_deriving_from_it(MainWindow window)
    {
        window.OpenFile(project.PathOf("Assets/Scripts/Actor.cs"));
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "int heal");
        Ui.FindUsagesAtCaret(window);
        Ui.WaitFor(() => window.Find.Rows.Select(r => r.Usage).OfType<Usage>().Any(u => PathNames.Same(u.Path, ArenaPath)),
            () => $"Find Usages of Actor.health to list the Hero's stored value, its script deriving from Actor ({window.Status}): {Listed(window)}");
        Assert.True(window.Find.Rows.Select(r => r.Usage).OfType<Usage>().Single(u => PathNames.Same(u.Path, ArenaPath)).Line == LineOf(Arena, "health: 5"),
            $"Find Usages of Actor.health listed the Hero's object away from its key: {Listed(window)}");
    }

    private void A_nested_fields_key_leads_to_its_field_and_its_rename_follows_into_the_key(MainWindow window)
    {
        window.OpenFile(ArenaPath);
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "    h");
        Ui.Run(window, AppActions.GoToDeclaration);
        string stats = project.PathOf("Assets/Scripts/Stats.cs");
        Ui.WaitFor(() => window.EditorArea.Active?.Path is { } open && PathNames.Same(open, stats),
            () => $"Go to Declaration from the Hero's stats.hp to open Stats.cs ({window.Status}), at {window.EditorArea.Active?.Name}");
        Assert.True(window.EditorArea.CodeEditor.Document.Snapshot.GetPosition(window.EditorArea.CodeEditor.Selections.Primary.Caret).Line == LineOf(Stats, "public int hp"),
            "Go to Declaration from a nested key opened its class away from its field");
        CheckBox option = Renaming(window, "int h");
        Ui.Click(option);
        window.KeyTextInput("vigor");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        Assert.True(File.ReadAllText(ArenaPath) == Arena.Replace("    hp: 10", "    vigor: 10", StringComparison.Ordinal),
            $"The Hero's stored stats did not follow the nested field's rename: {File.ReadAllText(ArenaPath)}");
        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        Assert.True(File.ReadAllText(ArenaPath) == Arena && File.ReadAllText(stats) == Stats, "Undo did not take the nested field's rename back in the code and the scene at once");
        window.Assist.RenameSettings = window.Assist.RenameSettings with { KeepStoredValues = true };
    }

    private void A_method_an_animation_event_calls_renamed_follows_into_the_clip_and_Go_to_Declaration_leads_back(MainWindow window)
    {
        window.OpenFile(RunPath);
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "functionName: Di");
        Ui.Run(window, AppActions.GoToDeclaration);
        string actor = project.PathOf("Assets/Scripts/Actor.cs");
        Ui.WaitFor(() => window.EditorArea.Active?.Path is { } open && PathNames.Same(open, actor),
            () => $"Go to Declaration from Run.anim's event to open the method the Hero inherits from Actor ({window.Status}), at {window.EditorArea.Active?.Name}");
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "void Di");
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, AppActions.Rename, settle: false);
        Ui.PumpUntil(() => window.Assist.Renaming is not null, "Rename's box");
        window.KeyTextInput("Fall");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        Assert.True(File.ReadAllText(RunPath) == Run.Replace("functionName: Die", "functionName: Fall", StringComparison.Ordinal)
            && File.ReadAllText(ArenaPath) == Arena.Replace("m_MethodName: Die", "m_MethodName: Fall", StringComparison.Ordinal),
            $"The animation event and the Hero's UnityEvent did not follow the inherited method's rename:\n{File.ReadAllText(RunPath)}\n{File.ReadAllText(ArenaPath)}");
        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        Assert.True(File.ReadAllText(RunPath) == Run && File.ReadAllText(ArenaPath) == Arena, "Undo did not take the event's rename back with the method's");
    }

    private void Go_to_Declaration_from_a_fetched_packages_script_opens_its_source_read_only(MainWindow window)
    {
        window.OpenFile(ArenaPath);
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "guid: 4e29b1");
        Ui.Run(window, AppActions.GoToDeclaration);
        string button = project.PathOf("Library/PackageCache/com.unity.ugui@1.0.0/Runtime/UI/Core/Button.cs");
        Ui.WaitFor(() => window.EditorArea.Active?.Path is { } open && PathNames.Same(open, button),
            () => $"Go to Declaration from the Button's script reference to open the package's Button.cs ({window.Status}), at {window.EditorArea.Active?.Name}");
        Assert.True(window.EditorArea.CodeEditor.Document.Snapshot.GetPosition(window.EditorArea.CodeEditor.Selections.Primary.Caret).Line == LineOf(Button, "public class Button"),
            "Go to Declaration from a package script's guid opened its source away from its class");
        Assert.True(window.EditorArea.Active!.Text.IsReadOnly, "A fetched package's source opened for editing, which Unity puts back as it was");
    }

    private void A_scene_is_coloured_as_Unity_writes_it_with_no_language_server(MainWindow window)
    {
        window.OpenFile(ArenaPath);
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument scene = window.EditorArea.Active!;
        Assert.True(scene.Language == Passenger.Languages.Language.UnityAsset && scene.Language.Service == Passenger.Languages.LanguageService.None,
            $"A scene opened as {scene.Language.Name}, not a Unity asset that no language server serves");
        Passenger.Text.TextSnapshot text = scene.Text.Snapshot;
        IReadOnlyList<SyntaxSpan> spans = window.EditorArea.CodeEditor.Highlighter!.GetSpans(text, 0, text.Length);
        TokenKind KindAt(string piece) => spans.FirstOrDefault(s => s.Start <= Arena.IndexOf(piece, StringComparison.Ordinal) && Arena.IndexOf(piece, StringComparison.Ordinal) < s.End).Kind;
        Assert.True(KindAt("MonoBehaviour:") == TokenKind.Class && KindAt("m_Name: Hero") == TokenKind.YamlKey && KindAt("Hero\n") == TokenKind.String
            && KindAt(HeroGuid) == Passenger.Languages.UnityAssetColours.Guid && KindAt("11500000") == TokenKind.Number && KindAt("%YAML") == TokenKind.Preprocessor,
            $"The scene's header, type, keys, values or a reference's guid were not coloured as Unity writes them: {string.Join(", ", spans.Take(40))}");
        window.OpenFile(project.PathOf("Assets/Data/Notes.asset"));
        Ui.Settle();
        Passenger.Text.TextSnapshot notes = window.EditorArea.Active!.Text.Snapshot;
        IReadOnlyList<SyntaxSpan> noted = window.EditorArea.CodeEditor.Highlighter!.GetSpans(notes, notes.GetLineStart(notes.GetLineFromOffset(Notes.IndexOf("word:", StringComparison.Ordinal))), 10);
        IReadOnlyList<SyntaxSpan> all = window.EditorArea.CodeEditor.Highlighter.GetSpans(notes, 0, notes.Length);
        TokenKind NotedAt(string piece, IReadOnlyList<SyntaxSpan> from) => from.FirstOrDefault(s => s.Start <= Notes.IndexOf(piece, StringComparison.Ordinal) && Notes.IndexOf(piece, StringComparison.Ordinal) < s.End).Kind;
        Assert.True(NotedAt("word:", noted) == TokenKind.String && NotedAt("goes", noted) == TokenKind.String && NotedAt("word:", all) == TokenKind.String && NotedAt("after", all) == TokenKind.YamlKey
            && NotedAt("key: value", all) == TokenKind.String && NotedAt("plain", all) == TokenKind.YamlKey,
            "A quoted or plain value Unity wrapped onto a second line had its words there coloured as a key and a value, asked alone or with the lines before");
        Assert.True(NotedAt("# a note", all) == TokenKind.Comment && NotedAt("# trailing", all) == TokenKind.Comment && NotedAt("3 #", all) == TokenKind.Number
            && NotedAt("true", all) == TokenKind.Text && NotedAt("null", all) == TokenKind.Text && NotedAt("\\t", all) == TokenKind.StringEscape
            && NotedAt("\\\"quoted", all) == TokenKind.StringEscape && NotedAt("then", all) == TokenKind.String,
            $"A comment, true or null (plain, as YAML's grammar draws them), or a double-quoted value's escapes were not coloured as YAML's: {string.Join(", ", all.Take(60))}");
    }

    private void An_actions_reference_is_checked_through_the_linked_Unity_Editor_and_left_unsaid_without_one(MainWindow window)
    {
        window.OpenFile(ArenaPath);
        Passenger.App.Workspace.OpenDocument scene = window.EditorArea.Active!;
        string Marks() => string.Join("; ", scene.Markers.Select(m => $"{m.Kind} {scene.Text.Snapshot.GetText(m.Range.Start, m.Range.Length)}: {m.Message}"));
        Ui.Settle();
        Assert.True(scene.Markers.Count == 0, $"With no Unity Editor linked, a reference into Controls.inputactions was marked, though only the editor knows what it names: {Marks()}");
        Ui.WaitFor(() => UnityEditorStandIn.ListingOf(project.Folder) is not null, () => $"the window to list itself for the Unity project's editors: {Ui.Said(window)}");
        using UnityEditorStandIn editor = Ui.Await(Waiting.Apart(() => UnityEditorStandIn.ConnectAsync(UnityEditorStandIn.ListingOf(project.Folder)!.Value, project.Folder)), "the Unity Editor's package to link");
        editor.Results["objects"] = () => new System.Text.Json.Nodes.JsonObject
        {
            ["path"] = "Assets/Input/Controls.inputactions",
            ["objects"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["id"] = "5887583268848220854", ["name"] = "Player/Jump", ["type"] = "InputActionReference" }),
        };
        // The editor linked before its answer was set: asked again as the actions asset is written, as Unity writes it again.
        TestFolders.Write(project.Folder, "Assets/Input/Controls.inputactions", Actions);
        string missing = Passenger.App.Unity.UnityWording.NoActionReferenced("Controls.inputactions").Shown;
        Ui.WaitFor(() => scene.Markers.Count == 1 && scene.Markers[0] is { Kind: Passenger.Editor.MarkerKind.Warning } mark && mark.Message == missing
                && scene.Text.Snapshot.GetText(mark.Range.Start, mark.Range.Length).Contains("fileID: -42", StringComparison.Ordinal),
            () => $"the linked editor's import to leave only the reference naming no action marked: {Marks()} (asked {string.Join(", ", editor.Asked)})");
    }

    /// <summary>A member a scene alone uses: its signpost says "…" while the scenes are read (held here as a large scene
    /// holds them), the server's count of no uses never shown as its count, then the scene's use.</summary>
    private void A_members_signpost_waits_for_the_scenes_uses_and_never_says_no_usages_before(MainWindow window)
    {
        using CheckHold reading = window.Session.UnityAssets.HoldNextRead();
        window.OpenFile(project.PathOf("Assets/Scripts/Actor.cs"));
        CodeEditor editor = window.EditorArea.CodeEditor;
        int line = LineOf(Actor, "public int health");
        string Counted() => editor.RowsAbove.Where(r => editor.Document.Snapshot.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Select(w => w.Text).FirstOrDefault() ?? string.Empty;
        // The signposts count while the scenes are read, so the window is not quiet until they are: it is pumped, not settled.
        Ui.PumpUntil(() => reading.Reached, "health's signpost to ask the scenes for its uses once the server counted");
        Ui.Hold(TimeSpan.FromMilliseconds(300), "the rows the server's counts set to be drawn");
        Assert.True(Counted() == "…", $"While the scenes were read, health's signpost said '{Counted()}', as if the Hero's stored value were no use of it");
        reading.Dispose();
        Ui.WaitFor(() => Counted() == "1 usage", () => $"health's signpost to count the Hero's stored value once the scenes are read: it says '{Counted()}'");
    }
}
