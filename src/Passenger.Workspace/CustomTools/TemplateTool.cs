using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace.CustomTools;

/// <summary>What runs a T4 template (.tt) as it, or a file it includes, is saved, or writes it as a class that runs in the program
/// (<paramref name="isClass"/>): in a process of its own (src/Passenger.TextTemplates), held to a time and to a helper's memory, as a
/// template is the folder's own code. The libraries it names are those of the project's last build, else .NET's.</summary>
public sealed partial class TemplateTool(string name, bool isClass) : CustomTool(name)
{
    /// <summary>Beside the app; and the compiler's folder, the language server's.</summary>
    private static readonly string Assembly = Path.Combine(AppContext.BaseDirectory, "texttemplates", "Passenger.TextTemplates.dll");
    private static readonly string Compiler = Path.Combine(AppContext.BaseDirectory, "roslyn");

    /// <summary>What templates include that Visual Studio has in a folder of its own: Entity Framework's helpers.</summary>
    private static readonly string Shared = Path.Combine(AppContext.BaseDirectory, "texttemplates", "includes");

    /// <summary>Longer than a template that reads a database takes; the person stops one sooner.</summary>
    internal TimeSpan Longest { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>The most memory it may hold.</summary>
    internal Func<long> Most { get; init; } = () => HelperMemory.Bound;

    public override bool RunsCode => true;

    public override async Task<ToolMade> MakeAsync(ToolAsk ask, CancellationToken stopping)
    {
        if (OlderModel().Match(ask.Text) is { Success: true } older)
        {
            throw new CustomToolFailure(CustomToolWords.OlderEntityFramework, ask.Text.AsSpan(0, older.Index).Count('\n') + 1);
        }
        TemplateAsk asked = new(ask.Item.Path, ask.Text, isClass ? ToolAsk.Identifier(Path.GetFileNameWithoutExtension(ask.Item.Path)) : null, ask.Namespace, Variables(ask), Libraries(ask), [Shared], Compiler);
        using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        ending.CancelAfter(Longest);
        long? held = null;
        IDisposable? watched = null;
        ChildRead<byte[]> read;
        try
        {
            ProcessStartInfo start = ChildProcesses.HelperCommand(Assembly, [], Path.GetDirectoryName(ask.Item.Path));
            read = await ChildProcesses.RunAsync(start, WholeAsync, JsonSerializer.SerializeToUtf8Bytes(asked), cancel: ending.Token, started: process => watched = HelperMemory.Watch(process, Most, holds =>
            {
                held = holds;
                ChildProcesses.Kill(process);
                return true;
            }));
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        {
            throw new CustomToolFailure(CustomToolWords.TemplateTookLong(Durations.Words(Longest)));
        }
        finally
        {
            watched?.Dispose();
        }
        if (held is { } most)
        {
            throw new CustomToolFailure(CustomToolWords.TemplateHeldMuch(Sizes.Words(most)));
        }
        if (Answered(read.Output) is not { } answer)
        {
            throw new CustomToolFailure(CustomToolWords.TemplateEnded);
        }
        if (answer.Text is not { } text)
        {
            ToolSaid? first = answer.Said.FirstOrDefault(s => s.IsError);
            throw new CustomToolFailure(first is null ? CustomToolWords.TemplateEnded : ToolSaid.Shown(first), first is not null && PathNames.Same(first.Path, ask.Item.Path) ? first.Line : 0) { Said = answer.Said };
        }
        string suffix = "." + (isClass ? ask.IsVisualBasic ? "vb" : "cs" : answer.Extension is { Length: > 0 } extension ? extension.TrimStart('.') : ask.IsVisualBasic ? "vb" : "cs");
        // The name it last went by stands while its ending does.
        string output = ask.Output(suffix) is var last && Path.GetExtension(last).Equals(suffix, StringComparison.OrdinalIgnoreCase) ? last : Path.ChangeExtension(ask.Item.Path, suffix);
        ToolFile own = new(output, text) { Encoding = answer.Encoding };
        return answer.Beside is not { } beside ? new ToolMade([own]) { Said = answer.Said }
            : new ToolMade([own, .. beside.Where(b => !PathNames.Same(b.Path, output)).Select(b => new ToolFile(PathNames.Canonical(b.Path), b.Text))]) { Said = answer.Said, Gone = Left(ask, beside) };
    }

    /// <summary>The files the project has under a template that it makes no more: all but its own output, by its name.</summary>
    private static string[] Left(ToolAsk ask, IReadOnlyList<MadeFile> made)
    {
        string folder = Path.GetDirectoryName(ask.Item.Path)!, own = Path.GetFileNameWithoutExtension(ask.Item.Path) + ".";
        return [.. (ask.Project.Evaluated?.Items ?? []).Where(i => i.DependentUpon is { } under && PathNames.Same(Path.Combine(folder, under), ask.Item.Path) && PathNames.Same(Path.GetDirectoryName(i.Path)!, folder)
            && !(Path.GetFileNameWithoutExtension(i.Path) + ".").StartsWith(own, StringComparison.OrdinalIgnoreCase) && !made.Any(m => PathNames.Same(m.Path, i.Path))).Select(i => i.Path).Distinct(PathNames.Comparer).Where(File.Exists)];
    }

    private static async Task<byte[]> WholeAsync(Stream output)
    {
        using MemoryStream whole = new();
        await output.CopyToAsync(whole);
        return whole.ToArray();
    }

    private static TemplateAnswer? Answered(byte[] answer)
    {
        try
        {
            return answer.Length == 0 ? null : JsonSerializer.Deserialize<TemplateAnswer>(answer);
        }
        catch (JsonException)
        {
            // Cut short as its process ended.
            return null;
        }
    }

    /// <summary>What MSBuild's names in a directive ($(ProjectDir)) stand for, a folder's ending in a separator as MSBuild's do.</summary>
    private static Dictionary<string, string> Variables(ToolAsk ask)
    {
        string target = ask.Project.Property(CarriedProperties.TargetPath) ?? string.Empty;
        Dictionary<string, string> given = new()
        {
            ["ProjectDir"] = Folder(ask.Project.Folder), ["ProjectPath"] = ask.Project.Path, ["ProjectName"] = Path.GetFileNameWithoutExtension(ask.Project.Path), ["ProjectFileName"] = Path.GetFileName(ask.Project.Path),
            ["ProjectExt"] = Path.GetExtension(ask.Project.Path), ["RootNamespace"] = ask.RootNamespace,
        };
        if (target.Length > 0)
        {
            given["TargetPath"] = target;
            given["TargetDir"] = Folder(Path.GetDirectoryName(target)!);
            given["TargetName"] = Path.GetFileNameWithoutExtension(target);
            given["TargetFileName"] = Path.GetFileName(target);
            given["TargetExt"] = Path.GetExtension(target);
        }
        if (ask.Solution is { } solution)
        {
            given["SolutionPath"] = solution;
            given["SolutionDir"] = Folder(Path.GetDirectoryName(solution)!);
            given["SolutionName"] = Path.GetFileNameWithoutExtension(solution);
            given["SolutionFileName"] = Path.GetFileName(solution);
        }
        return given;

        static string Folder(string path) => Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar;
    }

    /// <summary>The libraries the project's last build has beside its program, by their names.</summary>
    private static Dictionary<string, string> Libraries(ToolAsk ask)
    {
        Dictionary<string, string> found = new(StringComparer.OrdinalIgnoreCase);
        if (ask.Project.Property(CarriedProperties.TargetPath) is { Length: > 0 } target && Path.GetDirectoryName(target) is { } built && Directory.Exists(built))
        {
            foreach (string file in Directory.EnumerateFiles(built).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".dll" or ".exe").Order(StringComparer.Ordinal))
            {
                found.TryAdd(Path.GetFileNameWithoutExtension(file), file);
            }
        }
        return found;
    }

    /// <summary>Whether a template takes in a file by its include directives, or those of the files it includes.</summary>
    public static bool Includes(ToolAsk ask, string file)
    {
        if (IsModel(file))
        {
            return ask.Text.Contains(Path.GetFileName(file), StringComparison.OrdinalIgnoreCase) && PathNames.Same(Path.GetDirectoryName(ask.Item.Path)!, Path.GetDirectoryName(file)!) && RunsTemplates(ask.Read(file));
        }
        Dictionary<string, string> variables = Variables(ask);
        HashSet<string> seen = new(PathNames.Comparer) { ask.Item.Path };
        return Within(ask.Item.Path, ask.Text);

        bool Within(string path, string text)
        {
            foreach (Match include in Include().Matches(text))
            {
                string named = variables.Aggregate(include.Groups[1].Value, (n, v) => n.Replace($"$({v.Key})", v.Value, StringComparison.OrdinalIgnoreCase)).Replace('\\', '/');
                string whole = Path.GetFullPath(named, Path.GetDirectoryName(ask.Item.Path)!);
                if (PathNames.Same(whole, file) || FoundPaths.Askable(whole) && seen.Add(whole) && ask.Read(whole) is { } within && Within(whole, within))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>Whether a file may be one a template includes, or a model one makes code of, by its name.</summary>
    public static bool MayBeIncluded(string path) => IsModel(path) || Path.GetExtension(path).ToLowerInvariant() is ".tt" or ".ttinclude" or ".t4" or ".tti";

    /// <summary>A model of Entity Framework 6's, whose templates name it in their text.</summary>
    private static bool IsModel(string path) => Path.GetExtension(path).Equals(".edmx", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a model has its templates run as it is saved, which it does unless its own options say no.</summary>
    private static bool RunsTemplates(string? model) => model is not null && !TurnedOff().IsMatch(model);

    [GeneratedRegex("<(?:\\w+:)?DesignerProperty\\s[^>]*Name\\s*=\\s*\"ProcessDependentTemplatesOnSave\"[^>]*Value\\s*=\\s*\"false\"", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex TurnedOff();

    /// <summary>What a template of Entity Framework 4 or 5 names: the file its helpers are in, or .NET Framework's reader of its model.</summary>
    [GeneratedRegex("<#@\\s*(?:include\\s[^#]*?file\\s*=\\s*\"[^\"]*\\bEF\\.Utility\\.(?:CS|VB)\\.ttinclude|assembly\\s[^#]*?name\\s*=\\s*\"System\\.Data\\.Entity(?:\\.Design)?)\"", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex OlderModel();

    [GeneratedRegex("<#@\\s*include\\s[^#]*?file\\s*=\\s*\"([^\"]+)\"", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking)]
    private static partial Regex Include();
}
