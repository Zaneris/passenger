using System.ComponentModel;
using System.Diagnostics;

namespace FormsApp;

/// <summary>The app starting itself again, what isn't there, and, where the test has something stand in for what opens them, a folder, a file and a page.</summary>
internal static class Starts
{
    public static void Run(string word)
    {
        const string Again = "again", Folder = @"C:\Letters", Letter = Folder + @"\a list.txt";
        if (word == Again)
        {
            Program.Say("started again");
            return;
        }
        using (Process again = Process.Start(new ProcessStartInfo(Application.ExecutablePath, $"starts {Again}") { UseShellExecute = true })!)
        {
            again.WaitForExit();
            Program.Say($"again ended with {again.ExitCode}");
        }
        foreach (string name in new[] { "cmd.exe", "find", "powershell", @"C:\Windows\regedit.exe" })
        {
            try
            {
                Process.Start(new ProcessStartInfo(name, "/x") { UseShellExecute = true })!.Dispose();
                Program.Say($"{name} started");
            }
            catch (Win32Exception refused)
            {
                Program.Say($"{name} refused as {refused.NativeErrorCode}, {(refused.Message.Contains(Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase) ? "by its name" : refused.Message)}");
            }
        }
        if (word != "opens")
        {
            return;
        }
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Letter, "a letter");
        ProcessStartInfo selects = new("explorer.exe", $"/select,\"{Letter}\"");
        foreach (ProcessStartInfo start in new[] { new("explorer.exe", Folder), selects, new ProcessStartInfo("notepad.exe") { ArgumentList = { Letter } }, new(Letter) { UseShellExecute = true }, new("https://example.org/a?b=c&d") { UseShellExecute = true } })
        {
            using Process? opens = Process.Start(start);
            opens?.WaitForExit();
        }
        Program.Say($"asked for {selects.FileName} {selects.Arguments}");
    }
}
