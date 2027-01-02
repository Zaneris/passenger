using System.Globalization;
using static Win32Asks.Native;
using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What Windows Forms' list views choose, show and tell their program of as a person uses them by the system's own keys and mouse (SendInput). Windows
/// holds a list's thread in a loop of its own while a button is down on it, so all that the mouse does comes from a thread of its own.</summary>
internal static class Views
{
    private const ushort F2 = 0x71;
    private const int Apart = 700, LettersApart = 3000;

    /// <summary>How far a mouse goes for what it holds to be dragged.</summary>
    private const int Dragged = 24;

    /// <summary>Until a label pressed a second time is written in: no double press may come any more.</summary>
    private const int Writes = 90;

    public static void Ask()
    {
        using Form form = new() { Text = "Views", StartPosition = FormStartPosition.Manual, Location = new Point(200, 60), ClientSize = new Size(620, 760), TopMost = true };
        ListView rows = Made("rows", new Rectangle(10, 10, 290, 130), View.Details);
        ListView whole = Made("whole", new Rectangle(310, 10, 290, 130), View.Details);
        (whole.FullRowSelect, whole.MultiSelect, whole.HideSelection) = (true, false, true);
        ListView checks = Made("checks", new Rectangle(10, 150, 290, 130), View.Details);
        (checks.CheckBoxes, checks.FullRowSelect) = (true, true);
        ListView icons = Made("icons", new Rectangle(310, 150, 290, 130), View.LargeIcon);
        ListView small = Made("small", new Rectangle(10, 290, 290, 110), View.SmallIcon);
        ListView listed = Made("listed", new Rectangle(310, 290, 290, 110), View.List);
        ListView written = Made("written", new Rectangle(10, 410, 290, 130), View.Details);
        written.LabelEdit = true;
        ListView asked = new() { Name = "asked", Bounds = new Rectangle(310, 410, 290, 130), View = View.Details, VirtualMode = true, VirtualListSize = 1000, FullRowSelect = true };
        asked.Columns.Add("Name", 90);
        asked.Columns.Add("Size", 60, HorizontalAlignment.Right);
        asked.RetrieveVirtualItem += (_, told) => told.Item = new ListViewItem([$"Row {told.ItemIndex}", $"{told.ItemIndex * 10}"]);
        asked.SearchForVirtualItem += (_, told) => Log.Add($"search:{told.Text}");
        ListView sorted = Made("sorted", new Rectangle(10, 550, 290, 60), View.Details);
        ListView grouped = Made("grouped", new Rectangle(310, 550, 290, 60), View.Details);
        ListView turned = Made("turned", new Rectangle(10, 620, 290, 130), View.Details);
        turned.Items[1].Text = "A name wider than its column, whatever that is";
        ListView[] all = [rows, whole, checks, icons, small, listed, written, asked, sorted, grouped, turned];
        form.Controls.AddRange(all);
        foreach (ListView each in all)
        {
            Hears(each);
            each.ItemSelectionChanged += (_, told) => Log.Add($"{(told.IsSelected ? "chosen" : "let go")}:{told.ItemIndex}");
            each.SelectedIndexChanged += (_, _) => Log.Add($"index:{Numbered(each)}");
            each.ItemActivate += (_, _) => Log.Add("activated");
            each.ColumnClick += (_, told) => Log.Add($"column:{told.Column}");
            each.ColumnWidthChanged += (_, told) => Log.Add($"width:{told.ColumnIndex}:{each.Columns[told.ColumnIndex].Width}");
            each.ItemDrag += (_, told) => Log.Add($"drag:{((ListViewItem)told.Item!).Index}:{told.Button}");
            each.ItemCheck += (_, told) => Log.Add($"check:{told.Index}:{told.NewValue}");
            each.ItemChecked += (_, told) => Log.Add($"checked:{told.Item.Index}:{told.Item.Checked}");
            each.BeforeLabelEdit += (_, told) => Log.Add($"writes:{told.Item}");
            each.AfterLabelEdit += (_, told) => Log.Add($"wrote:{told.Item}:{told.Label ?? "nothing"}");
            each.VirtualItemsSelectionRangeChanged += (_, told) => Log.Add($"range:{told.StartIndex}-{told.EndIndex}:{told.IsSelected}");
        }
        form.Show();
        form.Activate();
        Tidies = Reselected;
        Rows(rows);
        Heads(rows);
        Whole(whole);
        Checks(checks);
        foreach (ListView each in new[] { icons, small, listed })
        {
            Cells(each);
        }
        Written(written);
        Asked(asked);
        Sorted(sorted);
        Grouped(grouped);
        Turned(turned);
        Tidies = () => { };
    }

