using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Passenger.Core;

namespace Passenger.Inspector;

/// <summary>What the serve loop asks of an inspector's framework: the app's failed bindings heard before its Main, its UI
/// waited for and the inspector made there, its hello, a request answered on its UI thread, and an end once Passenger has
/// gone. Nothing here touches Avalonia or WPF.</summary>
internal interface IAppUi
{
    /// <summary>The app's failed bindings heard from now on; throws when they cannot be.</summary>
    void Listen(Connection connection);

    /// <summary>Waits for the app's UI and makes the inspector on its thread; throws when it cannot start there.</summary>
    void Open(Connection connection);

    /// <summary>The app's first word, with why the inspector could not start, if it could not.</summary>
    Hello Hello(string? problem);

    /// <summary>A request answered on the app's UI thread; input's once what it set going is laid out and drawn.</summary>
    Task<Reply> AnswerAsync(Request request);

    /// <summary>Passenger has gone, or the inspector could not start: the bindings are the app's own again, and nothing of the
    /// inspector's is left in its windows.</summary>
    void Close();
}

/// <summary>The inspector's serving inside the app, in either framework: it connects to Passenger and listens to the app's
/// bindings before the app's Main, waits on a thread of its own for the app's UI, says hello, and answers each request
/// there, until Passenger goes.</summary>
internal static class Serving
{
    public static void Start(string socket, IAppUi app)
    {
        InspectorTrace.Step($"connecting to {socket}");
        if (Connection.Open(socket) is not { } connection)
        {
            InspectorTrace.Step("Passenger is not listening");
            return;
        }
        try
        {
            app.Listen(connection);
        }
        catch (Exception error)
        {
            // The tree and the agents' tools still serve an app whose binding errors cannot be heard.
            string problem = $"The inspector could not listen to the app's binding errors: {error.GetBaseException().Message}";
            InspectorTrace.Step($"{problem}: {error}");
            connection.Send(new Reply { Event = Wire.BindingFailed, Error = problem });
        }
        ApartThreads.Start("Passenger inspector", () => Serve(connection, app));
    }

    private static void Serve(Connection connection, IAppUi app)
    {
        using Connection held = connection;
        try
        {
            app.Open(connection);
        }
        catch (Exception error)
        {
            InspectorTrace.Step($"could not start: {error}");
            // Said, and written before the connection closes, so Passenger shows why rather than an app gone silent.
            connection.Send(new Reply { Event = Wire.Hello, Hello = app.Hello($"The inspector could not start: {error.GetBaseException().Message}") });
            connection.Drain();
            app.Close();
            return;
        }
        connection.Send(new Reply { Event = Wire.Hello, Hello = app.Hello(null) });
        InspectorTrace.Step("said hello");
        while (connection.Read() is { } request)
        {
            InspectorTrace.Observe(AnswerAsync(app, connection, request));
        }
        InspectorTrace.Step("Passenger has gone");
        app.Close();
    }

    private static async Task AnswerAsync(IAppUi app, Connection connection, Request request)
    {
        Reply reply;
        try
        {
            reply = await app.AnswerAsync(request);
        }
        catch (Exception error)
        {
            InspectorTrace.Step($"{request.Method} {request.Id} failed: {error}");
            reply = new Reply { Id = request.Id, Error = error.Message };
        }
        InspectorTrace.Step($"{request.Method} {request.Id}: {reply.Error ?? (reply.Windows is { } windows ? $"{windows.Count} window(s)" : reply.Tree is { } tree ? $"{tree.Roots.Count} root(s)" : "answered")}");
        connection.Send(reply);
    }

    /// <summary>A request's answer where answering it on the app's UI thread threw: a refusal's words, else what the app
    /// threw, traced.</summary>
    public static Reply Failed(Request request, Exception error)
    {
        if (error is Refusal)
        {
            return new Reply { Id = request.Id, Error = error.Message };
        }
        InspectorTrace.Step($"{request.Method} {request.Id} failed in the app: {error}");
        return new Reply { Id = request.Id, Error = $"{error.GetType().Name}: {error.Message}" };
    }

