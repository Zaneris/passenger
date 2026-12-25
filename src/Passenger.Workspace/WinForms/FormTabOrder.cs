using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>The order the Tab key goes through a form's controls, numbered anew by pressing them in turn: each pressed takes the
/// next number among those its holder holds, from 0, and those of that holder not pressed follow in the order they had. A
/// holder none of whose controls was pressed keeps its numbers.</summary>
public sealed class FormTabOrder
{
    /// <summary>The controls pressed, in turn, whatever holder each is in.</summary>
    private readonly List<string> pressed = [];

    /// <summary>Whether a component has a number: a control in a holder, but for a part of its holder's own (a split container's
    /// panel).</summary>
    public static bool Numbers(DesignedBox box) => box is { TabPlace: not null, Parent: not null } && !box.Field.Contains('.');

    /// <summary>Whether a control was pressed, and has its number.</summary>
    public bool Has(string field) => pressed.Contains(field);

    /// <summary>A control pressed: given the next number of its holder's; the one pressed last gives its number back, any other
    /// that has one keeps it.</summary>
    public void Press(string field)
    {
        if (pressed.Count > 0 && pressed[^1] == field)
        {
            TakeBack();
        }
        else if (!pressed.Contains(field))
        {
            pressed.Add(field);
        }
    }

    /// <summary>The number given last taken back.</summary>
    public void TakeBack()
    {
        if (pressed.Count > 0)
        {
            pressed.RemoveAt(pressed.Count - 1);
        }
    }

    /// <summary>Every numbered control's number among its holder's, as it is now.</summary>
    public IReadOnlyDictionary<string, int> Places(IReadOnlyList<DesignedBox> boxes)
    {
        Dictionary<string, int> places = new(StringComparer.Ordinal);
        foreach (IGrouping<string?, DesignedBox> held in boxes.Where(Numbers).GroupBy(b => b.Parent))
        {
            bool anew = held.Any(b => Has(b.Field));
            int next = 0;
            // Those alike in number are gone through in the order their holder has them, front first, as Windows Forms goes.
            foreach (DesignedBox box in held.OrderBy(b => Has(b.Field) ? pressed.IndexOf(b.Field) : int.MaxValue).ThenBy(b => b.TabPlace))
            {
                places[box.Field] = anew ? next++ : box.TabPlace!.Value;
            }
        }
        return places;
    }

    /// <summary>A control's number after those of the controls holding it ("2.0" for the first in the third), as it is shown.</summary>
    public static string Shown(IReadOnlyList<DesignedBox> boxes, IReadOnlyDictionary<string, int> places, string field)
    {
        List<int> path = [];
        for (DesignedBox? at = boxes.FirstOrDefault(b => b.Field == field); at is not null; at = boxes.FirstOrDefault(b => b.Field == at.Parent && b.Parent is not null))
        {
            if (places.TryGetValue(at.Field, out int place))
            {
                path.Insert(0, place);
            }
        }
        return string.Join('.', path);
    }

    /// <summary>The edit that gives the controls their numbers; null where none changes.</summary>
    public DesignEdit? Edit(IReadOnlyList<DesignedBox> boxes)
    {
        IReadOnlyDictionary<string, int> places = Places(boxes);
        List<DesignEdit> each = [.. boxes.Where(b => places.TryGetValue(b.Field, out int place) && place != b.TabPlace)
            .Select(b => new DesignEdit(DesignEditKinds.TabOrder) { Components = [b.Field], X = places[b.Field] })];
        return each.Count == 0 ? null : new DesignEdit(DesignEditKinds.TabOrder) { Components = [.. each.Select(e => e.Components[0])], Each = each };
    }
}
