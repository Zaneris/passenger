using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Passenger.Core;

namespace Passenger.Inspector;

/// <summary>The inspector's work on the app's UI thread: the windows and their visual trees, an element looked at closely,
/// Select Element and the outline over the element chosen, a word to Passenger as controls come and go, for an agent the
/// windows' pictures and input to them (<see cref="Pictures"/>, <see cref="Driver"/>), and XAML Hot Reload
/// (<see cref="XamlReloads"/>). Elements are named by ids that last as long as the element does.</summary>
internal sealed class Inspector : Inspecting<Visual>
{
    private readonly List<IDisposable> handlers = [];
    private readonly Picker picker;
    private readonly Driver driver;
    private readonly PropertyBreaks breaks = new();
    private readonly ValueWatch values;
    private readonly XamlReloads reloads;

    /// <param name="overlays">The renderer debug overlays the launch asked for (<see cref="Wire.OverlaysVariable"/>), or null.</param>
    public Inspector(Connection connection, string? overlays = null) : base(connection)
    {
        Dispatcher.UIThread.VerifyAccess();
        picker = new Picker(this, connection);
        driver = new Driver(this);
        values = new ValueWatch(connection);
        reloads = new XamlReloads(TopLevels);
        handlers.Add(Control.LoadedEvent.AddClassHandler(typeof(Control), (sender, _) =>
        {
            reloads.Loaded(sender);
            Changed(sender);
        }));
        handlers.Add(Control.UnloadedEvent.AddClassHandler(typeof(Control), (sender, _) => Changed(sender)));
        handlers.Add(Window.WindowOpenedEvent.AddClassHandler(typeof(Window), (sender, _) =>
        {
            Overlays.Opened(sender as TopLevel);
            Changed(sender);
        }));
        handlers.Add(Window.WindowClosedEvent.AddClassHandler(typeof(Window), (sender, _) => Changed(sender)));
        if (overlays is { Length: > 0 })
        {
            Overlays.Want(overlays.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), TopLevels());
        }
    }

    /// <summary>Done once Avalonia has rendered its next frame, whose scene hit testing reads (a popup just opened is in it
    /// only then), or after a moment when nothing renders.</summary>
    public async Task RenderedAsync()
    {
        if (TopLevels().FirstOrDefault() is not { } top)
        {
            return;
        }
        TaskCompletionSource rendered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        top.RequestAnimationFrame(_ => rendered.TrySetResult());
        await Task.WhenAny(rendered.Task, Task.Delay(FrameLimit));
    }

    /// <summary>How long input waits for a frame before going on without: an app whose windows render nothing.</summary>
    private static readonly TimeSpan FrameLimit = TimeSpan.FromMilliseconds(500);

    protected override void Stopping()
    {
        breaks.Stop();
        values.Stop();
        picker.Choose(false);
        picker.Outline(null);
        foreach (IDisposable handler in handlers)
        {
            handler.Dispose();
        }
    }

    protected override ElementDetails DetailsOf(Visual element) => new Details(this).Of(element);

    protected override string? TextOf(Visual element) => Shown.TextOf(element);

    protected override bool HidesText(Visual element) => element is TextBox { PasswordChar: not '\0' };

    protected override bool Captioned(Visual element) => element is Button or SplitButton or ListBoxItem or TabItem or MenuItem or TreeViewItem or Label or ToolTip;

    protected override IEnumerable<Visual> Held(Visual element) => element.GetVisualChildren().Where(child => !LeftOut(child));

    protected override void Pick(bool on) => picker.Choose(on);

    protected override void Outline(Visual? element) => picker.Outline(element);

    protected override Picture Capture(Visual element, Request request) => Pictures.Take(element, request);

    /// <summary>An agent's input, delivered through the app where it marks an agent's input itself (<see cref="Agent.Guard"/>),
    /// refused with the app's why where what it reached is the person's alone.</summary>
    protected override InputDone Do(InputAction input)
    {
        if (Agent.Delivering is not { } delivering)
        {
            return driver.Do(input);
        }
        InputDone? done = null;
        return delivering(() => done = driver.Do(input)) is { } refused ? throw new Refusal(refused) : done!;
    }

    protected override void Watch(int breakpoint, Visual element, string property, string? hitCondition) => breaks.Watch(breakpoint, element, property, hitCondition);

    protected override void Unwatch(int breakpoint) => breaks.Unwatch(breakpoint);

    /// <summary>A XAML file's bindings with their values, the properties read watched from now so the app says when they change.</summary>
    protected override XamlValues ValuesOf(Request request)
    {
        XamlRead read = request.Xaml ?? throw new Refusal("No XAML file was named");
        List<(AvaloniaObject, AvaloniaProperty)> watched = [];
        XamlValues answer = BindingReader.Read(this, read, null, watched);
        values.Watch(read.File, watched, read.More == true);
        return answer;
    }

    /// <summary>The theme the previewed app asks for itself, as it stood before the first theme set here.</summary>
    private (Application App, ThemeVariant? Asked)? own;

    /// <summary>Avalonia's designer tells its app no system's theme, so that one is given as if the app had asked for it.</summary>
    protected override void Dress(bool? dark, bool systemDark, string? language)
    {
        Passenger.Core.PreviewLanguage.Speak(language);
        Application app = Application.Current ?? throw new Refusal("The app has not started");
        if (own?.App != app)
        {
            own = (app, app.RequestedThemeVariant);
        }
        ThemeVariant? asked = own.Value.Asked;
        app.RequestedThemeVariant = dark is null && asked is not null && asked != ThemeVariant.Default ? asked
            : dark ?? systemDark ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    protected override XamlValues MadeAt(XamlRead read) => BindingReader.Made(this, read);

    /// <summary>Each shown element Avalonia recorded a place of in this XAML file (<see cref="XamlPlaces.FileOf"/>), with its box
    /// in its window (transforms aside): in a designer's design view, else in the newest window of the app's that shows any.</summary>
    protected override (List<PlacedBox> Placed, Picture? Drawn) PlacedIn(string file, double? looks)
    {
        // A designer's last load is what its frame shows, whatever earlier ones it keeps.
        IEnumerable<TopLevel> tops = DesignLoads.Last is Visual designed && (designed as TopLevel ?? TopLevel.GetTopLevel(designed)) is { } shown
            ? [shown] : TopLevels().Reverse();
        foreach (TopLevel top in tops)
        {
            if (looks is not null)
            {
                top.UpdateLayout();
            }
            List<(Visual Visual, SourcePlace Place)> recorded = [];
            foreach (Visual visual in Below(top).Prepend(top))
            {
                if (visual.IsEffectivelyVisible && Details.Place(visual) is { } place)
                {
                    recorded.Add((visual, place));
                }
            }
            string? inFile = XamlPlaces.FileOf(recorded.Select(r => r.Place.File), file);
            List<PlacedBox> placed = [];
            HashSet<Visual> ours = [.. recorded.Where(r => r.Place.File == inFile).Select(r => r.Visual)];
            foreach ((Visual visual, SourcePlace place) in recorded.Where(r => r.Place.File == inFile))
            {
                if (visual.TranslatePoint(default, top) is { } at)
                {
                    placed.Add(new PlacedBox(place.Line, place.Column, new Box(at.X, at.Y, visual.Bounds.Width, visual.Bounds.Height))
                    {
                        Look = looks is null ? null : Looks.Of(visual, top, ours.Contains),
                    });
                }
            }
            if (placed.Count > 0)
            {
                return (placed, looks is { } scale && top.ClientSize is { Width: >= 1, Height: >= 1 } ? Pictures.Take(top, new Request(0, Wire.Capture) { Scale = scale }) : null);
            }
        }
        InspectorTrace.Step($"no element shown was made from {Path.GetFileName(file)}, among {TopLevels().Count} top levels");
        return ([], null);
    }

    protected override PreviewShown Show(string file, IReadOnlyList<PreviewChoice> choices, PreviewPoint? pressed)
    {
        if (DesignLoads.Last is not Visual designed || (designed as TopLevel ?? TopLevel.GetTopLevel(designed)) is not { } top)
        {
            return new PreviewShown([], []);
        }
        // The designer's loads are recorded as made from the one file it previews.
        IReadOnlyList<PreviewSwitch> Read() => Switches.In(BindingReader.Everything([top]), made => Details.Place(made) is { } place
            && string.Equals(Path.GetFileName(place.File), Path.GetFileName(file), StringComparison.OrdinalIgnoreCase) ? new PreviewPlace(place.Line, place.Column, place.Column) : null);
        return PreviewSwitches.Put(choices, Read, () => Refit(top, designed), pressed, at => Switches.At(top, new Point(at.X, at.Y), Read()),
            error => InspectorTrace.Step($"a part of the page was not shown: {error}"));
    }

    /// <summary>A designed page laid out again as a part of it shows: in the way its design leaves it to its content, its window
    /// takes the size it now asks for, as the designer lets go of that once it first sized the window.</summary>
    private static void Refit(TopLevel top, Visual designed)
    {
        if (top is Window window && window.Content == designed)
        {
            SizeToContent free = SizeToContent.Manual;
            if (!designed.IsSet(Design.WidthProperty))
            {
                free |= SizeToContent.Width;
                window.Width = double.NaN;
            }
            if (!designed.IsSet(Design.HeightProperty))
            {
                free |= SizeToContent.Height;
                window.Height = double.NaN;
            }
            window.SizeToContent = free;
        }
        top.UpdateLayout();
    }

    /// <summary>The overlays asked for set on every window, those opened later too, and the windows as they are now.</summary>
    protected override List<AppWindow> SetOverlays(Request request)
    {
        Overlays.Want(request.Overlays ?? [], TopLevels());
        return Windows();
    }

    protected override void Later(TimeSpan delay, Action action) => DispatcherTimer.RunOnce(action, delay);

    protected override XamlReloaded Reload(XamlChange change) => reloads.Reload(change);

    /// <summary>Whether a visual is the inspector's own (Select Element's outline), which the tree leaves out.</summary>
    public bool IsOwn(Visual visual) => picker.IsOwn(visual);

    /// <summary>What the tree leaves out: the inspector's own, and an adorner layer holding nothing of the app's (the one a
    /// window makes for the first outline), whose coming is no change in the app's controls either.</summary>
    protected override bool LeftOut(Visual element) => IsOwn(element) || (element is AdornerLayer layer && layer.Children.All(c => IsOwn(c)));

    protected override AppTree Tree(Request request)
    {
        Look? look = request.Layout == true || request.Properties is { Count: > 0 }
            ? new Look(request.Layout == true, request.Properties ?? [], Shown.Focused())
            : null;
        return new AppTree([.. TopLevels().Select(top => Node(top, look))]);
    }

    /// <summary>What an agent's tree carries beyond each element's identity: layout and text, and property values.</summary>
    private sealed record Look(bool Layout, IReadOnlyList<string> Properties, IInputElement? Focused);

    protected override List<AppWindow> Windows() => [.. TopLevels().Select(top => new AppWindow(
        IdOf(top),
        Words.TypeName(top.GetType()),
        top.Name,
        (top as Window)?.Title,
        top.ClientSize.Width,
        top.ClientSize.Height,
        top.RenderScaling,
        top is WindowBase { IsActive: true },
        top.IsVisible,
        top is PopupRoot { ParentTopLevel: { } parent } ? IdOf(parent) : null) { Overlays = Overlays.Of(top) })];

    /// <summary>The app's top levels, each once: its desktop lifetime's windows or its single view's, then every other
    /// one Avalonia is drawing (a popup's, or every window of an app with no lifetime).</summary>
    public IReadOnlyList<TopLevel> TopLevels() => AllTopLevels();

    /// <summary><see cref="TopLevels"/>, for what reads the app without the inspector's own state (an evaluation's read).</summary>
    public static IReadOnlyList<TopLevel> AllTopLevels()
    {
        List<TopLevel> tops = [];
        switch (Application.Current?.ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
                tops.AddRange(desktop.Windows);
                break;
            case ISingleViewApplicationLifetime { MainView: { } view } when TopLevel.GetTopLevel(view) is { } single:
                tops.Add(single);
                break;
        }
        foreach (TopLevel top in AvaloniaHooks.Drawn())
        {
            if (!tops.Contains(top))
            {
                tops.Add(top);
            }
        }
        return tops;
    }

    /// <summary>A top level and what it holds (<see cref="ElementTrees.Made"/>); with an agent's look, also where each is and
    /// whether what clips it (its window, a scroll viewer) shows any of it.</summary>
    private Element Node(TopLevel top, Look? look)
    {
        Rect client = new(top.ClientSize);
        return ElementTrees.Made<Visual, Clipped>(top, new Clipped(client, null, client),
            visual => [.. Held(visual)],
            (visual, holder) =>
            {
                Rect? box = look is { Layout: true } ? Shown.RectIn(visual, top) : null;
                return new Clipped(holder.Inside, box, box is { } own && visual.ClipToBounds ? holder.Inside.Intersect(own) : holder.Inside);
            },
            (visual, where, children) => Node(visual, look, where, children));
    }

    /// <summary>Where a visual is: what its ancestors leave shown, its box with an agent's look, and what it leaves shown of
    /// what it holds.</summary>
    private readonly record struct Clipped(Rect Clip, Rect? Box, Rect Inside);

    /// <summary>A visual with what it holds made.</summary>
    private Element Node(Visual visual, Look? look, Clipped where, IReadOnlyList<Element> children)
    {
        Rect? box = where.Box;
        Rect clip = where.Clip;
        StyledElement? styled = visual as StyledElement;
        Element node = new(
            IdOf(visual),
            Words.TypeName(visual.GetType()),
            styled?.Name,
            styled is null ? [] : [.. styled.Classes.Where(c => !c.StartsWith(':'))],
            styled?.TemplatedParent is not null,
            Details.Place(visual) is not null,
            visual.IsVisible,
            children);
        if (look is null)
        {
            return node;
        }
        if (look.Layout)
        {
            Rect shown = box?.Intersect(clip) ?? default;
            node = node with
            {
                Bounds = box is { } at ? Shown.Boxed(at) : null,
                Text = Shown.TextOf(visual),
                Disabled = visual is InputElement { IsEffectivelyEnabled: false } ? true : null,
                Focused = look.Focused == visual ? true : null,
                OutOfView = box is { Width: > 0, Height: > 0 } && (shown.Width <= 0 || shown.Height <= 0) ? true : null,
            };
        }
        return look.Properties.Count == 0 ? node : node with { Values = Guarded(visual, Shown.Values(visual, look.Properties)) };
    }

    /// <summary>What a visual holds, each before what it holds in turn, in Avalonia's order (<see cref="ElementTrees.Below"/>).</summary>
    public static IEnumerable<Visual> Below(Visual visual) => ElementTrees.Below(visual, static v => v.GetVisualChildren());

    /// <summary>A visual as an agent's answer names it: its type and #name (or the text it shows), and the control whose
    /// template made it.</summary>
    public static string Named(Visual visual) =>
        Words.Named(Shown.Called(visual), visual is StyledElement { TemplatedParent: Visual parent } ? Shown.Called(parent) : null);
}
