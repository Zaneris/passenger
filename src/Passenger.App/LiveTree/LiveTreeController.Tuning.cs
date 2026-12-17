using System.Globalization;
using Avalonia.Controls;
using Passenger.App.Godot;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Features;

namespace Passenger.App.LiveTree;

/// <summary>A running game's values tuned from the properties pane, and kept, shown before it writes: Keep writes a Godot
/// game's value where it comes from (<see cref="GodotKeep"/>), one command of Undo, and has the Unity Editor write a Play
/// mode's in its scene (<see cref="Unity.UnityPlayMode.KeepAsync"/>), one step of Unity's Undo; Keep All a node's; and the
/// values each game that ended changed and did not keep listed over the tree in turn, a game's until each is kept or the lot
/// discarded.</summary>
public sealed partial class LiveTreeController : IGodotTuner
{
    /// <summary>What lists the values the first of the games that ended left unkept, while one did.</summary>
    private GodotUnkeptPanel? unkept;

    /// <summary>The games that ended with values unkept, each held until they are kept or discarded, the first listed.</summary>
    private readonly List<ITunedGame> unkeptOf = [];

    /// <summary>The list of values a game that ended left unkept, while it shows.</summary>
    public GodotUnkeptPanel? Unkept => unkept;

    public void Settled(long element)
    {
        if (app is ILiveGame { State: LiveAppState.Connected } && details.Details?.Id == element)
        {
            IdeErrors.Observe(ShowDetailsAsync(element));
        }
    }

    public void Keep(GodotTuned tuned, Control from)
    {
        if (GameOf(tuned) is { } game)
        {
            IdeErrors.Observe(KeepAsync(GodotWording.KeepValue($"{tuned.NodeName}.{tuned.Label}"), game, [tuned], from));
        }
    }

    /// <summary>A popup beside what opened it, kept inside the window.</summary>
    public void ShowPopup(Control popup, Control from) => parts.ShowPopup(popup, from);

    public void ClosePopup() => parts.ClosePopup();

    public void Refuse(Words why) => parts.Refuse(why);

    /// <summary>The game a value set belongs to: the game followed, or one whose unkept values are held.</summary>
    private ITunedGame? GameOf(GodotTuned tuned) =>
        app is ITunedGame game && game.Tuning.Of(tuned.Node, tuned.Name) == tuned ? game
        : unkeptOf.FirstOrDefault(ended => ended.Tuning.Of(tuned.Node, tuned.Name) == tuned);

    /// <summary>The followed game's values set or read back: the rows show them where they stand, the chosen node's Keep
    /// All its count, and the list of a game that ended what is left to keep.</summary>
    private void OnTuning(object? sender, EventArgs e)
    {
        detailsView?.RefreshCells();
        ShowKeepAll();
    }

    /// <summary>Keep All after the chosen node's heading while it has values changed and not kept.</summary>
    private void ShowKeepAll()
    {
        if (detailsView is not { } view)
        {
            return;
        }
        if (app is ITunedGame game && details.Details is { } shown && game.Tuning.UnkeptOf((ulong)shown.Id) is { Count: > 0 } values)
        {
            view.ShowHeadingLink(GodotWording.KeepAllCounted(values.Count), () =>
            {
                if (view.HeadingLink is { } link)
                {
                    IdeErrors.Observe(KeepAsync(GodotWording.KeepAllOf(values[0].NodeName), game, game.Tuning.UnkeptOf((ulong)shown.Id), link));
                }
            });
        }
        else
        {
            view.ShowHeadingLink(null, null);
        }
    }

    /// <summary>A game left for another while it runs and holds values unkept, whose end says so as no one follows it then.</summary>
    private void WatchLeft(ITunedGame game)
    {
        game.StateChanged -= OnLeftGameState;
        if (game.State != LiveAppState.Ended && game.Tuning.Unkept.Count > 0)
        {
            game.StateChanged += OnLeftGameState;
        }
    }

