using System.Security;
using System.Text;

namespace Passenger.Win32;

/// <summary>What a person's apps have the system start at login (the registry's Run): each an item of the system's own, below its folder for them, which the
/// person sees and switches off in its settings: a launch agent on a Mac, a desktop entry's autostart on Linux. An item is written only where an app
/// asks for another than it has: one the person took away or switched off stays so. Only items made here are touched.</summary>
internal sealed class LoginItems(string folder, bool isMac)
{
    /// <summary>The person's own, by where the system looks for them: what names another home gives another.</summary>
    public static LoginItems Persons { get; } = OperatingSystem.IsMacOS()
        ? new LoginItems(Path.Combine(FolderOf(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents"), isMac: true)
        : new LoginItems(Path.Combine(FolderOf(Environment.SpecialFolder.ApplicationData), "autostart"), isMac: false);

    private static string FolderOf(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);

    private string FileOf(string name) => Path.Combine(folder, $"passenger-forms.{RegistryFiles.FileNameOf(name)}{(isMac ? ".plist" : ".desktop")}");

    /// <summary>Has a program start at login, by the app's own name for it.</summary>
    /// <exception cref="IOException">The item can't be written.</exception>
    public void Put(string name, string program, IReadOnlyList<string> arguments)
    {
        string file = FileOf(name), text = isMac ? AgentOf(name, program, arguments) : EntryOf(name, program, arguments), written = $"{file}.{Guid.NewGuid():N}.tmp";
        if (!isMac && File.Exists(file))
        {
            // Switched off by the person, it stays so with whatever the app starts now.
            text += string.Concat(File.ReadLines(file).Where(line => line is "Hidden=true" or "X-GNOME-Autostart-enabled=false").Select(line => line + "\n"));
        }
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(written, text);
            File.Move(written, file, overwrite: true);
        }
        finally
        {
            File.Delete(written);
        }
    }

    public void Remove(string name)
    {
        if (Directory.Exists(folder))
        {
            File.Delete(FileOf(name));
        }
    }

    /// <summary>A launch agent as launchd.plist(5) has it, in a session with windows alone.</summary>
    private static string AgentOf(string name, string program, IReadOnlyList<string> arguments) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
            <key>Label</key>
            <string>passenger-forms.{SecurityElement.Escape(name)}</string>
            <key>ProgramArguments</key>
            <array>
        {string.Join('\n', arguments.Prepend(program).Select(each => $"        <string>{SecurityElement.Escape(each)}</string>"))}
            </array>
            <key>RunAtLoad</key>
            <true/>
            <key>LimitLoadToSessionType</key>
            <string>Aqua</string>
        </dict>
        </plist>

        """;

    /// <summary>A desktop entry by freedesktop.org's specification: a value's backslashes are written twice, and in Exec what is in quotes has its own before them.</summary>
    private static string EntryOf(string name, string program, IReadOnlyList<string> arguments)
    {
        return $"[Desktop Entry]\nType=Application\nName={Value(name)}\nExec={Value(string.Join(' ', arguments.Prepend(program).Select(Quoted)))}\n";

        static string Value(string text) => text.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("\n", @"\n", StringComparison.Ordinal).Replace("\r", @"\r", StringComparison.Ordinal).Replace("\t", @"\t", StringComparison.Ordinal);

        static string Quoted(string argument)
        {
            StringBuilder quoted = new("\"");
            foreach (char each in argument)
            {
                quoted.Append(each is '"' or '`' or '$' or '\\' ? "\\" : each == '%' ? "%" : string.Empty).Append(each);
            }
            return quoted.Append('"').ToString();
        }
    }
}
