using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>Tells who reads the screen what is in the program's windows. Nothing is read, made or kept until a reader asks (<see cref="Heard.ReaderCame"/>); from then on
/// each window is read again once something of it was drawn anew or the keys went elsewhere, as what changes in one is seen, and the whole handed to the
/// system, which tells what differs from before. Read on the window's own thread while it rests, so a busy program is waited for by nobody.</summary>
internal static class ScreenReader
{
    /// <summary>What a window is asked for (WM_GETOBJECT): its element, else its accessible object.</summary>
    private const nint ElementAsked = -25, ObjectAsked = -4;

    /// <summary>How long a window drawn on without a rest waits to be read again, in milliseconds, and how many times as long as reading it took.</summary>
    private const int Between = 60, TimesItsOwn = 4;

    /// <summary>How many of a list's rows are read, round those that show.</summary>
    private const int MostRows = 100;

    /// <summary>How many of what is in anything else, as a group of a list.</summary>
    private const int MostParts = 1000;

    private const int Deepest = 12;

    private static volatile bool listens;

    /// <summary>Whether somebody reads the screen, as Windows Forms asks before it tells of a change.</summary>
    public static bool Listens => listens;

    [ThreadStatic] private static HashSet<nint>? waiting;
    [ThreadStatic] private static bool reads;
    [ThreadStatic] private static long readAt;
    [ThreadStatic] private static double rests;
    [ThreadStatic] private static SaidKey? keys;

    /// <summary>What was told last of each window that shows.</summary>
    [ThreadStatic] private static Dictionary<nint, Said>? told;

    [ThreadStatic] private static nint given;

    /// <summary>Windows that gave nothing, which aren't asked again: a program's code that throws at each asking would put up its box each time.</summary>
    [ThreadStatic] private static HashSet<nint>? silent;

    /// <summary>What a window answered to WM_GETOBJECT with, held until it is asked.</summary>
    public static void Give(nint provider)
    {
        if (provider != 0)
        {
            Marshal.AddRef(provider);
            Release(given);
            given = provider;
        }
    }

    private static void Release(nint held)
    {
        if (held != 0)
        {
            Marshal.Release(held);
        }
    }

    /// <summary>A reader asked for what is in a window: every window the thread shows is told of from here on.</summary>
    public static void Came(Window asked)
    {
        if (listens)
        {
            Drawn(asked);
            return;
        }
        listens = true;
        foreach (Window top in Desk.Tops.Where(top => top.Thread == Environment.CurrentManagedThreadId && top.IsVisible))
        {
            Drawn(top);
        }
    }

    /// <summary>No reader is there any more: nothing is read, and what the thread kept of what was goes.</summary>
    public static void Went()
    {
        listens = false;
        (waiting, told, silent, keys) = (null, null, null, null);
    }

    /// <summary>A top window was drawn anew, or something else of it may be otherwise.</summary>
    public static void Drawn(Window top)
    {
        if (listens)
        {
            (waiting ??= []).Add(top.Handle);
        }
    }

    /// <summary>In how many milliseconds a window is to be read; null while none is.</summary>
    public static int? Due => waiting is not { Count: > 0 } || reads ? null : (int)Math.Max(0, rests - Stopwatch.GetElapsedTime(readAt).TotalMilliseconds);

    /// <summary>Reads what is due, as its thread finds nothing else to do.</summary>
    public static void Look()
    {
        if (!listens || Due != 0 || WindowSystem.It is not { } system)
        {
            return;
        }
        long began = Stopwatch.GetTimestamp();
        reads = true;
        try
        {
            nint[] asked = [.. waiting!];
            waiting!.Clear();
            Dictionary<nint, Said> told = ScreenReader.told ??= [];
            foreach (Window top in asked.Select(Desk.Of).OfType<Window>().Where(top => top is { IsVisible: true, Destroyed: false }))
            {
                Said said = Of(top);
                told[top.Handle] = said;
                system.Said(top.Handle, said);
            }
            Window[] shown = [.. Desk.Tops.Where(top => top.IsVisible && told.ContainsKey(top.Handle))];
            foreach (nint gone in told.Keys.Except(shown.Select(top => top.Handle)).ToArray())
            {
                told.Remove(gone);
            }
            if (KeysAt([.. shown.Select(top => told[top.Handle])]) is { } now && now != keys)
            {
                keys = now;
                system.SaidKeys(Desk.Of(now.Window)!.Top.Handle, now);
            }
        }
        finally
        {
            reads = false;
            readAt = Stopwatch.GetTimestamp();
            rests = Math.Max(Between, Stopwatch.GetElapsedTime(began, readAt).TotalMilliseconds * TimesItsOwn);
        }
    }

