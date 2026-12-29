using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>src/Passenger.Win32/Areas.txt, which says of what .NET has for Windows alone whether an app can use it off Windows, held to an app that tries each of its lines there
/// (tests/FormsApp's Areas), to the functions the layer answers, and to all that .NET marks so.</summary>
[Collection(Beside.Name)]
public sealed partial class FormsAreasTests
{
    private const string Works = "works", No = "no";

    /// <summary>What .NET has in packages of its own, which the app that tries the rest hasn't: whole assemblies that refuse everything off Windows.</summary>
    private static readonly string[] InPackages = ["System.Data.OleDb", "System.Speech"];

    private static readonly Dictionary<string, (string Is, string Words)> Areas = File.ReadLines(Path.Combine(Debuggees.Root, "src", "Passenger.Win32", "Areas.txt")).Where(line => !line.StartsWith('#'))
        .Select(line => line.Split('|', StringSplitOptions.TrimEntries)).ToDictionary(parts => parts[0], parts => (parts[1], parts[2]));

    /// <summary>What a line says fails for want of functions of Windows', by their names after what they are for.</summary>
    private static string[] Lacking(string words) => words.Split(": ") is [_, var names] ? [.. Function().Matches(names).Select(each => each.Value)] : [];

    [Fact]
    public async Task What_the_file_says_works_does_in_an_app_and_what_it_says_doesnt_fails()
    {
        const string Said = "area ";
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has all of it");
        ProcessStartInfo app = FormsAppRun.Command("areas");
        FormsAppRun.AtHome(app, PathNames.Canonical(TestFolders.Create("forms-areas-")));
        ChildResult ended = await ChildProcesses.RunAsync(app, cancel: TestContext.Current.CancellationToken);
        Assert.True(ended.Output.Contains("all tried", StringComparison.Ordinal), $"the app ended with {ended.ExitCode}: {ended.Output}{ended.Error}");
        Dictionary<string, string> came = ended.Output.Split('\n').Where(line => line.StartsWith(Said, StringComparison.Ordinal)).Select(line => line.Trim().Split(' ', 3)).ToDictionary(words => words[1], words => words[2]);
        string[] wrong = [.. Areas.Where(area => !InPackages.Contains(area.Key) && Lacking(area.Value.Words).Length == 0 && came.GetValueOrDefault(area.Key)?.Split(' ')[0] != area.Value.Is).Select(area => $"{area.Key} is said to be \"{area.Value.Is}\", and trying it came to \"{came.GetValueOrDefault(area.Key, "nothing, as nothing tries it")}\"")];
        Assert.True(wrong.Length == 0, $"Areas.txt says otherwise than an app finds:\n{string.Join('\n', wrong)}");
        Assert.Empty(came.Keys.Except(Areas.Keys));
        Assert.All(Areas.Values, area => Assert.True(area.Is is Works or No));
        Assert.All(InPackages, package => Assert.Equal(No, Areas[package].Is));
    }

