using System.Text.Json;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>A page's breakpoints, set and taken away by <paramref name="send"/> through .NET's debug proxy. Where the page is loaded again
/// while one is asked for, the proxy copies those it knows to the new document and then keeps the one asked for with the old (its
/// setBreakpointByUrl registers it last), so it is asked for again.</summary>
public sealed class PageBreakpoints(Func<string, object, Task<JsonElement>> send)
{
    private int documents;

    /// <summary>The page's own document came, for the first time or again. Any thread.</summary>
    public void DocumentCame() => Interlocked.Increment(ref documents);

    /// <summary>Sets a breakpoint at a place, and answers as the page does, for the document there by then.</summary>
    public async Task<JsonElement> SetAsync(object place)
    {
        while (true)
        {
            int document = Volatile.Read(ref documents);
            JsonElement set = await send(CdpCommands.SetBreakpointByUrl, place);
            if (document == Volatile.Read(ref documents) || JsonMembers.Text(set, "breakpointId") is not { } id)
            {
                return set;
            }
            await send(CdpCommands.RemoveBreakpoint, new { breakpointId = id });
        }
    }

    /// <summary>Takes a breakpoint away, from the document there by then too.</summary>
    public async Task RemoveAsync(string id)
    {
        int document;
        do
        {
            document = Volatile.Read(ref documents);
            await send(CdpCommands.RemoveBreakpoint, new { breakpointId = id });
        }
        while (document != Volatile.Read(ref documents));
    }
}
