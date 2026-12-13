using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Passenger.Unity
{
    /// <summary>Values Passenger set in Play mode kept back in the scenes they came from (keep), as Play mode itself keeps none:
    /// each named by the object it was set on as its scene holds it outside Play mode, which Play mode finds by the objects its
    /// scenes held as it began, one made as the game ran named by none (<see cref="Of"/>). Asked in Play mode, a keep waits for
    /// Play mode's end, through a reload of the editor's code too, and is told as it is done (kept); asked outside it, it is
    /// done at once. Each ask is one named step of Unity's Undo, every value it can set set and the rest refused each with why;
    /// a scene it changed is saved where it held no other change not saved, and left for the person to save where it did.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerKeeping
    {
        /// <summary>The keeps asked in Play mode and not yet done, as JSON, which a reload of the editor's code keeps.</summary>
        private const string Waiting = "PassengerKeeping.Waiting";

        /// <summary>Why a value is not kept, as Passenger words it: its object was made as the game ran, or is gone from its scene.</summary>
        private const string Made = "made";
        private const string Gone = "gone";

        /// <summary>The objects the loaded scenes held as Play mode began, by their scene and the id Play mode gives each, each
        /// with its id outside Play mode; null outside Play mode, or where it began before the editor linked.</summary>
        private static Dictionary<string, string> inScenes;

        [OnCodeInitializing]
        private static void Register()
        {
            if (!PassengerLink.MainEditor)
            {
                return;
            }
            PassengerLink.Handle("keep", Keep);
            EditorApplication.playModeStateChanged += PlayModeChanged;
        }

        [OnCodeDeinitializing]
        private static void Unregister() => EditorApplication.playModeStateChanged -= PlayModeChanged;

        private static void PlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                inScenes = PassengerLink.Linked ? Held() : null;
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                inScenes = null;
                // The scenes outside Play mode are back once the editor has drawn its first frame after it.
                EditorApplication.delayCall += KeepWaiting;
            }
        }

        /// <summary>Each GameObject and component of the loaded scenes by its place (<see cref="PlaceOf"/>), with its id.</summary>
        private static Dictionary<string, string> Held()
        {
            List<UnityEngine.Object> objects = new List<UnityEngine.Object>();
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (!scene.isLoaded)
                {
                    continue;
                }
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Transform node in root.GetComponentsInChildren<Transform>(true))
                    {
                        objects.Add(node.gameObject);
                        objects.AddRange(node.GetComponents<Component>().Where(c => c != null));
                    }
                }
            }
            GlobalObjectId[] ids = new GlobalObjectId[objects.Count];
            GlobalObjectId.GetGlobalObjectIdsSlow(objects.ToArray(), ids);
            Dictionary<string, string> held = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (GlobalObjectId id in ids)
            {
                held[PlaceOf(id)] = id.ToString();
            }
            return held;
        }

        /// <summary>An object's scene and its id there as Play mode gives it: an object of a prefab's instance, which outside
        /// Play mode names its prefab's object and the instance, is named in Play mode by the two ids joined as Unity joins them.</summary>
        private static string PlaceOf(GlobalObjectId id) =>
            $"{id.assetGUID}:{(id.targetPrefabId == 0 ? id.targetObjectId : (id.targetObjectId ^ id.targetPrefabId) & 0x7FFFFFFFFFFFFFFF)}";

        /// <summary>Where a value set on an object in Play mode is kept: the object's id outside Play mode and its scene, or why
        /// none (made: no scene held it as Play mode began).</summary>
        internal static JsonObject Of(UnityEngine.Object target)
        {
            GameObject node = target as GameObject ?? ((Component)target).gameObject;
            GlobalObjectId id = GlobalObjectId.GetGlobalObjectIdSlow(target);
            if (!EditorApplication.isPlaying || node.scene.path.Length == 0 || id.identifierType != 2)
            {
                return EditorApplication.isPlaying ? new JsonObject { ["why"] = Made } : new JsonObject { ["object"] = id.ToString(), ["scene"] = node.scene.path };
            }
            // Play mode begun before the editor linked: its objects are found as they are kept.
            string kept = inScenes is null ? id.ToString() : inScenes.TryGetValue(PlaceOf(id), out string held) ? held : null;
            return kept is null ? new JsonObject { ["why"] = Made } : new JsonObject { ["object"] = kept, ["scene"] = node.scene.path };
        }

        /// <summary>A keep asked: its title, and its values, each the object's id outside Play mode, the property's path, the
        /// value as Passenger sets it and the name it is said by. In Play mode it waits for the end, a later value of the same
        /// property taking an earlier one's place; outside it, it is done.</summary>
        private static JsonNode Keep(JsonObject asked)
        {
            // Leaving Play mode, its scenes are still the ones it plays until the editor has entered edit mode.
            if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return Kept(asked);
            }
            JsonArray waiting = JsonNode.Parse(SessionState.GetString(Waiting, "[]")) as JsonArray ?? new JsonArray();
            HashSet<string> later = new HashSet<string>(Values(asked).Select(KeyOf), StringComparer.Ordinal);
            foreach (JsonObject before in waiting.OfType<JsonObject>())
            {
                if (before["values"] is JsonArray values)
                {
                    foreach (JsonNode taken in values.Where(v => v is JsonObject value && later.Contains(KeyOf(value))).ToList())
                    {
                        values.Remove(taken);
                    }
                }
            }
            foreach (JsonNode emptied in waiting.Where(w => (w?["values"] as JsonArray)?.Count == 0).ToList())
            {
                waiting.Remove(emptied);
            }
            waiting.Add(asked.DeepClone());
            SessionState.SetString(Waiting, waiting.ToJsonString());
            return new JsonObject { ["waiting"] = true };
        }

        private static IEnumerable<JsonObject> Values(JsonObject asked) => (asked["values"] as JsonArray ?? new JsonArray()).OfType<JsonObject>();

        private static string KeyOf(JsonObject value) => $"{Text(value, "object")}|{Text(value, "path")}";

        private static string Text(JsonObject asked, string name) =>
            asked[name] is JsonValue value && value.TryGetValue(out string text) ? text : string.Empty;

        /// <summary>The keeps Play mode left waiting, done in turn and each told.</summary>
        private static void KeepWaiting()
        {
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }
            JsonArray waiting = JsonNode.Parse(SessionState.GetString(Waiting, "[]")) as JsonArray ?? new JsonArray();
            SessionState.EraseString(Waiting);
            foreach (JsonObject asked in waiting.OfType<JsonObject>())
            {
                PassengerLink.Tell("kept", Kept(asked));
            }
        }

        /// <summary>A keep's values set where they are kept as one named step of Unity's Undo: what was kept, what was not and
        /// why, and each scene it changed, saved or left unsaved.</summary>
        private static JsonObject Kept(JsonObject asked)
        {
            JsonArray kept = new JsonArray();
            JsonArray refused = new JsonArray();
            Dictionary<string, bool> unsaved = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                unsaved[scene.path] = scene.isDirty;
            }
            List<Scene> changed = new List<Scene>();
            try
            {
                PassengerEditing.OneStep(() =>
                {
                    foreach (JsonObject value in Values(asked))
                    {
                        string name = Text(value, "name");
                        UnityEngine.Object target = GlobalObjectId.TryParse(Text(value, "object"), out GlobalObjectId id) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) : null;
                        GameObject node = target as GameObject ?? (target as Component)?.gameObject;
                        if (node == null)
                        {
                            refused.Add(new JsonObject { ["name"] = name, ["why"] = Gone });
                            continue;
                        }
                        try
                        {
                            using SerializedObject serialized = new SerializedObject(target);
                            string path = Text(value, "path");
                            SerializedProperty property = serialized.FindProperty(path) ?? throw new PassengerRefused($"{target.GetType().Name} of {node.name} has no {path}");
                            PassengerScenes.Put(property, value["value"]);
                            serialized.ApplyModifiedProperties();
                            kept.Add(name);
                            if (!changed.Contains(node.scene))
                            {
                                changed.Add(node.scene);
                            }
                        }
                        catch (PassengerRefused refusal)
                        {
                            refused.Add(new JsonObject { ["name"] = name, ["why"] = refusal.Message });
                        }
                    }
                    // Nothing kept leaves no step of Undo behind it.
                    return kept.Count > 0 ? (0, Text(asked, "title")) : throw new PassengerRefused(string.Empty);
                });
            }
            catch (PassengerRefused) when (kept.Count == 0)
            {
                // Each value refused says why.
            }
            JsonArray saved = new JsonArray();
            JsonArray left = new JsonArray();
            foreach (Scene scene in changed)
            {
                if (unsaved.TryGetValue(scene.path, out bool held) && held || !EditorSceneManager.SaveScene(scene))
                {
                    left.Add(scene.path);
                }
                else
                {
                    saved.Add(scene.path);
                }
            }
            return new JsonObject { ["kept"] = kept, ["refused"] = refused, ["saved"] = saved, ["unsaved"] = left };
        }
    }
}
