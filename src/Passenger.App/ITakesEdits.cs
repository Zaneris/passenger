namespace Passenger.App;

/// <summary>A control that takes some of the editor's actions on what is chosen in it while it has the keys (a table's cells,
/// memory's bytes), asked for by a menu, Find Action or an agent as by its keys.</summary>
public interface ITakesEdits
{
    /// <summary>Whether an action of the editor's is one it takes.</summary>
    bool Takes(string action);

    void Execute(string action);
}
