using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text;

namespace Passenger.NetFramework;

/// <summary>What only .NET Framework itself does, for a Passenger that runs on .NET. It serves an ASP.NET app
/// (<see cref="WebHost"/>), or writes the .resx files a build names as the .resources .NET Framework reads, by its own types:
/// the pictures, fonts and other objects in them, and the project's libraries', as its designer saved them; or takes its
/// controls' licences (<see cref="Licenses"/>). For what a build asks it is given a file of lines, reference|PATH for a
/// library, resx|SOURCE|OUTPUT for a file, licx|PATH and licenses|PROGRAM|OUTPUT, and says what fails as MSBuild reads an
/// error.</summary>
internal static class Program
{
    private const string Reference = "reference";
    private const string Resx = "resx";
    private const string Licx = "licx";
    private const string Licensed = "licenses";

    private static int Main(string[] arguments)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        if (arguments.Length == 4 && arguments[0] == "serve" && ushort.TryParse(arguments[3], NumberStyles.None, CultureInfo.InvariantCulture, out ushort numbered))
        {
            return WebHost.Serve(arguments[1], arguments[2], numbered);
        }
        if (arguments.Length != 1)
        {
            Console.Error.WriteLine("Passenger.NetFramework LIST: the file of lines a build writes; or serve FOLDER PATH PORT: an ASP.NET app");
            return 2;
        }
        string[][] lines = [.. File.ReadAllLines(arguments[0]).Select(l => l.Split('|'))];
        Libraries libraries = new(lines.Where(l => l.Length == 2 && l[0] == Reference).Select(l => l[1]));
        int failed = 0;
        foreach (string[] line in lines.Where(l => l.Length == 3 && l[0] == Resx))
        {
            failed += Write(line[1], line[2]) ? 0 : 1;
        }
        if (lines.FirstOrDefault(l => l.Length == 3 && l[0] == Licensed) is { } licensed)
        {
            string[] lists = [.. lines.Where(l => l.Length == 2 && l[0] == Licx).Select(l => l[1])];
            failed += OnOneApartment(() => Licenses.Write(lists, licensed[1], licensed[2], libraries)) ? 0 : 1;
        }
        return failed == 0 ? 0 : 1;
    }

    /// <summary>Done on a thread as a window's, which controls ask to be made on.</summary>
    private static bool OnOneApartment(Func<bool> work)
    {
        bool done = false;
        Thread thread = new(() => done = work());
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return done;
    }

    /// <summary>What an error says on one line, the one within where reflection only wrapped it.</summary>
    public static string Reason(Exception error) =>
        (error is TargetInvocationException { InnerException: { } inner } ? inner : error).Message.Replace("\r\n", " ").Replace('\n', ' ');

    private static bool Write(string source, string output)
    {
        string beside = output + ".passenger";
        try
        {
            using (ResXResourceReader reader = new(source) { BasePath = Path.GetDirectoryName(source) })
            using (ResourceWriter writer = new(beside))
            {
                foreach (DictionaryEntry each in reader)
                {
                    writer.AddResource((string)each.Key, each.Value);
                }
            }
            // The compiler of a build beside this one never reads half a file.
            File.Copy(beside, output, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or TypeLoadException or BadImageFormatException
            or InvalidOperationException or System.Xml.XmlException or TargetInvocationException or System.Runtime.Serialization.SerializationException or NotSupportedException)
        {
            Console.WriteLine($"{source}: error PNF0004: {Reason(error.InnerException ?? error)}");
            return false;
        }
        finally
        {
            File.Delete(beside);
        }
    }
}
