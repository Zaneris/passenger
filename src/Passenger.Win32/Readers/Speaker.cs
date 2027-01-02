using System.Runtime.InteropServices;
using Passenger.WindowsForms;

namespace Passenger.Win32;

/// <summary>An accessible object of the program's, asked through the interfaces Windows' readers ask by: IAccessible for what it is and does, and UI Automation's
/// (IRawElementProviderSimple and IRawElementProviderFragment) for its kind and for what is in it. What it throws is a number here (an HRESULT): a thing that
/// can't say something is told without it.</summary>
/// <param name="accessible">Its IAccessible.</param>
/// <param name="fragment">Its fragment; zero where it is none.</param>
/// <param name="simple">Its element; zero where it is none.</param>
internal sealed unsafe class Speaker(nint accessible, nint fragment, nint simple) : IDisposable
{
    private static readonly Guid Accessible = typeof(IWindowAccessible).GUID, Fragment = new("F7063DA8-8359-439C-9297-BBC5299A7D87"), GridItem = new("D02541F1-FB81-4D64-AE32-F520F8A6DBD1"), Toggled = new("56D00BD0-C4F4-433C-A836-1A52A57E0892"), Simple = new("D6DD68D1-86FD-4332-8666-9ABEDEA2D24C");

    /// <summary>Where each call stands in its interface's table.</summary>
    private const int ChildCount = 8, Child = 9, NameOf = 10, Value = 11, Description = 12, Role = 13, State = 14, Shortcut = 17, DefaultAction = 20, SelectIt = 21, HitTest = 24, DoIt = 25, Row = 3, Pattern = 4, Toggles = 3, ToggleState = 4, PutValue = 27, Property = 5, Goes = 3, Bounds = 5, TakesKeys = 7;

    private const int KindAsked = 30003, KeysAsked = 30006, HandleAsked = 30020, HasKeysAsked = 30008, ToggleWay = 10015, LiveAsked = 30135, NextSibling = 1, FirstChild = 3;
    private const ushort Number = 3, Text = 8, Object = 9, Truth = 11;

    private static IWindowAccessible.Which Itself => new() { Kind = Number };

    /// <summary>One held by a pointer to any of its interfaces, which is let go of; null for none, or one that says nothing of itself.</summary>
    public static Speaker? Of(nint given)
    {
        if (given == 0)
        {
            return null;
        }
        nint accessible = As(given, Accessible);
        Speaker? made = accessible == 0 ? null : new Speaker(accessible, As(given, Fragment), As(given, Simple));
        Marshal.Release(given);
        return made;
    }

    private static nint As(nint given, Guid face) => Marshal.QueryInterface(given, in face, out nint found) == Results.Ok ? found : 0;

    private static void* Call(nint on, int which) => (*(void***)on)[which];

    /// <summary>One read whole, with nothing in it.</summary>
    public Said Read(SaidKey key, Rect screen)
    {
        int role = NumberOf(Role), kind = Asked(KindAsked);
        SaidStates states = (SaidStates)NumberOf(State);
        bool ticks = false;
        if (kind is SaidKinds.ListItem or SaidKinds.TreeItem or SaidKinds.DataItem || (kind == SaidKinds.CheckBox && key.Way.Length > 0))
        {
            // A row not chosen says by the older way what its whole list does, that it has the keys.
            states = HasKeys() is { } has ? (states & ~SaidStates.Focused) | (has ? SaidStates.Focused : 0) : states;
            nint toggled = Toggle();
            if (toggled != 0)
            {
                int state = 0;
                ticks = ((delegate* unmanaged<nint, int*, int>)Call(toggled, ToggleState))(toggled, &state) == Results.Ok;
                states = (states & ~(SaidStates.Checked | SaidStates.Mixed)) | (state == 1 ? SaidStates.Checked : state == 2 ? SaidStates.Mixed : 0);
                Marshal.Release(toggled);
            }
        }
        // A password is told as one, and neither what it is nor how long.
        return new Said(key, kind != 0 ? kind : SaidKinds.Of(role), TextOf(NameOf) ?? string.Empty)
        {
            Value = (states & SaidStates.Protected) != 0 ? null : TextOf(Value), States = states, Place = Place().Offset(-screen.Left, -screen.Top), Help = TextOf(Description) ?? string.Empty, Keys = KeysOf(),
            Does = TextOf(DefaultAction) ?? string.Empty, Ticks = ticks,
        };
    }

