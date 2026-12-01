using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Passenger.Unity
{
    /// <summary>Passenger's programs on this machine and how one is started on a file: the program a running Passenger lists,
    /// and where Passenger's installers put it (Passenger.app in the Applications folders on macOS, Velopack's folder in local
    /// app data on Windows, install.sh's folders on Linux). Passenger's own state is found as Passenger finds it.</summary>
    public static class PassengerPrograms
    {
        private static bool Windows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

        private static bool MacOS => RuntimeInformation.IsOSPlatform(OSPlatform.OSX);

        private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        /// <summary>Passenger's state folder: PASSENGER_SETTINGS, else the person's local application data.</summary>
        public static string StateRoot()
        {
            string named = Environment.GetEnvironmentVariable("PASSENGER_SETTINGS");
            if (!string.IsNullOrEmpty(named))
            {
                return named;
            }
            if (Windows)
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Passenger");
            }
            if (MacOS)
            {
                return Path.Combine(Home, "Library", "Application Support", "Passenger");
            }
            string data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            return Path.Combine(string.IsNullOrEmpty(data) || !Path.IsPathRooted(data) ? Path.Combine(Home, ".local", "share") : data, "Passenger");
        }

        /// <summary>Each Passenger program found, the one a running Passenger lists first.</summary>
        public static IReadOnlyList<string> Found()
        {
            List<string> found = new List<string>();
            if (PassengerLink.Program is string listed)
            {
                found.Add(listed);
            }
            IEnumerable<string> installed = MacOS
                ? new[] { "/Applications/Passenger.app", Path.Combine(Home, "Applications", "Passenger.app") }.Select(ProgramOf)
                : Windows ? new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PassengerIDE", "current", "Passenger.exe") }
                : new[] { Path.Combine(Home, ".local", "opt", "passenger", "Passenger"), "/opt/passenger/Passenger" };
            found.AddRange(installed.Where(File.Exists));
            return found.Distinct(StringComparer.Ordinal).ToList();
        }

        /// <summary>The program a path chosen as the External Script Editor names: an app bundle's own executable, else the path.</summary>
        public static string ProgramOf(string path) =>
            path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".app/", StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(path, "Contents", "MacOS", "Passenger") : path;

        /// <summary>Whether a path is Passenger's program or its app bundle.</summary>
        public static bool IsPassenger(string path) =>
            !string.IsNullOrEmpty(path) && File.Exists(ProgramOf(path))
            && string.Equals(Path.GetFileNameWithoutExtension(ProgramOf(path)), "Passenger", StringComparison.OrdinalIgnoreCase);

        /// <summary>Starts Passenger on the project, a file at a line and column where given, as its command line takes them;
        /// a Passenger running hands it to its window on the project. False where it would not start.</summary>
        public static bool Start(string program, string project, string file, int line, int column)
        {
            ProcessStartInfo start = new ProcessStartInfo(ProgramOf(program)) { UseShellExecute = false, WorkingDirectory = project };
            start.ArgumentList.Add(project);
            if (!string.IsNullOrEmpty(file))
            {
                start.ArgumentList.Add("--file");
                start.ArgumentList.Add(file);
                if (line > 0)
                {
                    start.ArgumentList.Add("--caret");
                    start.ArgumentList.Add($"{line}:{Math.Max(column, 1)}");
                }
            }
            try
            {
                using Process started = Process.Start(start);
                return started is not null;
            }
            catch (Exception refused) when (refused is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
                UnityEngine.Debug.LogWarning($"Passenger did not start from {program}: {refused.Message}");
                return false;
            }
        }

        /// <summary>Whether two spellings name one folder: separators and a last one aside, letter case aside on Windows and macOS.</summary>
        public static bool Same(string one, string other)
        {
            string a = one.Replace('\\', '/').TrimEnd('/');
            string b = other.Replace('\\', '/').TrimEnd('/');
            return string.Equals(a, b, Windows || MacOS ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
    }
}
