using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>Windows Forms as an app and the designer get it off Windows: Microsoft's own assemblies, and nothing of them otherwise than what src/Passenger.WindowsForms/Turned.txt says, each with why.</summary>
public sealed class FormsAssembliesTests
{
    /// <summary>Passenger's own whole, and not Microsoft's written again, held by FormsIdentityTests.</summary>
    private const string Ours = "System.Security.Principal.Windows.dll";

    [Fact]
    public async Task Nothing_of_microsofts_assemblies_is_otherwise_than_the_list_says()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows runs Microsoft's as they are");
        string written = Path.Combine(Path.GetDirectoryName(FormsAppRun.Built("Passenger.FormsHost"))!, "winforms");
        string packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } named ? named : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        string[] originals = [.. new[] { "microsoft.windowsdesktop.app.runtime.win-arm64", "microsoft.netcore.app.runtime.win-arm64" }
            .Select(package => Path.Combine(packages, package, Environment.Version.ToString(), "runtimes", "win-arm64", "lib", $"net{Environment.Version.ToString(2)}")).Where(Directory.Exists).SelectMany(Directory.GetFiles).Where(file => Path.GetFileName(file) != Ours)];
        HashSet<string> allowed = [.. File.ReadLines(Path.Combine(Debuggees.Root, "src", "Passenger.WindowsForms", "Turned.txt")).Where(line => !line.StartsWith('#')).Select(line => line[..line.LastIndexOf(" | ", StringComparison.Ordinal)])];
        (HashSet<string> met, List<string> others, List<string> unread, int looked) = ([], [], [], 0);
        foreach (string original in originals.Where(file => File.Exists(Path.Combine(written, Path.GetFileName(file)))))
        {
            looked++;
            ChildResult told = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand([FormsAppRun.Built("Passenger.WinFormsPatch"), "changes", original, Path.Combine(written, Path.GetFileName(original))]), cancel: TestContext.Current.CancellationToken);
            if (!told.Succeeded)
            {
                unread.Add($"{original}: {told.Error}");
            }
            foreach (string line in told.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string what = What(line);
                (allowed.Contains(what) ? (ICollection<string>)met : others).Add(what);
            }
        }
        Assert.True(looked > 4, $"Microsoft's assemblies aren't where they are looked for, under {packages}");
        Assert.True(unread.Count == 0, $"what these have otherwise can't be read:\n{string.Join('\n', unread)}\nand of the rest:\n{string.Join('\n', others.Distinct().Order(StringComparer.Ordinal))}");
        Assert.True(others.Count == 0, $"Windows Forms' assemblies are otherwise than Microsoft's in what Turned.txt doesn't say:\n{string.Join('\n', others.Distinct().Order(StringComparer.Ordinal))}");
        Assert.True(met.SetEquals(allowed), $"Turned.txt says of what isn't so: {string.Join(", ", allowed.Except(met))}");
    }

    /// <summary>A change as the list has it: a call by what it was of and what it is of now, whoever makes it; a mark by its kind alone.</summary>
    private static string What(string line)
    {
        string[] parts = line.Split(" | ");
        return parts is ["call", _, { } from, { } to] ? $"call | {from} | {to}" : parts[0].StartsWith("mark", StringComparison.Ordinal) ? $"{parts[0]} | {parts[1][(parts[1].LastIndexOf(' ') + 1)..]}" : line;
    }
}