    /// <summary>One list shown in one view after another, as a program's View menu does: where its items stand then, and how far the ground of one chosen reaches.</summary>
    private static void Turned(ListView turned)
    {
        Now(turned);
        turned.FindForm()!.ActiveControl = null;
        turned.HideSelection = false;
        turned.Items[1].Selected = true;
        foreach (View view in new[] { View.List, View.SmallIcon, View.LargeIcon, View.Tile, View.Details, View.SmallIcon, View.List, View.LargeIcon })
        {
            Step($"turned to {view}", () =>
            {
                turned.View = view;
                Log.Add(string.Join(' ', new[] { 0, 1, 2, 5, 11 }.Select(i => $"{i}:{Said(turned.GetItemRect(i))}/{Said(turned.GetItemRect(i, ItemBoundsPortion.Label))}")) + $" client {Said(turned.ClientRectangle)}");
            });
            Step($"its chosen one's ground in {view}", () => Log.Add(Reach(turned, turned.Items[1].GetBounds(ItemBoundsPortion.Label))));
            Step($"a short one's in {view}", () =>
            {
                (turned.Items[1].Selected, turned.Items[2].Selected) = (false, true);
                Log.Add(Reach(turned, turned.Items[2].GetBounds(ItemBoundsPortion.Label)));
                (turned.Items[2].Selected, turned.Items[1].Selected) = (false, true);
            });
        }

        static string Said(Rectangle at) => $"{at.X},{at.Y} {at.Width}x{at.Height}";
    }

    /// <summary>Windows lets go of an item pressed again and chooses it anew half a second later, when that has not passed yet as it is asked.</summary>
    private static void Reselected()
    {
        const int Four = 4;
        if (Log.Count > Four && Log[^4].StartsWith("let go:", StringComparison.Ordinal) && Log[^3] == "index:" && Log[^2] == Log[^4].Replace("let go", "chosen", StringComparison.Ordinal) && Log.Contains("click") && Log[^5] == "mouseup")
        {
            Log.RemoveRange(Log.Count - Four, Four);
        }
    }

    internal static ListView Made(string name, Rectangle at, View view)
    {
        ListView made = new() { Name = name, Bounds = at, View = view };
        made.Columns.Add("Name", 90);
        made.Columns.Add("Size", 60, HorizontalAlignment.Right);
        for (int i = 0; i < Fruits.Length; i++)
        {
            made.Items.Add(new ListViewItem([Fruits[i], $"{i * 10}"]));
        }
        return made;
    }

    internal static string Stands(ListView view)
    {
        const uint TopIndex = 0x1027, Writing = 0x1018;
        string top = view.View is View.Details or View.List ? $" top {SendMessageW(view.Handle, TopIndex, 0, 0)}" : $" down {-view.GetItemRect(0).Y}";
        string marked = view.CheckBoxes ? $" checked {string.Join(',', view.CheckedIndices.Cast<int>())}" : "";
        string writing = view.LabelEdit && SendMessageW(view.Handle, Writing, 0, 0) != 0 ? " writing" : "";
        return string.Create(CultureInfo.InvariantCulture, $"chosen {Numbered(view)} at {view.FocusedItem?.Index ?? -1}{top}{marked}{writing}{(view.ContainsFocus ? "" : " no keys")}");
    }

    internal static void Now(ListView view) => Lists.On(view, () => Stands(view));

