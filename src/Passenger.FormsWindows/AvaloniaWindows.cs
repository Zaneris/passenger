using System.Collections.Concurrent;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Passenger.Win32;
using SkiaSharp;
using Screen = Avalonia.Platform.Screen;
using Style = Avalonia.Styling.Style;
using Rect = Passenger.Win32.Rect;
using Size = Passenger.Win32.Size;
using Window = Avalonia.Controls.Window;

namespace Passenger.FormsWindows;

/// <summary>The program's top windows as Avalonia's, all on the one thread that runs their loop. What the program asks is left for
/// that thread and what it hears is left for the program's: neither ever waits for the other.</summary>
internal sealed class AvaloniaWindows : WindowSystem
{
    private readonly Dictionary<nint, ShownForm> forms = [];
    private readonly ConcurrentDictionary<nint, Pixels> pictures = new();
    private volatile IReadOnlyList<ShownScreen> screens = [];
    private Window? asked;
    private StandardCursorType cursor = StandardCursorType.Arrow;

    /// <summary>The windows of the thread whose loop Avalonia already runs, in force from now on.</summary>
    public static AvaloniaWindows Take(bool hasPopups)
    {
        AvaloniaWindows system = new() { HasPopups = hasPopups };
        system.ReadScreens();
        It = system;
        ReaderWatch.It.Changed = system.ReaderChanged;
        MacFront.HearGrowing(window => system.Forms.FirstOrDefault(form => form.Window.TryGetPlatformHandle()?.Handle == window)?.Grows());
        return system;
    }

    public override IReadOnlyList<ShownScreen> Screens => screens;

    /// <summary>Whether the platform has windows for menus and tips, over the one they belong to; else each is one of its own.</summary>
    public bool HasPopups { get; init; }

    /// <summary>The system's windows there are, menus and tips aside; for the loop's own thread.</summary>
    public IEnumerable<Window> Windows => Forms.Select(form => form.Window);

    public IEnumerable<WindowForm> Forms => forms.Values.OfType<WindowForm>();

    /// <summary>The program's handles of the windows that are shown.</summary>
    public IEnumerable<nint> Handles => forms.Where(form => form.Value.IsShown).Select(form => form.Key);

    /// <summary>How many of the system's units of place there are to one of the program's: macOS counts in the program's own, X11 in
    /// pixels.</summary>
    public double PlaceScale { get; private set; } = 1;

    /// <summary>When the last of the program's windows in front stopped being so while it stood there; null while one is, or since it went by itself.</summary>
    private long? leftAt;

    /// <summary>How long none of the program's windows may be in front on the way from one to the next.</summary>
    private static readonly TimeSpan OnTheWay = TimeSpan.FromSeconds(1);

    /// <summary>Whether the person is at another program: a window that comes now takes no keys from them, as on Windows.</summary>
    public bool IsLeft => leftAt is { } at && Stopwatch.GetElapsedTime(at) > OnTheWay;

    public void Leaves() => leftAt = Stopwatch.GetTimestamp();

    public void Stays() => leftAt = null;

    /// <summary>Reads the screens there are, by a window never shown, and again whenever they change.</summary>
    private void ReadScreens()
    {
        if (asked is null)
        {
            asked = new Window();
            asked.Screens.Changed += (_, _) => ReadScreens();
        }
        Screen[] all = [.. asked.Screens.All.OrderByDescending(screen => screen.IsPrimary)];
        PlaceScale = OperatingSystem.IsMacOS() || all.Length == 0 ? 1 : all[0].Scaling;
        screens = [.. all.Select(screen => new ShownScreen(Units(screen.Bounds), Units(screen.WorkingArea), (float)(OperatingSystem.IsMacOS() ? asked.RenderScaling : screen.Scaling)))];

        Rect Units(PixelRect area) => new(Unit(area.X), Unit(area.Y), Unit(area.Right), Unit(area.Bottom));
        int Unit(int at) => (int)Math.Round(at / PlaceScale);
    }

