namespace Passenger.Win32;

/// <summary>Windows' own libraries whose functions are answered, as a program names them.</summary>
internal static class WindowsLibraries
{
    private static readonly HashSet<string> All = new(StringComparer.OrdinalIgnoreCase)
    {
        "user32", "gdi32", "gdiplus", "uxtheme", "comctl32", "comdlg32", "kernel32", "ntdll", "advapi32", "ole32", "oleaut32", "shell32", "shlwapi", "shcore", "imm32",
        "dwmapi", "msimg32", "msftedit", "riched20", "oleacc", "uiautomationcore", "wtsapi32", "winspool.drv", "powrprof", "hhctrl.ocx", "api-ms-win-shcore-scaling-l1-1-1",
        "api-ms-win-core-winrt-l1-1-0", "api-ms-win-core-winrt-string-l1-1-0", "crypt32", "cryptui", "wevtapi", "winmm", "pdh", "psapi", "wininet",
    };

    public static bool Has(string name) => All.Contains(name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name);
}
