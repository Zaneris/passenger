namespace Passenger.Win32;

/// <summary>The keys where its items stand in groups: they go from row to row within a group, and between two groups over the heading of the second, which chooses all that is under it.</summary>
internal unsafe partial class ListView
{
    /// <summary>The group whose heading the keys are at, by its place among them, while they are at no item.</summary>
    private int headed = -1;

    /// <summary>Where a key goes from an item or a heading: to an item, or to the heading of a block; neither where it goes nowhere.</summary>
    private readonly record struct Way(int? Item, int? Heading);

    private void KeyInGroups(int key, bool shift, bool control)
    {
        ListViewLayout at = Layout;
        if (headed >= 0 && Kind != ListViewStyle.Details && key is VirtualKey.Left or VirtualKey.Right && Groups.ElementAtOrDefault(headed) is { } folds)
        {
            Fold(folds, key == VirtualKey.Left);
            return;
        }
        bool isHeaded = headed >= 0, isNew = !isHeaded && !Holds(focused);
        Way to = NextInGroups(at, key);
        if (to.Heading is { } block)
        {
            ChooseHeaded(at, block, shift, control);
        }
        else if (to.Item is { } item)
        {
            if (shift)
            {
                ChooseTo(item, adds: control);
            }
            else if (control)
            {
                Set(item, Focused, Focused);
            }
            else
            {
                // Also one that is chosen already is chosen anew.
                ChooseAlone(item, again: isHeaded || !ChoosesOne);
            }
            Reveal(item);
        }
        else if (isNew && key is >= VirtualKey.Left and <= VirtualKey.Down)
        {
            Set(0, Focused, Focused);
        }
    }

    private Way NextInGroups(ListViewLayout at, int key)
    {
        int here = Holds(focused) ? focused : 0, place = at.PlaceOf(here), row = at.RowOf(place);
        int heading = Holds(focused) ? -1 : at.BlockOf(headed), block = heading >= 0 ? heading : at.BlockAt(place);
        if (at.Rows == 0 && key is VirtualKey.End or VirtualKey.PageUp or VirtualKey.PageDown)
        {
            return default;
        }
        switch (key)
        {
            case VirtualKey.Home when at.Rows == 0:
                return new Way(null, 0);
            case VirtualKey.Home:
                return heading >= 0 || at.Blocks(0).IsFolded ? new Way(null, 0) : new Way(at.At(0), null);
            case VirtualKey.End:
                return new Way(FirstOf(at.Rows - 1), null);
            case VirtualKey.Left or VirtualKey.Right when heading < 0:
                int beside = place + (key == VirtualKey.Left ? -1 : 1);
                (int from, int to) = at.InRow(row);
                return beside >= from && beside < to ? new Way(at.At(beside), null) : default;
            case VirtualKey.Down when heading >= 0:
                return !at.Blocks(block).IsFolded ? new Way(at.At(at.Blocks(block).From), null) : block + 1 < at.BlockCount ? new Way(null, block + 1) : default;
            case VirtualKey.Down:
                return row + 1 < at.Rows && at.InRow(row + 1).From < at.Blocks(block).To ? new Way(Beside(at, here, row + 1), null) : block + 1 < at.BlockCount ? new Way(null, block + 1) : default;
            case VirtualKey.Up when heading >= 0:
                return block == 0 ? default : at.Blocks(block - 1).IsFolded ? new Way(null, block - 1) : new Way(FirstOf(at.RowOf(at.Blocks(block - 1).To - 1)), null);
            case VirtualKey.Up:
                return row > 0 && at.InRow(row - 1).From >= at.Blocks(block).From ? new Way(Beside(at, here, row - 1), null) : new Way(null, block);
            case VirtualKey.PageUp when heading == 0:
                return default;
            case VirtualKey.PageUp or VirtualKey.PageDown:
                int top = heading >= 0 ? at.Blocks(block).Head.Top : at.TopOf(row), wanted = top + ((key == VirtualKey.PageUp ? -1 : 1) * (Client.Height - at.Header));
                if (wanted < at.TopOf(0))
                {
                    return new Way(null, 0);
                }
                return wanted >= at.TopOf(at.Rows - 1) + at.Cell.Height ? new Way(FirstOf(at.Rows - 1), null) : new Way(Beside(at, here, at.RowBefore(wanted)), null);
            default:
                return default;
        }

        int FirstOf(int row) => at.At(at.InRow(row).From);
    }

    /// <summary>The keys come to a heading: all under it is chosen, from the last to the first, which is what choosing goes on from; with Shift all up to them as well, with Control nothing.
    /// Where one may be chosen it is the first.</summary>
    private void ChooseHeaded(ListViewLayout at, int block, bool shift, bool control)
    {
        (int group, int from, int to, Rect head, _, _, _, _) = at.Blocks(block);
        int first = at.At(from);
        if (shift)
        {
            ChooseTo(first, adds: control);
        }
        else if (!control)
        {
            Let();
        }
        if (shift || !control)
        {
            for (int place = ChoosesOne ? from : to - 1; place >= from; place--)
            {
                Set(at.At(place), Selected, Selected);
            }
            anchor = shift ? anchor : first;
        }
        if (Holds(focused))
        {
            Set(focused, 0, Focused);
        }
        headed = group;
        int shown = head.Top - at.Header;
        shownDown = shown < shownDown ? shown : Math.Max(shownDown, shown + head.Height - (Client.Height - at.Header));
        Moved();
    }
}
