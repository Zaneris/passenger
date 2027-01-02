using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Passenger.Unity
{
    /// <summary>What an agent asks through Passenger of the scene the editor edits outside Play mode (edit): the open scene's,
    /// or the prefab's in Prefab Mode, GameObjects with their components, and one GameObject's components with their
    /// serialized properties as Unity serializes them, read; a scene or prefab opened, and saved; GameObjects and components
    /// added, set, moved and removed, each one named step of Unity's Undo, so the person undoes it here, and written to the
    /// file only as it is saved. A GameObject is named by its path from its scene's root, the nth of several siblings of one
    /// name as Name[n] counting from 0 (the first bare), the root . (or /); a property by its component's type and its path there
    /// (Spinner.Speed, Transform.m_LocalPosition), the nth component of a type as Type[n], the GameObject's own as GameObject.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerEditing
    {
        /// <summary>How many GameObjects a read lists, past any scene a person works through by hand.</summary>
        private const int MostObjects = 5000;

        /// <summary>How many properties a GameObject's read carries, past any Inspector's page.</summary>
        private const int MostProperties = 500;

        /// <summary>The GameObject's own properties a read lists and a change sets, as its Inspector's header shows them.</summary>
        private static readonly string[] OwnProperties = { "m_Name", "m_IsActive", "m_TagString", "m_Layer", "m_StaticEditorFlags" };

        private const string Own = nameof(GameObject);

        [OnCodeInitializing]
        private static void Register()
        {
            if (PassengerLink.MainEditor)
            {
                PassengerLink.Handle("edit", Edit);
            }
        }

        /// <summary>The scene acted on: a scene of the main stage, or the prefab open in Prefab Mode.</summary>
        private readonly struct Place
        {
            public Place(Scene scene, PrefabStage stage)
            {
                Scene = scene;
                Stage = stage;
            }

            public Scene Scene { get; }

            public PrefabStage Stage { get; }

            public string Path => Stage != null ? Stage.assetPath : Scene.path is { Length: > 0 } path ? path : Scene.name;

            public bool Unsaved => Scene.isDirty;

            /// <summary>Its top GameObjects: a prefab's one root, or a scene's roots.</summary>
            public GameObject[] Roots => Stage != null ? new[] { Stage.prefabContentsRoot } : Scene.GetRootGameObjects();
        }

        private static JsonNode Edit(JsonObject asked)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new PassengerRefused("The Unity Editor is in Play mode, whose scenes the ui_ tools reach: engine_edit acts once it stops");
            }
            string action = Text(asked, "action") ?? string.Empty;
            string scene = Text(asked, "scene");
            if (action == "open")
            {
                Place opened = PlaceOf(scene ?? throw new PassengerRefused("open names the scene or prefab to open"), opening: true);
                return new JsonObject { ["said"] = $"The Unity Editor edits {opened.Path}", ["scene"] = opened.Path };
            }
            Place place = PlaceOf(scene);
            string path = Text(asked, "object");
            switch (action)
            {
                case "read":
                    return path is null ? Hierarchy(place) : Details(place, Find(place, path));
                case "save":
                    return Save(place);
                case "set":
                case "add":
                case "add_component":
                case "move":
                case "remove":
                    return Changed(action, place, path, asked);
                default:
                    throw new PassengerRefused($"{action} is no action in the Unity Editor: open, read, set, add, add_component, move, remove or save");
            }
        }

        private static string Text(JsonObject asked, string name) =>
            asked[name] is JsonValue value && value.TryGetValue(out string text) && text.Length > 0 ? text : null;

        /// <summary>The scene or prefab named, opened where the editor has it not (never over changes not saved), a scene
        /// <paramref name="opening"/> left Prefab Mode for; else the prefab in Prefab Mode, else the active scene.</summary>
        private static Place PlaceOf(string named, bool opening = false)
        {
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (named is null)
            {
                if (stage != null)
                {
                    return new Place(stage.scene, stage);
                }
                Scene active = SceneManager.GetActiveScene();
                return active.IsValid() && active.isLoaded ? new Place(active, null) : throw new PassengerRefused("The Unity Editor has no scene open: open one");
            }
            if (named.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                if (stage != null && stage.assetPath == named)
                {
                    return new Place(stage.scene, stage);
                }
                if (AssetDatabase.LoadAssetAtPath<GameObject>(named) == null)
                {
                    throw new PassengerRefused($"{named} is no prefab of the project");
                }
                KeptWhole(stage);
                PrefabStage opened = PrefabStageUtility.OpenPrefab(named);
                return opened != null ? new Place(opened.scene, opened) : throw new PassengerRefused($"The Unity Editor did not open {named} in Prefab Mode");
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(named) == null)
            {
                throw new PassengerRefused($"{named} is no scene (.unity) nor prefab (.prefab) of the project");
            }
            Scene loaded = SceneManager.GetSceneByPath(named);
            if (loaded.IsValid() && loaded.isLoaded)
            {
                if (opening && stage != null)
                {
                    KeptWhole(stage);
                    StageUtility.GoToMainStage();
                }
                return new Place(loaded, null);
            }
            KeptWhole(stage);
            if (stage != null)
            {
                StageUtility.GoToMainStage();
            }
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                KeptWhole(SceneManager.GetSceneAt(index));
            }
            return new Place(EditorSceneManager.OpenScene(named, OpenSceneMode.Single), null);
        }

        /// <summary>Refuses to leave a prefab, or close a scene, that holds changes not saved.</summary>
        private static void KeptWhole(PrefabStage stage)
        {
            if (stage != null && stage.scene.isDirty)
            {
                throw new PassengerRefused($"{stage.assetPath} holds changes not saved: save it first (save), or ask the person to");
            }
        }

        private static void KeptWhole(Scene scene)
        {
            if (scene.isLoaded && scene.isDirty)
            {
                throw new PassengerRefused($"{(scene.path.Length > 0 ? scene.path : scene.name)} holds changes not saved: save it first (save), or ask the person to");
            }
        }

        /// <summary>The scene's GameObjects, each before what it holds, with its path, components and whether it is inactive.</summary>
        private static JsonObject Hierarchy(Place place)
        {
            JsonArray objects = new JsonArray();
            int beyond = 0;
            Stack<(GameObject Node, string Path)> open = new Stack<(GameObject, string)>();
            foreach ((GameObject root, string name) in Named(place.Roots).Reverse())
            {
                open.Push((root, name));
            }
            while (open.Count > 0)
            {
                (GameObject node, string path) = open.Pop();
                if (objects.Count >= MostObjects)
                {
                    beyond++;
                    continue;
                }
                JsonObject listed = new JsonObject
                {
                    ["path"] = path,
                    ["components"] = new JsonArray(node.GetComponents<Component>().Select(c => (JsonNode)(c == null ? "Missing" : c.GetType().Name)).ToArray()),
                };
                if (!node.activeSelf)
                {
                    listed["inactive"] = true;
                }
                objects.Add(listed);
                foreach ((GameObject child, string name) in Named(Children(node)).Reverse())
                {
                    open.Push((child, $"{path}/{name}"));
                }
            }
            JsonObject read = new JsonObject { ["scene"] = place.Path, ["unsaved"] = place.Unsaved, ["objects"] = objects };
            if (beyond > 0)
            {
                read["beyond"] = beyond;
            }
            return read;
        }

        private static IEnumerable<GameObject> Children(GameObject node)
        {
            for (int at = 0; at < node.transform.childCount; at++)
            {
                yield return node.transform.GetChild(at).gameObject;
            }
        }

        /// <summary>Siblings each with its name as a path writes it, the nth of several of one name as Name[n].</summary>
        private static IEnumerable<(GameObject Node, string Name)> Named(IEnumerable<GameObject> siblings)
        {
            Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.Ordinal);
            List<(GameObject, string)> named = new List<(GameObject, string)>();
            foreach (GameObject sibling in siblings)
            {
                int before = seen.TryGetValue(sibling.name, out int count) ? count : 0;
                seen[sibling.name] = before + 1;
                named.Add((sibling, before == 0 ? sibling.name : $"{sibling.name}[{before.ToString(CultureInfo.InvariantCulture)}]"));
            }
            return named;
        }

        /// <summary>The GameObject a path names in the place, refused where none is.</summary>
        private static GameObject Find(Place place, string path)
        {
            IEnumerable<GameObject> among = place.Roots;
            GameObject found = null;
            foreach (string step in (path.StartsWith("./", StringComparison.Ordinal) ? path.Substring(2) : path).Split('/'))
            {
                found = Named(among).Where(n => n.Name == step).Select(n => n.Node).FirstOrDefault();
                if (found == null)
                {
                    throw new PassengerRefused($"{place.Path} has no GameObject {path}: read it for its GameObjects' paths");
                }
                among = Children(found);
            }
            return found ?? throw new PassengerRefused("object names no GameObject");
        }

        /// <summary>A GameObject's path from its scene's root, as a read writes it, a prefab's root its own in Prefab Mode.</summary>
        private static string PathOf(GameObject node)
        {
            Transform parent = node.transform.parent;
            IEnumerable<GameObject> siblings = parent != null ? Children(parent.gameObject)
                : PrefabStageUtility.GetPrefabStage(node) is PrefabStage stage && stage.prefabContentsRoot == node ? new[] { node } : node.scene.GetRootGameObjects();
            string name = Named(siblings).First(n => n.Node == node).Name;
            return parent == null ? name : $"{PathOf(parent.gameObject)}/{name}";
        }

        /// <summary>A GameObject's own properties, then each component's serialized ones as its Inspector lists them.</summary>
        private static JsonObject Details(Place place, GameObject node)
        {
            int count = 0;
            JsonArray components = new JsonArray();
            using (SerializedObject own = new SerializedObject(node))
            {
                JsonArray properties = new JsonArray();
                foreach (string path in OwnProperties)
                {
                    if (own.FindProperty(path) is SerializedProperty property)
                    {
                        properties.Add(Listed(property));
                        count++;
                    }
                }
                components.Add(new JsonObject { ["type"] = Own, ["properties"] = properties });
            }
            foreach ((Component component, string type) in Typed(node))
            {
                JsonObject listed = new JsonObject { ["type"] = type };
                components.Add(listed);
                if (component == null)
                {
                    continue;
                }
                JsonArray properties = new JsonArray();
                listed["properties"] = properties;
                using SerializedObject serialized = new SerializedObject(component);
                SerializedProperty property = serialized.GetIterator();
                bool into = true;
                while (property.NextVisible(into) && count < MostProperties)
                {
                    into = Enters(property);
                    if (property.propertyPath != "m_Script" && (!into || property.isArray) && property.propertyType != SerializedPropertyType.ArraySize)
                    {
                        properties.Add(Listed(property));
                        count++;
                    }
                }
            }
            JsonObject read = new JsonObject { ["scene"] = place.Path, ["unsaved"] = place.Unsaved, ["object"] = PathOf(node), ["components"] = components };
            if (count >= MostProperties)
            {
                read["beyond"] = true;
            }
            return read;
        }

        /// <summary>A GameObject's components, each with its type as a property's name writes it, the nth of a type as Type[n].</summary>
        private static List<(Component Component, string Type)> Typed(GameObject node)
        {
            Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.Ordinal);
            List<(Component, string)> typed = new List<(Component, string)>();
            foreach (Component component in node.GetComponents<Component>())
            {
                // A component whose script is missing is null.
                string name = component == null ? "Missing" : component.GetType().Name;
                int before = seen.TryGetValue(name, out int count) ? count : 0;
                seen[name] = before + 1;
                typed.Add((component, before == 0 ? name : $"{name}[{before.ToString(CultureInfo.InvariantCulture)}]"));
            }
            return typed;
        }

        /// <summary>Whether a read goes into a property's own: a struct's fields, a list's items; a vector or a colour is one value.</summary>
        private static bool Enters(SerializedProperty property) => property.hasVisibleChildren
            && (property.propertyType is SerializedPropertyType.Generic or SerializedPropertyType.ManagedReference);

        private static JsonObject Listed(SerializedProperty property)
        {
            JsonObject listed = new JsonObject { ["path"] = property.propertyPath, ["type"] = TypeOf(property) };
            if (ValueOf(property) is JsonNode value)
            {
                listed["value"] = value;
            }
            return listed;
        }

        /// <summary>A property's type: what Unity serializes it as, a reference's, a struct's or a managed reference's by its own type.</summary>
        private static string TypeOf(SerializedProperty property) => property.isArray && property.propertyType != SerializedPropertyType.String ? $"Array of {property.arrayElementType}"
            : property.propertyType switch
            {
                SerializedPropertyType.ObjectReference or SerializedPropertyType.Generic => property.type,
                SerializedPropertyType.ManagedReference => property.managedReferenceFullTypename,
                SerializedPropertyType.Integer or SerializedPropertyType.Float => property.type,
                _ => property.propertyType.ToString(),
            };

        /// <summary>A property's value as JSON: a number, a bool, text, an enum's name, a vector's or colour's numbers, a
        /// reference's asset path or GameObject path, a list's length.</summary>
        private static JsonNode ValueOf(SerializedProperty property)
        {
            if (property.isArray && property.propertyType != SerializedPropertyType.String)
            {
                return JsonValue.Create(property.arraySize);
            }
            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer:
                    return property.numericType == SerializedPropertyNumericType.UInt64 ? JsonValue.Create(property.ulongValue) : JsonValue.Create(property.longValue);
                case SerializedPropertyType.Boolean:
                    return JsonValue.Create(property.boolValue);
                case SerializedPropertyType.Float:
                    return property.numericType == SerializedPropertyNumericType.Double ? JsonValue.Create(property.doubleValue) : JsonValue.Create(property.floatValue);
                case SerializedPropertyType.String:
                    return JsonValue.Create(property.stringValue);
                case SerializedPropertyType.Character:
                    return JsonValue.Create(((char)property.intValue).ToString());
                case SerializedPropertyType.Enum:
                    return property.enumValueIndex >= 0 && property.enumValueIndex < property.enumNames.Length
                        ? JsonValue.Create(property.enumNames[property.enumValueIndex]) : JsonValue.Create(property.intValue);
                case SerializedPropertyType.LayerMask:
                case SerializedPropertyType.ArraySize:
                case SerializedPropertyType.FixedBufferSize:
                    return JsonValue.Create(property.intValue);
                case SerializedPropertyType.Vector2:
                    return Numbers(property.vector2Value.x, property.vector2Value.y);
                case SerializedPropertyType.Vector3:
                    return Numbers(property.vector3Value.x, property.vector3Value.y, property.vector3Value.z);
                case SerializedPropertyType.Vector4:
                    return Numbers(property.vector4Value.x, property.vector4Value.y, property.vector4Value.z, property.vector4Value.w);
                case SerializedPropertyType.Vector2Int:
                    return Numbers(property.vector2IntValue.x, property.vector2IntValue.y);
                case SerializedPropertyType.Vector3Int:
                    return Numbers(property.vector3IntValue.x, property.vector3IntValue.y, property.vector3IntValue.z);
                case SerializedPropertyType.Quaternion:
                    return Numbers(property.quaternionValue.x, property.quaternionValue.y, property.quaternionValue.z, property.quaternionValue.w);
                case SerializedPropertyType.Color:
                    return Numbers(property.colorValue.r, property.colorValue.g, property.colorValue.b, property.colorValue.a);
                case SerializedPropertyType.Rect:
                    return Numbers(property.rectValue.x, property.rectValue.y, property.rectValue.width, property.rectValue.height);
                case SerializedPropertyType.RectInt:
                    return Numbers(property.rectIntValue.x, property.rectIntValue.y, property.rectIntValue.width, property.rectIntValue.height);
                case SerializedPropertyType.Bounds:
                    Bounds bounds = property.boundsValue;
                    return Numbers(bounds.center.x, bounds.center.y, bounds.center.z, bounds.extents.x, bounds.extents.y, bounds.extents.z);
                case SerializedPropertyType.ObjectReference:
                    return Reference(property.objectReferenceValue);
                case SerializedPropertyType.Generic:
                case SerializedPropertyType.ManagedReference:
                    return null;
                default:
                    try
                    {
                        return property.boxedValue is object boxed ? JsonValue.Create(boxed is IFormattable formattable ? formattable.ToString(null, CultureInfo.InvariantCulture) : boxed.ToString()) : null;
                    }
                    catch (Exception unread) when (unread is InvalidOperationException or NotSupportedException or ArgumentException)
                    {
                        // A value the serializer gives no single object for.
                        return null;
                    }
            }
        }

        private static JsonArray Numbers(params float[] numbers) => new JsonArray(Array.ConvertAll(numbers, n => (JsonNode)JsonValue.Create(n)));

        /// <summary>What a reference names: an asset by its path (a part of one as path#name), a GameObject or component of a
        /// scene by its GameObject's path; null for none.</summary>
        private static JsonNode Reference(UnityEngine.Object referenced)
        {
            if (referenced == null)
            {
                return null;
            }
            string asset = AssetDatabase.GetAssetPath(referenced);
            if (asset.Length > 0)
            {
                return AssetDatabase.IsMainAsset(referenced) ? asset : $"{asset}#{referenced.name}";
            }
            GameObject node = referenced as GameObject ?? (referenced as Component)?.gameObject;
            return node != null ? PathOf(node) : $"{referenced.name} ({referenced.GetType().Name})";
        }

        /// <summary>A change asked, one named step of Unity's Undo (<see cref="OneStep{T}"/>).</summary>
        private static JsonObject Changed(string action, Place place, string path, JsonObject asked) => OneStep(() =>
        {
            (string said, GameObject reached) = action switch
            {
                "set" => Set(Find(place, path ?? throw new PassengerRefused("set names its object")), asked["properties"] as JsonObject),
                "add" => Add(place, path, asked),
                "add_component" => AddComponent(Find(place, path ?? throw new PassengerRefused("add_component names its object")), asked),
                "move" => Move(place, Find(place, path ?? throw new PassengerRefused("move names its object")), asked),
                _ => Remove(place, Find(place, path ?? throw new PassengerRefused("remove names its object")), Text(asked, "type")),
            };
            JsonObject done = new JsonObject { ["said"] = said, ["scene"] = place.Path };
            if (reached != null)
            {
                done["object"] = PathOf(reached);
            }
            return (done, said);
        });

        /// <summary>A change made as one step of Unity's Undo, named "Passenger: " and what it says it did, so the person undoes
        /// it whole in the editor; anything it did taken back where it throws partway.</summary>
        internal static T OneStep<T>(Func<(T Done, string Said)> change)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            try
            {
                (T done, string said) = change();
                Undo.SetCurrentGroupName($"Passenger: {said}");
                Undo.CollapseUndoOperations(group);
                return done;
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }

        private static (string, GameObject) Set(GameObject node, JsonObject properties)
        {
            if (properties is null || properties.Count == 0)
            {
                throw new PassengerRefused("set names no property: properties gives each one's value by Component.path");
            }
            Assign(node, properties);
            return ($"set {string.Join(", ", properties.Select(p => p.Key))} of {node.name}", node);
        }

        /// <summary>A GameObject added at a path, under the GameObject before its last name (its scene's root, or the prefab's,
        /// where none is), from a prefab or with components.</summary>
        private static (string, GameObject) Add(Place place, string path, JsonObject asked)
        {
            int last = path?.LastIndexOf('/') ?? -1;
            Transform parent = last > 0 && path.Substring(0, last) is not ("." or "/") ? Find(place, path.Substring(0, last)).transform
                : place.Stage?.prefabContentsRoot.transform;
            string name = path is null ? null : path.Substring(last + 1) is { Length: > 0 } named ? named : null;
            string type = Text(asked, "type");
            GameObject made;
            if (type != null && type.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(type) ?? throw new PassengerRefused($"{type} is no prefab of the project");
                made = (GameObject)PrefabUtility.InstantiatePrefab(prefab, place.Scene);
                if (name != null)
                {
                    made.name = name;
                }
            }
            else
            {
                Type[] components = type is null ? Type.EmptyTypes : type.Split(',').Select(t => ComponentType(t.Trim())).ToArray();
                made = new GameObject(name ?? components.Select(c => c.Name).FirstOrDefault() ?? nameof(GameObject));
                if (place.Stage != null)
                {
                    StageUtility.PlaceGameObjectInCurrentStage(made);
                }
                else if (made.scene != place.Scene)
                {
                    SceneManager.MoveGameObjectToScene(made, place.Scene);
                }
                foreach (Type component in components)
                {
                    if (made.AddComponent(component) == null)
                    {
                        UnityEngine.Object.DestroyImmediate(made);
                        throw new PassengerRefused($"Unity added no {component.Name} (its console says why)");
                    }
                }
            }
            if (parent != null)
            {
                made.transform.SetParent(parent, false);
            }
            if (asked["index"] is JsonValue index)
            {
                made.transform.SetSiblingIndex(index.GetValue<int>());
            }
            Undo.RegisterCreatedObjectUndo(made, "Passenger: add");
            if (asked["properties"] is JsonObject properties && properties.Count > 0)
            {
                Assign(made, properties);
            }
            return ($"add {made.name}", made);
        }

        private static (string, GameObject) AddComponent(GameObject node, JsonObject asked)
        {
            Type type = ComponentType(Text(asked, "type") ?? throw new PassengerRefused("add_component names the component's type"));
            if (Undo.AddComponent(node, type) == null)
            {
                throw new PassengerRefused($"Unity added no {type.Name} to {node.name} (its console says why)");
            }
            if (asked["properties"] is JsonObject properties && properties.Count > 0)
            {
                Assign(node, properties);
            }
            return ($"add {type.Name} to {node.name}", node);
        }

        /// <summary>The component type a name names, a script of the project's or one of Unity's, by its name or full name.</summary>
        private static Type ComponentType(string name)
        {
            Type[] found = TypeCache.GetTypesDerivedFrom<Component>()
                .Where(t => !t.IsAbstract && !t.IsGenericTypeDefinition && (t.Name == name || t.FullName == name)).ToArray();
            return found.Length switch
            {
                1 => found[0],
                0 => throw new PassengerRefused($"{name} is no component type of the project's or Unity's"),
                _ => throw new PassengerRefused($"{name} names {found.Length.ToString("#,0", CultureInfo.InvariantCulture)} component types: name one by its full name ({string.Join(", ", found.Select(t => t.FullName))})"),
            };
        }

        private static (string, GameObject) Move(Place place, GameObject node, JsonObject asked)
        {
            if (place.Stage != null && node == place.Stage.prefabContentsRoot)
            {
                throw new PassengerRefused("The prefab's root moves nowhere");
            }
            if (PrefabUtility.IsPartOfPrefabInstance(node) && !PrefabUtility.IsOutermostPrefabInstanceRoot(node))
            {
                throw new PassengerRefused($"{node.name} is part of a prefab's instance, whose prefab sets its place: open the prefab");
            }
            string to = Text(asked, "to");
            Transform parent = to is null ? node.transform.parent : to is "/" or "." ? null : Find(place, to).transform;
            if (parent == null && place.Stage != null)
            {
                throw new PassengerRefused("A prefab keeps one root: move it under a GameObject of the prefab");
            }
            if (parent != null && parent.IsChildOf(node.transform))
            {
                throw new PassengerRefused($"{node.name} cannot go under itself");
            }
            if (parent != node.transform.parent)
            {
                Undo.SetTransformParent(node.transform, parent, "Passenger: move");
            }
            if (asked["index"] is JsonValue index)
            {
                Undo.SetSiblingIndex(node.transform, index.GetValue<int>(), "Passenger: move");
            }
            return ($"move {node.name} under {(parent == null ? "the scene's root" : parent.name)}", node);
        }

        private static (string, GameObject) Remove(Place place, GameObject node, string type)
        {
            if (type is null)
            {
                if (place.Stage != null && node == place.Stage.prefabContentsRoot)
                {
                    throw new PassengerRefused("The prefab's root is never removed: delete the prefab's file instead");
                }
                string name = node.name;
                Undo.DestroyObjectImmediate(node);
                return ($"remove {name}", null);
            }
            Component component = ComponentOf(node, type);
            if (component is Transform)
            {
                throw new PassengerRefused($"A GameObject keeps its {component.GetType().Name}: remove the GameObject");
            }
            Undo.DestroyObjectImmediate(component);
            if (component != null)
            {
                throw new PassengerRefused($"Unity kept {type} on {node.name}: another of its components requires it");
            }
            return ($"remove {type} from {node.name}", node);
        }

        /// <summary>A GameObject's component of a type as Typed names it (Type, Type[n]), or the GameObject's own.</summary>
        private static UnityEngine.Object TargetOf(GameObject node, string type) => type == Own ? node : ComponentOf(node, type);

        private static Component ComponentOf(GameObject node, string type) =>
            Typed(node).Where(c => c.Type == type && c.Component != null).Select(c => c.Component).FirstOrDefault()
                ?? throw new PassengerRefused($"{node.name} has no component {type}: read it for its components");

        /// <summary>Each property given set, Component.path its name, through its SerializedObject, which Unity's Undo records.</summary>
        private static void Assign(GameObject node, JsonObject properties)
        {
            Dictionary<string, SerializedObject> serialized = new Dictionary<string, SerializedObject>(StringComparer.Ordinal);
            try
            {
                foreach (KeyValuePair<string, JsonNode> given in properties)
                {
                    int dot = given.Key.IndexOf('.');
                    if (dot <= 0)
                    {
                        throw new PassengerRefused($"{given.Key} names no component: name a property as Component.path (Transform.m_LocalPosition)");
                    }
                    string type = given.Key.Substring(0, dot);
                    string path = given.Key.Substring(dot + 1);
                    if (!serialized.TryGetValue(type, out SerializedObject target))
                    {
                        serialized[type] = target = new SerializedObject(TargetOf(node, type));
                    }
                    SerializedProperty property = target.FindProperty(path);
                    if (property == null || type == Own && !OwnProperties.Contains(path))
                    {
                        throw new PassengerRefused($"{type} of {node.name} has no {path}: read it for its properties");
                    }
                    Put(property, given.Value, node);
                }
                foreach (SerializedObject target in serialized.Values)
                {
                    target.ApplyModifiedProperties();
                }
            }
            finally
            {
                foreach (SerializedObject target in serialized.Values)
                {
                    target.Dispose();
                }
            }
        }

        /// <summary>A property set to a JSON value as a read writes its kind: a list to its length or its items.</summary>
        private static void Put(SerializedProperty property, JsonNode value, GameObject node)
        {
            string name = property.propertyPath;
            if (property.isArray && property.propertyType != SerializedPropertyType.String)
            {
                if (value is JsonArray items)
                {
                    property.arraySize = items.Count;
                    for (int at = 0; at < items.Count; at++)
                    {
                        Put(property.GetArrayElementAtIndex(at), items[at], node);
                    }
                }
                else
                {
                    property.arraySize = (int)Number(value, name);
                }
                return;
            }
            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer when property.propertyPath == "m_Layer" && value is JsonValue layer && layer.TryGetValue(out string named):
                    property.intValue = LayerMask.NameToLayer(named) is int at and >= 0 ? at : throw new PassengerRefused($"The project has no layer {named}");
                    break;
                case SerializedPropertyType.Integer:
                    if (property.numericType == SerializedPropertyNumericType.UInt64)
                    {
                        property.ulongValue = (ulong)Number(value, name);
                    }
                    else
                    {
                        property.longValue = (long)Number(value, name);
                    }
                    break;
                case SerializedPropertyType.Boolean:
                    property.boolValue = value is JsonValue truth && truth.TryGetValue(out bool flag) ? flag : throw Misgiven(name, "true or false");
                    break;
                case SerializedPropertyType.Float:
                    property.doubleValue = Number(value, name);
                    break;
                case SerializedPropertyType.String:
                    property.stringValue = TextOf(value, name);
                    if (property.propertyPath == "m_TagString" && property.serializedObject.targetObject is GameObject && !InternalEditorUtility.tags.Contains(property.stringValue))
                    {
                        throw new PassengerRefused($"The project has no tag {property.stringValue}: its tags are {string.Join(", ", InternalEditorUtility.tags)}");
                    }
                    break;
                case SerializedPropertyType.Character:
                    string character = TextOf(value, name);
                    property.intValue = character.Length == 1 ? character[0] : throw Misgiven(name, "one character");
                    break;
                case SerializedPropertyType.Enum:
                    // A number is the value, as a read gives one that is no single name: flags set together (#4130).
                    if (value is JsonValue enumerator && enumerator.TryGetValue(out string _))
                    {
                        property.enumValueIndex = EnumIndex(property, TextOf(value, name));
                    }
                    else
                    {
                        property.intValue = (int)Number(value, name);
                    }
                    break;
                case SerializedPropertyType.LayerMask:
                case SerializedPropertyType.ArraySize:
                    property.intValue = (int)Number(value, name);
                    break;
                case SerializedPropertyType.Vector2:
                    float[] two = Floats(value, name, 2);
                    property.vector2Value = new Vector2(two[0], two[1]);
                    break;
                case SerializedPropertyType.Vector3:
                    float[] three = Floats(value, name, 3);
                    property.vector3Value = new Vector3(three[0], three[1], three[2]);
                    break;
                case SerializedPropertyType.Vector4:
                    float[] four = Floats(value, name, 4);
                    property.vector4Value = new Vector4(four[0], four[1], four[2], four[3]);
                    break;
                case SerializedPropertyType.Vector2Int:
                    float[] whole2 = Floats(value, name, 2);
                    property.vector2IntValue = new Vector2Int((int)whole2[0], (int)whole2[1]);
                    break;
                case SerializedPropertyType.Vector3Int:
                    float[] whole3 = Floats(value, name, 3);
                    property.vector3IntValue = new Vector3Int((int)whole3[0], (int)whole3[1], (int)whole3[2]);
                    break;
                case SerializedPropertyType.Quaternion:
                    // Three numbers are Euler angles, as the Inspector shows a rotation; four the quaternion itself.
                    float[] rotation = Floats(value, name, 3, 4);
                    property.quaternionValue = rotation.Length == 3 ? Quaternion.Euler(rotation[0], rotation[1], rotation[2])
                        : new Quaternion(rotation[0], rotation[1], rotation[2], rotation[3]);
                    break;
                case SerializedPropertyType.Color:
                    float[] colour = Floats(value, name, 3, 4);
                    property.colorValue = new Color(colour[0], colour[1], colour[2], colour.Length == 4 ? colour[3] : 1);
                    break;
                case SerializedPropertyType.Rect:
                    float[] rect = Floats(value, name, 4);
                    property.rectValue = new Rect(rect[0], rect[1], rect[2], rect[3]);
                    break;
                case SerializedPropertyType.Bounds:
                    float[] bounds = Floats(value, name, 6);
                    property.boundsValue = new Bounds(new Vector3(bounds[0], bounds[1], bounds[2]), new Vector3(bounds[3], bounds[4], bounds[5]) * 2);
                    break;
                case SerializedPropertyType.ObjectReference:
                    UnityEngine.Object referenced = Referenced(property, value, node);
                    property.objectReferenceValue = referenced;
                    if (property.objectReferenceValue != referenced)
                    {
                        throw new PassengerRefused($"{name} takes a {property.type}, which {value.ToJsonString()} is not");
                    }
                    break;
                default:
                    throw new PassengerRefused($"{name} is a {TypeOf(property)}, which engine_edit sets by its own properties' paths");
            }
        }

        private static PassengerRefused Misgiven(string name, string wanted) => new PassengerRefused($"{name} takes {wanted}");

        private static double Number(JsonNode value, string name) =>
            value is JsonValue given && (given.TryGetValue(out double number)
                || given.TryGetValue(out string text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                ? number : throw Misgiven(name, "a number");

        private static string TextOf(JsonNode value, string name) =>
            value is JsonValue given && given.TryGetValue(out string text) ? text : throw Misgiven(name, "text");

        private static float[] Floats(JsonNode value, string name, int length, int? other = null) =>
            value is JsonArray numbers && (numbers.Count == length || numbers.Count == other) ? numbers.Select(n => (float)Number(n, name)).ToArray()
                : throw Misgiven(name, $"{(other is null ? $"{length}" : $"{length} or {other}")} numbers, as [1, 2, 3]");

        /// <summary>The place among an enum's names of one, as a read writes it or as the Inspector shows it.</summary>
        private static int EnumIndex(SerializedProperty property, string name)
        {
            int at = Array.FindIndex(property.enumNames, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            at = at >= 0 ? at : Array.FindIndex(property.enumDisplayNames, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            return at >= 0 ? at : throw Misgiven(property.propertyPath, $"one of {string.Join(", ", property.enumNames)}, or the value as a number");
        }

        /// <summary>What a reference is set to: none for null, an asset by its path (a part of one as path#name), else a
        /// GameObject of the scene by its path, or its component of the type the reference takes.</summary>
        private static UnityEngine.Object Referenced(SerializedProperty property, JsonNode value, GameObject node)
        {
            if (value is null)
            {
                return null;
            }
            string named = TextOf(value, property.propertyPath);
            if (named.StartsWith("Assets/", StringComparison.Ordinal) || named.StartsWith("Packages/", StringComparison.Ordinal))
            {
                return AssetAt(named);
            }
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            Place place = stage != null && stage.scene == node.scene ? new Place(stage.scene, stage) : new Place(node.scene, null);
            GameObject found = Find(place, named);
            // A reference's type as Unity writes it, PPtr<$Type>: a component of that type, else the GameObject.
            string wanted = property.type.StartsWith("PPtr<$", StringComparison.Ordinal) ? property.type.Substring(6).TrimEnd('>') : Own;
            if (wanted == Own)
            {
                return found;
            }
            return found.GetComponents<Component>().FirstOrDefault(c => c != null && Derives(c.GetType(), wanted))
                ?? throw new PassengerRefused($"{named} has no {wanted} for {property.propertyPath}");
        }

        /// <summary>The asset a path names, a part of one as path#name; refused where the project has none.</summary>
        internal static UnityEngine.Object AssetAt(string named)
        {
            int hash = named.IndexOf('#');
            UnityEngine.Object asset = hash < 0 ? AssetDatabase.LoadMainAssetAtPath(named)
                : AssetDatabase.LoadAllAssetsAtPath(named.Substring(0, hash)).FirstOrDefault(a => a != null && a.name == named.Substring(hash + 1));
            return asset != null ? asset : throw new PassengerRefused($"The project has no asset {named}");
        }

        private static bool Derives(Type type, string name)
        {
            for (Type at = type; at != null; at = at.BaseType)
            {
                if (at.Name == name)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The scene, or the prefab in Prefab Mode, written to its file.</summary>
        private static JsonObject Save(Place place)
        {
            if (place.Stage != null)
            {
                PrefabUtility.SaveAsPrefabAsset(place.Stage.prefabContentsRoot, place.Stage.assetPath, out bool saved);
                if (!saved)
                {
                    throw new PassengerRefused($"Unity did not save {place.Path} (its console says why)");
                }
                place.Stage.ClearDirtiness();
            }
            else if (place.Scene.path.Length == 0)
            {
                throw new PassengerRefused("The scene has never been saved, so has no file: the person saves it first, naming it");
            }
            else if (!EditorSceneManager.SaveScene(place.Scene))
            {
                throw new PassengerRefused($"Unity did not save {place.Path} (its console says why)");
            }
            return new JsonObject { ["said"] = $"Saved {place.Path}", ["scene"] = place.Path };
        }
    }
}
