using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;

namespace Passenger.App.Templates;

/// <summary>One of a template's constraints as its template.json declares it: its type and its arguments, the JSON text
/// dotnet new reads them from.</summary>
public sealed record TemplateConstraint(string Type, string? Args);

/// <summary>What dotnet new is made of where it reads a template's constraints of the machine: the SDK it runs (as
/// <c>dotnet --version</c> names it), which is its host's version too, and the workloads installed for it (each one's
/// id, those it extends among them), null where they could not be read.</summary>
public sealed record TemplateMachine(string Sdk, IReadOnlySet<string>? Workloads);

/// <summary>The project dotnet new finds for the folder it makes a template in, as it looks for one: the project files
/// (<c>*.*proj</c>) of the nearest folder at or above it holding any, and, where there is one alone, its evaluation as the
/// window holds it (null where it holds none).</summary>
public sealed record FoundProject(IReadOnlyList<string> Files, EvaluatedProject? Evaluated);

/// <summary>A template's constraints, read as dotnet new reads them before it makes one (its template engine's os, host,
/// sdk-version and workload constraints, and the .NET command line's project-capability one, ported): those of the
/// machine as the templates are read (<see cref="OfMachine"/>), project-capability for the folder an item goes in
/// (<see cref="InProject"/>). Every one must allow a template; one of a type dotnet new does not know, or whose arguments
/// do not read, refuses it too. Each refusal says the first constraint that refuses, in Passenger's words.</summary>
public static class TemplateConstraints
{
    public const string Os = "os";
    public const string Host = "host";
    public const string SdkVersion = "sdk-version";
    public const string Workload = "workload";
    public const string ProjectCapability = "project-capability";

    /// <summary>The name dotnet new's host goes by, which a host constraint names it by.</summary>
    private const string DotnetCli = "dotnetcli";

