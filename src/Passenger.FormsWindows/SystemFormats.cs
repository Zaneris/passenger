using Avalonia.Input;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>What this system calls the clipboard's formats besides text, pictures and files: rich text and HTML by the names every program here knows, and an app's own
/// by a name only Windows Forms apps shown by Passenger give and look for, its Windows name in it, so that one running app has what another put there.</summary>
internal static class SystemFormats
{
    /// <summary>What an app's own format's name begins with here.</summary>
    private const string Own = "windows-forms.";

    /// <summary>The names of rich text and HTML here, the first the one most programs look for; each is given, and the first one there is read.</summary>
    private static readonly (string Name, DataFormat<byte[]>[] Here)[] Known = OperatingSystem.IsMacOS()
        ? [(ClippedFormat.Rich, Named("public.rtf")), (ClippedFormat.Html, Named("public.html"))]
        : [(ClippedFormat.Rich, Named("text/rtf", "application/rtf", "text/richtext")), (ClippedFormat.Html, Named("text/html"))];

    private static DataFormat<byte[]>[] Named(params string[] names) => [.. names.Select(DataFormat.CreateBytesPlatformFormat)];

    /// <summary>Gives another program each format as this system has it.</summary>
    public static void Give(DataTransferItem into, IEnumerable<ClippedFormat> formats)
    {
        foreach ((DataFormat<byte[]> here, byte[] bytes) in Of(formats))
        {
            into.Set(here, bytes);
        }
    }

    /// <summary>Each format as this system has it, one that has several names here by each.</summary>
    private static IEnumerable<(DataFormat<byte[]> Here, byte[] Bytes)> Of(IEnumerable<ClippedFormat> formats)
    {
        foreach (ClippedFormat each in formats)
        {
            if (Known.FirstOrDefault(known => known.Name == each.Name).Here is { } here)
            {
                byte[] bytes = each.Outwards();
                foreach (DataFormat<byte[]> format in here)
                {
                    yield return (format, bytes);
                }
                continue;
            }
            yield return (DataFormat.CreateBytesApplicationFormat(Own + ClippedFormat.Plain(each.Name)), each.Bytes);
        }
    }

    /// <summary>The same by the names an X server's programs ask for, an app's own by the one Avalonia looks for in the app it is dropped into.</summary>
    public static IEnumerable<(string Name, byte[] Bytes)> OnX(IEnumerable<ClippedFormat> formats)
    {
        const string OfApps = "application/avn-fmt.";
        return Of(formats).Select(each => (each.Here.ToSystemName(OfApps), each.Bytes));
    }

    /// <summary>Which of the formats that are there a program is given, by their Windows names, and what they are asked for by here.</summary>
    public static IEnumerable<(string Name, DataFormat<byte[]> Here, bool IsKnown)> Among(IReadOnlyList<DataFormat> there)
    {
        foreach ((string name, DataFormat<byte[]>[] here) in Known)
        {
            if (here.FirstOrDefault(each => there.Any(other => other.Identifier == each.Identifier)) is { } found)
            {
                yield return (name, found, true);
            }
        }
        foreach (DataFormat each in there.Where(each => each.Kind == DataFormatKind.Application && each.Identifier.StartsWith(Own, StringComparison.Ordinal)))
        {
            if (ClippedFormat.Named(each.Identifier[Own.Length..]) is { } name)
            {
                yield return (name, DataFormat.CreateBytesApplicationFormat(each.Identifier), false);
            }
        }
    }

    /// <summary>What was read of one, as a program has it from Windows; null for nothing.</summary>
    public static ClippedFormat? Read(string name, bool isKnown, byte[]? bytes) => bytes is not { Length: > 0 } ? null : isKnown ? ClippedFormat.Inwards(name, bytes) : new ClippedFormat(name, bytes);
}
