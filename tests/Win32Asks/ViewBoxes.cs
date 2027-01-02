namespace Win32Asks;

/// <summary>List views in cells: where an item's box, picture and name are with boxes to tick and without, and with pictures and without; what of it a point is on; what a press on
/// the box does; which items a frame drawn over them chooses; and one that chooses what the mouse rests on.</summary>
internal static class ViewBoxes
{
    private const uint LeftDown = 0x2, LeftUp = 0x4;

    private static readonly List<string> Log = [];

    private static readonly View[] Cells = [View.List, View.SmallIcon, View.LargeIcon, View.Details];

    public static void Ask()
    {
        using Form form = new() { Text = "Boxes", StartPosition = FormStartPosition.Manual, Location = new Point(200, 100), ClientSize = new Size(420, 260) };
        form.Show();
        form.Activate();
        Typing.Pump();
        foreach (View view in Cells)
        {
            foreach (bool hasBoxes in new[] { true, false })
            {
                foreach (bool hasPictures in new[] { true, false })
                {
                    using ListView list = Made(form, view, hasBoxes, hasPictures);
                    Stand($"{view}{(hasBoxes ? " with boxes" : string.Empty)}{(hasPictures ? " with pictures" : string.Empty)}", list);
                }
            }
        }
        foreach (View view in Cells)
        {
            using ListView list = Made(form, view, hasBoxes: true, hasPictures: true);
            Press($"{view}", list);
        }
        Frames(form);
        Rests(form);
    }

    public static void Pictures(string into)
    {
        using Form form = new() { Text = "Boxes", StartPosition = FormStartPosition.Manual, Location = new Point(200, 100), ClientSize = new Size(420, 260) };
        form.Show();
        foreach (View view in Cells)
        {
            using ListView list = Made(form, view, hasBoxes: true, hasPictures: true);
            list.Items[1].Checked = true;
            Typing.Pump();
            using Bitmap whole = new(list.Width, list.Height);
            list.DrawToBitmap(whole, new Rectangle(Point.Empty, list.Size));
            whole.Save(Path.Combine(into, $"boxes-{view.ToString().ToLowerInvariant()}.png"));
        }
    }

    private static ListView Made(Form form, View view, bool hasBoxes, bool hasPictures)
    {
        ListView list = new() { View = view, Bounds = new Rectangle(10, 10, 370, 160), CheckBoxes = hasBoxes };
        if (hasPictures)
        {
            (list.SmallImageList, list.LargeImageList) = (Images(16), Images(32));
        }
        list.Columns.Add("Name", 140);
        for (int i = 0; i < 24; i++)
        {
            list.Items.Add(new ListViewItem(i == 2 ? "A longer name" : $"Item {i}", 0));
        }
        form.Controls.Add(list);
        Hears(list);
        Typing.Pump();
        return list;
    }

    private static ImageList Images(int size)
    {
        ImageList images = new() { ImageSize = new Size(size, size), ColorDepth = ColorDepth.Depth32Bit };
        Bitmap drawn = new(size, size);
        using (Graphics g = Graphics.FromImage(drawn))
        {
            g.Clear(Color.SeaGreen);
        }
        images.Images.Add(drawn);
        return images;
    }

    private static void Hears(ListView list)
    {
        list.ItemSelectionChanged += (_, told) => Log.Add($"{(told.IsSelected ? "chosen" : "let go")}:{told.ItemIndex}");
        list.ItemCheck += (_, told) => Log.Add($"check:{told.Index}:{told.NewValue}");
        list.ItemActivate += (_, _) => Log.Add("activated");
        list.Click += (_, _) => Log.Add("click");
    }

    private static string Said(Rectangle at) => $"{at.X},{at.Y} {at.Width}x{at.Height}";

    private static void Stand(string asked, ListView list)
    {
        foreach (int index in new[] { 0, 2, 9 })
        {
            Program.Tell($"{asked}: where {index} is", $"{Said(list.GetItemRect(index))} picture {Said(list.GetItemRect(index, ItemBoundsPortion.Icon))} name {Said(list.GetItemRect(index, ItemBoundsPortion.Label))}");
        }
        foreach (int index in new[] { 0, 2 })
        {
            Rectangle whole = list.GetItemRect(index), name = list.GetItemRect(index, ItemBoundsPortion.Label), picture = list.GetItemRect(index, ItemBoundsPortion.Icon);
            Program.Tell($"{asked}: across {index}", Runs(Enumerable.Range(whole.Left - 2, whole.Width + 24).Select(x => (x, new Point(x, (picture.Height > 0 && list.View == View.LargeIcon ? picture.Top + (picture.Height / 2) : name.Top + (name.Height / 2))))), list));
            Program.Tell($"{asked}: across the name of {index}", Runs(Enumerable.Range(whole.Left - 2, whole.Width + 24).Select(x => (x, new Point(x, name.Top + 4))), list));
            Program.Tell($"{asked}: down {index}", Runs(Enumerable.Range(whole.Top - 1, whole.Height + 4).Select(y => (y, new Point(name.Left + 4, y))), list));
        }
    }

    /// <summary>What a point is on, for as far as it stays the same.</summary>
    private static string Runs(IEnumerable<(int At, Point Point)> points, ListView list)
    {
        List<string> runs = [];
        (int From, string On)? run = null;
        int last = 0;
        foreach ((int at, Point point) in points)
        {
            string on = point.X < 0 || point.Y < 0 ? "outside" : list.HitTest(point) is var hit && hit.Item is { } item ? $"{hit.Location} of {item.Index}" : $"{hit.Location}";
            if (run is { } before && before.On != on)
            {
                runs.Add($"{before.From}-{last} {before.On}");
                run = null;
            }
            run ??= (at, on);
            last = at;
        }
        runs.Add($"{run!.Value.From}-{last} {run.Value.On}");
        return string.Join(", ", runs);
    }

