using Passenger.Core;

namespace Passenger.Workspace.CustomTools;

/// <summary>What makes the class of a project's settings (<see cref="SettingsCode"/>) as its .settings file is saved, and keeps their
/// values in the project's App.config in step (<see cref="SettingsConfiguration"/>).</summary>
public sealed class SettingsTool(string name, bool isPublic) : CustomTool(name)
{
    private const string BasicNamespace = "My";

    public override Task<ToolMade> MakeAsync(ToolAsk ask, CancellationToken stopping)
    {
        SettingsFile settings = SettingsFile.Read(ask.Text);
        string output = CodeOf(ask);
        string? before = ask.Read(output);
        // Visual Basic's own settings, those My.Settings gives, are the one file its project properties keep.
        bool own = ask.IsVisualBasic && PathNames.Same(ask.Item.Path, Path.Combine(ask.Project.Folder, "My Project", "Settings.settings"));
        string named = own && settings.UsesMySettings ? "MySettings" : ToolAsk.Identifier(Path.GetFileNameWithoutExtension(ask.Item.Path));
        string space = ask.Namespace is { Length: > 0 } asked ? asked : ask.IsVisualBasic && !SettingsCode.HasNoNamespace(before) ? BasicNamespace : string.Empty;
        string full = string.Join('.', ((string[])[ask.IsVisualBasic ? ask.RootNamespace : string.Empty, space, named]).Where(p => p.Length > 0));
        string code = ask.IsVisualBasic ? SettingsCode.VisualBasic(settings, named, space, isPublic, own ? full : null, before) : SettingsCode.CSharp(settings, named, space, isPublic, before);
        List<ToolFile> made = [new(output, code)];
        string? configuration = SettingsConfiguration.FileOf(ask.Project);
        string? formerly = before is null ? null : SettingsCode.NameOf(before, ask.RootNamespace);
        // The code of a file copied names the class of the one it was copied of, whose configuration that is.
        bool copied = formerly is not null && formerly != full && Others(ask).Any(o => SettingsCode.NameOf(o, ask.RootNamespace) == formerly);
        if (configuration is not null && ask.Read(configuration) is { } written && SettingsConfiguration.With(written, full, settings, copied ? null : before, copied ? null : formerly) is { } kept)
        {
            made.Add(new ToolFile(configuration, kept));
        }
        return Task.FromResult(new ToolMade(made, configuration is null ? LeftInCode(ask.Project, settings, before) : null));
    }

    private static string CodeOf(ToolAsk ask) => ask.Output(ask.IsVisualBasic ? ".Designer.vb" : ".Designer.cs");

    /// <summary>The code of the project's other settings files.</summary>
    private static IEnumerable<string> Others(ToolAsk ask) => (ask.Project.Evaluated?.Items ?? []).Where(i => i.Tool is not null && Of(i) is SettingsTool && !PathNames.Same(i.Path, ask.Item.Path))
        .Select(i => ask.Read(CodeOf(ask with { Item = i }))).OfType<string>();

    /// <summary>Said of a program with no configuration as it is given an application's setting: people look for it there to change it
    /// once the program is built.</summary>
    private static Words? LeftInCode(ProjectModel project, SettingsFile settings, string? before)
    {
        if (project.OutputType is not ("Exe" or "WinExe"))
        {
            return null;
        }
        IReadOnlyDictionary<string, string?>? had = before is null ? null : SettingsCode.Stated(before);
        return settings.Settings.FirstOrDefault(s => !s.IsUser && had?.ContainsKey(s.Name) != true) is { } added
            ? CustomToolWords.NoConfiguration(project: project.Name, setting: Words.Code(added.Name)) : null;
    }
}
