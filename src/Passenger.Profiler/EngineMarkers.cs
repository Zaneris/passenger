namespace Passenger.Profiler;

/// <summary>The engine whose own profiler measured a game's frames.</summary>
public enum FrameEngine
{
    Godot,
    Unity,
}

/// <summary>What a marker of Unity's profiler times, as the Frames page's bars tell a frame's time apart.</summary>
public enum EngineWork
{
    Physics,
    Scripts,
    Rendering,

    /// <summary>Anything else of the engine's own.</summary>
    Engine,

    /// <summary>A thread with nothing to do: the frame rate's wait, an idle job thread.</summary>
    Waiting,

    /// <summary>What the profiler and the editor around the game take, which a player has none of.</summary>
    Editor,
}

/// <summary>The threads of Unity's a frame's markers are told by.</summary>
public enum EngineThread
{
    Main,
    Render,
    Jobs,
}

/// <summary>A marker of Unity's profiler, by the name and the category Unity gives it ("Physics.UpdateRigidbodies" of
/// "Physics"; "Assembly-CSharp.dll!Game::Mover.Update() [Invoke]" of "Scripts", a C# method Unity called).</summary>
public sealed record EngineMarker(string Name, string Category)
{
    private const string Invoked = " [Invoke]";

    /// <summary>Whether it times a C# method Unity called itself, which it names by its assembly, namespace, type and signature.</summary>
    public bool IsMethod => Name.EndsWith(Invoked, StringComparison.Ordinal) && Name.Contains('!', StringComparison.Ordinal);

    /// <summary>Its name as a row says it: a method's as the samples name one ("Game.Mover.Update()"), any other's as Unity gives it.</summary>
    public string Shown => IsMethod
        ? Name[(Name.IndexOf('!', StringComparison.Ordinal) + 1)..^Invoked.Length].Replace("::", ".", StringComparison.Ordinal).TrimStart('.')
        : Name;

    /// <summary>What it times.</summary>
    public EngineWork Work => Category == "Overhead" || Name == "EditorLoop" || Name.StartsWith("Profiler.", StringComparison.Ordinal) ? EngineWork.Editor
        : Category == "VSync" || Name is "Idle" or "Semaphore.WaitForSignal" || Name.StartsWith("Gfx.WaitFor", StringComparison.Ordinal) ? EngineWork.Waiting
        : Category == "Scripts" ? EngineWork.Scripts
        : Category == "Render" ? EngineWork.Rendering
        : Category.StartsWith("Physics", StringComparison.Ordinal) ? EngineWork.Physics
        : EngineWork.Engine;
}

/// <summary>A marker's share of a frame on one kind of thread as Unity measured it: the marker (its number in the run), its
/// calls, and the time in it alone and in it and all under it, in milliseconds.</summary>
public readonly record struct MarkerWork(int Marker, EngineThread Thread, int Calls, float SelfMs, float TotalMs);

/// <summary>A marker's work over some frames on one kind of thread.</summary>
public sealed record MarkerSpot(EngineMarker Marker, EngineThread Thread, int Calls, double SelfMs, double TotalMs);
