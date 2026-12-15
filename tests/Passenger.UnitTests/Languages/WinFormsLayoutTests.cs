using Passenger.TestTables;
using Passenger.Workspace.WinForms;
using Passenger.Workspace.WinForms.Layout;

namespace Passenger.UnitTests.Languages;

/// <summary>Windows Forms' layout lifecycle, ported (<see cref="LayoutControl"/>), run as a form's code runs it: what each
/// step of a form's code leaves laid out, held against what Windows Forms' own app leaves.</summary>
public sealed class WinFormsLayoutTests
{
    [Fact]
    public void A_form_s_code_leaves_its_controls_laid_out_as_its_app_leaves_them() => Cases.Each<(string Named, Func<string?> Unlike)>(
    [
        // A panel docked at its form's foot from a written width of 101 keeps its centred button as each anchor layout centres it.
        ("the second anchor layout centres a control by its holder's room", () => Centred(second: true) is (102, 9) ? null : $"{Centred(second: true)}"),
        ("the first anchor layout centres a control by each half", () => Centred(second: false) is (103, 9) ? null : $"{Centred(second: false)}"),
        // A group box lays out what it holds only where its code or its size asks it to; a panel as it is shown.
        ("a group box shown does not lay out what it holds", () => DockedIn(scrollable: false, performed: false) is (0, 0, 75, 23) ? null : $"{DockedIn(false, false)}"),
        ("a group box's code performing its layout lays out what it holds", () => DockedIn(scrollable: false, performed: true) is (0, 0, 200, 23) ? null : $"{DockedIn(false, true)}"),
        ("a panel lays out what it holds as it is shown", () => DockedIn(scrollable: true, performed: false) is (0, 0, 200, 23) ? null : $"{DockedIn(true, false)}"),
        // At half its width, the group box's padding of 3 then 2: laid out at the scaled size 96 wide, laid out at 194 wide and
        // then scaled 97.
        ("a form scaling by its font scales a holder as its layout resumes, before it is laid out", () => Scaled(AutoScaleMode.Font) is (2, 0, 96, 23) ? null : $"{Scaled(AutoScaleMode.Font)}"),
        ("a form scaling by its screen scales a holder as it was laid out at its written size", () => Scaled(AutoScaleMode.Dpi) is (2, 0, 97, 23) ? null : $"{Scaled(AutoScaleMode.Dpi)}"),
        // Its own layout never asked for, then its padding scaled: the panel it holds, laid out as it is shown, has it laid out too.
        ("a group box whose padding its form scales is laid out as what it holds next is", () => Beside(AutoScaleMode.Dpi) is (2, 0, 96, 23) ? null : $"{Beside(AutoScaleMode.Dpi)}"),
        ("a group box nothing changed is not laid out as what it holds is", () => Beside(AutoScaleMode.None) is (0, 0, 75, 23) ? null : $"{Beside(AutoScaleMode.None)}"),
        ("a form scaling by nothing scales nothing", () => Scaled(AutoScaleMode.None) is (3, 0, 194, 23) ? null : $"{Scaled(AutoScaleMode.None)}"),
    ], row => Assert.True(row.Unlike() is null, $"{row.Named}: it is laid out at {row.Unlike()}"), row => row.Named);

    private static (int X, int Y) Centred(bool second)
    {
        LayoutContainer form = new(string.Empty, new Kind(Holds: true), second, new LayoutRectangle(0, 0, 284, 261));
        LayoutControl footer = new("footer", new Kind(Holds: true, Scrollable: true), second, new LayoutRectangle(0, 0, 200, 100));
        LayoutControl button = new("button", new Kind(), second, new LayoutRectangle(0, 0, 75, 23));
        footer.SuspendLayout();
        form.SuspendLayout();
        footer.Add(button);
        footer.SetDock(DockStyle.Bottom);
        footer.SetBounds(new LayoutRectangle(0, 119, 0, 0), BoundsSpecified.Location);
        footer.SetBounds(new LayoutRectangle(0, 0, 101, 41), BoundsSpecified.Size);
        button.SetAnchor(AnchorStyles.None);
        button.SetBounds(new LayoutRectangle(13, 9, 0, 0), BoundsSpecified.Location);
        form.SetBounds(new LayoutRectangle(0, 0, 280, 160), BoundsSpecified.Size);
        form.Add(footer);
        footer.ResumeLayout(false);
        form.ResumeLayout(false);
        form.Show();
        return (button.Bounds.X, button.Bounds.Y);
    }

