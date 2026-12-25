namespace Passenger.Win32;

/// <summary>What a person is asked to choose with the system's own panel.</summary>
internal enum FilesAskedFor
{
    Open,
    Save,
    Folder,
}

/// <summary>A kind of files a panel lists: what it is called, and the patterns of its names ("*.txt").</summary>
internal sealed record FileKind(string Name, IReadOnlyList<string> Patterns);

/// <summary>What the system's panel is asked with; what isn't given is the system's own.</summary>
internal sealed record FilesAsked(FilesAskedFor For, nint Owner)
{
    public string? Title { get; init; }

    /// <summary>The folder it opens on.</summary>
    public string? Folder { get; init; }

    public string? Name { get; init; }

    public bool TakesMany { get; init; }

    public IReadOnlyList<FileKind> Kinds { get; init; } = [];

    /// <summary>The kind listed at first, by its place.</summary>
    public int Kind { get; init; }

    /// <summary>What a name typed without one ends in, with no dot.</summary>
    public string? Extension { get; init; }

    /// <summary>Whether the panel itself asks before a file that is there is written over.</summary>
    public bool AsksToReplace { get; init; }
}

/// <summary>What the person chose: no paths where the panel was left, and the kind's place where the system tells it.</summary>
internal sealed record FilesChosen(IReadOnlyList<string> Paths, int? Kind);