    /// <summary>Where two boxes overlap; null when they share no area.</summary>
    public static Box? Overlap(Box a, Box b)
    {
        double left = Math.Max(a.X, b.X);
        double top = Math.Max(a.Y, b.Y);
        double right = Math.Min(a.X + a.Width, b.X + b.Width);
        double bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);
        return right > left && bottom > top ? new Box(left, top, right - left, bottom - top) : null;
    }

    /// <summary>The framework as the window names it, with its version as its assembly gives it ("MAUI 11.0.0").</summary>
    public static string Framework(string name, Assembly assembly)
    {
        string? version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        int plus = version?.IndexOf('+', StringComparison.Ordinal) ?? -1;
        return $"{name} {(plus > 0 ? version![..plus] : version ?? assembly.GetName().Version?.ToString(3))}";
    }

    /// <summary>The refusal of a picture of what lies outside its window, the element's own or the part asked for.</summary>
    public static Refusal OutsideWindow(string? element, double width, double height) => new(element is not null
        ? string.Create(CultureInfo.InvariantCulture, $"{element} is outside its window, which is {width:0} by {height:0}")
        : string.Create(CultureInfo.InvariantCulture, $"That part is outside the window, which is {width:0} by {height:0}"));

    /// <summary>The refusal of what is asked of an element its window holds but shows in no window of its platform, as a
    /// sentence names it (<see cref="Words.Called"/>).</summary>
    public static Refusal NoWindow(string called) => new($"{called} is in no window");

    /// <summary>The refusal of what is asked of an element no window of the app holds any longer, the app having taken it out
    /// since its tree was read (a page made again), as a sentence names it (<see cref="Words.Called"/>).</summary>
    public static Refusal Gone(string called) => new($"{called} is no longer in the app: read its tree again");

    /// <summary>The longer side of a picture's part, in pixels, at no scale asked for.</summary>
    private const int LongestPicture = 1600;

    /// <summary>The pixels a window may take as it is drawn whole, before its picture's crop.</summary>
    private const double MostPicturePixels = 25_000_000;

    /// <summary>What a picture of a window keeps, in every framework: the part asked for, else the element's box
    /// (<paramref name="element"/>, <paramref name="called"/> as a sentence names it), within the window's client area of
    /// <paramref name="width"/> by <paramref name="height"/> units, refused where nothing of it is; and the scale it is drawn
    /// at, the one asked, else the window's <paramref name="scaling"/> but less where the part's longer side would pass 1600
    /// pixels, lowered where the whole window would pass 25 million, and kept from 0.05 to 8.</summary>
    public static (Box Area, double Scale) PictureOf(Request request, Box? element, string called, double width, double height, double scaling)
    {
        Box window = new(0, 0, width, height);
        if (Overlap(request.Area ?? element ?? window, window) is not { Width: >= 1, Height: >= 1 } area)
        {
            throw OutsideWindow(request.Area is null ? called : null, width, height);
        }
        double scale = request.Scale ?? Math.Min(scaling, LongestPicture / Math.Max(area.Width, area.Height));
        return (area, Math.Clamp(Math.Min(scale, Math.Sqrt(MostPicturePixels / Math.Max(1, width * height))), 0.05, 8));
    }

    /// <summary>A picture's part (<see cref="PictureOf"/>) in the pixels of its window drawn whole at <paramref name="scale"/>,
    /// <paramref name="drawnWidth"/> by <paramref name="drawnHeight"/>: every pixel the part touches, within the drawing.</summary>
    public static PicturePart PartOf(Box area, double scale, int drawnWidth, int drawnHeight)
    {
        int x = Math.Clamp((int)Math.Floor(area.X * scale), 0, drawnWidth - 1);
        int y = Math.Clamp((int)Math.Floor(area.Y * scale), 0, drawnHeight - 1);
        int right = Math.Clamp((int)Math.Ceiling((area.X + area.Width) * scale), x + 1, drawnWidth);
        int bottom = Math.Clamp((int)Math.Ceiling((area.Y + area.Height) * scale), y + 1, drawnHeight);
        return new PicturePart(x, y, right - x, bottom - y, scale);
    }

    /// <summary>The modifiers held, Primary as the system's command key (<see cref="HeldModifiers.Held"/>), in a framework's
    /// own flags for Control, Shift, Alt and Meta.</summary>
    public static TFlags Held<TFlags>(IReadOnlyList<Modifier>? modifiers, TFlags control, TFlags shift, TFlags alt, TFlags meta) where TFlags : struct, Enum
    {
        ulong held = 0;
        foreach (Modifier modifier in modifiers ?? [])
        {
            held |= Convert.ToUInt64(modifier.Held() switch
            {
                Modifier.Control => control,
                Modifier.Shift => shift,
                Modifier.Alt => alt,
                Modifier.Meta => meta,
                _ => throw new Refusal($"No modifier {modifier}"),
            }, CultureInfo.InvariantCulture);
        }
        return (TFlags)Enum.ToObject(typeof(TFlags), held);
    }

    /// <summary>A chord's key in a framework's own keys, by its name.</summary>
    public static TKey Key<TKey>(Chord chord, TKey none) where TKey : struct, Enum =>
        Enum.TryParse(chord.Key, ignoreCase: true, out TKey key) && !int.TryParse(chord.Key, out _) && !EqualityComparer<TKey>.Default.Equals(key, none)
            ? key
            : throw new Refusal($"No key '{chord.Key}'");
}

/// <summary>A picture's part in the pixels of its window drawn whole at its scale, from its top left
/// (<see cref="Serving.PartOf"/>).</summary>
internal readonly record struct PicturePart(int X, int Y, int Width, int Height, double Scale)
{
    /// <summary>The part as a picture's answer names it, in the window's units.</summary>
    public Box Area => new(X / Scale, Y / Scale, Width / Scale, Height / Scale);
}

/// <summary>The inspector's work on the app's UI thread that is the same in either framework: each request's answer, by
/// the framework's own parts, and a word to Passenger, once, as elements come and go. <typeparamref name="T"/> is what
/// the framework's tree is made of.</summary>
internal abstract class Inspecting<T>(Connection connection) where T : class
{
    /// <summary>How long the app's elements may come and go before Passenger is told its tree changed, once.</summary>
    private static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(300);

    private bool told;
    private bool stopped;

