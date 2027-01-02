using System.Xml.Linq;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>What a Windows Forms app has start at login, as an item of the system's own (src/Passenger.Win32's LoginItems), in a folder of the test's.</summary>
public sealed class LoginItemsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("login-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void On_Linux_an_entry_runs_the_program_with_its_arguments_and_stays_off_once_the_person_switched_it_off()
    {
        LoginItems items = new(folder, isMac: false);
        items.Put("My tool", "/opt/a tool/tool", ["--at", "a \"b\" $c `d` 50% e\\f"]);
        string file = Assert.Single(Directory.GetFiles(folder));
        string[] lines = File.ReadAllLines(file);
        Assert.Equal(["[Desktop Entry]", "Type=Application", "Name=My tool", """Exec="/opt/a tool/tool" "--at" "a \\"b\\" \\$c \\`d\\` 50%% e\\\\f" """.TrimEnd()], lines);

        File.AppendAllText(file, "X-GNOME-Autostart-enabled=false\nComment=the person's\n");
        items.Put("My tool", "/opt/new", []);
        lines = File.ReadAllLines(file);
        Assert.Contains("Exec=\"/opt/new\"", lines);
        Assert.Equal("X-GNOME-Autostart-enabled=false", lines[^1]);
        items.Remove("MY TOOL ");
        Assert.True(File.Exists(file), "another's item went");
        items.Remove("My tool");
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public void On_a_Mac_an_agent_runs_the_program_with_its_arguments_as_the_session_begins()
    {
        LoginItems items = new(folder, isMac: true);
        items.Put("Tool & <co>", "/Applications/A & B.app/Contents/MacOS/tool", ["<x>", "a b"]);
        XElement agent = XDocument.Load(Assert.Single(Directory.GetFiles(folder, "*.plist"))).Root!.Element("dict")!;
        Assert.Equal(["/Applications/A & B.app/Contents/MacOS/tool", "<x>", "a b"], agent.Element("array")!.Elements("string").Select(each => each.Value));
        Assert.Equal("passenger-forms.Tool & <co>", agent.Element("string")!.Value);
        Assert.Equal(["Label", "ProgramArguments", "RunAtLoad", "LimitLoadToSessionType"], agent.Elements("key").Select(each => each.Value));
    }
}