    /// <summary>The mouse goes to places of the list in turn, a button going down at the first and up at the last, from a thread of its own.</summary>
    internal static void Mouse(ListView view, uint down, uint up, params Point[] places)
    {
        nint handle = view.Handle;
        Clicks.Hand(() =>
        {
            Typing.MoveOver(handle, places[0].X, places[0].Y);
            Typing.Button(down);
            foreach (Point place in places.Skip(1))
            {
                Typing.MoveOver(handle, place.X, place.Y);
            }
            Typing.Button(up);
        });
    }

    internal static void Click(ListView view, Point place) => Mouse(view, LeftDown, LeftUp, place);

    /// <summary>Two presses right after one another, as a person's double click is.</summary>
    private static void Twice(ListView view, Point place)
    {
        nint handle = view.Handle;
        Clicks.Hand(() =>
        {
            Typing.MoveOver(handle, place.X, place.Y);
            Clicks.Press();
            Clicks.Press();
        });
    }

    internal static Point On(ListView view, int item)
    {
        Rectangle at = view.GetItemRect(item, ItemBoundsPortion.Label);
        return new Point(at.X + 12, at.Y + 7);
    }

    internal static void Alone(string asked, Action does)
    {
        Thread.Sleep(Apart);
        Step(asked, does);
    }

    private static void Rows(ListView rows)
    {
        Now(rows);
        Step("the keys come", () => { });
        Step("Down", Down);
        Step("Down again", Down);
        Step("Up twice", Up, Up);
        Step("End", End);
        Step("Home", Home);
        Step("PageDown", PageDown);
        Step("PageDown again", PageDown);
        Step("PageUp", PageUp);
        Step("Home once more", Home);
        Step("Down twice with Shift", () => { Typing.Key(Down, Shift); Typing.Key(Down, Shift); });
        Step("Up with Shift", () => Typing.Key(Up, Shift));
        Step("Down twice with Control", () => { Typing.Key(Down, ControlKey); Typing.Key(Down, ControlKey); });
        Step("Space with Control", () => Typing.Key(Space, ControlKey));
        Step("Space", Space);
        Step("End with Shift", () => Typing.Key(End, Shift));
        Step("Control+A", () => Typing.Key('A', ControlKey));
        Step("Down after all", Down);
        Step("Enter", Enter);
        Step("Escape", Escape);
        Step("F2", F2);
        Step("Right", Right);
        Step("Left", Left);
        Thread.Sleep(LettersApart);
        Step("b", () => Typing.Type("b"));
        Step("b again at once", () => Typing.Type("b"));
        Thread.Sleep(LettersApart);
        Step("b l u typed", () => Typing.Type("blu"));
        Thread.Sleep(LettersApart);
        Step("a letter none begins with", () => Typing.Type("z"));
        Alone("a press on the second's words", () => { rows.TopItem = rows.Items[0]; Click(rows, On(rows, 1)); });
        Alone("a press on it again", () => Click(rows, On(rows, 1)));
        Alone("a press beside the third's words, in its other cell", () => Click(rows, new Point(120, On(rows, 2).Y)));
        Alone("a press on the first", () => Click(rows, On(rows, 0)));
        Alone("a press on the third with Control", () => Held(ControlKey, () => Click(rows, On(rows, 2))));
        Alone("a press on the first with Control", () => Held(ControlKey, () => Click(rows, On(rows, 0))));
        Alone("a press on the fourth with Shift", () => Held(Shift, () => Click(rows, On(rows, 3))));
        Alone("a press on the second with Shift", () => Held(Shift, () => Click(rows, On(rows, 1))));
        Alone("a press on one of the chosen", () => Click(rows, On(rows, 2)));
        Alone("a double click on the first", () => Twice(rows, On(rows, 0)));
        Alone("a double click on it again", () => Twice(rows, On(rows, 0)));
        Alone("a double click beside them", () => Twice(rows, new Point(200, On(rows, 1).Y)));
        Alone("a press on the second after it", () => Click(rows, On(rows, 1)));
        Alone("the right button on the fourth", () => Mouse(rows, RightDown, RightUp, On(rows, 3)));
        Alone("the right button beside every row", () => Mouse(rows, RightDown, RightUp, new Point(200, On(rows, 1).Y)));
        Alone("dragged from the first", () => Mouse(rows, LeftDown, LeftUp, On(rows, 0), On(rows, 0) + new Size(0, Dragged), On(rows, 0) + new Size(4, Dragged)));
        Alone("a frame drawn over the second to the third", () => Mouse(rows, LeftDown, LeftUp, new Point(200, On(rows, 1).Y), new Point(150, On(rows, 2).Y - 2), new Point(40, On(rows, 2).Y)));
        Alone("the wheel", () => { Typing.MoveOver(rows.Handle, 30, 60); Typing.Turn(-120); });
        Step("the wheel back", () => Typing.Turn(120));
        Step("its bar's lower arrow", () => { (int x, int y) = (rows.ClientSize.Width + 8, rows.ClientSize.Height - 5); nint handle = rows.Handle; Clicks.Hand(() => { Typing.MoveOver(handle, x, y); Press(); }); });
        Step("chosen by the program", () => { rows.SelectedItems.Clear(); rows.Items[12].Selected = true; });
        Step("the keys put on it", () => rows.Items[12].Focused = true);
        Step("brought in sight", () => rows.EnsureVisible(12));
        Step("Down after that", Down);
        Step("the chosen removed", () => rows.Items.RemoveAt(rows.SelectedIndices[0]));
        Step("Down once it is gone", Down);
        On(rows, () => $"{rows.Items.Count} rows");
        Step("all removed", rows.Items.Clear);
        Step("Down with none", Down);
        Step("a press with none", () => Click(rows, new Point(30, 40)));
        for (int i = 0; i < Fruits.Length; i++)
        {
            rows.Items.Add(new ListViewItem([Fruits[i], $"{i * 10}"]));
        }
    }

