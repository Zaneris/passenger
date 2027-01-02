using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Passenger.App;
using Passenger.Win32;
using Passenger.WindowsForms;
using Rect = Passenger.Win32.Rect;

namespace Passenger.FormsWindows;

/// <summary>What shows a page over a window: the system's web view, or a stand-in where no window is seen. Made and used on the windows' own thread.</summary>
internal abstract class PageView
{
    /// <summary>Another way to make one, for a platform that has no web view.</summary>
    public static Func<IPageHeard, PageView?>? Made { get; set; }

    /// <summary>One for a page; none where the system has nothing to show pages with, which is told by the name of what it lacks.</summary>
    public static PageView? Of(IPageHeard heard)
    {
        const string Library = "libwebkit2gtk-4.1.so.0", Package = "WebKitGTK 4.1";
        if (Made is not null)
        {
            return Made(heard);
        }
        if (OperatingSystem.IsLinux() && !NativeLibrary.TryLoad(Library, out _))
        {
            heard.Lacks(Package);
            return null;
        }
        return new SystemPage(heard);
    }

    public abstract Control Control { get; }

    /// <summary>Goes from one window to another with its page, which it would lose otherwise, until what this gives is let go of.</summary>
    public virtual IDisposable? Moves() => null;

    /// <summary>Shows no more of it than these parts, from its corner; all of it for null.</summary>
    public abstract void Cut(Rect[]? parts);

    public abstract void Go(Uri address);

    public abstract void Show(string html);

    public abstract void Begin(string? script, IReadOnlyList<string>? own = null);

    public abstract void Again();

    public abstract void Stop();

    public abstract void Back();

    public abstract void Forward();

    public abstract void Zoom(double factor);

    /// <summary>Gives it its size where no window shows it, which a system may leave out then.</summary>
    public virtual void Measures(double width, double height)
    {
    }

    public abstract Task<string?> AskAsync(string script);

    public abstract Task<string?> RunAsync(string script);
}

/// <summary>A page as the program's thread asks for it: each call left for the windows' thread, in turn.</summary>
internal sealed class WebPage : ShownPage
{
    private readonly TaskCompletionSource gone = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The page and what it lies on, both for the windows' thread alone.</summary>
    private PageView? view;
    private Canvas? over;
    private readonly Func<nint, Canvas?> home;
    private nint on;

    /// <summary>Where the pages lie that the program has asked for with none of its windows shown for them, as one that prints a page or reads it does: a window nobody ever sees.</summary>
    private static readonly Lazy<Canvas> Unseen = new(() =>
    {
        Canvas lies = new();
        Avalonia.Controls.Window window = new() { Template = new FuncControlTemplate<Avalonia.Controls.Window>((_, _) => lies), ShowInTaskbar = false };
        window.ApplyTemplate();
        window.UpdateLayout();
        return lies;
    });

    /// <summary>Whether something was asked of it, by which it is to be there though nothing shows it.</summary>
    private bool isAsked;

    public WebPage(Func<nint, Canvas?> home, IPageHeard heard)
    {
        this.home = home;
        Do(() =>
        {
            view = PageView.Of(heard);
            if (view is not null)
            {
                view.Control.IsVisible = false;
            }
        });
    }

    public bool IsGone => gone.Task.IsCompleted;

    /// <summary>Lies down on its window once that is there, and on another once its control is in that one: a program may well have a page before the form it goes in, and
    /// that before it is shown. On the windows' thread.</summary>
    public void Lie() => Lie(home(on));

    private void Lie(Canvas? there)
    {
        if (view is not null && there is not null && there != over)
        {
            using IDisposable? moves = over is null ? null : view.Moves();
            over?.Children.Remove(view.Control);
            over = there;
            over.Children.Add(view.Control);
            Sizes(view.Control);
        }
    }

    private bool IsUnseen => over is not null && Unseen.IsValueCreated && over == Unseen.Value;

    /// <summary>Gives a page nobody sees its control's size, by which an app measures it: a window that never shows lays nothing out by itself.</summary>
    private void Sizes(Avalonia.Controls.Control page)
    {
        if (IsUnseen)
        {
            page.IsVisible = true;
            page.Measure(Avalonia.Size.Infinity);
            page.Arrange(new Avalonia.Rect(page.DesiredSize));
            view!.Measures(page.DesiredSize.Width, page.DesiredSize.Height);
        }
    }

