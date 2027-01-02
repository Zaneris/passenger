using Passenger.Core;

namespace Passenger.App.Explorer;

/// <summary>The files the Explorer's filter shows, chosen from the folder's indexed files and those its projects hold beside
/// them by name alone, off the window's thread, each holding every word typed (<see cref="TypedWords"/>): those whose names
/// begin with the first of them first, then those holding it further on, each kind in the index's order and then the projects', at most <see cref="Most"/> of them, with how many matched in
/// all.</summary>
public static class ExplorerFilter
{
    /// <summary>The most files the tree is narrowed to: so many, each in a folder of its own, are placed and drawn in little
    /// more time than a few, where a one-letter filter over a large folder would open nearly every folder in it.</summary>
    public const int Most = 500;

    /// <summary>The files chosen, by their paths as given, and how many files' names hold the words in all.</summary>
    public sealed record Matches(IReadOnlyList<string> Files, int Total)
    {
        /// <summary>How many matched beyond those chosen.</summary>
        public int More => Total - Files.Count;
    }

    /// <summary>The files among <paramref name="files"/> (paths from the folder), then <paramref name="beside"/> (full paths),
    /// whose names hold each word of <paramref name="text"/>, at most <paramref name="most"/>, those beginning with the first
    /// first, each by its path as given.</summary>
    public static Matches Of(IReadOnlyList<string> files, string text, int most = Most, IReadOnlyList<string>? beside = null)
    {
        IReadOnlyList<string> words = TypedWords.Of(text).Words;
        if (words.Count == 0)
        {
            return new Matches([], 0);
        }
        List<string> starting = [];
        List<string> holding = [];
        int total = 0;
        foreach (string file in files)
        {
            Match(file);
        }
        foreach (string file in beside ?? [])
        {
            Match(file);
        }
        if (starting.Count < most)
        {
            starting.AddRange(holding.Take(most - starting.Count));
        }
        return new Matches(starting, total);

        void Match(string file)
        {
            ReadOnlySpan<char> name = Path.GetFileName(file.AsSpan());
            foreach (string word in words)
            {
                if (!TypedWords.Holds(name, word))
                {
                    return;
                }
            }
            total++;
            List<string> kind = name.StartsWith(words[0], StringComparison.OrdinalIgnoreCase) ? starting : holding;
            if (kind.Count < most)
            {
                kind.Add(file);
            }
        }
    }
}
