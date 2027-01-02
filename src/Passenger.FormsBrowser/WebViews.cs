using System.Collections.Concurrent;
using System.Text.Json;
using Passenger.WebPages;
using Passenger.Win32;
using Rectangle = System.Drawing.Rectangle;

namespace Passenger.FormsBrowser;

/// <summary>What WebView2's types show their pages by (src/Passenger.WebView2): the same window and web view as a WebBrowser's.</summary>
public sealed class WebViews : IWebPages
{
    public IWebPage Make(nint parent, IWebPageHeard heard) => new WebView(parent, heard);

    public string? Folder => WindowSystem.It?.PagesFolder;

    public void Open(Uri address)
    {
        // Told by who asks; a system that has nothing to open one with leaves it at that.
        using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
    }
}

/// <summary>One page of a WebView2: in a child window of the control's, with the program's objects its scripts may call.</summary>
internal sealed class WebView : IWebPage, IPageHeard
{
    private const string TellsBy = "tell";

    private static readonly Uri Blank = new("about:blank");

    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly IWebPageHeard heard;
    private readonly PageGate gate;
    private readonly PageHolder shows;
    private readonly ConcurrentDictionary<string, External> offered = new(StringComparer.Ordinal);

    /// <summary>By which a page's own word is known from a dialog of its scripts': nobody can guess it.</summary>
    private readonly string word = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
    private string? begins;
    private IReadOnlyList<string> own = [];

    public WebView(nint parent, IWebPageHeard heard)
    {
        this.heard = heard;
        gate = new PageGate(thread);
        shows = PageHolder.Make(parent, default) ?? throw new InvalidOperationException("no window could be made for the page");
        (shows.Focused, shows.Ends) = (heard.Focused, Forget);
        shows.Open(this);
    }

    private void Forget()
    {
        foreach (External each in offered.Values)
        {
            each.Dispose();
        }
    }

    public void Place(nint parent, Rectangle place, bool isShown)
    {
        const uint KeepsOrder = 0x14;
        const int Hidden = 0, AsItIs = 8;
        if (WindowCalls.GetParent(shows.Handle) != parent)
        {
            WindowCalls.SetParent(shows.Handle, parent);
        }
        WindowCalls.SetWindowPos(shows.Handle, 0, place.X, place.Y, place.Width, place.Height, KeepsOrder);
        WindowCalls.ShowWindow(shows.Handle, isShown ? AsItIs : Hidden);
    }

    public Uri? Read(string address) => Addresses.Of(address);

    public string Written(Uri address) => Addresses.Whole(address);

    public void Begin(string? script, IReadOnlyList<string> own)
    {
        (begins, this.own) = (script, own);
        Begin();
    }

    private void Begin() => shows.Page?.Begin(begins is null ? null : string.Join('\n', offered.Select(each => OfferedAs(each.Key, each.Value)).Prepend($$"""
        (function(){'use strict';var prompt=window.prompt.bind(window);function {{TellsBy}}(kind,value){return prompt('{{word}}'+kind+'\n'+value);}
        {{begins}}})();
        """)), own);

    /// <summary>An object by both its ways: at once (hostObjects.sync), and by a promise for all it gives.</summary>
    private static string OfferedAs(string name, External held) => $$$"""
        (function(object){var view=window.chrome&&window.chrome.webview;if(!view)return;var name={{{JsonSerializer.Serialize(name)}}};
        view.hostObjects.sync[name]=object;
        view.hostObjects[name]=new Proxy({},{
        get:function(t,n){if(typeof n!=='string'||n==='then')return undefined;var it;try{it=object[n];}catch(e){return Promise.reject(e);}
        return typeof it!=='function'?Promise.resolve(it):function(){var given=arguments;return new Promise(function(is,no){try{is(it.apply(null,given));}catch(e){no(e);}});};},
        set:function(t,n,v){object[n]=v;return true;}});
        })({{{held.ObjectScript()}}});
        """;

    public void Offer(string name, object? held)
    {
        if (offered.TryRemove(name, out External? before))
        {
            before.Dispose();
            Run($"(function(name){{var view=window.chrome&&window.chrome.webview;if(view){{delete view.hostObjects[name];delete view.hostObjects.sync[name];}}}})({JsonSerializer.Serialize(name)})");
        }
        if (held is not null)
        {
            External made = offered[name] = new External(thread, () => held);
            // The page that is there has it at once.
            Run($"(function(){{{OfferedAs(name, made)}}})()");
        }
        Begin();
    }

