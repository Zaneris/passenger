using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.App.Endpoints;

/// <summary>The environments of an .http file: <c>http-client.env.json</c> beside it or in a folder over it up to the
/// open folder, the private files beside it laid over it (<c>http-client.private.env.json</c>, then
/// <c>http-client.env.json.user</c>), each an object of environments (<c>{"dev": {"host": "localhost:5000"}}</c>), and
/// the <c>$shared</c> one that every environment starts from.</summary>
public static partial class HttpVariables
{
    public const string PublicFile = "http-client.env.json";
    private const string PrivateFile = "http-client.private.env.json";
    private const string UserFile = "http-client.env.json.user";
    private const string Shared = "$shared";

    /// <summary>A folder's env files in the order they are laid, each over those before it.</summary>
    private static readonly string[] EnvFiles = [PublicFile, PrivateFile, UserFile];

    /// <summary>Whether a file is an env file, whichever.</summary>
    public static bool IsEnvFile(string path) => EnvFiles.Contains(Path.GetFileName(path), StringComparer.Ordinal);

    /// <summary>Whether a change to this file changes what the Endpoints window shows or sends.</summary>
    public static bool Matters(string path) => HttpFile.Is(path) || IsEnvFile(path);

    /// <summary>The environments named in the folder's env files, in the order first written.</summary>
    public static IReadOnlyList<string> Environments(IEnumerable<string> envFiles)
    {
        List<string> names = [];
        foreach (string file in envFiles)
        {
            foreach (string name in Read(file).Keys)
            {
                if (name != Shared && !names.Contains(name))
                {
                    names.Add(name);
                }
            }
        }
        return names;
    }

    /// <summary>The env files that hold for an .http file: the nearest folder's from it up to the root that has any, in the
    /// person's folders (<see cref="FoldersUp"/>), the public first and the private ones over it.</summary>
    public static IReadOnlyList<string> FilesFor(string httpFile, string? root)
    {
        foreach (string folder in Path.GetDirectoryName(httpFile) is { } start ? FoldersUp.From(start) : [])
        {
            string[] found = [.. EnvFiles.Select(n => FoldersUp.Found(folder, n)).OfType<string>().Where(File.Exists)];
            if (found.Length > 0)
            {
                return found;
            }
            if (root is null || Core.PathNames.Same(Path.TrimEndingDirectorySeparator(folder), Path.TrimEndingDirectorySeparator(root)))
            {
                break;
            }
        }
        return [];
    }

    /// <summary>Every variable a request of this file sees in an environment: <c>$shared</c>'s, then the environment's,
    /// which win over any env file's <c>$shared</c>, the private files' winning over the public's in each, then the file's
    /// own (<c>@name = value</c>), which win.</summary>
    public static Dictionary<string, string> For(HttpFile file, string? environment, string? root)
    {
        Dictionary<string, string> variables = new(StringComparer.Ordinal);
        List<Dictionary<string, Dictionary<string, string>>> envFiles = [.. FilesFor(file.Path, root).Select(Read)];
        foreach (string name in new[] { Shared, environment }.OfType<string>())
        {
            foreach (Dictionary<string, Dictionary<string, string>> environments in envFiles)
            {
                if (environments.TryGetValue(name, out Dictionary<string, string>? values))
                {
                    foreach ((string key, string value) in values)
                    {
                        variables[key] = value;
                    }
                }
            }
        }
        foreach ((string key, string value) in file.Variables)
        {
            variables[key] = value;
        }
        return variables;
    }