    /// <summary>What is asked of it before it lies anywhere has it lie unseen, once its form has had the time to show.</summary>
    private void Asks()
    {
        const int FormComes = 250;
        if (!isAsked && over is null)
        {
            isAsked = true;
            DispatcherTimer.RunOnce(() => Lie(home(on) ?? over ?? Unseen.Value), TimeSpan.FromMilliseconds(FormComes));
        }
    }

    private static void Do(Action call) => Dispatcher.UIThread.Post(call, DispatcherPriority.Send);

    private void With(Action<PageView> call) => Do(() =>
    {
        if (view is { } there)
        {
            call(there);
        }
    });

    public override void Place(nint top, Rect place, bool isShown, Rect[]? parts) => With(there =>
    {
        on = top;
        Lie();
        Canvas.SetLeft(there.Control, place.Left);
        Canvas.SetTop(there.Control, place.Top);
        (there.Control.Width, there.Control.Height, there.Control.IsVisible) = (place.Width, place.Height, isShown);
        there.Control.Clip = parts is null ? null : Outline(parts);
        there.Cut(parts);
        Sizes(there.Control);
    });

    /// <summary>What shows, for the control the page is in: its ground would lie over what stands in front, and take the presses there.</summary>
    private static GeometryGroup Outline(Rect[] parts)
    {
        GeometryGroup all = new() { FillRule = FillRule.NonZero };
        all.Children.AddRange(parts.Select(part => new RectangleGeometry(new Avalonia.Rect(part.Left, part.Top, part.Width, part.Height))));
        return all;
    }

    public override void Go(Uri address) => With(there =>
    {
        there.Go(address);
        Asks();
    });

    public override void Show(string html) => With(there =>
    {
        there.Show(html);
        Asks();
    });

    public override void Begin(string? script, IReadOnlyList<string>? own = null) => With(there => there.Begin(script, own));

    public override void Again() => With(there => there.Again());

    public override void Stop() => With(there => there.Stop());

    public override void Back() => With(there => there.Back());

    public override void Forward() => With(there => there.Forward());

    public override void Zoom(double factor) => With(there => there.Zoom(factor));

    /// <summary>What a script gives; null too where the page goes before it answers.</summary>
    public override Task<string?> AskAsync(string script) => OfAsync(there => there.AskAsync(script));

    public override Task<string?> RunAsync(string script) => OfAsync(there => there.RunAsync(script));

    private async Task<string?> OfAsync(Func<PageView, Task<string?>> asks)
    {
        Task<string?> asked = Dispatcher.UIThread.InvokeAsync(async () => view is { } there ? await asks(there) : null);
        return await Task.WhenAny(asked, gone.Task).ConfigureAwait(false) == asked ? await asked.ConfigureAwait(false) : null;
    }

    public override void End()
    {
        gone.TrySetResult();
        Do(() =>
        {
            if (view is { } there)
            {
                view = null;
                over?.Children.Remove(there.Control);
            }
        });
    }
}

/// <summary>The system's own web view: WebKit on a Mac, WebKitGTK on Linux. A page's cookies and what else it keeps are the program's alone, in its own data folder, never
/// shared with another program nor with the person's browser.</summary>
internal sealed class SystemPage : PageView
{
    private readonly IPageHeard heard;
    // Cut to its bounds, as it takes presses as far to the right of them and below as it lies from its parent's corner: it draws its ground at Bounds, its place there.
    private readonly NativeWebView view = new() { Background = Brushes.White, ClipToBounds = true };

    private Action? letsGo, endsAnswers, endsFailures, endsTitles;

    /// <summary>The title told of last, since a page that came was asked for its own.</summary>
    private volatile string? titled;

