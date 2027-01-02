using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What a tree, a list and a calendar say of how they were set up, and where a point beside a tree is.</summary>
internal static unsafe class Getters
{
    public static void Ask()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(600, 400) };
        form.Show();
        OfTree(form);
        OfList(form);
        OfCalendar(form);
    }

    private static void OfTree(Form form)
    {
        const uint HitTest = 0x1111;
        int* hit = stackalloc int[6];
        using TreeView tree = new() { Font = new Font("Segoe UI", 9), Bounds = new Rectangle(10, 10, 150, 100) };
        form.Controls.Add(tree);
        foreach (bool isFull in new[] { false, true })
        {
            if (isFull)
            {
                tree.Nodes.Add("one").Nodes.Add("two");
                tree.ExpandAll();
            }
            (int wide, int high) = (tree.ClientSize.Width, tree.ClientSize.Height);
            foreach ((int x, int y) in new[] { (-1, -1), (-1, 5), (-1, high), (5, -1), (5, high - 1), (5, high), (wide, -1), (wide, 5), (wide, high), (wide - 1, 5), (int.MinValue, int.MinValue), (int.MaxValue, int.MaxValue), (-1, 0), (0, -1) })
            {
                new Span<int>(hit, 6).Clear();
                (hit[0], hit[1]) = (x, y);
                nint told = SendMessageW(tree.Handle, HitTest, 0, (nint)hit);
                Program.Tell($"a tree {(isFull ? "of two" : "of none")} at {Near(x, wide)},{Near(y, high)}", $"{(told == 0 ? "no node" : "a node")}, {hit[2]:X}");
            }
        }

        static string Near(int at, int most) => at >= most - 1 && at <= most ? $"end{at - most}" : $"{at}";
    }

    private static void OfList(Form form)
    {
        const uint GetBack = 0x1000, SetBack = 0x1001, GetInk = 0x1023, SetInk = 0x1024, GetTextBack = 0x1025, SetTextBack = 0x1026, GetPictures = 0x1002, GetColumn = 0x105F;
        using ListView list = new() { Font = new Font("Segoe UI", 9), Bounds = new Rectangle(10, 120, 220, 200) };
        form.Controls.Add(list);
        nint Send(uint message, nint w, nint l) => SendMessageW(list.Handle, message, w, l);
        foreach ((string what, uint get, uint set) in new[] { ("its ground", GetBack, SetBack), ("its words' color", GetInk, SetInk), ("the ground of its words", GetTextBack, SetTextBack) })
        {
            nint first = Send(get, 0, 0), answered = Send(set, 0, 0x563412);
            Program.Tell(what, $"{(uint)first:X}, set {answered}, then {(uint)Send(get, 0, 0):X}, taken back {Send(set, 0, unchecked((nint)0xFFFFFFFF))}, {(uint)Send(get, 0, 0):X}");
            Send(set, 0, first);
        }
        using ImageList pictures = new();
        pictures.Images.Add(new Bitmap(16, 16));
        list.SmallImageList = pictures;
        Program.Tell("its pictures", $"{string.Join(' ', Enumerable.Range(0, 4).Select(which => Send(GetPictures, which, 0) == pictures.Handle ? "ours" : Send(GetPictures, which, 0) == 0 ? "none" : "others"))}");
        list.Columns.Add("first", 60, HorizontalAlignment.Left);
        list.Columns.Add("second", 80, HorizontalAlignment.Right);
        list.Columns.Add(new ColumnHeader { Text = "third", Width = 50, TextAlign = HorizontalAlignment.Center, ImageIndex = 0 });
        list.Columns.Add(new ColumnHeader());
        list.Columns[1].DisplayIndex = 0;
        // LVCOLUMN: the mask, the format, the width, the text and its room, the cell, the picture, the place.
        byte* column = stackalloc byte[56];
        char* words = stackalloc char[20];
        foreach (View view in new[] { View.Details, View.LargeIcon })
        {
            list.View = view;
            foreach (int at in new[] { 0, 1, 2, 3, 4, -1 })
            {
                foreach (int mask in new[] { 0x3F, 0x1, 0x2, 0x4, 0x8, 0x10, 0x20 })
                {
                    new Span<byte>(column, 56).Clear();
                    new Span<char>(words, 20).Clear();
                    (((int*)column)[0], ((nint*)column)[2], ((int*)column)[6]) = (mask, (nint)words, 20);
                    nint told = Send(GetColumn, at, (nint)column);
                    Program.Tell($"column {at} in {view} by {mask:X}", $"{told}: {((int*)column)[0]:X} format {((int*)column)[1]:X} wide {((int*)column)[2]} \"{new string(words)}\" cell {((int*)column)[7]} picture {((int*)column)[8]} place {((int*)column)[9]}");
                }
            }
        }
    }

    private static void OfCalendar(Form form)
    {
        const uint GetMost = 0x1003, GetColor = 0x100B, SetColor = 0x100A, GetFirst = 0x1010, GetRange = 0x1011, GetChosen = 0x1005, GetStep = 0x1013;
        using MonthCalendar calendar = new() { Font = new Font("Segoe UI", 9), Location = new Point(300, 10) };
        calendar.SetDate(new DateTime(2021, 3, 4));
        form.Controls.Add(calendar);
        nint Send(uint message, nint w, nint l) => SendMessageW(calendar.Handle, message, w, l);
        short* times = stackalloc short[16];
        foreach (string when in new[] { "at first", "set" })
        {
            if (when == "set")
            {
                (calendar.MaxSelectionCount, calendar.FirstDayOfWeek, calendar.MinDate, calendar.MaxDate, calendar.ScrollChange) = (10, Day.Wednesday, new DateTime(2020, 2, 3), new DateTime(2022, 5, 6), 2);
                calendar.SetSelectionRange(new DateTime(2021, 3, 4), new DateTime(2021, 3, 7));
            }
            Program.Tell($"a calendar {when}", $"most {Send(GetMost, 0, 0)}, first day {Send(GetFirst, 0, 0):X}, step {Send(GetStep, 0, 0)}, range {Times(GetRange)}, chosen {Times(GetChosen)}");
        }
        foreach (int part in Enumerable.Range(0, 7))
        {
            nint first = Send(GetColor, part, 0), before = Send(SetColor, part, 0x563412);
            Program.Tell($"a calendar's color {part}", $"{(uint)first:X}, before {(uint)before:X}, then {(uint)Send(GetColor, part, 0):X}");
        }

        string Times(uint message)
        {
            new Span<short>(times, 16).Clear();
            nint told = Send(message, 0, (nint)times);
            return $"{told} {string.Join(' ', Enumerable.Range(0, 16).Select(at => times[at]))}";
        }
    }
}
