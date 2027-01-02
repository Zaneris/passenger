using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Passenger.Unity
{
    /// <summary>The project's players, built for Passenger to run and debug: this machine's, a development build with script
    /// debugging of the scenes the build lists (the open scene where it lists none), where a start of its configuration asks,
    /// and any platform's CoreCLR player as Passenger's export asks it (its scenes in their order, a development build or not),
    /// by the editor linked to it (buildPlayer, exportPlayer) or by an editor Passenger starts in batch mode on the project
    /// (<see cref="BuildFromCommandLine"/>, <see cref="ExportFromCommandLine"/>). What it answers names the player's program
    /// and the scripting backend it runs on.</summary>
    public static partial class PassengerPlayers
    {
        /// <summary>The flag naming where a batch-mode build puts the player.</summary>
        private const string OutputFlag = "-passengerPlayer";

        /// <summary>The flags of a batch-mode export: its build target, a dedicated server's, a scene (once each, in order),
        /// and a build that is no development build.</summary>
        private const string TargetFlag = "-passengerTarget";
        private const string ServerFlag = "-passengerServer";
        private const string SceneFlag = "-passengerScene";
        private const string ReleaseFlag = "-passengerRelease";

        [OnCodeInitializing]
        private static void Register()
        {
            if (PassengerLink.MainEditor)
            {
                PassengerLink.Handle("buildPlayer", asked => Build(asked["output"]?.GetValue<string>(), null, false, null, true));
                PassengerLink.Handle("exportPlayer", asked => Build(asked["output"]?.GetValue<string>(), asked["target"]?.GetValue<string>(),
                    asked["server"]?.GetValue<bool>() == true, asked["scenes"]?.AsArray().Select(s => s?.GetValue<string>()).Where(s => !string.IsNullOrEmpty(s)).ToArray(),
                    asked["development"]?.GetValue<bool>() != false));
            }
        }

        /// <summary>Builds the player into <paramref name="output"/> (a macOS app bundle, a Windows .exe, a Linux executable),
        /// for <paramref name="targetName"/> (this machine's where null) on CoreCLR, of <paramref name="scenes"/> (the build's
        /// enabled ones where none), answering where its program is and its backend; refused, with Unity's first error, where
        /// the build fails.</summary>
        private static JsonObject Build(string output, string targetName, bool server, string[] scenes, bool development)
        {
            if (string.IsNullOrEmpty(output))
            {
                throw new PassengerRefused("Passenger named no place for the player");
            }
            BuildTarget target = Application.platform switch
            {
                RuntimePlatform.WindowsEditor => BuildTarget.StandaloneWindows64,
                RuntimePlatform.LinuxEditor => BuildTarget.StandaloneLinux64,
                _ => BuildTarget.StandaloneOSX,
            };
            if (targetName != null && !Enum.TryParse(targetName, out target))
            {
                throw new PassengerRefused($"Unity {Application.unityVersion} knows no build target {targetName}");
            }
            BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(target);
            NamedBuildTarget named = server ? NamedBuildTarget.Server : NamedBuildTarget.FromBuildTargetGroup(group);
            string backend = PlayerSettings.GetScriptingBackend(named).ToString();
            if (targetName != null)
            {
                if (!BuildPipeline.IsBuildTargetSupported(group, target))
                {
                    throw new PassengerRefused($"Unity {Application.unityVersion} has no build support for {target} installed");
                }
                if (PlayerSettings.GetScriptingBackend(named) != ScriptingImplementation.CoreCLR)
                {
                    throw new PassengerRefused($"the project's Player settings build {named.TargetName}'s player with {backend}: set its Scripting Backend to CoreCLR");
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            Dictionary<string, byte[]> solutions = Solutions();
            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = scenes != null && scenes.Length > 0 ? scenes : EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = output,
                target = target,
                targetGroup = group,
                options = development ? BuildOptions.Development | BuildOptions.AllowDebugging : BuildOptions.None,
            };
            if (server)
            {
                options.subtarget = (int)StandaloneBuildSubtarget.Server;
            }
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(options);
            }
            catch (ArgumentException refused)
            {
                throw new PassengerRefused(refused.Message);
            }
            finally
            {
                PutBack(solutions);
            }
            if (report == null)
            {
                throw new PassengerRefused("Unity's build of the player gave no report");
            }
            if (report.summary.result != BuildResult.Succeeded)
            {
                string error = report.steps.SelectMany(s => s.messages).Where(m => m.type is LogType.Error or LogType.Exception)
                    .Select(m => m.content).FirstOrDefault();
                throw new PassengerRefused(error ?? $"Unity's build of the player ended {report.summary.result}");
            }
            return new JsonObject
            {
                ["output"] = output,
                ["program"] = ProgramIn(output),
                ["backend"] = backend,
                ["target"] = target.ToString(),
            };
        }

        /// <summary>The project's solutions as they stand, by path: Unity's MSBuild mode writes the solution again for the player
        /// as it builds one, its editor's assemblies, tests among them, left out of it until Unity writes it again.</summary>
        private static Dictionary<string, byte[]> Solutions()
        {
            string project = Path.GetDirectoryName(Application.dataPath);
            return Directory.GetFiles(project)
                .Where(f => f.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".sln", StringComparison.OrdinalIgnoreCase))
                .ToDictionary(f => f, File.ReadAllBytes);
        }

        /// <summary>Each solution the build wrote otherwise put back as it stood, so a player built for Passenger leaves the
        /// project's solution as it found it.</summary>
        private static void PutBack(Dictionary<string, byte[]> solutions)
        {
            foreach (KeyValuePair<string, byte[]> solution in solutions)
            {
                try
                {
                    if (!File.ReadAllBytes(solution.Key).SequenceEqual(solution.Value))
                    {
                        File.WriteAllBytes(solution.Key, solution.Value);
                    }
                }
                catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
                {
                    Debug.LogWarning($"Passenger could not put back {solution.Key} as it stood before the player's build: {unwritten.Message}");
                }
            }
        }

        /// <summary>The program a player built at <paramref name="output"/> starts: a macOS bundle's own executable, else the output.</summary>
        private static string ProgramIn(string output)
        {
            string programs = Path.Combine(output, "Contents", "MacOS");
            return Directory.Exists(programs) ? Directory.GetFiles(programs).FirstOrDefault() ?? output : output;
        }

        /// <summary>A batch-mode editor's build (<c>-executeMethod Passenger.Unity.PassengerPlayers.BuildFromCommandLine
        /// -passengerPlayer PATH</c>): this machine's player built, a line saying where its program is or why not, and the
        /// editor ended.</summary>
        public static void BuildFromCommandLine() => FromCommandLine(false);

        /// <summary>A batch-mode editor's export (<c>-executeMethod Passenger.Unity.PassengerPlayers.ExportFromCommandLine
        /// -passengerPlayer PATH -passengerTarget TARGET</c>, then <c>-passengerServer</c>, a <c>-passengerScene PATH</c> for
        /// each scene in order and <c>-passengerRelease</c> where asked): the player built, a line saying where its program is
        /// or why not, and the editor ended.</summary>
        public static void ExportFromCommandLine() => FromCommandLine(true);

        private static void FromCommandLine(bool export)
        {
            string[] words = Environment.GetCommandLineArgs();
            try
            {
                List<string> scenes = new List<string>();
                for (int i = 0; i + 1 < words.Length; i++)
                {
                    if (string.Equals(words[i], SceneFlag, StringComparison.OrdinalIgnoreCase))
                    {
                        scenes.Add(words[i + 1]);
                    }
                }
                JsonObject built = export
                    ? Build(Flag(words, OutputFlag), Flag(words, TargetFlag) ?? throw new PassengerRefused("Passenger named no build target"),
                        words.Any(w => string.Equals(w, ServerFlag, StringComparison.OrdinalIgnoreCase)), scenes.ToArray(),
                        !words.Any(w => string.Equals(w, ReleaseFlag, StringComparison.OrdinalIgnoreCase)))
                    : Build(Flag(words, OutputFlag), null, false, null, true);
                Debug.Log($"Passenger's player: {built.ToJsonString()}");
                EditorApplication.Exit(0);
            }
            catch (PassengerRefused refused)
            {
                Debug.LogError($"Passenger's player was not built: {refused.Message}");
                EditorApplication.Exit(1);
            }
        }

        /// <summary>The word after a flag of the command line, or null.</summary>
        private static string Flag(string[] words, string flag)
        {
            int named = Array.FindIndex(words, w => string.Equals(w, flag, StringComparison.OrdinalIgnoreCase));
            return named >= 0 && named + 1 < words.Length ? words[named + 1] : null;
        }
    }
}