    /// <summary>Whether Passenger has asked for the tree since it was last told of a change, so it is told only once.</summary>
    private bool watched;

    public Reply Handle(Request request)
    {
        try
        {
            return request.Method switch
            {
                Wire.Tree => new Reply { Id = request.Id, Tree = Watched(request) },
                Wire.Windows => new Reply { Id = request.Id, Windows = Windows() },
                Wire.Details => Find(request.Element) is { } element
                    ? new Reply { Id = request.Id, Details = Guarded(element, DetailsOf(element)) }
                    : Gone(request),
                Wire.Pick => Done(request, () => Pick(request.On == true)),
                Wire.Highlight => Done(request, () => Outline(Find(request.Element))),
                Wire.Capture => Find(request.Element) is { } shown
                    ? new Reply { Id = request.Id, Picture = Capture(shown, request) }
                    : Gone(request),
                Wire.Input => new Reply { Id = request.Id, Done = Words.Whole(request.Whole == true, () => Do(request.Input ?? throw new Refusal("No input was given"))) },
                Wire.Watch => Done(request, () => Watch(request)),
                Wire.Values => new Reply { Id = request.Id, Values = ValuesOf(request) },
                Wire.Made => new Reply { Id = request.Id, Values = MadeAt(request.Xaml ?? throw new Refusal("No XAML file was named")) },
                Wire.Placed => PlacedIn(request.Xaml?.File ?? throw new Refusal("No XAML file was named"), request.Looks == true ? request.Scale ?? 1 : null)
                    is var (placed, drawn) ? new Reply { Id = request.Id, Placed = placed, Picture = drawn } : null,
                Wire.Says => new Reply { Id = request.Id, Says = Said(request.Elements ?? []) },
                Wire.Theme => Done(request, () => Dress(request.On, request.SystemDark == true, request.Language)),
                Wire.Show => new Reply { Id = request.Id, Shown = Show(request.Xaml?.File ?? throw new Refusal("No XAML file was named"), request.Choices ?? [], request.Pressed) },
                Wire.Overlays => new Reply { Id = request.Id, Windows = SetOverlays(request) },
                Wire.Reload => new Reply { Id = request.Id, Reloaded = Reload(request.Change ?? throw new Refusal("No XAML file was given")) },
                Wire.Designed => new Reply { Id = request.Id, Reloaded = Designed(request.Designed ?? throw new Refusal("No designer code was given")) },
                _ => new Reply { Id = request.Id, Error = $"The inspector does not know '{request.Method}'" },
            };
        }
        catch (Exception error)
        {
            return Serving.Failed(request, error);
        }
    }

    /// <summary>Passenger has gone: nothing of the inspector's is left in the app's windows.</summary>
    public void Stop()
    {
        stopped = true;
        Stopping();
    }

    /// <summary>The id Passenger knows an element by, the same for as long as it lives.</summary>
    public long IdOf(T element) => ElementIds<T>.Of(element);

    public T? Find(long? id) => ElementIds<T>.Find(id);

    /// <summary>The app's top levels and what each holds, with what an agent's look asks for.</summary>
    protected abstract AppTree Tree(Request request);

    /// <summary>The app's top levels as an agent lists them.</summary>
    protected abstract List<AppWindow> Windows();

    protected abstract ElementDetails DetailsOf(T element);

    /// <summary>The text an element shows, as an agent's tree carries it; null for none of its own.</summary>
    protected abstract string? TextOf(T element);

    /// <summary>Whether what an element's text says is a password's.</summary>
    protected abstract bool HidesText(T element);

    /// <summary>An element's details as they are given: a password's box with its text as the box shows it, however its
    /// framework lists it (<see cref="Words.Guarded"/>).</summary>
    private ElementDetails Guarded(T element, ElementDetails details) => !HidesText(element) ? details
        : details with { Properties = [.. details.Properties.Select(p => p with { Value = Words.Guarded(p.Name, p.Value) })] };

    /// <summary>The values an agent's look asked for of an element, given as its details are.</summary>
    protected Dictionary<string, string>? Guarded(T element, Dictionary<string, string>? values) =>
        values is null || !HidesText(element) ? values : values.ToDictionary(v => v.Key, v => Words.Guarded(v.Key, v.Value));

    /// <summary>Whether an element is known by the words in it where it has none of its own: a button, a list's item, a tab.</summary>
    protected abstract bool Captioned(T element);

    /// <summary>What an element holds, as the tree lists it.</summary>
    protected abstract IEnumerable<T> Held(T element);

    private Dictionary<long, string> Said(IReadOnlyList<long> elements)
    {
        Dictionary<long, string> said = [];
        foreach (long id in elements)
        {
            try
            {
                if (Find(id) is { } element && ElementTrees.Says(element, TextOf, HidesText, Captioned, Held) is { } says)
                {
                    said[id] = says;
                }
            }
            catch (Exception error)
            {
                // The app's own code, a content's words among it: the other rows' stand.
                InspectorTrace.Step($"the words of {id} could not be read: {error}");
            }
        }
        return said;
    }

    /// <summary>Select Element begun or ended.</summary>
    protected abstract void Pick(bool on);

    /// <summary>The outline over an element, or none.</summary>
    protected abstract void Outline(T? element);

