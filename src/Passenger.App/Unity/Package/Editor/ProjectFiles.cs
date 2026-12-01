using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.CodeEditor;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;

namespace Passenger.Unity
{
    /// <summary>The project's solution and C# projects, written as the Visual Studio Editor package (com.unity.ide.visualstudio,
    /// MIT) writes them for Visual Studio Code: its SDK-style generator, the one its factory gives, asked through the
    /// generator's interface. Passenger reads those projects; without that package nothing is written, which is said once.</summary>
    [NoAutoStaticsCleanup]
    internal static class ProjectFiles
    {
        private const string Assembly = "Unity.VisualStudio.Editor";
        private const string Namespace = "Microsoft.Unity.VisualStudio.Editor";

        private static object generator;
        private static bool looked;
        private static bool said;

        /// <summary>The package's SDK-style generator, or null where the package is not in the project.</summary>
        private static object Generator()
        {
            if (looked)
            {
                return generator;
            }
            looked = true;
            Assembly package = TypeCache.GetTypesDerivedFrom<IExternalCodeEditor>().Select(t => t.Assembly).FirstOrDefault(a => a.GetName().Name == Assembly);
            Type factory = package?.GetType($"{Namespace}.GeneratorFactory");
            Type style = package?.GetType($"{Namespace}.GeneratorStyle");
            MethodInfo instance = factory?.GetMethod("GetInstance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (instance is not null && style is not null && Enum.IsDefined(style, "SDK"))
            {
                generator = instance.Invoke(null, new[] { Enum.Parse(style, "SDK") });
            }
            if (generator is null && !said)
            {
                said = true;
                Debug.LogWarning("Passenger reads the solution and projects the Visual Studio Editor package (com.unity.ide.visualstudio) writes: "
                    + "add it in the Package Manager for Passenger's code help in this project.");
            }
            return generator;
        }

        private static object Call(string method, params object[] arguments)
        {
            object made = Generator();
            MethodInfo called = made?.GetType().GetInterfaces().Select(i => i.GetMethod(method)).FirstOrDefault(m => m is not null)
                ?? made?.GetType().GetMethod(method, BindingFlags.Public | BindingFlags.Instance);
            return called?.Invoke(made, arguments);
        }

        /// <summary>Writes the solution and every project again.</summary>
        public static void Sync() => Call("Sync");

        /// <summary>Writes again what the files changed reach.</summary>
        public static void SyncIfNeeded(IEnumerable<string> changed, IEnumerable<string> imported) => Call("SyncIfNeeded", changed, imported);

        /// <summary>Writes the solution and projects where none were written yet.</summary>
        public static void SyncIfMissing()
        {
            if (Call("HasSolutionBeenGenerated") is false)
            {
                Sync();
            }
        }

        /// <summary>Whether a file is one the projects take (a script, a shader, an assembly definition), as the generator
        /// says; with no generator, a script.</summary>
        public static bool Takes(string path) => Call("IsSupportedFile", path) is bool takes ? takes : path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
    }
}
