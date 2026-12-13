using Passenger.Workspace;

namespace Passenger.UnitTests.Unity;

/// <summary>Unity's text-serialized assets read as Unity 7 wrote these (a scene, a prefab, its variant, a prefab nesting it and
/// a ScriptableObject's asset, trimmed of properties nothing here reads): each object's GameObject, transform, script, stored
/// fields, UnityEvent calls and prefab instance's changes, and a script's uses by its .meta's guid, its fields' and its
/// methods', followed through prefabs as Unity follows them.</summary>
public sealed class UnityAssetsTests
{
    private const string Mover = "17d3ec1c2fd9541fba4eb0331ef754dd";
    private const string Enemy = "d06d275d75aec4cb0a761ffdd6cd7f49";
    private const string SquadGuid = "5d1b5c1f0e9a4c4e8b2c0a7f3e6d9b21";

    private const string Head = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n";

    /// <summary>A Mover with a UnityEvent calling its Jump and Say, its child Eye, a button calling Jump, and an Enemy prefab's
    /// instance changing its speed.</summary>
    private const string Scene = Head + """
        --- !u!1 &22739350
        GameObject:
          m_ObjectHideFlags: 0
          serializedVersion: 6
          m_Component:
          - component: {fileID: 22739351}
          m_Layer: 0
          m_Name: Eye
          m_TagString: Untagged
        --- !u!4 &22739351
        Transform:
          m_GameObject: {fileID: 22739350}
          m_Children: []
          m_Father: {fileID: 655319631}
        --- !u!114 &365473565
        MonoBehaviour:
          m_GameObject: {fileID: 365473563}
          m_Script: {fileID: 11500000, guid: 4e29b1a8efbd4b44bb3f3716e73f07ff, type: 3}
          m_Name:
          m_EditorClassIdentifier: UnityEngine.UI::UnityEngine.UI.Button
          m_OnClick:
            m_PersistentCalls:
              m_Calls:
              - m_Target: {fileID: 655319630}
                m_TargetAssemblyTypeName: Mover, Assembly-CSharp
                m_MethodName: Jump
                m_Mode: 0
                m_CallState: 2
        --- !u!1 &655319629
        GameObject:
          serializedVersion: 6
          m_Component:
          - component: {fileID: 655319631}
          - component: {fileID: 655319630}
          m_Layer: 0
          m_Name: Player
          m_TagString: Enemy
        --- !u!114 &655319630
        MonoBehaviour:
          m_GameObject: {fileID: 655319629}
          m_Enabled: 1
          m_Script: {fileID: 11500000, guid: 17d3ec1c2fd9541fba4eb0331ef754dd, type: 3}
          m_Name:
          m_EditorClassIdentifier: Assembly-CSharp::Mover
          speed: 3
          jumpHeight: 2
          onLanded:
            m_PersistentCalls:
              m_Calls:
              - m_Target: {fileID: 655319630}
                m_TargetAssemblyTypeName: Mover, Assembly-CSharp
                m_MethodName: Jump
                m_Mode: 0
              - m_Target: {fileID: 655319630}
                m_TargetAssemblyTypeName: Mover, Assembly-CSharp
                m_MethodName: Say
                m_Mode: 5
                m_Arguments:
                  m_StringArgument: landed
          target: {fileID: 22739351}
          words:
          - a
          - b
        --- !u!4 &655319631
        Transform:
          m_GameObject: {fileID: 655319629}
          m_Children:
          - {fileID: 22739351}
          m_Father: {fileID: 0}
        --- !u!1001 &1060317208
        PrefabInstance:
          serializedVersion: 2
          m_Modification:
            serializedVersion: 3
            m_TransformParent: {fileID: 0}
            m_Modifications:
            - target: {fileID: 1345916479221313670, guid: d06d275d75aec4cb0a761ffdd6cd7f49, type: 3}
              propertyPath: m_LocalPosition.x
              value: 0
              objectReference: {fileID: 0}
            - target: {fileID: 2847316308664064229, guid: d06d275d75aec4cb0a761ffdd6cd7f49, type: 3}
              propertyPath: speed
              value: 7
              objectReference: {fileID: 0}
            m_RemovedComponents: []
          m_SourcePrefab: {fileID: 100100000, guid: d06d275d75aec4cb0a761ffdd6cd7f49, type: 3}
        --- !u!1660057539 &9223372036854775807
        SceneRoots:
          m_Roots:
          - {fileID: 655319631}
          - {fileID: 1060317208}

        """;