    protected abstract Picture Capture(T element, Request request);

    protected abstract InputDone Do(InputAction input);

    /// <summary>A property breakpoint's watch begun, again with its hit count when it was on.</summary>
    protected abstract void Watch(int breakpoint, T element, string property, string? hitCondition);

    protected abstract void Unwatch(int breakpoint);

    /// <summary>A XAML file's bindings with their values; refused by a framework that reads none.</summary>
    protected abstract XamlValues ValuesOf(Request request);

    /// <summary>The element made at each place of a XAML file asked of, by its id, no bindings read: of several made there,
    /// the one nearest the element chosen, else the first; a place the app made nothing at is left out.</summary>
    protected abstract XamlValues MadeAt(XamlRead read);

    /// <summary>Where each shown element made from a XAML file of this name is, in the newest window that shows any;
    /// refused by a framework whose previewer says it itself. With <paramref name="looks"/>, how each is drawn too, and that
    /// window's picture at so many pixels a unit, of the same moment as the places.</summary>
    protected virtual (List<PlacedBox> Placed, Picture? Drawn) PlacedIn(string file, double? looks) => throw new Refusal("This app's inspector does not place its XAML's elements");

    /// <summary>The previewed app drawn dark or light from now, or for null in the theme it asks for itself, the system's
    /// where it asks for none, and in <paramref name="language"/>, or null for its own; refused by a framework whose previewer is
    /// told it itself.</summary>
    protected virtual void Dress(bool? dark, bool systemDark, string? language) => throw new Refusal("This app's inspector sets no theme");

    /// <summary>The parts of the previewed page chosen, and pressed on, shown from now (<see cref="PreviewSwitches"/>); refused by a
    /// framework whose previewer is told it itself.</summary>
    protected virtual PreviewShown Show(string file, IReadOnlyList<PreviewChoice> choices, PreviewPoint? pressed) => throw new Refusal("This app's inspector shows no part of a page");

    /// <summary>The renderer debug overlays asked for set, and the windows as they are then; refused by a framework with none.</summary>
    protected abstract List<AppWindow> SetOverlays(Request request);

    /// <summary>A XAML file's text applied to what the app made from it, or why it could not be.</summary>
    protected abstract XamlReloaded Reload(XamlChange change);

    /// <summary>A Windows Forms form's designer code run in its open forms; refused by a framework of no such code.</summary>
    protected virtual XamlReloaded Designed(DesignedChange change) => throw new Refusal("This app's inspector runs no Windows Forms designer code");

    /// <summary>Whether an element is one the tree leaves out (the inspector's own), whose coming is no change in the app.</summary>
    protected abstract bool LeftOut(T element);

    /// <summary>Runs once on the app's UI thread after a while.</summary>
    protected abstract void Later(TimeSpan delay, Action action);

    /// <summary>What the framework's inspector ends of its own.</summary>
    protected abstract void Stopping();

    /// <summary>An element came or went: Passenger, if it has the tree, hears once that it changed, a moment after the last.</summary>
    protected void Changed(object? sender)
    {
        if (stopped || (sender is T element && LeftOut(element)) || !watched || told)
        {
            return;
        }
        told = true;
        Later(Settled, () =>
        {
            watched = false;
            if (!stopped)
            {
                connection.Send(new Reply { Event = Wire.TreeChanged });
            }
        });
    }

    /// <summary>The tree asked for, watched from now; with an agent's look, also what each type it names derives from.</summary>
    private AppTree Watched(Request request)
    {
        watched = true;
        told = false;
        AppTree tree = Words.Whole(request.Whole == true, () => Tree(request));
        return request.Layout == true
            ? tree with { Bases = Words.BasesOf(AppTree.Walk(tree.Roots).Select(walked => Find(walked.Element.Id)?.GetType()).OfType<Type>()) }
            : tree;
    }

    /// <summary>A property breakpoint's watch begun (again, with its hit count) or ended.</summary>
    private void Watch(Request request)
    {
        int breakpoint = request.Breakpoint ?? throw new Refusal("No property breakpoint was named");
        if (request.On == false)
        {
            Unwatch(breakpoint);
            return;
        }
        T element = Find(request.Element) ?? throw new Refusal(Words.ElementGone);
        Watch(breakpoint, element, request.Property ?? throw new Refusal("No property was named"), request.HitCondition);
    }

    private static Reply Gone(Request request) => new() { Id = request.Id, Error = Words.ElementGone };

    private static Reply Done(Request request, Action action)
    {
        action();
        return new Reply { Id = request.Id };
    }
}

/// <summary>An agent's input to the app, the part that is the same in either framework: the element or window it names,
/// refused once gone, and where the pointer aims there (<see cref="At"/>). <typeparamref name="T"/> is what the framework's
/// tree is made of, <typeparamref name="TTop"/> its top levels.</summary>
internal abstract class Driving<T, TTop> where T : class where TTop : class, T
{
    public InputDone Do(InputAction action)
    {
        T? element = action.Element is long id ? Find(id) ?? throw new Refusal(Words.ElementGone) : null;
        TTop top = element is not null
            ? TopOf(element) ?? throw Serving.Gone(Called(element))
            : action.Window is long window && Find(window) is { } named && OpenTop(named) is { } open ? open
            : throw new Refusal(action.Window is null ? "Name an element or a window" : "That window is no longer open");
        Ready(top);
        // The window's own element names its point and takes its keys as any other does.
        T? target = element == top && action.X is not null ? null : element;
        return action.Kind switch
        {
            InputKinds.Click when action.Count == 0 => Rest(top, target, action),
            InputKinds.Click => ChosenWithoutAim(top, target, action) ?? Click(top, target, action),
            InputKinds.Scroll => Scroll(top, target, action),
            InputKinds.Type => Type(top, element, action),
            InputKinds.Key => Keys(top, element, action),
            _ => throw new Refusal($"The inspector knows no input '{action.Kind}'"),
        };
    }

