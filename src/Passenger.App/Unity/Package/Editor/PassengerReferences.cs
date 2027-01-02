using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Passenger.Unity
{
    /// <summary>A GameObject's references as Passenger's Live Visual Tree reads and sets them in Play mode: what one names (an
    /// asset by its path, a scene's GameObject or component by its entity id, with where Keep finds it outside Play mode),
    /// what it may name (references: the loaded scenes' GameObjects or components of its type and the project's assets of
    /// it), and a rotation's Euler angles as the Inspector shows them.</summary>
    public static partial class PassengerScenes
    {
        /// <summary>How many objects a reference's choices list, past any list a person reads through.</summary>
        private const int MostChoices = 500;

        /// <summary>A rotation as Euler angles: a transform's as its Inspector shows them, which keep the angles it was given.</summary>
        private static Vector3 EulerOf(SerializedProperty property) =>
            property.propertyPath == "m_LocalRotation" && property.serializedObject.targetObject is Transform transform
                ? TransformUtils.GetInspectorRotation(transform)
                : property.quaternionValue.eulerAngles;

        /// <summary>The type a reference takes, as Unity writes it (PPtr&lt;$Material&gt;): Material.</summary>
        private static string ReferencedType(SerializedProperty property) =>
            property.type.StartsWith("PPtr<$", StringComparison.Ordinal) ? property.type.Substring(6).TrimEnd('>') : nameof(UnityEngine.Object);

        /// <summary>What a reference names: its name and type, and an asset's path (a part of one as path#name), or a scene
        /// object's entity id with where Keep finds it outside Play mode; null for none.</summary>
        internal static JsonObject ReferenceOf(UnityEngine.Object referenced)
        {
            if (referenced == null)
            {
                return null;
            }
            JsonObject named = new JsonObject { ["name"] = referenced.name, ["type"] = referenced.GetType().Name };
            string asset = AssetDatabase.GetAssetPath(referenced);
            if (asset.Length > 0)
            {
                named["asset"] = AssetDatabase.IsMainAsset(referenced) ? asset : $"{asset}#{referenced.name}";
                return named;
            }
            named["id"] = EntityId.ToULong(referenced.GetEntityId()).ToString(CultureInfo.InvariantCulture);
            if (referenced is GameObject or Component && PassengerKeeping.Of(referenced)["object"] is JsonNode kept)
            {
                named["keep"] = kept.GetValue<string>();
            }
            return named;
        }

        /// <summary>The object a reference's value names (<see cref="ReferenceOf(UnityEngine.Object)"/>): none for null or an
        /// empty object; an asset by its path; a scene's object by its entity id in Play mode, by where Keep finds it outside it.</summary>
        private static UnityEngine.Object Referenced(JsonNode value)
        {
            if (value is not JsonObject named || named.Count == 0)
            {
                return null;
            }
            if (Text(named, "asset") is string path)
            {
                return PassengerEditing.AssetAt(path);
            }
            UnityEngine.Object found = !EditorApplication.isPlaying && Text(named, "keep") is string kept
                ? GlobalObjectId.TryParse(kept, out GlobalObjectId id) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) : null
                : ulong.TryParse(Text(named, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out ulong raw) ? EditorUtility.EntityIdToObject(EntityId.FromULong(raw)) : null;
            return found != null ? found : throw new PassengerRefused($"{Text(named, "name") ?? "The object"} is gone from its scene");
        }

        private static string Text(JsonObject named, string member) =>
            named[member] is JsonValue value && value.TryGetValue(out string text) && text.Length > 0 ? text : null;

        /// <summary>What a GameObject's reference may name: the GameObjects, or components of its type, of the loaded scenes, by
        /// their GameObjects' paths, then the project's assets of its type, by their paths, at most <see cref="MostChoices"/>.</summary>
        private static JsonObject References(JsonObject asked)
        {
            (_, SerializedObject serialized, SerializedProperty property) = Asked(asked);
            using SerializedObject held = serialized;
            string named = ReferencedType(property);
            Type type = TypeCache.GetTypesDerivedFrom<UnityEngine.Object>().Where(t => t.Name == named).OrderBy(t => t.Namespace?.StartsWith("UnityEngine", StringComparison.Ordinal) == true ? 0 : 1).FirstOrDefault()
                ?? typeof(UnityEngine.Object);
            JsonArray items = new JsonArray();
            int beyond = 0;
            void Add(JsonObject item)
            {
                if (items.Count < MostChoices)
                {
                    items.Add(item);
                }
                else
                {
                    beyond++;
                }
            }
            if (type == typeof(GameObject) || typeof(Component).IsAssignableFrom(type))
            {
                for (int index = 0; index < SceneManager.sceneCount; index++)
                {
                    Scene scene = SceneManager.GetSceneAt(index);
                    if (!scene.isLoaded)
                    {
                        continue;
                    }
                    foreach (GameObject root in scene.GetRootGameObjects())
                    {
                        foreach (Transform each in root.GetComponentsInChildren<Transform>(true))
                        {
                            UnityEngine.Object candidate = type == typeof(GameObject) ? each.gameObject : each.GetComponent(type);
                            if (candidate != null)
                            {
                                JsonObject item = ReferenceOf(candidate);
                                item["where"] = $"{scene.name}/{PathOf(each)}";
                                Add(item);
                            }
                        }
                    }
                }
            }
            if (!typeof(Component).IsAssignableFrom(type))
            {
                foreach (string guid in AssetDatabase.FindAssets($"t:{type.Name}"))
                {
                    string asset = AssetDatabase.GUIDToAssetPath(guid);
                    Add(new JsonObject { ["name"] = Path.GetFileNameWithoutExtension(asset), ["type"] = type.Name, ["asset"] = asset, ["where"] = asset });
                }
            }
            JsonObject read = new JsonObject { ["type"] = named, ["items"] = items };
            if (beyond > 0)
            {
                read["beyond"] = beyond;
            }
            return read;
        }

        /// <summary>A transform's names from its scene's root, joined by /.</summary>
        private static string PathOf(Transform node) => node.parent == null ? node.name : $"{PathOf(node.parent)}/{node.name}";
    }
}