    /// <summary>What has the keys, of the windows that show, the front one first: an open menu's row where one is chosen, though Windows gives a menu none, else what says
    /// so of the window that has them, or that window.</summary>
    private static SaidKey? KeysAt(Said[] tops)
    {
        Said? row = tops.SelectMany(top => top.All()).FirstOrDefault(each => each.Kind == SaidKinds.MenuItem && each.Is(SaidStates.Focused));
        if (row is not null)
        {
            return row.Key;
        }
        nint focus = Desk.Of(Desk.Focus) is { Parent: { } holder } && IsWhole(holder) ? holder.Handle : Desk.Focus;
        Said? holds = tops.SelectMany(top => top.All()).FirstOrDefault(each => each.Key.Window == focus);
        if (Desk.Of(focus) is { State: ListBox } list)
        {
            // As a row is put in above, Windows has the choice go along and the caret stay: a reader sent to that row would choose it. Of one with many chosen this is the caret.
            int at = (int)Desk.Send(list, Lb.GetCurSel) + 1;
            if (at > 0 && holds?.Inside.FirstOrDefault(each => each.Among.At == at) is { } chosen)
            {
                return chosen.Key;
            }
        }
        return holds?.All().LastOrDefault(each => each.Key.Window == focus && each.Is(SaidStates.Focused) && each.Key.Way.Length > 0)?.Key ?? holds?.Key;
    }

    /// <summary>All there is in a top window.</summary>
    public static Said Of(Window top) => Of(top, Shown.PlaceOf(top), 0);

    private static Said Of(Window window, Rect screen, int depth)
    {
        SaidKey key = new(window.Handle, string.Empty);
        List<Said> inside = [];
        HashSet<nint> read = [window.Handle];
        Said said;
        using (Speaker? speaker = SpeakerOf(window))
        {
            said = speaker?.Read(key, screen) ?? SystemSays.Of(window, key, screen);
            if (speaker is not null && !IsWhole(window))
            {
                Read(speaker, window, screen, string.Empty, depth, inside, read, (window.State as TreeView)?.InView());
            }
        }
        foreach (Window child in window.Children.ToArray().Where(child => child.IsVisible && !read.Contains(child.Handle) && depth < Deepest && !IsWhole(window)))
        {
            inside.Add(Of(child, screen, depth + 1));
        }
        return said with { Place = window.Parent is null ? new Rect(0, 0, screen.Width, screen.Height) : Within(window, said.Place, screen), Inside = inside, Stands = FieldOf(window)?.Stands };
    }

    /// <summary>The field a person types in that a window is, or has as its own part.</summary>
    private static EditBox? FieldOf(Window window) => window.State as EditBox ?? (IsWhole(window) ? window.Children.Select(child => child.State).OfType<EditBox>().FirstOrDefault() : null);

    /// <summary>Whether what is in a window is told as the window's own: a combo box's field and its button are no more to a person than the box they make, nor a bar's arrows
    /// and thumb than the bar.</summary>
    private static bool IsWhole(Window window) => window.State is ScrollBarControl or TrackBar || (window.State is ComboBox && (window.Style & ComboStyle.KindMask) != ComboStyle.Simple);

    /// <summary>One that doesn't say where it is is where its window is.</summary>
    private static Rect Within(Window window, Rect said, Rect screen) =>
        said.Width > 0 ? said : new Rect(0, 0, window.Bounds.Width, window.Bounds.Height).Offset(window.Corner.X - screen.Left, window.Corner.Y - screen.Top);

