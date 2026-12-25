using System.Security;
using Microsoft.Win32;

namespace FormsApp;

/// <summary>What the app keeps in the registry from one start to the next, and what it asks there of Windows itself.</summary>
internal static class Kept
{
    private const string Own = @"Software\FormsApp\Main window";

    public static void Run(string word)
    {
        using (RegistryKey own = Registry.CurrentUser.CreateSubKey(Own))
        {
            Program.Say($"last was {own.GetValue("last", "nothing")}");
            own.SetValue("last", word);
        }
        Program.Say($"now is {Registry.GetValue($@"HKEY_CURRENT_USER\{Own}", "last", null)}");
        Registry.SetValue(@"HKEY_CURRENT_USER\Software\Classes\.formsapp", string.Empty, "FormsApp.Document");
        Program.Say($"opens {Registry.GetValue(@"HKEY_CLASSES_ROOT\.formsapp", string.Empty, "nothing")}");
        Program.Say($"on {Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName", null)}");
        try
        {
            using RegistryKey? desktop = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true);
            desktop?.SetValue("Wallpaper", string.Empty);
            Program.Say("the desktop is changed");
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException)
        {
            Program.Say("the desktop is refused");
        }
    }
}
