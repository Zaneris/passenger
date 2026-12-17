// Ported from dotnet/winforms (MIT), release/10.0:
// src/System.Windows.Forms/System/Windows/Forms/Control.cs (SetBounds, SetBoundsCore, UpdateBounds, OnResize, SuspendLayout,
// ResumeLayout, OnLayoutResuming, OnChildLayoutResuming, PerformLayout, AssignParent, InitLayout, InitScaling, RequiredScaling,
// Scale, ScaleControl, ScaleChildControls, the Dock and Padding setters, OnLayout, CreateControl),
// src/System.Windows.Forms/System/Windows/Forms/Control.ControlCollection.cs (Add),
// src/System.Windows.Forms/System/Windows/Forms/Scrolling/ScrollableControl.cs (OnVisibleChanged) and
// src/System.Windows.Forms/System/Windows/Forms/Controls/TextBox/TextBoxBase.cs (AdjustHeight as its window is made).
namespace Passenger.Workspace.WinForms.Layout;

/// <summary>What a form's layout reads of a kind of control, as Windows Forms' own control answers: what a size it is given
/// becomes, the rectangle its holder's default layout lays out its controls in, its bounds scaled, and how it stands when
/// shown.</summary>
public interface ILayoutKind
{
    /// <summary>The size it takes of a size given (ApplyBoundsConstraints, and a height or a size it fixes itself).</summary>
    (int Width, int Height) Fit((int Width, int Height) size, FormScale scale);

    /// <summary>Whether Windows sizes its window as it is made, which lays out its holder though it keeps its size (a combo
    /// box).</summary>
    bool SizedAsMade { get; }

    /// <summary>The height it takes for a moment as its window is made, before its own again (a multi-line text box's, room
    /// for a line of its font at least); none for none.</summary>
    int? HeightAsMade(int height);

    /// <summary>Its padding, scaled by its form's scale, which its holder is laid out again for as it changes.</summary>
    IReadOnlyList<int> Padding(FormScale scale);

    /// <summary>Its display rectangle for its size; none where its holder's layout is not Windows Forms' default one.</summary>
    LayoutRectangle? DisplayRectangle((int Width, int Height) size, FormScale scale);

    /// <summary>Its bounds scaled by the form's scale as it loads (GetScaledBounds).</summary>
    LayoutRectangle Scaled(LayoutRectangle bounds, FormScale scale);

    /// <summary>The size it wants within a room (GetPreferredSize), where it is AutoSize; none where not known.</summary>
    (int Width, int Height)? PreferredSize((int Width, int Height) room, FormScale scale);

    /// <summary>Whether its holder sizes it where it is AutoSize (none for one sizing itself, a label), and how.</summary>
    AutoSizeMode? SizedByHolder { get; }

    /// <summary>Whether it is AutoSize, which its holder docks at the size it wants and lays out again after its own layout.</summary>
    bool AutoSize { get; }

    /// <summary>Whether it lays itself out once shown, as a scrollable control does.</summary>
    bool Scrollable { get; }

    /// <summary>The dimensions its font gives a container that scales by its font; none where its face is not known.</summary>
    (float Width, float Height)? FontDimensions { get; }
}

/// <summary>A control as Windows Forms lays it out: its bounds in its holder's client area, its holder and the controls it
/// holds in their z-order (the front first), its layout held or run as its code asks, and its holder's layout told of each
/// change of it. What its form's scale changes of it is scaled once, as its own layout resumes or its form's does.</summary>
public class LayoutControl
{
    private LayoutRectangle current;
    private bool deferred;
    private bool dirty;
    private bool scalingEnabled = true;
    private BoundsSpecified scaling = BoundsSpecified.All;

    /// <summary>A control as its constructor leaves it, at the size it takes of the one given; whether the second anchor layout
    /// is on its project's choice.</summary>
    public LayoutControl(string name, ILayoutKind kind, bool anchorLayoutV2, LayoutRectangle bounds)
    {
        Name = name;
        Kind = kind;
        AnchorLayoutV2 = anchorLayoutV2;
        Layout = new LayoutProperties { AutoSize = kind.SizedByHolder };
        (int width, int height) = kind.Fit((bounds.Width, bounds.Height), FormScale.None);
        current = bounds with { Width = width, Height = height };
    }

    public string Name { get; }

    public ILayoutKind Kind { get; }

    internal bool AnchorLayoutV2 { get; }

    /// <summary>What it was scaled by, its padding and its least and most sizes with its bounds; none until then.</summary>
    public FormScale Scale { get; private set; } = FormScale.None;

    public LayoutRectangle Bounds => current;

    public LayoutControl? Parent { get; private set; }

    /// <summary>The controls it holds, the front first.</summary>
    public List<LayoutControl> Controls { get; } = [];

    internal LayoutProperties Layout { get; }

    /// <summary>How many times its layout is held: none runs while it is.</summary>
    internal int LayoutSuspendCount { get; private set; }

    /// <summary>Its distances from its holder's edges, as its anchors keep them.</summary>
    internal AnchorInfo? AnchorInfo { get; set; }

