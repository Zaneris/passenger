using System.Globalization;
using System.Runtime.InteropServices;
using static Passenger.App.MacObjC;

namespace Passenger.App;

/// <summary>Has macOS hear of a list's and a tree's rows as of its own: of their number as some come or go, and a tree as an outline whose rows say how deep they are, which are open and what is under them, and which of them is chosen. Avalonia tells of an
/// outline with cells in it and nothing of all that, so VoiceOver called a tree a table with no selection, and lost the row the person is on at each fold (#3852). A tree's rows may
/// lie in one another, as a Windows Forms app's, or one after another, as Passenger's, which say their place and level (<see cref="IdOf"/>). For the main thread, on which macOS asks.</summary>
public static unsafe partial class MacRows
{
    private const string IdStart = "row ";

    /// <summary>The identifier of a row that lies among all of its tree's, by its place there from 0 and its level from 1: all else Avalonia passes on of one is read to the person, and it
    /// gives the rows in the order they were made.</summary>
    public static string IdOf(int at, int level) => string.Create(CultureInfo.InvariantCulture, $"{IdStart}{at} {level}");

    /// <summary>Avalonia's numbers of what changed: a row was chosen or let go, or a tree's choice.</summary>
    public const int IsSelectedProperty = 8, SelectionProperty = 9;

    /// <summary>What a tree or a list tells when it has other rows.</summary>
    public const string RowsChanged = "AXRowCountChanged";

    private const string Outline = "AXOutline", Cell = "AXCell", List = "AXList";

    private static nint element;

    /// <summary>Raised with what a tree or a list tells, by its element, as it tells it.</summary>
    public static event Action<nint, string>? Told;

    /// <summary>What was answered before, by the element's own class or the one it is made from; null for what neither answers.</summary>
    private static delegate* unmanaged<nint, nint, nint> role, subrole, index, level, rows, chosen, under, over;

    private static delegate* unmanaged<nint, nint, byte> open;

    private static delegate* unmanaged<nint, nint, int, void> tells;

    private static delegate* unmanaged<nint, nint, void> changes;

    /// <param name="made">Avalonia's class of elements.</param>
    internal static void Follow(nint made)
    {
        element = made;
        role = Words(made, "accessibilityRole", &Role);
        subrole = Words(made, "accessibilitySubrole", &Subrole);
        index = Words(made, "accessibilityIndex", &Index);
        level = Words(made, "accessibilityDisclosureLevel", &Level);
        rows = Words(made, "accessibilityRows", &Rows);
        chosen = Words(made, "accessibilitySelectedRows", &Chosen);
        under = Words(made, "accessibilityDisclosedRows", &Under);
        over = Words(made, "accessibilityDisclosedByRow", &Over);
        open = (delegate* unmanaged<nint, nint, byte>)Answer(made, "isAccessibilityDisclosed", (nint)(delegate* unmanaged<nint, nint, byte>)&IsOpen);
        tells = (delegate* unmanaged<nint, nint, int, void>)Answer(made, "raisePropertyChanged:", (nint)(delegate* unmanaged<nint, nint, int, void>)&Tells);
        changes = (delegate* unmanaged<nint, nint, void>)Answer(made, "raiseChildrenChanged", (nint)(delegate* unmanaged<nint, nint, void>)&Changes);
    }

    private static delegate* unmanaged<nint, nint, nint> Words(nint type, string name, delegate* unmanaged<nint, nint, nint> with) => (delegate* unmanaged<nint, nint, nint>)Answer(type, name, (nint)with);

    /// <summary>Has a class answer so, the one it is made from left as it is, and says what answered before; 0 where nothing did.</summary>
    private static nint Answer(nint type, string name, nint with)
    {
        nint selector = Selector(name), method = InstanceMethod(type, selector);
        nint before = method == 0 ? 0 : Implementation(method), types = method == 0 ? ProtocolMethod(Protocol("NSAccessibility"), selector, required: false, instance: true).Types : TypeEncoding(method);
        if (!AddMethod(type, selector, with, types))
        {
            SetImplementation(method, with);
        }
        return before;
    }

    private static nint Before(delegate* unmanaged<nint, nint, nint> answered, nint self, nint asks) => answered == null ? 0 : answered(self, asks);

    private static bool Is(nint words, string what) => words != 0 && IsTrue(words, Selector("isEqualToString:"), Text(what));

    private static nint Text(string words) => Send(Class("NSString"), Selector("stringWithUTF8String:"), words);

    private static bool IsOurs(nint what) => what != 0 && IsTrue(what, Selector("isKindOfClass:"), element);

    private static nint RoleOf(nint what) => role(what, Selector("accessibilityRole"));

    /// <summary>The tree a thing is a row of, how deep, from 0, and its place among all of them where it says that; none for any other, as a grid's cell.</summary>
    private static (nint Tree, int Depth, int? At)? RowOf(nint what)
    {
        if (!Is(RoleOf(what), Cell))
        {
            return null;
        }
        int depth = 0;
        for (nint holds = Holder(what); IsOurs(holds); holds = Holder(holds))
        {
            nint its = RoleOf(holds);
            if (Is(its, Outline))
            {
                string said = Marshal.PtrToStringUTF8(Send(Send(what, Selector("accessibilityIdentifier")), Selector("UTF8String"))) ?? string.Empty;
                return said.StartsWith(IdStart, StringComparison.Ordinal) && said[IdStart.Length..].Split(' ') is [var place, var told] && int.TryParse(place, NumberStyles.None, CultureInfo.InvariantCulture, out int at)
                    && int.TryParse(told, NumberStyles.None, CultureInfo.InvariantCulture, out int level) ? (holds, level - 1, at) : (holds, depth, null);
            }
            if (!Is(its, Cell))
            {
                return null;
            }
            depth++;
        }
        return null;

        static nint Holder(nint of) => Send(of, Selector("accessibilityParent"));
    }

