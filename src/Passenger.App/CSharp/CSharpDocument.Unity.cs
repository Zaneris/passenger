using Passenger.App.Unity;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>What a Unity script's warning of a name its project does not define carries: the kind of name and the name.</summary>
internal sealed record UnityNameMark(UnityNameKind Kind, string Name);

public sealed partial class CSharpDocument
{
    private const string UnityDiagnosticSource = "Passenger.Unity";

    /// <summary>A Unity project's settings or actions assets changed: pulled again when the file is a script of one.</summary>
    internal void UnityChanged()
    {
        if (service.UnityOf?.Invoke(document.Path) is not null)
        {
            Pull(TimeSpan.Zero);
        }
    }

    /// <summary>Each string of a Unity script naming a tag, layer, scene, input or action its project does not define, as its
    /// settings and actions assets stand (<see cref="UnityProjectNames"/>), marked as a warning; none of a kind whose settings
    /// the project lacks, and none for a file of no Unity project.</summary>
    private async Task<IReadOnlyList<Diagnostic>> UnityFindingsAsync(CancellationToken cancel)
    {
        if (service.UnityOf?.Invoke(document.Path) is not ({ } index, { } folder) || service.Session is not { } roslyn)
        {
            return [];
        }
        UnityNamesFound found;
        try
        {
            found = await roslyn.ExtensionAsync<UnityNamesFound>(Handlers.UnityNames, new UnityNamesAsked(document.Path), cancel);
        }
        catch (LanguageServerFailed)
        {
            return [];
        }
        if (found.Names.Count == 0)
        {
            return [];
        }
        UnityAssets assets = await index.AssetsAsync(folder);
        UnityProjectNames names = await BackgroundWork.Run(() => assets.Names, cancel);
        List<Diagnostic> marks = [];
        foreach (UnityNameRead read in found.Names)
        {
            if (NamesOf(names, read.Kind) is { } defined && !defined.Contains(read.Name, StringComparer.Ordinal))
            {
                LspRange range = new(new LspPosition(read.At.Line, read.At.Character), new LspPosition(read.End.Line, read.End.Character));
                marks.Add(Own(UnityDiagnosticSource, Lacking(read.Kind, Words.Verbatim(read.Name)), range, new UnityNameMark(read.Kind, read.Name)));
            }
        }
        return marks;
    }

    /// <summary>The names a project defines of a kind; null where its settings of that kind are not there.</summary>
    internal static IReadOnlyList<string>? NamesOf(UnityProjectNames names, UnityNameKind kind) => kind switch
    {
        UnityNameKind.Tag => names.Tags,
        UnityNameKind.Layer => names.Layers,
        UnityNameKind.Scene => names.Scenes,
        UnityNameKind.Input => names.Inputs,
        _ => names.Actions,
    };

    /// <summary>Why a name of a kind is marked: the project does not define it where Unity reads it from.</summary>
    private static Words Lacking(UnityNameKind kind, Words name) => kind switch
    {
        UnityNameKind.Tag => UnityWording.NoTag(name),
        UnityNameKind.Layer => UnityWording.NoLayer(name),
        UnityNameKind.Scene => UnityWording.NoScene(name),
        UnityNameKind.Input => UnityWording.NoInput(name),
        _ => UnityWording.NoAction(name),
    };
}
