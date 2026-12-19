using Avalonia;
using Passenger.App.Endpoints;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>The window's Endpoints: its tool window over the open folder's .http and .rest files, read again as one of
/// them or an environment file changes on disk, the Interactive Test dialog its rows open, and the requests a web
/// project's OpenAPI document makes (<see cref="GenerateFromOpenApiAsync"/>), and an answer's body saved where the person
/// names (<see cref="SaveResponseBodyAsync"/>).</summary>
public partial class MainWindow
{
    private EndpointsView? endpoints;

    /// <summary>The Endpoints tool window, built as it is first shown or asked for.</summary>
    public EndpointsView Endpoints => endpoints ?? (EndpointsView)Dock[ToolWindowIds.Endpoints].Content;

    /// <summary>The Interactive Test dialog open last.</summary>
    public InteractiveTestDialog? InteractiveTest { get; private set; }

    /// <summary>Asks the person where to save an answer's body, in the system's own panel over the window or dialog
    /// showing it, its name offered; null where they chose nowhere.</summary>
    public Func<EndpointResponse, Visual, Task<string?>> PickResponseBodySave
    {
        get => pickResponseBodySave ?? PickResponseBodySaveAsync;
        set => pickResponseBodySave = value;
    }

    private Func<EndpointResponse, Visual, Task<string?>>? pickResponseBodySave;

    private void AddEndpoints()
    {
        // Built as it is first shown or asked for (a route's request sent), over the session's files and routes then.
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Endpoints, ToolWindowTitles.Endpoints, IconKeys.Endpoints, () =>
        {
            EndpointsView view = new(new EndpointsParts(work, () => session.EndpointGrants, () => session.SentRequests, Say, RowMenuItem) { DocumentOf = RunningDocumentAsync, KnownDocument = address => session.AppDocuments.Of(address) });
            endpoints = view;
            view.GoToRequested += (_, request) => NavigateTo(request.File, new TextPosition(request.Line, 0));
            view.InteractiveRequested += (_, request) => OpenInteractiveTest(request);
            view.ActionRequested += (_, action) => Request(action);
            view.Response.SaveRequested += (_, _) => IdeErrors.Observe(SaveResponseBodyAsync(view.Response));
            FollowRoutes(view);
            view.Reload(session.Folder);
            view.ShowRoutes(session.Routes.All);
            return view;
        }, Docking.ToolAnchor.RightTop)
        {
            Serves = ToolWindowServes.WebRequests,
            Action = AppActions.ShowEndpoints,
            Menus = [new MenuPlace("Tools", 0, 3)],
            Chosen = () => endpoints?.Chosen,
        });
        actions!.Add(new IdeAction(AppActions.EndpointsRefresh, ActionTitles.EndpointsRefresh, ActionGroups.Endpoints, _ => Endpoints.Reload(session.Folder))
        {
            WhyNot = c => NeedsFolder(c) ?? Unserved(ToolWindowIds.Endpoints),
            Words = ["Read the .http files again"],
        });
        // A row's Test, Enter and menu, an agent and Find Action test the row chosen; an .http file's icon, its line's request.
        actions.Add(new IdeAction(AppActions.TestEndpoint, ActionTitles.TestEndpoint, ActionGroups.Endpoints, context =>
        {
            if (context.Request is { } sending)
            {
                ShowToolWindow(ToolWindowIds.Endpoints);
                IdeErrors.Observe(Endpoints.TestAsync(sending.Request, null, sending.File));
                return;
            }
            IdeErrors.Observe(Endpoints.TestAsync(Endpoints.Chosen!));
        })
        {
            WhyNot = c => c.Request is null && endpoints?.Chosen is null ? WindowWords.NoRequestChosen : null,
            TitleIn = c => c.Request is { Request: var request }
                ? request.Name.Length > 0 ? ActionTitles.TestEndpointNamed(request.Name) : ActionTitles.TestEndpointTo(request.Method, request.Url)
                : ActionTitles.TestEndpoint,
            Words = ["HTTP Client", "Send Request"],
        });
        actions.Add(new IdeAction(AppActions.GenerateOpenApiRequests, ActionTitles.GenerateOpenApiRequests, ActionGroups.Endpoints, _ => IdeErrors.Observe(GenerateFromOpenApiAsync(OpenApiProject()!)))
        {
            WhyNot = _ => OpenApiProject() is null ? WindowWords.NoWebProjectChosen : null,
            Works = AppActions.GenerateOpenApiRequests,
            Words = ["OpenAPI", "Swagger", "HTTP Client"],
        });
        actions.Add(new IdeAction(AppActions.NameOpenApiDocument, ActionTitles.NameOpenApiDocument, ActionGroups.Endpoints, _ => IdeErrors.Observe(NameOpenApiDocumentAsync(OpenApiProject()!)))
        {
            WhyNot = _ => OpenApiProject() is null ? WindowWords.NoWebProjectChosen : null,
            Words = ["OpenAPI", "Swagger", "schema"],
        });
    }

    /// <summary>A session's requests in the Endpoints window, while it is the window's; the last one's test stopped.</summary>
    private void BindEndpoints(ProjectSession next)
    {
        endpoints?.Stop();
        endpoints?.Reload(next.Folder);
        ForgetRoutes(next);
        BindRequests(next);
    }

    private void EndpointFilesChanged(FolderChanges changes)
    {
        if (changes.Paths.Any(HttpVariables.Matters))
        {
            endpoints?.Reload(session.Folder);
        }
        RouteFilesChanged(changes);
        StepFilesChanged(changes);
    }

    /// <summary>Opens a request in the Interactive Test dialog, its variables those of the environment chosen as it sends.</summary>
    public InteractiveTestDialog OpenInteractiveTest(EndpointRequest request)
    {
        InteractiveTestDialog dialog = new(request, endpoints!);
        dialog.Response.SaveRequested += (_, _) => IdeErrors.Observe(SaveResponseBodyAsync(dialog.Response));
        InteractiveTest = dialog;
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;
    }

    /// <summary>Save Body: the answer's body written whole where the person names, its bytes as they came, as one step of
    /// Undo where that is the folder's, saying where it went or why not.</summary>
    private async Task SaveResponseBodyAsync(ResponseView shown)
    {
        if (shown.WhyNotSaved is not null || shown.Response is not { } response || await PickResponseBodySave(response, shown) is not { } path)
        {
            return;
        }
        byte[] bytes = response.Bytes;
        Words? refused;
        try
        {
            refused = await ExportAsync(EndpointWords.SaveBody.TrimmedEnd('…'), path, null, stream => stream.WriteAsync(bytes).AsTask());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            refused = RefusedException.Of(error);
        }
        Say(refused is null ? EndpointWords.BodySaved(PathNames.Shown(path, Folder)) : EndpointWords.BodyNotSaved(refused));
    }

    private Task<string?> PickResponseBodySaveAsync(EndpointResponse response, Visual over)
    {
        string name = response.FileName;
        string extension = Path.GetExtension(name);
        return Pickers.SaveAsync(over, EndpointWords.SaveBody.TrimmedEnd('…'), name, extension.TrimStart('.'),
            Pickers.Type(EndpointWords.BodyFileType(extension), ["*" + extension]), Folder);
    }
}
