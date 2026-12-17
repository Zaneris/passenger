// Ported from dotnet/winforms (MIT), release/10.0:
// src/System.Windows.Forms/System/Windows/Forms/Layout/LayoutTransaction.cs and
// src/System.Windows.Forms/System/Windows/Forms/Control.SuspendLayoutScope.cs.
namespace Passenger.Workspace.WinForms.Layout;

/// <summary>A control's layout held while what changes it runs, then asked for and resumed: performed once its last holder
/// resumes it where asked.</summary>
internal readonly struct LayoutTransaction : IDisposable
{
    private readonly LayoutControl? held;
    private readonly bool perform;

    public LayoutTransaction(LayoutControl? held, bool perform = true)
    {
        this.held = held;
        this.perform = perform;
        held?.SuspendLayout();
        if (perform)
        {
            held?.PerformLayout();
        }
    }

    public void Dispose() => held?.ResumeLayout(perform);

    /// <summary>A control's layout asked for, a change of what it lays out: performed now, or once its layout resumes.</summary>
    public static void DoLayout(LayoutControl? laid) => laid?.PerformLayout();
}

/// <summary>A control's layout held while its bounds change, then resumed, performed where something asked for it meanwhile.</summary>
internal readonly struct SuspendLayoutScope : IDisposable
{
    private readonly LayoutControl? held;
    private readonly bool perform;

    public SuspendLayoutScope(LayoutControl? held, bool perform = true)
    {
        this.held = held;
        this.perform = perform;
        held?.SuspendLayout();
    }

    public void Dispose() => held?.ResumeLayout(perform);
}
