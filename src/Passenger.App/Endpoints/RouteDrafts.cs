using Passenger.Core;
using Passenger.Roslyn.Extension;

namespace Passenger.App.Endpoints;

/// <summary>The requests the person changed in a route's window and saved in no file, each as they left it, held in the
/// session's memory alone: the route's window opens on it again.</summary>
public sealed class RouteDrafts
{
    private readonly Dictionary<(string Project, string Route, string? Body), RequestDraft> drafts = [];

    public RequestDraft? Of(WebRoute route)
    {
        UiThread.Check();
        return drafts.GetValueOrDefault(Key(route));
    }

    public void Keep(WebRoute route, RequestDraft draft)
    {
        UiThread.Check();
        drafts[Key(route)] = draft;
    }

    public void LetGo(WebRoute route)
    {
        UiThread.Check();
        drafts.Remove(Key(route));
    }

    /// <summary>By the body's type too: what was typed for another shape would only be refused.</summary>
    private static (string, string, string?) Key(WebRoute route) => (route.Project, RouteRequests.Title(route), route.BodyType);
}

/// <summary>What a request's window opened from a route does beside a saved request's: it sends to the app where it runs,
/// says so where the app is not running, and, while its request is in no file, saves it in one.</summary>
public sealed record RouteWindow(WebRoute Route, RequestDraft Draft, HttpFile File)
{
    /// <summary>Whether its request is written in its file.</summary>
    public bool IsSaved => Draft.Request.Line >= 0;

    /// <summary>Where the route's app answers now; null while the folder runs none.</summary>
    public required Func<Task<string?>> Address { get; init; }

    /// <summary>Writes the request as it stands in its file, and says so; null where the file did not take it.</summary>
    public required Func<RequestDraft, Task<(EndpointRequest Request, HttpFile File)?>> Save { get; init; }

    /// <summary>What a send from the window came to, the request as it went, and what sends it again.</summary>
    public required Action<ResponseView, RequestDraft, string?, Func<Task>> Sent { get; init; }
}
