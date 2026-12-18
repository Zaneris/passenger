using Passenger.Core;
using Passenger.Workspace.WinForms;
using Passenger.Workspace.WinForms.Layout;

namespace Passenger.FormStandIns;

/// <summary>A form's code run over Windows Forms' own layout (<see cref="LayoutControl"/>) as its app runs it: each control
/// made at a new one's size, its place, size, dock and anchor set, controls added and layouts held, resumed and performed
/// in the order the code writes them, the form scaled as its layout resumes; then the form shown, and for a trial of an
/// edit every holder laid out besides, as a design surface lays out the form around the edit.</summary>
internal sealed class FormRun
{
    private readonly StandInForm form;
    private readonly Dictionary<string, LayoutControl> controls = new(StringComparer.Ordinal);

    private FormRun(StandInForm form, (int Width, int Height) frame, bool held)
    {
        this.form = form;
        bool second = form.Request.AnchorLayoutV2;
        (int Width, int Height) size = ControlSizes.Pair(form.Root, "Size") ?? (300, 300);
        Root = new LayoutContainer(string.Empty, new RootKind(form, frame, held), second, new LayoutRectangle(0, 0, size.Width - frame.Width, size.Height - frame.Height));
        controls[string.Empty] = Root;
        foreach (string control in form.Components.Where(c => form.KindOf(c).Control))
        {
            (int width, int height) = ControlSizes.FreshSize(form, control);
            controls[control] = new LayoutControl(control, new ControlKind(form, control), second, new LayoutRectangle(0, 0, width, height));
        }
        // A holder's parts (a split container's panels), which no statement adds, held from the start.
        foreach (string part in form.Components.Where(c => controls.ContainsKey(c) && form.HolderOf(c) is { } holder && controls.ContainsKey(holder) && !Added(c)))
        {
            controls[form.HolderOf(part)!].Add(controls[part]);
        }
        for (int i = 0; i < form.Model.Statements.Count; i++)
        {
            Run(form.Model.Statements[i], controls.GetValueOrDefault(Owner(form.Model.Owner(i))), form.Model.MemberOf(i));
        }
        Root.Show();
        if (form.Request.Trial)
        {
            Root.LayOutAll();
        }
    }

    /// <summary>The form, its bounds its client area's.</summary>
    public LayoutContainer Root { get; }

    /// <summary>A control as the form is shown, its bounds in its holder's client area.</summary>
    public LayoutControl Of(string control) => controls[control];

    /// <summary>A form's code run as its app runs it, its window's frame round its client area (<paramref name="frame"/>) and
    /// whether its window is held no smaller than Windows' least.</summary>
    public static FormRun Of(StandInForm form, (int Width, int Height) frame, bool held) => new(form, frame, held);

