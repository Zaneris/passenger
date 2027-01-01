using Avalonia;
using Passenger.App.Endpoints;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App;

/// <summary>The window's Endpoints: its tool window over the open folder's .http and .rest files, read again as one of
/// them or an environment file changes on disk, the Edit and Send dialog its rows open, and the requests a web
/// project's OpenAPI document makes (<see cref="GenerateFromOpenApiAsync"/>), and an answer's body saved where the person
/// names (<see cref="SaveResponseBodyAsync"/>).</summary>
public partial class MainWindow
{
    private EndpointsView? endpoints;

    /// <summary>The Endpoints tool window, built as it is first shown or asked for.</summary>
    public EndpointsView Endpoints => endpoints ?? (EndpointsView)Dock[ToolWindowIds.Endpoints].Content;

    /// <summary>The Edit and Send dialog open last.</summary>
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
            EndpointsView view = new(new EndpointsParts(work, () => session.EndpointGrants, () => session.SentRequests, () => session.EndpointEnvironment, Say, RowMenuItem) { DocumentOf = RunningDocumentAsync, KnownDocument = address => session.AppDocuments.Of(address) });
            endpoints = view;
            view.GoToRequested += (_, request) => NavigateTo(request.File, new TextPosition(request.Line, 0));
            view.InteractiveRequested += (_, request) => OpenInteractiveTest(request);
            view.ActionRequested += (_, action) => Request(action);
            view.Response.SaveRequested += (_, _) => IdeErrors.Observe(SaveResponseBodyAsync(view.Response));
            view.Links.Follow(() => session, () => null);
            view.LinkClicked += (_, link) => OpenLink(link);
            FollowRoutes(view);
            view.Reload(session.Folder);
            view.ShowRoutes(session.Routes.All);
            return view;
        }, Docking.ToolAnchor.RightTop)
        {
            Purpose = ToolWindowPurposes.Endpoints,
            Serves = ToolWindowServes.WebRequests,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowEndpoints,
            Menus = [new MenuPlace("Tools", 0, 3)],
            Chosen = () => endpoints?.Chosen,
            ExpandAll = () => Endpoints.ExpandAll(),
            CollapseAll = () => Endpoints.CollapseAll(),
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

    /// <summary>Opens a request in the Edit and Send dialog, its variables those of the environment chosen as it sends; what is
    /// changed there is kept in its file as it closes, but a secret written out (<see cref="RequestSecrets"/>), and a
    /// <paramref name="route"/>'s that no file has in the session's memory.</summary>
    public InteractiveTestDialog OpenInteractiveTest(EndpointRequest request, RouteWindow? route = null)
    {
        ProjectSession current = session;
        InteractiveTestDialog dialog = null!;
        dialog = new InteractiveTestDialog(request, Endpoints, route)
        {
            WhyNotKept = change => change.WithoutSecrets(dialog.Request, RequestSecrets.WrittenOut, out _) is { IsEmpty: false } kept ? Rewritten(dialog.Request, kept, out _).WhyNot : null,
        };
        dialog.Response.SaveRequested += (_, _) => IdeErrors.Observe(SaveResponseBodyAsync(dialog.Response));
        InteractiveTest = dialog;
        dialog.Closed += (_, _) =>
        {
            if (dialog.Change is { IsEmpty: false } change)
            {
                IdeErrors.Observe(KeepRequestAsync(dialog.Request, change));
            }
            else if (route is not null && dialog.Unsaved is { } unsaved)
            {
                current.RouteDrafts.Keep(route.Route, unsaved);
            }
        };
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;
    }

    /// <summary>A request's file as it stands, an open one as its editor has it, with a change made to the request, and whether
    /// the request was added after the rest; or why there is none: the file can't be read, or would read back as another
    /// request.</summary>
    private (FileText? Now, string? Text, Words? WhyNot) Rewritten(EndpointRequest request, RequestChange change, out bool added)
    {
        added = false;
        Words title = Words.Code(request.Title);
        Words file = Words.Verbatim(Path.GetFileName(request.File));
        FileText? now;
        try
        {
            now = FileText.Load(request.File);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, null, EndpointWords.RequestFileUnread(title, file, RefusedException.Of(error)));
        }
        if (now is null)
        {
            return (null, null, EndpointWords.RequestFileNoText(title, file));
        }
        string stands = Editors.Find(request.File) is { HoldsText: true, IsModified: true } open ? open.Text.Snapshot.ToString() : now.Text;
        return HttpFileEdit.Changed(stands, request, change, out added) is { } text ? (now, text, null) : (now, null, EndpointWords.RequestUnwritable(title, file));
    }

    /// <summary>A request's changes written in its .http file as one command of Undo, and said, with the secrets left out of
    /// it; nothing written where the file refused them, which is said too.</summary>
    private async Task KeepRequestAsync(EndpointRequest request, RequestChange typed)
    {
        Words title = Words.Code(request.Title);
        Words file = Words.Verbatim(Path.GetFileName(request.File));
        RequestChange change = typed.WithoutSecrets(request, RequestSecrets.WrittenOut, out IReadOnlyList<Words> left);
        if (change.IsEmpty)
        {
            status.Text = EndpointWords.SecretsNotKept(Plural.Listed(left), left.Count, file);
            return;
        }
        bool added = false;
        Words? problem = await ChangeFileAsync(EndpointWords.EditRequestCommand(title), [request.File], () =>
        {
            (FileText? now, string? text, Words? whyNot) = Rewritten(request, change, out added);
            if (now is not null && text is not null)
            {
                FileText.SaveOver(request.File, now, text);
            }
            return whyNot;
        });
        if (problem is not null)
        {
            Refuse(problem);
            return;
        }
        endpoints?.Renamed(request, change);
        endpoints?.Reload(session.Folder);
        Words said = added ? EndpointWords.RequestAdded(title, file) : EndpointWords.RequestKept(title, file);
        status.Text = left.Count == 0 ? said : EndpointWords.KeptButSecrets(said, Plural.Listed(left), left.Count);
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