    public void Go(Uri address)
    {
        if (address == Blank)
        {
            Show(string.Empty);
            return;
        }
        (gate.Allowed, onItsWay) = (address, address);
        Sent()?.Go(address);
    }

    /// <summary>Where the program sent the page last, until it is there.</summary>
    private Uri? onItsWay;

    /// <summary>The web view; where there is none each page fails at once, so that the program goes on.</summary>
    private ShownPage? Sent()
    {
        if (shows.Page is null)
        {
            Later(Fail);
        }
        return shows.Page;
    }

    private void Fail()
    {
        if (onItsWay is { } to)
        {
            onItsWay = null;
            heard.Landed(to, string.Empty, isThere: false, hasBack: false, hasForward: false);
        }
    }

    public void Show(string html)
    {
        (gate.Allowed, onItsWay) = (Blank, Blank);
        Sent()?.Show(html);
    }

    public void Again()
    {
        gate.Allowed = here;
        shows.Page?.Again();
    }

    /// <summary>The page that is there, by its address: the program was asked about it again already as it is loaded anew.</summary>
    private Uri here = Blank;

    public void Stop() => shows.Page?.Stop();

    public void Back() => shows.Page?.Back();

    public void Forward() => shows.Page?.Forward();

    public void Zoom(double factor) => shows.Page?.Zoom(factor);

    public void Focus() => InputCalls.SetFocus(shows.Handle);

    public Task<string?> RunAsync(string script) => shows.Page?.RunAsync(script) ?? Task.FromResult<string?>(null);

    public void Run(string script) => Unawaited.Observe(shows.Page?.AskAsync(script) ?? Task.CompletedTask);

    public void Later(Action does) => shows.Later(does);

    public void End() => shows.Close();

    // What the web view tells, on its own thread.

    bool IPageHeard.MayGo(Uri address, bool isNew, bool isFrame) => gate.MayGo(address, isNew, () => shows.Handle != 0 && heard.MayGo(address, isNew, isFrame), () =>
    {
        // A frame that was kept waiting stays as it is: the page is not to go there in its place.
        if (!isFrame)
        {
            shows.Page?.Go(address);
        }
    });

    Task<string>? IPageHeard.Asked(string text, PageSpeaker by)
    {
        if (!text.StartsWith(word, StringComparison.Ordinal))
        {
            return offered.Values.Select(each => each.Asked(text, by)).FirstOrDefault(answer => answer is not null);
        }
        int ends = text.IndexOf('\n');
        // Of a frame, or of a page nobody knows the address of, nothing is believed.
        if (by is { IsFrame: not true, Address: { } from } && ends > word.Length)
        {
            (string kind, string value) = (text[word.Length..ends], text[(ends + 1)..]);
            if (heard.Asked(kind, value, from) is { } answer)
            {
                return Task.FromResult(answer);
            }
            Later(() => heard.Told(kind, value, from));
        }
        return Task.FromResult(string.Empty);
    }

    Task<bool> IPageHeard.Says(string text, bool asks, PageSpeaker by) => gate.SaysAsync(() => heard.Says(text, asks, by.Address, by.IsFrame) ?? PageHolder.Say(shows.Handle, text, asks));

    Func<PartAsked, Task<PartAnswer?>>? IPageHeard.Answers => AnswerAsync;

    /// <summary>Asked of the program on its own thread, as anything else.</summary>
    private async Task<PartAnswer?> AnswerAsync(PartAsked asked)
    {
        TaskCompletionSource<Task<WebAnswer?>> told = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Later(() =>
        {
            try
            {
                told.SetResult(heard.AnswerAsync(new WebAsked(asked.Method, asked.Address, asked.Headers, asked.Sent)));
            }
            catch (Exception failed)
            {
                // The page's failure, as on Windows: what throws here, the program's own handler too, would end the program.
                told.SetException(failed);
            }
        });
        return await (await told.Task.ConfigureAwait(false)).ConfigureAwait(false) is { } answer ? new PartAnswer(answer.Status, answer.Reason, answer.Headers, answer.Content) : null;
    }

    void IPageHeard.Lost(Uri address) => Later(() => heard.Lost(address));

    void IPageHeard.Landed(PageLanded page) => Later(() =>
    {
        (onItsWay, here) = (null, page.Address);
        heard.Landed(page.Address, page.Title, page.IsThere, page.HasBack, page.HasForward);
    });

    void IPageHeard.Lacks(string what) => Later(() =>
    {
        shows.Lack(what);
        Fail();
    });
}
