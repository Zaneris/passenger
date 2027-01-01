using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What a tab strip says of itself by its messages: which tab is pressed and lit, its pictures, its sizes with tabs and without, and what a choice of a tab that isn't there does.</summary>
internal static unsafe class TabStates
{
    private const uint GetPictures = 0x1302, SetPictures = 0x1303, Count = 0x1304, Rect = 0x130A, Current = 0x130B, Choose = 0x130C, SetSize = 0x1329, Padding = 0x132B, Focus = 0x132F, SetFocus = 0x1330, Light = 0x1333, GetExtended = 0x1335, SetExtended = 0x1334, Get = 0x133C, Set = 0x133D;

    [StructLayout(LayoutKind.Sequential)]
    private struct Tab
    {
        public uint Mask, State, StateMask;
        public char* Text;
        public int Room, Picture;
        public nint Data;
    }

    public static void Ask()
    {
        foreach ((string what, TabAppearance look, TabAlignment side) in new[] { ("tabs", TabAppearance.Normal, TabAlignment.Top), ("buttons", TabAppearance.Buttons, TabAlignment.Top), ("flat buttons", TabAppearance.FlatButtons, TabAlignment.Top), ("tabs at the left", TabAppearance.Normal, TabAlignment.Left) })
        {
            using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(400, 200) };
            using TabControl strip = new() { Font = new Font("Segoe UI", 9), Alignment = side, Appearance = look, Size = new Size(300, 150) };
            form.Controls.Add(strip);
            form.Show();
            Sizes($"{what}, none there");
            Said($"{what}, none there: chosen", $"{Send(Current, 0, 0)}, with the keys {Send(Focus, 0, 0)}, chosen anew {Send(Choose, 0, 0)}");
            foreach (string name in new[] { "one", "two", "three" })
            {
                strip.TabPages.Add(name);
            }
            States($"{what}, at first");
            Sizes(what);
            foreach (int chosen in new[] { 1, 3, 2, -1, 0, 99 })
            {
                nint before = Send(Choose, chosen, 0);
                States($"{what}, {chosen} chosen, before it {before}");
            }
            foreach (int at in new[] { 2, 5, -1 })
            {
                Send(Choose, 1, 0);
                Send(SetFocus, at, 0);
                States($"{what}, the keys given to {at}");
            }
            Send(Choose, 0, 0);
            Said($"{what}, the second lit", $"{Send(Light, 1, 1)}, the sixth {Send(Light, 5, 1)}");
            States($"{what}, the second lit, as it is then");
            foreach ((int at, uint state, uint mask) in new[] { (2, 2u, 2u), (2, 1u, 1u), (1, 0u, 2u), (0, 0u, 1u), (0, 2u, 3u) })
            {
                Tab tab = new() { Mask = 0x10, State = state, StateMask = mask };
                States($"{what}, tab {at} given the state {state:X} of {mask:X}, {Send(Set, at, (nint)(&tab))}");
            }
            using ImageList pictures = new() { ImageSize = new Size(16, 16) };
            pictures.Images.Add(new Bitmap(16, 16));
            nint none = Send(GetPictures, 0, 0), first = Send(SetPictures, 0, pictures.Handle), is1 = Send(GetPictures, 0, 0), second = Send(SetPictures, 0, 0), is2 = Send(GetPictures, 0, 0);
            Said($"{what}, its pictures", $"none at first {none == 0}, {first == 0}, then given {is1 == pictures.Handle}, back {second == pictures.Handle}, none again {is2 == 0}");
            foreach ((int wide, int high) in new[] { (80, 30), (0, 0), (0, 40), (70, 0) })
            {
                int before = (int)Send(SetSize, 0, (high << 16) | wide);
                Sizes($"{what}, given {wide} by {high}, before it {before & 0xFFFF} by {before >> 16}");
            }
            Said($"{what}, its style beyond", $"{Send(GetExtended, 0, 0):X}, {Send(SetExtended, 0, 1):X}, {Send(GetExtended, 0, 0):X}, {Send(SetExtended, 1, 0):X}, {Send(GetExtended, 0, 0):X}");

            void Sizes(string asked)
            {
                int* rect = stackalloc int[4];
                List<string> told = [];
                foreach (int at in new[] { 0, 1, 7, -1 })
                {
                    (rect[0], rect[1], rect[2], rect[3]) = (5, 6, 7, 8);
                    nint answer = Send(Rect, at, (nint)rect);
                    told.Add($"{at}: {answer} {rect[0]},{rect[1]},{rect[2]},{rect[3]}");
                }
                Said($"{asked}, where each stands", string.Join("; ", told));
            }

            void States(string asked)
            {
                List<string> told = [];
                foreach (uint mask in new[] { 0xFFFFFFFFu, 1u, 2u, 0u })
                {
                    for (int at = 0; at < 3; at++)
                    {
                        Tab tab = new() { Mask = 0x10, StateMask = mask };
                        Send(Get, at, (nint)(&tab));
                        told.Add($"{tab.State:X}");
                    }
                }
                Said(asked, $"states {string.Join(' ', told)}, chosen {Send(Current, 0, 0)}, with the keys {Send(Focus, 0, 0)}");
            }

            nint Send(uint message, nint w, nint l) => SendMessageW(strip.Handle, message, w, l);
        }

        static void Said(string asked, string told) => Program.Tell(asked, told);
    }
}