    /// <summary>The keys that do it wherever a person is in the program, as a menu's item shows them; else those that lead to it by its underlined letter, which a Mac has none for, as Option
    /// with a letter types a sign there.</summary>
    private string KeysOf()
    {
        IWindowAccessible.Which answer = default;
        string? keys = null;
        if (simple != 0 && ((delegate* unmanaged<nint, int, IWindowAccessible.Which*, int>)Call(simple, Property))(simple, KeysAsked, &answer) == Results.Ok)
        {
            keys = answer.Kind == Text && answer.Value != 0 ? Marshal.PtrToStringBSTR((nint)answer.Value) : null;
            Taken(&answer);
        }
        return keys is { Length: > 0 } ? keys : KeySigns.AreShown ? string.Empty : TextOf(Shortcut) ?? string.Empty;
    }

    /// <summary>Whether it has the keys, as UI Automation has it; null where it doesn't say.</summary>
    private bool? HasKeys()
    {
        IWindowAccessible.Which answer = default;
        if (simple == 0 || ((delegate* unmanaged<nint, int, IWindowAccessible.Which*, int>)Call(simple, Property))(simple, HasKeysAsked, &answer) != Results.Ok)
        {
            return null;
        }
        if (answer.Kind == Truth)
        {
            return (short)answer.Value != 0;
        }
        Taken(&answer);
        return null;
    }

    /// <summary>What ticks it, held; 0 for one that can't be.</summary>
    private nint Toggle()
    {
        nint found = 0;
        if (simple == 0 || ((delegate* unmanaged<nint, int, nint*, int>)Call(simple, Pattern))(simple, ToggleWay, &found) != Results.Ok || found == 0)
        {
            return 0;
        }
        nint toggled = As(found, Toggled);
        Marshal.Release(found);
        return toggled;
    }

    /// <summary>Ticks it, or takes its tick away; whether it could.</summary>
    public bool Tick()
    {
        nint toggled = Toggle();
        if (toggled == 0)
        {
            return false;
        }
        bool done = ((delegate* unmanaged<nint, int>)Call(toggled, Toggles))(toggled) == Results.Ok;
        Marshal.Release(toggled);
        return done;
    }

    /// <summary>What it is, by UI Automation's number; 0 where it doesn't say.</summary>
    public int Kind => Asked(KindAsked);

    public string? Name => TextOf(NameOf);

    /// <summary>Whether what it says as it changes is to be said at once.</summary>
    public bool IsUrgent
    {
        get
        {
            const int Assertive = 2;
            return Asked(LiveAsked) == Assertive;
        }
    }

    /// <summary>In a grid: which of its rows, from 0, has a cell at a point of the screen; null where none has.</summary>
    public int? RowAt(int x, int y)
    {
        IWindowAccessible.Which found = default;
        if (((delegate* unmanaged<nint, int, int, IWindowAccessible.Which*, int>)Call(accessible, HitTest))(accessible, x, y, &found) != Results.Ok || found.Kind != Object || found.Value == 0)
        {
            return null;
        }
        nint cell = As((nint)found.Value, GridItem);
        Marshal.Release((nint)found.Value);
        int row = -1;
        if (cell != 0)
        {
            ((delegate* unmanaged<nint, int*, int>)Call(cell, Row))(cell, &row);
            Marshal.Release(cell);
        }
        return row < 0 ? null : row;
    }

    /// <summary>The window it is, where it is one of its own; 0 for a part of one.</summary>
    public nint Window => Asked(HandleAsked);

    /// <summary>What is in it, one after another as UI Automation walks it; by number where it can't be walked, as an app's own objects often can't.</summary>
    public IEnumerable<Speaker> Inside()
    {
        Speaker? next = Gone(FirstChild);
        if (next is null)
        {
            for (int i = 1; i <= Count; i++)
            {
                if (ChildAt(i) is { } child)
                {
                    yield return child;
                }
            }
            yield break;
        }
        // The next is asked for before one is given away, and is nobody's where the walk ends there.
        Speaker? after = null;
        try
        {
            while (next is not null)
            {
                after = next.Gone(NextSibling);
                yield return next;
                (next, after) = (after, null);
            }
        }
        finally
        {
            after?.Dispose();
        }
    }

