using System.Globalization;
using System.Text.Json;
using Passenger.App.EditorLinks;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages;
using Passenger.Text;
using Passenger.Workspace;
using AssetReference = Passenger.Workspace.UnityReference;

namespace Passenger.App.Unity;

/// <summary>Each open Unity asset's references into an Input System actions asset (an InputActionReference a script's field
/// holds), checked as it opens and once typing pauses (<see cref="TypingPauses.UnityAsset"/>) against the objects the actions
/// asset holds as the project's linked Unity Editor imported it, as a reference names its action only by an id Unity's
/// import makes, which no text of the project holds: one naming none of them marked as a warning, and while no editor is
/// linked (or its package takes no such request) each noted as checked only through one. A UI-thread object.</summary>
internal sealed class UnityAssetChecks(Func<string, (UnityAssetIndex Index, string Folder)?> unityOf, Func<string, UnityEditorPeer?> editorOf)
    : OpenFileChecks<UnityAssetChecks.Kept>(TypingPauses.UnityAsset)
{
    /// <summary>Who checks a Unity asset, as an agent is told while a check is under way.</summary>
    public const string Checker = "the project's linked Unity Editor";

    /// <summary>Every open Unity asset, whether or not the folder is read as a Unity project yet: one of none is checked to no
    /// marks, and checked again as the folder's workspace is read.</summary>
    protected override (string Checker, Kept Kept)? Follow(OpenDocument document) => document.Language == Language.UnityAsset ? (Checker, new Kept()) : null;

    protected override async Task CheckAsync(OpenDocument document, Kept kept)
    {
        Reading reading = Begin(document);
        if (unityOf(document.Path) is not ({ } index, { } folder))
        {
            Show(document, reading, []);
            return;
        }
        UnityAssets assets = await index.AssetsAsync(folder);
        string text = assets.Files.TryGetValue(document.Path, out UnityAssetFile? read) ? read.Text : document.Text.Snapshot.ToString();
        IReadOnlyList<(TextRange Range, AssetReference Reference, string Actions)> found = await BackgroundWork.Run(() => ActionReferences(assets, text));
        List<Marker> marks = [];
        foreach (IGrouping<string, (TextRange Range, AssetReference Reference, string Actions)> asset in found.GroupBy(f => f.Reference.Guid!, StringComparer.OrdinalIgnoreCase))
        {
            IReadOnlySet<long>? held = editorOf(folder) is { } editor ? await HeldAsync(editor, asset.Key) : null;
            foreach ((TextRange range, AssetReference reference, string actions) in asset)
            {
                Words said = held is null ? UnityWording.ActionUncheckedOffline(actions) : UnityWording.NoActionReferenced(actions);
                if (held is null || !held.Contains(reference.FileId))
                {
                    marks.Add(new Marker(range, held is null ? MarkerKind.Info : MarkerKind.Warning, said.English) { Worded = said });
                }
            }
        }
        Show(document, reading, marks);
    }

    /// <summary>Each reference of an asset's text into an Input System actions asset of the project, with its text's range
    /// and the actions asset's file name.</summary>
    internal static IReadOnlyList<(TextRange Range, AssetReference Reference, string Actions)> ActionReferences(UnityAssets assets, string text)
    {
        List<(TextRange, AssetReference, string)> found = [];
        for (int at = text.IndexOf("guid: ", StringComparison.Ordinal); at >= 0; at = text.IndexOf("guid: ", at + 6, StringComparison.Ordinal))
        {
            int open = text.LastIndexOf('{', at);
            int close = text.IndexOf('}', at);
            if (open < 0 || close < 0 || text.IndexOf('\n', open, at - open) >= 0
                || UnityAssetFile.ReferenceIn(text.AsSpan(open, close + 1 - open), open) is not { FileId: not 0, Guid: { } guid } reference
                || assets.PathOf(guid) is not { } actions || !actions.EndsWith(UnityProjectNames.ActionsExtension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            found.Add((TextRange.FromBounds(open, close + 1), reference, Path.GetFileName(actions)));
        }
        return found;
    }

    /// <summary>The local file ids of the objects an asset holds as a linked editor imported it; null where it can't say.</summary>
    private static async Task<IReadOnlySet<long>?> HeldAsync(UnityEditorPeer editor, string guid)
    {
        try
        {
            JsonElement answer = await editor.RequestAsync("objects", new() { ["guid"] = guid }, UnityEditorLink.Answering);
            return JsonMembers.Items(answer, "objects").Select(o => long.TryParse(JsonMembers.Text(o, "id"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long id) ? id : 0)
                .Where(id => id != 0).ToHashSet();
        }
        catch (Exception unsaid) when (unsaid is EditorRefused or EditorUnanswered or EditorBroke)
        {
            return null;
        }
    }

    /// <summary>What is kept of an open asset: nothing beyond its marks, which the editor holds.</summary>
    internal sealed class Kept;
}
