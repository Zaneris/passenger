using System.ComponentModel;
using System.Windows.Forms;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>What stands on the surface for a control whose type could not be made: where its code places it, saying nothing of
/// the properties it lacks.</summary>
internal sealed class Absent : Control
{
    /// <summary>What it stands for, which is none of the control's properties.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Stop? Stands { get; set; }
}

/// <summary>A component its own code stops: its type's name, which the design lists it by, and why it is not drawn.</summary>
/// <param name="Type">Its type's name.</param>
/// <param name="Why">What stops it.</param>
/// <param name="Stands">Whether a box stands for it, as for a control; any other is left out, the line that makes it saying why.</param>
internal sealed record Stop(string Type, DesignerSaid Why, bool Stands = true);
