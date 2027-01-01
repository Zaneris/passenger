using System.Text;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>The .env files an AppHost's publishers write beside their output, which the person fills in: made anew, blank, by each
/// publish, and landed with what was filled in kept (<see cref="DotEnvFiles.Filled"/>). Those the last publish made are kept
/// beside its staging folder, by which a value the person gave is told from one they left. Each method reads and writes
/// the disk, so each runs off the window's thread.</summary>
internal static class PublishedEnv
{
    private static string BeforeOf(string staging) => staging + "-before";

    private static string FilledOf(string staging) => staging + "-filled";

    /// <summary>Empties the folder a publish writes to, the .env files the last one made there kept aside.</summary>
    public static void Clear(string staging)
    {
        // Left where Passenger ended before they landed.
        Forget(staging);
        if (Directory.Exists(staging))
        {
            string before = BeforeOf(staging);
            Delete(before);
            foreach (string file in Directory.EnumerateFiles(staging, ".env*", SearchOption.AllDirectories).Where(DotEnvFiles.Is).ToList())
            {
                string kept = Path.Combine(before, Path.GetRelativePath(staging, file));
                Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
                File.Move(file, kept);
            }
            Delete(staging);
        }
        Directory.CreateDirectory(staging);
    }

    /// <summary>The files to land, each .env over one that is there taken from a copy filled in as that one is, which <see cref="Forget"/> lets go of.</summary>
    public static IReadOnlyList<(string From, string To)> Filled(IReadOnlyList<(string From, string To)> files, string staging)
    {
        List<(string From, string To)> landing = [];
        foreach ((string from, string to) in files)
        {
            if (!DotEnvFiles.Is(to) || !File.Exists(to))
            {
                landing.Add((from, to));
                continue;
            }
            string way = Path.GetRelativePath(staging, from), before = Path.Combine(BeforeOf(staging), way), filled = Path.Combine(FilledOf(staging), way);
            Directory.CreateDirectory(Path.GetDirectoryName(filled)!);
            string now = DotEnvFiles.Filled(File.ReadAllText(to), File.ReadAllText(from), File.Exists(before) ? File.ReadAllText(before) : null);
            AtomicFile.Write(filled, Encoding.UTF8.GetBytes(now));
            landing.Add((filled, to));
        }
        return landing;
    }

    /// <summary>Lets go of the copies filled in, which hold what the person gave, once they have landed.</summary>
    public static void Forget(string staging) => Delete(FilledOf(staging));

    private static void Delete(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