    /// <summary>Why an element the framework does not show is not acted on, in its own words.</summary>
    protected abstract string Hidden { get; }

    /// <summary>A click on an element chosen rather than pointed at, wherever it is shown, before any aim refuses one out of
    /// view (an open drop-down's item, which only as many items as the screen it opens on has room for may show); null for
    /// every other, aimed as <see cref="At"/> aims it. None by default.</summary>
    protected virtual InputDone? ChosenWithoutAim(TTop top, T? element, InputAction action) => null;

    protected abstract T? Find(long id);

    /// <summary>The element as one of the app's open top levels, or null when it is none.</summary>
    protected abstract TTop? OpenTop(T element);

    /// <summary>The top level an element is in, the element itself when it is one; null when it is in none.</summary>
    protected abstract TTop? TopOf(T element);

    /// <summary>Refuses input into a top level that cannot take it now; nothing by default.</summary>
    protected virtual void Ready(TTop top)
    {
    }

    protected abstract InputDone Click(TTop top, T? element, InputAction action);

    /// <summary>The pointer moved to a place and left there, as a person rests it for a tip, on a disabled control too, whose
    /// tip says why it is; refused by a framework that reads the real pointer, which stays the person's.</summary>
    protected virtual InputDone Rest(TTop top, T? element, InputAction action) =>
        throw new Refusal("The pointer rests for an agent in an Avalonia app or a game alone: this app's framework reads the real one, which stays the person's");

    protected abstract InputDone Scroll(TTop top, T? element, InputAction action);

    protected abstract InputDone Type(TTop top, T? element, InputAction action);

    protected abstract InputDone Keys(TTop top, T? element, InputAction action);

    /// <summary>A top level's client area in its units, from its top left.</summary>
    protected abstract Box Client(TTop top);

    protected abstract bool IsShown(T element);

    protected abstract bool IsEnabled(T element);

    /// <summary>An element's box in its top level's units; null when it is in none.</summary>
    protected abstract Box? BoxIn(T element, TTop top);

    /// <summary>The element its framework's tree holds an element in, or null at its root.</summary>
    protected abstract T? Parent(T element);

    /// <summary>Whether an element clips what it holds to its box.</summary>
    protected abstract bool Clips(T element);

    /// <summary>The scroll viewer at or around an element, if any.</summary>
    protected abstract T? ScrollerAround(T element);

    /// <summary>What a person's pointer at a point in a top level would be over.</summary>
    protected abstract T? Hit(TTop top, double x, double y);

    /// <summary>Whether an element is another or inside it.</summary>
    protected abstract bool Within(T element, T ancestor);

    /// <summary>An element as a sentence names it (<see cref="Words.Called"/>).</summary>
    protected abstract string Called(T element);

    /// <summary>An element as an agent's answer names it (<see cref="Words.Named"/>).</summary>
    protected abstract string Named(T element);

    protected Refusal NoWindow(T element) => Serving.NoWindow(Called(element));

    /// <summary>Where the pointer acts: the point asked for in the window, or an element's centre (of the part of it its
    /// window and clipping ancestors show), or a point in the element from its top left. An element hidden, disabled, out
    /// of view or covered by another is refused, saying which, rather than acting on whatever is there; one disabled is not
    /// where <paramref name="disabled"/> lets it be.</summary>
    protected (double X, double Y) At(TTop top, T? element, InputAction action, string doing, bool disabled = false)
    {
        Box window = Client(top);
        if (element is null)
        {
            if (action.X is not double x || action.Y is not double y)
            {
                throw new Refusal("Name an element, or a point (x and y) in the window");
            }
            return Contains(window, x, y) ? (x, y) : throw new Refusal($"{Words.Spot(x, y)} is outside the window, which is {Words.Box(window)}");
        }
        string name = Called(element);
        if (!IsShown(element))
        {
            throw new Refusal($"{name} is not shown ({Hidden})");
        }
        if (!disabled && !IsEnabled(element))
        {
            throw new Refusal($"{name} is disabled: a {doing} would not reach it");
        }
        Box box = BoxIn(element, top) ?? throw NoWindow(element);
        Box? seen = Serving.Overlap(box, window);
        T? clipper = null;
        for (T? at = Parent(element); at is not null && at != top; at = Parent(at))
        {
            if (Clips(at) && BoxIn(at, top) is { } clip)
            {
                seen = seen is null ? null : Serving.Overlap(seen, clip);
                if (seen is null)
                {
                    clipper ??= at;
                }
            }
        }
        if (seen is null)
        {
            throw new Refusal(clipper is not null && ScrollerAround(clipper) is { } scroller
                ? $"{name} is scrolled out of view inside {Called(scroller)}: scroll it to bring it into view"
                : $"{name} is out of view ({Words.Box(box)} in a window {Words.Box(window)})");
        }
        (double X, double Y) aim = action.X is double ox && action.Y is double oy ? (box.X + ox, box.Y + oy) : (seen.X + (seen.Width / 2), seen.Y + (seen.Height / 2));
        if (!Contains(seen, aim.X, aim.Y))
        {
            throw new Refusal($"{Words.Spot(aim.X, aim.Y)} is outside the part of {name} shown ({Words.Box(seen)})");
        }
        if (Hit(top, aim.X, aim.Y) is { } hit && !Within(hit, element) && !Within(element, hit))
        {
            throw new Refusal($"{name} is covered at {Words.Spot(aim.X, aim.Y)} by {Named(hit)}, which would take the {doing}");
        }
        return aim;
    }