    /// <summary>Reads what is in one: what is a window of its own is read as that, with the windows in it.</summary>
    private static void Read(Speaker speaker, Window window, Rect screen, string way, int depth, List<Said> into, HashSet<nint> read, ILookup<string, int>? inView)
    {
        if (depth >= Deepest)
        {
            return;
        }
        (IEnumerable<(int Number, Speaker Speaker)> parts, int of) = Parts(speaker, window, way, inView);
        foreach ((int number, Speaker part) in parts)
        {
            using (part)
            {
                if (part.Window is var handle && handle != 0 && handle != window.Handle && Desk.Of(handle) is { } own)
                {
                    // An open menu or list is a window over this one, and is told as that.
                    if (read.Add(handle) && own is { IsVisible: true, Parent: not null })
                    {
                        into.Add(Of(own, screen, depth + 1));
                    }
                    continue;
                }
                SaidKey key = new(window.Handle, way.Length == 0 ? $"{number}" : $"{way}/{number}");
                Said said = part.Read(key, screen);
                List<Said> inside = [];
                Read(part, window, screen, key.Way, depth + 1, inside, read, inView);
                into.Add(said with { Inside = inside, Among = of > 0 ? (number, of) : default });
            }
        }
    }

    /// <summary>What is in one with its numbers, and how many there are where they are a list's: of a long one those round what shows.</summary>
    private static (IEnumerable<(int Number, Speaker Speaker)> Parts, int Of) Parts(Speaker speaker, Window window, string way, ILookup<string, int>? inView)
    {
        if (inView is not null)
        {
            return (Among(speaker, [.. inView[way]]), 0);
        }
        if (way.Length > 0 || !IsByNumber(speaker, window))
        {
            // A combo box's list tells its rows one after another alone.
            bool isList = way.Length == 0 && window.State is ListBox;
            return (speaker.Inside().Take(isList ? MostRows : MostParts).Select((part, i) => (i + 1, part)), isList ? (int)Desk.Send(window, Lb.GetCount) : 0);
        }
        int count = speaker.Count;
        if (window.State is not (ListBox or ListView))
        {
            return (ShownIn(speaker, window).SelectMany(number => Rows(speaker, number, 1)), 0);
        }
        int first = Math.Clamp((window.State is ListView view ? view.FirstShown : (int)Desk.Send(window, Lb.GetTopIndex)) - (MostRows / 4), 0, Math.Max(0, count - MostRows));
        return (Rows(speaker, first + 1, Math.Min(MostRows, count)), count);
    }

    /// <summary>Whether what is in a window is asked for by its number rather than walked: a list's rows, and a long grid's, of which only those that show are ever read. Windows
    /// Forms works out where a grid's hidden row is from the row beside it, one after another, which held an app for half a minute.</summary>
    private static bool IsByNumber(Speaker speaker, Window window) => window.State switch
    {
        ListBox => speaker.Count > 0, ListView view => !(view.IsGrouped && view.Groups.Count > 0) && speaker.Count > 0, _ => speaker.Kind == SaidKinds.DataGrid && speaker.Count > MostRows,
    };

    /// <summary>The numbers of a grid's rows that show, its headings' first: the rows found down its height, as some at its top may stand still while the others are scrolled.</summary>
    private static IEnumerable<int> ShownIn(Speaker grid, Window window)
    {
        const int Step = 6, Columns = 8;
        SortedSet<int> rows = [];
        for (int y = Step / 2; y < window.Client.Height; y += Step)
        {
            for (int column = 0; column < Columns; column++)
            {
                if (grid.RowAt(window.ClientCorner.X + (window.Client.Width * ((2 * column) + 1) / (2 * Columns)), window.ClientCorner.Y + y) is { } row)
                {
                    rows.Add(row);
                    break;
                }
            }
        }
        using Speaker? top = grid.ChildAt(1);
        Speaker[] headings = [.. top?.Inside().Take(1) ?? []];
        bool hasHeadings = headings.Any(each => each.Kind is SaidKinds.Header or SaidKinds.HeaderItem);
        Array.ForEach(headings, each => each.Dispose());
        return [.. hasHeadings ? (int[])[1] : [], .. rows.Select(row => row + (hasHeadings ? 2 : 1))];
    }

