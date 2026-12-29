namespace Passenger.Core;

/// <summary>What a walk up passes over for where it leads: a link to another computer (<see cref="LinksAway"/>) in a folder
/// not trusted, told before the walk asks whether it is there.</summary>
public static partial class FoldersUp
{
    static partial void FindLinkAway(string top, string path, ref string? away)
    {
        string at = top;
        // From the top down, as asking of a name below a link follows it.
        foreach (Range name in path.AsSpan(top.Length).SplitAny(PathNames.Separators))
        {
            at = Path.Join(at, path.AsSpan(top.Length)[name]);
            if (at.Length > top.Length && LinksAway.Is(at))
            {
                away = WorkspaceTrust.Trusts(top) ? null : at;
                return;
            }
        }
    }
}
