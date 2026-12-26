using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>Who is signed in, as an app written for Windows asks it of .NET, off Windows: from the assembly of Passenger's that stands there in the place of .NET's
/// (src/Passenger.Identity), which passenger-forms gives the app and Windows Forms' own code alike.</summary>
[Collection(Beside.Name)]
[AboutMacOS("asks macOS itself who is signed in, which groups they are in and the machine's own id")]
public sealed class FormsIdentityTests
{
    [Fact]
    public async Task An_app_is_told_who_is_signed_in_on_every_system_as_on_Windows()
    {
        string app = Debuggees.Program("IdentityConsoleApp");
        ChildResult ran = await ChildProcesses.RunAsync(OperatingSystem.IsWindows() ? ChildProcesses.DotnetCommand([app]) : ChildProcesses.FormsCommand(app, []), cancel: TestContext.Current.CancellationToken);
        string[] said = [.. ran.Output.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0)];
        string[] expected = [.. OnWindows.Select(line => OperatingSystem.IsWindows() ? line : Elsewhere.FirstOrDefault(each => line.StartsWith(each[..(each.IndexOf(':') + 1)], StringComparison.Ordinal)) ?? line)];
        string[] unlike = [.. expected.Zip(said).Where(pair => pair.First != pair.Second).Select(pair => $"{pair.Second}\nwhere it says\n{pair.First}")];
        Assert.True(ran.ExitCode == 0 && unlike.Length == 0 && said.Length == expected.Length, $"It ended with {ran.ExitCode}, {said.Length} of {expected.Length} lines said, and otherwise:\n{string.Join('\n', unlike)}\n{ran.Error}");
    }

    /// <summary>In a self-contained publish .NET's own assembly lies in the same folder, named by the same file: ours is taken by its file version, and .NET's where ours is made
    /// older than it, which shows that the two do meet here.</summary>
    [Fact]
    public async Task Ours_is_taken_over_NETs_own_in_a_self_contained_app()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has .NET's own alone");
        const string Ours = "winforms/System.Security.Principal.Windows.dll";
        string runtime = Path.TrimEndingDirectorySeparator(RuntimeEnvironment.GetRuntimeDirectory()), version = Path.GetFileName(runtime), folder = PathNames.Canonical(TestFolders.Create("forms-self-contained-"));
        string host = Path.Combine(Debuggees.Root, "artifacts", "bin", "Passenger.FormsHost", Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))), finder = OperatingSystem.IsMacOS() ? "libhostfxr.dylib" : "libhostfxr.so";
        Copied(runtime, folder);
        Copied(host, folder);
        string finders = Path.GetFullPath(Path.Combine(runtime, "..", "..", "..", "host", "fxr"));
        File.Copy(Path.Combine(finders, VersionOrder.Newest(Directory.GetDirectories(finders).Select(Path.GetFileName).OfType<string>())!, finder), Path.Combine(folder, finder));
        JsonNode config = JsonNode.Parse(File.ReadAllText(Path.Combine(host, "passenger-forms.runtimeconfig.json")))!, options = config["runtimeOptions"]!;
        options.AsObject().Remove("framework");
        options["includedFrameworks"] = new JsonArray(new JsonObject { ["name"] = "Microsoft.NETCore.App", ["version"] = version });
        File.WriteAllText(Path.Combine(folder, "passenger-forms.runtimeconfig.json"), config.ToJsonString());
        JsonNode pack = Libraries(Path.Combine(runtime, "Microsoft.NETCore.App.deps.json"), out _)[0].Value!;
        KeyValuePair<string, JsonNode?>[] own = Libraries(Path.Combine(host, "passenger-forms.deps.json"), out JsonNode named);
        JsonObject target = own[0].Value!.Parent!.AsObject();
        target["runtimepack/1.0.0"] = pack.DeepClone();
        named["libraries"]!["runtimepack/1.0.0"] = new JsonObject { ["type"] = "runtimepack", ["serviceable"] = false, ["sha512"] = string.Empty };
        JsonNode ours = own.Select(each => each.Value!["runtime"]?[Ours]).First(each => each is not null)!;
        Assert.Equal(0, await RunAsync());
        ours["fileVersion"] = "1.0.0.0";
        Assert.NotEqual(0, await RunAsync());

        async Task<int> RunAsync()
        {
            File.WriteAllText(Path.Combine(folder, "passenger-forms.deps.json"), named.ToJsonString());
            ProcessStartInfo start = ChildProcesses.Command(Path.Combine(folder, "passenger-forms"), [Debuggees.Program("IdentityConsoleApp")]);
            return (await ChildProcesses.RunAsync(start, cancel: TestContext.Current.CancellationToken)).ExitCode;
        }
    }

    private static void Copied(string from, string to)
    {
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string at = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(at)!);
            File.Copy(file, at, overwrite: true);
        }
    }

    /// <summary>The libraries a .deps.json names with their files.</summary>
    private static KeyValuePair<string, JsonNode?>[] Libraries(string file, out JsonNode named)
    {
        named = JsonNode.Parse(File.ReadAllText(file))!;
        return [.. named["targets"]!.AsObject().Select(each => each.Value!.AsObject()).First(each => each.Count > 0)];
    }

    /// <summary>A new Visual Basic app with the application framework, as the SDK's own template writes it, asks for the Windows account before its first form.</summary>
    [Fact]
    public async Task A_new_Visual_Basic_app_starts_as_the_template_writes_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the account, and would show the app's window");
        string folder = PathNames.Canonical(TestFolders.Create("forms-visual-basic-"));
        await DoneAsync(folder, "new", "winforms", "-lang", "VB", "-o", "App", "--use-app-framework", "true", "--no-restore");
        Assert.Contains("AuthenticationMode.Windows", File.ReadAllText(Path.Combine(folder, "App", "My Project", "Application.Designer.vb")), StringComparison.Ordinal);
        await DoneAsync(folder, "build", Path.Combine(folder, "App"), "-nologo", "-p:EnableWindowsTargeting=true", "-p:UseAppHost=false", "-o", Path.Combine(folder, "built"));
        await using FormsAppRun app = (await FormsAppRun.StartAsync(seen: false, home: null, [], app: Path.Combine(folder, "built", "App.dll")))!;
        Assert.True(await Waiting.UntilAsync(async () => (await app.Hands.WindowsAsync()).Any(window => window.Title == "Form1"), TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "its first form never came");
        await app.Hands.CloseAsync("Form1");
        Assert.Equal(0, await app.EndsAsync());
    }

    private static async Task DoneAsync(string folder, params string[] words)
    {
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(words, folder), limit: TimeSpan.FromMinutes(3).Scaled(), cancel: TestContext.Current.CancellationToken);
        Assert.True(ran.ExitCode == 0, $"dotnet {words[0]} ended with {ran.ExitCode}:\n{ran.Output}{ran.Error}");
    }

    /// <summary>What no system but Windows has: a token, another person to act as, and who owns a file, each refused where it is asked.</summary>
    private static readonly string[] Elsewhere =
    [
        "a token: PlatformNotSupportedException PlatformNotSupportedException ArgumentException PlatformNotSupportedException",
        "a file's owner: PlatformNotSupportedException",
    ];

    /// <summary>What it said on Windows 11 as it was compiled (.NET 11.0, 2026-12-26), by a person of the machine's own who may become its administrator.</summary>
    private static readonly string[] OnWindows =
    [
        "the thread's from the start: True True",
        "its name: True",
        "signed in: True True False False False None",
        "its SID: True True 8 True True",
        "an account by its SID: True",
        "a SID by its account: True",
        "by the person's name alone: True",
        "in another letter case: True",
        "its claims: True True True True True True 0",
        "its groups: True True True False",
        "a copy: True True True",
        "nobody: [] False True []  ",
        "a user: True True True True True",
        "a guest: False False True",
        "an administrator, asked alike: 1",
        "by a SID as a name: True",
        "the principal: True True True True",
        "refused: ArgumentNullException ArgumentNullException ArgumentException False False False",
        "as Windows Forms has it: True",
        "Visual Basic's: True True True",
        "its bytes: 28 00010500000000000515000000DCF4DC3B833D2B46828BA62800020000 True 8 68",
        "written: S-1-5-32-544 S-1-5-32-544 S-1-5-32 S-1-5-32-544 S-1-1-0 S-1-4294967296-1 S-1-4294967296-1",
        "compared: -1 -1 0 True False True True True 1",
        "an account's: True False S-1-5-21-1004336348-1177238915-682003330 True True False",
        "known: True True False",
        "into: True True False False",
        "not SIDs: ArgumentException ArgumentException ArgumentException ArgumentNullException ArgumentOutOfRangeException ArgumentException ArgumentNullException ArgumentOutOfRangeException ArgumentNullException ArgumentException ArgumentException",
        "nobody's: IdentityNotMappedException ArgumentException ArgumentNullException IdentityNotMappedException",
        @"accounts: BUILTIN\Users True True False b True",
        "not accounts: ArgumentException ArgumentNullException ArgumentException ArgumentNullException ArgumentException ArgumentException",
        "several: 3 S-1-1-0,S-1-5-32-544,S-1-1-0 True True 2 S-1-5-32-544 ArgumentNullException False",
        "several, one nobody's: 3 IdentityNotMappedException S-1-5-21-1004336348-1177238915-682003330-512",
        "acting as oneself: True True",
        "none acted as: True True",
        "a token: given given ArgumentException SecurityException",
        "a file's owner: False",
        "let go of: ObjectDisposedException ObjectDisposedException",
    ];
}
