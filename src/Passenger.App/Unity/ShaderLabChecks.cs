using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Unity;

/// <summary>Each open Unity shader (a <c>.shader</c>) read as ShaderLab (<see cref="ShaderLabFile"/>) off the window's thread, as
/// it opens and once typing pauses (<see cref="TypingPauses.ShaderLab"/>): what the reading finds wrong marked as an error, in
/// the person's language. A UI-thread object.</summary>
internal sealed class ShaderLabChecks() : OpenFileChecks<ShaderLabChecks.Kept>(TypingPauses.ShaderLab)
{
    /// <summary>Who checks a shader, as an agent is told while a check is under way.</summary>
    public const string Checker = "Passenger's reading of ShaderLab";

    protected override (string Checker, Kept Kept)? Follow(OpenDocument document) => document.Language == Language.ShaderLab ? (Checker, new Kept()) : null;

    protected override async Task CheckAsync(OpenDocument document, Kept kept)
    {
        Reading reading = Begin(document);
        TextSnapshot text = document.Text.Snapshot;
        IReadOnlyList<Marker> marks = await BackgroundWork.Run(() => MarksOf(ShaderLabFile.Read(text.ToString()), InSurfacelessUnity(document.Path)));
        Show(document, reading, marks);
    }

    /// <summary>Whether a shader is of a project whose Unity compiles no surface shaders, by the version it was last opened with.</summary>
    private static bool InSurfacelessUnity(string path) =>
        UnityProject.Of(Path.GetDirectoryName(path)!) is { } project && UnityProject.EditorVersion(project) is { } version && UnityEditors.LacksSurfaceShaders(version);

    /// <summary>A reading's problems as the editor marks them, its surface shaders among them where <paramref name="surfaceless"/>.</summary>
    internal static IReadOnlyList<Marker> MarksOf(ShaderLabFile file, bool surfaceless) =>
        [.. file.Problems.Concat(surfaceless ? file.SurfaceShaders : []).Select(p => new Marker(TextRange.FromBounds(p.Start, Math.Max(p.Start, p.End)), MarkerKind.Error, p.Said.English) { Worded = p.Said })];

    /// <summary>What is kept of an open shader: nothing beyond its marks, which the editor holds.</summary>
    internal sealed class Kept;
}
