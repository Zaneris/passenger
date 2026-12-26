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
        Line = other.Line;
    }

    /// <summary>Whether a statement failed as it ran, and wasn't refused before.</summary>
    public bool IsRunning { get; set; }

    /// <summary>Whether it ended a statement that writes, which SQL Server says in a line of its own.</summary>
    public bool IsTerminated { get; set; }

    /// <summary>Whether it ended a statement that makes or changes a table: all but three undo the open transaction (Changes.sql).</summary>
    public bool IsOfTable { get; set; }

    /// <summary>The line of the batch it is about, from 1; 0 where that isn't known.</summary>
    public int Line { get; set; }

    /// <summary>What is said after it.</summary>
    public IReadOnlyList<SqlFault> Then { get; init; } = [];

    /// <summary>Whether what follows in the batch isn't run either, and an open transaction is undone: as a server told of each (Ends.sql).</summary>
    public bool EndsBatch => Number is Stopped or 241 or 245 or 295 or 293 or 235 or 3623 or 8114 or 8169 or Unanswered or Lost || IsOfTable && Number != Nothing;

    /// <summary>Whether an open transaction is undone with it.</summary>
    public bool Undoes => EndsBatch && Number is not (Stopped or Unanswered or Lost or 1779 or 4902);

    /// <summary>The number of what is refused as this server doesn't do it (<see cref="Refusals"/>): the first of those SQL Server
    /// leaves to others.</summary>
    public const int Unanswered = 50000;

    /// <summary>The number that says of a transaction that it was undone by what the file is on, a full disk or one that can't be read.</summary>
    public const int Lost = 50001;

    /// <summary>The number of what stopped as its client asked, which is told no error for it.</summary>
    public const int Stopped = 0;

    /// <summary>The number of what is dropped and isn't there, which stops nothing after it.</summary>
    public const int Nothing = 3701;

    /// <summary>A key, a rule or an index that can't be made, and what SQL Server says after why.</summary>
    public static SqlFault Unmade(int number, string message) => new(number, message) { Then = [new(1750, "Could not create constraint or index. See previous errors.")] };

    public static SqlFault Overflow(string into) => new(8115, $"Arithmetic overflow error converting expression to data type {into}.");

    public static SqlFault Overflow(string from, string into) => new(8115, $"Arithmetic overflow error converting {from} to data type {into}.");

    public static SqlFault ByZero() => new(8134, "Divide by zero error encountered.");

    public static SqlFault NoColumn(string name) => new(207, $"Invalid column name '{name}'.");

    public static SqlFault NoObject(string name) => new(208, $"Invalid object name '{name}'.");
}
