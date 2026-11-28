using Avalonia.Controls;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Godot;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>C# script templates for Godot's Attach Script dialog in the project's style (<see cref="GodotScriptTemplates"/>):
/// written into its script_templates folder when the person asks, for the base classes they check, one command of Undo;
/// where Passenger's templates there no longer fit the project's style (its .editorconfig, root namespace or C# version
/// changed), offered once to write again, never written unasked; and left out of the game's build again where Godot wrote
/// its project anew.</summary>
public partial class MainWindow
{
    /// <summary>The style the folder's templates were last written in or offered for (<see cref="WorkspaceState.GodotTemplatesStyle"/>).</summary>
    private string? godotTemplatesStyle;

    private void AddGodotTemplates()
    {
        actions!.Add(new IdeAction(AppActions.GodotScriptTemplates, ActionTitles.GodotScriptTemplates, ActionGroups.Godot, _ => IdeErrors.Observe(WriteGodotTemplatesAsync()))
        {
            WhyNot = _ => Folder is null ? Refusals.NoFolder : GodotCSharpProject() is null ? Refusals.NoGodotProject : null,
            Menus = [new MenuPlace("Tools", 0, 9)],
            Words = ["Godot", "script", "template", "attach", "C#", "namespace", "style"],
            Works = AppActions.GodotScriptTemplates,
        });
    }

    /// <summary>The folder's Godot game's C# project, whose style the templates take.</summary>
    private ProjectModel? GodotCSharpProject() => Projects.FirstOrDefault(p => p.GodotFolder is not null);

    /// <summary>The Godot project's folder and the style a C# file of its project is written in, read off the window's thread.</summary>
    private async Task<(string Folder, GodotScriptStyle Style)?> GodotTemplateStyleAsync()
    {
        if (GodotCSharpProject() is not { GodotFolder: { } folder } project)
        {
            return null;
        }
        string script = Path.Combine(project.Folder, "Script.cs");
        string root = project.Property(Passenger.Host.CarriedProperties.RootNamespace) is { Length: > 0 } named ? named : Path.GetFileNameWithoutExtension(project.Path);
        bool fileScoped = Editors.ParseOptions(script).LanguageVersion >= LanguageVersion.CSharp10;
        EditorConfig config = await BackgroundWork.Run(() => EditorConfig.For(script));
        return (folder, GodotScriptTemplates.StyleOf(name => config[name], root, fileScoped));
    }

    private async Task WriteGodotTemplatesAsync()
    {
        UiThread.Check();
        if (work.Begin(AppActions.GodotScriptTemplates, GodotWording.ReadingStyle, stoppable: false) is not { } working)
        {
            return;
        }
        using (working)
        {
            (bool done, Words said) = await WriteGodotTemplatesAsync(working);
            Told(working, done, said);
        }
    }

    private async Task<(bool Done, Words Said)> WriteGodotTemplatesAsync(Working working)
    {
        if (await GodotTemplateStyleAsync() is not ({ } folder, { } style) || GodotCSharpProject() is not { } project)
        {
            return (false, Refusals.NoGodotProject);
        }
        List<CheckBox> boxes = [.. GodotScriptTemplates.Bases.Select(b => new CheckBox { Content = b, IsChecked = true })];
        StackPanel checks = new() { Spacing = Gaps.Tight };
        checks.Children.AddRange(boxes);
        string shape = style.Namespace is null ? "none" : style.FileScoped ? "file" : "block";
        string space = style.Namespace ?? string.Empty;
        working.Say(GodotWording.AskingBaseClasses);
        if (!await ConfirmAsync(GodotWording.WriteTemplatesAsked,
            GodotWording.WriteTemplatesQuestion(GodotScriptTemplates.Name, shape, space, GodotScriptTemplates.Folder, Path.GetFileName(project.Path)),
            GodotWording.WriteTemplates, checks))
        {
            return (false, GodotWording.TemplatesLeft);
        }
        List<string> bases = [.. boxes.Where(b => b.IsChecked == true).Select(b => (string)b.Content!)];
        if (bases.Count == 0)
        {
            return (false, GodotWording.NoBaseChecked);
        }
        List<(string Path, string Text)> files = [.. bases.Select(b => (GodotScriptTemplates.PathOf(folder, b), GodotScriptTemplates.Text(b, style)))];
        string? refused = await ChangeFileAsync(GodotWording.WriteTemplatesCommand, [.. files.Select(f => f.Path), project.Path], () =>
        {
            foreach ((string path, string text) in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                _ = File.Exists(path) && FileText.Load(path) is { } now ? FileText.SaveOver(path, now, text) : FileText.SaveNew(path, text);
            }
            // The templates are C# of no class Godot's names fill in, which the game's build would take for its own.
            return ProjectEdits.RemoveCompiled(project.Path, GodotScriptTemplates.Excluded(project.Folder, folder));
        });
        if (refused is not null)
        {
            return (false, GodotWording.TemplatesUnwritten(refused));
        }
        godotTemplatesStyle = Stamp(style);
        KeepWorkspace();
        return (true, GodotWording.TemplatesWritten(GodotScriptTemplates.Name, Plural.Listed(Words.Names(bases)), shape, space));
    }

