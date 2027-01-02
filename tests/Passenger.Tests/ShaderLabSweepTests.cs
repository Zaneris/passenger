using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Every shader the installed Unity 7 editor carries in its packages (URP's, HDRP's, the render pipelines' core,
/// UGUI's) read as ShaderLab with nothing marked, as Unity compiles each: Passenger never marks what Unity takes. The shaders
/// are Unity's, under the Unity Companion License, so they are read where the editor keeps them and never copied here;
/// without a Unity 7 editor the test skips saying so.</summary>
[Collection(Beside.Name)]
public sealed class ShaderLabSweepTests
{
    [Fact]
    public void Every_shader_Unitys_packages_carry_is_read_with_nothing_marked()
    {
        UnityEditor? unity = UnityEditors.Installed().FirstOrDefault(e => e.Version.StartsWith("7000.", StringComparison.Ordinal));
        Assert.SkipWhen(unity is null, $"No Unity 7 editor is installed in {string.Join(" or ", UnityEditors.Folders)}, whose packages' shaders this reads");
        string packages = Path.Combine(UnityEditors.ResourcesOf(unity), "PackageManager", "BuiltInPackages");
        string[] shaders = [.. Directory.EnumerateFiles(packages, "*.shader", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
        Assert.True(shaders.Any(s => s.Contains("com.unity.render-pipelines.universal", StringComparison.Ordinal)), $"{packages} holds no URP shader to read");
        List<string> marked = [];
        foreach (string path in shaders)
        {
            string text = File.ReadAllText(path);
            marked.AddRange(ShaderLabFile.Read(text).Problems.Select(p =>
                $"{PathNames.Relative(path, packages)}:{text[..p.Start].Count(c => c == '\n') + 1}: {text[p.Start..p.End]}: {p.Said.English}"));
        }
        Assert.True(marked.Count == 0, $"{marked.Count} marks in the {shaders.Length} shaders Unity compiles, where Passenger was to mark none:\n{string.Join('\n', marked.Take(40))}");
    }
}
