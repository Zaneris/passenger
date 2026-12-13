using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>A design's edits made on its model as the classic designer makes them, each as the code it changes, placed by the
/// model's statements (<see cref="DesignerChange"/>): a property given its value where the code sets it, else in its
/// component's section at its place by name (a section begun under its comment where the component has none), its events
/// after its properties; a control taken out with every statement naming it and what it holds; one brought to the front or
/// sent to the back as its holder's Controls add it. Null where the model cannot make an edit as the designer would, what
/// Windows Forms' own layout or the form's resources decide (a docked control's place, an auto-sized one's size, a
/// localizable form's values), which the drawing's designer makes instead.</summary>
public static class FormEdits
{
    /// <summary>Controls moved by a distance in their holders.</summary>
    public static IReadOnlyList<DesignerChange>? Move(FormModel model, IReadOnlyList<string> moved, int dx, int dy)
    {
        List<DesignerChange> changes = [];
        foreach (string component in moved)
        {
            if (component.Length == 0 || Laid(model, component) || model.ValueOf(component, "Location") is not { } location
                || FormModel.PairOf(location) is not { } at)
            {
                return null;
            }
            changes.AddRange(Given(model, component, "Location", FormModel.Pair(location.Type!, at.First + dx, at.Second + dy)));
        }
        return changes;
    }

    /// <summary>A control given a place in its holder's client area and a size, or the root a size (its client area's,
    /// where its code sizes that).</summary>
    public static IReadOnlyList<DesignerChange>? Resize(FormModel model, string component, int x, int y, int width, int height)
    {
        if (component.Length == 0)
        {
            string? sized = model.SetAt(string.Empty, "ClientSize") is not null ? "ClientSize" : model.SetAt(string.Empty, "Size") is not null ? "Size" : null;
            return sized is null ? null : Given(model, string.Empty, sized, FormModel.Pair(model.ValueOf(string.Empty, sized)!.Type!, width, height));
        }
        if (Laid(model, component) || Sized(model, component) || model.ValueOf(component, "Location") is not { Type: { } point })
        {
            return null;
        }
        string size = model.ValueOf(component, "Size")?.Type ?? (point.EndsWith("Point", StringComparison.Ordinal) ? point[..^"Point".Length] + "Size" : "Size");
        return [.. Given(model, component, "Location", FormModel.Pair(point, x, y)), .. Given(model, component, "Size", FormModel.Pair(size, width, height))];
    }

    /// <summary>Controls taken out with what they hold: every statement making, setting, hooking or adding any of them, an
    /// item of an array of others taken out of it, their fields, and a holder's layout brackets once it holds nothing (its
    /// PerformLayout once no control it holds sizes itself).</summary>
    public static IReadOnlyList<DesignerChange>? Delete(FormModel model, IReadOnlyList<string> deleted)
    {
        if (deleted.Any(c => c.Length == 0 || c.Contains('.') || model.ParentOf(c) is null) || Localized(model))
        {
            return null;
        }
        HashSet<string> gone = [.. deleted.SelectMany(model.Within)];
        // A value read from the form's resources goes from its .resx too, which an edit of its code alone misses.
        if (Enumerable.Range(0, model.Statements.Count).Any(i => gone.Contains(model.Owner(i)) && model.ReadsLocal(model.Statements[i].Value)))
        {
            return null;
        }
        List<DesignerChange> changes = [];
        for (int i = 0; i < model.Statements.Count; i++)
        {
            DesignerStatement statement = model.Statements[i];
            if (gone.Contains(model.Owner(i)) || gone.Contains(statement.Target))
            {
                changes.Add(new DesignerChange(DesignerChangeKinds.Remove, i));
                continue;
            }
            if (!gone.Any(g => FormModel.Names(statement.Value, g) || (statement.Arguments ?? []).Any(a => FormModel.Names(a, g))))
            {
                continue;
            }
            // An array naming others keeps them: the statement written again without those taken out.
            if (statement is { Act: DesignerAct.Call, Arguments: [{ Kind: DesignerValueKinds.Array, Arguments: { } items } array] }
                && items.Where(v => !gone.Any(g => FormModel.Names(v, g))).ToList() is { Count: > 0 } kept)
            {
                changes.Add(new DesignerChange(DesignerChangeKinds.Replace, i) { Text = model.Code.Statement(statement with { Arguments = [array with { Arguments = kept }] }) });
                continue;
            }
            changes.Add(new DesignerChange(DesignerChangeKinds.Remove, i));
        }
        foreach (string holder in deleted.Select(c => model.ParentOf(c)!).Where(h => !gone.Contains(h)).Distinct())
        {
            List<string> left = [.. model.ControlsOf(holder).Where(c => !gone.Contains(c))];
            bool sizing = left.Any(c => model.ValueOf(c, "AutoSize") is { Kind: DesignerValueKinds.Literal, Text: "true" });
            for (int i = 0; i < model.Statements.Count; i++)
            {
                string called = model.MemberOf(i);
                if (model.Owner(i) == holder && model.Bracketing(i) && called is "SuspendLayout" or "ResumeLayout" or "PerformLayout"
                    && (left.Count == 0 && holder.Length > 0 || called == "PerformLayout" && !sizing && !HoldsItems(model, holder)))
                {
                    changes.Add(new DesignerChange(DesignerChangeKinds.Remove, i));
                }
            }
        }
        for (int i = 0; i < model.Fields.Count; i++)
        {
            if (gone.Contains(model.Fields[i].Name))
            {
                changes.Add(new DesignerChange(DesignerChangeKinds.Undeclare, i));
            }
        }
        return changes;
    }

