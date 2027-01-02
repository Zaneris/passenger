namespace Win32Asks;

/// <summary>Which rows a list view whose app has them (VirtualMode) asks for, in each of its views: as its window is made, as it is first drawn, as it is scrolled, asked where a far one lies, brought to one
/// and given another count; and in a list nobody sees. An app that reads each from a database counts on few.</summary>
internal static class AskedRows
{
    private const int Rows = 1000, Far = 500;

    private static readonly List<int> Asked = [];
    private static readonly List<string> Soon = [];

    public static void Ask()
    {
        foreach (View view in new[] { View.LargeIcon, View.Details, View.SmallIcon, View.List })
        {
            using (ListView alone = Made(view))
            {
                Tell($"{view}, in no form: not made yet");
                alone.CreateControl();
                Tell($"{view}, in no form: made");
                _ = alone.GetItemRect(Far);
                Tell($"{view}, in no form: where a far one lies");
            }
            // As its window goes Windows Forms reads all rows itself on Windows.
            Forget();
            if (view != View.Details)
            {
                Short(view);
            }
            using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(60, 40), ClientSize = new Size(400, 300) };
            ListView list = Made(view);
            form.Controls.Add(list);
            _ = form.Handle;
            _ = list.Handle;
            Tell($"{view}: made");
            form.Show();
            form.Refresh();
            Application.DoEvents();
            Tell($"{view}: shown and drawn");
            form.Refresh();
            Tell($"{view}: drawn again");
            Rectangle whole = list.GetItemRect(Far), label = list.GetItemRect(Far, ItemBoundsPortion.Label);
            Tell($"{view}: where a far one lies", $"{whole} its label {label}, ");
            Scroll(list, view);
            Tell($"{view}: scrolled a page");
            list.EnsureVisible(Far);
            Tell($"{view}: brought to a far one");
            form.Refresh();
            Application.DoEvents();
            Tell($"{view}: drawn there");
            _ = list.HitTest(20, 30);
            Tell($"{view}: asked what is at a point");
            list.SelectedIndices.Add(Far);
            Tell($"{view}: a far one chosen");
            list.VirtualListSize = Rows + Far;
            Tell($"{view}: more of them");
            list.VirtualListSize = Far;
            Tell($"{view}: fewer");
            form.Refresh();
            Application.DoEvents();
            Tell($"{view}: fewer, drawn");
            list.Columns[0].Width = 60;
            form.Refresh();
            Tell($"{view}: its column narrower, drawn");
            form.Close();
            Forget();
            Hidden(view);
            Forget();
        }
    }

    /// <summary>Rows with fewer cells than there are columns, which Windows Forms refuses as one that lacks is asked for.</summary>
    private static void Short(View view)
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(60, 40), ClientSize = new Size(400, 300) };
        ListView list = new() { View = view, VirtualMode = true, VirtualListSize = 4, Bounds = new Rectangle(10, 10, 300, 200) };
        list.Columns.Add("First", 100);
        list.Columns.Add("Second", 80);
        list.RetrieveVirtualItem += (_, told) => told.Item = new ListViewItem("One cell");
        form.Controls.Add(list);
        form.Show();
        form.Refresh();
        Program.Tell($"{view}: rows that lack a cell, drawn", $"{list.Items.Count} of them");
    }

    private static void Hidden(View view)
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(60, 40), ClientSize = new Size(400, 300) };
        ListView list = Made(view);
        list.Visible = false;
        form.Controls.Add(list);
        form.Show();
        _ = list.Handle;
        Application.DoEvents();
        list.VirtualListSize = Far;
        Tell($"{view}, hidden: made, and fewer");
        list.Show();
        form.Refresh();
        Tell($"{view}, hidden: then shown");
    }

    private static ListView Made(View view)
    {
        ListView list = new() { View = view, VirtualMode = true, Bounds = new Rectangle(10, 10, 300, 200) };
        list.Columns.Add("First", 100);
        list.Columns.Add("Second", 80);
        list.RetrieveVirtualItem += (_, told) =>
        {
            Asked.Add(told.ItemIndex);
            told.Item = new ListViewItem([$"Row {told.ItemIndex}", "more"]);
        };
        list.CacheVirtualItems += (_, told) => Soon.Add($"{told.StartIndex}-{told.EndIndex}");
        list.VirtualListSize = Rows;
        return list;
    }

    /// <summary>As by a press in its bar.</summary>
    private static void Scroll(ListView list, View view)
    {
        const uint Across = 0x114, Down = 0x115;
        const nint Page = 3;
        Native.SendMessageW(list.Handle, view == View.List ? Across : Down, Page, 0);
        list.Update();
    }

    /// <summary>Whether all that is in sight is drawn for it: where only a part is, Windows says so of each part.</summary>
    private static bool DrawsAll(string question) => question.Contains("drawn", StringComparison.Ordinal) || question.EndsWith("shown", StringComparison.Ordinal);

    /// <summary>Whether more rows were asked for since than a screenful or two, and which it was said last would be wanted soon. How often each is asked for is the drawing's own affair.</summary>
    private static void Tell(string question, string first = "")
    {
        const int Screenfuls = 80;
        int rows = Asked.Distinct().Count();
        Program.Tell($"# {question}", $"{rows} rows, {Asked.Count} askings, {string.Join(' ', Soon)}");
        Program.Tell(question, $"{first}{(rows > Screenfuls ? "more than are in sight" : "no more than are in sight")}{(Soon.Count > 0 && DrawsAll(question) ? $", wanted soon {Soon[^1]}" : string.Empty)}");
        Forget();
    }

    private static void Forget()
    {
        Asked.Clear();
        Soon.Clear();
    }
}
