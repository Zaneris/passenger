using System.Globalization;
using System.Text;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Mobile;

/// <summary>What a mobile workload's question depends on: the machine's tools as <see cref="WorkloadAnswers.ToolsAsync"/>
/// reads them, what of the project its answer reads (null for a question of the tools alone, whichever project it is
/// asked of), and whether it is asked anew, past an answer kept, as after an install.</summary>
public sealed record WorkloadAsking(string Tools, string? Project, bool Anew);

/// <summary>MSBuild's answers to the mobile workloads' questions (what a project lacks and its heads need, the Xcode and SDK
/// the Apple workloads build with, the Android SDK's tools), kept for the process by what each depends on
/// (<see cref="WorkloadAsking"/>): a second window or project on the same tools asks MSBuild nothing, a change to the tools
/// or the project asks again. An answer MSBuild failed is shared while it is asked but kept no longer. Unheld: every
/// window's asks share it, and none is what a window's opening waits for.</summary>
public static class WorkloadAnswers
{
    private static readonly SharedWork<string, MSBuildAnswer> Kept =
        new(answer => answer.IsCompletedSuccessfully && answer.Result.Succeeded, StringComparer.Ordinal, unheld: true);

    /// <summary>The variables that point the Android workload at an SDK and a JDK, before the places it looks in itself.</summary>
    private static readonly string[] AndroidVariables = ["ANDROID_HOME", "ANDROID_SDK_ROOT", "JAVA_HOME", "JDK_HOME", "JI_JAVA_HOME"];

    /// <summary>The variables that choose the Xcode the Apple workloads take over the system's choice.</summary>
    private static readonly string[] XcodeVariables = ["MD_APPLE_SDK_ROOT", "DEVELOPER_DIR"];

    /// <summary>The Xcode xcode-select chose, as the link it keeps.</summary>
    private const string XcodeSelected = "/var/db/xcode_select_link";

    /// <summary>The Android workload's settings file, which may name the SDK and JDK.</summary>
    private const string AndroidSettings = "monodroid-config.xml";

    /// <summary>The Xcode the Apple workloads take where none is chosen.</summary>
    private const string UsualXcode = "/Applications/Xcode.app/Contents/Developer";

    /// <summary>The answer to the question, kept where one was asked of the same tools and project, else asked of
    /// <paramref name="project"/> now.</summary>
    public static Task<MSBuildAnswer> AskAsync(WorkloadAsking asking, string project, string? framework, IReadOnlyDictionary<string, string> globals,
        MSBuildQuestion question, CancellationToken cancel)
    {
        string key = string.Join('\n', (string[])[asking.Tools, asking.Project ?? string.Empty, framework ?? string.Empty,
            .. asking.Project is null ? Enumerable.Empty<string>() : globals.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => $"{g.Key}={g.Value}"),
            string.Join(';', question.Targets), .. question.Asking, .. question.Given.OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => $"{g.Key}={g.Value}")]);
        return Kept.Take(key, () => MSBuildQuestions.AskAsync(project, framework, globals, question, CancellationToken.None), asking.Anew).WaitAsync(cancel);
    }

    /// <summary>What of a project its workloads' answers read: its file and the files its evaluation imported, as they stood.</summary>
    public static string ProjectOf(ProjectModel project) => string.Join('\n', [project.Path, .. project.Evaluated?.Inputs.Select(i => i.ToString()) ?? []]);

    /// <summary>The machine's tools a workload's answers depend on, for a project in <paramref name="folder"/>, as one key: the
    /// .NET the folder takes and the SDK it runs there, each workload manifest's version and each workload installed wherever
    /// that .NET keeps them, on a Mac the Xcode the Apple workloads take (MD_APPLE_SDK_ROOT, their settings, DEVELOPER_DIR,
    /// xcode-select's choice) and its version, and the Android SDK and JDK the Android workload is pointed at or finds where
    /// Passenger installs them. Read anew at each ask, off the window's thread: a listing of a few folders.</summary>
    public static async Task<string> ToolsAsync(string folder)
    {
        StringBuilder key = new();
        key.Append(Dotnet.Root(folder)).Append('\n');
        try
        {
            key.Append(await Dotnet.SdkAsync(folder).ConfigureAwait(false)).Append('\n');
        }
        catch (InvalidOperationException)
        {
            // dotnet names no SDK here: MSBuild's answer then says why, whatever else stands.
            key.Append("no SDK\n");
        }
        foreach (string kept in (await Dotnet.WorkloadsAsync(folder).ConfigureAwait(false)).All)
        {
            Listed(key, Path.Combine(kept, WorkloadFolders.Manifests), 3);
            Listed(key, Path.Combine(kept, "metadata", "workloads"), 3);
        }
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
        {
            string? selected = FileLinks.End(XcodeSelected);
            string?[] chosen = [.. XcodeVariables.Select(Environment.GetEnvironmentVariable), selected, UsualXcode];
            key.AppendJoin('\n', chosen).Append('\n');
            Stamped(key, Path.Combine(home, "Library", "Preferences", "Xamarin", "Settings.plist"));
            Stamped(key, Path.Combine(home, "Library", "Preferences", "maui", "Settings.plist"));
            // Each Xcode that may be the one taken, named as an app or as its developer folder, by its version's file.
            foreach (string xcode in chosen.OfType<string>().Where(c => c.Length > 0))
            {
                Stamped(key, Path.Combine(xcode, "Contents", "version.plist"));
                Stamped(key, Path.GetFullPath(Path.Combine(xcode, "..", "version.plist")));
            }
        }
        string localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        key.AppendJoin('\n', AndroidVariables.Select(v => $"{v}={Environment.GetEnvironmentVariable(v)}")).Append('\n');
        string sdk = AndroidFolders.Pointed(Environment.GetEnvironmentVariable, AndroidFolders.Usual(home, localData));
        key.Append(sdk).Append(Directory.Exists(sdk)).Append(Directory.Exists(Path.Combine(sdk, "platform-tools"))).Append('\n');
        Stamped(key, OperatingSystem.IsMacOS() ? Path.Combine(home, "Library", "Preferences", "Xamarin", AndroidSettings) : Path.Combine(home, ".config", "xbuild", AndroidSettings));
        Listed(key, AndroidFolders.Jdks(home, localData), 1);
        return key.ToString();
    }

    /// <summary>Each entry under a folder to a depth, by its path from the folder, a file with its stamp too.</summary>
    private static void Listed(StringBuilder key, string folder, int depth)
    {
        try
        {
            foreach (FileSystemInfo entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = depth > 1, MaxRecursionDepth = depth - 1 })
                .OrderBy(e => e.FullName, StringComparer.Ordinal))
            {
                key.Append(entry.FullName);
                if (entry is FileInfo file)
                {
                    key.Append('|').Append(file.Length.ToString(CultureInfo.InvariantCulture)).Append('|').Append(file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture));
                }
                key.Append('\n');
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // A folder not there, or not to be read: nothing of it stands, which is a key as good as any.
            key.Append(folder).Append(" unread\n");
        }
    }

    /// <summary>A file's stamp, or that it is not there.</summary>
    private static void Stamped(StringBuilder key, string file) => key.Append(file).Append('|').Append(FileStamp.Of(file)?.ToString() ?? "none").Append('\n');
}
