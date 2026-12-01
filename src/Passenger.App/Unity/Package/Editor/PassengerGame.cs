using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Passenger.Unity
{
    /// <summary>The game the editor plays as Passenger's agents see it: its loop run a frame while paused (step), its audio
    /// muted or let play as the Game view's Mute Audio does (mute); its Game view as its cameras draw it (picture), each
    /// camera drawing to the screen rendered in depth order into one texture through its render pipeline's request, the
    /// canvases over the screen drawn by the last, at most <see cref="Largest"/> pixels a side, its pixels carried as Unity
    /// reads them (RGBA, the bottom row first) for Passenger to make a picture of. With no render pipeline assigned Unity's
    /// cameras draw nothing, which it says. Clicks, keys and text reach the game through Unity's Input System alone
    /// (PassengerInput), refused where the project has none.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerGame
    {
        /// <summary>The longest side a picture is drawn at, as Passenger takes any app's.</summary>
        private const int Largest = 1600;

        [OnCodeInitializing]
        private static void Register()
        {
            if (!PassengerLink.MainEditor)
            {
                return;
            }
            PassengerLink.Handle("picture", _ => Picture());
            PassengerLink.HandleOverFrames("step", _ => Step());
            PassengerLink.Handle("mute", asked =>
            {
                EditorUtility.audioMasterMute = asked["muted"]?.GetValue<bool>() == true;
                PassengerLink.TellState();
                return new JsonObject { ["muted"] = EditorUtility.audioMasterMute };
            });
            foreach (string input in new[] { "click", "key", "type", "scroll" })
            {
                PassengerLink.Refuse(input, "This project's game reads no input through Unity's Input System, which Passenger's clicks, keys and text go through: "
                    + "add the Input System package and set Active Input Handling to it in the Player settings");
            }
        }

        /// <summary>One frame of Play mode paused run, as the editor's Step does: the frames it has run once it ran, within a few
        /// seconds of the editor's time.</summary>
        private static IEnumerator<JsonNode> Step()
        {
            if (!EditorApplication.isPlaying)
            {
                throw new PassengerRefused("The Unity Editor is not playing: only Play mode's loop runs a frame at a time");
            }
            if (!EditorApplication.isPaused)
            {
                throw new PassengerRefused("The Unity Editor's Play mode runs: pause it to step it a frame");
            }
            int from = Time.frameCount;
            double until = EditorApplication.timeSinceStartup + 5;
            EditorApplication.Step();
            while (Time.frameCount == from)
            {
                if (EditorApplication.timeSinceStartup > until || !EditorApplication.isPlaying)
                {
                    throw new PassengerRefused("The Unity Editor ran no frame of Play mode within 5 seconds of its step");
                }
                yield return null;
            }
            yield return new JsonObject { ["frame"] = Time.frameCount };
        }

        private static JsonObject Picture()
        {
            if (!EditorApplication.isPlaying)
            {
                throw new PassengerRefused("The Unity Editor is not playing: its Game view is drawn only in Play mode");
            }
            if (GraphicsSettings.currentRenderPipeline == null)
            {
                throw new PassengerRefused("No Render Pipeline Asset is assigned, so the game's cameras render nothing: assign one in the Graphics settings");
            }
            Camera[] drawing = Camera.allCameras.Where(c => c.targetTexture == null).OrderBy(c => c.depth).ToArray();
            if (drawing.Length == 0)
            {
                throw new PassengerRefused("No camera of the game draws to its Game view");
            }
            int width = Math.Max(1, Screen.width);
            int height = Math.Max(1, Screen.height);
            float scale = Math.Min(1f, (float)Largest / Math.Max(width, height));
            int across = Math.Max(1, (int)(width * scale));
            int down = Math.Max(1, (int)(height * scale));
            RenderTexture target = RenderTexture.GetTemporary(across, down, 24, RenderTextureFormat.ARGB32);
            RenderTexture active = RenderTexture.active;
            Texture2D read = new Texture2D(across, down, TextureFormat.RGBA32, false);
            try
            {
                using Overlays overlays = new Overlays(drawing[drawing.Length - 1]);
                foreach (Camera camera in drawing)
                {
                    RenderPipeline.StandardRequest request = new RenderPipeline.StandardRequest { destination = target };
                    if (RenderPipeline.SupportsRenderRequest(camera, request))
                    {
                        RenderPipeline.SubmitRenderRequest(camera, request);
                        continue;
                    }
                    camera.targetTexture = target;
                    try
                    {
                        camera.Render();
                    }
                    finally
                    {
                        camera.targetTexture = null;
                    }
                }
                RenderTexture.active = target;
                PassengerPicks.DrawOutline();
                read.ReadPixels(new Rect(0, 0, across, down), 0, 0);
                read.Apply();
                return new JsonObject
                {
                    ["width"] = across,
                    ["height"] = down,
                    ["viewWidth"] = width,
                    ["viewHeight"] = height,
                    ["rgba"] = Convert.ToBase64String(read.GetRawTextureData()),
                };
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(read);
            }
        }

        /// <summary>The canvases drawn over the screen rather than by a camera, drawn by the last camera for one picture, then
        /// drawn over the screen again, all within one call, so the game never sees them otherwise.</summary>
        private sealed class Overlays : IDisposable
        {
#if PASSENGER_UI_MODULE
            private readonly List<(Canvas Canvas, Camera Camera, float Distance)> moved = new List<(Canvas, Camera, float)>();
#endif

            public Overlays(Camera last)
            {
#if PASSENGER_UI_MODULE
                foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                {
                    if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                    {
                        moved.Add((canvas, canvas.worldCamera, canvas.planeDistance));
                        canvas.renderMode = RenderMode.ScreenSpaceCamera;
                        canvas.worldCamera = last;
                        // Just past the near plane, so nothing the camera sees stands in front of what the canvas draws.
                        canvas.planeDistance = last.nearClipPlane + 0.01f;
                    }
                }
                Canvas.ForceUpdateCanvases();
#endif
            }

            public void Dispose()
            {
#if PASSENGER_UI_MODULE
                foreach ((Canvas canvas, Camera camera, float distance) in moved)
                {
                    if (canvas != null)
                    {
                        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                        canvas.worldCamera = camera;
                        canvas.planeDistance = distance;
                    }
                }
                Canvas.ForceUpdateCanvases();
#endif
            }
        }
    }
}