    /// <summary>Where Passenger's templates in the Godot project no longer fit the project's style, and that style was not
    /// offered before: the status bar offers to write them again, once.</summary>
    private async Task OfferGodotTemplatesAsync()
    {
        UiThread.Check();
        if (!keepsWorkspace || await GodotTemplateStyleAsync() is not ({ } folder, { } style) || Stamp(style) == godotTemplatesStyle)
        {
            return;
        }
        bool stale = await BackgroundWork.Run(() => GodotScriptTemplates.Bases.Any(b => GodotScriptTemplates.PathOf(folder, b) is var path && File.Exists(path)
            && FileText.Load(path)?.Text is { } text && GodotScriptTemplates.IsPassengers(text) && text.ReplaceLineEndings("\n") != GodotScriptTemplates.Text(b, style)));
        if (!stale || Stamp(style) == godotTemplatesStyle)
        {
            return;
        }
        godotTemplatesStyle = Stamp(style);
        KeepWorkspace();
        status.Say(GodotWording.TemplatesUnfit.Shown, null, new StatusPlace(GodotWording.WriteThemAgain, () => Request(AppActions.GodotScriptTemplates)));
    }

    /// <summary>Whether the game's project is being given back its leaving out of the templates. A UI-thread field.</summary>
    private bool leavingTemplatesOut;

    /// <summary>Where Passenger's templates are in the Godot project and its C# project no longer leaves them out of its build
    /// (Godot writes the project anew as it makes a C# script with no solution beside it), the line is added back, one command
    /// of Undo, and the status bar says so.</summary>
    private async Task LeaveGodotTemplatesOutAsync()
    {
        UiThread.Check();
        if (leavingTemplatesOut || GodotCSharpProject() is not { GodotFolder: { } folder } project)
        {
            return;
        }
        leavingTemplatesOut = true;
        try
        {
            string templates = GodotScriptTemplates.Excluded(project.Folder, folder);
            bool taken = await BackgroundWork.Run(() => GodotScriptTemplates.Bases.Any(b => GodotScriptTemplates.PathOf(folder, b) is var path && File.Exists(path)
                && FileText.Load(path)?.Text is { } text && GodotScriptTemplates.IsPassengers(text)) && !RemovesTemplates(project.Path, templates));
            if (!taken)
            {
                return;
            }
            string name = Path.GetFileName(project.Path);
            string? refused = await ChangeFileAsync(GodotWording.LeaveTemplatesOutCommand, [project.Path],
                () => ProjectEdits.RemoveCompiled(project.Path, templates));
            status.Say((refused is null ? GodotWording.TemplatesLeftOutAgain(name) : GodotWording.TemplatesBuilt(name, refused)).Shown, refused is null ? null : ProblemSeverity.Warning);
        }
        finally
        {
            leavingTemplatesOut = false;
        }

        // A project that cannot be read is no project to add to.
        static bool RemovesTemplates(string project, string templates)
        {
            try
            {
                return ProjectEdits.RemovesCompiled(project, templates);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }
    }

    private static string Stamp(GodotScriptStyle style) => style.ToString();
}
