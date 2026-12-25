using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.App.Debugging;

/// <summary>What an Apply Changes came to.</summary>
public enum HotReloadResult
{
    /// <summary>The program runs the edits now.</summary>
    Applied,

    /// <summary>The edits change no code the program runs (comments, whitespace on a line).</summary>
    NothingToApply,

    /// <summary>An edit the runtime cannot take while the program runs (Roslyn's rude edits): restarting applies it.</summary>
    RestartNeeded,

    /// <summary>The code does not compile: nothing is applied until it does.</summary>
    Errors,

    /// <summary>Hot Reload could not run or the runtime refused the update; the reason says which.</summary>
    Failed,
}

/// <summary>What asked for an apply: a save says little and takes nothing from the person.</summary>
public enum HotReloadAsk
{
    /// <summary>Apply Hot Reload Changes, an agent's too, or a program set going again.</summary>
    Pressed,

    /// <summary>A save of the person's: code that doesn't compile yet waits unsaid, and nothing opens or restarts.</summary>
    Saved,

    /// <summary>XAML an agent or another program wrote: said as an apply is, with nothing opened.</summary>
    Written,
}

/// <summary>What an Apply Changes came to, in words for the status bar and the Debug console, with the edits that could not
/// be applied (each at its line, as Problems' Hot Reload tab lists them), the files and modules the update changed, and
/// how long it took.</summary>
public sealed record HotReloadOutcome(HotReloadResult Result, Words Said)
{
    public HotReloadAsk Asked { get; init; }

    /// <summary>Whether it is said: not of a save's code that doesn't compile yet, whose edits wait, Problems listing why.</summary>
    public bool IsSaid => Asked != HotReloadAsk.Saved || Result != HotReloadResult.Errors;

    public IReadOnlyList<Problem> Problems { get; init; } = [];

    /// <summary>The files whose edits the program now runs (or, with nothing to apply, whose edits needed nothing).</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>The files whose old code a web app's pages go on running in the browser, whatever its server took, until the
    /// program restarts (<see cref="HotReload.KeptInBrowser"/>).</summary>
    public IReadOnlyList<string> KeptInBrowser { get; init; } = [];

    /// <summary>The files whose edits a web app's pages run now in the browser too.</summary>
    public IReadOnlyList<string> RunInBrowser { get; init; } = [];

    /// <summary>How many of <see cref="Methods"/> are of the modules the pages run in the browser too.</summary>
    internal int BrowserMethods { get; init; }

    /// <summary>Whether a module of the update was not loaded yet, which takes it as it loads: the program runs none of it now.</summary>
    public bool AsItLoads { get; init; }

    /// <summary>The modules updated, by name.</summary>
    public IReadOnlyList<string> Modules { get; init; } = [];

    /// <summary>The changed type tokens, keyed by module identity, for the program's update handlers.</summary>
    public IReadOnlyDictionary<Guid, IReadOnlyList<int>> UpdatedTypes { get; init; } = new Dictionary<Guid, IReadOnlyList<int>>();

    /// <summary>How many methods the update replaced or added.</summary>
    public int Methods { get; init; }

    /// <summary>Whether the program's update handlers were told of the update as it landed, before its XAML was said: a .NET
    /// MAUI app's, whose handler patches its pages.</summary>
    public bool HandlersTold { get; init; }

    /// <summary>A .NET MAUI app's XAML files whose open pages MAUI's patch does not bring to the text, so each is made again.</summary>
    public IReadOnlyList<string> Remade { get; init; } = [];

    /// <summary>The code MAUI's source generator wrote of a .NET MAUI app's XAML files for the update, which the program
    /// runs from now: each document of it, by its XAML file and the name the update's PDB gives it, with its text.</summary>
    public IReadOnlyList<(string Markup, string Document, string Text)> Generated { get; init; } = [];

    public TimeSpan Took { get; init; }

    /// <summary>Of several programs' apply (a container run's services), those whose edits need them restarted, by name.</summary>
    public IReadOnlyList<string> Restart { get; init; } = [];

    /// <summary>What a program's C# came to, its XAML said with it or not: what the debugger's lines, breakpoints and update
    /// handlers follow, as XAML that failed after it takes nothing back from the program.</summary>
    public HotReloadOutcome Code
    {
        get => code ?? this;
        private init => code = value;
    }

    private readonly HotReloadOutcome? code;

    /// <summary>A program's C# apply and its XAML's said as one, C#'s first, the worse result standing; null when neither ran.</summary>
    public static HotReloadOutcome? Both(HotReloadOutcome? code, HotReloadOutcome? xaml)
    {
        if (code is null || xaml is null)
        {
            return code ?? xaml;
        }
        List<Words> said = [.. new[] { code, xaml }.Where(o => o.Result != HotReloadResult.NothingToApply || o.Problems.Count > 0).Select(o => o.Said)];
        return new HotReloadOutcome(Worse(code.Result, xaml.Result), said.Count == 0 ? code.Said : said.Aggregate(Clauses.Then))
        {
            Problems = [.. code.Problems, .. xaml.Problems],
            Files = [.. code.Files, .. xaml.Files],
            KeptInBrowser = code.KeptInBrowser,
            Modules = code.Modules,
            UpdatedTypes = code.UpdatedTypes,
            Methods = code.Methods,
            Took = code.Took + xaml.Took,
            Code = code,
        };
    }

    /// <summary>Of two results, the one to act on: errors first, then a restart, a failure, an apply, and nothing applied.</summary>
    internal static HotReloadResult Worse(HotReloadResult one, HotReloadResult other) => Rank(one) <= Rank(other) ? one : other;

    private static int Rank(HotReloadResult result) => result switch
    {
        HotReloadResult.Errors => 0,
        HotReloadResult.RestartNeeded => 1,
        HotReloadResult.Failed => 2,
        HotReloadResult.Applied => 3,
        _ => 4,
    };
}