    private static (int X, int Y, int Width, int Height) DockedIn(bool scrollable, bool performed)
    {
        (LayoutContainer form, LayoutControl holder, LayoutControl docked) = Held(scrollable, inset: 0);
        holder.ResumeLayout(false);
        if (performed)
        {
            holder.PerformLayout();
        }
        form.ResumeLayout(false);
        form.Show();
        return (docked.Bounds.X, docked.Bounds.Y, docked.Bounds.Width, docked.Bounds.Height);
    }

    /// <summary>Where a group box's docked button is in a form written at twice the width its font and its screen have.</summary>
    private static (int X, int Y, int Width, int Height) Scaled(AutoScaleMode mode)
    {
        (LayoutContainer form, LayoutControl holder, LayoutControl docked) = Held(scrollable: false, inset: 3);
        form.SetAutoScaleDimensions((192F, 96F));
        form.SetAutoScaleMode(mode);
        holder.ResumeLayout(false);
        holder.PerformLayout();
        form.ResumeLayout(false);
        form.Show();
        return (docked.Bounds.X, docked.Bounds.Y, docked.Bounds.Width, docked.Bounds.Height);
    }

    /// <summary>Where a group box's docked button is, its layout never performed by its code, as a panel it holds beside is shown.</summary>
    private static (int X, int Y, int Width, int Height) Beside(AutoScaleMode mode)
    {
        (LayoutContainer form, LayoutControl holder, LayoutControl docked) = Held(scrollable: false, inset: 3);
        holder.Add(new LayoutControl("beside", new Kind(Holds: true, Scrollable: true), anchorLayoutV2: false, new LayoutRectangle(0, 50, 40, 20)));
        form.SetAutoScaleDimensions((192F, 96F));
        form.SetAutoScaleMode(mode);
        holder.ResumeLayout(false);
        form.ResumeLayout(false);
        form.Show();
        return (docked.Bounds.X, docked.Bounds.Y, docked.Bounds.Width, docked.Bounds.Height);
    }

    /// <summary>A form holding a 200 by 100 holder, whose display rectangle stands in from its sides, holding a button docked
    /// across its top, each layout held as a form's code holds it.</summary>
    private static (LayoutContainer Form, LayoutControl Holder, LayoutControl Docked) Held(bool scrollable, int inset)
    {
        LayoutContainer form = new(string.Empty, new Kind(Holds: true), anchorLayoutV2: false, new LayoutRectangle(0, 0, 400, 300));
        LayoutControl holder = new("holder", new Kind(Holds: true, Scrollable: scrollable, Inset: inset), anchorLayoutV2: false, new LayoutRectangle(0, 0, 200, 100));
        LayoutControl docked = new("docked", new Kind(), anchorLayoutV2: false, new LayoutRectangle(0, 0, 75, 23));
        holder.SuspendLayout();
        form.SuspendLayout();
        holder.Add(docked);
        docked.SetDock(DockStyle.Top);
        form.Add(holder);
        return (form, holder, docked);
    }

    /// <summary>A plain kind: a holder's display rectangle its size in from each side, its bounds scaled from the corner.</summary>
    private sealed record Kind(bool Holds = false, bool Scrollable = false, int Inset = 0) : ILayoutKind
    {
        public (int Width, int Height) Fit((int Width, int Height) size, FormScale scale) => size;

        public bool SizedAsMade => false;

        public int? HeightAsMade(int height) => null;

        public IReadOnlyList<int> Padding(FormScale scale) => scale.Sides([Inset, 0, Inset, 0]);

        public LayoutRectangle? DisplayRectangle((int Width, int Height) size, FormScale scale) =>
            Holds ? new LayoutRectangle(Padding(scale)[0], 0, size.Width - (2 * Padding(scale)[0]), size.Height) : null;

        public LayoutRectangle Scaled(LayoutRectangle bounds, FormScale scale)
        {
            (int x, int y) = scale.At((bounds.X, bounds.Y));
            (int width, int height) = scale.Size((bounds.Width, bounds.Height), (0, 0), fixedWidth: false, fixedHeight: false);
            return new LayoutRectangle(x, y, width, height);
        }

        public (int Width, int Height)? PreferredSize((int Width, int Height) room, FormScale scale) => null;

        public AutoSizeMode? SizedByHolder => null;

        public bool AutoSize => false;

        public (float Width, float Height)? FontDimensions => (96F, 96F);
    }
}
