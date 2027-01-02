using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Passenger.Unity
{
    /// <summary>A request of Passenger's this editor refuses, in words Passenger shows.</summary>
    public sealed class PassengerRefused : Exception
    {
        public PassengerRefused(string why) : base(why)
        {
        }
    }

    /// <summary>The link from this editor to the Passenger window open on its project: Passenger lists each window listening in
    /// its state (unity-editors), with the projects it is open on, a port and two secrets; the link connects to one naming
    /// this project, says the first secret, takes the window only once it answers with the second, then says hello. From
    /// then on each side asks the other in lines of JSON: a request's id, method and params, answered by its id with a result
    /// or an error, a message with no id only told. Passenger's requests run on the editor's main thread, between its
    /// frames; the console's messages are told as they come, those of a moment unlinked kept for the next window. Each load
    /// of the editor's code starts it and each unload ends it, its threads with it; entering Play mode keeps it.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerLink
    {
        /// <summary>The link's version, which Passenger reads from its hello: 2 takes an agent's edits (PassengerEditing), 3
        /// keeps Play mode's values (PassengerKeeping), lists what a reference may name and reads Unity's counters, 4
        /// records Play mode's frames for the profiler (PassengerFrames), 5 tells which scenes and prefab it holds unsaved
        /// (PassengerScenes).</summary>
        public const int Version = 5;

        private const string ListingFolder = "unity-editors";
        private const int Kept = 1000;
        private const int Recent = 200;

        private static readonly ConcurrentQueue<Action> OnMain = new ConcurrentQueue<Action>();
        private static readonly BlockingCollection<string> Outgoing = new BlockingCollection<string>(new ConcurrentQueue<string>(), 10000);
        private static readonly Queue<string> Unsent = new Queue<string>();
        private static readonly Dictionary<string, Func<JsonObject, JsonNode>> Handlers = new Dictionary<string, Func<JsonObject, JsonNode>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Func<JsonObject, IEnumerator<JsonNode>>> Stepped = new Dictionary<string, Func<JsonObject, IEnumerator<JsonNode>>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> Unhandled = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly List<(int? Id, IEnumerator<JsonNode> Steps)> Running = new List<(int?, IEnumerator<JsonNode>)>();
        private static readonly ConcurrentDictionary<int, ManualResetEventSlim> Waiting = new ConcurrentDictionary<int, ManualResetEventSlim>();
        private static readonly ConcurrentDictionary<int, JsonObject> Answers = new ConcurrentDictionary<int, JsonObject>();
        private static readonly Queue<JsonObject> Logs = new Queue<JsonObject>();
        private static string Folder = string.Empty;
        private static string UnityVersion = string.Empty;
        private static bool Batch;
        private static volatile TcpClient client;
        private static volatile NetworkStream stream;
        private static volatile bool ending;
        private static bool looking;
        private static volatile bool playing;
        private static volatile bool paused;
        private static volatile bool muted;
        private static string optimization = string.Empty;
        private static int asked;

        [OnCodeInitializing]
        private static void Initialize()
        {
            Folder = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            UnityVersion = Application.unityVersion;
            Batch = Application.isBatchMode;
            if (!MainEditor)
            {
                return;
            }
            playing = EditorApplication.isPlayingOrWillChangePlaymode;
            paused = EditorApplication.isPaused;
            muted = EditorUtility.audioMasterMute;
            optimization = CompilationPipeline.codeOptimization.ToString();
            Handle("play", _ =>
            {
                EditorApplication.EnterPlaymode();
                return new JsonObject { ["playing"] = true };
            });
            Handle("stop", _ =>
            {
                EditorApplication.ExitPlaymode();
                return new JsonObject { ["playing"] = false };
            });
            Handle("pause", _ =>
            {
                EditorApplication.isPaused = true;
                return new JsonObject { ["paused"] = true, ["frame"] = Time.frameCount };
            });
            Handle("unpause", _ =>
            {
                EditorApplication.isPaused = false;
                return new JsonObject { ["paused"] = false, ["frame"] = Time.frameCount };
            });
            Handle("refresh", _ =>
            {
                AssetDatabase.Refresh();
                return new JsonObject { ["compiling"] = EditorApplication.isCompiling, ["playing"] = EditorApplication.isPlaying };
            });
            Handle("state", _ => State());
            Handle("debugCode", _ => DebugCode());
            Handle("console", _ => ConsoleMessages());
            EditorApplication.update += Pump;
            EditorApplication.playModeStateChanged += PlayModeChanged;
            EditorApplication.pauseStateChanged += PauseChanged;
            EditorApplication.quitting += End;
            Application.logMessageReceivedThreaded += Logged;
            CompilationPipeline.compilationStarted += CompilationStarted;
            CompilationPipeline.assemblyCompilationFinished += AssemblyCompiled;
            CompilationPipeline.compilationFinished += CompilationFinished;
        }

        /// <summary>Whether this is the editor the person works in, never an import worker or a secondary process.</summary>
        public static bool MainEditor => !AssetDatabase.IsAssetImportWorkerProcess() && UnityEditor.MPE.ProcessService.level != UnityEditor.MPE.ProcessLevel.Secondary;

        /// <summary>The project's folder, as the editor opened it.</summary>
        public static string Project => Folder;

        /// <summary>Whether a Passenger window open on the project took the link.</summary>
        public static bool Linked { get; private set; }

        /// <summary>The program of the Passenger linked or last listed, which a file is opened with where no window answers.</summary>
        public static string Program { get; private set; }

        /// <summary>A request's handler by its method, run on the main thread: its result, or a <see cref="PassengerRefused"/>.</summary>
        public static void Handle(string method, Func<JsonObject, JsonNode> handler) => Handlers[method] = handler;

        /// <summary>A request's handler run a step between each of the editor's frames, a null step waiting for the next: its
        /// first other step its result, or a <see cref="PassengerRefused"/>.</summary>
        public static void HandleOverFrames(string method, Func<JsonObject, IEnumerator<JsonNode>> handler) => Stepped[method] = handler;

        /// <summary>Why a request is refused where no handler takes it, one that comes only with another package of Unity's.</summary>
        public static void Refuse(string method, string why) => Unhandled[method] = why;

        /// <summary>Tells Passenger what needs no answer; kept a while where no window is linked.</summary>
        public static void Tell(string method, JsonObject parameters) => Send(new JsonObject { ["method"] = method, ["params"] = parameters }, keep: true);

        /// <summary>Asks Passenger, waiting at most <paramref name="limit"/>: its answer's result, or null where no window is
        /// linked, it refused, or it gave no answer in time.</summary>
        public static JsonNode Ask(string method, JsonObject parameters, TimeSpan limit)
        {
            if (!Linked)
            {
                return null;
            }
            int id = Interlocked.Increment(ref asked);
            using (ManualResetEventSlim answered = new ManualResetEventSlim())
            {
                Waiting[id] = answered;
                Send(new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters }, keep: false);
                answered.Wait(limit);
                Waiting.TryRemove(id, out _);
                return Answers.TryRemove(id, out JsonObject answer) ? answer["result"] : null;
            }
        }

        /// <summary>Ends the link as the editor unloads its code, so nothing of it outlives the code.</summary>
        [OnCodeDeinitializing]
        private static void Deinitialize()
        {
            EditorApplication.update -= Pump;
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            EditorApplication.pauseStateChanged -= PauseChanged;
            EditorApplication.quitting -= End;
            Application.logMessageReceivedThreaded -= Logged;
            CompilationPipeline.compilationStarted -= CompilationStarted;
            CompilationPipeline.assemblyCompilationFinished -= AssemblyCompiled;
            CompilationPipeline.compilationFinished -= CompilationFinished;
            // A stepped request's own clean-up (its finally) runs as it is let go, the code it is going with.
            foreach ((int? _, IEnumerator<JsonNode> steps) in Running)
            {
                steps.Dispose();
            }
            Running.Clear();
            End();
        }

        /// <summary>The errors of the compilation under way, told as it ends.</summary>
        private static readonly JsonArray CompileErrors = new JsonArray();

        private static void CompilationStarted(object _)
        {
            CompileErrors.Clear();
            Tell("compiling", new JsonObject());
        }

        private static void AssemblyCompiled(string assembly, CompilerMessage[] messages)
        {
            foreach (CompilerMessage message in messages)
            {
                if (message.type == CompilerMessageType.Error)
                {
                    CompileErrors.Add(new JsonObject { ["file"] = message.file, ["line"] = message.line, ["column"] = message.column, ["message"] = message.message });
                }
            }
        }

        /// <summary>A compilation ended: its errors told, the code loaded again after it where there were none.</summary>
        private static void CompilationFinished(object _) => Tell("compiled", new JsonObject { ["errors"] = CompileErrors.DeepClone() });

        private static void PlayModeChanged(PlayModeStateChange _) => Changed();

        private static void PauseChanged(PauseState _) => Changed();

        /// <summary>The editor's state as Passenger reads it.</summary>
        private static JsonObject State() => new JsonObject { ["playing"] = playing, ["paused"] = paused, ["muted"] = muted };

        /// <summary>The editor's state told again where something of it changed that raises no event of Unity's (its audio muted).</summary>
        public static void TellState() => Changed();

        /// <summary>Play mode or its pause changed: the state kept for the other threads, and told.</summary>
        private static void Changed()
        {
            playing = EditorApplication.isPlayingOrWillChangePlaymode;
            paused = EditorApplication.isPaused;
            muted = EditorUtility.audioMasterMute;
            Tell("state", State());
        }

        /// <summary>A console message told as it comes, on whichever thread logged it, the last ones kept for <see cref="ConsoleMessages"/>.</summary>
        private static void Logged(string message, string stack, LogType type)
        {
            JsonObject logged = new JsonObject { ["type"] = type.ToString(), ["message"] = message, ["stack"] = stack ?? string.Empty };
            lock (Logs)
            {
                Logs.Enqueue((JsonObject)logged.DeepClone());
                if (Logs.Count > Recent)
                {
                    Logs.Dequeue();
                }
            }
            Tell("log", logged);
        }

        /// <summary>The console's last messages since the editor last loaded its code, oldest first.</summary>
        private static JsonObject ConsoleMessages()
        {
            lock (Logs)
            {
                return new JsonObject { ["messages"] = new JsonArray(Logs.Select(m => (JsonNode)m.DeepClone()).ToArray()) };
            }
        }

        /// <summary>Has Unity compile the project's code for debugging where it compiles it for release, which it does at once
        /// outside Play mode, loading the code again (this link with it); whether it changed anything.</summary>
        private static JsonObject DebugCode()
        {
            if (CompilationPipeline.codeOptimization == CodeOptimization.Debug)
            {
                return new JsonObject { ["changed"] = false };
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new PassengerRefused("The Unity Editor compiles the project's code for release and is in Play mode: stop it, then switch to Debug");
            }
            CompilationPipeline.codeOptimization = CodeOptimization.Debug;
            return new JsonObject { ["changed"] = true };
        }

        /// <summary>Passenger's requests, run between the editor's frames; the link looked for from the first, once the editor
        /// has done what it began loading its code with (a method its command line names), so a window it links to is answered.</summary>
        private static void Pump()
        {
            if (!looking)
            {
                looking = true;
                new Thread(Look) { IsBackground = true, Name = "Passenger's link" }.Start();
                new Thread(Write) { IsBackground = true, Name = "Passenger's link, writing" }.Start();
            }
            while (OnMain.TryDequeue(out Action next))
            {
                next();
            }
            for (int at = Running.Count - 1; at >= 0; at--)
            {
                (int? id, IEnumerator<JsonNode> steps) = Running[at];
                if (Step(id, steps))
                {
                    Running.RemoveAt(at);
                }
            }
        }

        /// <summary>A stepped request's next step: whether it ended, answered with its result or its refusal.</summary>
        private static bool Step(int? id, IEnumerator<JsonNode> steps)
        {
            try
            {
                if (steps.MoveNext() && steps.Current is null)
                {
                    return false;
                }
                Answered(id, steps.Current ?? new JsonObject(), null);
            }
            catch (PassengerRefused refused)
            {
                Answered(id, null, refused.Message);
            }
            catch (Exception failed)
            {
                Debug.LogException(failed);
                Answered(id, null, $"{failed.GetType().Name}: {failed.Message}");
            }
            steps.Dispose();
            return true;
        }

        private static void Answered(int? id, JsonNode result, string error)
        {
            if (id is not null)
            {
                Send(error is null ? new JsonObject { ["id"] = id, ["result"] = result } : new JsonObject { ["id"] = id, ["error"] = error }, keep: false);
            }
        }

        /// <summary>Looks for a window listing this project until one takes the link, then reads it until it ends, again and
        /// again until the editor reloads its scripts or quits.</summary>
        private static void Look()
        {
            while (!ending)
            {
                foreach (JsonObject listed in Listed())
                {
                    if (!ending && Connect(listed))
                    {
                        Read();
                    }
                }
                Thread.Sleep(2000);
            }
        }

        /// <summary>The windows Passenger lists as listening whose folders hold this project, its program kept from any.</summary>
        private static List<JsonObject> Listed()
        {
            List<JsonObject> found = new List<JsonObject>();
            string listings = Path.Combine(PassengerPrograms.StateRoot(), ListingFolder);
            if (!Directory.Exists(listings))
            {
                return found;
            }
            foreach (string file in Directory.GetFiles(listings, "*.json"))
            {
                try
                {
                    if (JsonNode.Parse(File.ReadAllText(file)) is JsonObject listing && listing["folders"] is JsonArray folders)
                    {
                        if (listing["program"]?.GetValue<string>() is string program && File.Exists(program))
                        {
                            Program = program;
                        }
                        foreach (JsonNode folder in folders)
                        {
                            if (folder?.GetValue<string>() is string named && PassengerPrograms.Same(named, Folder))
                            {
                                found.Add(listing);
                                break;
                            }
                        }
                    }
                }
                catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
                {
                    // A listing being written or gone names no window to take now.
                }
            }
            return found;
        }

        /// <summary>This editor's process id, read through its Process, which every framework Unity may compile the package
        /// against has: .NET Standard 2.1 has no Environment.ProcessId.</summary>
        private static int EditorProcess()
        {
            using (System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess())
            {
                return self.Id;
            }
        }

        /// <summary>Connects to a listed window: its secret said, its own heard, and hello answered.</summary>
        private static bool Connect(JsonObject listed)
        {
            TcpClient tried = new TcpClient();
            try
            {
                if (!tried.ConnectAsync("127.0.0.1", listed["port"]?.GetValue<int>() ?? 0).Wait(1000) || !tried.Connected)
                {
                    tried.Dispose();
                    return false;
                }
                NetworkStream wire = tried.GetStream();
                wire.ReadTimeout = 5000;
                byte[] token = Encoding.UTF8.GetBytes((listed["token"]?.GetValue<string>() ?? string.Empty) + "\n");
                wire.Write(token, 0, token.Length);
                if (ReadLine(wire) != listed["reply"]?.GetValue<string>())
                {
                    tried.Dispose();
                    return false;
                }
                JsonObject hello = new JsonObject
                {
                    ["folder"] = Folder,
                    ["editor"] = EditorProcess(),
                    ["unity"] = UnityVersion,
                    ["package"] = Version,
                    ["playing"] = playing,
                    ["paused"] = paused,
                    ["optimization"] = optimization,
                    ["batch"] = Batch,
                    ["unsaved"] = PassengerScenes.Unsaved(),
                };
                byte[] asking = Encoding.UTF8.GetBytes(new JsonObject { ["id"] = 0, ["method"] = "hello", ["params"] = hello }.ToJsonString() + "\n");
                wire.Write(asking, 0, asking.Length);
                if (JsonNode.Parse(ReadLine(wire) ?? "null") is not JsonObject answer || answer["result"] is not JsonObject)
                {
                    tried.Dispose();
                    return false;
                }
                wire.ReadTimeout = Timeout.Infinite;
                Program = listed["program"]?.GetValue<string>() ?? Program;
                client = tried;
                stream = wire;
                lock (Unsent)
                {
                    Linked = true;
                    while (Unsent.Count > 0 && !Outgoing.IsAddingCompleted)
                    {
                        Outgoing.TryAdd(Unsent.Dequeue());
                    }
                }
                return true;
            }
            catch (Exception failed) when (failed is IOException or SocketException or AggregateException or JsonException or InvalidOperationException or ObjectDisposedException)
            {
                tried.Dispose();
                return false;
            }
        }

        /// <summary>A line read a byte at a time, so nothing after it is read before the link is taken; null at the end.</summary>
        private static string ReadLine(Stream from)
        {
            List<byte> line = new List<byte>();
            while (true)
            {
                int next = from.ReadByte();
                if (next < 0)
                {
                    return null;
                }
                if (next == '\n')
                {
                    return Encoding.UTF8.GetString(line.ToArray()).TrimEnd('\r');
                }
                line.Add((byte)next);
            }
        }

        /// <summary>Reads the linked window's lines until the link ends: an answer handed to its asker, a request run on the
        /// main thread and answered from there.</summary>
        private static void Read()
        {
            try
            {
                using StreamReader reader = new StreamReader(stream, new UTF8Encoding(false), false, 4096, leaveOpen: true);
                while (!ending && reader.ReadLine() is string line)
                {
                    if (JsonNode.Parse(line) is not JsonObject message)
                    {
                        continue;
                    }
                    int? id = message["id"]?.GetValue<int>();
                    string method = message["method"]?.GetValue<string>();
                    if (method is null)
                    {
                        if (id is int answered && Waiting.TryGetValue(answered, out ManualResetEventSlim waiting))
                        {
                            Answers[answered] = message;
                            waiting.Set();
                        }
                        continue;
                    }
                    JsonObject parameters = message["params"] as JsonObject ?? new JsonObject();
                    OnMain.Enqueue(() => Answer(id, method, parameters));
                }
            }
            catch (Exception ended) when (ended is IOException or SocketException or ObjectDisposedException or JsonException or InvalidOperationException)
            {
                // The window closed or the link broke: another is looked for.
            }
            finally
            {
                Linked = false;
                stream = null;
                client?.Dispose();
                client = null;
            }
        }

        /// <summary>A request of Passenger's run on the main thread and answered where it asked for one.</summary>
        private static void Answer(int? id, string method, JsonObject parameters)
        {
            try
            {
                if (Stepped.TryGetValue(method, out Func<JsonObject, IEnumerator<JsonNode>> steps))
                {
                    IEnumerator<JsonNode> started = steps(parameters);
                    if (!Step(id, started))
                    {
                        Running.Add((id, started));
                    }
                    return;
                }
                Answered(id, Handlers.TryGetValue(method, out Func<JsonObject, JsonNode> handle) ? handle(parameters)
                    : throw new PassengerRefused(Unhandled.TryGetValue(method, out string why) ? why : $"This Unity Editor's Passenger package takes no {method}: update it from Passenger"), null);
            }
            catch (PassengerRefused refused)
            {
                Answered(id, null, refused.Message);
            }
            catch (Exception failed)
            {
                // Unity's own failure in a request, which Passenger still hears the end of rather than waiting on.
                Debug.LogException(failed);
                Answered(id, null, $"{failed.GetType().Name}: {failed.Message}");
            }
        }

        /// <summary>A message for the linked window; one to keep while none is linked waits for the next, the oldest dropped.</summary>
        private static void Send(JsonObject message, bool keep)
        {
            string line = message.ToJsonString();
            lock (Unsent)
            {
                if (Linked && !Outgoing.IsAddingCompleted)
                {
                    Outgoing.TryAdd(line);
                }
                else if (keep)
                {
                    Unsent.Enqueue(line);
                    if (Unsent.Count > Kept)
                    {
                        Unsent.Dequeue();
                    }
                }
            }
        }

        /// <summary>Writes each line to the linked window as it comes, off the editor's threads.</summary>
        private static void Write()
        {
            try
            {
                foreach (string line in Outgoing.GetConsumingEnumerable())
                {
                    if (stream is NetworkStream wire)
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                        try
                        {
                            wire.Write(bytes, 0, bytes.Length);
                        }
                        catch (Exception gone) when (gone is IOException or ObjectDisposedException or SocketException)
                        {
                            // The window went: the reader looks for another.
                        }
                    }
                }
            }
            catch (ObjectDisposedException)
            {
                // The editor reloads its scripts: this link ends with them.
            }
        }

        /// <summary>Ends the link as the editor unloads its code or quits, so no thread of it outlives them.</summary>
        private static void End()
        {
            ending = true;
            lock (Unsent)
            {
                Linked = false;
                Outgoing.CompleteAdding();
            }
            client?.Dispose();
        }
    }
}
