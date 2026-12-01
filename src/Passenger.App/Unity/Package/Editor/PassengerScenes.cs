using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Passenger.Unity
{
    /// <summary>The scenes the editor has loaded as Passenger's Live Visual Tree reads them while it plays: each scene and its
    /// GameObjects in the hierarchy's order, carried flat with how many children each holds (scene), each by its entity id,
    /// its components' types and whether it is active in the hierarchy; one GameObject looked at closely, its components'
    /// serialized properties as the Inspector shows them and its project script's file (object). A change of the hierarchy
    /// in Play mode is told (hierarchy), at most twice a second.</summary>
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
        private static string TypeOf(GameObject node)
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
            if (!ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out ulong raw)
                || EditorUtility.EntityIdToObject(EntityId.FromULong(raw)) is not GameObject node)
            {
                throw new PassengerRefused("That GameObject is gone: read the scene again");
            }
            JsonArray properties = new JsonArray
            {
                Property("Active", nameof(GameObject), "bool", node.activeSelf ? "True" : "False"),
                Property("Tag", nameof(GameObject), "string", node.tag),
                Property("Layer", nameof(GameObject), "int", LayerMask.LayerToName(node.layer) is { Length: > 0 } layer ? layer : node.layer.ToString(CultureInfo.InvariantCulture)),
            };
            string script = null;
            foreach (Component component in node.GetComponents<Component>())
            {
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
                        properties.Add(Property(property.displayName, owner, property.type, Shown(property)));
                    }
                }
            }
            return new JsonObject { ["name"] = node.name, ["type"] = TypeOf(node), ["script"] = script, ["properties"] = properties };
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
