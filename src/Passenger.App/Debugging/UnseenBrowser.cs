using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>A Chromium browser of this machine that nobody sees, whatever the IDE shows, to draw a page of the folder's: on a
/// new profile of its own, never the person's, which goes with it; every request of its page asked of whoever started
/// it.</summary>
internal sealed class UnseenBrowser : IAsyncDisposable
{
    private readonly Process browser;
    private readonly string profile;
    private int ended;

    private UnseenBrowser(Process browser, string profile, string frame, CdpConnection page)
    {
        Frame = frame;
        this.browser = browser;
        this.profile = profile;
        Page = page;
    }

    /// <summary>Its page's own frame, not one the page holds.</summary>
    public string Frame { get; }

    /// <summary>The conversation with its one page.</summary>
    public CdpConnection Page { get; }

    /// <param name="heard">Takes what the page says, in order, on the conversation's own thread.</param>
    public static async Task<UnseenBrowser> StartAsync(ChromiumFound found, Func<CdpConnection, string, JsonElement, Task> heard, CancellationToken cancel)
    {
        string profile = UserTemporary.OfThisProcess(UserTemporary.Own(UserTemporary.Of(StateStore.DefaultRoot, UserTemporary.PageBrowsers)), $"-{Guid.NewGuid():N}"[..9]);
        (Process Browser, int Port)? started = null;
        try
        {
            started = await BrowserRun.StartBrowserAsync(found, profile, unseen: true, () => { }, cancel) ?? throw new RefusedException(DebuggingWords.BrowserEndedUndebuggable(found.Name));
            (Process browser, int port) = started.Value;
            string target = await BrowserRun.PageTargetAsync(port, cancel);
            CdpConnection page = await CdpConnection.ConnectAsync(new Uri(string.Create(CultureInfo.InvariantCulture, $"ws://127.0.0.1:{port}/devtools/page/{target}")),
                line => IdeLog.Write(IdeLog.Debugger, $"[page] {line}"), cancel);
            page.Events = (method, said) => heard(page, method, said);
            await page.SendAsync(CdpCommands.PageEnable, null, cancel);
            await page.SendAsync(CdpCommands.RuntimeEnable, null, cancel);
            await page.SendAsync(CdpCommands.FetchEnable, new { patterns = new[] { new { urlPattern = "*" } } }, cancel);
            return new UnseenBrowser(browser, profile, target, page);
        }
        catch
        {
            if (started is { } failed)
            {
                ChildProcesses.Kill(failed.Browser);
            }
            BrowserRun.Delete(profile);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref ended, 1) != 0)
        {
            return;
        }
        try
        {
            await Page.DisposeAsync();
        }
        finally
        {
            ChildProcesses.Kill(browser);
        }
        // The browser lets go of its profile as it ends.
        await Task.WhenAny(browser.WaitForExitAsync(), Task.Delay(TimeSpan.FromSeconds(5)));
        BrowserRun.Delete(profile);
    }
}
