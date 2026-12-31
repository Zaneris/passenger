using System.Runtime.InteropServices;
using static Passenger.App.MacObjC;

namespace Passenger.App;

/// <summary>Avalonia gives macOS every part of a control among its children, the scroll viewer and the panel in a list too, though it says of them that they are no elements. To pass over
/// such is left to a program, so VoiceOver met a list with a group in it and no rows: "empty". Here what lies in such a part is its holder's own, and what is in it says that it is in
/// that holder (AvaloniaUI/Avalonia#22786: it goes with the version that mends that). For the main thread, on which macOS asks.</summary>
public static unsafe class MacParts
{
    /// <summary>Avalonia's own answers: what is in an element, what is in a window's view, and what an element is in.</summary>
    private static delegate* unmanaged<nint, nint, nint> inElement, inView, holder;

    private static nint element;

    /// <summary>Has macOS told so from now on, once Avalonia's elements are there.</summary>
    public static void Follow()
    {
        if (element != 0 || !OperatingSystem.IsMacOS() || Class("AvnAccessibilityElement") is not (not 0 and nint made) || Class("AvnView") is not (not 0 and nint view))
        {
            return;
        }
        nint children = Selector("accessibilityChildren");
        element = made;
        inElement = Replace(made, children, &OfElement);
        inView = Replace(view, children, &OfView);
        holder = Replace(made, Selector("accessibilityParent"), &Holder);
        MacTrees.Follow(made);
    }

    private static delegate* unmanaged<nint, nint, nint> Replace(nint type, nint selector, delegate* unmanaged<nint, nint, nint> with) =>
        (delegate* unmanaged<nint, nint, nint>)SetImplementation(InstanceMethod(type, selector), (nint)with);

    [UnmanagedCallersOnly]
    private static nint OfElement(nint self, nint asks) => Elements(inElement(self, asks), asks);

    [UnmanagedCallersOnly]
    private static nint OfView(nint self, nint asks) => Elements(inView(self, asks), asks);

    [UnmanagedCallersOnly]
    private static nint Holder(nint self, nint asks)
    {
        nint holds = holder(self, asks);
        while (IsPart(holds))
        {
            holds = holder(holds, asks);
        }
        return holds;
    }

    /// <summary>The elements among these, and in place of each part those in it.</summary>
    private static nint Elements(nint among, nint asks)
    {
        nint count = among == 0 ? 0 : Send(among, Selector("count"));
        nint found = count == 0 ? among : Send(Class("NSMutableArray"), Selector("array"));
        for (nint i = 0; i < count; i++)
        {
            nint each = Send(among, Selector("objectAtIndex:"), i);
            // A part's own come without the parts among them, as they are asked for as a reader asks.
            (string adds, nint own) = IsPart(each) ? ("addObjectsFromArray:", Send(each, asks)) : ("addObject:", each);
            if (own != 0)
            {
                Send(found, Selector(adds), own);
            }
        }
        return found;
    }

    /// <summary>Whether what Avalonia has is no element by its own word.</summary>
    internal static bool IsPart(nint what) => what != 0 && IsTrue(what, Selector("isKindOfClass:"), element) && !IsTrue(what, Selector("isAccessibilityElement"));
}
