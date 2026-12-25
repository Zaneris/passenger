using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Passenger.Unity
{
    /// <summary>Passenger's clicks, keys, text and wheel turns in the game the editor plays, through Unity's Input System: each
    /// a change of the mouse's or the keyboard's state made inside the game's own input update (InputState.Change from
    /// onBeforeUpdate), one change an update, so the game reads each press in the frame it comes as it reads its hardware's;
    /// text as the keyboard's. A change made there reaches the game whether or not a Game view has the focus, the project's
    /// input settings untouched. uGUI's event systems take a pointer only while told the application has the focus, so each
    /// is told so for the input's frames, then told what Unity says. While Select Element picks, a pointer's press in the Game
    /// view picks what is drawn there instead (PassengerPicks). Compiled only where the project has the Input System.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerInput
    {
        /// <summary>The type of uGUI's event system, which this assembly finds by name, as the project may have no uGUI.</summary>
        private const string EventSystemType = "UnityEngine.EventSystems.EventSystem";

        /// <summary>How long, in the editor's time, a request's changes may wait for the game's input updates.</summary>
        private const double Patience = 20;

        private static readonly Queue<Action> Changes = new Queue<Action>();
        private static int changedAt = -1;
        private static bool listening;
        private static bool hearing;

        /// <summary>The pointer whose press picked and is still down, which the game is told nothing of; null for none.</summary>
        private static Pointer taken;

        [OnCodeInitializing]
        private static void Register()
        {
            if (!PassengerLink.MainEditor)
            {
                return;
            }
            PassengerLink.HandleOverFrames("click", Click);
            PassengerLink.HandleOverFrames("key", Keys);
            PassengerLink.HandleOverFrames("type", Type);
            PassengerLink.HandleOverFrames("scroll", Scroll);
            EditorApplication.playModeStateChanged += PlayModeChanged;
            // The Input System takes no listener until it is up, after the code's first load.
            EditorApplication.delayCall += Hear;
        }

        [OnCodeDeinitializing]
        private static void Unregister()
        {
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            EditorApplication.delayCall -= Hear;
            if (hearing)
            {
                hearing = false;
                try
                {
                    InputSystem.onEvent -= Heard;
                }
                catch (ArgumentNullException)
                {
                    // The Input System went first, its listeners with it.
                }
            }
            taken = null;
            Changes.Clear();
            Listen(false);
        }

        /// <summary>Hears the input updates while there are changes to make, the Input System up by then.</summary>
        private static void Listen(bool now)
        {
            // Heard again however it was before: entering Play mode may have the Input System let go of what it called.
            if (now || listening)
            {
                InputSystem.onBeforeUpdate -= BeforeUpdate;
            }
            if (now)
            {
                InputSystem.onBeforeUpdate += BeforeUpdate;
            }
            listening = now;
        }

        /// <summary>The changes still to make end with Play mode.</summary>
        private static void PlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode)
            {
                taken = null;
                Changes.Clear();
            }
        }

        private static void Hear()
        {
            if (!hearing)
            {
                InputSystem.onEvent += Heard;
                hearing = true;
            }
        }

        /// <summary>A press of a pointer in the Game view while Select Element picks: the GameObject drawn at its point picked,
        /// and the press taken out of each event that carries it until it is let go, so neither the pointer's state nor an
        /// action tells the game of it.</summary>
        private static void Heard(InputEventPtr heard, InputDevice device)
        {
            if (device is not Pointer pointer || !(heard.IsA<StateEvent>() || heard.IsA<DeltaStateEvent>())
                || !pointer.press.ReadValueFromEvent(heard, out float pressed))
            {
                return;
            }
            if (pressed < 0.5f)
            {
                // Let go anywhere, over another of the editor's windows too.
                taken = taken == pointer ? null : taken;
                return;
            }
            if (InputState.currentUpdateType == InputUpdateType.Editor)
            {
                return;
            }
            if (taken != pointer)
            {
                if (!PassengerPicks.Picking || pointer.press.isPressed)
                {
                    return;
                }
                taken = pointer;
                PassengerPicks.Clicked(pointer.position.ReadValueFromEvent(heard, out Vector2 at) ? at : pointer.position.ReadValue());
            }
            if (pointer is Touchscreen)
            {
                // A touch's press is its phase, which no value is written as.
                heard.handled = true;
                return;
            }
            pointer.press.WriteValueIntoEvent(0f, heard);
        }

        /// <summary>The next change, made in the update the game reads its input in.</summary>
        private static void BeforeUpdate()
        {
            if (Changes.Count > 0 && EditorApplication.isPlaying && InputState.currentUpdateType == GameUpdate)
            {
                Changes.Dequeue()();
                changedAt = Time.frameCount;
            }
        }

        /// <summary>The update the project's settings have the game read its input in.</summary>
        private static InputUpdateType GameUpdate => InputSystem.settings.updateMode switch
        {
            InputSettings.UpdateMode.ProcessEventsInFixedUpdate => InputUpdateType.Fixed,
            InputSettings.UpdateMode.ProcessEventsManually => InputUpdateType.Manual,
            _ => InputUpdateType.Dynamic,
        };

        private static void Change<TState>(InputDevice device, TState state) where TState : struct, IInputStateTypeInfo =>
            Changes.Enqueue(() => InputState.Change(device, state, GameUpdate));

        private static IEnumerator<JsonNode> Click(JsonObject asked)
        {
            Mouse mouse = Playing(Mouse.current, "mouse");
            Vector2 point = PassengerPicks.PointOf(asked, out string aimed);
            MouseButton button = (asked["button"]?.GetValue<int>() ?? 0) switch
            {
                1 => MouseButton.Right,
                2 => MouseButton.Middle,
                _ => MouseButton.Left,
            };
            Keyboard holding = Hold(asked);
            Change(mouse, new MouseState { position = point });
            for (int click = 1; click <= Math.Max(1, asked["count"]?.GetValue<int>() ?? 1); click++)
            {
                Change(mouse, new MouseState { position = point, clickCount = (ushort)click }.WithButton(button));
                Change(mouse, new MouseState { position = point });
            }
            LetGo(holding);
            return Done(new JsonObject { ["x"] = point.x, ["y"] = Screen.height - point.y, ["on"] = aimed, ["width"] = Screen.width, ["height"] = Screen.height });
        }

        /// <summary>Each chord held an update, then let go, its text typed as it is pressed; every key read before any is pressed.</summary>
        private static IEnumerator<JsonNode> Keys(JsonObject asked)
        {
            Keyboard keyboard = Playing(Keyboard.current, "keyboard");
            List<(Key[] Pressed, string Text)> chords = new List<(Key[], string)>();
            foreach (JsonNode chord in asked["keys"] as JsonArray ?? new JsonArray())
            {
                List<Key> pressed = new List<Key>(KeysNamed(chord?["modifiers"] as JsonArray)) { KeyNamed(chord?["key"]?.GetValue<string>()) };
                chords.Add((pressed.ToArray(), chord?["text"]?.GetValue<string>() ?? string.Empty));
            }
            foreach ((Key[] pressed, string text) in chords)
            {
                Changes.Enqueue(() =>
                {
                    InputState.Change(keyboard, new KeyboardState(pressed), GameUpdate);
                    foreach (char typed in text)
                    {
                        InputSystem.QueueTextEvent(keyboard, typed);
                    }
                });
                Change(keyboard, new KeyboardState());
            }
            return Done(new JsonObject());
        }

        /// <summary>Text a character an update, as the keyboard's text; a newline Enter and a tab Tab, pressed.</summary>
        private static IEnumerator<JsonNode> Type(JsonObject asked)
        {
            Keyboard keyboard = Playing(Keyboard.current, "keyboard");
            foreach (char typed in asked["text"]?.GetValue<string>() ?? string.Empty)
            {
                if (typed is '\n' or '\t')
                {
                    Change(keyboard, new KeyboardState(typed == '\n' ? Key.Enter : Key.Tab));
                    Change(keyboard, new KeyboardState());
                }
                else if (typed != '\r')
                {
                    Changes.Enqueue(() => InputSystem.QueueTextEvent(keyboard, typed));
                }
            }
            return Done(new JsonObject());
        }

        /// <summary>The wheel turned over a point, a notch as the project's settings have the Input System count one.</summary>
        private static IEnumerator<JsonNode> Scroll(JsonObject asked)
        {
            Mouse mouse = Playing(Mouse.current, "mouse");
            Vector2 point = PassengerPicks.PointOf(asked, out string aimed);
            float notch = InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange
                && Application.platform == RuntimePlatform.WindowsEditor ? 120 : 1;
            Vector2 turned = new Vector2((asked["dx"]?.GetValue<float>() ?? 0) * notch, -(asked["dy"]?.GetValue<float>() ?? 0) * notch);
            Keyboard holding = Hold(asked);
            Change(mouse, new MouseState { position = point });
            Change(mouse, new MouseState { position = point, scroll = turned });
            Change(mouse, new MouseState { position = point });
            LetGo(holding);
            return Done(new JsonObject { ["x"] = point.x, ["y"] = Screen.height - point.y, ["on"] = aimed, ["width"] = Screen.width, ["height"] = Screen.height });
        }

        /// <summary>The modifiers a pointer's input names held from its first change, on the keyboard they are held on; null for none.</summary>
        private static Keyboard Hold(JsonObject asked)
        {
            Key[] held = KeysNamed(asked["modifiers"] as JsonArray);
            if (held.Length == 0)
            {
                return null;
            }
            Keyboard keyboard = Playing(Keyboard.current, "keyboard");
            Change(keyboard, new KeyboardState(held));
            return keyboard;
        }

        /// <summary>The modifiers held let go once the pointer's input is done.</summary>
        private static void LetGo(Keyboard holding)
        {
            if (holding != null)
            {
                Change(holding, new KeyboardState());
            }
        }

        /// <summary>Waits, the event systems told the application has the focus, until each change is made and the game has run
        /// a frame past the last; then answers.</summary>
        private static IEnumerator<JsonNode> Done(JsonObject answer)
        {
            Listen(true);
            List<MonoBehaviour> told = TellFocused();
            double from = EditorApplication.timeSinceStartup;
            try
            {
                while (Changes.Count > 0 || Time.frameCount <= changedAt)
                {
                    if (!EditorApplication.isPlaying)
                    {
                        throw new PassengerRefused("The Unity Editor stopped playing before the input was done");
                    }
                    if (EditorApplication.timeSinceStartup - from > Patience)
                    {
                        Changes.Clear();
                        throw new PassengerRefused($"The game ran no input update of the Input System's {GameUpdate} kind in {Patience} s, so the input was not all given");
                    }
                    yield return null;
                }
            }
            finally
            {
                if (Changes.Count == 0)
                {
                    Listen(false);
                }
                foreach (MonoBehaviour system in told)
                {
                    if (system != null)
                    {
                        system.SendMessage("OnApplicationFocus", Application.isFocused, SendMessageOptions.DontRequireReceiver);
                    }
                }
            }
            yield return answer;
        }

        /// <summary>The event systems of the scenes playing, each told the application has the focus.</summary>
        private static List<MonoBehaviour> TellFocused()
        {
            List<MonoBehaviour> told = new List<MonoBehaviour>();
            foreach (MonoBehaviour each in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude))
            {
                if (each.GetType().FullName == EventSystemType)
                {
                    each.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
                    told.Add(each);
                }
            }
            return told;
        }

        /// <summary>The device the input goes through, refused where the editor isn't playing or runs paused, or has no such device.</summary>
        private static T Playing<T>(T device, string what) where T : InputDevice
        {
            if (!EditorApplication.isPlaying)
            {
                throw new PassengerRefused("The Unity Editor is not playing: input reaches the game only in Play mode");
            }
            if (EditorApplication.isPaused)
            {
                throw new PassengerRefused("The Unity Editor's Play mode is paused, and the game takes input only as it runs: resume it");
            }
            return device ?? throw new PassengerRefused($"The Input System in this editor has no {what}");
        }

        private static Key[] KeysNamed(JsonArray names)
        {
            List<Key> keys = new List<Key>();
            foreach (JsonNode name in names ?? new JsonArray())
            {
                keys.Add(KeyNamed(name?.GetValue<string>()));
            }
            return keys.ToArray();
        }

        private static Key KeyNamed(string name) =>
            Enum.TryParse(name, out Key key) && key != Key.None ? key : throw new PassengerRefused($"The Input System has no key {name}");
    }
}