    /// <summary>The names of the variables the env files of an .http file set (<see cref="FilesFor"/>), in any environment,
    /// in the order first written; never their values. Reads the disk.</summary>
    public static IReadOnlyList<string> EnvironmentNames(string httpFile, string? root)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        return [.. FilesFor(httpFile, root).Select(Read).SelectMany(environments => environments.Values).SelectMany(values => values.Keys).Where(seen.Add)];
    }

    /// <summary>Why a request's texts can't be filled in now: they need a value that is none of its file's own, and an env file of
    /// it does not read (half written), whose values may be missing or stand over another's. Reads the disk.</summary>
    public static Words? WhyUnread(HttpFile file, string? root, FileRequests requests, IEnumerable<string> texts)
    {
        Filling own = new() { Requests = requests };
        foreach (string text in texts)
        {
            Resolve(text, file.Variables, own);
        }
        if (own.Unresolved.Count == 0)
        {
            return null;
        }
        foreach (string envFile in FilesFor(file.Path, root))
        {
            Read(envFile, out Exception? failed);
            if (failed is not null)
            {
                return EndpointWords.EnvironmentFileUnread(PathNames.Shown(envFile, root), SystemFailures.Of(failed));
            }
        }
        return null;
    }

    private static Dictionary<string, Dictionary<string, string>> Read(string envFile) => Read(envFile, out _);

    private static Dictionary<string, Dictionary<string, string>> Read(string envFile, out Exception? failed)
    {
        failed = null;
        Dictionary<string, Dictionary<string, string>> environments = new(StringComparer.Ordinal);
        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(envFile), LenientJson.Document);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return environments;
            }
            foreach (JsonProperty environment in document.RootElement.EnumerateObject())
            {
                if (environment.Value.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }
                Dictionary<string, string> values = new(StringComparer.Ordinal);
                foreach (JsonProperty variable in environment.Value.EnumerateObject())
                {
                    values[variable.Name] = variable.Value.ValueKind == JsonValueKind.String ? variable.Value.GetString()! : variable.Value.GetRawText();
                }
                environments[environment.Name] = values;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // A file being written, or one half-typed: its environments come back when it reads.
            failed = error;
        }
        return environments;
    }

    /// <summary>The most a request's variables may fill in, in characters, so a file whose variables name each other
    /// over and over (each twice, ten deep) cannot hold the UI thread up as it is sent.</summary>
    public const int MostFilledIn = 1024 * 1024;

    /// <summary>One request's filling in: the names no value was found for, the person's environment variables it read
    /// (those not set among them), what its request variables took or why not, and how much is left to fill in.</summary>
    public sealed class Filling
    {
        public HashSet<string> Unresolved { get; } = new(StringComparer.Ordinal);

        /// <summary>The file's requests, whose last exchanges its request variables read; none by default.</summary>
        public FileRequests Requests { get; init; } = FileRequests.None;

        /// <summary>The request variables whose request has not been sent, as written, each with its request's name, in the
        /// order met.</summary>
        public List<(string Reference, string Request)> Unsent { get; } = [];

        /// <summary>The request variables whose request's last exchange gives them no value, as written, each with why.</summary>
        public List<(string Reference, Words Why)> Unread { get; } = [];

        /// <summary>The values request variables took, in the order taken.</summary>
        public List<RequestValue> Taken { get; } = [];

        /// <summary>The environment variables read, through the file's variables and the env files' values alike.</summary>
        public SortedSet<string> Environment { get; } = new(StringComparer.Ordinal);

        /// <summary>Those of <see cref="Environment"/> that are not set, each filled in empty.</summary>
        public HashSet<string> Unset { get; } = new(StringComparer.Ordinal);

        public int Left { get; set; } = MostFilledIn;

        /// <summary>Whether the variables came to more than <see cref="MostFilledIn"/>, the rest left as written.</summary>
        public bool Overflowed => Left < 0;
    }

    /// <summary>Text with its <c>{{name}}</c> replaced, variables that name others followed, the dynamic ones made anew
    /// each time ($uuid, $timestamp, $isoTimestamp, $randomInt, $processEnv NAME), and request variables taken from their
    /// requests' last exchanges as they came (<see cref="RequestVariables"/>); the names it could not resolve are added to
    /// the filling (<see cref="Filling.Unresolved"/>, a request variable's to its own lists) and left as written.</summary>
    public static string Resolve(string text, IReadOnlyDictionary<string, string> variables, Filling filling, int depth = 0) =>
        Reference().Replace(text, match =>
        {
            if (filling.Overflowed)
            {
                return match.Value;
            }
            string name = match.Groups[1].Value.Trim();
            string? filled = Dynamic(name, filling);
            if (filled is null && depth < 10 && variables.TryGetValue(name, out string? value))
            {
                filled = Resolve(value, variables, filling, depth + 1);
            }
            if (filled is null && RequestVariables.Read(name, filling.Requests.Named) is { } reference)
            {
                filled = RequestVariables.Fill(match.Value, reference, filling);
                if (filled is null)
                {
                    return match.Value;
                }
            }
            if (filled is null)
            {
                filling.Unresolved.Add(name);
                return match.Value;
            }
            // Every reference costs at least one, so a thousand empty ones cost as much as a thousand characters.
            filling.Left -= Math.Max(1, filled.Length);
            return filling.Overflowed ? match.Value : filled;
        });

    private static string? Dynamic(string name, Filling filling)
    {
        if (name.StartsWith("$processEnv ", StringComparison.Ordinal) || name.StartsWith("$env.", StringComparison.Ordinal))
        {
            string variable = (name.StartsWith("$env.", StringComparison.Ordinal) ? name[5..] : name[12..]).Trim();
            filling.Environment.Add(variable);
            if (Environment.GetEnvironmentVariable(variable) is { } set)
            {
                return set;
            }
            filling.Unset.Add(variable);
            return string.Empty;
        }
        return name switch
        {
            "$uuid" or "$guid" or "$random.uuid" => Guid.NewGuid().ToString(),
            "$timestamp" => DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            "$isoTimestamp" => DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            "$randomInt" => Random.Shared.Next(0, 1000).ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    [GeneratedRegex(@"\{\{(.+?)\}\}")]
    private static partial Regex Reference();
}
