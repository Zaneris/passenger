using System.Windows.Forms;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>What stands on the surface for a control whose type could not be made: where its code places it, saying nothing of
/// the properties it lacks.</summary>
internal sealed class Absent : Control
{
    public Stop? Stands { get; set; }
}

/// <summary>A control its own code stops: its type's name, which the design lists it by, and why it is not drawn.</summary>
internal sealed record Stop(string Type, DesignerSaid Why);