    /// <summary>An os constraint's systems, by the names it takes in any letter case, as Passenger names each.</summary>
    private static readonly Dictionary<string, (OSPlatform Platform, string Named)> Systems = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Windows"] = (OSPlatform.Windows, "Windows"),
        ["Linux"] = (OSPlatform.Linux, "Linux"),
        ["OSX"] = (OSPlatform.OSX, "macOS"),
    };

    /// <summary>The characters a project capability's name holds none of, as dotnet new's capability expressions read one.</summary>
    private static readonly System.Buffers.SearchValues<char> NotInNames = System.Buffers.SearchValues.Create("\"'`:;,+-*/\\!~|&%$@^()={}[]<>? \t\b\n\r");

    /// <summary>A template's constraints as dotnet new's cache of it holds them, each with a type.</summary>
    public static IReadOnlyList<TemplateConstraint> Of(JsonElement template) =>
        [.. JsonMembers.Items(template, "Constraints", anyCase: true)
            .Select(c => (Type: JsonMembers.Scalar(c, "Type", anyCase: true), Args: JsonMembers.Scalar(c, "Args", anyCase: true)))
            .Where(c => c.Type is { Length: > 0 }).Select(c => new TemplateConstraint(c.Type!, c.Args))];

    /// <summary>Why dotnet new refuses a template on this machine (its os, host, sdk-version and workload constraints, or one
    /// of a type it does not know), or null where it makes it here; project-capability is the folder's (<see cref="InProject"/>).
    /// A project template's (<paramref name="project"/>) leaves its systems to <see cref="MadeOnThisSystem"/> and its workloads
    /// to dotnet new, as New Project offers the workloads it lacks itself.</summary>
    public static Words? OfMachine(IReadOnlyList<TemplateConstraint> constraints, TemplateMachine machine, bool project = false)
    {
        foreach (TemplateConstraint constraint in constraints)
        {
            Words? refused = constraint.Type switch
            {
                Os => project ? null : OnSystem(constraint),
                Host => ByHost(constraint, machine.Sdk),
                SdkVersion => WithSdk(constraint, machine.Sdk),
                Workload => project ? null : WithWorkloads(constraint, machine.Workloads),
                ProjectCapability => null,
                _ => Unread(constraint),
            };
            if (refused is not null)
            {
                return refused;
            }
        }
        return null;
    }

    /// <summary>Whether each of a template's os constraints names this system, so New Project lists it, as it lists no project
    /// template made only on another.</summary>
    public static bool MadeOnThisSystem(IReadOnlyList<TemplateConstraint> constraints) =>
        constraints.Where(c => c.Type == Os).All(c => OsAllows(c) == true);

    /// <summary>Why dotnet new refuses a template in a folder for the project it finds there (<see cref="ProjectFor"/>), by its
    /// project-capability constraints, as the .NET command line's ProjectCapabilityConstraint does: no project, several, one
    /// not restored, or one whose capabilities do not fit the expression; null where every one fits, or where the window
    /// holds no evaluation of the one project found, which dotnet new evaluates itself.</summary>
    public static Words? InProject(IReadOnlyList<TemplateConstraint> constraints, FoundProject project)
    {
        foreach (TemplateConstraint constraint in constraints.Where(c => c.Type == ProjectCapability))
        {
            if (Expression(constraint.Args) is not { } expression)
            {
                return Unread(constraint);
            }
            if (project.Files.Count == 0)
            {
                return TemplateWords.MadeInProject;
            }
            if (project.Files.Count > 1)
            {
                return TemplateWords.MadeInOneProject(Words.Verbatim(PathNames.Shown(Path.GetDirectoryName(project.Files[0])!, null)));
            }
            if (project.Evaluated is not { Problem: null } evaluated)
            {
                continue;
            }
            if (!(evaluated.Properties.GetValueOrDefault(CarriedProperties.RestoreSuccess)?.Value.Equals("true", StringComparison.OrdinalIgnoreCase) ?? false))
            {
                return TemplateWords.MadeOnceRestored(Words.Verbatim(Path.GetFileName(project.Files[0])));
            }
            switch (Holds(expression, evaluated.Capabilities))
            {
                case null:
                    return Unread(constraint);
                case false:
                    return TemplateWords.MadeWithCapability(Words.Code(expression));
            }
        }
        return null;
    }

    /// <summary>The project dotnet new finds for a folder: the project files of the nearest folder at or above it holding
    /// any, each the person's (<see cref="FoldersUp"/>), with the evaluation <paramref name="evaluated"/> gives of one alone;
    /// none where none is found or a folder can't be read.</summary>
    public static FoundProject ProjectFor(string folder, Func<string, EvaluatedProject?> evaluated)
    {
        IReadOnlyList<string> files = RemoteVolume.Near(folder, () => FilesFor(folder), []);
        return new FoundProject(files, files.Count == 1 ? evaluated(files[0]) : null);
    }

    private static List<string> FilesFor(string folder)
    {
        try
        {
            foreach (string at in FoldersUp.From(folder))
            {
                List<string> files = [.. Directory.EnumerateFiles(at, "*.*proj").Select(f => FoldersUp.Found(at, Path.GetFileName(f))).OfType<string>()
                    .Select(PathNames.Canonical).Order(PathNames.Comparer)];
                if (files.Count > 0)
                {
                    return files;
                }
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // dotnet new finds no project where its search fails.
        }
        return [];
    }

    /// <summary>Whether a capability expression holds of a project's capabilities, as dotnet new's CapabilityExpressionEvaluator
    /// reads one ("CSharp &amp; (Avalonia | WPF)"): | or, &amp; and + and, ! not, brackets first, a name in any letter case,
    /// an empty expression holding; null where it does not read.</summary>
    public static bool? Holds(string expression, IReadOnlyCollection<string> capabilities)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return true;
        }
        if (Tokens(expression) is not { } tokens)
        {
            return null;
        }
        CapabilityReading reading = new(tokens, new HashSet<string>(capabilities, StringComparer.OrdinalIgnoreCase));
        return reading.Whole();
    }

    /// <summary>The installed workloads of the SDK a folder's dotnet runs, as dotnet new reads them: the installation records
    /// of the SDK's feature band (files where the workloads are installed, the registry for Windows' installers), with each
    /// workload they extend as the installed manifests say; null where none can be read.</summary>
    public static async Task<IReadOnlySet<string>?> WorkloadsAsync(string folder, string sdk)
    {
        if (Band(sdk) is not ({ } band, { } release))
        {
            return null;
        }
        WorkloadFolders folders = await Dotnet.WorkloadsAsync(folder).ConfigureAwait(false);
        return await BackgroundWork.Run(() =>
        {
            try
            {
                HashSet<string> installed = new(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(Path.Combine(folders.Root, "metadata", "workloads", release, "installertype", "msi")))
                {
                    if (!OperatingSystem.IsWindows())
                    {
                        return null;
                    }
                    installed.UnionWith(Registered(band));
                }
                else
                {
                    string records = Path.Combine(folders.Installs, "metadata", "workloads", band, "InstalledWorkloads");
                    installed.UnionWith(Directory.Exists(records) ? Directory.EnumerateFiles(records).Select(f => Path.GetFileName(f)) : []);
                }
                return Extended(installed, folders);
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
            {
                return null;
            }
        }).ConfigureAwait(false);
    }

    private static Words Unread(TemplateConstraint constraint) => TemplateWords.ConstraintUnread(Words.Code(constraint.Type));

    /// <summary>An os constraint: null on one of its systems, else words naming them.</summary>
    private static Words? OnSystem(TemplateConstraint constraint) => OsAllows(constraint) switch
    {
        null => Unread(constraint),
        true => null,
        false => TemplateWords.MadeOnSystems(Plural.Either(Words.Names(Strings(constraint.Args)!.Select(n => Systems[n].Named).Distinct()))),
    };

    /// <summary>Whether an os constraint names this system; null where it does not read (a system it does not know).</summary>
    private static bool? OsAllows(TemplateConstraint constraint) =>
        Strings(constraint.Args) is not { } names || names.Any(n => !Systems.ContainsKey(n)) ? null : names.Any(n => RuntimeInformation.IsOSPlatform(Systems[n].Platform));

    /// <summary>A host constraint: null where it names dotnet new's host with no version, or one its SDK's version fits;
    /// else words naming the hosts it names.</summary>
    private static Words? ByHost(TemplateConstraint constraint, string sdk)
    {
        if (Objects(constraint.Args) is not { } hosts)
        {
            return Unread(constraint);
        }
        List<string> named = [];
        bool allowed = false;
        foreach (JsonElement host in hosts)
        {
            string? version = JsonMembers.Scalar(host, "version", anyCase: true);
            bool? fits = version is { Length: > 0 } ? Fits(version, sdk) : true;
            if (JsonMembers.Scalar(host, "hostname", anyCase: true) is not { Length: > 0 } name || fits is null)
            {
                return Unread(constraint);
            }
            named.Add(name);
            allowed |= name.Equals(DotnetCli, StringComparison.OrdinalIgnoreCase) && fits == true;
        }
        return allowed ? null : TemplateWords.MadeByHosts(Plural.Either(Words.Names(named.Distinct(StringComparer.OrdinalIgnoreCase))));
    }

    /// <summary>An sdk-version constraint: null where one of its versions fits the SDK's, else words naming them.</summary>
    private static Words? WithSdk(TemplateConstraint constraint, string sdk)
    {
        if (Strings(constraint.Args) is not { } versions || versions.Select(v => Fits(v, sdk)).ToList() is var fits && fits.Contains(null))
        {
            return Unread(constraint);
        }
        return fits.Contains(true) ? null : TemplateWords.MadeWithSdks(Plural.Either(Words.Names(versions)), Words.Verbatim(sdk));
    }

    /// <summary>A workload constraint: null where one of its workloads is installed, or the installed ones could not be read
    /// (left to dotnet new), else words naming them.</summary>
    private static Words? WithWorkloads(TemplateConstraint constraint, IReadOnlySet<string>? installed)
    {
        if (Strings(constraint.Args) is not { } ids)
        {
            return Unread(constraint);
        }
        return installed is null || ids.Any(installed.Contains) ? null : TemplateWords.MadeWithWorkloads(Plural.Either([.. ids.Select(id => TemplateWords.Workload(id))]));
    }

    /// <summary>Whether a version fits a version specification as dotnet new's take one: a version alone is that version, a
    /// floating one ("10.0.*") or a range ("[10.0.100, 11.0)") as NuGet reads it; null where it is none of them.</summary>
    private static bool? Fits(string specification, string version) => VersionRange.Parse(specification) switch
    {
        null => null,
        { Bare: true } exact => VersionOrder.Instance.Compare(exact.Min, version) == 0,
        { Floating: true } floating => floating.Takes(version),
        { } range => range.Contains(version),
    };

    /// <summary>A constraint's arguments as a string or a non-empty array of non-empty strings, as dotnet new takes most;
    /// null where they are neither.</summary>
    private static IReadOnlyList<string>? Strings(string? args)
    {
        using JsonDocument? parsed = Parsed(args);
        return parsed?.RootElement switch
        {
            { ValueKind: JsonValueKind.String } one => [one.GetString()!],
            { ValueKind: JsonValueKind.Array } many when many.GetArrayLength() > 0 && many.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String && e.GetString()!.Length > 0) =>
                [.. many.EnumerateArray().Select(e => e.GetString()!)],
            _ => null,
        };
    }

    /// <summary>A constraint's arguments as a non-empty array of objects, as a host constraint takes them; null where they
    /// are none.</summary>
    private static IReadOnlyList<JsonElement>? Objects(string? args)
    {
        using JsonDocument? parsed = Parsed(args);
        return parsed?.RootElement is { ValueKind: JsonValueKind.Array } many && many.GetArrayLength() > 0 && many.EnumerateArray().All(e => e.ValueKind == JsonValueKind.Object)
            ? [.. many.EnumerateArray().Select(e => e.Clone())] : null;
    }

    /// <summary>A project-capability constraint's expression: its arguments, a string not blank; null where they are none.</summary>
    private static string? Expression(string? args)
    {
        using JsonDocument? parsed = Parsed(args);
        return parsed?.RootElement is { ValueKind: JsonValueKind.String } text && text.GetString() is { } expression && !string.IsNullOrWhiteSpace(expression) ? expression : null;
    }

    private static JsonDocument? Parsed(string? args)
    {
        if (string.IsNullOrWhiteSpace(args))
        {
            return null;
        }
        try
        {
            return JsonDocument.Parse(args);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A capability expression's tokens: names, and &amp; (for &amp; or +), |, !, ( and ); null for a character
    /// that is none of them.</summary>
    private static List<string>? Tokens(string expression)
    {
        List<string> tokens = [];
        for (int at = 0; at < expression.Length;)
        {
            char c = expression[at];
            if (char.IsWhiteSpace(c))
            {
                at++;
            }
            else if (!NotInNames.Contains(c))
            {
                int start = at;
                while (at < expression.Length && !NotInNames.Contains(expression[at]))
                {
                    at++;
                }
                tokens.Add(expression[start..at]);
            }
            else if (c is '&' or '+' or '|' or '!' or '(' or ')')
            {
                tokens.Add(c == '+' ? "&" : c.ToString());
                at++;
            }
            else
            {
                return null;
            }
        }
        return tokens;
    }

    /// <summary>A capability expression read in turn: or over and over terms, each read whole however it comes out, as
    /// dotnet new's evaluator reads them; null where it does not read.</summary>
    private sealed class CapabilityReading(List<string> tokens, HashSet<string> present)
    {
        private int at;

        private string? Next => at < tokens.Count ? tokens[at] : null;

        public bool? Whole() => Or() is { } held && Next is null ? held : null;

        private bool? Or()
        {
            bool? held = And();
            while (held is not null && Next == "|")
            {
                at++;
                held = And() is { } right ? held.Value || right : null;
            }
            return held;
        }

        private bool? And()
        {
            bool? held = Term();
            while (held is not null && Next == "&")
            {
                at++;
                held = Term() is { } right ? held.Value && right : null;
            }
            return held;
        }

        private bool? Term()
        {
            bool not = false;
            while (Next == "!")
            {
                at++;
                not = !not;
            }
            if (Next == "(")
            {
                at++;
                bool? inside = Or();
                if (inside is null || Next != ")")
                {
                    return null;
                }
                at++;
                return inside.Value != not;
            }
            if (Next is { } name && !NotInNames.Contains(name[0]))
            {
                at++;
                return present.Contains(name) != not;
            }
            return null;
        }
    }

    /// <summary>An SDK version's feature band as its workloads are recorded under (11.0.100, 11.0.100-rc.3, its pre-release's
    /// first two parts but for a dev, ci or rtm build's), and that band's release alone (11.0.100); null for a version that
    /// names no band.</summary>
    private static (string Band, string Release)? Band(string sdk)
    {
        string[] halves = sdk.Split('+')[0].Split('-', 2);
        string[] parts = halves[0].Split('.');
        if (parts.Length != 3 || !int.TryParse(parts[0], out int major) || !int.TryParse(parts[1], out int minor) || !int.TryParse(parts[2], out int patch))
        {
            return null;
        }
        string release = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{major}.{minor}.{patch / 100 * 100}");
        if (halves.Length < 2 || halves[1].Length == 0 || halves[1].Contains("dev", StringComparison.Ordinal) || halves[1].Contains("ci", StringComparison.Ordinal)
            || halves[1].Contains("rtm", StringComparison.Ordinal))
        {
            return (release, release);
        }
        string[] label = halves[1].Split('.');
        return ($"{release}-{string.Join('.', label.Take(2))}", release);
    }

    /// <summary>The workloads Windows' installers recorded for a feature band, for this process's processor, as the SDK
    /// reads them.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static IEnumerable<string> Registered(string band)
    {
        string processor = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        using RegistryKey? records = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\dotnet\InstalledWorkloads\Standalone\{processor}\{band}");
        return records?.GetSubKeyNames() ?? [];
    }

    /// <summary>The workloads installed with every one they extend, as each installed workload manifest of every band says
    /// (a <c>workloads</c> entry's <c>extends</c>), in turn until none is added.</summary>
    private static HashSet<string> Extended(HashSet<string> installed, WorkloadFolders folders)
    {
        Dictionary<string, List<string>> extends = new(StringComparer.OrdinalIgnoreCase);
        foreach (string manifests in folders.Under(WorkloadFolders.Manifests).Where(Directory.Exists))
        {
            foreach (string manifest in Directory.EnumerateFiles(manifests, "WorkloadManifest.json", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3 }))
            {
                using FileStream stream = File.OpenRead(manifest);
                using JsonDocument read = JsonDocument.Parse(stream, LenientJson.Document);
                foreach (JsonProperty workload in JsonMembers.Properties(read.RootElement, "workloads"))
                {
                    if (!extends.TryGetValue(workload.Name, out List<string>? more))
                    {
                        extends[workload.Name] = more = [];
                    }
                    more.AddRange(JsonMembers.Texts(workload.Value, "extends"));
                }
            }
        }
        Queue<string> next = new(installed);
        while (next.TryDequeue(out string? id))
        {
            foreach (string extended in extends.GetValueOrDefault(id) ?? [])
            {
                if (installed.Add(extended))
                {
                    next.Enqueue(extended);
                }
            }
        }
        return installed;
    }
}
