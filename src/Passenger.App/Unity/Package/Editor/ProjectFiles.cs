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
    /// <summary>The project's solution and C# projects: where Unity compiles through MSBuild (UNITY_MSBUILD_ENABLED), Unity's
    /// own, which it writes itself beside each assembly's sources; else as the Visual Studio Editor package
    /// (com.unity.ide.visualstudio, MIT) writes them for Visual Studio Code, its SDK-style generator, the one its factory
    /// gives, asked through the generator's interface. Passenger reads those projects; without that package nothing is
    /// written, which is said once.</summary>
    [NoAutoStaticsCleanup]
    internal static class ProjectFiles
    {
        private const string Assembly = "Unity.VisualStudio.Editor";
        private const string Namespace = "Microsoft.Unity.VisualStudio.Editor";

        private static object generator;
        private static bool looked;
        private static bool said;

        /// <summary>Whether Unity writes the projects itself, as it does where it compiles through MSBuild.</summary>
        public static bool ByUnity
        {
            get
            {
#if UNITY_MSBUILD_ENABLED
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>The package's SDK-style generator, or null where the package is not in the project or Unity writes the
        /// projects itself.</summary>
        private static object Generator()
        {
            if (looked || ByUnity)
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

        /// <summary>Writes the solution and every project again; nothing where Unity writes them.</summary>
        public static void Sync() => Call("Sync");

        /// <summary>Writes again what the files changed reach; nothing where Unity writes them.</summary>
        public static void SyncIfNeeded(IEnumerable<string> changed, IEnumerable<string> imported) => Call("SyncIfNeeded", changed, imported);

        /// <summary>Writes the solution and projects where none were written yet.</summary>
        public static void SyncIfMissing()
        {
            if (Call("HasSolutionBeenGenerated") is false)
            {
                Sync();
            }
        }

        /// <summary>Whether a file is one the projects take (a script, a shader, an assembly definition): as the generator
        /// says, else by the extensions Unity's projects take (its own and those Project Settings adds), else a script.</summary>
        public static bool Takes(string path)
        {
            if (Call("IsSupportedFile", path) is bool takes)
            {
                return takes;
            }
            string extension = System.IO.Path.GetExtension(path).TrimStart('.');
            return extension.Equals("cs", StringComparison.OrdinalIgnoreCase)
                || (ByUnity && (extension.Equals("asmdef", StringComparison.OrdinalIgnoreCase) || extension.Equals("asmref", StringComparison.OrdinalIgnoreCase)
                    || EditorSettings.projectGenerationBuiltinExtensions.Concat(EditorSettings.projectGenerationUserExtensions)
                        .Any(taken => taken.TrimStart('.').Equals(extension, StringComparison.OrdinalIgnoreCase))));
        }
    }
}
