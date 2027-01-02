using Passenger.App.State;

namespace Passenger.App.Database;

/// <summary>The marks a folder's shared connections took off again: the file stays in charge, and the person who had seen a
/// connection marked is told once that it no longer is, with a way to mark it again. What they saw last is kept with them,
/// by the connection, whatever its name by then (<see cref="LoginServersState.Marks"/>).</summary>
public sealed partial class DatabaseController
{
    /// <summary>The marks a screen reader was told are gone, by their connections: once, whichever places show it.</summary>
    private readonly HashSet<(Guid Connection, DatabaseMark Mark)> heardGone = [];

    /// <summary>The mark the person last saw on a connection that the folder's shared connections no longer give it; none where
    /// it has it still, where they took it off themselves or closed the notice, and where only they write its connections.</summary>
    public DatabaseMark MarkGone(DatabaseSource source) => apart is not null && apart != kept
        && logins?.Value.Marks.GetValueOrDefault(source.SettingsAccount) is { } seen && seen != source.Mark ? seen : DatabaseMark.None;

    /// <summary>The first connection listed whose mark is gone, null for none.</summary>
    public DatabaseSource? FirstMarkGone => Sources.FirstOrDefault(s => MarkGone(s) != DatabaseMark.None);

    /// <summary>Whether a mark's going is still to be told aloud; told from then on.</summary>
    public bool TellsGone(DatabaseSource source) => heardGone.Add((source.Id, MarkGone(source)));

    /// <summary>Marks a connection again as the person last saw it, in the folder's shared connections.</summary>
    public void MarkAgain(DatabaseSource source)
    {
        if (!Agents() && MarkGone(source) is var gone && gone != DatabaseMark.None)
        {
            SetMark(source, gone);
        }
    }

    /// <summary>Closes the notice that a connection's mark is gone, which then says nothing more of it.</summary>
    public void CloseMarkGone(DatabaseSource source)
    {
        if (!Agents())
        {
            SeeMark(source, source.Mark);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Whether this flow is an agent's, which hears of a mark gone and answers nothing for the person, told so.</summary>
    private bool Agents()
    {
        if (!ByAgent())
        {
            return false;
        }
        AgentAsks.PersonsAlone(Refusals.MarkByThePerson);
        return true;
    }

    /// <summary>Takes each mark the connections have now for seen, but over one that is gone, which waits to be told; one an
    /// earlier Passenger kept in the state folder was seen there.</summary>
    private void SeeMarks()
    {
        if (logins is not { } document || kept is null)
        {
            return;
        }
        DatabaseState own = (apart ?? kept).Value;
        Dictionary<string, DatabaseMark> seen = new(document.Value.Marks);
        foreach (DatabaseSource source in Sources)
        {
            DatabaseMark had = seen.TryGetValue(source.SettingsAccount, out DatabaseMark last) ? last
                : source.Found is not null ? own.FoundMarks.GetValueOrDefault(source.FoundKey) : own.Connections.FirstOrDefault(c => c.Id == source.Id)?.Mark ?? DatabaseMark.None;
            DatabaseMark now = had == DatabaseMark.None ? source.Mark : had;
            if (now != DatabaseMark.None)
            {
                seen[source.SettingsAccount] = now;
            }
        }
        KeepMarks(document, seen);
    }

    /// <summary>Takes a connection's mark as the person has it now, their own change; an agent's is none of theirs.</summary>
    private void SeeMark(DatabaseSource source, DatabaseMark mark)
    {
        if (logins is { } document && !ByAgent())
        {
            heardGone.RemoveWhere(h => h.Connection == source.Id);
            KeepMarks(document, new(document.Value.Marks) { [source.SettingsAccount] = mark });
        }
    }

    private static void KeepMarks(StateDocument<LoginServersState> document, Dictionary<string, DatabaseMark> marks)
    {
        if (marks.Count != document.Value.Marks.Count || marks.Any(m => !document.Value.Marks.TryGetValue(m.Key, out DatabaseMark was) || was != m.Value))
        {
            document.Set((document.Value with { Marks = marks }).Clamped());
        }
    }
}