    /// <summary>A control brought in front of the others its holder holds, or sent behind them: its line adding it to its
    /// holder's Controls made first or last of those lines.</summary>
    public static IReadOnlyList<DesignerChange>? Order(FormModel model, string component, bool front)
    {
        if (model.ParentOf(component) is not { } holder)
        {
            return null;
        }
        List<int> adds = [.. Enumerable.Range(0, model.Statements.Count).Where(i => model.Statements[i].Act == DesignerAct.Call && model.Owner(i) == holder
            && model.MemberOf(i) is "Controls.Add" or "Controls.AddRange")];
        if (adds.Any(i => model.MemberOf(i) == "Controls.AddRange") || adds.FindIndex(i => model.Statements[i].Arguments is [{ Name: var added }, ..] && added == component) is not (>= 0 and var at))
        {
            return null;
        }
        int line = adds[at];
        if (line == (front ? adds[0] : adds[^1]))
        {
            return [];
        }
        string text = model.Code.Statement(model.Statements[line])!;
        return [new DesignerChange(DesignerChangeKinds.Remove, line), new DesignerChange(DesignerChangeKinds.Insert, front ? adds[0] : adds[^1]) { Text = text, Before = front }];
    }

    /// <summary>A component's property given a value: its statement written again where the code sets it otherwise, else one
    /// made at its place in the component's section; none where the code sets it so already.</summary>
    public static IReadOnlyList<DesignerChange> Given(FormModel model, string component, string property, DesignerValue value)
    {
        int dot = component.IndexOf('.');
        DesignerStatement made = dot < 0
            ? new DesignerStatement(DesignerAct.Assign, component, property, 0) { Value = value }
            : new DesignerStatement(DesignerAct.Assign, component[..dot], $"{component[(dot + 1)..]}.{property}", 0) { Value = value };
        string text = model.Code.Statement(made)!;
        if (model.SetAt(component, property) is int at)
        {
            return model.Code.Statement(model.Statements[at]) == text ? [] : [new DesignerChange(DesignerChangeKinds.Replace, at) { Text = text }];
        }
        return [Placed(model, component, property, text, hook: false)];
    }

    /// <summary>A new statement of a component's placed as the designer orders its section: a property or a collection's
    /// call before the first of them it sorts before, else after the last of them; an event among its events likewise,
    /// after the properties; a section begun under its comment after the sections of the components made before it.</summary>
    private static DesignerChange Placed(FormModel model, string component, string key, string text, bool hook)
    {
        IReadOnlyList<int> section = model.SectionOf(component);
        List<int> kind = [.. section.Where(i => (model.Statements[i].Act == DesignerAct.Hook) == hook)];
        if (kind.FirstOrDefault(i => FormModel.Compare(hook ? model.MemberOf(i) : model.KeyOf(i), key) > 0, -1) is int later and >= 0)
        {
            return new DesignerChange(DesignerChangeKinds.Insert, later) { Text = text, Before = true };
        }
        if (kind.Count > 0)
        {
            return new DesignerChange(DesignerChangeKinds.Insert, kind[^1]) { Text = text };
        }
        if (section.Count > 0)
        {
            return hook ? new DesignerChange(DesignerChangeKinds.Insert, section[^1]) { Text = text } : new DesignerChange(DesignerChangeKinds.Insert, section[0]) { Text = text, Before = true };
        }
        int place = model.Components.ToList().IndexOf(component);
        HashSet<string> before = [.. model.Components.Take(place)];
        int after = Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => before.Contains(model.Owner(i)) && model.SectionOf(model.Owner(i)).Contains(i), -1);
        if (after < 0)
        {
            after = Enumerable.Range(0, model.Statements.Count).LastOrDefault(i => model.Statements[i].Section is null, -1);
        }
        return new DesignerChange(DesignerChangeKinds.Insert, after) { Text = text, Header = component.Length == 0 ? null : component };
    }

    /// <summary>Whether Windows Forms' layout places a control rather than its Location: docked, or held by a layout panel.</summary>
    private static bool Laid(FormModel model, string component) =>
        model.ValueOf(component, "Dock") is not null || Localized(model)
        || model.ParentOf(component) is { } holder && model.TypeOf(holder) is { } type && (type.EndsWith("FlowLayoutPanel", StringComparison.Ordinal) || type.EndsWith("TableLayoutPanel", StringComparison.Ordinal));

    /// <summary>Whether Windows Forms sizes a control rather than its Size: sized to its content, or held to a least or most size.</summary>
    private static bool Sized(FormModel model, string component) =>
        model.ValueOf(component, "AutoSize") is { Kind: DesignerValueKinds.Literal, Text: "true" }
        || model.SetAt(component, "MinimumSize") is not null || model.SetAt(component, "MaximumSize") is not null;

    /// <summary>Whether the form keeps values in its .resx through a resource manager, which an edit of its code alone misses.</summary>
    private static bool Localized(FormModel model) => Enumerable.Range(0, model.Statements.Count).Any(model.CallsLocal);

    /// <summary>Whether a component holds items its layout places (a strip's), which its PerformLayout lays out.</summary>
    private static bool HoldsItems(FormModel model, string component) =>
        Enumerable.Range(0, model.Statements.Count).Any(i => model.Owner(i) == component && model.MemberOf(i) is "Items.AddRange" or "Items.Add");
}
