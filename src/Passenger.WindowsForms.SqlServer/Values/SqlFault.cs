namespace Passenger.WindowsForms.SqlServer;

/// <summary>An error as SQL Server has it: its number, by which an app tells one from another, how grave it is, and its message in
/// SQL Server's own words.</summary>
internal sealed class SqlFault(int number, string message, byte grade = SqlFault.Usual) : Exception(message)
{
    public const byte Usual = 16;

    public int Number { get; } = number;

    public byte Grade { get; } = grade;

    public SqlFault(SqlFault other)
        : this(other.Number, other.Message, other.Grade)
    {
        Then = other.Then;
        (Line, Procedure, State, IsRaised) = (other.Line, other.Procedure, other.State, other.IsRaised);
    }

    /// <summary>Whether a statement failed as it ran, and wasn't refused before.</summary>
    public bool IsRunning { get; set; }

    /// <summary>Whether it ended a statement that writes, which SQL Server says in a line of its own.</summary>
    public bool IsTerminated { get; set; }

    /// <summary>Whether it ended a statement that makes or changes a table: all but three undo the open transaction (Changes.sql).</summary>
    public bool IsOfTable { get; set; }

    /// <summary>The line of the batch it is about, from 1; 0 where that isn't known.</summary>
    public int Line { get; set; }

    /// <summary>The procedure it was in; empty for none, null where that isn't known.</summary>
    public string? Procedure { get; set; }

    /// <summary>What a server has for the places an error may come from, 1 for most.</summary>
    public byte State { get; init; } = number switch { 235 or 293 or 535 or 547 => 0, 220 or 232 or 234 or 515 or 537 or 8115 or 8169 or 8170 or 9806 => 2, 242 or 295 or 9810 => 3, 3701 or 8114 => 5, 2812 => 62, _ => 1 };

    /// <summary>Whether the app itself raised it, whatever number it gave it.</summary>
    public bool IsRaised { get; init; }

    /// <summary>Whether nothing after it is run, in its batch or in who called it.</summary>
    public bool IsLast { get; init; }

    /// <summary>Whether it is a mistake in calling a procedure, which ends the call alone.</summary>
    public bool IsOfCall { get; set; }

    /// <summary>Whether it came out of a trigger, and so leaves the transaction fit for nothing but to be undone.</summary>
    public bool IsOfTrigger { get; set; }

    /// <summary>Whether it is this server's word for what it doesn't do.</summary>
    public bool IsRefusal => Number == Unanswered && !IsRaised;

    /// <summary>Whether it says that a transaction was undone by what the file is on.</summary>
    public bool IsLost => Number == Lost && !IsRaised;

    /// <summary>What is said after it.</summary>
    public IReadOnlyList<SqlFault> Then { get; init; } = [];

    /// <summary>Whether what follows in the batch isn't run either, and an open transaction is undone: as a server told of each (Ends.sql).</summary>
    public bool EndsBatch => IsLast || IsGrave || IsAborted;

    /// <summary>Whether it came under SET XACT_ABORT ON, by which every error ends the batch and undoes what is open, but for RAISERROR's.</summary>
    public bool IsAborting { get; set; }

    /// <summary>Whether it ends a batch whatever is set.</summary>
    public bool EndsByItself => IsLast || IsGrave;

    private bool IsAborted => IsAborting && (IsLast || !IsRaised);

    private bool IsGrave => !IsRaised && !IsOfCall && (Number is Stopped or 241 or 245 or 295 or 293 or 235 or 3623 or 3998 or 8114 or 8169 or 8170 or 8672 or 234 or 281 or 289 or NoTop or NegativeTop or NoOffset or NegativeOffset or Unanswered or Lost || IsOfTable && Number != Nothing);

    /// <summary>Whether an open transaction is undone with it.</summary>
    public bool Undoes => IsAborted || IsGrave && Number is not (Stopped or Unanswered or Lost or 1779 or 4902);

    /// <summary>The number of what is refused as this server doesn't do it (<see cref="Refusals"/>): the first of those SQL Server
    /// leaves to others.</summary>
    public const int Unanswered = 50000;

    /// <summary>The number that says of a transaction that it was undone by what the file is on, a full disk or one that can't be read.</summary>
    public const int Lost = 50001;

    /// <summary>The number of what stopped as its client asked, which is told no error for it.</summary>
    public const int Stopped = 0;

    /// <summary>The number of what is dropped and isn't there, which stops nothing after it.</summary>
    public const int Nothing = 3701;

    /// <summary>The numbers of what is said where a query's first rows, or those it passes over, are so many as there can't be.</summary>
    public const int NegativeTop = 127, NoTop = 1014, NegativeOffset = 10742, NoOffset = 10743;

    /// <summary>The number of what names a table that isn't there, which is known only as its statement's turn comes.</summary>
    public const int NotThere = 208;

    /// <summary>A key, a rule or an index that can't be made, and what SQL Server says after why.</summary>
    public static SqlFault Unmade(int number, string message) => new(number, message) { Then = [new(1750, "Could not create constraint or index. See previous errors.")] };

    public static SqlFault Overflow(string into) => new(8115, $"Arithmetic overflow error converting expression to data type {into}.");

    public static SqlFault Overflow(string from, string into) => new(8115, $"Arithmetic overflow error converting {from} to data type {into}.");

    public static SqlFault ByZero() => new(8134, "Divide by zero error encountered.");

    public static SqlFault NoColumn(string name) => new(207, $"Invalid column name '{name}'.");

    public static SqlFault NoObject(string name) => new(NotThere, $"Invalid object name '{name}'.");
}