    /// <summary>Read by the thread that asks: it needs none of the windows' own.</summary>
    public override (SKBitmap Pixels, float Scale)? Screened(Rect part)
    {
        SKRectI pixels = SKRectI.Round(new SKRect(At(part.Left), At(part.Top), At(part.Right), At(part.Bottom)));
        return ScreenPicture.Of(pixels) is { } picture ? (picture, (float)PlaceScale) : null;

        float At(int unit) => (float)(unit * PlaceScale);
    }

    private static void Do(Action call) => Dispatcher.UIThread.Post(call, DispatcherPriority.Send);

    /// <summary>The pages there are, for the windows' thread alone.</summary>
    private readonly List<WebPage> pages = [];

    public override string PagesFolder => SystemPage.Folder;

    public override ShownPage Page(IPageHeard heard)
    {
        WebPage page = new(window => (forms.GetValueOrDefault(window) as WindowForm)?.Over, heard);
        Do(() => pages.Add(page));
        return page;
    }

    private void With(nint window, Action<ShownForm> call) => Do(() =>
    {
        if (forms.TryGetValue(window, out ShownForm? form))
        {
            call(form);
        }
    });

    public override void Put(ShownWindow window)
    {
        Pixels pixels = pictures.GetOrAdd(window.Handle, _ => new Pixels());
        Do(() =>
        {
            if (forms.TryGetValue(window.Handle, out ShownForm? form) && window.IsShown && !form.IsShown && form.IsAlone != window.IsAlone)
            {
                // A menu is a window's own at one time and an icon's at another.
                form.End();
                form = null;
            }
            if (form is null)
            {
                forms[window.Handle] = form = Made(window, pixels);
                pages.RemoveAll(each => each.IsGone);
                pages.ForEach(each => each.Lie());
                if (ReaderWatch.It.IsThere)
                {
                    Heard.ReaderCame(window.Handle);
                }
            }
            form.Put(window);
        });
    }

    /// <summary>A window's own form: a menu's or a tip's over the window it belongs to, any other a window of the system's.</summary>
    private ShownForm Made(ShownWindow window, Pixels pixels)
    {
        ShownForm? holder = forms.GetValueOrDefault(window.Owner) ?? forms.Values.FirstOrDefault(form => form is WindowForm { IsActive: true }) ?? forms.Values.FirstOrDefault(form => form is WindowForm);
        while (holder is PopupForm popup)
        {
            holder = popup.Holder;
        }
        ShownForm made = HasPopups && window.IsQuiet && !window.IsAlone && window.Frame == ShownFrame.None && holder is WindowForm held ? new PopupForm(this, window, pixels, held) : new WindowForm(this, window, pixels, forms.GetValueOrDefault(window.Owner) as WindowForm);
        made.Face.Cursor = new Cursor(cursor);
        return made;
    }

    public override void Limit(nint window, Size least, Size most) => With(window, form => form.Limit(least, most));

    public override void Front(nint window) => With(window, form => form.Front());

    public override void LookAgain(nint window, TimeSpan after) => Do(() => DispatcherTimer.RunOnce(() => With(window, form =>
    {
        if (form is WindowForm { IsActive: true } && !Forms.Any(other => other != form && other.IsActive))
        {
            Heard.Activated(window, true);
        }
    }), after));

    public override void Call(nint window, bool does) => With(window, form => form.Call(does));

    public override void TakeAlong(nint window, int edge) => With(window, form => form.TakeAlong(edge));

    /// <summary>What takes the place of the platform's panels for files, as a test does that shows none: said before the windows are served,
    /// which on macOS begins later.</summary>
    public static Action<FilesAsked, Action<FilesChosen>>? Panels { get; set; }

    public override void LeftOver(int key) => Do(() =>
    {
        if (key == MacQuit.Quits)
        {
            Quitting.Quit();
        }
        else
        {
            MacQuit.Hide();
        }
    });

