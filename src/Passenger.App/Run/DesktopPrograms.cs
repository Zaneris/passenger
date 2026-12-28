using System.Reflection.PortableExecutable;
using System.Text;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

namespace Passenger.App.Run;

/// <summary>A desktop app a start runs: what it is in words, the file it runs from, and what keeps a startup hook given to
/// the start from reaching it, in words; null where the hook goes in with it.</summary>
public sealed record DesktopProgram(Words Called, string File, Words? PastHooks = null)
{
    /// <summary>Whether it is its own build that keeps startup hooks out, the start handing them on.</summary>
    public bool BuiltWithout { get; init; }
}

/// <summary>What desktop app a program's start runs, read from the start itself: the program it names, the assembly a
/// <c>dotnet</c> is given, the project a <c>dotnet run</c> builds or its arguments name. A native program reads by a Mac's
/// bundle or what it links; one of no framework known here (a native Linux program's, a script's) reads as none, and a
/// project no build has made a program of reads by what the project says.</summary>
public static class DesktopPrograms
{
    /// <summary>An app built with Avalonia, as <see cref="Of"/> names it.</summary>
    public static Words Avalonia => LaunchWords.AvaloniaApp;

    private static Words WindowsDesktop => LaunchWords.WindowsDesktopApp;

    private static Words Windowed => LaunchWords.WindowedProgram;

    private static Words MacApp => LaunchWords.MacApp;

    private static Words Maui => LaunchWords.MauiApp;

    /// <summary>The assembly found beside an Avalonia app: its Application, its windows and their controls, which a program
    /// taking Avalonia.Base alone (Avalonia's geometry, colours, values) has none of.</summary>
    public const string AvaloniaAssembly = "Avalonia.Controls.dll";

    /// <summary>The package a project takes Avalonia by, or a package named under it.</summary>
    private const string AvaloniaPackage = "Avalonia";

    /// <summary>The packages of an Avalonia head that runs in a browser or on a device, where no inspector reaches it.</summary>
    private static readonly string[] AvaloniaElsewhere = ["Avalonia.Browser", "Avalonia.Android", "Avalonia.iOS"];

    /// <summary>The packages that bring Avalonia's desktop platforms (X11, Win32, macOS), a MAUI app's Avalonia head's too.</summary>
    private static readonly string[] AvaloniaDesktop = ["Avalonia.Desktop", "Avalonia.Controls.Maui.Desktop"];

    /// <summary>What a <c>dotnet run</c> of a project no window has loaded is, nothing having been read of it.</summary>
    public static Words UnreadProject => LaunchWords.UnreadProject;

    /// <summary>The UI frameworks that make a program a desktop app, with what such an app is called: the assembly found beside
    /// it, and the package a project takes the framework by, or a package named under it.</summary>
    private static readonly (string File, Words Called, string Package)[] Frameworks =
    [
        (AvaloniaAssembly, Avalonia, AvaloniaPackage), (WinUIAssembly, LaunchWords.WinUIApp, "Microsoft.WindowsAppSDK"), ("Microsoft.Maui.dll", Maui, "Microsoft.Maui.Controls"),
        ("Uno.UI.dll", LaunchWords.UnoApp, "Uno.WinUI"), ("Eto.dll", LaunchWords.EtoApp, "Eto.Forms"), ("GtkSharp.dll", LaunchWords.GtkApp, "GtkSharp"),
        (FormsLayer, WindowsDesktop, FormsPackage.Id),
    ];

    /// <summary>The libraries that open a macOS program's windows, as each is named or begins, for a program that links one.</summary>
    private static readonly string[] MacWindows = ["AppKit", "Cocoa", "SwiftUI", "UIKit", "QtGui", "QtWidgets", "libSDL2", "libSDL3", "libglfw", "libgtk-", "libwx_osx"];

    /// <summary>How much of a program is read at a time for what it carries inside it.</summary>
    private const int Chunk = 1024 * 1024;

