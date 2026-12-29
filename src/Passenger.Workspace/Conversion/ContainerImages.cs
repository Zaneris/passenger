using System.Globalization;
using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>The images of .NET that a project's Dockerfiles name by their version, which a program moved to a later .NET neither builds nor starts in.</summary>
public static partial class ContainerImages
{
    /// <summary>Each line of a folder's Dockerfiles that names an image of a .NET before one.</summary>
    public static IEnumerable<PlannedNote> Before(int major, string folder, Func<string, string?> read)
    {
        foreach (string file in Directory.EnumerateFiles(folder).Where(each => Path.GetFileName(each).Contains("Dockerfile", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            int line = 0;
            foreach (string written in (read(file) ?? string.Empty).Split('\n'))
            {
                line++;
                if (Image().Match(written) is { Success: true } image && int.Parse(image.Groups["major"].Value, CultureInfo.InvariantCulture) < major)
                {
                    yield return new PlannedNote(file, line, ConversionWords.ImageBefore(image: image.Value, framework: ModernProject.Release(major))) { Named = image.Value };
                }
            }
        }
    }

    [GeneratedRegex(@"mcr\.microsoft\.com/dotnet/[\w./-]+:(?<major>[0-9]{1,3})\.[0-9][\w.-]*", RegexOptions.CultureInvariant)]
    private static partial Regex Image();
}