    private const string EnemyPrefab = Head + """
        --- !u!1 &4496289987747284826
        GameObject:
          m_Component:
          - component: {fileID: 1345916479221313670}
          - component: {fileID: 2847316308664064229}
          m_Name: Enemy
          m_TagString: Enemy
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
          onLanded:
            m_PersistentCalls:
              m_Calls: []

        """;

    /// <summary>A prefab nesting an Enemy: its instance and the stub of the Enemy's transform Unity writes under its own id.</summary>
    private const string Squad = Head + """
        --- !u!1001 &5790444751620684921
        PrefabInstance:
          m_Modification:
            m_TransformParent: {fileID: 1676155704964705975}
            m_Modifications:
            - target: {fileID: 4496289987747284826, guid: d06d275d75aec4cb0a761ffdd6cd7f49, type: 3}
              propertyPath: m_Name
              value: Enemy
          m_SourcePrefab: {fileID: 100100000, guid: d06d275d75aec4cb0a761ffdd6cd7f49, type: 3}
        --- !u!4 &4825164149446446335 stripped
        Transform:
          m_CorrespondingSourceObject: {fileID: 1345916479221313670, guid: d06d275d75aec4cb0a761ffdd6cd7f49, type: 3}
          m_PrefabInstance: {fileID: 5790444751620684921}

        """;

    /// <summary>A scene instancing the Squad, changing its Enemy's speed by the id the Enemy's Mover has inside the Squad.</summary>
    private static string SquadScene => Head + $$"""
        --- !u!1001 &700
        PrefabInstance:
          m_Modification:
            m_TransformParent: {fileID: 0}
            m_Modifications:
            - target: {fileID: {{UnityAssetFile.InstancedId(5790444751620684921, 2847316308664064229)}}, guid: {{SquadGuid}}, type: 3}
              propertyPath: speed
              value: 11
          m_SourcePrefab: {fileID: 100100000, guid: {{SquadGuid}}, type: 3}

        """;

    private const string Settings = Head + """
        --- !u!114 &11400000
        MonoBehaviour:
          m_GameObject: {fileID: 0}
          m_Script: {fileID: 11500000, guid: b531701b42d3f435892798bf34843c48, type: 3}
          m_Name: Settings
          m_EditorClassIdentifier: Assembly-CSharp::Settings
          title: Game
          mover: {fileID: 0}

        """;

    [Fact]
    public void Unitys_assets_are_read_as_Unity_writes_them() => Cases.All(
        ("A scenes objects are read with their GameObjects transforms scripts fields calls and changes", A_scenes_objects_are_read_with_their_GameObjects_transforms_scripts_fields_calls_and_changes),
        ("A scripts uses are found by its metas guid in every asset", A_scripts_uses_are_found_by_its_metas_guid_in_every_asset),
        ("A fields uses are its keys and the prefab instances changes of it followed into nested prefabs", A_fields_uses_are_its_keys_and_the_prefab_instances_changes_of_it_followed_into_nested_prefabs),
        ("A methods uses are the UnityEvent calls whose target runs its script", A_methods_uses_are_the_UnityEvent_calls_whose_target_runs_its_script),
        ("A metas guid is read and a text that is no Unity serialization holds no objects", A_metas_guid_is_read_and_a_text_that_is_no_Unity_serialization_holds_no_objects),
        ("A projects tags layers scenes inputs and actions are read from its settings as Unity writes them", A_projects_tags_layers_scenes_inputs_and_actions_are_read_from_its_settings_as_Unity_writes_them),
        ("An objects keys are read by their property paths nested lists and quoted lines too", An_objects_keys_are_read_by_their_property_paths_nested_lists_and_quoted_lines_too),
        ("A fields uses are found on each script storing it nested ones under their holders", A_fields_uses_are_found_on_each_script_storing_it_nested_ones_under_their_holders),
        ("A methods uses take in a prefab instances change of a call and the events of the clips its objects play", A_methods_uses_take_in_a_prefab_instances_change_of_a_call_and_the_events_of_the_clips_its_objects_play));