    /// <summary>What makes the system's sound; nothing where nobody sees the program.</summary>
    public static Action? Beeps { get; set; }

    public override void Beep() => Do(() => Beeps?.Invoke());

    /// <summary>What shows icons in the notification area; none where nobody sees the program.</summary>
    public static TrayIcons? Icons { get; set; }

    public override bool ShowsIcons => Icons is { IsThere: true };

    public override void PutIcon(ShownIcon icon) => Do(() => Icons?.Put(icon));

    public override void EndIcon(IconKey icon) => Do(() => Icons?.End(icon));

    public override void Note(ShownNote note) => Do(() => Icons?.Note(note));

    public override void Ask(FilesAsked asked, Action<FilesChosen> answered) => Do(() =>
    {
        if (Panels is { } instead)
        {
            instead(asked, answered);
            return;
        }
        FilePanels.Ask((forms.GetValueOrDefault(asked.Owner) as WindowForm)?.Window ?? this.asked!, asked, answered);
    });

    public override void Icon(nint window, SKBitmap? icon)
    {
        byte[]? png = icon?.Encode(SKEncodedImageFormat.Png, 100)?.ToArray();
        With(window, form => form.Icon(png));
    }

    public override void Draw(nint window, SKBitmap pixels, SKRectI part, SKRectI changed, float scale)
    {
        if (!pictures.TryGetValue(window, out Pixels? picture))
        {
            return;
        }
        if (OperatingSystem.IsLinux() && pixels.AlphaType == SKAlphaType.Premul)
        {
            WindowCut.Part[] seen = WindowCut.Of(pixels, part);
            With(window, form => (form as WindowForm)?.Cut(seen, scale));
        }
        if (changed != part && picture.Patch(pixels, part, changed))
        {
            With(window, form => form.Face.Patched());
        }
        else if (picture.Take(pixels, part, scale))
        {
            With(window, form => form.Face.Shows());
        }
    }

    /// <summary>The menus and lists open over a window.</summary>
    public IEnumerable<Face> Over(WindowForm window) => forms.Values.OfType<PopupForm>().Where(popup => popup.Holder == window && popup.IsShown).Select(popup => popup.Face);

    /// <summary>A reader came, or the last has gone: each window's program is told, on the windows' own thread.</summary>
    private void ReaderChanged(bool isThere)
    {
        foreach ((nint window, ShownForm form) in forms)
        {
            if (isThere)
            {
                Heard.ReaderCame(window);
                continue;
            }
            Heard.ReaderWent(window);
            form.Face.Forgets();
        }
    }

    /// <summary>What comes after the reader has gone was on its way before that.</summary>
    public override void Said(nint window, Said said) => With(window, form =>
    {
        if (ReaderWatch.It.IsThere)
        {
            form.Face.Says(said);
            (form as WindowForm ?? (form as PopupForm)?.Holder)?.ThingsChanged();
        }
    });

    /// <summary>What has the keys in a menu or a list open over a window, that window has for it.</summary>
    public override void SaidKeys(nint window, SaidKey key) => With(window, form =>
    {
        foreach (ShownForm each in forms.Values)
        {
            each.Face.Peer.SaidKeys(each == form ? key : null);
        }
        // One that opens has them once the system has given it the front, and says so itself then.
        WindowForm? front = form is WindowForm { IsQuiet: false } itself ? itself : (form as PopupForm)?.Holder ?? forms.Values.OfType<WindowForm>().LastOrDefault(each => each.IsActive);
        front?.KeysWent(front == form ? null : form.Face.Peer.Keys);
    });

    public override void Announce(nint window, string words, bool isUrgent) => With(window, form => form.Face.Peer.Announce(words, isUrgent));

    public override void PutClip(Clipped? given) => Do(() => clipboard.Put(ClipboardOwner, given));