    /// <summary>A control it holds waits for its anchor distances until its layout resumes.</summary>
    internal bool ChildControlsNeedAnchorLayout { get; set; }

    /// <summary>Its anchor distances are taken again as its bounds change by code or its holder changes.</summary>
    internal bool ForceAnchorCalculations { get; private set; }

    /// <summary>Its display rectangle; none where its layout is not Windows Forms' default one.</summary>
    internal LayoutRectangle? DisplayRectangle => Kind.DisplayRectangle((current.Width, current.Height), Scale);

    internal bool AutoSize => Kind.AutoSize;

    internal (int Width, int Height)? PreferredSize((int Width, int Height) room) => Kind.PreferredSize(room, Scale);

    public DockStyle Dock => Layout.Dock;

    public AnchorStyles Anchor => Layout.Anchor;

    /// <summary>Which of its bounds its form's scale still has to change; none once scaled, or while no form asks for it.</summary>
    private BoundsSpecified RequiredScaling => scalingEnabled ? scaling : BoundsSpecified.None;

    /// <summary>Its Location or Size given by its code, its anchor distances taken again.</summary>
    public void SetBounds(LayoutRectangle given, BoundsSpecified specified)
    {
        LayoutRectangle wanted = new((specified & BoundsSpecified.X) != 0 ? given.X : current.X, (specified & BoundsSpecified.Y) != 0 ? given.Y : current.Y,
            (specified & BoundsSpecified.Width) != 0 ? given.Width : current.Width, (specified & BoundsSpecified.Height) != 0 ? given.Height : current.Height);
        if (wanted == current)
        {
            scaling |= specified;
            return;
        }
        ForceAnchorCalculations = AnchorLayoutV2;
        try
        {
            SetBoundsCore(wanted, specified);
        }
        finally
        {
            ForceAnchorCalculations = false;
        }
        LayoutTransaction.DoLayout(Parent);
    }

    /// <summary>Its bounds changed by its code or its holder's layout, held to the size it takes: its holder's layout held
    /// meanwhile, its anchor distances taken where its code changed it.</summary>
    internal void SetBoundsCore(LayoutRectangle given, BoundsSpecified specified)
    {
        if (given == current)
        {
            return;
        }
        using SuspendLayoutScope scope = new(Parent);
        try
        {
            Layout.UpdateSpecifiedBounds(current, given, specified);
            (int width, int height) = Kind.Fit((given.Width, given.Height), Scale);
            UpdateBounds(given with { Width = Math.Max(width, 0), Height = Math.Max(height, 0) });
        }
        finally
        {
            scaling |= specified;
            if (Parent is not null)
            {
                DefaultLayout.InitLayout(this, specified);
            }
        }
    }

    private void UpdateBounds(LayoutRectangle changed)
    {
        bool resized = (changed.Width, changed.Height) != (current.Width, current.Height);
        current = changed;
        if (resized)
        {
            // Its own layout, then its holder's.
            LayoutTransaction.DoLayout(this);
            LayoutTransaction.DoLayout(Parent);
        }
    }

    /// <summary>Its Dock set by its code, its own layout held meanwhile.</summary>
    public void SetDock(DockStyle value)
    {
        if (value != Dock)
        {
            using SuspendLayoutScope scope = new(this);
            DefaultLayout.SetDock(this, value);
        }
    }

    public void SetAnchor(AnchorStyles value) => DefaultLayout.SetAnchor(this, value);

    /// <summary>Its Padding set: its holder laid out, then itself, or as the next layout of a control it holds ends where its
    /// own is held.</summary>
    public void PaddingChanged()
    {
        dirty = true;
        using (new LayoutTransaction(Parent))
        {
        }
        if (dirty)
        {
            LayoutTransaction.DoLayout(this);
        }
    }

    /// <summary>A control added to its Controls, behind those it holds: its holder changed, its anchor distances taken, and
    /// every control its holder holds taken again as that holder's layout resumes.</summary>
    public void Add(LayoutControl control)
    {
        if (control.Parent == this)
        {
            return;
        }
        control.Parent?.Controls.Remove(control);
        Controls.Add(control);
        using (new SuspendLayoutScope(this, perform: false))
        {
            control.AssignParent(this);
        }
        DefaultLayout.InitLayout(control, BoundsSpecified.All);
        LayoutTransaction.DoLayout(this);
    }

    private void AssignParent(LayoutControl parent)
    {
        scalingEnabled = parent.scalingEnabled;
        Parent = parent;
        ForceAnchorCalculations = AnchorLayoutV2;
        try
        {
            DefaultLayout.InitLayout(this, BoundsSpecified.All);
        }
        finally
        {
            ForceAnchorCalculations = false;
        }
    }

    public void SuspendLayout() => LayoutSuspendCount++;