    /// <summary>What desktop app a program's file is, in words ("an Avalonia app"): one of a UI framework found beside it, a
    /// WindowsDesktop one (WPF, Windows Forms), one in a Mac's app bundle, a Mac's program that links what opens windows or
    /// carries a UI framework inside it, or one built as a windowed program (OutputType WinExe); null for any other.</summary>
    public static Words? Of(string file)
    {
        string folder = Path.GetDirectoryName(file)!;
        foreach ((string framework, Words called, _) in Frameworks)
        {
            if (File.Exists(Path.Combine(folder, framework)))
            {
                return called;
            }
        }
        try
        {
            if (RuntimeConfig.Read(file)?.OnWindowsDesktop == true)
            {
                return WindowsDesktop;
            }
            if (MacBundles.Of(file) is not null)
            {
                return MacApp;
            }
            using FileStream stream = File.OpenRead(file);
            if (MachOFile.Libraries(stream) is { } libraries)
            {
                return libraries.Any(OpensWindows) ? MacApp : Carried(stream);
            }
            stream.Position = 0;
            using PEReader reader = new(stream);
            return reader.PEHeaders.PEHeader?.Subsystem == Subsystem.WindowsGui ? Windowed : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return null;
        }
    }

    /// <summary>Whether a program's file is an Avalonia app's, <see cref="AvaloniaAssembly"/> beside it.</summary>
    public static bool BesideAvalonia(string file) => File.Exists(Path.Combine(Path.GetDirectoryName(file)!, AvaloniaAssembly));

    /// <summary>What a Windows Forms app that runs off Windows has beside it, by the package it references.</summary>
    private const string FormsLayer = FormsPackage.Id + "/Passenger.FormsLayer.dll";

    /// <summary>Whether a program's file is a Windows Forms app's that runs on this system, off Windows.</summary>
    public static bool BesideFormsLayer(string file) => !OperatingSystem.IsWindows() && File.Exists(Path.Combine(Path.GetDirectoryName(file)!, FormsLayer));

    /// <summary>The WinUI projection found beside a WinUI app.</summary>
    public const string WinUIAssembly = "Microsoft.WinUI.dll";

    /// <summary>Whether a program's file is a WinUI app's, <see cref="WinUIAssembly"/> beside it.</summary>
    public static bool BesideWinUI(string file) => File.Exists(Path.Combine(Path.GetDirectoryName(file)!, WinUIAssembly));

    private static bool OpensWindows(string library)
    {
        string name = library[(library.LastIndexOf('/') + 1)..];
        return MacWindows.Any(windows => name == windows || (windows.StartsWith("lib", StringComparison.Ordinal) && name.StartsWith(windows, StringComparison.Ordinal)));
    }

    /// <summary>What a program carries inside it, as a single-file publish does, whose list of what it holds names each
    /// assembly: the UI framework found, in words, or null. No hook of Passenger's reads such a program's assemblies, so it
    /// is never <see cref="Avalonia"/>.</summary>
    private static Words? Carried(Stream program)
    {
        byte[][] names = [.. Frameworks.Select(f => Encoding.UTF8.GetBytes(f.File))];
        int overlap = names.Max(name => name.Length);
        byte[] read = new byte[Chunk + overlap];
        int kept = 0;
        program.Position = 0;
        while (program.Read(read, kept, Chunk) is var count and > 0)
        {
            ReadOnlySpan<byte> held = read.AsSpan(0, kept + count);
            for (int name = 0; name < names.Length; name++)
            {
                if (held.IndexOf(names[name]) >= 0)
                {
                    return LaunchWords.PublishedAsOneFile(Frameworks[name].Called);
                }
            }
            kept = Math.Min(overlap, held.Length);
            held[^kept..].CopyTo(read);
        }
        return null;
    }

    /// <summary>What desktop app a project says it is, before any build has made a file to read: by the packages it and the
    /// projects it references take, its Windows desktop framework, or its OutputType; null for any other.</summary>
    public static Words? OfProject(ProjectModel project, IReadOnlyList<ProjectModel> projects) =>
        OfProjectAndReferences(project, project.WithReferenced(projects));

    private static Words? OfProjectAndReferences(ProjectModel project, IReadOnlyList<ProjectModel> reached)
    {
        List<string> packages = [.. reached
            .SelectMany(p => p.Packages)
            .Select(p => p.Name)];
        foreach ((_, Words called, string package) in Frameworks)
        {
            if (packages.Any(taken => ProjectModel.InFamily(taken, package)))
            {
                return called;
            }
        }
        if (project.Evaluated?.Dependencies.Any(d => d.FrameworkReferences.Any(FrameworkNames.IsWindowsDesktop)) == true)
        {
            return WindowsDesktop;
        }
        return string.Equals(project.OutputType, "WinExe", StringComparison.OrdinalIgnoreCase) ? Windowed : null;
    }

