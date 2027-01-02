using System.Text.Json;
using Passenger.App.Debugging;
using Passenger.Dap;

namespace Passenger.UnitTests.Debugger;

/// <summary>A page's breakpoints through a debug proxy that does as .NET's does: a new document is given a copy of those it knows, and one
/// being set as the document changes is kept with the old one alone.</summary>
public sealed class PageBreakpointsTests
{
    [Fact]
    public async Task A_breakpoint_asked_for_as_the_page_is_loaded_again_is_in_the_new_document()
    {
        Proxy proxy = new();
        PageBreakpoints page = new(proxy.SendAsync);
        proxy.Came = page.DocumentCame;
        await page.SetAsync(new { lineNumber = 3 });
        proxy.Reload();
        Assert.Equal([3], proxy.Document);

        proxy.ReloadsWithin = 2;
        JsonElement set = await page.SetAsync(new { lineNumber = 7 });
        Assert.Equal([3, 7], proxy.Document);
        Assert.Equal("at 7", set.GetProperty("breakpointId").GetString());

        proxy.ReloadsWithin = 1;
        await page.RemoveAsync("at 3");
        Assert.Equal([7], proxy.Document);
    }

    private sealed class Proxy
    {
        private HashSet<int> known = [];

        public Action Came { get; set; } = () => { };

        /// <summary>How many of the next requests the page is loaded again in the middle of.</summary>
        public int ReloadsWithin { get; set; }

        public IEnumerable<int> Document => known.Order();

        public void Reload()
        {
            known = [.. known];
            Came();
        }

        public Task<JsonElement> SendAsync(string method, object parameters)
        {
            JsonElement asked = JsonSerializer.SerializeToElement(parameters);
            HashSet<int> document = known;
            if (ReloadsWithin > 0)
            {
                ReloadsWithin--;
                Reload();
            }
            if (method == CdpCommands.RemoveBreakpoint)
            {
                document.Remove(int.Parse(asked.GetProperty("breakpointId").GetString()!["at ".Length..], System.Globalization.CultureInfo.InvariantCulture));
                return Task.FromResult(default(JsonElement));
            }
            int line = asked.GetProperty("lineNumber").GetInt32();
            document.Add(line);
            return Task.FromResult(JsonSerializer.SerializeToElement(new { breakpointId = $"at {line}" }));
        }
    }
}