    /// <summary>Its layout let go once: at the last, what its container scales as it resumes scaled first, then laid out where
    /// asked for meanwhile and <paramref name="perform"/>; else every control it holds takes its anchor distances again.</summary>
    public void ResumeLayout(bool perform)
    {
        if (LayoutSuspendCount > 0)
        {
            if (LayoutSuspendCount == 1)
            {
                LayoutSuspendCount++;
                try
                {
                    OnLayoutResuming(perform);
                }
                finally
                {
                    LayoutSuspendCount--;
                }
            }
            LayoutSuspendCount--;
            if (LayoutSuspendCount == 0 && deferred && perform)
            {
                PerformLayout();
            }
        }
        if (!perform)
        {
            foreach (LayoutControl child in Controls.ToList())
            {
                DefaultLayout.InitLayout(child, BoundsSpecified.All);
            }
        }
    }

    /// <summary>Its layout about to resume: each container it is in told, the nearest first.</summary>
    internal virtual void OnLayoutResuming(bool perform) => Parent?.OnChildLayoutResuming(this, perform);

    internal virtual void OnChildLayoutResuming(LayoutControl child, bool perform) => Parent?.OnChildLayoutResuming(child, perform);

    /// <summary>Its layout run, or waiting for it to resume where it is held.</summary>
    public void PerformLayout()
    {
        if (LayoutSuspendCount > 0)
        {
            deferred = true;
            return;
        }
        LayoutSuspendCount = 1;
        try
        {
            OnLayout();
        }
        finally
        {
            deferred = false;
            dirty = false;
            LayoutSuspendCount = 0;
            if (Parent is { dirty: true } holder)
            {
                LayoutTransaction.DoLayout(holder);
            }
        }
    }

    internal virtual void OnLayout()
    {
        DefaultLayout.Layout(this);
        if (Kind.AutoSize && Parent is { } holder)
        {
            holder.dirty = true;
        }
    }

    /// <summary>Whether a form's scale may change it and what it holds, taken from its form as that asks to scale.</summary>
    internal void EnableRequiredScaling(bool enable)
    {
        scalingEnabled = enable;
        foreach (LayoutControl child in Controls)
        {
            child.EnableRequiredScaling(enable);
        }
    }

    /// <summary>It and what it holds scaled, its layout held meanwhile, every anchor distance taken again as it resumes; its
    /// own layout asked for at the end, which only a container scaling itself leaves out.</summary>
    internal void ScaleBy(FormScale factor, bool itself = false)
    {
        using (new LayoutTransaction(this, perform: false))
        {
            ScaleControl(factor);
            foreach (LayoutControl child in Controls.ToList())
            {
                child.ScaleBy(factor);
            }
        }
        if (!itself)
        {
            LayoutTransaction.DoLayout(this);
        }
    }

    private void ScaleControl(FormScale factor)
    {
        BoundsSpecified specified = RequiredScaling;
        if (specified != BoundsSpecified.None)
        {
            LayoutRectangle scaled = Kind.Scaled(current, factor);
            bool padded = !Kind.Padding(Scale).SequenceEqual(Kind.Padding(factor));
            Scale = factor;
            if (padded)
            {
                PaddingChanged();
            }
            SetBoundsCore(new LayoutRectangle((specified & BoundsSpecified.X) != 0 ? scaled.X : current.X, (specified & BoundsSpecified.Y) != 0 ? scaled.Y : current.Y,
                (specified & BoundsSpecified.Width) != 0 ? scaled.Width : current.Width, (specified & BoundsSpecified.Height) != 0 ? scaled.Height : current.Height), BoundsSpecified.All);
        }
        scaling = BoundsSpecified.None;
    }

    /// <summary>The form shown: each control's window made from the root down, then the form laid out, and each scrollable
    /// control below it as it comes into view.</summary>
    public void Show()
    {
        MakeWindows(this);
        LayoutTransaction.DoLayout(this);
        foreach (LayoutControl control in Controls.ToList())
        {
            BecomeVisible(control);
        }
    }

    private static void MakeWindows(LayoutControl control)
    {
        if (control.Kind.SizedAsMade)
        {
            LayoutTransaction.DoLayout(control.Parent);
        }
        if (control.Kind.HeightAsMade(control.current.Height) is { } brief && !control.Anchor.HasFlag(AnchorStyles.Top | AnchorStyles.Bottom))
        {
            int own = control.current.Height;
            control.SetBounds(control.current with { Height = brief }, BoundsSpecified.Height);
            control.SetBounds(control.current with { Height = own }, BoundsSpecified.Height);
        }
        foreach (LayoutControl child in control.Controls.ToList())
        {
            MakeWindows(child);
        }
    }

    private static void BecomeVisible(LayoutControl control)
    {
        if (control.Kind.Scrollable)
        {
            LayoutTransaction.DoLayout(control);
        }
        foreach (LayoutControl child in control.Controls.ToList())
        {
            BecomeVisible(child);
        }
    }

    /// <summary>Every holder laid out, the root first, as a design surface lays out the form around an edit.</summary>
    public void LayOutAll()
    {
        PerformLayout();
        foreach (LayoutControl child in Controls.ToList())
        {
            child.LayOutAll();
        }
    }
}