    private const string HeroGuid = "a1b2c3d4e5f60718293a4b5c6d7e8f90";
    private const string RunGuid = "0f1e2d3c4b5a69788796a5b4c3d2e1f0";
    private const string ControllerGuid = "11112222333344445555666677778888";
    private const string ButtonGuid = "4e29b1a8efbd4b44bb3f3716e73f07ff";

    /// <summary>A Hero storing a field its base class declares, a [Serializable] Stats, a list of waves, and a UnityEvent
    /// calling Die, an Animator playing its controller, and an Enemy prefab's instance changing a call's method and its target.</summary>
    private const string Arena = Head + $$"""
        --- !u!1 &100
        GameObject:
          m_Component:
          - component: {fileID: 101}
          - component: {fileID: 102}
          - component: {fileID: 103}
          m_Name: Hero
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
            motto: 'Never: give
              up: ever'
            luck: 1
          waves:
          - count: 3
            hp: 4
          - count: 5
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
        --- !u!1001 &200
        PrefabInstance:
          m_Modification:
            m_TransformParent: {fileID: 0}
            m_Modifications:
            - target: {fileID: 2847316308664064229, guid: {{Enemy}}, type: 3}
              propertyPath: onLanded.m_PersistentCalls.m_Calls.Array.data[0].m_MethodName
              value: Jump
              objectReference: {fileID: 0}
            - target: {fileID: 2847316308664064229, guid: {{Enemy}}, type: 3}
              propertyPath: onLanded.m_PersistentCalls.m_Calls.Array.data[0].m_Target
              value:
              objectReference: {fileID: 2847316308664064229, guid: {{Enemy}}, type: 3}
            - target: {fileID: 2847316308664064229, guid: {{Enemy}}, type: 3}
              propertyPath: stats.hp
              value: 8
              objectReference: {fileID: 0}
          m_SourcePrefab: {fileID: 100100000, guid: {{Enemy}}, type: 3}

        """;

