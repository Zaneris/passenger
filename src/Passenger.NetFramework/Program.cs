using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text;

namespace Passenger.NetFramework;

/// <summary>What only .NET Framework itself does, for a Passenger that runs on .NET. It serves an ASP.NET app
/// (<see cref="WebHost"/>), or writes the .resx files a build names as the .resources .NET Framework reads, by its own types:
/// the pictures, fonts and other objects in them, and the project's libraries', as its designer saved them; or takes its
/// controls' licences (<see cref="Licenses"/>), wraps the COM libraries it refers to (<see cref="ComWrappers"/>) or makes its
/// workflows' classes (<see cref="Workflows"/>), finds what its machine has installed (<see cref="InstalledLibraries"/>),
/// completes and signs what ClickOnce installs (<see cref="ClickOnce"/>), or writes a typed DataSet's code (<see cref="DataSets"/>). For what a build asks it is given a file of lines, each
/// a word for what it asks and what it is asked of, apart by "|", and says what fails as MSBuild reads an error.</summary>
internal static class Program
{
    private const string Reference = "reference";
    private const string Resx = "resx";
    private const string Licx = "licx";
    private const string Licensed = "licenses";
    private const string Com = "com";
    private const string Wrapped = "wrappers";
    private const string Workflow = "workflows";
    private const string Installed = "installed";
    private const string Named = "named";
    private const string Deployed = "clickonce";
    private const string Signed = "signed";

    private static int Main(string[] arguments)
    {
        if (Environment.GetEnvironmentVariable(Workflows.Compiler) is { Length: > 0 } compiler)
        {
            return Workflows.Compile(compiler);
        }
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        if (arguments.Length == 4 && arguments[0] == "serve" && ushort.TryParse(arguments[3], NumberStyles.None, CultureInfo.InvariantCulture, out ushort numbered))
        {
            return WebHost.Serve(arguments[1], arguments[2], numbered);
        }
        if (arguments.Length == 6 && arguments[0] == "dataset")
        {
            return DataSets.Write(arguments[1], arguments[2], english: arguments[3] == "en", arguments[4], arguments[5]);
        }
        if (arguments.Length != 1)
        {
            Console.Error.WriteLine("Passenger.NetFramework LIST: the file of lines a build writes; serve FOLDER PATH PORT: an ASP.NET app; or dataset cs|vb NAMESPACE en|own BUILT WRITTEN: the code of the .xsd on its input");
            // Started bare, as WinGet's validation starts each program an install leaves, five times where one fails.
            return arguments.Length == 0 ? 0 : 2;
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
        // wrappers|FOLDER|PROCESSOR|KEY FILE|PROJECT|LIST, and com|NAME|ID|MAJOR|MINOR|LANGUAGE|FILE|TOOL|EMBEDDED|COPIED for each library.
        if (lines.FirstOrDefault(l => l.Length == 6 && l[0] == Wrapped) is { } wrapped)
        {
            string? keyFile = KeyFile(wrapped[3]);
            StrongNameKeyPair? key = keyFile is null ? null : new StrongNameKeyPair(File.ReadAllBytes(keyFile));
            ComReference[] references = [.. lines.Where(l => l.Length == 10 && l[0] == Com).Select(l => new ComReference(l[1])
            {
                Id = Guid.TryParse(l[2], out Guid id) ? id : Guid.Empty,
                Major = Number(l[3]),
                Minor = Number(l[4]),
                Language = Number(l[5]),
                File = l[6].Length > 0 ? l[6] : null,
                Tool = l[7],
                Embedded = Said(l[8]) == true,
                Copied = Said(l[9]),
            })];
            failed += OnOneApartment(() =>
            {
                // Made for the editor with no key to be had, they are made again by the build that has it.
                new ComWrappers(wrapped[1], wrapped[2], key).Make(references, wrapped[4], wrapped[5], whole: wrapped[3].Length == 0 || key is not null);
                return true;
            }) ? 0 : 1;
        }
        // workflows|PROJECT|FOLDER|LIST|WHOLE|DOTNET|COMPILER, and what the step reads.
        if (lines.FirstOrDefault(l => l.Length == 7 && l[0] == Workflow) is { } asked)
        {
            failed += Workflows.Make(asked[1], asked[2], asked[3], Said(asked[4]) == true, lines, $"{asked[5]}|{asked[6]}") ? 0 : 1;
        }
        // installed|VERSION OF .NET FRAMEWORK|LIST, and named|LIBRARY for each asked for.
        if (lines.FirstOrDefault(l => l.Length == 3 && l[0] == Installed) is { } looked)
        {
            InstalledLibraries.Find(lines.Where(l => l.Length == 2 && l[0] == Named).Select(l => l[1]), new Version(looked[1]), looked[2]);
        }
        // clickonce|DEPLOYMENT MANIFEST|FOLDER|APPLICATION MANIFEST IN IT|VERSION OF .NET FRAMEWORK|PROJECT, and signed|KEY FILE|THUMBPRINT|TIMESTAMP'S ADDRESS.
        if (lines.FirstOrDefault(l => l.Length == 6 && l[0] == Deployed) is { } deployed && lines.FirstOrDefault(l => l.Length == 4 && l[0] == Signed) is { } signed)
        {
            failed += ClickOnce.Complete(deployed[1], deployed[2], deployed[3], deployed[4], deployed[5], new Signer(signed[1], signed[2], signed[3])) ? 0 : 1;
        }
        return failed == 0 ? 0 : 1;
    }

    private static int Number(string written) => int.TryParse(written, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0;

    private static bool? Said(string written) => bool.TryParse(written, out bool said) ? said : null;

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

    /// <summary>The variable naming the keys of certificates' files (.pfx) that Passenger opened for the build, a line each of the file,
    /// '|' and its key's.</summary>
    private const string SigningKeys = "PASSENGER_SIGNING_KEYS";

    /// <summary>The .snk file of a project's key: its own, or the one made of its certificate's file for this build; null for none.</summary>
    private static string? KeyFile(string named)
    {
        if (!named.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase))
        {
            return named.Length > 0 ? named : null;
        }
        string? list = Environment.GetEnvironmentVariable(SigningKeys);
        return !File.Exists(list) ? null
            : File.ReadAllLines(list).Where(l => l.StartsWith(named + "|", StringComparison.OrdinalIgnoreCase)).Select(l => l.Substring(named.Length + 1)).FirstOrDefault();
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
            // Left as it is where it holds the same: the compiler takes one written again as changed, and compiles the project again at every build.
            if (!File.Exists(output) || !File.ReadAllBytes(output).SequenceEqual(File.ReadAllBytes(beside)))
            {
                // The compiler of a build beside this one never reads half a file.
                File.Copy(beside, output, overwrite: true);
            }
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
