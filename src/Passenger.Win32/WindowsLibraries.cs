namespace Passenger.Win32;

/// <summary>Windows' own libraries whose functions are answered, as a program names them.</summary>
internal static class WindowsLibraries
{
    private static readonly HashSet<string> All = new(StringComparer.OrdinalIgnoreCase)
    {
        "user32", "gdi32", "gdiplus", "uxtheme", "comctl32", "comdlg32", "kernel32", "ntdll", "advapi32", "ole32", "oleaut32", "shell32", "shlwapi", "shcore", "imm32",
        "dwmapi", "msimg32", "msftedit", "riched20", "oleacc", "uiautomationcore", "wtsapi32", "winspool.drv", "powrprof", "hhctrl.ocx", "api-ms-win-shcore-scaling-l1-1-1",
        "api-ms-win-core-winrt-l1-1-0", "api-ms-win-core-winrt-string-l1-1-0", "api-ms-win-core-com-l1-1-0", "crypt32", "cryptui", "wevtapi", "winmm", "pdh", "psapi", "wininet",
    };

    /// <summary>Windows' own beside those, of which no function is answered.</summary>
    private static readonly HashSet<string> Others = new(StringComparer.OrdinalIgnoreCase)
    {
        "avicap32", "avifil32", "bcrypt", "bluetoothapis", "bthprops.cpl", "cfgmgr32", "credui", "d3d9", "d3d11", "d3dcompiler_47", "dbghelp", "dinput8", "dnsapi", "dsound", "dxgi", "hid", "imagehlp",
        "mapi32", "mf", "mfplat", "mpr", "mscms", "msi", "msvcrt", "msvfw32", "ncrypt", "netapi32", "normaliz", "odbc32", "oledlg", "opengl32", "propsys", "rasapi32", "rpcrt4", "secur32", "setupapi", "ucrtbase", "urlmon",
        "userenv", "usp10", "version", "wer", "winhttp", "winscard", "wintrust", "winusb", "wlanapi", "ws2_32", "wsock32", "xinput1_4", "xinput1_3", "xinput9_1_0",
    };

    public static bool Has(string name) => All.Contains(Stem(name));

    /// <summary>Whether a library is Windows' own, answered or not.</summary>
    public static bool IsWindows(string name) => Has(name) || Others.Contains(Stem(name));

    private static string Stem(string name) => name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
}