    /// <summary>What took pointer input aimed at an element: the element when the hit is it or inside it, else what was hit
    /// (an ancestor, the element taking no input where it was aimed).</summary>
    protected T? Took(T? element, T? hit) => element is not null && hit is not null && Within(hit, element) ? element : hit;

    /// <summary>Whether a box holds a point, its edges included.</summary>
    private static bool Contains(Box box, double x, double y) => x >= box.X && x <= box.X + box.Width && y >= box.Y && y <= box.Y + box.Height;

}

/// <summary>Select Element's end, the same in either framework: a click chooses the element under it (the app never sees
/// that click), Escape chooses nothing, and either ends the choosing with the outline left on what was chosen.</summary>
internal abstract class Picking<T>(Connection connection) where T : class
{
    /// <summary>The outline's fill, as alpha, red, green and blue: the inspector's own colours, since Passenger's theme tokens
    /// are not the app's.</summary>
    protected static readonly (byte A, byte R, byte G, byte B) OutlineFill = (0x40, 0x3D, 0x8B, 0xFF);

    /// <summary>The outline's edge, as alpha, red, green and blue.</summary>
    protected static readonly (byte A, byte R, byte G, byte B) OutlineEdge = (0xFF, 0x1E, 0x6F, 0xE8);

    /// <summary>Turns Select Element on, in every window the app has open, or off.</summary>
    public abstract void Choose(bool on);

    /// <summary>Outlines an element in its window, or takes the outline away.</summary>
    public abstract void Outline(T? element);

    /// <summary>The choosing ended on an element, or on none, and Passenger told which.</summary>
    protected void Picked(T? chosen)
    {
        Choose(false);
        Outline(chosen);
        connection.Send(chosen is null
            ? new Reply { Event = Wire.PickEnded }
            : new Reply { Event = Wire.Picked, Element = ElementIds<T>.Of(chosen) });
    }
}

/// <summary>Why the inspector will not do what it was asked (the element is disabled, covered, gone), in words an agent
/// reads as they are.</summary>
internal sealed class Refusal(string message) : Exception(message);

/// <summary>The ids Passenger knows the app's elements by, each the same for as long as the element lives: the Live Visual
/// Tree's, an agent's, and an Avalonia app's profiler frames', so an element named in one is the one in the others. The
/// app's UI thread's alone.</summary>
internal static class ElementIds<T> where T : class
{
    private static readonly ConditionalWeakTable<T, object> Ids = new();
    private static readonly Dictionary<long, WeakReference<T>> ById = [];
    private static long next;

    public static long Of(T element)
    {
        if (Ids.TryGetValue(element, out object? known))
        {
            return (long)known;
        }
        long id = ++next;
        Ids.Add(element, id);
        if (ById.Count > 4096 && ById.Count % 4096 == 0)
        {
            foreach (long dead in ById.Where(e => !e.Value.TryGetTarget(out _)).Select(e => e.Key).ToList())
            {
                ById.Remove(dead);
            }
        }
        ById[id] = new WeakReference<T>(element);
        return id;
    }

    public static T? Find(long? id) => id is long known && ById.TryGetValue(known, out WeakReference<T>? held) && held.TryGetTarget(out T? element) ? element : null;
}

/// <summary>A file the app's environment names (<see cref="Wire.TraceVariable"/>): the inspector adds each step of its start and
/// what it answers to it, for an inspector that never says hello or answers wrongly.</summary>
internal static class InspectorTrace
{
    private static readonly string? TraceFile = Environment.GetEnvironmentVariable(Wire.TraceVariable) is { Length: > 0 } file ? file : null;

    private static readonly object Tracer = new();

