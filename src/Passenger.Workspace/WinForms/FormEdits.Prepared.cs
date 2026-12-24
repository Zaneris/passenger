using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>What the classic designer writes into a form at its first change, whatever that is, where the form's code lacks it, as
/// what .NET's own templates write does: its layout held while it is made, its section's comment and Name, and the font or
/// screen its numbers are written at, by which it is scaled on another.</summary>
public static partial class FormEdits
{
    /// <summary>The lines a form's code is to have before an edit is made on it, by the class's name and the scale the drawing
    /// measured in the form's own font (<paramref name="dimensions"/>); none where it has them. A form that holds something
    /// already, written by hand with no layout held, has it held only for an edit that <paramref name="holds"/> something new.</summary>
    public static IReadOnlyList<DesignerChange> Prepared(FormModel model, string name, IReadOnlyList<float>? dimensions, bool holds, Func<string, string> spell)
    {
        if (Localized(model))
        {
            return [];
        }
        int count = model.Statements.Count;
        bool bare = Enumerable.Range(0, count).All(i => model.Owner(i).Length == 0 || model.Statements[i] is { Act: DesignerAct.Create, Target: FormModel.Container });
        bool begins = (bare || holds) && Bracket(model, string.Empty, "SuspendLayout") is null;
        bool ends = (bare || holds) && Bracket(model, string.Empty, "ResumeLayout") is null;
        DesignerStatement? scale = model.ValueOf(string.Empty, "AutoScaleMode")?.Name?.Split('.')[^1] is "Font" or "Dpi" && model.SetAt(string.Empty, "AutoScaleDimensions") is null
            && dimensions is [var across, var down] && (across, down) != (0, 0)
            ? Assigned(string.Empty, "AutoScaleDimensions", new DesignerValue(DesignerValueKinds.New) { Type = spell("System.Drawing.SizeF"), Arguments = [Single(across), Single(down)] }) : null;
        // What makes the form's components stands first; its own section after it.
        int own = Enumerable.Range(0, count).TakeWhile(i => model.Statements[i].Act == DesignerAct.Create || model.Statements[i] is { Act: DesignerAct.Other, Target.Length: > 0 }).Count();
        List<DesignerChange> changes = [];
        if (begins)
        {
            changes.Add(At(own, Called(string.Empty, "SuspendLayout")));
        }
        bool headed = bare && begins && ends;
        if (headed && scale is not null)
        {
            changes.Add(At(own, scale) with { Header = name });
        }
        else if (scale is not null)
        {
            changes.Add(Placed(model, string.Empty, "AutoScaleDimensions", model.Code.Statement(scale)!, hook: false));
        }
        if (headed && model.SetAt(string.Empty, "Name") is null)
        {
            changes.Add(Placed(model, string.Empty, "Name", model.Code.Statement(Assigned(string.Empty, "Name", Literal(name)))!, hook: false));
        }
        if (ends)
        {
            changes.Add(new DesignerChange(DesignerChangeKinds.Insert, count - 1) { Text = model.Code.Statement(Called(string.Empty, "ResumeLayout", Truth(false))) });
        }
        return changes;

        DesignerChange At(int place, DesignerStatement statement) =>
            new(DesignerChangeKinds.Insert, place < count ? place : count - 1) { Text = model.Code.Statement(statement), Before = place < count };
    }
}