    private void OnLeftGameState(object? sender, EventArgs e)
    {
        if (sender is ITunedGame { State: LiveAppState.Ended } game)
        {
            game.StateChanged -= OnLeftGameState;
            OfferUnkept(game);
        }
    }

    /// <summary>A game's values left unkept as it ends, held until they are kept or discarded, listed over the tree with Keep,
    /// Keep All and Discard once the games before it are done with, the window shown and the status bar saying so; nothing for
    /// a game that left none.</summary>
    private void OfferUnkept(ITunedGame game)
    {
        if (game.State != LiveAppState.Ended || game.Tuning.Unkept is not { Count: > 0 } values || unkeptOf.Contains(game))
        {
            return;
        }
        unkeptOf.Add(game);
        game.Tuning.Changed += OnUnkeptChanged;
        ShowUnkept();
        ShowWindow();
        parts.Say(GodotWording.EndedUnkeptListed(game.Name, values.Count));
    }

    /// <summary>The first held game's values listed, and the games waiting behind it named; nothing over the tree for none.</summary>
    private void ShowUnkept()
    {
        if (unkeptOf.Count == 0)
        {
            unkept = null;
            view?.ShowAside(null);
            return;
        }
        ITunedGame game = unkeptOf[0];
        if (unkept?.Of != game.Tuning)
        {
            unkept = new GodotUnkeptPanel(game.Name, game.Tuning, Keep,
                from => IdeErrors.Observe(KeepAsync(GodotWording.KeepAllOf(game.Name), game, game.Tuning.Unkept, from)),
                () => game.Tuning.Discard());
            view?.ShowAside(unkept);
        }
        unkept.Show(game.Tuning.Unkept, [.. unkeptOf.Skip(1).Select(g => g.Name).Distinct(StringComparer.Ordinal)]);
    }

    private void OnUnkeptChanged(object? sender, EventArgs e)
    {
        foreach (ITunedGame done in unkeptOf.Where(g => g.Tuning.Unkept.Count == 0).ToList())
        {
            done.Tuning.Changed -= OnUnkeptChanged;
            unkeptOf.Remove(done);
        }
        ShowUnkept();
    }

    /// <summary>Values kept where each comes from, planned together (<see cref="GodotKeeping"/>): what each write will be is
    /// shown first, beside what asked, with why any cannot be kept; Keep writes them as one command of Undo, and once written
    /// each is the value its changes are marked against. The status bar says what came of it.</summary>
    private async Task KeepAsync(Words title, ITunedGame game, IReadOnlyList<GodotTuned> values, Control from)
    {
        UiThread.Check();
        if (game is Unity.UnityPlayMode play)
        {
            await KeepInUnityAsync(title, play, values, from);
            return;
        }
        GodotTuning tuning = game.Tuning;
        GodotKeeping keeping = new(res => Read(tuning, res));
        List<(GodotTuned Tuned, GodotKept Kept)> made = [];
        List<Words> refused = [];
        foreach (GodotTuned tuned in values)
        {
            (GodotKept? kept, Words? whyNot) = keeping.Add(read => tuned.Resource is { } resource
                ? GodotKeep.InResource(resource, tuned.Name, tuned.Value, tuned.Property, read)
                : GodotKeep.Plan(tuned.Place, tuned.Name, tuned.Value, tuned.Property, read, parts.Editors.ParseOptions));
            if (kept is not null)
            {
                made.Add((tuned, kept));
            }
            else
            {
                refused.Add(GodotWording.NotKept($"{tuned.NodeName}.{tuned.Label}", whyNot ?? Words.Verbatim(string.Empty)));
            }
        }
        if (made.Count == 0 && refused.Count == 1)
        {
            parts.Refuse(refused[0]);
            return;
        }
        if (!await PreviewAsync(new GodotKeepPreview(title, keeping.Planned, refused), from))
        {
            return;
        }
        List<XamlFileChange> changes = [.. keeping.Files.Select(file => new XamlFileChange(file.File, now => now == file.Was ? [TextEdit.Between(file.Was, file.Now)] : []))];
        if (await parts.Change(title, changes) is { } why)
        {
            parts.Refuse(LiveTreeWords.Titled(title, why));
            return;
        }
        foreach ((GodotTuned tuned, _) in made)
        {
            tuning.Kept(tuned);
        }
        parts.Say(made.Count == 1
            ? GodotWording.KeptOne(made[0].Tuned.Name, string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(made[0].Kept.File)}:{made[0].Kept.Line + 1}"))
            : GodotWording.KeptMany(made.Count, Plural.Listed(Words.Names(made.Select(m => Path.GetFileName(m.Kept.File)).Distinct()))));
    }