    private void Run(DesignerStatement statement, LayoutControl? owner, string member)
    {
        if (owner is null)
        {
            return;
        }
        switch (statement.Act, member)
        {
            case (DesignerAct.Assign, "Location") when FormModel.PairOf(statement.Value) is var (x, y):
                owner.SetBounds(new LayoutRectangle(x, y, 0, 0), BoundsSpecified.Location);
                break;
            case (DesignerAct.Assign, "Left") when FormModel.WholeOf(statement.Value) is int left:
                owner.SetBounds(new LayoutRectangle(left, 0, 0, 0), BoundsSpecified.X);
                break;
            case (DesignerAct.Assign, "Top") when FormModel.WholeOf(statement.Value) is int top:
                owner.SetBounds(new LayoutRectangle(0, top, 0, 0), BoundsSpecified.Y);
                break;
            case (DesignerAct.Assign, "Size") when FormModel.PairOf(statement.Value) is var (width, height):
                (int Width, int Height) frame = owner == Root ? ((RootKind)owner.Kind).Frame : (0, 0);
                owner.SetBounds(new LayoutRectangle(0, 0, width - frame.Width, height - frame.Height), BoundsSpecified.Size);
                break;
            case (DesignerAct.Assign, "ClientSize") when FormModel.PairOf(statement.Value) is var (clientWidth, clientHeight):
                (int Width, int Height) border = owner == Root ? (0, 0) : ControlSizes.Adornment(form, owner.Name);
                owner.SetBounds(new LayoutRectangle(0, 0, clientWidth + border.Width, clientHeight + border.Height), BoundsSpecified.Size);
                break;
            case (DesignerAct.Assign, "Dock") when statement.Value is { Name: { } docked } && Enum.TryParse(docked[(docked.LastIndexOf('.') + 1)..], out DockStyle dock):
                owner.SetDock(dock);
                break;
            case (DesignerAct.Assign, "Anchor") when Flags(statement.Value) is { } anchor:
                owner.SetAnchor(anchor);
                break;
            case (DesignerAct.Assign, "Padding"):
                owner.PaddingChanged();
                break;
            case (DesignerAct.Assign, "AutoScaleDimensions") when owner == Root && statement.Value is { Kind: DesignerValueKinds.New, Arguments: [var across, var down] }
                && ControlSizes.Single(across) is { } wide && ControlSizes.Single(down) is { } high:
                Root.SetAutoScaleDimensions((wide, high));
                break;
            case (DesignerAct.Assign, "AutoScaleMode") when owner == Root && statement.Value is { Name: { } scaled } && Enum.TryParse(scaled[(scaled.LastIndexOf('.') + 1)..], out AutoScaleMode mode):
                Root.SetAutoScaleMode(mode);
                break;
            case (DesignerAct.Call, "Controls.Add" or "Controls.AddRange"):
                foreach (string added in Names(statement))
                {
                    if (controls.TryGetValue(added, out LayoutControl? control) && control != owner)
                    {
                        owner.Add(control);
                    }
                }
                break;
            case (DesignerAct.Call, "SuspendLayout"):
                owner.SuspendLayout();
                break;
            case (DesignerAct.Call, "ResumeLayout"):
                owner.ResumeLayout(statement.Arguments is not [{ Kind: DesignerValueKinds.Literal, Text: "false" or "False" }]);
                break;
            case (DesignerAct.Call, "PerformLayout"):
                owner.PerformLayout();
                break;
        }
    }

    /// <summary>The root by its empty name, whichever way the code names it.</summary>
    private static string Owner(string component) => component == FormModel.This ? string.Empty : component;

    /// <summary>Whether a statement adds a control to its holder's Controls.</summary>
    private bool Added(string control) => form.Model.Statements.Where((s, i) => s.Act == DesignerAct.Call && form.Model.MemberOf(i) is "Controls.Add" or "Controls.AddRange")
        .Any(s => Names(s).Contains(control, StringComparer.Ordinal));

    /// <summary>The controls an Add names: its first argument (a table's cells follow it), or an array's items.</summary>
    private static IEnumerable<string> Names(DesignerStatement statement) => (statement.Arguments ?? []) switch
    {
        [{ Kind: DesignerValueKinds.Array, Arguments: { } items }] => items.Where(v => v.Kind == DesignerValueKinds.Name).Select(v => v.Name!),
        [{ Kind: DesignerValueKinds.Name, Name: { } control }, ..] => [control],
        _ => [],
    };

    /// <summary>The edges an Anchor names, ored or cast as the code writes them; none for a value it doesn't name.</summary>
    private static AnchorStyles? Flags(DesignerValue? value) => value switch
    {
        { Kind: DesignerValueKinds.Name, Name: { } name } => Enum.TryParse(name[(name.LastIndexOf('.') + 1)..], out AnchorStyles edge) ? edge : null,
        { Kind: DesignerValueKinds.Or, Arguments: [var left, var right] } => Flags(left) is { } first && Flags(right) is { } second ? first | second : null,
        { Kind: DesignerValueKinds.Cast, Arguments: [var cast] } => Flags(cast),
        _ => null,
    };

    /// <summary>A control of a form as Windows Forms' layout asks it, its kind's answers in its properties as the code gives
    /// them.</summary>
    private sealed class ControlKind(StandInForm form, string control) : ILayoutKind
    {
        public (int Width, int Height) Fit((int Width, int Height) size, FormScale scale) => ControlSizes.Fit(form, control, size, scale);

