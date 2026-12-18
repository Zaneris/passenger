namespace Passenger.Workspace;

/// <summary>One read of a file's text for the classes and ids it names, which can be let go however long the text is: each
/// reader says how many characters it passes, and the read ends soon after it is asked to. What it counts is the work done.</summary>
public sealed class StyleReading(CancellationToken cancel = default)
{
    /// <summary>How many characters are passed between two looks at whether the read was let go.</summary>
    private const int Between = 1 << 16;

    private long next = Between;

    /// <summary>The characters passed, one read twice counted twice.</summary>
    public long Passed { get; private set; }

    /// <summary>So many characters were passed; ends the read where it was let go.</summary>
    public void Over(int characters)
    {
        Passed += characters;
        if (Passed >= next)
        {
            next = Passed + Between;
            cancel.ThrowIfCancellationRequested();
        }
    }
}
