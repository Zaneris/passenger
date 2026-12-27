using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text;

namespace Passenger.NetFramework;

/// <summary>What only .NET Framework itself does, for a Passenger that runs on .NET. It serves an ASP.NET app
/// (<see cref="WebHost"/>), or writes the .resx files a build names as the .resources .NET Framework reads, by its own types:
/// the pictures, fonts and other objects in them, and the project's libraries', as its designer saved them. For those it is
/// given a file of lines, reference|PATH for a library and resx|SOURCE|OUTPUT for a file, and says what fails as MSBuild
/// reads an error.</summary>
internal static class Program
{
    private const string Reference = "reference";
    private const string Resx = "resx";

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
        Dictionary<string, string> libraries = new(StringComparer.OrdinalIgnoreCase);
        foreach (string[] line in lines.Where(l => l.Length == 2 && l[0] == Reference))
        {
            libraries[Path.GetFileNameWithoutExtension(line[1])] = line[1];
        }
        // A reference assembly holds no code to run, so what .NET Framework has itself comes from it first.
        AppDomain.CurrentDomain.AssemblyResolve += (_, asked) =>
            libraries.TryGetValue(new AssemblyName(asked.Name).Name, out string? path) ? Assembly.LoadFrom(path) : null;
        int failed = 0;
        foreach (string[] line in lines.Where(l => l.Length == 3 && l[0] == Resx))
        {
            failed += Write(line[1], line[2]) ? 0 : 1;
        }
        return failed == 0 ? 0 : 1;
    }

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
            Console.WriteLine($"{source}: error PNF0004: {(error.InnerException ?? error).Message.Replace("\r\n", " ").Replace('\n', ' ')}");
            return false;
        }
        finally
        {
            File.Delete(beside);
        }
    }
}
