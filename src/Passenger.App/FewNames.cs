using Passenger.Core;

namespace Passenger.App;

/// <summary>Names a person reads where there may be many (the files a program holds, a stash's files, a feed's package
/// patterns), listed one way: up to three as the language lists names, past that the first two and how many more.</summary>
public static class FewNames
{
    public static Words Of(IReadOnlyList<string> names) =>
        names.Count <= 3 ? Plural.Listed(Words.Names(names)) : WindowWords.TwoAndMore(names[0], names[1], names.Count - 2);
}