    /// <summary>A clip whose events call Die and Step, played by the Hero's controller; one calling Die no Animator plays.</summary>
    private const string Run = Head + """
        --- !u!74 &7400000
        AnimationClip:
          m_Name: Run
          m_Events:
          - time: 0.5
            functionName: Die
            data:
          - time: 0.75
            functionName: Step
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

    private static UnityAssets Arenas() => new("/p",
        new Dictionary<string, UnityAssetFile>
        {
            ["/p/Assets/Arena.unity"] = UnityAssetFile.Parse(Arena),
            ["/p/Assets/Enemy.prefab"] = UnityAssetFile.Parse(EnemyPrefab),
            ["/p/Assets/Run.anim"] = UnityAssetFile.Parse(Run),
            ["/p/Assets/Idle.anim"] = UnityAssetFile.Parse(Run.Replace("m_Name: Run", "m_Name: Idle", StringComparison.Ordinal)),
            ["/p/Assets/Hero.controller"] = UnityAssetFile.Parse(Controller),
        },
        new Dictionary<string, string>
        {
            ["/p/Assets/Mover.cs.meta"] = Mover,
            ["/p/Assets/Hero.cs.meta"] = HeroGuid,
            ["/p/Assets/Enemy.prefab.meta"] = Enemy,
            ["/p/Assets/Run.anim.meta"] = RunGuid,
            ["/p/Assets/Hero.controller.meta"] = ControllerGuid,
        },
        new Dictionary<string, string> { [Mover] = "/p/Assets/Mover.cs", [HeroGuid] = "/p/Assets/Hero.cs", [Enemy] = "/p/Assets/Enemy.prefab", [RunGuid] = "/p/Assets/Run.anim", [ControllerGuid] = "/p/Assets/Hero.controller" },
        new Dictionary<string, string>(),
        new Dictionary<string, string> { [ButtonGuid] = "/p/Library/PackageCache/com.unity.ugui@1.0.0/Runtime/Button.cs" });

    private static UnityAssets Assets() => new("/p",
        new Dictionary<string, UnityAssetFile>
        {
            ["/p/Assets/Main.unity"] = UnityAssetFile.Parse(Scene),
            ["/p/Assets/Enemy.prefab"] = UnityAssetFile.Parse(EnemyPrefab),
            ["/p/Assets/Squad.prefab"] = UnityAssetFile.Parse(Squad),
            ["/p/Assets/Squads.unity"] = UnityAssetFile.Parse(SquadScene),
            ["/p/Assets/Settings.asset"] = UnityAssetFile.Parse(Settings),
        },
        new Dictionary<string, string>
        {
            ["/p/Assets/Mover.cs.meta"] = Mover,
            ["/p/Assets/Enemy.prefab.meta"] = Enemy,
            ["/p/Assets/Squad.prefab.meta"] = SquadGuid,
        },
        new Dictionary<string, string> { [Mover] = "/p/Assets/Mover.cs", [Enemy] = "/p/Assets/Enemy.prefab", [SquadGuid] = "/p/Assets/Squad.prefab" },
        new Dictionary<string, string>());

    private static string At(string text, UnityUse use) => text.Substring(use.Start, use.Length);

    private static string Line(string text, int at) => text[text.LastIndexOf('\n', at)..text.IndexOf('\n', at)].Trim();

    private static void A_scenes_objects_are_read_with_their_GameObjects_transforms_scripts_fields_calls_and_changes()
    {
        UnityAssetFile scene = UnityAssetFile.Parse(Scene);
        Assert.True(scene.Objects.Select(o => $"{o.ClassId}&{o.FileId}:{o.Type}").SequenceEqual(["1&22739350:GameObject", "4&22739351:Transform", "114&365473565:MonoBehaviour",
            "1&655319629:GameObject", "114&655319630:MonoBehaviour", "4&655319631:Transform", "1001&1060317208:PrefabInstance", "1660057539&9223372036854775807:SceneRoots"]),
            $"A scene's documents were not each read as the object Unity heads it with: {string.Join(", ", scene.Objects.Select(o => $"{o.ClassId}&{o.FileId}:{o.Type}"))}");
        UnityObject player = scene.Find(655319629)!;
        Assert.True(player is { Name: "Player", Tag: "Enemy", Components: [655319631, 655319630] } && Scene.Substring(player.NameStart, 6) == "Player",
            $"A GameObject's name, tag or components were misread, so the outline names it wrongly: {player.Name}, {player.Tag}, [{string.Join(", ", player.Components)}]");
        UnityObject transform = scene.Find(655319631)!;
        Assert.True(transform is { GameObject: 655319629, Father: 0, Children: [22739351], IsTransform: true } && scene.Find(22739351) is { Father: 655319631 },
            "A transform's GameObject, parent or children were misread, so the outline nests the Hierarchy wrongly");
        UnityObject mover = scene.Find(655319630)!;
        Assert.True(mover.Script is { FileId: UnityAssetFile.ScriptFileId, Guid: Mover } script && Scene.Substring(script.GuidStart, 32) == Mover
            && mover.ClassIdentifier == "Assembly-CSharp::Mover" && scene.Find(365473565)?.ClassIdentifier == "UnityEngine.UI::UnityEngine.UI.Button",
            $"A MonoBehaviour's script was not read where its guid stands, so Go to Declaration and Find Usages miss it: {mover.Script}");
        Assert.True(mover.Fields.Select(f => f.Name).SequenceEqual(["speed", "jumpHeight", "onLanded", "target", "words"]) && mover.Fields.All(f => Scene.Substring(f.Start, f.Name.Length) == f.Name),
            $"A script's stored fields were not read as the keys after Unity's own, so a field's rename misses them: {string.Join(", ", mover.Fields.Select(f => f.Name))}");
        Assert.True(mover.Calls.Select(c => $"{c.Target}.{c.Method}:{c.TypeName}").SequenceEqual(["655319630.Jump:Mover, Assembly-CSharp", "655319630.Say:Mover, Assembly-CSharp"])
            && mover.Calls.All(c => Scene.Substring(c.MethodStart, c.Method.Length) == c.Method),
            $"A UnityEvent's persistent calls were misread: {string.Join(", ", mover.Calls)}");
        UnityObject instance = scene.Find(1060317208)!;
        Assert.True(instance.SourcePrefab is { Guid: Enemy } && instance.Modifications.Select(m => m.Path).SequenceEqual(["m_LocalPosition.x", "speed"])
            && instance.Modifications.All(m => Scene.Substring(m.PathStart, m.Path.Length) == m.Path) && instance.Modifications[1].Target is { FileId: 2847316308664064229, Guid: Enemy },
            $"A prefab instance's prefab or changes were misread: {string.Join(", ", instance.Modifications)}");
        UnityObject stub = UnityAssetFile.Parse(Squad).Find(4825164149446446335)!;
        Assert.True(stub is { Stripped: true, PrefabInstance: 5790444751620684921, Source: { FileId: 1345916479221313670, Guid: Enemy } }
            && UnityAssetFile.InstancedId(5790444751620684921, 1345916479221313670) == 4825164149446446335,
            "A stub of an object a prefab instance brings in was misread, or its id is not the one Unity gives it");
    }

    private static void A_scripts_uses_are_found_by_its_metas_guid_in_every_asset()
    {
        UnityAssets assets = Assets();
        string[] uses = [.. assets.ScriptUses(Mover).Select(u => $"{Path.GetFileName(u.Path)}:{Line(assets.Files[u.Path].Text, u.Start)}")];
        Assert.True(uses.SequenceEqual(["Enemy.prefab:m_Script: {fileID: 11500000, guid: 17d3ec1c2fd9541fba4eb0331ef754dd, type: 3}",
            "Main.unity:m_Script: {fileID: 11500000, guid: 17d3ec1c2fd9541fba4eb0331ef754dd, type: 3}"]),
            $"A script's uses by its guid were not each object running it: {string.Join(" | ", uses)}");
        Assert.True(assets.ScriptOf("/p/Assets/Squad.prefab", UnityAssetFile.Parse(Squad).Find(4825164149446446335)!) is null
            && assets.Resolve("/p/Assets/Squad.prefab", new UnityReference(UnityAssetFile.InstancedId(5790444751620684921, 2847316308664064229), null, -1)) is ({ } into, { } brought)
            && into.EndsWith("Enemy.prefab", StringComparison.Ordinal) && assets.ScriptOf(into, brought) == Mover,
            "An object a nested prefab brings in was not followed into its prefab by the id Unity gives it");
    }

    private static void A_fields_uses_are_its_keys_and_the_prefab_instances_changes_of_it_followed_into_nested_prefabs()
    {
        UnityAssets assets = Assets();
        string[] uses = [.. assets.FieldUses([new UnityScript(Mover, "Mover", "speed")]).Select(u => $"{Path.GetFileName(u.Path)}:{At(assets.Files[u.Path].Text, u)}:{Line(assets.Files[u.Path].Text, u.Start)}")];
        Assert.True(uses.SequenceEqual(["Enemy.prefab:speed:speed: 5", "Main.unity:speed:speed: 3", "Main.unity:speed:propertyPath: speed", "Squads.unity:speed:propertyPath: speed"]),
            $"A field's uses were not its keys on each object running its script and each prefab instance's change of it, nested prefabs followed: {string.Join(" | ", uses)}");
        Assert.True(!assets.FieldUses([new UnityScript(Mover, "Mover", "title")]).Any() && !assets.FieldUses([new UnityScript(Enemy, "Enemy", "speed")]).Any(),
            "A field was found stored on objects running another script");
    }

    private static void A_methods_uses_are_the_UnityEvent_calls_whose_target_runs_its_script()
    {
        UnityAssets assets = Assets();
        string[] jumps = [.. assets.MethodUses([new UnityScript(Mover, "Mover", "Jump")], "Jump").Select(u => $"{Path.GetFileName(u.Path)}:{Line(assets.Files[u.Path].Text, u.Start)}")];
        Assert.True(jumps.SequenceEqual(["Main.unity:m_MethodName: Jump", "Main.unity:m_MethodName: Jump"]),
            $"A method's uses were not the button's and the UnityEvent's calls whose target runs its script: {string.Join(" | ", jumps)}");
        Assert.True(assets.MethodUses([new UnityScript(Mover, "Mover", "Say")], "Say").Count() == 1 && !assets.MethodUses([new UnityScript("b531701b42d3f435892798bf34843c48", "Settings", "Jump")], "Jump").Any(),
            "A call was taken for another script's method of the same name");
    }

    private static void A_metas_guid_is_read_and_a_text_that_is_no_Unity_serialization_holds_no_objects()
    {
        Assert.True(UnityAssetFile.GuidOf("fileFormatVersion: 2\nguid: 17d3ec1c2fd9541fba4eb0331ef754dd") == Mover
            && UnityAssetFile.GuidOf("fileFormatVersion: 2\r\nguid: d06d275d75aec4cb0a761ffdd6cd7f49\r\nPrefabImporter:\r\n") == Enemy && UnityAssetFile.GuidOf("guid: short") is null,
            "A .meta's guid was misread, as Unity 7 writes a script's without a line break after it");
        Assert.True(UnityAssetFile.Parse("{\"name\": \"x\"}\n").Objects.Count == 0 && !UnityAssetFile.IsText("{}") && UnityAssetFile.IsText(Scene),
            "A text that is no Unity serialization was read as holding objects");
    }

    private static void A_projects_tags_layers_scenes_inputs_and_actions_are_read_from_its_settings_as_Unity_writes_them()
    {
        const string tags = Head + "--- !u!78 &1\nTagManager:\n  serializedVersion: 3\n  tags:\n  - Enemy\n  - 'Boss: Final'\n  layers:\n  - Default\n  - TransparentFX\n  - Ignore Raycast\n  - \n"
            + "  - Water\n  - UI\n  - \n  m_SortingLayers:\n  - name: Default\n    uniqueID: 0\n    locked: 0\n";
        const string build = Head + "--- !u!1045 &1\nEditorBuildSettings:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Scenes:\n  - enabled: 1\n    path: Assets/Scenes/Main.unity\n"
            + "    guid: 12625db4b32ea420ca800c3cb197e3da\n  m_configObjects: {}\n";
        const string input = Head + "--- !u!13 &1\nInputManager:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Axes:\n  - serializedVersion: 3\n    m_Name: Horizontal\n"
            + "    descriptiveName: \n    negativeButton: left\n  - serializedVersion: 3\n    m_Name: Jump\n    positiveButton: space\n  - serializedVersion: 3\n    m_Name: Horizontal\n";
        const string actions = """{ "name": "InputSystem_Actions", "maps": [ { "name": "Player", "id": "df70", "actions": [ { "name": "Move", "type": "Value" }, { "name": "Jump", "type": "Button" } ] } ], "controlSchemes": [] }""";
        UnityProjectNames names = UnityProjectNames.Read(tags, build, input, [actions, "not json"]);
        Assert.True(names.Tags!.SequenceEqual([.. UnityProjectNames.BuiltInTags, "Enemy", "Boss: Final"]) && names.Layers!.SequenceEqual(["Default", "TransparentFX", "Ignore Raycast", "Water", "UI"]),
            $"Tags and layers were misread from TagManager.asset: [{string.Join(", ", names.Tags!)}] [{string.Join(", ", names.Layers!)}]");
        Assert.True(names.Scenes!.SequenceEqual(["Main", "Assets/Scenes/Main.unity", "Assets/Scenes/Main", "Scenes/Main.unity", "Scenes/Main"]),
            $"A scene of the build's list was not taken by each name LoadScene takes: [{string.Join(", ", names.Scenes!)}]");
        Assert.True(names.Inputs!.SequenceEqual(["Horizontal", "Jump"]) && names.Actions!.SequenceEqual(["Move", "Player/Move", "Jump", "Player/Jump"]),
            $"The Input Manager's axes or the actions asset's actions were misread: [{string.Join(", ", names.Inputs!)}] [{string.Join(", ", names.Actions!)}]");
        IReadOnlyList<UnityBuildScene> listed = UnityProjectNames.BuildScenes(build.Replace("  m_configObjects", "  - enabled: 0\n    path: Assets/Scenes/Menu.unity\n    guid: 0\n  m_configObjects", StringComparison.Ordinal));
        Assert.True(listed.SequenceEqual([new UnityBuildScene("Assets/Scenes/Main.unity", true), new UnityBuildScene("Assets/Scenes/Menu.unity", false)]),
            $"The build's scene list was misread from EditorBuildSettings.asset: [{string.Join(", ", listed)}]");
        UnityProjectNames none = UnityProjectNames.Read(null, null, null, []);
        Assert.True(none is { Tags: null, Layers: null, Scenes: null, Inputs: null, Actions: null }, "A project lacking its settings was read as defining no names, so every name would be marked");
    }

    private static void An_objects_keys_are_read_by_their_property_paths_nested_lists_and_quoted_lines_too()
    {
        UnityAssetFile arena = UnityAssetFile.Parse(Arena);
        string[] paths = [.. arena.Properties(arena.Find(102)!).Select(p => p.Path)];
        Assert.True(paths.SequenceEqual(["m_GameObject", "m_Script", "m_Name", "m_EditorClassIdentifier", "health", "stats", "stats.hp", "stats.motto", "stats.luck", "waves",
            "waves.Array.data[0].count", "waves.Array.data[0].hp", "waves.Array.data[1].count", "onFell", "onFell.m_PersistentCalls", "onFell.m_PersistentCalls.m_Calls",
            "onFell.m_PersistentCalls.m_Calls.Array.data[0].m_Target", "onFell.m_PersistentCalls.m_Calls.Array.data[0].m_TargetAssemblyTypeName", "onFell.m_PersistentCalls.m_Calls.Array.data[0].m_MethodName"]),
            $"An object's keys were not read by the property paths Unity names them by, so a nested field's uses are missed: {string.Join(", ", paths)}");
        UnityProperty luck = arena.Properties(arena.Find(102)!).Single(p => p.Path == "stats.luck");
        Assert.True(Arena.Substring(luck.Start, luck.Length) == "luck" && Arena.Substring(luck.ValueStart, luck.ValueLength) == "1",
            "A nested key's name or value was not read where it stands, so its rename would write elsewhere");
        Assert.True(UnityAssets.Pattern("waves.Array.data[12].hp") == "waves.Array.data[].hp" && UnityAssets.Pattern("speed") == "speed",
            "A property path's indices were not taken out, so a list's items are not matched to the field's path");
        UnityModification change = arena.Find(200)!.Modifications[0];
        Assert.True(change is { Value: "Jump" } && Arena.Substring(change.ValueStart, 4) == "Jump" && arena.Find(200)!.Modifications[1].Reference is { FileId: 2847316308664064229, Guid: Enemy },
            "A prefab instance's change was read without its value or the object it names");
        Assert.True(UnityAssetFile.Parse(Run).Objects[0].Events.Select(e => e.Name).SequenceEqual(["Die", "Step"]) && arena.Find(103)!.Plays is [{ Guid: ControllerGuid }],
            "An animation clip's events or an Animator's controller were misread");
    }

    private static void A_fields_uses_are_found_on_each_script_storing_it_nested_ones_under_their_holders()
    {
        UnityAssets assets = Arenas();
        string Listed(IEnumerable<UnityUse> uses) => string.Join(" | ", uses.Select(u => $"{Path.GetFileName(u.Path)}:{At(assets.Files[u.Path].Text, u)}:{Line(assets.Files[u.Path].Text, u.Start)}"));
        Assert.True(Listed(assets.FieldUses([new UnityScript(HeroGuid, "Hero", "health")])) == "Arena.unity:health:health: 5",
            "A field a base class declares was not found on the objects of the script deriving from it");
        string nested = Listed(assets.FieldUses([new UnityScript(HeroGuid, "Hero", "stats.hp"), new UnityScript(HeroGuid, "Hero", "waves.Array.data[].hp"), new UnityScript(Mover, "Mover", "stats.hp")]));
        Assert.True(nested == "Arena.unity:hp:hp: 10 | Arena.unity:hp:hp: 4 | Arena.unity:hp:propertyPath: stats.hp",
            $"A nested field's uses were not its keys under the fields holding it and the part naming it in a prefab instance's change: {nested}");
        Assert.True(assets.PathOf(ButtonGuid) == "/p/Library/PackageCache/com.unity.ugui@1.0.0/Runtime/Button.cs" && assets.PathOf("00000000000000000000000000000000") is null,
            "A fetched package's script was not found by its guid, so Go to Declaration from an object running it leads nowhere");
    }

    private static void A_methods_uses_take_in_a_prefab_instances_change_of_a_call_and_the_events_of_the_clips_its_objects_play()
    {
        UnityAssets assets = Arenas();
        string Listed(IEnumerable<UnityUse> uses) => string.Join(" | ", uses.Select(u => $"{Path.GetFileName(u.Path)}:{At(assets.Files[u.Path].Text, u)}:{Line(assets.Files[u.Path].Text, u.Start)}"));
        string dies = Listed(assets.MethodUses([new UnityScript(HeroGuid, "Hero", "Die")], "Die"));
        Assert.True(dies == "Arena.unity:Die:m_MethodName: Die | Run.anim:Die:functionName: Die",
            $"A method's uses were not its UnityEvent's call and the event of the clip its object's Animator plays, and only that clip: {dies}");
        string jumps = Listed(assets.MethodUses([new UnityScript(Mover, "Mover", "Jump")], "Jump"));
        Assert.True(jumps == "Arena.unity:Jump:value: Jump", $"A prefab instance's change of a call's method was not taken for the method of the script its target runs: {jumps}");
        Assert.True(!assets.MethodUses([new UnityScript(Mover, "Mover", "Die")], "Die").Any() && assets.PlayingScripts("/p/Assets/Run.anim").SetEquals([HeroGuid])
            && assets.PlayingScripts("/p/Assets/Idle.anim").Count == 0,
            "A clip's events were taken for a method of a script no GameObject playing it runs");
    }
}
