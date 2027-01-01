namespace Passenger.Core;

/// <summary>Two paths compared reach no other computer (<see cref="FoundPaths"/>), but one that the IDE works on already.</summary>
public static partial class PathNames
{
    static partial void FindOnAnother(string folder, ref bool onAnother) => onAnother = !FoundPaths.Askable(folder);
}
