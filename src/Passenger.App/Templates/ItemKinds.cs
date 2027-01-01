using System.ComponentModel;
using System.Diagnostics;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Templates;

/// <summary>The kinds of item a folder takes, one rule for New Item and Add: the item templates of its project's
/// language and those of none, dotnet new's beside Passenger's own, a kind's own of Passenger's only in a project of that
/// kind; those its project's kind puts first (<see cref="FirstOf"/>) lead, and with Passenger's own they are the common ones
/// Add offers, New Item listing the rest after. What makes one from dotnet new's templates is here too, so both make
/// it alike (<see cref="RunAsync"/>).</summary>
public static partial class ItemKinds
{
    /// <summary>An option New Item and Add give a template themselves rather than show among its options.</summary>
    public const string NamespaceOption = "namespace";

    /// <summary>The short names of the item templates a project's kind puts first, in their order: a database project's SQL
    /// file, a Blazor project's Razor component and page (the component alone where its code runs in the browser), another web
    /// project's controllers, a MAUI project's XAML page and view, an Avalonia project's window and user control, a WPF's and
    /// a Windows Forms project's own items (both for one of both), a test project's framework's test class
    /// (<see cref="TestFramework.ItemTemplate"/>); none for any other.</summary>
    public static IReadOnlyList<string> FirstOf(ProjectModel? project) => project switch
    {
        null => [],
        _ when DatabaseProjects.Is(project.Path) => [OwnTemplates.SqlFileName],
        { RunsInBrowser: true } => [OwnTemplates.RazorComponentName],
        { IsWeb: true } web when web.Evaluated?.Items.Any(i => i.Path.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase)) == true =>
            [OwnTemplates.RazorComponentName, "page"],
        { IsWeb: true } => ["apicontroller", "mvccontroller"],
        _ when Takes(project, "Microsoft.Maui.Controls") || string.Equals(project.Property(MSBuildNames.UseMaui), "true", StringComparison.OrdinalIgnoreCase) =>
            ["maui-page-xaml", "maui-view-xaml"],
        _ when Takes(project, "Avalonia") => ["avalonia.window", "avalonia.usercontrol"],
        _ when Desktop(project) is ({ } wpf, { } forms) && (wpf || forms) =>
            [.. wpf ? OwnTemplates.WpfItems : [], .. forms ? OwnTemplates.WindowsFormsItems : []],
        _ when TestFrameworks.All.FirstOrDefault(f => f.ItemTemplate is not null && f.IsOf(project)) is { ItemTemplate: { } test } => [test],
        _ => [],
    };

    /// <summary>Whether a template makes something in a folder of this language (C#, F#, VB; null outside a project): one
    /// of the language's, or of none.</summary>
    public static bool Fits(ProjectTemplate template, string? language) =>
        template.Languages.Count == 0 || language is not null && template.Languages.Contains(language);

    /// <summary>The common kinds the top of Add offers a folder, in groups: Passenger's own C# types where the folder's code is
    /// C#, then its project kind's own (of Passenger's, and of a read of dotnet new's once one is read).</summary>
    public static IReadOnlyList<IReadOnlyList<ProjectTemplate>> Common(ItemTarget target, TemplateCatalog? read)
    {
        List<ProjectTemplate> own = Own(target);
        IReadOnlyList<ProjectTemplate>[] groups =
        [
            [.. own.Where(t => t.Own!.DeclaresType && FirstPlace(target, t) == int.MaxValue)],
            FirstAmong(target, [.. (read?.Items ?? []).Where(t => Fits(t, target.Language)), .. own]),
        ];
        return [.. groups.Where(g => g.Count > 0)];
    }

    /// <summary>Passenger's own templates a folder takes: those of its language, a kind's own only where its project's kind
    /// puts it first, a Razor component where the kind makes them, and the scripts of the Unity project it is in
    /// (<see cref="OwnTemplates.UnityScriptsIn"/>).</summary>
    private static List<ProjectTemplate> Own(ItemTarget target) =>
        [.. OwnTemplates.All.Concat(OwnTemplates.BasicForms).Where(t => Fits(t, target.Language) && (!t.Own!.OfKind || FirstPlace(target, t) < int.MaxValue)),
            .. target.Language == "C#" && target.First.Contains(OwnTemplates.RazorComponentName) ? [OwnTemplates.RazorComponent(target.RenderModes)] : Array.Empty<ProjectTemplate>(),
            .. target.Unity is { } project ? OwnTemplates.UnityScriptsIn(project) : []];

    /// <summary>dotnet new's items a web server answers with, which a project whose code runs in the browser has no use of.</summary>
    private static readonly string[] Servers = ["page", "view", "viewimports", "viewstart", "apicontroller", "mvccontroller"];

    /// <summary>Why New Item and Add make no template of dotnet new's in a folder not trusted, whose project dotnet new
    /// evaluates there (its dry run as its Create); null for Passenger's own, which write text alone, and in a folder trusted.</summary>
    public static Words? Untrusted(ItemTarget target, ProjectTemplate template) =>
        template.PassengersOwn || WorkspaceTrust.Trusts(target.Folder) ? null : Refusals.Untrusted;

    /// <summary>Why a template is not made in a folder, where it is listed greyed saying so: what it makes needs a server where the
    /// code runs in the browser, or dotnet new refuses it, by the machine's refusal read with the templates, else its project-capability constraints' of the project it finds (<see cref="TemplateConstraints"/>);
    /// null for one it makes there, and for Passenger's own, which have none.</summary>
    public static Words? WhyNot(ItemTarget target, ProjectTemplate template)
    {
        if (template.PassengersOwn)
        {
            return null;
        }
        if (target.InBrowser && template.ShortNames.Any(s => Servers.Contains(s, StringComparer.OrdinalIgnoreCase)))
        {
            return TemplateWords.NeedsServer;
        }
        TemplateVariant variant = template.Variant(target.Language, null);
        return variant.Refused ?? TemplateConstraints.InProject(variant.Constraints, target.Project);
    }

    /// <summary>The files dotnet new's dry run says it would make (its <c>Create:</c> lines), each a full path under the folder
    /// it was asked to make them in.</summary>
    public static IReadOnlyList<string> DryRunFiles(string output, string folder) =>
        [.. output.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("Create:", StringComparison.Ordinal))
            .Select(l => Path.GetFullPath(Path.Combine(folder, l["Create:".Length..].Trim())))];

    /// <summary>Why dotnet new made nothing of an item, in one sentence naming it and dotnet new's first reason (a line ending
    /// in a colon with the line after it, its runs of spaces one), and all dotnet new said, which a dialog keeps behind it.</summary>
    public static (Words Why, string Details) NotCreated(string name, ChildResult result)
    {
        string spoken = (result.Error.AsSpan().IsWhiteSpace() ? result.Output : result.Error).Trim();
        string[] lines = [.. spoken.Split('\n').Select(l => string.Join(' ', l.Split(' ', '\t', '\r').Where(w => w.Length > 0))).Where(l => l.Length > 0)];
        if (lines.Length == 0)
        {
            return (TemplateWords.NotCreated(name, result.Ending), spoken);
        }
        string reason = lines[0].EndsWith(':') && lines.Length > 1 ? $"{lines[0]} {lines[1]}" : lines[0];
        return (TemplateWords.NotCreated(name, Words.Verbatim(TextCuts.To(reason, MostReason))), spoken);
    }

    /// <summary>The most characters a failure's sentence gives dotnet new's reason.</summary>
    private const int MostReason = 200;

    /// <summary>What an item template is known by across reads: Passenger's own by its name, dotnet new's by its short name.</summary>
    public static string KeyOf(ProjectTemplate template) =>
        template.Own is not null ? $"passenger:{template.Name}" : template.ShortName.ToLowerInvariant();

    /// <summary>Where New Item keeps what it made last for a folder: the project file dotnet new finds there, else the folder.</summary>
    public static string PlaceOf(ItemTarget target) => target.Project.Files is [{ } project] ? project : target.Folder;

    /// <summary>Whether dotnet new is given the folder's namespace for a template: it takes one.</summary>
    public static bool TakesNamespace(TemplateVariant variant) =>
        variant.Options.Any(o => o.Name.Equals(NamespaceOption, StringComparison.OrdinalIgnoreCase));

    /// <summary>dotnet new's arguments for an item: the template, the name (where it takes one), where it goes (none in the
    /// line a dialog shows), the namespace (where given), the language, and the options given.</summary>
    public static List<string> Arguments(ProjectTemplate template, TemplateVariant variant, string name, string? output, string? space, IEnumerable<string> options)
    {
        List<string> arguments = [template.ShortName];
        if (template.TakesName)
        {
            arguments.AddRange(["--name", name]);
        }
        if (output is not null)
        {
            arguments.AddRange(["--output", output, "--no-update-check"]);
        }
        if (space is not null)
        {
            arguments.AddRange(["--namespace", space]);
        }
        if (variant.Language is { } language)
        {
            arguments.AddRange(["--language", language]);
        }
        arguments.AddRange(options);
        return arguments;
    }

    /// <summary>dotnet new run into a folder with these arguments (<see cref="Arguments"/>, its output given), the folder made where it is not
    /// there: what it made by the name and template given, else why not in a sentence and all it said (<see cref="NotCreated"/>),
    /// anything it left taken away, and so too once stopped. Refused in a folder not trusted, whose project dotnet new evaluates.</summary>
    public static async Task<(MadeItem? Made, Words? WhyNot, string? Details)> RunAsync(ProjectTemplate template, string folder, string name, IReadOnlyList<string> arguments,
        CancellationToken cancel)
    {
        if (!WorkspaceTrust.Trusts(folder))
        {
            return (null, Refusals.Untrusted, null);
        }
        IReadOnlyList<string> under = await BackgroundWork.Run(() => CommandHistory.NotThere(folder));
        // Null until the folder was read: until then nothing in it is known to be dotnet new's.
        HashSet<string>? before = null;
        bool kept = false;
        ProcessStartInfo start = ProjectTemplates.NewCommand(arguments, folder);
        try
        {
            HashSet<string> there = before = await BackgroundWork.Run(() =>
            {
                Directory.CreateDirectory(folder);
                return Entries(folder);
            });
            Task<ChildResult> run = ChildProcesses.RunAsync(start, limit: TimeSpan.FromMinutes(5), cancel: cancel);
            BackgroundWork.Track(run);
            ChildResult made = await run;
            (List<string> files, List<string> folders) = await BackgroundWork.Run(() => MadeSince(there, Entries(folder)));
            if (!made.Succeeded)
            {
                (Words why, string details) = NotCreated(name, made);
                return (null, why, details);
            }
            if (files.Count + folders.Count == 0)
            {
                return (null, TemplateWords.MadeNothing(template.ShortName, folder), null);
            }
            kept = true;
            // With folders of the template's own in it, the folder made for them is one it made whole.
            return (under.Count > 0 && folders.Count > 0 ? new MadeItem(name, template.Titled, [], [PathNames.Canonical(under[0])], [])
                : new MadeItem(name, template.Titled, files, folders, []) { Under = under }, null, null);
        }
        catch (Exception error) when (error is Win32Exception or IOException or UnauthorizedAccessException)
        {
            return (null, before is null ? MainWindow.NotMade(Path.GetFileName(folder), error) : ProcessRunner.WhyNotStarted(start, error), null);
        }
        catch (TimeoutException error)
        {
            return (null, RefusedException.Of(error), null);
        }
        finally
        {
            if (!kept)
            {
                await BackgroundWork.Run(() =>
                {
                    if (before is not null)
                    {
                        (List<string> files, List<string> folders) = MadeSince(before, Entries(folder));
                        TakeAway(files, folders);
                    }
                    CommandHistory.TakeAwayEmpty([.. under.Where(Directory.Exists)]);
                });
            }
        }
    }

    /// <summary>The templates among these the project's kind puts first, in its order.</summary>
    private static IReadOnlyList<ProjectTemplate> FirstAmong(ItemTarget target, IReadOnlyList<ProjectTemplate> theirs) =>
        [.. theirs.Where(t => FirstPlace(target, t) < int.MaxValue).OrderBy(t => FirstPlace(target, t))];

    private static int FirstPlace(ItemTarget target, ProjectTemplate template) =>
        target.First.ToList().FindIndex(f => template.ShortNames.Contains(f, StringComparer.OrdinalIgnoreCase)) is var at and >= 0 ? at : int.MaxValue;

    private static bool Takes(ProjectModel project, string package) =>
        project.Packages.Any(p => p.Name.Equals(package, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a project draws with WPF and with Windows Forms, by the frameworks its evaluation references.</summary>
    private static (bool Wpf, bool Forms) Desktop(ProjectModel project)
    {
        IReadOnlyList<string> references = project.DesktopReferences();
        return (FrameworkNames.UsesWpf(references), FrameworkNames.UsesWindowsForms(references));
    }

    /// <summary>Every file and folder under a folder, walking only into those a project's wildcards enter (bin, obj,
    /// node_modules and hidden folders listed, not entered).</summary>
    private static HashSet<string> Entries(string folder)
    {
        HashSet<string> entries = new(PathNames.Comparer);
        foreach (string each in PathNames.FoldersUnder(folder, ProjectFolders.Enters))
        {
            try
            {
                entries.UnionWith(Directory.EnumerateFileSystemEntries(each));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Gone or shut: nothing in it is dotnet new's.
            }
        }
        return entries;
    }

    /// <summary>What came since the first listing: the files outside a folder that came, and the topmost folders that came.</summary>
    private static (List<string> Files, List<string> Folders) MadeSince(HashSet<string> before, HashSet<string> after)
    {
        List<string> came = [.. after.Where(e => !before.Contains(e))];
        List<string> folders = [.. came.Where(Directory.Exists).Where(f => !came.Any(o => PathNames.IsUnder(f, o))).Select(PathNames.Canonical)];
        List<string> files = [.. came.Where(File.Exists).Where(f => !came.Any(o => PathNames.IsUnder(f, o))).Select(PathNames.Canonical)];
        return (files, folders);
    }

    /// <summary>Takes away what dotnet new made before it failed or was stopped.</summary>
    private static void TakeAway(List<string> files, List<string> folders)
    {
        foreach (string path in files.Concat(folders))
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
                else
                {
                    File.Delete(path);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                IdeErrors.Write($"A new item that could not be made left {path}: {error.Message}");
            }
        }
    }
}