    /// <summary>A line that gives functions nobody answers as its reason is out of date once one of them is.</summary>
    [Fact]
    public void What_fails_for_want_of_a_function_of_windows_still_lacks_it()
    {
        string[] sources = [.. Directory.EnumerateFiles(Path.Combine(Debuggees.Root, "src", "Passenger.Win32"), "*.cs", SearchOption.AllDirectories).Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText).Where(text => text.Contains("[Answers", StringComparison.Ordinal))];
        Assert.True(sources.Length > 1, "the layer's answers aren't where they were");
        string[] answered = [.. Areas.Values.SelectMany(area => Lacking(area.Words)).Distinct().Where(name => sources.Any(text => text.Contains($" {name}(", StringComparison.Ordinal)))];
        Assert.True(answered.Length == 0, $"Areas.txt says that nobody answers {string.Join(", ", answered)}: try what it was a reason for again");
    }

    /// <summary>What .NET marks as Windows' alone, in the .NET the tests run on and in what an app has beside it here, is under a line, so whoever asks the file has an answer.</summary>
    [Fact]
    public void All_that_dotnet_has_for_windows_alone_is_under_a_line()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "What an app has beside it off Windows is made on the other systems alone");
        string[] forms = [.. Directory.EnumerateFiles(Path.Combine(Path.GetDirectoryName(FormsAppRun.Built("Passenger.FormsHost"))!, "winforms"), "*.dll")];
        List<string> none = [];
        int looked = 0;
        foreach (string file in Directory.EnumerateFiles(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "*.dll").Concat(forms))
        {
            using PEReader read = new(File.OpenRead(file));
            if (!read.HasMetadata)
            {
                continue;
            }
            MetadataReader metadata = read.GetMetadataReader();
            string assembly = metadata.GetString(metadata.GetAssemblyDefinition().Name);
            bool isWhole = IsWindows(metadata, metadata.GetAssemblyDefinition().GetCustomAttributes());
            foreach (string member in isWhole ? [assembly] : Marked(metadata))
            {
                looked++;
                if (!Areas.ContainsKey(assembly) && !IsUnder(member))
                {
                    none.Add($"{member} ({assembly})");
                }
            }
        }
        const int Few = 50;
        Assert.True(looked > Few, $"only {looked} members are marked as Windows' alone, where .NET has hundreds");
        Assert.True(none.Count == 0, $"Areas.txt has no line for:\n{string.Join('\n', none.Distinct().Take(40))}");

        static bool IsUnder(string member)
        {
            string[] parts = member.Split('.');
            return Enumerable.Range(1, parts.Length).Any(count => Areas.ContainsKey(string.Join('.', parts[..count])));
        }
    }

    private static IEnumerable<string> Marked(MetadataReader metadata)
    {
        foreach (TypeDefinitionHandle handle in metadata.TypeDefinitions)
        {
            TypeDefinition type = metadata.GetTypeDefinition(handle);
            if ((type.Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public)
            {
                continue;
            }
            string name = $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}";
            if (IsWindows(metadata, type.GetCustomAttributes()))
            {
                yield return name;
                continue;
            }
            foreach (MethodDefinition method in type.GetMethods().Select(metadata.GetMethodDefinition).Where(each => (each.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public && IsWindows(metadata, each.GetCustomAttributes())))
            {
                yield return $"{name}.{metadata.GetString(method.Name).TrimStart('.')}";
            }
            foreach (PropertyDefinition property in type.GetProperties().Select(metadata.GetPropertyDefinition).Where(each => IsWindows(metadata, each.GetCustomAttributes())))
            {
                yield return $"{name}.{metadata.GetString(property.Name)}";
            }
        }
    }

    /// <summary>Whether all the systems something is marked as supported on are Windows, and there is one.</summary>
    private static bool IsWindows(MetadataReader metadata, CustomAttributeHandleCollection attributes)
    {
        const string Supported = "SupportedOSPlatformAttribute", Windows = "windows";
        const ushort Begins = 1;
        List<string> systems = [];
        foreach (CustomAttribute attribute in attributes.Select(metadata.GetCustomAttribute))
        {
            string? kind = attribute.Constructor.Kind switch
            {
                HandleKind.MemberReference when metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent is { Kind: HandleKind.TypeReference } parent => metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)parent).Name),
                HandleKind.MethodDefinition => metadata.GetString(metadata.GetTypeDefinition(metadata.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType()).Name),
                _ => null,
            };
            BlobReader value = metadata.GetBlobReader(attribute.Value);
            if (kind == Supported && value.ReadUInt16() == Begins && value.ReadSerializedString() is { } system)
            {
                systems.Add(system);
            }
        }
        return systems.Count > 0 && systems.TrueForAll(system => system.StartsWith(Windows, StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"\b[A-Z]\w+", RegexOptions.CultureInvariant)]
    private static partial Regex Function();
}