    private static void On(ListView view, Func<string> say) => Lists.On(view, say);

    private static void Heads(ListView rows)
    {
        const int Middle = 12;
        Now(rows);
        Alone("a press on the first heading", () => Click(rows, new Point(40, Middle)));
        Alone("a press on the second", () => Click(rows, new Point(120, Middle)));
        Alone("the right button on it", () => Mouse(rows, RightDown, RightUp, new Point(120, Middle)));
        Alone("a press beside the headings", () => Click(rows, new Point(220, Middle)));
        Alone("the first made wider", () => Mouse(rows, LeftDown, LeftUp, new Point(89, Middle), new Point(100, Middle), new Point(119, Middle)));
        Alone("the first made narrower", () => Mouse(rows, LeftDown, LeftUp, new Point(119, Middle), new Point(100, Middle), new Point(69, Middle)));
        Alone("a double click on its edge", () => Twice(rows, new Point(69, Middle)));
        Alone("pressed on a heading and let go off it", () => Mouse(rows, LeftDown, LeftUp, new Point(20, Middle), new Point(20, 70)));
        rows.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        Alone("a press on one that takes none", () => Click(rows, new Point(20, Middle)));
        rows.HeaderStyle = ColumnHeaderStyle.Clickable;
        rows.AllowColumnReorder = true;
        Alone("the second dragged before the first", () => Mouse(rows, LeftDown, LeftUp, new Point(rows.Columns[0].Width + 20, Middle), new Point(60, Middle), new Point(10, Middle)));
        Alone("a double click on a heading", () => Twice(rows, new Point(20, Middle)));
        Step("where they stand", () => Log.Add(string.Join(',', rows.Columns.Cast<ColumnHeader>().Select(each => each.DisplayIndex))));
    }

    private static void Whole(ListView whole)
    {
        Now(whole);
        Step("Down", Down);
        Step("Down with Shift", () => Typing.Key(Down, Shift));
        Step("a press in its other cell", () => Click(whole, new Point(120, On(whole, 2).Y)));
        Alone("a press on another with Control", () => Held(ControlKey, () => Click(whole, On(whole, 1))));
        Alone("a press beside its cells", () => Click(whole, new Point(200, On(whole, 1).Y)));
        Alone("a double click on the first", () => Twice(whole, On(whole, 0)));
        Step("another chosen by the program", () => whole.Items[4].Selected = true);
    }