    /// <summary>Whether a project is an Avalonia or WPF app of this computer's desktop by what it and the projects it references
    /// say, as a desktop head is, with no <c>Avalonia</c> package of its own; a package bringing Avalonia only its restore
    /// knows (<see cref="RestoredXaml"/>).</summary>
    public static bool TakesXaml(ProjectModel project, IReadOnlyList<ProjectModel> projects)
    {
        IReadOnlyList<ProjectModel> reached = project.WithReferenced(projects);
        return UsesXaml(project, reached, OfProjectAndReferences(project, reached));
    }

    private static bool UsesXaml(ProjectModel project, IReadOnlyList<ProjectModel> reached, Words? app) =>
        (app == Avalonia && !project.Packages.Any(p => AvaloniaElsewhere.Contains(p.Name, StringComparer.OrdinalIgnoreCase)))
        || reached.Any(p => p.Evaluated?.Dependencies.Any(d => FrameworkNames.UsesWpf(d.FrameworkReferences)) == true);

    /// <summary>Whether a project, or one it references, takes Windows Forms (its frameworks' references name it), whose app
    /// Passenger's inspector looks into on Windows.</summary>
    public static bool TakesForms(ProjectModel project, IReadOnlyList<ProjectModel> projects) =>
        UsesForms(project.WithReferenced(projects));

    internal static bool UsesForms(IReadOnlyList<ProjectModel> projects) =>
        projects.Any(p => p.Evaluated?.Dependencies.Any(d => FrameworkNames.UsesWindowsForms(d.FrameworkReferences)) == true);

    /// <summary>Whether a project itself takes a framework whose pages are XAML Passenger previews, whether it is an app or a
    /// library of views: Avalonia, WinUI or .NET MAUI by its packages, WPF by its framework reference.</summary>
    public static bool WritesXaml(ProjectModel project) =>
        project.Packages.Any(p => XamlFrameworks.Any(family => ProjectModel.InFamily(p.Name, family))) || FrameworkNames.UsesWpf(project.DesktopReferences());

    private static readonly string[] XamlFrameworks = [AvaloniaPackage, "Microsoft.WindowsAppSDK", "Microsoft.Maui.Controls"];

    /// <summary>Whether Passenger's inspector looks into the app a project builds, by what it and the projects it references
    /// say: an Avalonia or WPF app of this computer's desktop (<see cref="TakesXaml"/>), a Windows Forms app
    /// (<see cref="TakesForms"/>), a WinUI app or a .NET MAUI app; never one on .NET Framework, whose program no inspector of
    /// Passenger's reaches.</summary>
    public static bool Inspected(ProjectModel project, IReadOnlyList<ProjectModel> projects) => InspectedReaching.Of(project, projects);

    /// <summary><see cref="Inspected"/> of a project and the projects it reaches, kept while they stand as they were.</summary>
    private static readonly ReachFact<bool> InspectedReaching = new((project, reached) =>
    {
        if (project.NetFrameworkOf() is not null)
        {
            return false;
        }
        Words? app = OfProjectAndReferences(project, reached);
        return UsesXaml(project, reached, app) || UsesForms(reached) || app == Maui || app == LaunchWords.WinUIApp;
    });

    /// <summary>Whether a framework's own packages, as evaluated, bring Avalonia's desktop platforms (<see cref="AvaloniaDesktop"/>),
    /// so its app runs on this computer's desktop.</summary>
    public static bool TakesAvaloniaDesktop(FrameworkDependencies framework) =>
        framework.Packages.Any(p => AvaloniaDesktop.Contains(p.Name, StringComparer.OrdinalIgnoreCase));

    /// <summary>Whether a restore resolved Avalonia for this computer's desktop, whichever package or project brought it.</summary>
    public static bool RestoredXaml(RestoredVersions restored) => restored.Holds(AvaloniaPackage) && !AvaloniaElsewhere.Any(restored.Holds);

    /// <summary>What desktop app a project named in a plan's project's place is by what the window has loaded: on Linux, where
    /// what it starts finds no display, nothing need be known of one it has not.</summary>
    public static Words? OfNamed(string project, IReadOnlyList<ProjectModel> projects) =>
        projects.FirstOrDefault(p => PathNames.Same(p.Path, project) || PathNames.Same(p.Folder, project)) is { } loaded ? OfProject(loaded, projects)
            : OperatingSystem.IsLinux() ? null
            : UnreadProject;

