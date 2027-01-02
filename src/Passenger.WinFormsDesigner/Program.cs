using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using Passenger.Core;
using Passenger.Win32;

namespace Passenger.WinFormsDesigner;

/// <summary>The designer's start: Windows Forms set up as an app's ApplicationConfiguration sets it (visual styles, text
/// rendering) at a pixel a unit, the project's assembly loaded where it was built (its runtime configuration and dependencies
/// are the ones the designer runs with: .NET's host gave it them on Windows, and it takes them up itself elsewhere, where
/// the Windows Forms it runs on is Passenger's), and requests read on a thread of their own until Passenger closes them, the newest
/// drawn on this thread, which Windows Forms' design surface wants for its own. Standard output is the protocol's alone.</summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        (TextWriter protocol, TextReader input) = PreviewWire.Start();
        Assembly? project = null;
        if (Options.Read(args) is not { } options)
        {
            StandardOutput.Log.WriteLine("Usage: Passenger.WinFormsDesigner [--assembly PROJECT.dll] [--forms System.Windows.Forms.dll] [--packages FOLDER]...");
            return 2;
        }
        if (options.Forms is { } forms)
        {
            OwnForms.Read(forms);
        }
        if (options.Assembly is { } path)
        {
            if (!OperatingSystem.IsWindows())
            {
                foreach ((string property, string value) in RuntimeConfig.Read(path)?.Properties ?? new Dictionary<string, string>())
                {
                    AppContext.SetData(property, value);
                }
            }
            // A .NET Framework build names its dependencies in no file: they lie beside it, or on Windows in the machine's assembly cache.
            ProjectDependencies.Of(path, options.Packages, OperatingSystem.IsWindows() && OwnForms.IsFrameworks ? new AssemblyCache(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Bits).Find : null).Use();
            project = PreviewWire.Project(path, PreviewWire.ByName);
            if (project is null)
            {
                return PreviewWire.ProjectUnloaded;
            }
        }
        FormsScreen.MostWindow = FormsScreen.Longest;
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (OwnForms.IsFrameworks)
        {
            // What .NET Framework's Control.DefaultFont still asks the system for, in every language of it, where today's asks for a newer one: a form's own size goes by it.
            Application.SetDefaultFont(SystemFonts.DefaultFont);
        }
        LicenseManager.CurrentContext = new DesignLicences();
        PreviewRequests<FormDesignRequest> requests = new();
        Thread reading = new(() => requests.Read(input)) { IsBackground = true, Name = "Passenger designer requests" };
        reading.Start();
        using Designer designer = new(project);
        Designer.TakeUnheard();
        Application.ThreadException += (_, failed) => designer.Threw(failed.Exception);
        while (requests.Next() is { } request)
        {
            FormDesignWire.Answer(protocol, designer.Draw(request));
        }
        return 0;
    }

    /// <summary>Whose libraries of the assembly cache a process of this kind loads, besides those for any.</summary>
    private static string Bits => RuntimeInformation.ProcessArchitecture switch { Architecture.X86 => "32", Architecture.Arm64 => "Arm64", _ => "64" };
}

/// <summary>What the designer is started with: the project's assembly, none where it has no build; the Windows Forms it is
/// compiled against (<see cref="OwnForms"/>), and the package folders its dependencies are in.</summary>
internal sealed record Options(string? Assembly, string? Forms, IReadOnlyList<string> Packages)
{
    /// <summary>The arguments read; null where they say anything else.</summary>
    public static Options? Read(string[] args)
    {
        Options read = new(null, null, []);
        for (int i = 0; i < args.Length; i += 2)
        {
            if (i + 1 == args.Length)
            {
                return null;
            }
            string given = args[i + 1];
            switch (args[i])
            {
                case "--assembly":
                    read = read with { Assembly = given };
                    break;
                case "--forms":
                    read = read with { Forms = given };
                    break;
                case "--packages":
                    read = read with { Packages = [.. read.Packages, given] };
                    break;
                default:
                    return null;
            }
        }
        return read;
    }
}
