using System.Globalization;
using Avalonia.Controls;
using Passenger.App.Godot;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Features;

namespace Passenger.App.LiveTree;

/// <summary>A running Godot game's values tuned from the properties pane, and kept: Keep writes a value where it comes from
/// (<see cref="GodotKeep"/>), shown before it writes and one command of Undo; Keep All a node's; and the values each game that
/// ended changed and did not keep listed over the tree in turn, a game's until each is kept or the lot discarded.</summary>
public sealed partial class LiveTreeController : IGodotTuner
{
    /// <summary>What lists the values the first of the games that ended left unkept, while one did.</summary>
    private GodotUnkeptPanel? unkept;

    /// <summary>The games that ended with values unkept, each held until they are kept or discarded, the first listed.</summary>
    private readonly List<GodotGame> unkeptOf = [];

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
        if (TuningOf(tuned) is { } tuning)
        {
            IdeErrors.Observe(KeepAsync(GodotWording.KeepValue($"{tuned.NodeName}.{tuned.Name}"), tuning, [tuned], from));
        }
    }

    /// <summary>A popup beside what opened it, kept inside the window.</summary>
    public void ShowPopup(Control popup, Control from) => parts.ShowPopup(popup, from);

    public void ClosePopup() => parts.ClosePopup();

    public void Refuse(Words why) => parts.Refuse(why);

    /// <summary>The tuning a value set belongs to: the game followed's, or that of a game whose unkept values are held.</summary>
    private GodotTuning? TuningOf(GodotTuned tuned) =>
        app is GodotGame game && game.Tuning.Of(tuned.Node, tuned.Name) == tuned ? game.Tuning
        : unkeptOf.FirstOrDefault(ended => ended.Tuning.Of(tuned.Node, tuned.Name) == tuned)?.Tuning;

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
        if (app is GodotGame game && details.Details is { } shown && game.Tuning.UnkeptOf((ulong)shown.Id) is { Count: > 0 } values)
        {
            view.ShowHeadingLink(GodotWording.KeepAllCounted(values.Count), () =>
            {
                if (view.HeadingLink is { } link)
                {
                    IdeErrors.Observe(KeepAsync(GodotWording.KeepAllOf(values[0].NodeName), game.Tuning, game.Tuning.UnkeptOf((ulong)shown.Id), link));
                }
            });
        }
        else
        {
            view.ShowHeadingLink(null, null);
        }
    }

    /// <summary>A game left for another while it runs and holds values unkept, whose end says so as no one follows it then.</summary>
    private void WatchLeft(GodotGame game)
    {
        game.StateChanged -= OnLeftGameState;
        if (game.State != LiveAppState.Ended && game.Tuning.Unkept.Count > 0)
        {
            game.StateChanged += OnLeftGameState;
        }
    }

    private void OnLeftGameState(object? sender, EventArgs e)
    {
        if (sender is GodotGame { State: LiveAppState.Ended } game)
        {
            game.StateChanged -= OnLeftGameState;
            OfferUnkept(game);
        }
    }

    /// <summary>A game's values left unkept as it ends, held until they are kept or discarded, listed over the tree with Keep,
    /// Keep All and Discard once the games before it are done with, the window shown and the status bar saying so; nothing for
    /// a game that left none.</summary>
    private void OfferUnkept(GodotGame game)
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
        GodotGame game = unkeptOf[0];
        if (unkept?.Of != game.Tuning)
        {
            unkept = new GodotUnkeptPanel(game.Name, game.Tuning, Keep,
                from => IdeErrors.Observe(KeepAsync(GodotWording.KeepAllOf(game.Name), game.Tuning, game.Tuning.Unkept, from)),
                () => game.Tuning.Discard());
            view?.ShowAside(unkept);
        }
        unkept.Show(game.Tuning.Unkept, [.. unkeptOf.Skip(1).Select(g => g.Name).Distinct(StringComparer.Ordinal)]);
    }

    private void OnUnkeptChanged(object? sender, EventArgs e)
    {
        foreach (GodotGame done in unkeptOf.Where(g => g.Tuning.Unkept.Count == 0).ToList())
        {
            done.Tuning.Changed -= OnUnkeptChanged;
            unkeptOf.Remove(done);
        }
        ShowUnkept();
    }

    /// <summary>Values kept where each comes from, planned together (<see cref="GodotKeeping"/>): what each write will be is
    /// shown first, beside what asked, with why any cannot be kept; Keep writes them as one command of Undo, and once written
    /// each is the value its changes are marked against. The status bar says what came of it.</summary>
    private async Task KeepAsync(Words title, GodotTuning tuning, IReadOnlyList<GodotTuned> values, Control from)
    {
        UiThread.Check();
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
                refused.Add(GodotWording.NotKept($"{tuned.NodeName}.{tuned.Name}", whyNot ?? Words.Verbatim(string.Empty)));
            }
        }
        if (made.Count == 0 && refused.Count == 1)
        {
            parts.Refuse(refused[0]);
            return;
        }
        GodotKeepPreview preview = new(title, keeping.Planned, refused);
        TaskCompletionSource<bool> answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        preview.Done += (_, keep) =>
        {
            parts.ClosePopup();
            answered.TrySetResult(keep);
        };
        ShowPopup(preview, from);
        Previewing = preview;
        bool chosen;
        try
        {
            chosen = await answered.Task;
        }
        finally
        {
            Previewing = null;
        }
        if (!chosen)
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
