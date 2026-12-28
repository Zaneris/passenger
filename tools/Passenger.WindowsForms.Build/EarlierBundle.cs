using System.Security.Cryptography;

namespace Passenger.WindowsForms.Build;

/// <summary>The app of an earlier publish for a Mac, in the way of a new one: what the publish put in it goes, and what the app wrote or changed there as it was tried, a database or its
/// settings, is set aside. Which is which is told by a list each publish leaves in the app, of its files with the sum of each.</summary>
internal static class EarlierBundle
{
    /// <summary>Where in a bundle the app's own files are, and the list among ours there.</summary>
    private const string Own = "Contents/Resources/app/", List = Own + "Passenger.WindowsForms/published.txt";

    /// <summary>What sealing writes after the list.</summary>
    private static readonly string[] Sealed = ["Contents/MacOS/", "Contents/_CodeSignature/"];

    /// <summary>Writes the list of a bundle just published.</summary>
    public static void Write(string bundle) => File.WriteAllLines(Path.Combine(bundle, List), Under(new DirectoryInfo(bundle), string.Empty).Where(each => each.Name != List).Select(each => $"{Sum(each.File)} {each.Name}").Order(StringComparer.Ordinal));

    /// <summary>Takes an earlier bundle away; the files set aside, by their names in the app, and the folder they are in, which is made for them beside the bundle. A bundle with no list,
    /// or a link to one, is no publish's here, and is set aside whole.</summary>
    public static (IReadOnlyList<string> Files, string Folder) Clear(string bundle, DateTime now)
    {
        string aside = Free(Path.Combine(Path.GetDirectoryName(bundle)!, Path.GetFileNameWithoutExtension(bundle) + " set aside", now.ToString("yyyy-MM-dd HH.mm.ss", System.Globalization.CultureInfo.InvariantCulture)));
        string list = Path.Combine(bundle, List);
        if (!File.Exists(list) || new DirectoryInfo(bundle).LinkTarget is not null)
        {
            Directory.CreateDirectory(aside);
            Directory.Move(bundle, Path.Combine(aside, Path.GetFileName(bundle)));
            return ([Path.GetFileName(bundle)], aside);
        }
        HashSet<string> published = [.. File.ReadAllLines(list)];
        List<string> kept = [];
        foreach ((string name, FileInfo file) in Under(new DirectoryInfo(bundle), string.Empty).ToArray())
        {
            if (name == List || file.Name == ".DS_Store" || Sealed.Any(each => name.StartsWith(each, StringComparison.Ordinal)) || (file.LinkTarget is null && published.Contains($"{Sum(file)} {name}")))
            {
                continue;
            }
            string own = name.StartsWith(Own, StringComparison.Ordinal) ? name[Own.Length..] : name, into = Path.Combine(aside, own);
            Directory.CreateDirectory(Path.GetDirectoryName(into)!);
            File.Move(file.FullName, into);
            kept.Add(own);
        }
        Directory.Delete(bundle, recursive: true);
        return (kept, aside);
    }

    private static string Free(string folder)
    {
        string free = folder;
        for (int i = 2; Directory.Exists(free); i++)
        {
            free = $"{folder} {i}";
        }
        return free;
    }

    /// <summary>The files below a folder by their names from it, a link one of them and never followed.</summary>
    private static IEnumerable<(string Name, FileInfo File)> Under(DirectoryInfo folder, string at)
    {
        foreach (FileSystemInfo each in folder.EnumerateFileSystemInfos())
        {
            if (each is DirectoryInfo { LinkTarget: null } inner)
            {
                foreach ((string, FileInfo) found in Under(inner, $"{at}{inner.Name}/"))
                {
                    yield return found;
                }
            }
            else
            {
                yield return (at + each.Name, new FileInfo(each.FullName));
            }
        }
    }

    private static string Sum(FileInfo file)
    {
        using FileStream read = file.OpenRead();
        return Convert.ToHexString(SHA256.HashData(read));
    }
}
