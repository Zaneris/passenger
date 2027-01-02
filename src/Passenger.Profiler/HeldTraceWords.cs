namespace Passenger.Profiler;

/// <summary>The recording of a program on .NET Framework (<c>Passenger.Sampler</c>'s), a line of text for each thing it tells,
/// its fields apart by tabs and its numbers invariant: what each line begins with. A number names a line's method, place or
/// stack in the lines after it.</summary>
internal static class HeldTraceWords
{
    /// <summary>The first line, whole, of a recording this Passenger reads.</summary>
    public const string Heading = "Passenger samples 1";

    /// <summary>A method: its number, its token, its build's PDB id, its module's path and its full name.</summary>
    public const string Method = "method";

    /// <summary>A place in a method: its number, the method's, and the IL offset, -1 where it isn't told.</summary>
    public const string Place = "place";

    /// <summary>A stack: its number and its places, from where the thread was caught to its first.</summary>
    public const string Stack = "stack";

    /// <summary>What the runtime makes a thread for: its id and a name.</summary>
    public const string Thread = "thread";

    /// <summary>Once the program was held: when, in milliseconds since the recording began, for how many, how many threads ran .NET
    /// code whose stack could not be walked, and for each other its id, its stack and where in memory its first frame
    /// lay, apart by colons.</summary>
    public const string Pass = "pass";

    /// <summary>Once the program was held for its memory to be taken, between two passes: when, and for how many milliseconds.</summary>
    public const string Cloned = "cloned";

    /// <summary>The last line of a recording that came to its end, and when that was.</summary>
    public const string End = "end";

    /// <summary>The last line of one given up, as a look at the program's threads held it too long, and when that was.</summary>
    public const string GivenUp = "givenup";

    /// <summary>What the sampler is asked on its standard input once it samples: the program's heap dumped, to the file named
    /// after a tab.</summary>
    public const string Dump = "dump";

    /// <summary>Its answer on its standard output: the dump is whole, or, with why after a tab, there is none.</summary>
    public const string Dumped = "dumped";
    public const string Undumped = "undumped";

    /// <summary>How the sampler is run to read a dump instead, named after it, and send its heap (<see cref="HeapWire"/>); and what it
    /// then ends with where the dump caught the garbage collector at work.</summary>
    public const string Read = "read";
    public const int CaughtCollecting = 3;

    /// <summary>What a test has the sampler do while it holds the program: end at once, never let it go, or hold it long at each
    /// look; and to end while it writes a dump.</summary>
    public const string Ends = "ends";
    public const string Stays = "stays";
    public const string Slow = "slow";
    public const string EndsDumping = "endsdumping";
}
