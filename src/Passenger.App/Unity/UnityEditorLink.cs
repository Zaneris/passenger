using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.EditorLinks;
using Passenger.Core;

namespace Passenger.App.Unity;

/// <summary>The window's door for Passenger's package in the Unity Editor (<c>Unity/Package</c>), listed in Passenger's state
/// under <see cref="ListingFolder"/>, which the package reads: the link every engine's plugin speaks
/// (<see cref="EditorLink{TPeer}"/>), its hello naming Unity's version, the package's, and whether the editor plays.</summary>
internal sealed class UnityEditorLink() : EditorLink<UnityEditorPeer>(ListingFolder, new EditorLinkWords(UnityWording.AskedBeforeHello,
    UnityWording.NamedAnotherProject, UnityWording.TakesNoRequest, UnityWording.WindowOpenOnNone, UnityWording.WindowOpenOn, UnityWording.EditorUnanswered,
    UnityWording.EditorRefusedUnsaid))
{
    /// <summary>The folder of Passenger's state that lists the windows listening, which the package reads.</summary>
    public const string ListingFolder = "unity-editors";

    /// <summary>How long the editor has to answer a request: it runs them between its frames, which a busy editor draws
    /// seconds apart (an import, a compilation).</summary>
    public static readonly TimeSpan Answering = TimeSpan.FromSeconds(10);

    /// <summary>How long the editor has to open or save a scene, a minute or more on a large one.</summary>
    public static readonly TimeSpan Opening = TimeSpan.FromMinutes(2);

    /// <summary>How long the editor has to build the project's player, which takes minutes on a large project.</summary>
    public static readonly TimeSpan Building = TimeSpan.FromMinutes(30);

    /// <summary>How long the editor has to compile the project's code again and link again once it loaded it: minutes on a
    /// large project.</summary>
    public static readonly TimeSpan Reloading = TimeSpan.FromMinutes(5);

    /// <summary>The editor on <paramref name="project"/> as it links again after this moment's link
    /// (<paramref name="before"/>) went with its code, once <paramref name="ready"/> takes it; null where none does within
    /// <paramref name="limit"/>, made as much longer as the machine's waits are, or the wait is stopped.</summary>
    public async Task<UnityEditorPeer?> RelinkedAsync(string project, UnityEditorPeer before, Func<UnityEditorPeer, bool> ready, TimeSpan limit, CancellationToken stop)
    {
        TaskCompletionSource<UnityEditorPeer?> linked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Look(object? sender, EventArgs e)
        {
            if (Editors.FirstOrDefault(p => p != before && PathNames.Same(p.Project, project) && ready(p)) is { } again)
            {
                linked.TrySetResult(again);
            }
        }
        EditorsChanged += Look;
        try
        {
            Look(null, EventArgs.Empty);
            return await linked.Task.WaitAsync(Waits.Of(limit), stop);
        }
        catch (Exception unlinked) when (unlinked is TimeoutException or OperationCanceledException)
        {
            return null;
        }
        finally
        {
            EditorsChanged -= Look;
        }
    }

    protected override UnityEditorPeer Made(TcpClient client, Stream stream) => new(client, stream, Words);

    protected override JsonObject Welcome(UnityEditorPeer peer, JsonElement hello)
    {
        peer.Unity = JsonMembers.Text(hello, "unity");
        peer.Package = JsonMembers.Number(hello, "package") ?? 0;
        peer.Playing = JsonMembers.Bool(hello, "playing") == true;
        peer.Paused = JsonMembers.Bool(hello, "paused") == true;
        peer.Muted = JsonMembers.Bool(hello, "muted") == true;
        peer.Optimization = JsonMembers.Text(hello, "optimization");
        peer.Batch = JsonMembers.Bool(hello, "batch") == true;
        peer.Unsaved = [.. JsonMembers.Texts(hello, "unsaved")];
        return new JsonObject { ["passenger"] = Product.Version };
    }
}

/// <summary>One Unity Editor linked to the window through Passenger's package: Unity's version, the package's, and whether
/// it plays or is paused, as it last said.</summary>
internal sealed class UnityEditorPeer(TcpClient client, Stream stream, EditorLinkWords words) : EditorPeer(client, stream, words)
{
    /// <summary>Unity's version as the editor says it (7000.0.0a22).</summary>
    public string? Unity { get; set; }

    /// <summary>The package's link version.</summary>
    public int Package { get; set; }

    /// <summary>Whether the editor is in Play mode, or entering it.</summary>
    public bool Playing { get; set; }

    /// <summary>Whether its Play mode is paused.</summary>
    public bool Paused { get; set; }

    /// <summary>Whether its audio is muted, as the Game view's Mute Audio mutes it.</summary>
    public bool Muted { get; set; }

    /// <summary>Whether it runs in batch mode, with no window: its Game view is drawn only for a picture asked of it.</summary>
    public bool Batch { get; set; }

    /// <summary>How Unity compiles the project's code as the editor last loaded it: Debug, or Release, under which a debugger
    /// sees no locals and steps run on.</summary>
    public string? Optimization { get; set; }

    /// <summary>Whether Unity compiled the project's code as the editor last loaded it for release.</summary>
    public bool CompiledForRelease => Optimization == "Release";

    /// <summary>When it last had the project's code as it was on disk (a <see cref="System.Diagnostics.Stopwatch"/>'s timestamp): as it
    /// linked, its code just loaded, and each time it found nothing to compile.</summary>
    public long LoadedAt { get; set; } = System.Diagnostics.Stopwatch.GetTimestamp();

    /// <summary>The errors its last compilation ended with, none where it compiled.</summary>
    public IReadOnlyList<string> CompileErrors { get; private set; } = [];

    /// <summary>The scenes and prefab it holds changes of that aren't saved, by their paths under the project, as it last said.</summary>
    public IReadOnlyList<string> Unsaved { get; set; } = [];

    private TaskCompletionSource<IReadOnlyList<string>> compiled = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The end of the editor's next compilation, as it tells it: its errors, each "file(line,column): message";
    /// none where it compiled, after which it loads the code again and links anew.</summary>
    public Task<IReadOnlyList<string>> NextCompiled => compiled.Task;

    /// <summary>The editor told a compilation ended, with its errors.</summary>
    public void Compiled(JsonElement told)
    {
        TaskCompletionSource<IReadOnlyList<string>> ended = compiled;
        compiled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CompileErrors = [.. JsonMembers.Items(told, "errors").Select(e =>
            string.Create(CultureInfo.InvariantCulture, $"{JsonMembers.Text(e, "file")}({JsonMembers.Number(e, "line") ?? 0},{JsonMembers.Number(e, "column") ?? 0}): {JsonMembers.Text(e, "message")}"))];
        ended.TrySetResult(CompileErrors);
    }
}
