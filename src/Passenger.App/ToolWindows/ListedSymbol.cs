using Passenger.App.CSharp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.ToolWindows;

/// <summary>The symbol a tool window's list was asked for (Find Usages', a hierarchy's), or one of its rows names: its name,
/// and the place in a file it was asked at, carried with that file's text while it is open. Rename, Safe Delete and their
/// kin asked for in the list act there (<see cref="Docking.ToolWindow.Symbol"/>). Renamed, it goes by its new name, and by
/// its old one again once the rename is taken back.</summary>
/// <param name="at">Where its name begins.</param>
/// <param name="titled">What its list is titled by its name; null for a row's.</param>
public sealed class ListedSymbol(string name, string path, TextPosition at, Func<string, Words>? titled = null)
{
    private readonly AnchoredLine place = new(at.Line, at.Column);

    /// <summary>Every name it has had here, which its place may read again.</summary>
    private readonly HashSet<string> names = new(StringComparer.Ordinal) { name };

    public string Name { get; private set; } = name;

    public string Path { get; private set; } = path;

    public Func<string, Words>? Titled { get; } = titled;

    /// <summary>Where its name begins now.</summary>
    public TextPosition At
    {
        get
        {
            place.Follow();
            return new TextPosition(place.Line, place.Column ?? 0);
        }
    }

    /// <summary>Whether it has been renamed here, so its place may read otherwise than <see cref="Name"/> once that is taken back.</summary>
    public bool WasRenamed => names.Count > 1;

    /// <summary>Whether a name is one it has had here.</summary>
    public bool Had(string name) => names.Contains(name);

    /// <summary>Its file opened: its place goes with the text from now on.</summary>
    public void Attach(TextDocument text) => place.Attach(text);

    /// <summary>Its file closed, or its list let go of: its place stays where it was last read.</summary>
    public void Detach()
    {
        place.Follow();
        place.Detach();
    }

    /// <summary>A file or folder moved, its own with it.</summary>
    public void Move(string from, string to) => Path = PathNames.Moved(Path, from, to);

    /// <summary>A symbol was renamed: this one, where it went by <paramref name="old"/>, may go by <paramref name="now"/>, which
    /// its place says (<see cref="Take"/>).</summary>
    public bool Renamed(string old, string now) => Name == old && names.Add(now);

    /// <summary>Takes the names of the same symbol as a list held it before it was asked again.</summary>
    public void TakeNames(ListedSymbol before) => names.UnionWith(before.names);

    /// <summary>Whether its place reads its name in its file's text, whole: else what stands there is another's.</summary>
    public bool Stands(TextSnapshot text) => ReadsAt(text, Name);

    /// <summary>Goes by the name its place reads, where that is another it has had; whether it does.</summary>
    public bool Take(TextSnapshot text)
    {
        if (Stands(text) || names.FirstOrDefault(n => ReadsAt(text, n)) is not { } now)
        {
            return false;
        }
        Name = now;
        return true;
    }

    private bool ReadsAt(TextSnapshot text, string name)
    {
        TextPosition at = At;
        if (at.Line >= text.LineCount)
        {
            return false;
        }
        string line = text.GetLineText(at.Line);
        int end = at.Column + name.Length;
        return end <= line.Length && string.CompareOrdinal(line, at.Column, name, 0, name.Length) == 0
            && (end == line.Length || !AssistContext.IsIdentifierChar(line[end])) && (at.Column == 0 || !AssistContext.IsIdentifierChar(line[at.Column - 1]));
    }
}