    /// <summary>Those of what is in one that have these numbers, in their order: a tree's nodes tell their children one after another alone, and the others are passed by unread.</summary>
    private static IEnumerable<(int Number, Speaker Speaker)> Among(Speaker holder, int[] numbers)
    {
        if (numbers.Length == 0)
        {
            yield break;
        }
        foreach ((int before, Speaker part) in holder.Inside().Take(numbers[^1]).Index())
        {
            if (Array.BinarySearch(numbers, before + 1) >= 0)
            {
                yield return (before + 1, part);
            }
            else
            {
                part.Dispose();
            }
        }
    }

    private static IEnumerable<(int Number, Speaker Speaker)> Rows(Speaker list, int first, int count)
    {
        foreach (int number in Enumerable.Range(first, count))
        {
            if (list.ChildAt(number) is { } row)
            {
                yield return (number, row);
            }
        }
    }

    /// <summary>What a window says of itself, by its program; null for one of the system's own that the program put nothing over.</summary>
    private static Speaker? SpeakerOf(Window window)
    {
        if (silent?.Contains(window.Handle) == true)
        {
            return null;
        }
        foreach (nint asked in new[] { ElementAsked, ObjectAsked })
        {
            Desk.Send(window, Wm.GetObject, 0, asked);
            (nint found, given) = (given, 0);
            if (Speaker.Of(found) is { } speaker)
            {
                return speaker;
            }
        }
        (silent ??= []).Add(window.Handle);
        return null;
    }

    /// <summary>Has a thing do what a reader asks of it in the person's place; one that is there no more does nothing.</summary>
    public static void Do(SaidKey key, SaidDeed deed, string value)
    {
        const int Keys = 1, Chosen = 2;
        if (Desk.Of(key.Window) is not { IsEnabled: true } window)
        {
            return;
        }
        if (deed == SaidDeed.Stand)
        {
            if (FieldOf(window) is { } field && value.Split(' ') is [var from, var to])
            {
                Desk.Send(field.Window, Em.SetSel, int.Parse(from, CultureInfo.InvariantCulture), int.Parse(to, CultureInfo.InvariantCulture));
            }
            return;
        }
        using Speaker? speaker = Found(window, key.Way);
        // A person who opens a combo box has the keys in it, as by the mouse.
        if ((deed == SaidDeed.Focus || (deed == SaidDeed.Press && window.State is ComboBox)) && window.Handle != Desk.Focus)
        {
            Desk.FocusOn(window.Handle);
        }
        _ = speaker is null ? SystemSays.Do(window, deed, value) : deed switch
        {
            SaidDeed.Press => speaker.Do(), SaidDeed.Focus => key.Way.Length == 0 || speaker.Take(Keys), SaidDeed.Choose => speaker.Kind == SaidKinds.TabItem ? speaker.Do() : speaker.Take(Keys | Chosen), SaidDeed.Tick => speaker.Tick(), _ => speaker.Put(value),
        };
        Drawn(window.Top);
    }

    private static Speaker? Found(Window window, string way)
    {
        Speaker? at = SpeakerOf(window), whole = at;
        foreach (int number in way.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(part => int.Parse(part, CultureInfo.InvariantCulture)))
        {
            Speaker? next = null;
            if (at is not null)
            {
                Speaker? row = at == whole && IsByNumber(at, window) ? at.ChildAt(number) : null;
                int passed = row is null ? 0 : number;
                foreach (Speaker part in row is not null ? [row] : at.Inside().Take(number))
                {
                    next?.Dispose();
                    next = part;
                    passed += row is null ? 1 : 0;
                }
                at.Dispose();
                if (passed < number)
                {
                    // Fewer are there by now: the one that was meant is gone, and the last is another.
                    next?.Dispose();
                    next = null;
                }
            }
            at = next;
        }
        return at;
    }
}

/// <summary>What a reader has a thing do.</summary>
internal enum SaidDeed
{
    Press,
    Focus,
    Choose,
    Tick,
    Write,

    /// <summary>Put the caret somewhere, or choose a piece of the words: two places in them, the caret at the second.</summary>
    Stand,
}
