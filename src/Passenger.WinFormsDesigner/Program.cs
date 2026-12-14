using System.ComponentModel;
using System.ComponentModel.Design;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows.Forms;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>The designer's start: Windows Forms set up as an app's ApplicationConfiguration sets it (visual styles, text
/// rendering) at a pixel a unit, the project's assembly loaded where it was built (its runtime configuration and dependencies
/// are the ones the designer runs with), and requests read on a thread of their own until Passenger closes them, the newest
/// drawn on this thread, which Windows Forms' design surface wants for its own. Standard output is the protocol's alone.</summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        (TextWriter protocol, TextReader input) = PreviewWire.Start();
        Assembly? project = null;
        if (args is ["--assembly", { } path])
        {
            project = PreviewWire.Project(path, PreviewWire.ByName);
            if (project is null)
            {
                return PreviewWire.ProjectUnloaded;
            }
        }
        else if (args is not ([] or ["--capture"] or ["--capture-text"]))
        {
            StandardOutput.Log.WriteLine("Usage: Passenger.WinFormsDesigner [--assembly PROJECT.dll | --capture | --capture-text]");
            return 2;
        }
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        LicenseManager.CurrentContext = new DesigntimeLicenseContext();
        // Windows Forms' own facts written as data, for a design drawn where Windows Forms does not run (just winforms-data).
        if (args is ["--capture"])
        {
            // A kind failing as the surface draws it is said and passed over, where Windows Forms would ask a person.
            Application.ThreadException += (_, failed) => StandardOutput.Log.WriteLine($"Windows Forms failed as it drew: {failed.Exception}");
            protocol.WriteLine(JsonSerializer.Serialize(Capture.Kinds(), FormFactsWire.Facts));
            return 0;
        }
        if (args is ["--capture-text"])
        {
            protocol.WriteLine(JsonSerializer.Serialize(Capture.Text(Capture.Faces, 8, 24, Capture.Ranges, Capture.Samples), FormFactsWire.Text));
            return 0;
        }
        PreviewRequests<FormDesignRequest> requests = new();
        Thread reading = new(() => requests.Read(input)) { IsBackground = true, Name = "Passenger designer requests" };
        reading.Start();
        using Designer designer = new(project);
        while (requests.Next() is { } request)
        {
            FormDesignWire.Answer(protocol, designer.Draw(request));
        }
        return 0;
    }
}
