namespace Passenger.Core;

/// <summary>A place a person goes to, written as every message writes one: its steps from the outermost (a menu, Settings, a
/// tool window, another program's menu) to the place itself, each after the one before as <see cref="Then"/> joins them,
/// so a menu item, a page of Settings and another program's menu read alike, each step in the words its window shows.</summary>
public static partial class PlacePath
{
    /// <summary>The place of these steps, the outermost first: File | Save, Settings | Editor | Saving.</summary>
    public static Words Of(Words first, params ReadOnlySpan<Words> then)
    {
        Words place = first;
        foreach (Words step in then)
        {
            place = Then(place, step);
        }
        return place;
    }
}
