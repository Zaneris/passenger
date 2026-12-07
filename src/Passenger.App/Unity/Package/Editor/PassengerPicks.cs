using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Passenger.Unity
{
    /// <summary>Passenger's Select Element in the game the editor plays: while it is on (pick), a click in the Game view picks
    /// the GameObject drawn at its point, a person's through the Input System (PassengerInput), an agent's asked at a point
    /// (pickAt), the game reading neither, and selects it in the editor's own Hierarchy; one GameObject a pick, after which the
    /// game takes its clicks again, a click that finds none leaving it on. What is drawn there is a UI element of a canvas over the screen first, the one drawn last,
    /// else, from the topmost camera drawing to the screen down, what its ray hits (Physics, Physics2D) and else whose
    /// renderer's bounds it passes through. The GameObject picked or chosen in Passenger is outlined in the Game view
    /// (outline), a rectangle drawn after the last camera and into a picture of the Game view, the scene left as it is.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerPicks
    {
        private static bool picking;
        private static GameObject outlined;
        private static Color outline = Color.yellow;
        private static Material lines;

        /// <summary>Whether a click in the Game view picks a GameObject now, rather than reaching the game.</summary>
        public static bool Picking => picking && EditorApplication.isPlaying;

        [OnCodeInitializing]
        private static void Register()
        {
            if (!PassengerLink.MainEditor)
            {
                return;
            }
            PassengerLink.Handle("pick", asked =>
            {
                if (!EditorApplication.isPlaying)
                {
                    throw new PassengerRefused("The Unity Editor is not playing: Select Element picks a GameObject only in Play mode");
                }
                picking = asked["on"]?.GetValue<bool>() == true;
                outline = ColourOf(asked);
                return new JsonObject { ["picking"] = picking };
            });
            PassengerLink.Handle("pickAt", asked =>
            {
                if (!Picking)
                {
                    throw new PassengerRefused("Select Element is off in the Unity Editor: turn it on to pick a GameObject");
                }
                return Pick(PointOf(asked, out _));
            });
            PassengerLink.Handle("outline", asked =>
            {
                outline = ColourOf(asked);
                outlined = asked["id"]?.GetValue<string>() is string id && EditorApplication.isPlaying ? PassengerScenes.Find(id) : null;
                return new JsonObject();
            });
            EditorApplication.playModeStateChanged += PlayModeChanged;
            RenderPipelineManager.endCameraRendering += Drawn;
        }

        [OnCodeDeinitializing]
        private static void Unregister()
        {
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            RenderPipelineManager.endCameraRendering -= Drawn;
            if (lines != null)
            {
                UnityEngine.Object.DestroyImmediate(lines);
            }
        }

        /// <summary>Picking and the outline end with Play mode.</summary>
        private static void PlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode)
            {
                picking = false;
                outlined = null;
            }
        }

        /// <summary>A person's click in the Game view while picking, at its point in the Input System's pixels from the Game
        /// view's bottom left: the GameObject drawn there picked and told.</summary>
        public static void Clicked(Vector2 point) => PassengerLink.Tell("picked", Pick(point));

        /// <summary>The GameObject drawn at a point picked, outlined, selected as the Hierarchy selects one, and picking ended; or
        /// none there, picking left on, with how many cameras draw to the Game view there.</summary>
        private static JsonObject Pick(Vector2 point)
        {
            GameObject found = At(point);
            if (found == null)
            {
                return new JsonObject { ["cameras"] = Camera.allCameras.Count(c => c.targetTexture == null && c.pixelRect.Contains(point)) };
            }
            picking = false;
            outlined = found;
            Selection.activeGameObject = found;
            return new JsonObject
            {
                ["id"] = EntityId.ToULong(found.GetEntityId()).ToString(CultureInfo.InvariantCulture),
                ["name"] = found.name,
                ["type"] = PassengerScenes.TypeOf(found),
            };
        }

        /// <summary>The GameObject drawn at a point of the Game view, or null.</summary>
        public static GameObject At(Vector2 point)
        {
#if PASSENGER_UI_MODULE
            if (OnCanvas(point) is GameObject shown)
            {
                return shown;
            }
#endif
            foreach (Camera camera in Camera.allCameras.Where(c => c.targetTexture == null && c.pixelRect.Contains(point)).OrderByDescending(c => c.depth))
            {
                Ray ray = camera.ScreenPointToRay(point);
                GameObject found = Hit(camera, ray);
                if (found == null)
                {
                    found = Bounded(camera, ray);
                }
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        /// <summary>The nearest collider a camera's ray hits, of the layers it draws, in 3D or 2D.</summary>
        private static GameObject Hit(Camera camera, Ray ray)
        {
            GameObject nearest = null;
#if PASSENGER_PHYSICS || PASSENGER_PHYSICS_2D
            float distance = float.PositiveInfinity;
#endif
#if PASSENGER_PHYSICS
            if (Physics.Raycast(ray, out RaycastHit hit, camera.farClipPlane, camera.cullingMask, QueryTriggerInteraction.Collide))
            {
                nearest = hit.collider.gameObject;
                distance = hit.distance;
            }
#endif
#if PASSENGER_PHYSICS_2D
            RaycastHit2D flat = Physics2D.GetRayIntersection(ray, camera.farClipPlane, camera.cullingMask);
            if (flat.collider != null && AlongTo(ray, flat.collider.transform.position.z, flat.distance) < distance)
            {
                nearest = flat.collider.gameObject;
            }
#endif
            return nearest;
        }

        /// <summary>How far along a ray a 2D collider stands, at its depth.</summary>
        private static float AlongTo(Ray ray, float depth, float otherwise) =>
            Mathf.Abs(ray.direction.z) < 1e-6f ? otherwise : (depth - ray.origin.z) / ray.direction.z;

        /// <summary>The nearest renderer of the layers a camera draws whose bounds its ray passes through.</summary>
        private static GameObject Bounded(Camera camera, Ray ray)
        {
            GameObject nearest = null;
            float distance = float.PositiveInfinity;
            foreach (Renderer renderer in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                if (renderer.enabled && (camera.cullingMask & (1 << renderer.gameObject.layer)) != 0
                    && renderer.bounds.IntersectRay(ray, out float along) && along < distance)
                {
                    nearest = renderer.gameObject;
                    distance = along;
                }
            }
            return nearest;
        }

#if PASSENGER_UI_MODULE
        /// <summary>The UI element of a canvas over the screen drawn last at a point: the canvases drawn over every camera's
        /// first, the highest sorted first, then within each the last its hierarchy draws.</summary>
        private static GameObject OnCanvas(Vector2 point)
        {
            IEnumerable<Canvas> canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)
                .Where(c => c.isRootCanvas && c.enabled && c.renderMode != RenderMode.WorldSpace)
                .OrderBy(c => c.renderMode == RenderMode.ScreenSpaceOverlay ? 0 : 1)
                .ThenByDescending(c => c.sortingOrder);
            foreach (Canvas canvas in canvases)
            {
                Camera seeing = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                CanvasRenderer[] drawn = canvas.GetComponentsInChildren<CanvasRenderer>(false);
                for (int at = drawn.Length - 1; at >= 0; at--)
                {
                    CanvasRenderer each = drawn[at];
                    if (!each.cull && each.GetInheritedAlpha() > 0 && each.transform is RectTransform rect
                        && RectTransformUtility.RectangleContainsScreenPoint(rect, point, seeing))
                    {
                        return each.gameObject;
                    }
                }
            }
            return null;
        }
#endif

        /// <summary>Where a pointer goes, in the Input System's pixels from the Game view's bottom left: the point given from its
        /// top left, else the middle of the GameObject named as its camera, or its canvas, draws it.</summary>
        public static Vector2 PointOf(JsonObject asked, out string aimed)
        {
            aimed = null;
            if (asked["id"]?.GetValue<string>() is not string id)
            {
                return new Vector2(asked["x"]?.GetValue<float>() ?? 0, Screen.height - (asked["y"]?.GetValue<float>() ?? 0));
            }
            GameObject node = PassengerScenes.Find(id);
            aimed = node.name;
#if PASSENGER_UI_MODULE
            if (node.transform is RectTransform rect && node.GetComponentInParent<Canvas>() is Canvas canvas)
            {
                Camera seeing = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                return RectTransformUtility.WorldToScreenPoint(seeing, rect.TransformPoint(rect.rect.center));
            }
#endif
            if (Camera.main is Camera camera)
            {
                Vector3 seen = camera.WorldToScreenPoint(node.GetComponent<Renderer>() is Renderer drawn ? drawn.bounds.center : node.transform.position);
                if (seen.z > 0)
                {
                    return new Vector2(seen.x, seen.y);
                }
            }
            throw new PassengerRefused($"{node.name} is drawn nowhere the main camera sees: give x and y in the Game view's pixels");
        }

        private static Color ColourOf(JsonObject asked) =>
            asked["outline"] is JsonArray rgb && rgb.Count == 3
                ? new Color(rgb[0].GetValue<float>(), rgb[1].GetValue<float>(), rgb[2].GetValue<float>())
                : outline;

        /// <summary>The outline drawn over what the last camera drawing to the screen drew.</summary>
        private static void Drawn(ScriptableRenderContext _, Camera camera)
        {
            if (Camera.allCameras.Where(c => c.targetTexture == null).OrderBy(c => c.depth).LastOrDefault() == camera)
            {
                DrawOutline();
            }
        }

        /// <summary>The outline drawn into the target drawn to now, as the screen is (a picture of it too): a rectangle about the
        /// GameObject as the screen shows it, in the Game view's pixels.</summary>
        public static void DrawOutline()
        {
            Camera last = Camera.allCameras.Where(c => c.targetTexture == null).OrderBy(c => c.depth).LastOrDefault();
            if (outlined == null || !EditorApplication.isPlaying || last == null || ScreenRect(outlined, last) is not Rect shown)
            {
                return;
            }
            if (lines == null)
            {
                if (Shader.Find("Hidden/Internal-Colored") is not Shader colored)
                {
                    return;
                }
                lines = new Material(colored) { hideFlags = HideFlags.HideAndDontSave };
                lines.SetInt("_Cull", (int)CullMode.Off);
                lines.SetInt("_ZWrite", 0);
                lines.SetInt("_ZTest", (int)CompareFunction.Always);
            }
            lines.SetPass(0);
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, Screen.width, 0, Screen.height);
            GL.Begin(GL.QUADS);
            GL.Color(outline);
            const float Width = 2;
            Quad(shown.xMin - Width, shown.yMin - Width, shown.xMax + Width, shown.yMin);
            Quad(shown.xMin - Width, shown.yMax, shown.xMax + Width, shown.yMax + Width);
            Quad(shown.xMin - Width, shown.yMin, shown.xMin, shown.yMax);
            Quad(shown.xMax, shown.yMin, shown.xMax + Width, shown.yMax);
            GL.End();
            GL.PopMatrix();

            static void Quad(float left, float bottom, float right, float top)
            {
                GL.Vertex3(left, bottom, 0);
                GL.Vertex3(left, top, 0);
                GL.Vertex3(right, top, 0);
                GL.Vertex3(right, bottom, 0);
            }
        }

        /// <summary>Where a GameObject shows on the screen, in pixels from its bottom left: a UI element's rectangle, else the
        /// bounds of what it and what it holds render as a camera sees them, else a small square at its place; null where
        /// it stands behind the camera.</summary>
        private static Rect? ScreenRect(GameObject node, Camera camera)
        {
            List<Vector3> corners = new List<Vector3>();
            Camera seeing = camera;
#if PASSENGER_UI_MODULE
            if (node.transform is RectTransform rect && node.GetComponentInParent<Canvas>() is Canvas canvas && canvas.renderMode != RenderMode.WorldSpace)
            {
                Vector3[] four = new Vector3[4];
                rect.GetWorldCorners(four);
                seeing = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                corners.AddRange(four.Select(c => (Vector3)RectTransformUtility.WorldToScreenPoint(seeing, c) + Vector3.forward));
            }
#endif
            if (corners.Count == 0)
            {
                Renderer[] drawn = node.GetComponentsInChildren<Renderer>(false);
                if (drawn.Length == 0)
                {
                    Vector3 at = camera.WorldToScreenPoint(node.transform.position);
                    corners.Add(at - new Vector3(6, 6, 0));
                    corners.Add(at + new Vector3(6, 6, 0));
                }
                else
                {
                    Bounds all = drawn[0].bounds;
                    foreach (Renderer each in drawn)
                    {
                        all.Encapsulate(each.bounds);
                    }
                    for (int corner = 0; corner < 8; corner++)
                    {
                        Vector3 from = all.center + Vector3.Scale(all.extents, new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                        corners.Add(camera.WorldToScreenPoint(from));
                    }
                }
            }
            if (corners.Any(c => c.z <= 0))
            {
                return null;
            }
            return Rect.MinMaxRect(corners.Min(c => c.x), corners.Min(c => c.y), corners.Max(c => c.x), corners.Max(c => c.y));
        }
    }
}