    private static void Press(string asked, ListView list)
    {
        const int Apart = 700;
        Rectangle picture = list.GetItemRect(1, ItemBoundsPortion.Icon), name = list.GetItemRect(1, ItemBoundsPortion.Label), whole = list.GetItemRect(1);
        int box = Enumerable.Range(Math.Max(0, whole.Left - 24), 80).FirstOrDefault(x => list.HitTest(x, name.Top + (name.Height / 2)).Location == ListViewHitTestLocations.StateImage, -1);
        foreach ((string on, Point at) in new[] { ("its box", new Point(box + 4, name.Top + (name.Height / 2))), ("its picture", new Point(picture.Left + (picture.Width / 2), picture.Top + (picture.Height / 2))), ("its name", new Point(name.Left + 6, name.Top + 6)) })
        {
            Log.Clear();
            Typing.MoveOver(list.Handle, at.X, at.Y);
            Clicks.Press();
            Typing.Pump();
            Program.Tell($"{asked}: a press on {on}", $"{string.Join(' ', Log)} then checked {list.Items[1].Checked} chosen {list.Items[1].Selected}");
            Thread.Sleep(OperatingSystem.IsWindows() ? Apart : 0);
        }
        Log.Clear();
        list.Focus();
        Typing.Key(0x20);
        Typing.Pump();
        Program.Tell($"{asked}: Space", $"{string.Join(' ', Log)} then checked {list.Items[1].Checked}");
    }

    /// <summary>A frame drawn from a place up over items: at which height of a row it takes the row in.</summary>
    private static void Frames(Form form)
    {
        foreach (View view in new[] { View.SmallIcon, View.List, View.LargeIcon })
        {
            using ListView list = Made(form, view, hasBoxes: false, hasPictures: true);
            int down = view == View.LargeIcon ? 1 : 4, row = view == View.List ? down : Enumerable.Range(0, 24).Where(i => list.GetItemRect(i).X == list.GetItemRect(0).X).Skip(down).First();
            Rectangle whole = list.GetItemRect(row), picture = list.GetItemRect(row, ItemBoundsPortion.Icon);
            Program.Tell($"{view}: the row a frame begins in", $"{Said(whole)} picture {Said(picture)}");
            for (int into = 0; into <= whole.Height + 1; into += view == View.LargeIcon ? 9 : 2)
            {
                list.SelectedIndices.Clear();
                Typing.Pump();
                Point from = new(list.ClientSize.Width - 24, whole.Top + into), to = new(list.GetItemRect(0).Left + 12, 4);
                handle = list.Handle;
                Clicks.Hand(() =>
                {
                    Typing.MoveOver(handle, from.X, from.Y);
                    Typing.Button(LeftDown);
                    Thread.Sleep(Rest);
                    foreach (int part in new[] { 3, 2, 1, 0 })
                    {
                        Typing.MoveOver(handle, to.X + ((from.X - to.X) * part / 4), to.Y + ((from.Y - to.Y) * part / 4));
                        Thread.Sleep(Rest);
                    }
                    Typing.Button(LeftUp);
                    Thread.Sleep(Rest);
                });
                Typing.Pump();
                Program.Tell($"{view}: a frame from {into} down in it", string.Join(',', list.SelectedIndices.Cast<int>()));
            }
        }
    }

    private const int Rest = 60;

    private static nint handle;

    /// <summary>One that chooses what the mouse rests on: when, and what else it does.</summary>
    private static void Rests(Form form)
    {
        using ListView list = Made(form, View.Details, hasBoxes: false, hasPictures: true);
        (list.HoverSelection, list.HideSelection) = (true, false);
        Typing.Pump();
        void Rested(string asked, int item, int waits, bool beside = false)
        {
            Rectangle name = list.GetItemRect(item, ItemBoundsPortion.Label);
            Log.Clear();
            Typing.MoveOver(list.Handle, beside ? name.Right + 60 : name.Left + 8, name.Top + 6);
            for (int waited = 0; waited < waits; waited += 50)
            {
                Thread.Sleep(50);
                Application.DoEvents();
            }
            Program.Tell(asked, $"{string.Join(' ', Log)} then {string.Join(',', list.SelectedIndices.Cast<int>())} keys {list.Focused}");
        }

        Rested("the mouse rests a tenth of a second on 1", 1, 100);
        Rested("a second on 2", 2, 1000);
        Rested("a second on 3", 3, 1000);
        Rested("a second beside 4", 4, 1000, beside: true);
        Typing.Send(0x11, up: false);
        Rested("a second on 5 with Control", 5, 1000);
        Typing.Send(0x11, up: true);
        Typing.Send(0x10, up: false);
        Rested("a second on 6 with Shift", 6, 1000);
        Typing.Send(0x10, up: true);
        list.Activation = ItemActivation.OneClick;
        Rested("a second on 1 of one that a press opens", 1, 1000);
        Log.Clear();
        Clicks.Press();
        Typing.Pump();
        Program.Tell("and a press on it", string.Join(' ', Log));
        (list.HoverSelection, list.Activation) = (false, ItemActivation.Standard);
        Rested("a second on 3 of one that doesn't", 3, 1000);
    }
}