    /// <summary>Work the inspector starts and nothing awaits: its fault goes to the trace as it faults, never to the
    /// app's own handler of unobserved tasks once the task is collected.</summary>
    public static void Observe(Task work) =>
        _ = work.ContinueWith(static faulted => Step($"unawaited work failed: {faulted.Exception}"), CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    /// <summary>A step of the inspector's to the trace file, while <see cref="Wire.TraceVariable"/> names one.</summary>
    public static void Step(string step)
    {
        if (TraceFile is not { } file)
        {
            return;
        }
        try
        {
            lock (Tracer)
            {
                File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:HH:mm:ss.fff} [{Environment.ProcessId}/{Environment.CurrentManagedThreadId}] {step}{Environment.NewLine}"));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A trace that cannot be written is no failure of the app's.
        }
    }
}

/// <summary>The inspector's words, the same in either framework: a type and an element as the tree and a sentence name
/// them, a value as the window shows it, where a value came from as the details and a property breakpoint say it, text cut
/// to its longest, and a box or a point in a window's units as a refusal names it.</summary>
internal static class Words
{
    /// <summary>Why an element Passenger or an agent named is not acted on: it has gone from the app since.</summary>
    public const string ElementGone = "That element is no longer in the app";

    /// <summary>A property's value where it has none at all, not even its default (the framework's UnsetValue).</summary>
    public const string Unset = "(unset)";

    /// <summary>What a failed binding's report says of a control or a property it could not tell.</summary>
    public const string Unknown = "(unknown)";

    /// <summary>The longest a value's words run before they are cut.</summary>
    private const int LongestValue = 300;

    /// <summary>The longest text an element's line carries.</summary>
    private const int LongestShown = 200;

    /// <summary>The longest an element's text runs where a sentence names the element by it.</summary>
    private const int LongestInName = 40;

    /// <summary>A type as the tree names it: no namespace, no generic arity.</summary>
    public static string TypeName(Type type)
    {
        string name = type.Name;
        int tick = name.IndexOf('`', StringComparison.Ordinal);
        return tick < 0 ? name : name[..tick];
    }

    /// <summary>Each of the types given and those they derive from, as the tree names them, with the names of the types
    /// each derives from directly, object left out; two of one name give theirs together.</summary>
    public static Dictionary<string, IReadOnlyList<string>> BasesOf(IEnumerable<Type> types)
    {
        Dictionary<string, List<string>> bases = new(StringComparer.Ordinal);
        HashSet<Type> seen = [];
        foreach (Type type in types)
        {
            for (Type? at = type; at is { BaseType: { } parent } && parent != typeof(object) && seen.Add(at); at = parent)
            {
                List<string> derivedFrom = bases.TryGetValue(TypeName(at), out List<string>? known) ? known : bases[TypeName(at)] = [];
                if (!derivedFrom.Contains(TypeName(parent)))
                {
                    derivedFrom.Add(TypeName(parent));
                }
            }
        }
        return bases.ToDictionary(entry => entry.Key, entry => (IReadOnlyList<string>)entry.Value, StringComparer.Ordinal);
    }

    /// <summary>An element as a sentence names it: its type, then #name when it has one.</summary>
    public static string Describe(Type type, string? name) => name is { Length: > 0 } ? $"{TypeName(type)}#{name}" : TypeName(type);

    /// <summary>An element as a sentence names it, <paramref name="described"/>, then the text it shows when it is known by
    /// that (<paramref name="shows"/>, null for an element with a name).</summary>
    public static string Called(string described, string? shows) => shows is { Length: > 0 } ? $"{described} \"{Cut(shows, LongestInName)}\"" : described;

    /// <summary>An element as an agent's answer names it: as a sentence calls it, then the control whose template made it.</summary>
    public static string Named(string called, string? templatedParent) => templatedParent is null ? called : $"{called} in {templatedParent}'s template";

    /// <summary>Whether this thread reads texts whole (<see cref="Whole"/>).</summary>
    [ThreadStatic]
    private static bool whole;

    /// <summary>What <paramref name="read"/> reads, each text an element shows as long as <see cref="Element.LongestText"/>
    /// where <paramref name="asked"/>.</summary>
    public static T Whole<T>(bool asked, Func<T> read)
    {
        whole = asked;
        try
        {
            return read();
        }
        finally
        {
            whole = false;
        }
    }

    /// <summary>The text an element shows as its line carries it.</summary>
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Shows(string? text) => text is null ? null : Cut(text, whole ? Element.LongestText : LongestShown);

    /// <summary>Text as one line of words, its breaks and runs of spaces a space each; null where it says nothing.</summary>
    public static string? Line(string? text) => text is null || string.IsNullOrWhiteSpace(text) ? null : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A property as XAML and the window name it: its own name, one attached from another type its owner's first.</summary>
    public static string PropertyName(Type owner, string name, bool attached) => attached ? $"{TypeName(owner)}.{name}" : name;

    /// <summary>A thickness as XAML writes one, whatever the app's culture: "1.5,0,8,0".</summary>
    public static string Thickness(double left, double top, double right, double bottom) => string.Create(CultureInfo.InvariantCulture, $"{left},{top},{right},{bottom}");

    /// <summary>A value's words cut where they run past what a value is shown at.</summary>
    public static string CutValue(string text) => Cut(text, LongestValue);

    /// <summary>A value as the window shows it: text quoted, then the framework's own words for it (<paramref name="framed"/>,
    /// null when it has none), then its invariant text, else what it says it is.</summary>
    public static string Value(object? value, Func<object, string?> framed)
    {
        string text = value switch
        {
            null => ShownValues.None,
            string s => $"\"{s}\"",
            _ => framed(value) ?? (value is IFormattable formattable ? formattable.ToString(null, CultureInfo.InvariantCulture) : Described(value)),
        };
        return CutValue(text);
    }