    /// <summary>What Keep will write shown beside what asked: whether Keep (rather than Cancel) was pressed.</summary>
    private async Task<bool> PreviewAsync(GodotKeepPreview preview, Control from)
    {
        TaskCompletionSource<bool> answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        preview.Done += (_, keep) =>
        {
            parts.ClosePopup();
            answered.TrySetResult(keep);
        };
        ShowPopup(preview, from);
        Previewing = preview;
        try
        {
            return await answered.Task;
        }
        finally
        {
            Previewing = null;
        }
    }

    /// <summary>A Unity Editor's Play mode's values kept in their scenes: each value's scene, GameObject and property as it was
    /// and is shown first, with why any cannot be kept (its GameObject made as the game ran); Keep has the editor write them
    /// as one step of its Undo, once Play mode stops where it plays. The status bar says what came of it, or that it waits.</summary>
    private async Task KeepInUnityAsync(Words title, Unity.UnityPlayMode play, IReadOnlyList<GodotTuned> values, Control from)
    {
        List<GodotTuned> kept = [];
        List<Words> refused = [];
        foreach (GodotTuned tuned in values)
        {
            if (play.WhyNotKept(tuned) is { } why)
            {
                refused.Add(GodotWording.NotKept(Unity.UnityPlayMode.NameOf(tuned), why));
            }
            else
            {
                kept.Add(tuned);
            }
        }
        if (kept.Count == 0 && refused.Count == 1)
        {
            parts.Refuse(refused[0]);
            return;
        }
        bool playing = play.State == LiveAppState.Connected;
        GodotKeepPreview preview = new(title, [.. kept.Select(t => (Words.Verbatim($"{Path.GetFileName(play.KeptAs(t)?.Scene)} · {t.NodeName}"),
            (string?)$"{t.Label}: {t.Writes(t.Original)}", $"{t.Label}: {t.Writes(t.Value)}"))], refused, Unity.UnityWording.KeepThroughUnity(playing: playing ? "true" : "false", count: kept.Count));
        if (!await PreviewAsync(preview, from))
        {
            return;
        }
        Unity.UnityKeeping done;
        try
        {
            done = await play.KeepAsync(Unity.UnityPlayMode.StepOf(kept), kept);
        }
        catch (LiveAppException failed)
        {
            parts.Refuse(LiveTreeWords.Titled(title, failed.Why));
            return;
        }
        if (done.Waiting)
        {
            parts.Say(Unity.UnityWording.KeepsAsPlayStops(kept.Count, Plural.Listed(Words.Names(kept.Select(t => Path.GetFileName(play.KeptAs(t)?.Scene ?? string.Empty)).Distinct(StringComparer.Ordinal)))));
            return;
        }
        (Words? said, IReadOnlyList<Words> refusals) = done.Said();
        if (said is not null)
        {
            parts.Say(said);
        }
        foreach (Words why in refusals)
        {
            parts.Refuse(why);
        }
    }

    /// <summary>What Keep is showing before it writes, while it is.</summary>
    public GodotKeepPreview? Previewing { get; private set; }

    /// <summary>A <c>res://</c> path's file in the game's project, and its text as the window has it.</summary>
    private (string File, string Text)? Read(GodotTuning tuning, string res)
    {
        if (Passenger.Workspace.GodotResPaths.FileOf(tuning.Folder, res) is not { } file)
        {
            return null;
        }
        string path = PathNames.Canonical(file);
        return parts.Editors.TextOf(path) is { } text ? (path, text.ToString()) : null;
    }
}