    private static void Checks(ListView checks)
    {
        Now(checks);
        Step("Down", Down);
        Step("Space", Space);
        Step("Space again", Space);
        Step("a press on the second's box", () => Click(checks, new Point(10, On(checks, 1).Y)));
        Alone("a press on it again", () => Click(checks, new Point(10, On(checks, 1).Y)));
        Alone("a press on its words", () => Click(checks, On(checks, 1)));
        Alone("a double click on the first's words", () => Twice(checks, On(checks, 0)));
        Alone("a double click on the second's box", () => Twice(checks, new Point(10, On(checks, 1).Y)));
        Alone("a press on the third's words", () => Click(checks, On(checks, 2)));
        Step("several chosen, and Space", () => { Typing.Key(Down, Shift); Typing.Key(Down, Shift); Typing.Key(Space); });
        Step("checked by the program", () => checks.Items[0].Checked = true);
        Step("sorted with some checked and some chosen", () => checks.Sorting = SortOrder.Ascending);
        Step("sorted the other way", () => checks.Sorting = SortOrder.Descending);
    }

    private static void Cells(ListView view)
    {
        Now(view);
        Step("Down", Down);
        Step("Right", Right);
        Step("Down again", Down);
        Step("Left", Left);
        Step("Up", Up);
        Step("End", End);
        Step("Home", Home);
        Step("PageDown", PageDown);
        Step("Right with Shift", () => { Typing.Key(Home); Log.Clear(); Typing.Key(Right, Shift); });
        Step("a press on the second", () => Click(view, On(view, 1)));
        Alone("a press beside every one", () => { Rectangle last = view.GetItemRect(0); Click(view, new Point(view.ClientSize.Width - 2, last.Bottom + 1)); });
        Step("where they stand", () => Log.Add(string.Join(' ', new[] { 0, 1, 2, 3, 4, 5 }.Select(i => view.GetItemRect(i).Y))));
        Alone("the wheel", () => { Typing.MoveOver(view.Handle, 30, 60); Typing.Turn(-120); });
        Step("the wheel back", () => Typing.Turn(120));
    }

    /// <summary>A label written in its place, by a second press or by the program.</summary>
    private static void Written(ListView written)
    {
        Now(written);
        Step("a press on the second", () => Click(written, On(written, 1)));
        Alone("a press on it again", () => { Click(written, On(written, 1)); Typing.Pump(Writes); });
        Step("typed in it", () => Typing.Type("new"));
        Step("Enter", Enter);
        Step("F2", F2);
        Step("begun by the program", () => written.Items[2].BeginEdit());
        Step("where it stands", () => Log.Add(Place(written)));
        Step("typed in it, and Escape", () => { Typing.Type("gone"); Typing.Key(Escape); });
        Step("begun again", () => written.Items[2].BeginEdit());
        Step("Right and a letter", () => { Typing.Key(Right); Typing.Type("s"); });
        Step("where it stands now", () => Log.Add(Place(written)));
        Step("a press on the first", () => Click(written, On(written, 0)));
        Step("begun once more", () => written.Items[3].BeginEdit());
        Step("the keys go elsewhere", () => { Typing.Type("left"); written.FindForm()!.ActiveControl = null; });
        ListViewItem refused = written.Items[4];
        LabelEditEventHandler refuses = (_, told) => told.CancelEdit = true;
        written.AfterLabelEdit += refuses;
        written.Focus();
        Step("one refused by the program", () => { refused.BeginEdit(); Typing.Type("no"); Typing.Key(Enter); });
        Step("what they say", () => Log.Add(string.Join(',', written.Items.Cast<ListViewItem>().Take(6).Select(each => each.Text))));
        written.AfterLabelEdit -= refuses;
        written.Items[2].Text = "A name of many words";
        Step("one letter in it, and what shows of the name behind it", () => Log.Add(Behind(written, () => written.Items[2].BeginEdit(), written.Items[2].GetBounds(ItemBoundsPortion.Label), 0x1018)));
        written.HideSelection = false;
        written.SelectedItems.Clear();
        written.Items[1].Selected = true;
        written.FindForm()!.ActiveControl = null;
        Rectangle row = written.Items[1].GetBounds(ItemBoundsPortion.Label);
        Step("one chosen shows so while the keys are elsewhere", () => Log.Add(Reach(written, row)));
        written.Items[1].BackColor = Color.Yellow;
        Step("one of a color of its own too", () => Log.Add(Reach(written, row)));
        written.Items[1].BackColor = Color.Empty;
        written.HideSelection = true;
        Step("and not where the list hides it", () => Log.Add(Reach(written, row)));
        written.HideSelection = false;
        written.Items[1].Text = "A name wider than its column, whatever that is";
        Step("one wider than its column", () => Log.Add(Reach(written, row)));
        foreach (View view in new[] { View.List, View.SmallIcon, View.LargeIcon, View.Tile })
        {
            written.View = view;
            Step($"one chosen in {view}", () => Log.Add(Reach(written, written.Items[1].GetBounds(ItemBoundsPortion.Label))));
        }
        written.View = View.Details;
    }

