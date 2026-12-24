using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>What shows a program's icons in this system's notification area, and its notes to the person. Every call but the first comes on
/// the windows' own thread.</summary>
internal abstract class TrayIcons
{
    /// <summary>Whether icons are shown now; asked by the program's threads.</summary>
    public abstract bool IsThere { get; }

    public abstract void Put(ShownIcon icon);

    public abstract void End(IconKey icon);

    public abstract void Note(ShownNote note);
}
