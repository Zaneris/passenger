using System.Diagnostics;

namespace Passenger.Core;

/// <summary>What every MSBuild Passenger starts is given to build a .NET Framework project, or a database project, of the
/// format from before the SDK as it is, with no Visual Studio: three files of Passenger's own (src/Passenger.NetFramework, carried under netframework/)
/// that MSBuild's props and targets read by properties taken from the environment, so a project's text, a command line and a
/// project of the SDK stay as they are. A file one of them named already is read by Passenger's own in its place
/// (<see cref="Theirs"/>), and one a project or a file above it names for itself wins or is read too.</summary>
public static class NetFrameworkBuilds
{
    /// <summary>Each property MSBuild reads a file by, with Passenger's file and the variable that names it the person's.</summary>
    internal static readonly (string Property, string File, string Theirs)[] Files =
    [
        (MSBuildNames.AfterCommonProps, "Passenger.NetFramework.props", "PASSENGER_AFTER_COMMON_PROPS"),
        (MSBuildNames.BeforeCommonTargets, "Passenger.NetFramework.Before.targets", "PASSENGER_BEFORE_COMMON_TARGETS"),
        (MSBuildNames.AfterCommonTargets, "Passenger.NetFramework.targets", "PASSENGER_AFTER_COMMON_TARGETS"),
    ];

    /// <summary>The variable, "true", by which the builds dotnet watch makes read what Passenger mends for them
    /// (Passenger.Watched.targets), projects of the SDK's too.</summary>
    [IdentifierHome]
    public const string Watched = "PASSENGER_WATCHED";

    /// <summary>The package whose name with a framework's short one after it (net48) is that framework's reference assemblies.</summary>
    public const string ReferencesPackage = "Microsoft.NETFramework.ReferenceAssemblies.";

    /// <summary>The version of it a build is given, as Passenger.NetFramework.targets says (WebFormsFrameworkTests).</summary>
    public const string ReferencesVersion = "1.0.3";

    /// <summary>The frameworks it is there for, oldest first.</summary>
    public static readonly IReadOnlyList<string> Referenced = ["net20", "net35", "net40", "net45", "net451", "net452", "net46", "net461", "net462", "net47", "net471", "net472", "net48", "net481"];

    /// <summary>Where the files lie, beside the app.</summary>
    public static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, MSBuildNames.NetFrameworkFolder);

    /// <summary>What does by .NET Framework's own types what .NET lacks, there on Windows alone.</summary>
    public static string Program { get; } = Path.Combine(Folder, "Passenger.NetFramework.exe");

    /// <summary>A start that runs MSBuild given the files, where this Passenger carries them.</summary>
    public static ProcessStartInfo Give(ProcessStartInfo start) => Give(start, Folder);

    internal static ProcessStartInfo Give(ProcessStartInfo start, string folder)
    {
        foreach ((string property, string file, string theirs) in Files)
        {
            string own = Path.Combine(folder, file);
            if (!File.Exists(own))
            {
                continue;
            }
            // A Passenger started by another's build finds that one's here, which reads what it names in turn.
            if (Theirs(start.Environment, property) is { } named && Path.GetFileName(named) != file)
            {
                start.Environment[theirs] = named;
            }
            else if (Theirs(start.Environment, property) is null)
            {
                start.Environment.Remove(theirs);
            }
            start.Environment[property] = own;
        }
        return start;
    }

    /// <summary>The file a start's environment names by a property, in any letter case, as MSBuild takes a variable for one.</summary>
    private static string? Theirs(IDictionary<string, string?> environment, string property) =>
        environment.FirstOrDefault(v => v.Key.Equals(property, StringComparison.OrdinalIgnoreCase)).Value is { Length: > 0 } named ? named : null;
}