    public int Count
    {
        get
        {
            int count = 0;
            // A reader finds the windows in a window by itself (ScreenReader), and would hear of each twice.
            WindowAccessible.TellsWindows = false;
            bool came = ((delegate* unmanaged<nint, int*, int>)Call(accessible, ChildCount))(accessible, &count) == Results.Ok;
            WindowAccessible.TellsWindows = true;
            return came ? count : 0;
        }
    }

    /// <summary>One of what is in it by its number, from 1; null for one that is no object of its own.</summary>
    public Speaker? ChildAt(int number)
    {
        nint found = 0;
        IWindowAccessible.Which which = Itself;
        which.Value = number;
        return ((delegate* unmanaged<nint, IWindowAccessible.Which, nint*, int>)Call(accessible, Child))(accessible, which, &found) == Results.Ok ? Of(found) : null;
    }

    private Speaker? Gone(int way)
    {
        nint found = 0;
        return fragment != 0 && ((delegate* unmanaged<nint, int, nint*, int>)Call(fragment, Goes))(fragment, way, &found) == Results.Ok ? Of(found) : null;
    }

    /// <summary>Does what it does when pressed; whether it could.</summary>
    public bool Do() => ((delegate* unmanaged<nint, IWindowAccessible.Which, int>)Call(accessible, DoIt))(accessible, Itself) == Results.Ok;

    /// <summary>Takes the keys, and is chosen in its list where asked (SELFLAG_).</summary>
    public bool Take(int how)
    {
        return (fragment != 0 && ((delegate* unmanaged<nint, int>)Call(fragment, TakesKeys))(fragment) == Results.Ok)
            | ((delegate* unmanaged<nint, int, IWindowAccessible.Which, int>)Call(accessible, SelectIt))(accessible, how, Itself) == Results.Ok;
    }

    public bool Put(string value)
    {
        nint text = Marshal.StringToBSTR(value);
        int done = ((delegate* unmanaged<nint, IWindowAccessible.Which, nint, int>)Call(accessible, PutValue))(accessible, Itself, text);
        Marshal.FreeBSTR(text);
        return done == Results.Ok;
    }

    private string? TextOf(int call)
    {
        nint text = 0;
        if (((delegate* unmanaged<nint, IWindowAccessible.Which, nint*, int>)Call(accessible, call))(accessible, Itself, &text) != Results.Ok || text == 0)
        {
            return null;
        }
        string read = Marshal.PtrToStringBSTR(text);
        Marshal.FreeBSTR(text);
        return read;
    }

    private int NumberOf(int call)
    {
        IWindowAccessible.Which answer = default;
        return ((delegate* unmanaged<nint, IWindowAccessible.Which, IWindowAccessible.Which*, int>)Call(accessible, call))(accessible, Itself, &answer) == Results.Ok ? Taken(&answer) : 0;
    }

    private int Asked(int property)
    {
        IWindowAccessible.Which answer = default;
        return simple != 0 && ((delegate* unmanaged<nint, int, IWindowAccessible.Which*, int>)Call(simple, Property))(simple, property, &answer) == Results.Ok ? Taken(&answer) : 0;
    }

    /// <summary>The number answered; what else came in its place is let go of.</summary>
    private static int Taken(IWindowAccessible.Which* answer)
    {
        if (answer->Kind is Text or Object)
        {
            ComCalls.PropVariantClear((ushort*)answer);
            return 0;
        }
        return answer->Kind == Number ? (int)answer->Value : 0;
    }

    private Rect Place()
    {
        double* place = stackalloc double[4];
        if (fragment == 0 || ((delegate* unmanaged<nint, double*, int>)Call(fragment, Bounds))(fragment, place) != Results.Ok)
        {
            return default;
        }
        (int left, int top) = ((int)place[0], (int)place[1]);
        return new Rect(left, top, left + (int)place[2], top + (int)place[3]);
    }

    public void Dispose()
    {
        foreach (nint held in new[] { accessible, fragment, simple })
        {
            if (held != 0)
            {
                Marshal.Release(held);
            }
        }
    }
}
