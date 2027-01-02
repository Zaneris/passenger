using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>A place of a file something is asked of, held through what is typed there and whichever file is shown by the time the
/// answer comes: what an answer says of the place is read from it, never from the editor in front after a wait.</summary>
internal sealed class AskedPlace(EditorArea editors, OpenDocument document, int offset) : IDisposable
{
    private readonly ChangeTracker typed = new(document.Text);

    public OpenDocument Document => document;

    /// <summary>Where the place is now.</summary>
    public int Offset => Math.Min(typed.MapOffset(offset), document.Text.Snapshot.Length);

    /// <summary>The place, where its file is still the one shown, for what opens there; else null.</summary>
    public int? InSight => editors.Active == document ? Offset : null;

    /// <summary>The name there, or empty where there is none.</summary>
    public string Name => AssistContext.NameAt(document.Text.Snapshot, Offset);

    /// <summary>The symbol named there, as a list asked for from it keeps it (<see cref="AssistContext.Listed"/>).</summary>
    public ToolWindows.ListedSymbol? Listed(Func<string, Words>? titled = null) => AssistContext.Listed(document, Offset, titled);

    public void Dispose() => typed.Dispose();
}