    /// <summary>The project or file-based program a <c>dotnet run</c> or <c>dotnet watch</c> names, in
    /// <paramref name="folder"/>; null where it names none, and runs the project of the folder it starts in.</summary>
    public static string? NamedProject(string program, IReadOnlyList<string> arguments, string folder)
    {
        if (!IsDotnet(program) || arguments is not [("run" or "watch"), ..])
        {
            return null;
        }
        for (int at = 1; at < arguments.Count && arguments[at] != "--"; at++)
        {
            string argument = arguments[at];
            string? named = argument is "--project" or "-p" or "--file" ? arguments.ElementAtOrDefault(at + 1)
                : argument.StartsWith("--project=", StringComparison.Ordinal) || argument.StartsWith("--file=", StringComparison.Ordinal) ? argument[(argument.IndexOf('=', StringComparison.Ordinal) + 1)..]
                : !argument.StartsWith('-') && argument.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? argument
                : null;
            if (named is not null)
            {
                return PathNames.Canonical(Path.Combine(folder, named));
            }
        }
        return null;
    }

    /// <summary>The desktop app a start runs, or null for a start that runs none: <paramref name="program"/> with its
    /// <paramref name="arguments"/> in <paramref name="folder"/>, read before the project's <paramref name="built"/> program a
    /// script may wrap, where another .NET program is what runs; a <c>dotnet run</c> runs what its project builds,
    /// <paramref name="target"/>, or <paramref name="other"/>, a project it names in that one's place. A file no build has
    /// made yet, and a project named, is what the project says it is, <paramref name="declared"/>.</summary>
    public static DesktopProgram? Started(string program, IReadOnlyList<string> arguments, string folder, string? built, string? target, Words? declared, string? other = null)
    {
        if (IsDotnet(program) && arguments is [("run" or "watch") and var command, ..])
        {
            return (other ?? target) is { } runs && ((other is null ? Of(runs) : null) ?? declared) is { } own
                ? new DesktopProgram(own, runs, LaunchWords.DotnetStartsUninspected(command))
                : null;
        }
        if (Runs(program, arguments, folder) is { } file)
        {
            if (Of(file) is { } called)
            {
                return Hooked(called, file, Configured(program, arguments, folder));
            }
            // A .NET program (an assembly, an apphost) takes a hook given to the start out of whatever it starts in turn.
            if ((built is null || !PathNames.Same(file, built)) && (IsDotnet(program) || RuntimeConfig.Read(file) is not null))
            {
                return null;
            }
        }
        return built is not null && (Of(built) ?? declared) is { } wrapped ? Hooked(wrapped, built, RuntimeConfig.Read(built)) : null;
    }

    /// <summary>Whether a program is the <c>dotnet</c> host.</summary>
    public static bool IsDotnet(string program) => string.Equals(Path.GetFileNameWithoutExtension(program), "dotnet", StringComparison.OrdinalIgnoreCase);

    /// <summary>The file a start runs: the assembly a <c>dotnet</c> is given, past <c>exec</c> and its options, each of which
    /// takes a value; else the program, where it is a path; null for any other of the .NET CLI's commands or a name no search found.</summary>
    private static string? Runs(string program, IReadOnlyList<string> arguments, string folder)
    {
        if (!IsDotnet(program))
        {
            return Path.IsPathFullyQualified(program) ? program : null;
        }
        int at = arguments is ["exec", ..] ? 1 : 0;
        while (at < arguments.Count && arguments[at].StartsWith('-'))
        {
            at += 2;
        }
        return at < arguments.Count && arguments[at].EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? Path.Combine(folder, arguments[at]) : null;
    }

    /// <summary>A program a start hands its hooks to, which go in unless its runtime configuration turns them off.</summary>
    private static DesktopProgram Hooked(Words called, string file, RuntimeConfig? configured)
    {
        bool without = configured?.Switch(RuntimeSwitches.StartupHooks) == false;
        return new DesktopProgram(called, file, without ? LaunchWords.HooksOff : null) { BuiltWithout = without };
    }

    /// <summary>The runtime configuration the program a start runs is started on, as <see cref="Runs"/> finds it: the one a
    /// <c>dotnet</c> is given, else its build's; null for a program with none.</summary>
    public static RuntimeConfig? Configured(string program, IReadOnlyList<string> arguments, string folder) =>
        Runs(program, arguments, folder) is { } file ? RuntimeConfig.OfRun(file, IsDotnet(program) ? arguments : []) : null;
}
