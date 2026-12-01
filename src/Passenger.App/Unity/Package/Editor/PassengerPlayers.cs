using System;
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
    /// <summary>The project's player for this machine, built for Passenger to run and debug: a development build with script
    /// debugging of the scenes the build lists (the open scene where it lists none), where Passenger asks, by the editor
    /// linked to it (buildPlayer) or by an editor Passenger starts in batch mode on the project (<see cref="BuildFromCommandLine"/>).
    /// What it answers names the player's program and the scripting backend it runs on.</summary>
    public static partial class PassengerPlayers
    {
        /// <summary>The flag naming where a batch-mode build puts the player.</summary>
        private const string OutputFlag = "-passengerPlayer";

        [OnCodeInitializing]
        private static void Register()
        {
            if (PassengerLink.MainEditor)
            {
                PassengerLink.Handle("buildPlayer", asked => Build(asked["output"]?.GetValue<string>()));
            }
        }

        /// <summary>Builds the player into <paramref name="output"/> (a macOS app bundle, a Windows .exe, a Linux executable),
        /// answering where its program is and its backend; refused, with Unity's first error, where the build fails.</summary>
        private static JsonObject Build(string output)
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
            string backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone).ToString();
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                    locationPathName = output,
                    target = target,
                    options = BuildOptions.Development | BuildOptions.AllowDebugging,
                });
            }
            catch (ArgumentException refused)
            {
                throw new PassengerRefused(refused.Message);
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
            };
        }

        /// <summary>The program a player built at <paramref name="output"/> starts: a macOS bundle's own executable, else the output.</summary>
        private static string ProgramIn(string output)
        {
            string programs = Path.Combine(output, "Contents", "MacOS");
            return Directory.Exists(programs) ? Directory.GetFiles(programs).FirstOrDefault() ?? output : output;
        }

        /// <summary>A batch-mode editor's build (<c>-executeMethod Passenger.Unity.PassengerPlayers.BuildFromCommandLine
        /// -passengerPlayer PATH</c>): the player built, a line saying where its program is or why not, and the editor ended.</summary>
        public static void BuildFromCommandLine()
        {
            string[] words = Environment.GetCommandLineArgs();
            int named = Array.FindIndex(words, w => string.Equals(w, OutputFlag, StringComparison.OrdinalIgnoreCase));
            try
            {
                JsonObject built = Build(named >= 0 && named + 1 < words.Length ? words[named + 1] : null);
                Debug.Log($"Passenger's player: {built.ToJsonString()}");
                EditorApplication.Exit(0);
            }
            catch (PassengerRefused refused)
            {
                Debug.LogError($"Passenger's player was not built: {refused.Message}");
                EditorApplication.Exit(1);
            }
        }
    }
}
