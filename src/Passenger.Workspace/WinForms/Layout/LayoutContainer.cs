// Ported from dotnet/winforms (MIT), release/10.0:
// src/System.Windows.Forms/System/Windows/Forms/Layout/Containers/ContainerControl.cs (AutoScaleDimensions, AutoScaleMode,
// AutoScaleFactor, GetCurrentAutoScaleDimensions, GetCurrentAutoScaleFactor, LayoutScalingNeeded, OnLayoutResuming,
// OnChildLayoutResuming, OnLayout, PerformNeededAutoScaleOnLayout, PerformAutoScale, Scale, SuspendAllLayout, ResumeAllLayout)
// and src/System.Windows.Forms/System/Windows/Forms/Layout/Containers/AutoScaleMode.cs.
namespace Passenger.Workspace.WinForms.Layout;

/// <summary>What a container scales itself by.</summary>
public enum AutoScaleMode
{
    None,
    Font,
    Dpi,
    Inherit,
}

/// <summary>A form or user control a design shows, which scales what it holds and itself by what its code's dimensions come to
/// now: by its font's, each holder as its own layout resumes, before that holder is laid out; by its screen's, everything as
/// its own layout resumes, so a holder its code laid out before is scaled as it was laid out.</summary>
public sealed class LayoutContainer(string name, ILayoutKind kind, bool anchorLayoutV2, LayoutRectangle bounds) : LayoutControl(name, kind, anchorLayoutV2, bounds)
{
    /// <summary>A screen at 100%, which a design is laid out for.</summary>
    private const float ScreenDpi = 96F;

    private (float Width, float Height) dimensions;
    private AutoScaleMode mode = AutoScaleMode.Inherit;
    private bool scalingNeeded;
    private bool scalingChild;

    /// <summary>What it scales by now: its font's or its screen's dimensions, else those its code gives it.</summary>
    public (float Width, float Height) Dimensions => mode switch
    {
        AutoScaleMode.Font => Kind.FontDimensions ?? dimensions,
        AutoScaleMode.Dpi => (ScreenDpi, ScreenDpi),
        _ => dimensions,
    };

    private FormScale AutoScaleFactor => dimensions is { Width: > 0, Height: > 0 } && Dimensions is var (width, height)
        ? new FormScale(width / dimensions.Width, height / dimensions.Height) : FormScale.None;

    /// <summary>The dimensions its code was written at.</summary>
    public void SetAutoScaleDimensions((float Width, float Height) value)
    {
        dimensions = value;
        if (value != (0, 0))
        {
            LayoutScalingNeeded();
        }
    }

    /// <summary>What it scales by, dimensions given for another way forgotten.</summary>
    public void SetAutoScaleMode(AutoScaleMode value)
    {
        if (value == mode)
        {
            return;
        }
        if (mode != AutoScaleMode.Inherit)
        {
            dimensions = (0, 0);
        }
        mode = value;
        LayoutScalingNeeded();
    }

    private void LayoutScalingNeeded()
    {
        EnableRequiredScaling(true);
        scalingNeeded = true;
        if (LayoutSuspendCount == 0)
        {
            PerformLayout();
        }
    }

    internal override void OnLayoutResuming(bool perform)
    {
        PerformNeededAutoScale();
        base.OnLayoutResuming(perform);
    }

    internal override void OnChildLayoutResuming(LayoutControl child, bool perform)
    {
        base.OnChildLayoutResuming(child, perform);
        if (mode == AutoScaleMode.Font && !scalingChild && !perform && scalingNeeded && AutoScaleFactor is var factor && factor != FormScale.None)
        {
            scalingChild = true;
            try
            {
                child.ScaleBy(factor);
            }
            finally
            {
                scalingChild = false;
            }
        }
    }

    internal override void OnLayout()
    {
        PerformNeededAutoScale();
        base.OnLayout();
    }

    /// <summary>It and what it holds scaled where that is due, every layout held meanwhile and resumed without running.</summary>
    private void PerformNeededAutoScale()
    {
        if (!scalingNeeded)
        {
            return;
        }
        scalingNeeded = false;
        if (mode == AutoScaleMode.None)
        {
            EnableRequiredScaling(false);
            return;
        }
        SuspendAllLayout(this);
        try
        {
            // One whose way is its holder's has dimensions of its own for none.
            if (AutoScaleFactor is var factor && factor != FormScale.None)
            {
                ScaleBy(factor, itself: true);
            }
            dimensions = Dimensions;
        }
        finally
        {
            EnableRequiredScaling(false);
            ResumeAllLayout(this);
        }
    }

    private static void SuspendAllLayout(LayoutControl start)
    {
        start.SuspendLayout();
        foreach (LayoutControl child in start.Controls)
        {
            SuspendAllLayout(child);
        }
    }

    private static void ResumeAllLayout(LayoutControl start)
    {
        foreach (LayoutControl child in start.Controls.ToList())
        {
            ResumeAllLayout(child);
        }
        start.ResumeLayout(perform: false);
    }
}