    private static string Place(ListView written)
    {
        const uint Writing = 0x1018;
        return PlaceOf(written, SendMessageW(written.Handle, Writing, 0, 0));
    }

    /// <summary>The colors a part of a control shows, each point by where it is in the control.</summary>
    private static Dictionary<Point, Color> Seen(Control control, Rectangle part)
    {
        using Bitmap seen = new(control.Width, control.Height);
        control.DrawToBitmap(seen, new Rectangle(Point.Empty, control.Size));
        Size corner = (Size)control.PointToScreen(Point.Empty) - (Size)control.Parent!.PointToScreen(control.Location);
        part.Intersect(control.ClientRectangle);
        return Enumerable.Range(part.Top, part.Height).SelectMany(y => Enumerable.Range(part.Left, part.Width).Select(x => new Point(x, y))).ToDictionary(at => at, at => seen.GetPixel(at.X + corner.Width, at.Y + corner.Height));
    }

    /// <summary>The color that is most of a part of a control besides its white ground, and how far it reaches in that; none where there is none.</summary>
    internal static string Reach(Control control, Rectangle part)
    {
        const int Least = 40;
        if (Seen(control, part).Where(each => each.Value.ToArgb() != Color.White.ToArgb()).GroupBy(each => each.Value.Name).MaxBy(each => each.Count()) is not { } most || most.Count() < Least)
        {
            return "no ground of its own";
        }
        (int left, int top, int right, int bottom) = (most.Min(each => each.Key.X), most.Min(each => each.Key.Y), most.Max(each => each.Key.X) + 1, most.Max(each => each.Key.Y) + 1);
        return $"{most.Key} {left - part.X},{top - part.Y} {right - left}x{bottom - top} in {part.Width}x{part.Height}";
    }

    /// <summary>What a label shows beside the box one letter is written in: the ground it is chosen by, words, or nothing.</summary>
    internal static string Behind(Control control, Action begins, Rectangle label, uint box)
    {
        // Letters are of many colors at their edges.
        const int Few = 4;
        begins();
        Typing.Type("i");
        Native.RECT at;
        unsafe
        {
            Native.GetWindowRect(SendMessageW(control.Handle, box, 0, 0), &at);
        }
        Point corner = control.PointToClient(new Point(at.Right, at.Top));
        Rectangle beside = Rectangle.FromLTRB(corner.X + 1, label.Top + 2, label.Right, label.Bottom - 2);
        Color[] all = [.. Seen(control, beside).Values];
        Typing.Key(Escape);
        return $"{all.GroupBy(each => each.Name).MaxBy(each => each.Count())?.Key ?? "no room"}{(all.Distinct().Count() > Few ? " and words" : "")}";
    }

