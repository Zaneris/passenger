using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>An accessible object of the program's, asked through the interfaces Windows' readers ask by: IAccessible for what it is and does, and UI Automation's
/// (IRawElementProviderSimple and IRawElementProviderFragment) for its kind and for what is in it. What it throws is a number here (an HRESULT): a thing that
/// can't say something is told without it.</summary>
/// <param name="accessible">Its IAccessible.</param>
/// <param name="fragment">Its fragment; zero where it is none.</param>
/// <param name="simple">Its element; zero where it is none.</param>
internal sealed unsafe class Speaker(nint accessible, nint fragment, nint simple) : IDisposable
{
    private static readonly Guid Accessible = typeof(IWindowAccessible).GUID, Fragment = new("F7063DA8-8359-439C-9297-BBC5299A7D87"), Simple = new("D6DD68D1-86FD-4332-8666-9ABEDEA2D24C");

    /// <summary>Where each call stands in its interface's table.</summary>
    private const int ChildCount = 8, Child = 9, Name = 10, Value = 11, Description = 12, Role = 13, State = 14, Shortcut = 17, DefaultAction = 20, SelectIt = 21, DoIt = 25, PutValue = 27, Property = 5, Goes = 3, Bounds = 5, TakesKeys = 7;

    private const int KindAsked = 30003, HandleAsked = 30020, NextSibling = 1, FirstChild = 3;
    private const ushort Number = 3, Text = 8, Object = 9;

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
        // A password is told as one, and neither what it is nor how long.
        return new Said(key, kind != 0 ? kind : SaidKinds.Of(role), TextOf(Name) ?? string.Empty)
        {
            Value = (states & SaidStates.Protected) != 0 ? null : TextOf(Value), States = states, Place = Place().Offset(-screen.Left, -screen.Top), Help = TextOf(Description) ?? string.Empty, Keys = TextOf(Shortcut) ?? string.Empty,
            Does = TextOf(DefaultAction) ?? string.Empty,
        };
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
        while (next is not null)
        {
            Speaker? after = next.Gone(NextSibling);
            yield return next;
            next = after;
        }
    }

    public int Count
    {
        get
        {
            int count = 0;
            return ((delegate* unmanaged<nint, int*, int>)Call(accessible, ChildCount))(accessible, &count) == Results.Ok ? count : 0;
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
