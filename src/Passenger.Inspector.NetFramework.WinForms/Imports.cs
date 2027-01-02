using System.Runtime.InteropServices;

// The other halves of the C calls .NET's compiler generates (LibraryImport): the same functions by .NET Framework's own imports.

namespace Passenger.Core
{
    public static partial class WindowLongs
    {
        private static partial nint GetWindowLongPtr(nint window, int index) => User.GetWindowLongPtrW(window, index);

        private static partial int GetWindowLong(nint window, int index) => User.GetWindowLongW(window, index);

        private static partial nint SetWindowLongPtr(nint window, int index, nint value) => User.SetWindowLongPtrW(window, index, value);

        private static partial int SetWindowLong(nint window, int index, int value) => User.SetWindowLongW(window, index, value);

        private static class User
        {
            [DllImport("user32.dll")]
            public static extern nint GetWindowLongPtrW(nint window, int index);

            [DllImport("user32.dll")]
            public static extern int GetWindowLongW(nint window, int index);

            [DllImport("user32.dll", SetLastError = true)]
            public static extern nint SetWindowLongPtrW(nint window, int index, nint value);

            [DllImport("user32.dll", SetLastError = true)]
            public static extern int SetWindowLongW(nint window, int index, int value);
        }
    }
}

namespace Passenger.Inspector.WinForms
{
    internal static partial class ControlDrawing
    {
        private static partial nint SendMessage(nint window, int message, nint wParam, nint lParam) => User.SendMessageW(window, message, wParam, lParam);

        private static partial int GetComboBoxInfo(nint combo, ref ComboParts parts) => User.GetComboBoxInfo(combo, ref parts);

        private static partial int GetWindowRect(nint window, out Edges bounds) => User.GetWindowRect(window, out bounds);

        private static class User
        {
            [DllImport("user32.dll")]
            public static extern nint SendMessageW(nint window, int message, nint wParam, nint lParam);

            [DllImport("user32.dll")]
            public static extern int GetComboBoxInfo(nint combo, ref ComboParts parts);

            [DllImport("user32.dll")]
            public static extern int GetWindowRect(nint window, out Edges bounds);
        }
    }

    internal static partial class Native
    {
        public static partial bool PostMessage(nint window, int message, nint wParam, nint lParam) => User.PostMessageW(window, message, wParam, lParam);

        private static unsafe partial int GetWindowText(nint window, char* text, int most) => User.GetWindowTextW(window, text, most);

        public static partial nint GetFocus() => User.GetFocus();

        public static partial nint ChildWindowFromPointEx(nint parent, Point at, uint skip) => User.ChildWindowFromPointEx(parent, at, skip);

        private static partial bool ScreenToClient(nint window, ref Point at) => User.ScreenToClient(window, ref at);

        public static partial bool GetKeyboardState(byte[] state) => User.GetKeyboardState(state);

        public static partial bool SetKeyboardState(byte[] state) => User.SetKeyboardState(state);

        public static partial uint MapVirtualKeyW(uint code, uint map) => User.MapVirtualKeyW(code, map);

        private static partial bool EnumThreadWindows(int thread, nint each, nint state) => User.EnumThreadWindows(thread, each, state);

        public static partial int GetCurrentThreadId() => User.GetCurrentThreadId();

        private static unsafe class User
        {
            [DllImport("user32.dll")]
            public static extern bool PostMessageW(nint window, int message, nint wParam, nint lParam);

            [DllImport("user32.dll")]
            public static extern int GetWindowTextW(nint window, char* text, int most);

            [DllImport("user32.dll")]
            public static extern nint GetFocus();

            [DllImport("user32.dll")]
            public static extern nint ChildWindowFromPointEx(nint parent, Point at, uint skip);

            [DllImport("user32.dll")]
            public static extern bool ScreenToClient(nint window, ref Point at);

            [DllImport("user32.dll")]
            public static extern bool GetKeyboardState([Out] byte[] state);

            [DllImport("user32.dll")]
            public static extern bool SetKeyboardState(byte[] state);

            [DllImport("user32.dll")]
            public static extern uint MapVirtualKeyW(uint code, uint map);

            [DllImport("user32.dll")]
            public static extern bool EnumThreadWindows(int thread, nint each, nint state);

            [DllImport("kernel32.dll")]
            public static extern int GetCurrentThreadId();
        }
    }
}
