using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.Endpoints;

/// <summary>The last answered exchange of each named request of each .http file the session sent, held in its memory
/// alone and gone with it, which later requests' request variables read (<see cref="RequestVariables"/>).</summary>
public sealed class SentRequests
{
    private readonly Dictionary<string, Dictionary<string, SentExchange>> files = new(PathNames.Comparer);

    /// <summary>The characters between the names of a JSONPath or an XPath.</summary>
    private static readonly char[] PathMarks = ['$', '.', '[', ']', '\'', '"', '/', '@', '*', '(', ')', '=', ':', ' '];

    /// <summary>Keeps a named request's exchange as its last, in place of any before; one with no name is kept by none.</summary>
    public void Keep(EndpointRequest request, SentExchange exchange)
    {
        UiThread.Check();
        if (request.Name.Length == 0)
        {
            return;
        }
        if (!files.TryGetValue(request.File, out Dictionary<string, SentExchange>? named))
        {
            files[request.File] = named = new Dictionary<string, SentExchange>(StringComparer.Ordinal);
        }
        named[request.Name] = exchange;
    }

    /// <summary>A file's named requests' last exchanges by name, as they stand now, for work off the window's thread.</summary>
    public IReadOnlyDictionary<string, SentExchange> Of(string file)
    {
        UiThread.Check();
        return files.TryGetValue(file, out Dictionary<string, SentExchange>? named)
            ? new Dictionary<string, SentExchange>(named, StringComparer.Ordinal)
            : FileRequests.None.Sent;
    }

    /// <summary>The values a call took from earlier exchanges that are secrets, as <see cref="ContainerSecrets"/> reads a
    /// name: where the request variable's request, a name in its body's path or its header names one, or the header it
    /// went in does.</summary>
    public static IReadOnlyList<string> Secrets(EndpointCall call) =>
        [.. call.Taken.Where(t => ContainerSecrets.Secret(t.Reference.Request) || (t.Header is { } header && ContainerSecrets.Secret(header))
            || t.Reference.Part.Split(PathMarks, StringSplitOptions.RemoveEmptyEntries).Any(word => ContainerSecrets.Secret(word)))
            .Select(t => t.Value).Distinct(StringComparer.Ordinal)];
}
