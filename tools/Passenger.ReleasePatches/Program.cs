using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.ReleasePatches;

/// <summary>Lists a release's files, makes a patch, proves one as an installed Passenger takes it, or checks a folder against a
/// list. A release's folder is its app's bundle, its passenger/ folder, or Velopack's package unpacked. 0 where it is done, 1
/// where a release differs or can have no patch, said on standard error, 2 for a call it doesn't take.</summary>
internal static class Program
{
    private const string Usage = """
        list  SYSTEM VERSION FOLDER LIST                       the files of the release in FOLDER, written to LIST
        make  SYSTEM OLDVERSION OLD LIST NEW PATCH AT_ONCE     what makes the release of LIST in NEW of the one in OLD
        prove SYSTEM OLDVERSION OLD LIST PATCH MADE            the release made at MADE of OLD and PATCH, held to LIST
        check SYSTEM LIST FOLDER                               how FOLDER is other than the release of LIST
        """;

    private static long began;

    private static int Main(string[] args)
    {
        began = Stopwatch.GetTimestamp();
        CancellationToken none = CancellationToken.None;
        try
        {
            switch (args)
            {
                case ["list", string system, string version, string folder, string list]:
                {
                    ReleasedFiles files = ReleasedFiles.Of(folder, version, system);
                    File.WriteAllBytes(list, files.ToJson());
                    // Read back as a Passenger reads it, so no release carries a list every one refuses.
                    ReleasedFiles read = Listed(list, version, system);
                    return Said($"{Plural.Of(read.Files.Count, "file")} of {Sizes.Said(read.Bytes)} listed in {list}");
                }
                case ["make", string system, string from, string older, string list, string newer, string patch, string atOnce]:
                {
                    string work = Directory.CreateTempSubdirectory("passenger-patch-").FullName;
                    try
                    {
                        using FileStream into = File.Create(patch);
                        ReleasePatch.Make(into, Listed(list, null, system), newer, ReleasedFiles.Of(older, from, system), older, work, int.Parse(atOnce, CultureInfo.InvariantCulture), none);
                        return Said($"{patch} is {Sizes.Said(into.Length)}");
                    }
                    finally
                    {
                        Directory.Delete(work, recursive: true);
                    }
                }
                case ["prove", string system, string from, string older, string list, string patch, string made]:
                {
                    ReleasedFiles files = Listed(list, null, system);
                    if (system.StartsWith("win-", StringComparison.Ordinal))
                    {
                        PatchedRelease.AsPackage(patch, files, from, Path.Combine(older, ReleasePatch.WindowsApp), made, none);
                    }
                    else
                    {
                        PatchedRelease.InFolder(patch, files, from, older, made, none);
                    }
                    return Said($"{patch} makes {files.Version} of {from}, file for file");
                }
                case ["check", string system, string list, string folder]:
                {
                    ReleasedFiles files = Listed(list, null, system);
                    return files.Differs(folder, none) is { } other ? Failed($"{folder} is not {files.Version}: {other}") : Said($"{folder} is {files.Version}, file for file");
                }
                default:
                    Console.Error.WriteLine(Usage);
                    return 2;
            }
        }
        catch (ReleaseRefusedException refused)
        {
            return Failed(refused.Message);
        }
    }

    private static int Said(string what)
    {
        Console.WriteLine($"{what}, in {Durations.Said(Stopwatch.GetElapsedTime(began))}");
        return 0;
    }

    private static int Failed(string why)
    {
        Console.Error.WriteLine(why);
        return 1;
    }

    /// <summary>A list of ours, whose version is its own word where none is given.</summary>
    private static ReleasedFiles Listed(string path, string? version, string system)
    {
        byte[] json = File.ReadAllBytes(path);
        using JsonDocument read = JsonDocument.Parse(json);
        return ReleasedFiles.Read(json, version ?? JsonMembers.Text(read.RootElement, "version") ?? string.Empty, system);
    }
}
