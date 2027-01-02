using System.Runtime.InteropServices;

namespace Passenger.WpfPreview;

/// <summary>The other halves of the C calls .NET's compiler generates (LibraryImport, Surface.cs).</summary>
internal sealed partial class Surface
{
    private static partial bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, int flags) => User.SetWindowPos(handle, after, x, y, width, height, flags);

    private static partial bool GetWindowRect(IntPtr handle, out Box box) => User.GetWindowRect(handle, out box);

    private static partial bool GetClientRect(IntPtr handle, out Box box) => User.GetClientRect(handle, out box);

    private static partial bool ClientToScreen(IntPtr handle, ref Corner point) => User.ClientToScreen(handle, ref point);

    private static class User
    {
        [DllImport("user32")]
        public static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, int flags);

        [DllImport("user32")]
        public static extern bool GetWindowRect(IntPtr handle, out Box box);

        [DllImport("user32")]
        public static extern bool GetClientRect(IntPtr handle, out Box box);

        [DllImport("user32")]
        public static extern bool ClientToScreen(IntPtr handle, ref Corner point);
    }
}