    /// <summary>Where the box a label is written in stands in what it is of, and what is chosen in it.</summary>
    internal static unsafe string PlaceOf(Control written, nint box)
    {
        const uint Chosen = 0xB0;
        RECT at;
        if (box == 0 || GetWindowRect(box, &at) == 0)
        {
            return "none";
        }
        Point corner = written.PointToClient(new Point(at.Left, at.Top));
        int first, last;
        SendMessageW(box, Chosen, (nint)(&first), (nint)(&last));
        return $"{corner.X},{corner.Y} {at.Right - at.Left}x{at.Bottom - at.Top} chosen {first}-{last}";
    }

    /// <summary>Every row of a list chosen at once, or let go of (LVM_SETITEMSTATE).</summary>
    private static unsafe void ByProgram(ListView list, bool chosen)
    {
        const int States = 0x102B, StateAt = 3, MaskAt = 4, Room = 24;
        const uint Selected = 2;
        uint* given = stackalloc uint[Room];
        new Span<uint>(given, Room).Clear();
        (given[StateAt], given[MaskAt]) = (chosen ? Selected : 0, Selected);
        SendMessageW(list.Handle, States, -1, (nint)given);
    }

    /// <summary>Rows by their numbers; many by the first and the last and how many they are.</summary>
    internal static string Numbered(ListView view)
    {
        const int Many = 20;
        int[] all = [.. view.SelectedIndices.Cast<int>()];
        return all.Length > Many ? $"{all[0]}-{all[^1]} in all {all.Length}" : string.Join(',', all);
    }

    /// <summary>A list that asks its program for each row as it shows it.</summary>
    private static void Asked(ListView asked)
    {
        Now(asked);
        Step("Down twice", Down, Down);
        Step("Down with Shift", () => Typing.Key(Down, Shift));
        Step("End", End);
        Step("Home", Home);
        Step("a press on the fourth", () => Click(asked, On(asked, 3)));
        Alone("a press on the sixth with Shift", () => Held(Shift, () => Click(asked, On(asked, 5))));
        Step("a letter", () => Typing.Type("r"));
        Step("Home once more", Home);
        Step("End with Shift", () => Typing.Key(End, Shift));
        Step("Up with Shift", () => Typing.Key(Up, Shift));
        Step("one in the middle with Control", () => Held(ControlKey, () => Click(asked, On(asked, asked.TopItem!.Index + 1))));
        Step("Home again", Home);
        Step("Control+A", () => Typing.Key('A', ControlKey));
        Step("all chosen by the program", () => ByProgram(asked, chosen: true));
        Step("none chosen by the program", () => ByProgram(asked, chosen: false));
        Step("brought in sight", () => asked.EnsureVisible(500));
        Step("fewer rows", () => asked.VirtualListSize = 10);
    }

    private static void Sorted(ListView sorted)
    {
        Now(sorted);
        string Words() => string.Join(',', sorted.Items.Cast<ListViewItem>().Take(4).Select(each => each.Text));
        sorted.Items[2].Selected = true;
        Step("sorted down", () => { sorted.Sorting = SortOrder.Descending; Log.Add(Words()); });
        Step("sorted by its program's word", () => { sorted.ListViewItemSorter = Comparer<object>.Create((a, b) => ((ListViewItem)a).Text.Length.CompareTo(((ListViewItem)b).Text.Length)); sorted.Sort(); Log.Add($"{sorted.Items[0].Text.Length} to {sorted.Items[^1].Text.Length}"); });
        Step("one added", () => { sorted.Items.Add("Fi"); Log.Add(Words()[..3]); });
    }

    private static void Grouped(ListView grouped)
    {
        (ListViewGroup first, ListViewGroup second) = (new ListViewGroup("First"), new ListViewGroup("Second"));
        grouped.Height = 130;
        grouped.Groups.AddRange([first, second]);
        foreach (ListViewItem each in grouped.Items)
        {
            each.Group = each.Index % 2 == 0 ? first : second;
        }
        On(grouped, () => $"chosen {string.Join(',', grouped.SelectedIndices.Cast<int>())} at {grouped.FocusedItem?.Index ?? -1}");
        Step("Down twice", Down, Down);
        Step("End", End);
        Step("Home", Home);
    }
}