    public override (bool IsOurs, Clipped? Now) Clip(bool textAlone)
    {
        ClipRead read = new();
        Do(() => clipboard.Read(ClipboardOwner, read, textAlone));
        return read.Wait();
    }

    /// <summary>The system's clipboard, which any window of the program's leads to.</summary>
    private readonly SystemClipboard clipboard = new();

    private TopLevel? ClipboardOwner => forms.Values.OfType<WindowForm>().FirstOrDefault()?.Window ?? asked;

    public override void Caret(nint window, Win32.Rect? place) => With(window, form => form.Face.TypesAt(place));

    /// <summary>What tells of keys wherever the person is; made and asked on the windows' thread alone.</summary>
    private SystemKeys? keys;

    public override KeyTaken TakeKey(int number, int key, HeldKeys held, bool withSystems)
    {
        KeyAnswer answer = new();
        Do(() => answer.Is((keys ??= SystemKeys.Made()).Take(number, key, held, withSystems)));
        return answer.Wait();
    }

    /// <summary>Done as it comes back, as on Windows: another program may ask for the key right after.</summary>
    public override void LetGoOfKey(int number)
    {
        KeyAnswer answer = new();
        Do(() =>
        {
            keys?.LetGo(number);
            answer.Is(KeyTaken.InFront);
        });
        answer.Wait();
    }

    public override DragWay? Drags() => OperatingSystem.IsLinux() ? XDrag.Begin() : null;

    public override bool LetsOut => OperatingSystem.IsMacOS();

    public override void DragOut(nint window, Clipped what, uint allowed, Action<uint> done) => Do(() =>
    {
        if (forms.TryGetValue(window, out ShownForm? form))
        {
            Unawaited.Observe(form.Face.DragAsync(what, allowed, done));
        }
        else
        {
            done(0);
        }
    });

    public override void Cursor(int? cursor) => Do(() =>
    {
        this.cursor = cursor is int number ? CursorOf(number) : StandardCursorType.None;
        foreach (ShownForm form in forms.Values)
        {
            form.Face.Cursor = new Cursor(this.cursor);
        }
    });

    private static StandardCursorType CursorOf(int number) => number switch
    {
        32513 => StandardCursorType.Ibeam, 32514 => StandardCursorType.Wait, 32515 => StandardCursorType.Cross, 32516 => StandardCursorType.UpArrow, 32642 => StandardCursorType.TopLeftCorner, 32643 => StandardCursorType.TopRightCorner,
        32644 => StandardCursorType.SizeWestEast, 32645 => StandardCursorType.SizeNorthSouth, 32646 => StandardCursorType.SizeAll, 32648 => StandardCursorType.No, 32649 => StandardCursorType.Hand, 32650 => StandardCursorType.AppStarting,
        32651 => StandardCursorType.Help, MovingCursor => StandardCursorType.DragMove, CopyingCursor => StandardCursorType.DragCopy, LinkingCursor => StandardCursorType.DragLink, _ => StandardCursorType.Arrow,
    };

    public override void End(nint window)
    {
        pictures.TryRemove(window, out _);
        Do(() =>
        {
            if (forms.Remove(window, out ShownForm? form))
            {
                form.End();
            }
        });
    }
}

/// <summary>The windows' application: no theme, a popup showing what is in it and nothing round it.</summary>
internal sealed class FormsApplication : Application
{
    /// <summary>A Mac's menu bar and its Dock call the app by this.</summary>
    public FormsApplication() => Name = Starting.Title;

    public override void Initialize()
    {
        if (OperatingSystem.IsMacOS())
        {
            // Avalonia takes it once, as it is set up.
            NativeMenu.SetMenu(this, MacQuit.Menu());
        }
        Styled();
    }

    private void Styled() => Styles.Add(new Style(root => root.OfType<PopupRoot>())
    {
        Setters = { new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<PopupRoot>((root, _) => new ContentPresenter { [~ContentPresenter.ContentProperty] = root[~ContentControl.ContentProperty] })) },
    });
}
