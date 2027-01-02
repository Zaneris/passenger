namespace Passenger.App.Editors;

/// <summary>A part of the window whose text the editor's own Find looks through (a console, a log, a test's output): Find's keys
/// go to its bar while it has the keys, whichever tool window it stands in, and a console's while its window has them and shows
/// it.</summary>
public interface IFindsText
{
    /// <summary>Its find bar, made over its text as it is first asked for.</summary>
    FindBar Find { get; }
}