        public bool SizedAsMade => ControlSizes.Of(form, control, ControlSizes.ComboBox);

        public int? HeightAsMade(int height) => ControlSizes.LineHeight(form, control) is { } line ? Math.Max(height, line + 2) : null;

        public IReadOnlyList<int> Padding(FormScale scale) => ControlSizes.Padding(form, control, scale);

        public LayoutRectangle? DisplayRectangle((int Width, int Height) size, FormScale scale) => ControlSizes.DisplayRectangle(form, control, size, scale);

        public LayoutRectangle Scaled(LayoutRectangle bounds, FormScale scale)
        {
            (bool fixedWidth, bool fixedHeight) = ControlSizes.FixedSides(form, control);
            (int x, int y) = scale.At((bounds.X, bounds.Y));
            ((int Width, int Height) least, (int Width, int Height) most) = ControlSizes.Bounds(form, control, scale);
            (int width, int height) = FormSizes.Constrained(scale.Size((bounds.Width, bounds.Height), ControlSizes.Adornment(form, control), fixedWidth, fixedHeight), least, most);
            return new LayoutRectangle(x, y, width, height);
        }

        // A docked AutoSize label is given the room's width, at its height where its text fits it whole.
        public (int Width, int Height)? PreferredSize((int Width, int Height) room, FormScale scale) =>
            ControlSizes.Sized(form, control, (0, 0), scale) is { } wanted && (room.Width <= 1 || wanted.Width <= room.Width) ? wanted : null;

        public AutoSizeMode? SizedByHolder => null;

        // A text box's and an up-down box's AutoSize is their own, which the layout knows nothing of.
        public bool AutoSize => form.TextOf(control, "AutoSize") == "True" && !ControlSizes.Of(form, control, ControlSizes.TextBoxBase) && !ControlSizes.Of(form, control, ControlSizes.UpDownBase);

        public bool Scrollable => ControlSizes.Of(form, control, ControlSizes.ScrollableControl);

        public (float Width, float Height)? FontDimensions => null;
    }

    /// <summary>The form or user control a design shows, its bounds its client area's: its window held no smaller than
    /// Windows' least round it, its display rectangle its client area within its padding, scaled whole.</summary>
    private sealed class RootKind(StandInForm form, (int Width, int Height) frame, bool held) : ILayoutKind
    {
        public (int Width, int Height) Frame => frame;

        public (int Width, int Height) Fit((int Width, int Height) size, FormScale scale)
        {
            IReadOnlyDictionary<string, int> metrics = form.Facts.Facts.Metrics;
            return !held || !metrics.TryGetValue("Window.Least.Width", out int leastWidth) ? size
                : (Math.Max(size.Width + frame.Width, leastWidth) - frame.Width, Math.Max(size.Height + frame.Height, metrics.GetValueOrDefault("Window.Least.Height")) - frame.Height);
        }

        public int? HeightAsMade(int height) => null;

        public bool SizedAsMade => false;

        public IReadOnlyList<int> Padding(FormScale scale) => ControlSizes.Padding(form, string.Empty, scale);

        public LayoutRectangle? DisplayRectangle((int Width, int Height) size, FormScale scale) =>
            WrittenLayout.RootIs(form, ControlSizes.ScrollableControl) ? ControlSizes.Inside(form, string.Empty, size, scale) : null;

        public LayoutRectangle Scaled(LayoutRectangle bounds, FormScale scale)
        {
            (int width, int height) = scale.Client((bounds.Width, bounds.Height), frame, frame);
            return bounds with { Width = width, Height = height };
        }

        public (int Width, int Height)? PreferredSize((int Width, int Height) room, FormScale scale) => null;

        public AutoSizeMode? SizedByHolder => null;

        public bool AutoSize => false;

        public bool Scrollable => false;

        // The average width of a letter in its font's window face, and that face's height.
        public (float Width, float Height)? FontDimensions =>
            Faces.Of(form.TextOf(string.Empty, "Font"))?.Handled is { ScaleWidth: > 0 } face ? (face.ScaleWidth, face.Height) : null;
    }
}