    public SystemPage(IPageHeard heard)
    {
        this.heard = heard;
        if (heard.Answers is { } answers)
        {
            PageScheme.Prepare();
            view.AdapterCreated += (_, _) => endsAnswers = PageScheme.Hear(view.TryGetPlatformHandle(), answers);
            view.AdapterDestroyed += (_, _) => endsAnswers?.Invoke();
        }
        if (OperatingSystem.IsLinux())
        {
            // The one that is looked for, though another web view may be there as well.
            view.AdapterPreference = [WebViewAdapterType.WebKitGtk];
        }
        PageKeys.Follow(view, missing => Win32.Failures.Of("a web page's keys", missing));
        view.EnvironmentRequested += (_, asked) => Apart(asked);
        view.AdapterCreated += (_, _) => WebBridge.TakeOut(view.TryGetPlatformHandle());
        view.AdapterCreated += (_, _) => letsGo = WebCalls.Hear(view.TryGetPlatformHandle(), heard);
        view.AdapterDestroyed += (_, _) => letsGo?.Invoke();
        view.AdapterCreated += (_, _) => Begin(begins, own);
        view.AdapterCreated += (_, _) => Zoom(zoom);
        view.AdapterCreated += (_, _) => Measures(measured.Width, measured.Height);
        view.AdapterCreated += (_, _) => Cut();
        view.NavigationCompleted += (_, completed) => Unawaited.Observe(CompletedAsync(completed.Request, completed.IsSuccess));
        view.AdapterCreated += (_, _) => endsFailures = PageFailures.Hear(view.TryGetPlatformHandle(), to =>
        {
            failed = to;
            heard.Lost(to);
        }, () => Unawaited.Observe(CompletedAsync(null, isThere: false)));
        view.AdapterDestroyed += (_, _) => endsFailures?.Invoke();
        view.AdapterCreated += (_, _) => endsTitles = PageTitles.Hear(view.TryGetPlatformHandle(), title =>
        {
            titled = title;
            heard.Titled(title);
        });
        view.AdapterDestroyed += (_, _) => endsTitles?.Invoke();
        if (OperatingSystem.IsLinux())
        {
            // Asked by WebKit itself: Avalonia's own events hold GTK's thread (PagePolicy).
            view.AdapterCreated += (_, _) => PagePolicy.Hear(view.TryGetPlatformHandle(), new PageAsker(MayGo).Ask, to => to == sent, missing => Win32.Failures.Of("where a web page goes", missing), PartAsked.Scheme);
            return;
        }
        view.AdapterCreated += (_, _) =>
        {
            if (view.TryGetPlatformHandle() is IAppleWKWebViewPlatformHandle apple)
            {
                MacFrames.Hear(apple.WKWebView);
            }
        };
        view.NavigationStarted += (_, starting) => starting.Cancel = starting.Request is { } to && !MayGo(to, isNew: false, MacFrames.IsFrame);
        view.NewWindowRequested += (_, asked) =>
        {
            asked.Handled = true;
            if (asked.Request is { } to)
            {
                MayGo(to, isNew: true, isFrame: false);
            }
        };
    }

    private bool MayGo(Uri to, bool isNew, bool isFrame) => (!isNew && !isFrame && (IsOwn(to) || to == failed)) || heard.MayGo(to, isNew, isFrame);

    public override Control Control => view;

    public override IDisposable Moves() => view.BeginReparenting();

    private Rect[]? shown;

    public override void Cut(Rect[]? parts)
    {
        shown = parts;
        Cut();
    }

    /// <summary>Once it has been laid out: what holds the page is made and moved then, and is another one in another window.</summary>
    private void Cut() => Dispatcher.UIThread.Post(() =>
    {
        TopLevel? top = TopLevel.GetTopLevel(view);
        PageCut.To(view.TryGetPlatformHandle(), top?.TryGetPlatformHandle(), top?.RenderScaling ?? 1, (int)view.Height, shown);
    }, DispatcherPriority.Background);

    /// <summary>Whether a text of the program's own was given and isn't gone to yet.</summary>
    private volatile bool shows;

    /// <summary>A text of the program's own, which the web view goes to as it does to an address: only right after it was given, as a page may send itself to one that holds its text.</summary>
    private bool IsOwn(Uri to)
    {
        bool isShown = shows;
        shows = false;
        return !to.IsAbsoluteUri || to.Scheme is "about" || (isShown && to.Scheme is "data");
    }

    public static string Folder => Path.Combine(Here.Places.Drives, "webview");

    private static void Apart(WebViewEnvironmentRequestedEventArgs asked)
    {
        string folder = Folder;
        switch (asked)
        {
            case AppleWKWebViewEnvironmentRequestedEventArgs apple:
                // A store of its own is known to macOS by a number, made of where the program's data is.
                apple.DataStoreIdentifier = new Guid(MD5.HashData(Encoding.UTF8.GetBytes(folder)));
                break;
            case GtkWebViewEnvironmentRequestedEventArgs gtk:
                (gtk.BaseDataDirectory, gtk.BaseCacheDirectory) = (Path.Combine(folder, "data"), Path.Combine(folder, "cache"));
                break;
        }
    }

    /// <summary>What couldn't be reached and isn't told of yet.</summary>
    private volatile Uri? failed;