    /// <summary>The values of the properties named that an element has (<paramref name="valueOf"/>, null for one it has
    /// not), as an agent's look asks for them; null when it has none of them.</summary>
    public static Dictionary<string, string>? Values(IReadOnlyList<string> names, Func<string, string?> valueOf)
    {
        Dictionary<string, string> values = [];
        foreach (string name in names)
        {
            if (valueOf(name) is { } value)
            {
                values[name] = value;
            }
        }
        return values.Count == 0 ? null : values;
    }

    /// <summary>Whether a CLR property is one the inspector reads: it has a getter and takes no index.</summary>
    public static bool Readable(PropertyInfo property) => property.GetMethod is not null && property.GetIndexParameters().Length == 0;

    /// <summary>The names of a type's public CLR properties the inspector reads, as a binding path can name them.</summary>
    public static IEnumerable<string> ReadableNames(Type type) => type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(Readable).Select(p => p.Name);

    /// <summary>An object's public CLR property by name as the inspector gives it (<paramref name="format"/>), or what its
    /// getter threw; null when it has no such property to read.</summary>
    public static string? Read(object owner, string name, Func<object?, string> format)
    {
        if (owner.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is not { } clr || !Readable(clr))
        {
            return null;
        }
        try
        {
            return format(clr.GetValue(owner));
        }
        catch (TargetInvocationException error)
        {
            return $"({error.InnerException?.GetType().Name ?? error.GetType().Name}: {error.InnerException?.Message})";
        }
    }

    /// <summary>What a property breakpoint says of a change and what set its value: "…, by an animation", "…, its local
    /// value"; the change alone where its source says nothing of what set it.</summary>
    public static InspectorSaid ChangedBy(InspectorSaid change, string source) => source switch
    {
        ValueSources.Local => InspectorSays.ChangedAs(change, InspectorSays.Giver(source)),
        ValueSources.Inherited => InspectorSays.ChangedAs(change, InspectorSays.ByInheritance),
        ValueSources.Current or ValueSources.Animation or ValueSources.Style or ValueSources.Theme or ValueSources.Template => InspectorSays.ChangedBy(change, InspectorSays.Giver(source)),
        _ => change,
    };

    /// <summary>What a property breakpoint says of a change a binding made, the binding as its XAML writes it.</summary>
    public static InspectorSaid ChangedByBinding(InspectorSaid change, string? binding) => InspectorSays.ChangedBy(change, InspectorSays.ItsBinding(binding ?? string.Empty));

    /// <summary>What a scroll viewer shows: its offset in its extent, and its viewport.</summary>
    public static string Scrolled(string viewer, double x, double y, double width, double height, double viewportWidth, double viewportHeight) =>
        string.Create(CultureInfo.InvariantCulture, $"{viewer} at {x:0.##},{y:0.##} of {width:0.##}x{height:0.##} (viewport {viewportWidth:0.##}x{viewportHeight:0.##})");

    /// <summary>A password's text as its box shows it, a dot for each character, wherever the inspector gives it.</summary>
    public static string Dots(string? text) => new('•', text?.Length ?? 0);

    /// <summary>The names a password's box may list its text under, in whichever framework.</summary>
    private static readonly string[] TypedIn = ["Text", "SelectedText", "PreeditText", "Password"];

    /// <summary>A shown value of a password's box: its text, by the property's name (Entry.Text too), as <see cref="Dots"/>
    /// between the quotes it shows in; any other as it is.</summary>
    public static string Guarded(string name, string shown)
    {
        if (shown == ShownValues.None || !TypedIn.Contains(name[(name.LastIndexOf('.') + 1)..]))
        {
            return shown;
        }
        string typed = Dots(ShownValues.Written(shown));
        return shown.Length == typed.Length ? typed : $"\"{typed}\"";
    }

    /// <summary>A box as the protocol carries it, to a hundredth of a unit.</summary>
    public static Box Boxed(double x, double y, double width, double height) => new(Math.Round(x, 2), Math.Round(y, 2), Math.Round(width, 2), Math.Round(height, 2));

    /// <summary>"10,20 300x40".</summary>
    public static string Box(Box box) => string.Create(CultureInfo.InvariantCulture, $"{box.X:0.##},{box.Y:0.##} {box.Width:0.##}x{box.Height:0.##}");

    /// <summary>"10,20".</summary>
    public static string Spot(double x, double y) => string.Create(CultureInfo.InvariantCulture, $"{x:0.##},{y:0.##}");

    /// <summary>Text no longer than <paramref name="longest"/>, its end cut to "...".</summary>
    private static string Cut(string text, int longest) => TextCuts.To(text, longest, "...");

    /// <summary>What an object says it is, or its type when it says nothing more (an object's ToString is its type's name).</summary>
    private static string Described(object value)
    {
        string? said;
        try
        {
            said = value.ToString();
        }
        catch (Exception error)
        {
            // The app's own code, whose failure is its value's description.
            InspectorTrace.Step($"{value.GetType()}'s ToString failed: {error}");
            return $"({error.GetType().Name} from its ToString)";
        }
        string full = value.GetType().FullName ?? string.Empty;
        return said is null || said == full ? TypeName(value.GetType()) : said;
    }
}
