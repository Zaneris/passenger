using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Passenger.Unity
{
    /// <summary>The scenes the editor has loaded as Passenger's Live Visual Tree reads them while it plays: each scene and its
    /// GameObjects in the hierarchy's order, carried flat with how many children each holds (scene), each by its entity id,
    /// its components' types and whether it is active in the hierarchy; one GameObject looked at closely, its components'
    /// serialized properties as the Inspector shows them and its project script's file (object), each Passenger sets with how
    /// to set it; one set through its SerializedObject, one step of Unity's Undo, with where Keep writes it (set). A change of
    /// the hierarchy in Play mode is told (hierarchy), at most twice a second.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerScenes
    {
        /// <summary>How deep the hierarchy is read, as deep as Passenger reads any app's tree.</summary>
        private const int Deepest = 256;

        /// <summary>How many properties a GameObject's details carry, past any Inspector's page.</summary>
        private const int MostProperties = 500;

        private static bool changed;
        private static double toldAt;

        [OnCodeInitializing]
        private static void Register()
        {
            if (!PassengerLink.MainEditor)
            {
                return;
            }
            PassengerLink.Handle("scene", _ => Scenes());
            PassengerLink.Handle("object", asked => Details(asked["id"]?.GetValue<string>()));
            PassengerLink.Handle("set", Set);
            EditorApplication.hierarchyChanged += HierarchyChanged;
            EditorApplication.update += TellChanged;
        }

        [OnCodeDeinitializing]
        private static void Unregister()
        {
            EditorApplication.hierarchyChanged -= HierarchyChanged;
            EditorApplication.update -= TellChanged;
        }

        private static void HierarchyChanged() => changed |= EditorApplication.isPlaying;

        /// <summary>The hierarchy's change told between frames, once it last told half a second ago.</summary>
        private static void TellChanged()
        {
            if (changed && EditorApplication.timeSinceStartup - toldAt >= 0.5)
            {
                changed = false;
                toldAt = EditorApplication.timeSinceStartup;
                PassengerLink.Tell("hierarchy", new JsonObject());
            }
        }

        /// <summary>Every loaded scene, then its GameObjects, each before what it holds.</summary>
        private static JsonObject Scenes()
        {
            JsonArray nodes = new JsonArray();
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (!scene.isLoaded)
                {
                    continue;
                }
                GameObject[] roots = scene.GetRootGameObjects();
                nodes.Add(new JsonObject { ["scene"] = scene.path, ["name"] = scene.name, ["children"] = roots.Length });
                foreach (GameObject root in roots)
                {
                    Walk(root, nodes);
                }
            }
            return new JsonObject { ["nodes"] = nodes, ["playing"] = EditorApplication.isPlaying };
        }

        /// <summary>A GameObject and all it holds in the hierarchy's order, with a stack of its own.</summary>
        private static void Walk(GameObject root, JsonArray nodes)
        {
            Stack<(Transform Node, int Depth)> open = new Stack<(Transform, int)>();
            open.Push((root.transform, 1));
            while (open.Count > 0)
            {
                (Transform node, int depth) = open.Pop();
                bool deeper = depth >= Deepest && node.childCount > 0;
                nodes.Add(Node(node.gameObject, deeper ? 0 : node.childCount, deeper));
                if (deeper)
                {
                    continue;
                }
                for (int child = node.childCount - 1; child >= 0; child--)
                {
                    open.Push((node.GetChild(child), depth + 1));
                }
            }
        }

        private static JsonObject Node(GameObject node, int children, bool deeper)
        {
            JsonArray components = new JsonArray();
            foreach (Component component in node.GetComponents<Component>())
            {
                // A component whose script is missing is null.
                components.Add(component == null ? "Missing" : component.GetType().Name);
            }
            JsonObject written = new JsonObject
            {
                ["id"] = EntityId.ToULong(node.GetEntityId()).ToString(CultureInfo.InvariantCulture),
                ["name"] = node.name,
                ["type"] = TypeOf(node),
                ["components"] = components,
                ["active"] = node.activeInHierarchy,
                ["children"] = children,
            };
            if (deeper)
            {
                written["deeper"] = true;
            }
            return written;
        }

        /// <summary>What a GameObject is, by the component that says most of it: its first script, else its first component
        /// past its transform, else that it is a GameObject.</summary>
        internal static string TypeOf(GameObject node)
        {
            string first = null;
            foreach (Component component in node.GetComponents<Component>())
            {
                if (component is MonoBehaviour)
                {
                    return component.GetType().Name;
                }
                if (first == null && component != null && component is not Transform)
                {
                    first = component.GetType().Name;
                }
            }
            return first ?? nameof(GameObject);
        }

        /// <summary>A GameObject's own properties, then each component's serialized ones as its Inspector lists them, and the
        /// file of its first script that is the project's.</summary>
        private static JsonObject Details(string id)
        {
            GameObject node = Find(id);
            string[] layers = new string[32];
            for (int at = 0; at < layers.Length; at++)
            {
                layers[at] = LayerMask.LayerToName(at);
            }
            JsonArray properties = new JsonArray
            {
                Settable(Property("Active", nameof(GameObject), "bool", node.activeSelf ? "True" : "False"), -1, "m_IsActive", "Boolean", null, node.activeSelf),
                Settable(Property("Tag", nameof(GameObject), "string", node.tag), -1, "m_TagString", "Tag", InternalEditorUtility.tags, node.tag),
                Settable(Property("Layer", nameof(GameObject), "int", LayerMask.LayerToName(node.layer) is { Length: > 0 } layer ? layer : node.layer.ToString(CultureInfo.InvariantCulture)),
                    -1, "m_Layer", "Layer", layers, node.layer),
            };
            string script = null;
            Component[] components = node.GetComponents<Component>();
            for (int at = 0; at < components.Length; at++)
            {
                Component component = components[at];
                if (component == null)
                {
                    continue;
                }
                string owner = component.GetType().Name;
                if (script == null && component is MonoBehaviour behaviour && MonoScript.FromMonoBehaviour(behaviour) is MonoScript code
                    && AssetDatabase.GetAssetPath(code) is string path && path.StartsWith("Assets/", StringComparison.Ordinal))
                {
                    script = Path.GetFullPath(path);
                }
                using SerializedObject serialized = new SerializedObject(component);
                SerializedProperty property = serialized.GetIterator();
                bool into = true;
                while (property.NextVisible(into) && properties.Count < MostProperties)
                {
                    into = false;
                    if (property.propertyPath != "m_Script")
                    {
                        JsonObject shown = Property(property.displayName, owner, property.type, Shown(property));
                        properties.Add(KindOf(property) is string kind
                            ? Settable(shown, at, property.propertyPath, kind, property.propertyType == SerializedPropertyType.Enum ? property.enumDisplayNames : null, Held(property))
                            : shown);
                    }
                }
            }
            return new JsonObject { ["name"] = node.name, ["type"] = TypeOf(node), ["script"] = script, ["properties"] = properties };
        }

        /// <summary>The GameObject an entity id names, refused where it is gone.</summary>
        public static GameObject Find(string id) =>
            ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out ulong raw) && EditorUtility.EntityIdToObject(EntityId.FromULong(raw)) is GameObject node
                ? node
                : throw new PassengerRefused("That GameObject is gone: read the scene again");

        /// <summary>The kind of value Passenger sets a serialized property to from text, or null for one it does not set
        /// (a reference, a list, a rotation, a struct of its own).</summary>
        private static string KindOf(SerializedProperty property) => property.isArray && property.propertyType != SerializedPropertyType.String ? null
            : property.propertyType switch
            {
                SerializedPropertyType.Integer or SerializedPropertyType.Boolean or SerializedPropertyType.Float or SerializedPropertyType.String
                    or SerializedPropertyType.Vector2 or SerializedPropertyType.Vector3 or SerializedPropertyType.Vector4
                    or SerializedPropertyType.Vector2Int or SerializedPropertyType.Vector3Int or SerializedPropertyType.Color => property.propertyType.ToString(),
                SerializedPropertyType.Enum when property.enumDisplayNames.Length > 0 => property.propertyType.ToString(),
                _ => null,
            };

        /// <summary>A property shown with how Passenger sets it: its component's place on the GameObject (-1 for the
        /// GameObject's own), its path there, its kind, the names it is chosen among, and the value it holds, whole.</summary>
        private static JsonObject Settable(JsonObject shown, int component, string path, string kind, string[] choices, JsonNode held)
        {
            shown["component"] = component;
            shown["path"] = path;
            shown["kind"] = kind;
            shown["held"] = held;
            if (choices != null)
            {
                shown["choices"] = new JsonArray(Array.ConvertAll(choices, c => (JsonNode)JsonValue.Create(c ?? string.Empty)));
            }
            return shown;
        }

        /// <summary>A property Passenger sets as it is dragged, until a value settles, which joins its step of Unity's Undo.</summary>
        private static (EntityId Target, string Path)? dragged;

        /// <summary>A property's value whole, as Passenger's typed editors take it: a bool, a whole number, a number, text, an
        /// enum's place, a vector's or color's numbers.</summary>
        private static JsonNode Held(SerializedProperty property) => property.propertyType switch
        {
            SerializedPropertyType.Boolean => JsonValue.Create(property.boolValue),
            SerializedPropertyType.Integer => JsonValue.Create(property.longValue),
            SerializedPropertyType.Float => JsonValue.Create(property.doubleValue),
            SerializedPropertyType.String => JsonValue.Create(property.stringValue),
            SerializedPropertyType.Enum => JsonValue.Create(property.enumValueIndex),
            SerializedPropertyType.Vector2 => Numbers(property.vector2Value.x, property.vector2Value.y),
            SerializedPropertyType.Vector3 => Numbers(property.vector3Value.x, property.vector3Value.y, property.vector3Value.z),
            SerializedPropertyType.Vector4 => Numbers(property.vector4Value.x, property.vector4Value.y, property.vector4Value.z, property.vector4Value.w),
            SerializedPropertyType.Vector2Int => Numbers(property.vector2IntValue.x, property.vector2IntValue.y),
            SerializedPropertyType.Vector3Int => Numbers(property.vector3IntValue.x, property.vector3IntValue.y, property.vector3IntValue.z),
            SerializedPropertyType.Color => Numbers(property.colorValue.r, property.colorValue.g, property.colorValue.b, property.colorValue.a),
            _ => null,
        };

        private static JsonArray Numbers(params float[] numbers) => new JsonArray(Array.ConvertAll(numbers, n => (JsonNode)JsonValue.Create((double)n)));

        /// <summary>A property set to the value Passenger read from what the person typed or moved, through its SerializedObject,
        /// which records it as one step of Unity's Undo, a drag's values one step with the value it settles at: what it holds
        /// now, and where Keep writes it outside Play mode (<see cref="PassengerKeeping.Of"/>).</summary>
        private static JsonObject Set(JsonObject asked)
        {
            GameObject node = Find(asked["id"]?.GetValue<string>());
            int at = asked["component"]?.GetValue<int>() ?? -1;
            Component[] components = node.GetComponents<Component>();
            UnityEngine.Object target = at < 0 ? node : at < components.Length && components[at] != null ? components[at]
                : throw new PassengerRefused("That component is gone: read the GameObject again");
            using SerializedObject serialized = new SerializedObject(target);
            string path = asked["path"]?.GetValue<string>() ?? string.Empty;
            SerializedProperty property = serialized.FindProperty(path) ?? throw new PassengerRefused($"{target.GetType().Name} has no {path} now: read the GameObject again");
            Put(property, asked["value"]);
            (EntityId Target, string Path) setting = (target.GetEntityId(), path);
            if (dragged is not { } was || was.Target != setting.Target || was.Path != setting.Path)
            {
                Undo.IncrementCurrentGroup();
            }
            dragged = asked["settles"]?.GetValue<bool>() == false ? setting : null;
            serialized.ApplyModifiedProperties();
            Undo.SetCurrentGroupName($"Set {property.displayName}");
            return new JsonObject { ["value"] = Shown(property), ["keep"] = PassengerKeeping.Of(target) };
        }

        /// <summary>A property given the value Passenger sends for its kind, as <see cref="Held"/> reads it, unapplied.</summary>
        internal static void Put(SerializedProperty property, JsonNode value)
        {
            JsonArray numbers = value as JsonArray;
            float Part(int index) => numbers != null && index < numbers.Count ? numbers[index].GetValue<float>() : 0;
            int Whole(int index) => numbers != null && index < numbers.Count ? numbers[index].GetValue<int>() : 0;
            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer:
                    property.longValue = value.GetValue<long>();
                    break;
                case SerializedPropertyType.Boolean:
                    property.boolValue = value.GetValue<bool>();
                    break;
                case SerializedPropertyType.Float:
                    property.doubleValue = value.GetValue<double>();
                    break;
                case SerializedPropertyType.String:
                    property.stringValue = value.GetValue<string>();
                    break;
                case SerializedPropertyType.Enum:
                    property.enumValueIndex = value.GetValue<int>();
                    break;
                case SerializedPropertyType.Vector2:
                    property.vector2Value = new Vector2(Part(0), Part(1));
                    break;
                case SerializedPropertyType.Vector3:
                    property.vector3Value = new Vector3(Part(0), Part(1), Part(2));
                    break;
                case SerializedPropertyType.Vector4:
                    property.vector4Value = new Vector4(Part(0), Part(1), Part(2), Part(3));
                    break;
                case SerializedPropertyType.Vector2Int:
                    property.vector2IntValue = new Vector2Int(Whole(0), Whole(1));
                    break;
                case SerializedPropertyType.Vector3Int:
                    property.vector3IntValue = new Vector3Int(Whole(0), Whole(1), Whole(2));
                    break;
                case SerializedPropertyType.Color:
                    property.colorValue = new Color(Part(0), Part(1), Part(2), Part(3));
                    break;
                default:
                    throw new PassengerRefused($"{property.displayName} is a {property.type}, which Passenger does not set");
            }
        }

        private static JsonObject Property(string name, string owner, string type, string value) =>
            new JsonObject { ["name"] = name, ["owner"] = owner, ["type"] = type, ["value"] = value };

        /// <summary>A serialized property's value as text: a list by its length, an enum by its name, an object by its name and
        /// type, any other value as it writes itself.</summary>
        private static string Shown(SerializedProperty property)
        {
            if (property.isArray && property.propertyType != SerializedPropertyType.String)
            {
                return property.arraySize == 1 ? "1 item" : $"{property.arraySize.ToString(CultureInfo.InvariantCulture)} items";
            }
            if (property.propertyType == SerializedPropertyType.Enum)
            {
                string[] names = property.enumDisplayNames;
                int at = property.enumValueIndex;
                return at >= 0 && at < names.Length ? names[at] : at.ToString(CultureInfo.InvariantCulture);
            }
            if (property.propertyType == SerializedPropertyType.ObjectReference)
            {
                UnityEngine.Object referenced = property.objectReferenceValue;
                return referenced == null ? "None" : $"{referenced.name} ({referenced.GetType().Name})";
            }
            try
            {
                return property.boxedValue switch
                {
                    null => "None",
                    IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                    object other => other.ToString(),
                };
            }
            catch (Exception unread) when (unread is InvalidOperationException or NotSupportedException or ArgumentException)
            {
                // A value the serializer gives no single object for, as a managed reference's.
                return property.type;
            }
        }
    }
}