    /// <summary>All of a tree's rows with their depths, as they stand one below another.</summary>
    private static List<(nint Row, int Depth)> RowsIn(nint tree)
    {
        List<(nint Row, int Depth, int At)> found = [];
        Take(tree);
        return [.. found.OrderBy(row => row.At).Select(row => (row.Row, row.Depth))];

        void Take(nint holds)
        {
            nint among = Send(holds, Selector("accessibilityChildren")), count = among == 0 ? 0 : Send(among, Selector("count"));
            for (nint i = 0; i < count; i++)
            {
                nint each = Send(among, Selector("objectAtIndex:"), i);
                if (IsOurs(each) && RowOf(each) is var (_, depth, at))
                {
                    found.Add((each, depth, at ?? found.Count));
                    Take(each);
                }
            }
        }
    }

    private static nint ArrayOf(IEnumerable<nint> all)
    {
        nint array = Send(Class("NSMutableArray"), Selector("array"));
        foreach (nint each in all)
        {
            Send(array, Selector("addObject:"), each);
        }
        return array;
    }

    [UnmanagedCallersOnly]
    private static nint Role(nint self, nint asks) => RowOf(self) is null ? role(self, asks) : Text("AXRow");

    [UnmanagedCallersOnly]
    private static nint Subrole(nint self, nint asks) => RowOf(self) is null ? subrole(self, asks) : Text("AXOutlineRow");

    [UnmanagedCallersOnly]
    private static nint Index(nint self, nint asks) => RowOf(self) is var (tree, _, at) ? at ?? RowsIn(tree).FindIndex(row => row.Row == self) : Before(index, self, asks);

    [UnmanagedCallersOnly]
    private static nint Level(nint self, nint asks) => RowOf(self) is var (_, depth, _) ? depth : Before(level, self, asks);

    [UnmanagedCallersOnly]
    private static nint Rows(nint self, nint asks) => Is(RoleOf(self), Outline) ? ArrayOf(RowsIn(self).Select(row => row.Row)) : Before(rows, self, asks);

    [UnmanagedCallersOnly]
    private static nint Chosen(nint self, nint asks) =>
        Is(RoleOf(self), Outline) ? ArrayOf(RowsIn(self).Select(row => row.Row).Where(row => IsTrue(row, Selector("isAccessibilitySelected")))) : Before(chosen, self, asks);

    /// <summary>The rows right under one that is open.</summary>
    [UnmanagedCallersOnly]
    private static nint Under(nint self, nint asks) => RowOf(self) is var (tree, depth, _)
        ? ArrayOf(RowsIn(tree).SkipWhile(row => row.Row != self).Skip(1).TakeWhile(row => row.Depth > depth).Where(row => row.Depth == depth + 1).Select(row => row.Row)) : Before(under, self, asks);

    /// <summary>The row one is under; none for one at the top.</summary>
    [UnmanagedCallersOnly]
    private static nint Over(nint self, nint asks) =>
        RowOf(self) is var (tree, depth, _) ? RowsIn(tree).TakeWhile(row => row.Row != self).LastOrDefault(row => row.Depth < depth).Row : Before(over, self, asks);

    [UnmanagedCallersOnly]
    private static byte IsOpen(nint self, nint asks) => RowOf(self) is null ? open == null ? (byte)0 : open(self, asks) : IsTrue(self, Selector("isAccessibilityExpanded")) ? (byte)1 : (byte)0;

    /// <summary>Tells of a tree's other choice as macOS' own do, after what Avalonia tells.</summary>
    [UnmanagedCallersOnly]
    private static void Tells(nint self, nint asks, int property)
    {
        tells(self, asks, property);
        nint tree = property == SelectionProperty && Is(RoleOf(self), Outline) ? self : property == IsSelectedProperty && RowOf(self) is var (its, _, _) && IsTrue(self, Selector("isAccessibilitySelected")) ? its : 0;
        if (tree != 0)
        {
            Tell(tree, "AXSelectedRowsChanged");
        }
    }

    /// <summary>Tells that a tree or a list has other rows by their number alone, as macOS' own do. Avalonia names the ones that came, and VoiceOver goes to one of them, with the keys.</summary>
    [UnmanagedCallersOnly]
    private static void Changes(nint self, nint asks)
    {
        nint at = MacParts.IsPart(self) ? Send(self, Selector("accessibilityParent")) : self;
        nint holds = !IsOurs(at) ? 0 : Is(RoleOf(at), Outline) || Is(RoleOf(at), List) ? at : RowOf(at)?.Tree ?? 0;
        if (holds == 0)
        {
            changes(self, asks);
            return;
        }
        Send(self, Selector("recalculateChildren"));
        Tell(holds, RowsChanged);
    }

    private static void Tell(nint holds, string what)
    {
        Told?.Invoke(holds, what);
        PostNotification(holds, Text(what));
    }

    [LibraryImport("/System/Library/Frameworks/AppKit.framework/AppKit", EntryPoint = "NSAccessibilityPostNotification")]
    private static partial void PostNotification(nint element, nint notification);
}
