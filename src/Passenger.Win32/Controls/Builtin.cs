using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>The window classes the system gives, each a procedure that keeps a control of its own for each window of it.</summary>
internal static class Builtin
{
    /// <summary>A class told of double clicks (CS_DBLCLKS), and an edit box's, which draws on its holder's own context (CS_PARENTDC).</summary>
    private const uint DoubleClicks = 0x8, HoldersContext = 0x80;

    /// <summary>The class an app's windows inside its main one stand in, which is every program's (CS_GLOBALCLASS) and asks for no double clicks.</summary>
    private const string Mdi = "MDICLIENT";

    private const uint ForAll = 0x4000;

    private delegate nint WindowProcedure(nint window, uint message, nint w, nint l);

    /// <summary>The procedures, kept for as long as a window may call one.</summary>
    private static readonly List<WindowProcedure> Kept = [];

    private static readonly (string Class, Func<Window, SystemControl> Make)[] Controls =
    [
        ("Button", window => new PushButton(window)), ("Static", window => new StaticText(window)), ("ScrollBar", window => new ScrollBarControl(window)), ("Edit", window => new EditBox(window)),
        ("RICHEDIT50W", window => new RichBox(window)), ("RichEdit20W", window => new RichBox(window)), ("ListBox", window => new ListBox(window)), ("ComboLBox", window => new ListBox(window)),
        ("ComboBox", window => new ComboBox(window)), ("SysTabControl32", window => new TabStrip(window)), ("SysListView32", window => new ListView(window)), ("SysTreeView32", window => new TreeView(window)),
        ("msctls_progress32", window => new ProgressBar(window)), ("msctls_trackbar32", window => new TrackBar(window)), ("SysMonthCal32", window => new MonthView(window)), ("SysDateTimePick32", window => new DateBox(window)),
        ("SysHeader32", window => new ListHeadings(window)), ("tooltips_class32", window => new ToolTips(window)), ("msctls_updown32", window => new UpDown(window)), (Mdi, window => new MdiClient(window)), (DropWindow.ClassName, window => new DropWindow(window)), (Completing.ClassName, window => new DropWindow(window)), (DropWindow.OfMenu, window => new DropWindow(window)), (MenuRows.ClassName, window => new MenuRows(window)),
    ];

    public static IReadOnlyDictionary<string, WindowClass> Classes { get; } = Made();

    private static Dictionary<string, WindowClass> Made()
    {
        Dictionary<string, WindowClass> classes = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, Func<Window, SystemControl> make) in Controls)
        {
            Add(name, make);
        }
        foreach (string plain in new[] { "ToolbarWindow32", "ReBarWindow32", "msctls_statusbar32", "#32770" })
        {
            Add(plain, window => new PlainControl(window));
        }
        return classes;

        void Add(string name, Func<Window, SystemControl> make)
        {
            WindowProcedure procedure = (handle, message, w, l) => Take(make, handle, message, w, l);
            Kept.Add(procedure);
            classes[name] = new WindowClass(name, Marshal.GetFunctionPointerForDelegate(procedure), name == Mdi ? SystemColor.AppWorkspace + 1 : 0, name == Mdi ? ForAll : name == "Edit" ? DoubleClicks | HoldersContext : DoubleClicks, 0, 0, Desk.Atom()) { System = true };
        }
    }

    /// <summary>The control a window's own class keeps, whatever class its program made over it.</summary>
    public static T? Of<T>(Window? window) where T : SystemControl => window?.State as T;

    /// <summary>One of these controls made as a part of another, a child of its window.</summary>
    public static unsafe Window? Part(Window holder, string className, nint id, uint style, uint extended = 0)
    {
        fixed (char* name = className)
        {
            return WindowKeeper.Create(Classes[className], string.Empty, new Creating { Class = name, Style = Style.Child | Style.Visible | style, ExtendedStyle = extended, Parent = holder.Handle, Menu = id });
        }
    }

    private static nint Take(Func<Window, SystemControl> make, nint handle, uint message, nint w, nint l)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        try
        {
            return ((SystemControl)(window.State ??= make(window))).Take(message, w, l);
        }
        catch (Exception failure) when (!Failures.IsTheirs(failure))
        {
            Failures.Of($"{window.Class.Name} with message 0x{message:X}", failure);
            return 0;
        }
    }
}

/// <summary>A class that draws its holder's ground and says what it does not know.</summary>
internal sealed class PlainControl(Window window) : SystemControl(window)
{
    protected override bool TakesKeys => false;

    protected override nint? Answer(uint message, nint w, nint l) => null;

    protected override void Draw(DeviceContext context) => context.Fill(Client, Ground(context, Wm.ColorStatic, SystemColor.ButtonFace));
}