    /// <summary>The pages told of so far: one that another came after is told of no more.</summary>
    private int pages;

    /// <summary>Tells of a page once it is whole: WebKitGTK is done, by Avalonia's word, as the first part of one comes.</summary>
    private async Task CompletedAsync(Uri? to, bool isThere)
    {
        const string Whole = "complete";
        const int Every = 20;
        int page = ++pages;
        Uri? lost = failed;
        failed = null;
        while (PageText.Of(await AskAsync("document.readyState")) is { } state && state != Whole)
        {
            await Task.Delay(Every);
            if (page != pages)
            {
                return;
            }
        }
        if (view.TryGetPlatformHandle() is null)
        {
            return;
        }
        titled = null;
        string title = PageText.Of(await AskAsync("document.title")) ?? string.Empty;
        (bool back, bool forward) = await WebBridge.StepsAsync(view.TryGetPlatformHandle()) ?? (view.CanGoBack, view.CanGoForward);
        heard.Landed(new PageLanded(lost ?? to ?? new Uri("about:blank"), titled ?? title, back, forward) { IsThere = lost is null && isThere });
    }

    /// <summary>Where the program sent it last.</summary>
    private volatile Uri? sent;

    public override void Go(Uri address)
    {
        sent = address;
        view.Navigate(address);
    }

    public override void Show(string html)
    {
        shows = true;
        view.NavigateToString(html, new Uri("about:blank"));
    }

    private string? begins;
    private IReadOnlyList<string>? own;

    /// <summary>Handed to WebKit itself, as Avalonia has no way to; the web view is the system's only once it is on screen, so it is handed over then.</summary>
    public override void Begin(string? script, IReadOnlyList<string>? own = null)
    {
        (begins, this.own) = (script, own);
        if (view.TryGetPlatformHandle() is { } handle)
        {
            WebBridge.Begin(handle, script is null ? [] : own is null ? [script] : [WebRuns.Quiet, script, .. own]);
        }
    }

    public override void Again() => view.Refresh();

    public override void Stop() => view.Stop();

    public override void Back() => Step(WebBridge.Back, view.GoBack);

    public override void Forward() => Step(WebBridge.Forward, view.GoForward);

    private void Step(int by, Func<bool> otherwise)
    {
        if (!WebBridge.Step(view.TryGetPlatformHandle(), by))
        {
            otherwise();
        }
    }

    private double zoom = 1;

    private Avalonia.Size measured;

    public override void Measures(double width, double height)
    {
        measured = new Avalonia.Size(width, height);
        if (width > 0 && height > 0 && view.TryGetPlatformHandle() is { } handle)
        {
            WebBridge.Measure(handle, (int)width, (int)height);
        }
    }

    /// <summary>As with what a page begins with, for the web view once it is the system's.</summary>
    public override void Zoom(double factor)
    {
        zoom = factor;
        if (view.TryGetPlatformHandle() is { } handle)
        {
            WebBridge.Zoom(handle, factor);
        }
    }

    public override Task<string?> RunAsync(string script) => WebRuns.RunAsync(view.TryGetPlatformHandle(), script);

    /// <summary>A text, a number and yes or no are told by what no script of the page's can change, the language's own signs, each with a letter for its kind before it; only a
    /// list or an object goes by JSON.stringify, in whose place a page may have put a function of its own.</summary>
    public override async Task<string?> AskAsync(string script)
    {
        const char Text = 's', Plain = 'p';
        if (view.TryGetPlatformHandle() is null)
        {
            // Its window went while it was loading: there is nobody left to ask, nor to tell.
            return null;
        }
        string? told = await view.InvokeScript($$"""
            (function(v){var t=typeof v;return t==='string'?'{{Text}}'+v:v===null?'{{Plain}}null':t==='undefined'?'':t==='boolean'?(v?'{{Plain}}true':'{{Plain}}false'):t==='number'?(v===v&&v-v===0?'{{Plain}}'+v:'{{Plain}}null'):'{{Plain}}'+JSON.stringify(v);})({{script}})
            """);
        try
        {
            // Some web views give a text as it is and others as JSON has it.
            told = told is ['"', ..] ? JsonSerializer.Deserialize<string>(told) : told;
            return told switch
            {
                [Text, .. string text] => JsonSerializer.Serialize(text),
                [Plain, .. string plain] when Checked(plain) => plain,
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }

        static bool Checked(string json)
        {
            using JsonDocument read = JsonDocument.Parse(json);
            return true;
        }
    }
}
