using System.Globalization;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>What Windows Forms' scaling makes of a form's controls besides their bounds, once an edit changes what it scales by
/// (the form's or a container's font, how the form scales), written as the classic designer writes it.</summary>
public static partial class FormEdits
{
    /// <summary>What an edit's layout scaled otherwise of the form's controls, by their values as laid out before it and after
    /// it: a margin, a padding (one side where all four are alike), a least or most size written where it changed, the
    /// scale dimensions a container's code sets as it scales by now, the form's client size; but where the edit's own changes
    /// (<paramref name="made"/>) write those lines. A type the code writes nowhere yet named as <paramref name="spell"/> names it.</summary>
    public static IReadOnlyList<DesignerChange> Rescaled(FormModel model, IReadOnlyList<DesignedBox> before, IReadOnlyList<DesignedBox> after, IReadOnlyList<DesignerChange> made,
        Func<string, string> spell)
    {
        HashSet<int> written = [.. made.Where(c => c.Kind is DesignerChangeKinds.Replace or DesignerChangeKinds.Remove).Select(c => c.At)];
        List<DesignerChange> changes = [];
        foreach (string component in model.Components)
        {
            if (before.FirstOrDefault(b => b.Field == component) is not { Scaling: { } was } drawn || after.FirstOrDefault(b => b.Field == component) is not { Scaling: { } now } laid)
            {
                continue;
            }
            changes.AddRange(Changed(component, "Margin", was.Margin, now.Margin, "System.Windows.Forms.Padding"));
            changes.AddRange(Changed(component, "Padding", was.Padding, now.Padding, "System.Windows.Forms.Padding"));
            changes.AddRange(Changed(component, "MinimumSize", was.Least, now.Least, "System.Drawing.Size"));
            changes.AddRange(Changed(component, "MaximumSize", was.Most, now.Most, "System.Drawing.Size"));
            if (was.Dimensions is [var width, var height] && now.Dimensions is [var across, var down] && (width, height) != (across, down) && (across, down) != (0, 0)
                && (model.ValueOf(component, "AutoScaleDimensions")?.Type ?? (component.Length == 0 ? spell("System.Drawing.SizeF") : null)) is { } dimensions)
            {
                changes.AddRange(Given(model, component, "AutoScaleDimensions", new DesignerValue(DesignerValueKinds.New) { Type = dimensions, Arguments = [Single(across), Single(down)] }));
            }
            if (component.Length == 0 && (drawn.ClientWidth, drawn.ClientHeight) is (double wide, double high) && (laid.ClientWidth, laid.ClientHeight) is (double widened, double heightened)
                && (wide, high) != (widened, heightened) && model.ValueOf(component, "ClientSize") is { Type: { } client })
            {
                changes.AddRange(Given(model, component, "ClientSize", FormModel.Pair(client, (int)widened, (int)heightened)));
            }
        }
        return [.. changes.Where(c => c.Kind != DesignerChangeKinds.Replace || !written.Contains(c.At))];

        // A padding of four equal sides is written as one, as its converter writes a padding read from code.
        IEnumerable<DesignerChange> Changed(string component, string property, IReadOnlyList<int> was, IReadOnlyList<int> now, string type) =>
            was.SequenceEqual(now) ? []
                : Given(model, component, property, new DesignerValue(DesignerValueKinds.New)
                {
                    Type = model.ValueOf(component, property)?.Type ?? spell(type), Arguments = [.. (now is [var all, _, _, _] && now.All(n => n == all) ? [all] : now).Select(FormModel.Number)],
                });
    }

    /// <summary>A float as code writes it, its shortest text that reads back the same.</summary>
    private static DesignerValue Single(float value) => new(DesignerValueKinds.Literal) { Type = "float", Text = value.ToString("R", CultureInfo.InvariantCulture) };
}
