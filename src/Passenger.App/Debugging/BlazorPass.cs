using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>Which of a Blazor component's runs a stop is in: as the server draws the page's HTML, where an interactive
/// component runs once before it is live; live on the server, over the page's connection; or in the browser. The server's
/// two are told apart by the renderer the component stopped in was given, read from its fields with nothing run. A
/// stop in code no component's instance is at hand in says nothing.</summary>
public static class BlazorPass
{
    /// <summary>The module of Blazor's components, whose absence says a program has none.</summary>
    private const string Components = "Microsoft.AspNetCore.Components.dll";

    /// <summary>The renderer a component is given, as it keeps it (ComponentBase's own field, a struct's).</summary>
    private const string Renderer = "_renderHandle._renderer";

    /// <summary>The renderer that draws a page's HTML as its request is answered.</summary>
    private const string PageRenderer = "EndpointHtmlRenderer";

    /// <summary>The renderer of a page's connection to the server.</summary>
    private const string LiveRenderer = "RemoteRenderer";

    /// <summary>How many of the person's frames are asked, from the top: a method a component calls has none itself.</summary>
    private const int FramesAsked = 3;

    /// <summary>What the stop of a thread's stack says of its run; null where the program is no Blazor app, or no frame of the
    /// person's asked holds a component.</summary>
    public static async Task<Words?> OfAsync(DebugSession session, IReadOnlyList<DapStackFrame> stack)
    {
        if (session.Engine == DebugEngine.WebAssembly)
        {
            return DebuggingWords.PassInBrowser;
        }
        if (session.Engine != DebugEngine.Managed || !session.Modules.Any(module => module.Name == Components))
        {
            return null;
        }
        foreach (DapStackFrame frame in stack.Where(FrameRow.IsOwn).Take(FramesAsked))
        {
            try
            {
                EvaluateResponse renderer = await session.EvaluateAsync(Renderer, frame.Id, EvaluateContexts.Hover);
                switch (TypeNames.Short(renderer.Type ?? string.Empty))
                {
                    case PageRenderer:
                        return DebuggingWords.PassDrawingPage;
                    case LiveRenderer:
                        return DebuggingWords.PassLiveOnServer;
                }
            }
            catch (DapException)
            {
                // No component's frame: the one that called it may be.
            }
        }
        return null;
    }
}
