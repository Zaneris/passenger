using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Vim mode against Vim itself: seeded random texts and keys, each run through the Vim tools/vim.sh builds (its
/// settings shiftwidth=4 tabstop=4 expandtab autoindent nojoinspaces, with Neovim's defaults nrformats=bin,hex and
/// nostartofline where the two differ) and through Passenger's Vim mode as an editor drives it, their texts, cursors,
/// registers and visual stretches compared. A difference is shrunk to the smallest case that still differs and named
/// with its seed, so it replays; the differences Passenger keeps are listed (<see cref="Kept"/>), each with why. Where
/// that Vim is missing, the test skips saying how to build it.</summary>
[Collection(Beside.Name)]
public sealed partial class VimTests
{
    /// <summary>The Vim compared with, where given; else tools/vim.sh's build in artifacts/vim/.</summary>
    [IdentifierHome]
    public const string VimVariable = "PASSENGER_VIM";

    /// <summary>The cases a run makes.</summary>
    private const int Count = 4000;

    /// <summary>How many differences a failed run shrinks and names.</summary>
    private const int Named = 3;

    /// <summary>The seed a run makes its cases from, where given; else a new one, which the run says.</summary>
    [IdentifierHome]
    public const string SeedVariable = "PASSENGER_VIM_SEED";

    internal static readonly TimeSpan VimLimit = TimeSpan.FromMinutes(2);

    /// <summary>The registers compared: the unnamed, the yank, the deletes, the small delete, two named, and z, which a
    /// visual stretch the keys leave is yanked into (<see cref="Yanked"/>).</summary>
    private const string Registers = "\"0123456789-abz";

    [Fact]
    public async Task Vim_mode_leaves_the_text_cursor_registers_and_visual_stretch_vim_leaves_after_the_same_keys()
    {
        string vim = await PinnedVimAsync();
        string? given = Environment.GetEnvironmentVariable(SeedVariable);
        int seed = string.IsNullOrEmpty(given) ? Random.Shared.Next() : int.Parse(given, CultureInfo.InvariantCulture);
        TestContext.Current.TestOutputHelper?.WriteLine($"Seed {seed} ({SeedVariable}={seed} makes these cases again)");
        Random random = new(seed);
        List<VimCase> cases = [.. Held, .. Enumerable.Range(0, Count).Select(_ => Make(random))];
        string folder = TestFolders.Create("vim-differential");
        IReadOnlyList<VimEnd> vims = await RunVimAsync(vim, folder, cases);
        List<(VimCase Case, string Differs)> differing = [];
        int asked = 0;
        for (int i = 0; i < cases.Count; i++)
        {
            VimEnd? passenger = RunPassenger(cases[i]);
            if (passenger is null)
            {
                asked++;
                continue;
            }
            if (Differs(cases[i], vims[i], passenger) is { } differs)
            {
                differing.Add((cases[i], differs));
            }
        }
        // Again in a Vim of its own, so what an earlier case left in Vim is never taken for Passenger's difference.
        List<(VimCase Case, string Differs)> alone = [];
        foreach ((VimCase vimCase, string _) in differing)
        {
            if ((await DiffersAsync(vim, folder, [vimCase]))[0] is { } differs)
            {
                alone.Add((vimCase, differs));
            }
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"{cases.Count - asked} cases compared, {asked} asked the host, {alone.Count} differ "
            + $"({differing.Count} among the others)");
        differing = alone;
        if (differing.Count == 0)
        {
            return;
        }
        List<string> shrunk = [];
        foreach ((VimCase first, string _) in differing.Take(Named))
        {
            (VimCase smallest, string differs) = await ShrinkAsync(vim, folder, first);
            shrunk.Add($"{smallest.Shown()}\n  {differs}");
        }
        Assert.Fail($"Seed {seed}: Passenger's Vim mode left what Vim {Version} does not in {differing.Count} of {cases.Count} cases, so a "
            + $"person whose fingers know Vim finds it otherwise. The smallest case of the first {shrunk.Count}:\n" + string.Join("\n", shrunk));
    }

    /// <summary>A closed fold is one line to Vim mode as to Vim: j and k, w, b, e, { and } go over it, o, O, p and P put
    /// below or above it, every operator over lines, forward over characters or over an object takes it whole, as an ex
    /// command's lines do, J joins its lines, each visual mode takes it whole, a horizontal move, a paragraph's and a
    /// search open it, and z opens, closes, folds to a level and moves over folds. Each case runs through Vim's own loop,
    /// as typed keys do, since a stretch takes its folds whole and a move opens one only there.</summary>
    [Fact]
    public async Task Vim_mode_takes_a_closed_fold_as_one_line_as_vim_does()
    {
        string vim = await PinnedVimAsync();
        string folder = TestFolders.Create("vim-folds");
        IReadOnlyList<VimEnd> vims = await RunVimFoldsAsync(vim, folder, FoldCases);
        List<string> differing = [];
        for (int i = 0; i < FoldCases.Length; i++)
        {
            if (RunPassenger(FoldCases[i]) is not { } passenger)
            {
                differing.Add($"{FoldCases[i].Shown()}\n  asked the host, which no case here should");
                continue;
            }
            if (Differs(FoldCases[i], vims[i], passenger) is { } differs)
            {
                differing.Add($"{FoldCases[i].Shown()}\n  {differs}");
            }
        }
        Assert.True(differing.Count == 0, $"Passenger's Vim mode left what Vim {Version} does not over a closed fold in {differing.Count} of {FoldCases.Length} "
            + "cases, so a fold works otherwise than a person whose fingers know Vim expects:\n" + string.Join("\n", differing));
    }

    /// <summary>A C# class's two methods, as the editor folds them: lines 3 to 6 and 7 to 10.</summary>
    private static readonly string[] Methods = ["class A", "{", "    void F()", "    {", "        x();", "    }", "    void G()", "    {", "        y();", "    }", "}"];

    /// <summary>A class whose method holds a block, folded three deep in <see cref="FoldCases"/>.</summary>
    private static readonly string[] Nested = ["class A", "{", "    void F()", "    {", "        if (x)", "        {", "            y();", "        }", "    }", "    void G()",
        "    {", "        z();", "    }", "}"];

    /// <summary>Two paragraphs and the empty line between, folded as lines 2 to 5 in <see cref="FoldCases"/>.</summary>
    private static readonly string[] Paragraphs = ["a b", "c", "", "d", "e", "", "f g", "h"];

    /// <summary>The fold cases: keys in Vim's notation from a line and column (from 1), F folded but where named.</summary>
    private static readonly VimCase[] FoldCases =
    [
        .. new (int Line, int Column, string Keys)[]
        {
            // j and k, + and -, Enter and _, and their counts, over the fold to the line it shows on.
            (2, 1, "j"), (2, 1, "jj"), (1, 5, "jj"), (7, 6, "k"), (7, 6, "kk"), (1, 1, "3j"), (8, 1, "3k"), (2, 1, "+"), (7, 5, "-"), (2, 1, "<CR>"), (2, 1, "2_"),
            // o and O below and above it, and back onto it.
            (3, 5, "oz<Esc>"), (3, 5, "Oz<Esc>"), (3, 5, "oz<Esc>k"), (3, 5, "Oz<Esc>j"), (3, 5, "2oz<Esc>"), (3, 5, "o<Esc>"), (3, 5, "Az<Esc>"),
            // Operators over lines take it whole, a count going on from its last line.
            (3, 5, "dd"), (3, 5, "2dd"), (2, 1, "2dd"), (3, 5, "dj"), (3, 5, "dk"), (2, 1, "dj"), (2, 1, "ddj"), (3, 5, "dd."), (3, 5, "ccz<Esc>"), (3, 5, "gUU"),
            (3, 5, "yyp"), (3, 9, "yy"), (7, 5, "yk"), (2, 1, "2yy"), (3, 5, "Y"), (1, 1, "yyjjp"), (1, 1, "yyjjP"), (1, 1, "yyjj2p"), (3, 5, "2yyGp"),
            // A shift takes it whole and leaves it open where its cursor stands on it.
            (3, 5, ">>"), (3, 5, "<<"), (3, 5, ">>j"), (3, 5, ">>k"), (3, 5, ">j"), (2, 1, "2>>"), (7, 5, ">k"), (2, 1, "<j"), (3, 5, ">>j."),
            // J joins the lines it hides, and it stays closed.
            (3, 5, "J"), (3, 5, "Jj"), (3, 5, "3J"),
            // Visual mode takes it whole at either end of a stretch.
            (3, 5, "V"), (2, 1, "Vj"), (2, 1, "Vjd"), (2, 1, "Vjj"), (7, 3, "Vk"), (7, 3, "Vkd"), (8, 1, "Vkk"), (2, 1, "Vjk"), (3, 5, "Vj"), (3, 5, "Vk"),
            (3, 5, "Vo"), (2, 1, "Vjo"), (2, 1, "Vj>"), (2, 1, "Vj>j"), (3, 5, "V>"), (2, 1, "Vjy"), (2, 1, "Vjyj"), (1, 1, "Vjjd"),
            (3, 5, "v"), (2, 1, "vj"), (2, 1, "vjd"), (7, 3, "vk"), (7, 3, "vkd"), (3, 5, "vd"),
        }.Select(c => Folding(Methods, [(3, 6)], c.Line, c.Column, c.Keys)),
        // Both methods folded, j goes over each; one folded at the text's end, j fails on it and G goes to it.
        Folding(Methods, [(3, 6), (7, 10)], 1, 1, "jjj"),
        Folding(Methods, [(7, 11)], 7, 5, "j"),
        Folding(Methods, [(7, 11)], 1, 1, "G"),
        Folding(Methods, [(7, 11)], 1, 1, "jdG"),
        Folding(Methods, [(1, 4)], 6, 1, "gg"),
        .. new (int Line, int Column, string Keys)[]
        {
            // Ex lines take a fold whole at each end (a comma's + from its last line, :m's and :t's place as it is, :g none).
            (2, 1, ":5d<CR>"), (2, 1, ":2,3d<CR>"), (2, 1, ":4,7d<CR>"), (3, 5, ":.,+1d<CR>"), (3, 5, ":.+1d<CR>"), (2, 1, ":3,4+2d<CR>"),
            (3, 5, ":y<CR>"), (3, 5, ":t.<CR>"), (2, 1, ":7m4<CR>"), (3, 5, ":m0<CR>"), (2, 1, ":2,3><CR>"), (3, 5, ":j<CR>"), (2, 1, ":3j<CR>"),
            (3, 5, ":s/x/z/<CR>"), (2, 1, ":g/x/d<CR>"), (2, 1, ":5<CR>"),
            // A case begins with no pattern of the cases before it, a substitute's either, so n, N and dn find nothing to go to.
            (3, 5, "n"), (3, 5, "dn"), (7, 5, "N"),
            // Block mode takes a fold whole as the other visual modes do, j and k keeping the column they aim for.
            (3, 5, "<C-v>d"), (3, 5, "<C-v>k"), (3, 5, "<C-v>j"), (2, 1, "<C-v>jd"), (7, 5, "<C-v>kd"), (7, 5, "<C-v>kk"), (7, 5, "<C-v>kj"),
            (2, 1, "<C-v>jIz<Esc>"), (3, 5, "<C-v>Az<Esc>"), (2, 1, "<C-v>j$d"), (7, 5, "<C-v>kl"), (7, 5, "vkk"), (1, 4, "vjjk"),
            // w, e, b and a search step over a fold as one line; l, $, w and b landing in it open it, ge and j don't.
            (3, 5, "w"), (3, 5, "e"), (3, 5, "b"), (3, 5, "ge"), (2, 1, "ww"), (2, 1, "2w"), (7, 5, "bb"), (7, 5, "2b"), (3, 5, "lw"), (3, 5, "$b"),
            (3, 5, "/{<CR>"), (3, 5, "?{<CR>"),
            (2, 1, "vw"), (2, 1, "v2w"), (2, 1, "v2e"), (3, 5, "vb"), (7, 5, "vge"), (3, 5, "vh"), (3, 5, "<C-v>w"),
            // An operator forward from a fold or into one takes it whole; backward it takes what it reaches.
            (3, 5, "x"), (3, 5, "yw"), (3, 5, "dw"), (3, 5, "cwz<Esc>"), (2, 1, "c2wz<Esc>"), (2, 1, "de"), (3, 5, "y$"), (2, 1, "d2w"), (2, 1, "y/x<CR>"),
            (3, 5, "d{"), (3, 5, "X"), (7, 5, "d2b"),
        }.Select(c => Folding(Methods, [(3, 6)], c.Line, c.Column, c.Keys)),
        // Both methods folded, :> opens only the fold its caret goes to; one folded at either end of the text.
        Folding(Methods, [(3, 6), (7, 10)], 1, 1, ":3,7><CR>4k"),
        Folding(Methods, [(7, 11)], 2, 1, ":$d<CR>"),
        Folding(Methods, [(7, 11)], 7, 5, "w"),
        Folding(Methods, [(1, 4)], 2, 1, "b"),
        // Lines deleted to the text's end below a fold leave the cursor on its first line.
        Folding(Methods[..7], [(3, 6)], 7, 3, "dd"),
        Folding(Methods[..7], [(3, 6)], 7, 3, ":d<CR>"),
        .. new (int Line, int Column, string Keys)[]
        {
            // Insert and replace mode open the fold they type in, an insert made again by . too; r, ~, o and O leave it closed.
            (3, 5, "iq<Esc>j"), (3, 5, "i<Esc>j"), (3, 5, "A<Esc>k"), (3, 5, "Rq<Esc>j"), (3, 5, "<C-v>Iq<Esc>j"), (2, 1, "iq<Esc>j.j"), (3, 5, "rqj"),
            (3, 5, "~j"), (3, 5, "o<Esc>k"), (3, 5, "O<Esc>j"), (3, 5, ":3,4normal Az<CR>"),
            // A count after :d and :y goes on from the range's last line, a fold's last, but takes no fold whole at its own end.
            (2, 1, ":d 3<CR>"), (3, 5, ":d 2<CR>j"), (7, 5, ":d 5<CR>"), (2, 1, ":y 3<CR>p"),
            // An operator forced characterwise, linewise or blockwise takes a fold it begins in whole.
            (3, 5, "dvj"), (3, 5, "dVw"), (3, 5, "d<C-v>j"), (7, 5, "dvk"), (7, 5, "d<C-v>k"),
            // An object on a fold takes it whole, words going on from its end as from one word, and one of nothing takes nothing.
            (3, 10, "diw"), (3, 10, "yiw"), (3, 10, "d2iw"), (3, 5, "ya("), (3, 10, "di("), (3, 10, "gUiw"), (3, 5, "ciwz<Esc>"), (3, 5, "yv2iw"),
            // :3normal runs on line 3 alone and :3,3normal on the fold; keys :normal presses open no fold, j aiming on at the column it aimed at.
            (3, 5, ":3normal Az<CR>"), (3, 5, ":3,3normal Az<CR>"), (3, 5, ":.normal Az<CR>"), (2, 1, ":4normal 0<CR>j"), (7, 5, ":2normal j<CR>"),
            // Where insert mode stopped is where gi inserts, opening the fold there.
            (3, 5, "iq<Esc>zcjgiz<Esc>"),
        }.Select(c => Folding(Methods, [(3, 6)], c.Line, c.Column, c.Keys)),
        // A paragraph's lines take a fold at either end; a sentence's at its start and at an end within a line.
        Folding(Paragraphs, [(2, 5)], 2, 1, "dip"),
        Folding(Paragraphs, [(2, 5)], 2, 1, "y3aw"),
        Folding(Paragraphs, [(2, 5)], 2, 1, "yis"),
        Folding(["x", "a. b c", "d", "e. f", "g"], [(2, 3)], 2, 4, "yis"),
        Folding(["x", "a. b c", "d", "e. f", "g"], [(2, 3)], 2, 1, "yas"),
        Folding(["  a {", "  (b", "  c)", "  }", "z"], [(1, 4)], 1, 3, "di{"),
        // x, dl, s and Space from a fold's line's last character take that character alone.
        .. new[] { "x", "dl", "sq<Esc>", "d ", "2x" }.Select(keys => Folding(["x", "{", "  a", "}", "z"], [(2, 4)], 2, 1, keys)),
        // z opens and closes folds as the editor's folding does at the line the caret's fold shows on; zj, zk, [z and ]z move over them.
        .. new (int Line, int Column, string Keys)[]
        {
            (3, 5, "zo"), (3, 5, "2zo"), (3, 5, "zO"), (3, 5, "zOzc"), (3, 5, "zOjzC"), (3, 5, "zA"), (3, 5, "zozA"), (3, 5, "zOzA"), (3, 5, "zv"), (3, 5, "za"),
            (3, 5, "zOjza"), (3, 5, "zRzM"), (3, 5, "zoggjzO"), (3, 5, "zRggjjj2zc"), (3, 5, "zRgg2zj"), (3, 5, "zRGdzk"), (3, 5, "zRggyzj"), (3, 5, "zRjj[z"),
            (3, 5, "zRjjd]z"), (3, 5, "zRjj2]z"), (3, 5, "zR[z"),
            // zm, zr, zx and zX fold to a level from the one the folds stood at, zr no deeper than the deepest fold.
            (3, 5, "zr"), (3, 5, "3zr"), (3, 5, "zRzm"), (3, 5, "zR9zm"), (3, 5, "zozm"), (3, 5, "zozr"), (3, 5, "zRzczr"), (3, 5, "zRzczm"),
            (3, 5, "zrzx"), (3, 5, "zrzX"), (3, 5, "zOzx"), (1, 1, "zrjjjjzx"), (7, 5, "zrj"),
        }.Select(c => Folding(Methods, [(3, 6), (7, 10), (1, 11)], c.Line, c.Column, c.Keys) with { ComparesFolds = true }),
        .. new (int Line, int Column, string Keys)[] { (5, 9, "zr"), (5, 9, "zrzr"), (5, 9, "zRzm"), (5, 9, "zRzmzm"), (3, 5, "zrzx") }
            .Select(c => Folding(Nested, [(5, 8), (3, 9), (10, 13), (1, 14)], c.Line, c.Column, c.Keys) with { ComparesFolds = true }),
        .. new (int Line, int Column, string Keys)[] { (3, 5, "zj"), (3, 5, "zoj"), (3, 5, "zozcj"), (3, 5, "zaza"), (7, 5, "zk"), (7, 5, "zkzj"), (2, 1, "2zj") }
            .Select(c => Folding(Methods, [(3, 6), (7, 10)], c.Line, c.Column, c.Keys) with { ComparesFolds = true }),
        // { and } from a fold go on from its edge, opening one they land in; w and e from one go on from its end.
        .. new (int Line, int Column, string Keys)[]
        {
            (1, 1, "}"), (1, 1, "2}"), (1, 1, "}}"), (2, 1, "}"), (8, 1, "2{"), (1, 3, "2w"), (1, 3, "2e"), (7, 1, "3b"), (2, 1, "dw"), (1, 1, "y}"), (1, 3, "d2w"),
        }.Select(c => Folding(Paragraphs, [(2, 5)], c.Line, c.Column, c.Keys)),
    ];

    private static VimCase Folding(string[] lines, (int First, int Last)[] folds, int line, int column, string keys) =>
        new(lines, line, column, [new VimCommand(VimKeys.Written(keys), [])]) { Folds = folds };

    /// <summary>The version of Vim compared with, as tools/vim.sh builds it: MAJOR.MINOR.PATCH, Vim MAJOR.MINOR with patches 1
    /// to PATCH.</summary>
    private static string Version => SupportedVersions.Vim.Tested;

    /// <summary>The Vim <see cref="VimVariable"/> names, else tools/vim.sh's build, where it is <see cref="Version"/>; the
    /// test skips otherwise, saying how to build it.</summary>
    internal static async Task<string> PinnedVimAsync()
    {
        string? named = Environment.GetEnvironmentVariable(VimVariable);
        string vim = string.IsNullOrEmpty(named) ? Path.Combine(Debugging.Helpers.Debuggees.Root, "artifacts", "vim", Version, "bin", "vim") : named;
        string build = $"just vim builds Vim {Version} into artifacts/vim/{Version}, or {VimVariable} names one";
        Assert.SkipUnless(File.Exists(vim), $"There is no {vim}, the Vim this test compares Vim mode with: {build}");
        ChildResult said = await ChildProcesses.RunAsync(ChildProcesses.Command(vim, ["--version"]), limit: TimeSpan.FromMinutes(1).Scaled());
        string[] lines = said.Output.Split('\n');
        string[] parts = Version.Split('.');
        bool pinned = lines.Length > 0 && lines[0].StartsWith($"VIM - Vi IMproved {parts[0]}.{parts[1]} ", StringComparison.Ordinal)
            && lines.Any(line => line.Trim() == $"Included patches: 1-{parts[2]}");
        Assert.SkipUnless(pinned, $"{vim} is not Vim {Version}, the one this test compares Vim mode with ({build}): "
            + string.Join(" ", lines.Take(3).Select(line => line.Trim())));
        return vim;
    }

    /// <summary>A case: the text's lines (a final line break after the last), where the cursor starts, and the commands
    /// pressed; its closed folds, each from the line it shows on to the last it hides (from 1); its mappings, each a line
    /// of a vimrc both read.</summary>
    private sealed record VimCase(IReadOnlyList<string> Lines, int Line, int Column, IReadOnlyList<VimCommand> Commands)
    {
        public IReadOnlyList<(int First, int Last)> Folds { get; init; } = [];

        public IReadOnlyList<string> Maps { get; init; } = [];

        /// <summary>Whether the folds the keys leave closed are compared too, for keys that open and close them.</summary>
        public bool ComparesFolds { get; init; }

        /// <summary>Whether the lines = asks laid out come only once the key after it is done, as a window's layout may.</summary>
        public bool LaysOutLate { get; init; }

        public IEnumerable<string> Keys => Commands.SelectMany(command => command.Keys);

        /// <summary>Whether a command of the case uses what <paramref name="use"/> names.</summary>
        public bool Uses(string use) => Commands.Any(command => command.Uses.Contains(use));

        /// <summary>The keys as Vim reads them typed: each named key its control character, as a register holds it, but those no
        /// register holds (an arrow, Home, End, a Page key) in Vim's notation, which the script presses as those keys.</summary>
        public string Typed => VimKeys.Recorded(Keys);

        public string Text => string.Join("\n", Lines) + "\n";

        public int Offset => Lines.Take(Line - 1).Sum(line => line.Length + 1) + Column - 1;

        /// <summary>The text with its cursor marked |, and the keys in Vim's notation.</summary>
        public string Shown() => $"keys {string.Concat(Keys)} on {JsonSerializer.Serialize(Text.Insert(Offset, "|"))}"
            + string.Concat(Folds.Select(fold => $", lines {fold.First} to {fold.Last} folded")) + (LaysOutLate ? ", laid out a key late" : string.Empty)
            + string.Concat(Maps.Select(map => $", with {map}"));
    }

    /// <summary>A command's keys in Vim mode's names, and what of Vim it uses that <see cref="Kept"/> may name.</summary>
    private sealed record VimCommand(IReadOnlyList<string> Keys, IReadOnlyList<string> Uses);

    /// <summary>What keys left: the text's lines, the cursor's line and column (from 1), the visual mode they left and its
    /// cursor (the stretch itself then yanked into z, <see cref="Yanked"/>), and the registers' texts and kinds.</summary>
    private sealed record VimEnd(IReadOnlyList<string> Lines, (int Line, int Column) Cursor, (string Mode, (int Line, int Column) Cursor)? Visual,
        IReadOnlyDictionary<char, (string Text, string Kind)> Registers)
    {
        /// <summary>The first line of the closed fold Vim's cursor stands in, null where it stands in none.</summary>
        public int? Fold { get; init; }

        /// <summary>The closed folds no closed fold holds, each from its first line to its last (from 1).</summary>
        public IReadOnlyList<(int First, int Last)> Closed { get; init; } = [];

        /// <summary>What Passenger's side came through on its way (<see cref="Observe"/>); none of Vim's.</summary>
        public IReadOnlySet<string> Seen { get; init; } = new HashSet<string>();
    }

    /// <summary>What a case left in visual mode presses after its keys, so the stretch is compared as Vim takes it.</summary>
    private static readonly string[] Yanked = ["\"", "z", "y"];

    /// <summary>Why the two ends differ, null where they agree or differ only as <see cref="Kept"/> says.</summary>
    private static string? Differs(VimCase vimCase, VimEnd vim, VimEnd passenger)
    {
        List<string> differences = [];
        if (!vim.Lines.SequenceEqual(passenger.Lines))
        {
            differences.Add($"the text: Vim's {JsonSerializer.Serialize(vim.Lines)}, Passenger's {JsonSerializer.Serialize(passenger.Lines)}");
        }
        // A cursor Vim leaves in what a closed fold hides stands on the line the fold shows on in Passenger, at any column.
        bool hidden = vim.Fold is int fold && fold != vim.Cursor.Line && passenger.Cursor.Line == fold;
        if (vim.Cursor != passenger.Cursor && !hidden)
        {
            differences.Add($"the cursor: Vim's at {vim.Cursor}, Passenger's at {passenger.Cursor}");
        }
        if (vimCase.ComparesFolds && !vim.Closed.SequenceEqual(passenger.Closed))
        {
            differences.Add($"the closed folds: Vim's {string.Join(", ", vim.Closed)}, Passenger's {string.Join(", ", passenger.Closed)}");
        }
        if (vim.Visual != passenger.Visual)
        {
            differences.Add($"the visual stretch: Vim's {Said(vim.Visual)}, Passenger's {Said(passenger.Visual)}");
        }
        foreach (char name in Registers)
        {
            (string Text, string Kind) mine = vim.Registers[name];
            (string Text, string Kind) theirs = passenger.Registers[name];
            if (mine.Text != theirs.Text || (mine.Text.Length > 0 && mine.Kind != theirs.Kind))
            {
                differences.Add($"the register {name}: Vim's {JsonSerializer.Serialize(mine.Text)} ({mine.Kind}), Passenger's {JsonSerializer.Serialize(theirs.Text)} ({theirs.Kind})");
            }
        }
        return differences.Count == 0 || Kept.Any(kept => kept.Holds(vimCase, vim, passenger)) ? null : string.Join("; ", differences);
    }

    private static string Said((string Mode, (int Line, int Column) Cursor)? visual) =>
        visual is { } shown ? $"{shown.Mode}, its cursor at {shown.Cursor}" : "none";

    /// <summary>The differences Passenger keeps, each with why: on purpose, or until it is fixed.</summary>
    private static readonly (string Why, Func<VimCase, VimEnd, VimEnd, bool> Holds)[] Kept =
    [
        ("Insert mode's Enter, o and O indent as the editor's Enter does, one more level after an open bracket, the indent kept "
            + "on a line left blank and the blanks after the caret carried down, where Vim's autoindent copies the line's own and "
            + "drops the rest: in insert mode the editor types",
            (vimCase, _, _) => vimCase.Uses(TypedEnter) || vimCase.Uses(OpensLine)),
        ("is and as on a text of end marks, closers and white alone, which Vim's take each in a way of its own: on \".\" they take "
            + "\".\", on \".)\" the \")\", on \". \" the blank, on \".  \" is both blanks and as the last, on \"..\" and \"!?\" the whole text, "
            + "and on \"  \" as takes one blank where on \" \" it takes the line",
            (vimCase, _, passenger) => vimCase.Uses(SentenceObject) && passenger.Seen.Contains(MarksAlone)),
        ("is and as from a line of blanks opening the text or a paragraph, which Vim's take over lines in a way of their own: "
            + "from the \" \" opening \" \", \"\", \"\", \"a)\" as takes three lines and 2as all four, from the \"  \" opening \"  \", \"\", "
            + "\"a'\" as takes one blank and 2as all three lines, and from the \" \" opening \" \", \"\", \" f.)\" as takes two lines",
            (vimCase, _, passenger) => vimCase.Uses(SentenceObject) && passenger.Seen.Contains(BlankOpening)),
        ("is and as about an end mark or closer standing alone, opening its line or after a blank, which Vim's take each in a way "
            + "of its own: from the blank of \"a. . b\" as takes \" .\", where from that of \"a. .\" it takes nothing; from the \".\" opening "
            + "\". a\" it takes \" a\", where from the \".\" opening the second line of \"a.\", \". b\" it takes nothing, and of \" x .\", \". \" "
            + "the \" .\" ending the line before",
            (vimCase, _, passenger) => vimCase.Uses(SentenceObject) && passenger.Seen.Contains(MarkWord)),
        (") over two lines in a row that each hold one sentence's end mark or closer alone, which Vim's ) takes each in a way of "
            + "its own: from the first '.' of \"x!\", \".\", \".\" it goes to the text's end, passing the second as no sentence's "
            + "start, where from the first '.' of \"x.\", \".\", \".\", \"a\" it passes the second '.' and the \"a\" after it alike, and "
            + "from the '.' of \"x!\", \".\", \")\" it stays, the ')' carrying the '.''s end",
            (vimCase, _, passenger) => vimCase.Keys.Contains(")") && passenger.Seen.Contains(LoneMarks)),
        ("A characterwise visual change of one line made after $ and made again by . on a line holding a character several "
            + "columns wide (a tab, a control character's mark) takes from the line's first two columns to its end and from any "
            + "later the line's start to the caret by the column the caret stands in, where Vim's goes by no rule found there: "
            + "after j, k or a column's | onto a tab it takes from the caret to the line's end",
            (vimCase, _, passenger) => vimCase.Commands.Select((command, at) => (command, at)).Any(made => (made.command.Keys[0] == "v"
                || (made.command.Keys[0] is "V" or VimKeys.CtrlV && passenger.Seen.Contains(CharwiseChange)))
                && (made.command.Keys.Contains("$") || (made.at > 0 && vimCase.Commands[made.at - 1].Keys[^1] == "$"))
                && vimCase.Commands.Skip(made.at).SelectMany(after => after.Keys).Contains("."))
                && (passenger.Seen.Contains(HoldsControl) || passenger.Seen.Contains(HoldsTab))),
        ("is and as in visual mode within a line of an nroff macro line, which Vim's take in ways of their own past the rules "
            + "Vim mode follows: from the \"x\" of \"x\", \".P\", \"{\" as stops at the macro line's end where the operator's 2as goes "
            + "on to the \"{\"; from the blank ending \".H \" after an empty line it goes back to the \"H\", from the \"o\" of \".P o\" "
            + "back to the line's start, and from the blank under \".H\" back to its \"H\", a block's becoming characterwise",
            (vimCase, _, passenger) => vimCase.Uses(SentenceObject) && passenger.Seen.Contains(VisualSentenceNearMacro)),
        ("A block's A, C or c (an operator's forced by CTRL-V too) whose edge cuts a character of several columns in two (a control character's mark, a wide one, "
            + "a tab) types as Vim's does by no rule found: A appends after it on the line the block began on and puts that "
            + "character before the typed text on the others (for a wide one U+FFFD), as the block was made top down or bottom "
            + "up, and C and c type before the part they leave, where Vim mode makes the character the spaces it shows first",
            (vimCase, _, passenger) => vimCase.Commands.Any(command => command.Keys.Contains(VimKeys.CtrlV) && (command.Keys.Contains("A") || command.Keys.Contains("C")
                || command.Keys.Contains("c"))) && passenger.Seen.Contains(HoldsControl)),
        ("A block's > or < (an operator's forced by CTRL-V too) over a control character's mark at its left edge shifts as Vim's does by no rule found: > before "
            + "the character where the block's column came by k onto it, after it where it came by b, and after it where the edge "
            + "cuts its second column, where Vim shifts a wide character cut so from before it; after < that makes the mark a "
            + "space, Vim's cursor stands on that space, Vim mode's on the character after it",
            (vimCase, _, passenger) => vimCase.Commands.Any(command => command.Keys.Contains(VimKeys.CtrlV) && (command.Keys.Contains(">") || command.Keys.Contains("<")))
                && passenger.Seen.Contains(HoldsControl)),
        ("A visual A over a line whose first character is several columns wide (a tab, a control character's mark) goes in "
            + "Vim's ways of their own: carried up from a later line in linewise mode Vim's puts its text after that character, as "
            + "it does before a one-column one, and made again by . Vim's leaves the cursor a column further on",
            (vimCase, _, passenger) => vimCase.Commands.Any(command => command.Keys[0] is "v" or "V" && command.Keys.Contains("A"))
                && passenger.Seen.Contains(HoldsControl)),
        ("is, as, ( and ) about a line opening with a form feed alone, or a form feed and a blank or an end mark, which Vim's "
            + "take by no rule found as the form feed's own, unlike a macro line's or another control character's: from the blanks "
            + "opening the line below \"\\f\", is takes that line whole, from those below \"\\f \" the form feed alone, from the "
            + "blank of \"\\f (\" below an empty line as takes that empty line, ) goes back to the form feed, and from the \".\" of "
            + "\"\\f.\" below a line an operator's is and as take the sentence before it with its line break, a visual one from its "
            + "start to the \".\"",
            (vimCase, _, passenger) => (vimCase.Uses(SentenceObject) || vimCase.Keys.Contains(")") || vimCase.Keys.Contains("("))
                && passenger.Seen.Contains(FormFeedAlone)),
        ("A block's < (an operator's forced by CTRL-V too) leaves Vim's cursor at the block's top left even past the end of a top line nothing shifted, where no "
            + "normal-mode cursor of Vim mode stands: Passenger's settles on that line's last character, so a ~ pressed next, which "
            + "from past the end Vim's takes on to the next line toggling nothing, toggles that character",
            (vimCase, vim, _) => vimCase.Commands.Select((command, at) => (command, at)).Any(made => made.command.Keys.Contains(VimKeys.CtrlV)
                && made.command.Keys.Contains("<") && (vim.Cursor.Column > Math.Max(1, vim.Lines[vim.Cursor.Line - 1].Length)
                    || vimCase.Commands.Skip(made.at).SelectMany(command => command.Keys).SkipWhile(key => key != "<").Contains("~")))),
        (":s whose replacement begins with \\= is refused, saying so: Vim mode runs no Vim script, where Vim works the expression out at each match",
            (_, _, passenger) => passenger.Seen.Contains(VimWords.NoReplacementExpression.English)),
    ];

    private const string TypedEnter = "Enter typed in insert mode";
    private const string OpensLine = "o or O";
    private const string SentenceObject = "is or as";
    private const string LoneMarks = "two lines in a row each one sentence's end mark or closer alone";
    private const string MarksAlone = "a text of end marks, closers and white alone";
    private const string BlankOpening = "a line of blanks opening the text or a paragraph";
    private const string MarkWord = "an end mark or closer standing alone";
    private const string CharwiseChange = "a visual change of a characterwise stretch";
    private const string VisualSentenceNearMacro = "is or as in visual mode within a line of a macro line";
    private const string HoldsControl = "a control character shown as a mark";
    private const string HoldsTab = "a tab";
    private const string FormFeedAlone = "a line opening with a form feed alone, or a form feed and a blank or an end mark";

    /// <summary>Cases every run compares beside its random ones: shapes the random cases seldom make, each once a
    /// difference.</summary>
    private static readonly VimCase[] Held =
    [
        // Seed 23747: a counted as carried back from a sentence's start takes each sentence with the white after it, so it stops on "o", short of its blank.
        Sentences(["", " o", "", "1", "", "oo"], 6, 2, "V04as"),
        // From inside a sentence it takes each with the white before it, so that blank too, the empty lines on the way having none.
        Sentences(["", " o", "", "1", "oo"], 5, 2, "V03as"),
        // From past the end of a line ending in blanks inside a sentence it begins in their white, as from a sentence's start.
        Sentences(["a. b ", "", "1 2", "x  ", "o o"], 5, 3, "vk$2as"),
        // From past the end of a line of blanks alone it takes the sentence above, then each with the white after it.
        Sentences(["", " o", "", "1", "", "a", "  ", "zz"], 8, 2, "vk$5as"),
        // From blanks opening a line below an empty one, is passes the next white but for each line break alone crossed on the way.
        Sentences(["", " o.", "1", "", " oo"], 5, 2, "v06is"),
        Sentences(["", " o.", "1.", "2", "", " oo"], 6, 2, "v07is"),
        Sentences(["a. o. b.", "1", "", " oo"], 4, 2, "v08is"),
        // From an empty line, a step to another alone and the white owed undo each other: is takes the blank ending "a. b " as a step.
        Sentences(["a. b ", "", "o.", "", "1 2", "o. p q"], 6, 3, "vkk4is"),
        // Carried back from a white's second blank or one ending its line, as reaches an empty line alone, not the blanks ending the line above it.
        Sentences([" q. r.", "x  ", "", "a.  ", "a. b ", "o.  pp"], 6, 5, "vh4as"),
        Sentences(["e! f", "  ", "a. b ", "", "o.", "a.  ", "  zz"], 7, 3, "v05as"),
        Sentences(["  he b_c", "he b_c  a1.  x.  ", "", "he.  ", ""], 5, 1, "vk$h3as"),
        Sentences(["", "  he.) ", "", "he b_c! a1 x?\"  ", ""], 5, 1, "vk$h3as"),
        // A count after :d and :y, its register before it and :d's flags around it, and none at 0.
        Pressing(["one", "two", "three", "  four", "five"], 2, 1, ":d a2<CR>"),
        Pressing(["one", "two", "three", "  four", "five"], 2, 1, ":2,3y 2<CR>"),
        Pressing(["one", "two", "three", "  four", "five"], 2, 1, ":d# 2 p<CR>"),
        Pressing(["one", "two", "three", "  four", "five"], 2, 1, ":d 0<CR>"),
        // CTRL-A and CTRL-X: a number after the cursor, its sign, leading zeros kept, hexadecimal and binary kept wide and their case, a count, and . again.
        Pressing(["x 41 y", "a-1 b"], 1, 1, "<C-a>j0<C-a>"),
        Pressing(["x -5 y", "007 0"], 1, 3, "10<C-a>j08<C-x>w<C-x>"),
        Pressing(["0x1F 0xff", "0x0ff 0b10"], 1, 1, "<C-a>w<C-a>j0<C-x>w3<C-x>"),
        // Seed 1945001427: a hexadecimal number with no letter of its own is written in its X's case, whatever one before it was.
        Pressing(["0Xf 0x10 0X10", "0x1F"], 1, 1, "<C-a><C-x>w<C-x>w<C-x>j0<C-a>k0w<C-a><C-x>"),
        Pressing(["0xf"], 1, 2, "<C-v>GG~<C-a><C-x>"),
        Pressing(["5-3 1.5", "x y"], 1, 3, "<C-a>w2<C-x>.j<C-a>"),
        // Visual CTRL-A over lines, g CTRL-A counting up on each line it changes, and a minus sign left out where the stretch leaves it out.
        Pressing(["1.", "1.", "b", "1."], 1, 1, "Vjjjg<C-a>"),
        Pressing(["1.", "1.", "1."], 1, 1, "Vj3<C-a>jjv<C-x>"),
        Pressing(["x -5 y"], 1, 4, "v<C-a>"),
        // Insert mode's CTRL-W and CTRL-U, stopping once where the insert began, joining lines at a line's start, and CTRL-R putting a register.
        Pressing(["one two", "three"], 1, 7, "A th<C-w><C-w>X<Esc>"),
        Pressing(["one two", "three"], 1, 7, "A<C-w><C-w>X<Esc>jI<C-w>Y<Esc>"),
        Pressing(["one.two  ", "    four five"], 1, 9, "A<C-w>Z<Esc>j$a x<C-u>Y<C-u>W<Esc>"),
        Pressing(["one two", "three"], 1, 1, "yiwjA <C-r>\"!<C-c>"),
        // Neovim's 'nostartofline': G, gg, a count's %, a line's address, :m and :t keep the column j and k aim at, a linewise d, <, > and = land at it, undo goes back to where the change began.
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "Gk"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "$Gk"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "jgg"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "50%j"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "ddj"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "Gddk"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "j>>j"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "j==j"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "jVj>j"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "Vjdj"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "jdjk"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "ddu"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "j>>u"),
        Pressing(["aaaaaaaaaa", "bb", "cccccccccc", "dddddddddd", "  ee"], 1, 8, "$ddu"),
        Pressing(["bb", "aaaaaaaaaa", "cccccccccc", "dddddddddd"], 2, 8, ":1t.<CR>j"),
        Pressing(["bb", "aaaaaaaaaa", "cccccccccc", "dddddddddd"], 2, 8, ":1m.<CR>j"),
        Pressing(["bb", "aaaaaaaaaa", "cccccccccc", "dddddddddd"], 2, 8, ":1<CR>j"),
        Pressing(["bb", "aaaaaaaaaa", "cccccccccc", "dddddddddd"], 2, 8, ":1t.<CR>u"),
        Pressing(["one two three", "  four five", "six", "    seven eight", "nine ten eleven"], 4, 9, "ygg"),
        Pressing(["one two three", "  four five", "six", "    seven eight", "nine ten eleven"], 4, 9, "y2G"),
        Pressing(["one two three", "  four five", "six", "    seven eight", "nine ten eleven"], 4, 9, ">gg"),
        Pressing(["one two three", "  four five", "six", "    seven eight", "nine ten eleven"], 4, 9, "=gg"),
        Pressing(["one two three", "  four five", "six", "    seven eight", "nine ten eleven"], 4, 9, "d2G"),
        Pressing(["one two three", "  four five", "six", "    seven eight", "nine ten eleven"], 1, 9, "v$G"),
        Pressing(["one two three", "  four five", "six", "    seven eight", "nine ten eleven"], 1, 9, "v3G"),
        Pressing(["one two three", "  four five", "six", "    seven eight", "nine ten eleven"], 1, 9, "<C-v>G"),
        Pressing(["one two three", "  four five", "six", "    seven eight", "nine ten eleven"], 1, 9, "Vjx"),
        Pressing(["\tab", "abcdefgh", "xy"], 1, 2, "dd"),
        Pressing(["abcdefgh", "\tab"], 1, 6, "G"),
        Pressing(["he", "  Zeeee", "x"], 2, 6, "<$"),
        Pressing(["he", "    Zeeee", "x"], 2, 6, ">w"),
        Pressing(["he", "    Zeeee", "x"], 2, 9, ">b"),
        Pressing(["he", "    Zeeee", "x"], 2, 6, ">$"),
        Pressing(["  xyz"], 1, 4, ">V$"),
        Pressing(["  xyz"], 1, 4, ">v$"),
        Pressing(["he", "    Zeeee", "x"], 2, 6, "=w"),
        Pressing(["o", ""], 1, 1, "jm'k>}``"),
        Pressing([" b", ""], 1, 2, "<C-a>j.k"),
        Pressing(["  ", "\"["], 1, 2, "4<<C-v>_"),
        Pressing(["    abcd", "    efgh"], 1, 6, "><C-v>_"),
        Pressing(["", "  -"], 1, 1, "dis"),
        Pressing(["1", "1-"], 1, 1, "A!<Esc>.dis"),
        Pressing(["007 [ "], 1, 6, ":><CR>Y"),
        Pressing(["end -5"], 1, 6, ":><CR>-Y"),
        Pressing(["end -5"], 1, 6, ":><CR>maY"),
        Pressing(["7"], 1, 1, ":><CR>yy"),
        Pressing(["end -5"], 1, 3, ":><CR>Y"),
        Pressing(["end -5"], 1, 5, ":><CR>yy"),
        Pressing(["\tab cd"], 1, 3, ":><CR>Y"),
        Pressing(["7"], 1, 1, ":><CR>y_"),
        Pressing(["ab cd", "ef gh"], 1, 1, ":><CR>2yy"),
        Pressing(["ab cd", "ef gh"], 1, 3, ":><CR>y2_"),
        Pressing(["      ab cd"], 1, 2, ":<<CR>-Y"),
        Pressing(["ab cd ef"], 1, 4, ":<<CR>Y"),
        Pressing(["ab cd", "ef gh", "ij kl"], 1, 4, ":2<<CR>x"),
        Pressing(["ab cd", "", "ij kl"], 1, 4, ":2<<CR>j"),
        Pressing([" 2"], 1, 1, "V+2g<C-a>J."),
        Pressing([" 2"], 1, 1, "V3<C-x>4.."),
        Pressing(["42ifa1"], 1, 6, ":><CR>gg"),
        Pressing(["  abcd", "x"], 2, 1, "$V\"ap"),
        Pressing(["", "", " }"], 1, 1, "A!<Esc>.2gg<C-a>j"),
        Pressing(["rfooon", "ed;Zed"], 1, 6, ":><CR><C-x>j."),
        Pressing(["one two three", "  four five", "six", "    seven eight", "nine ten eleven"], 4, 3, "d/ni<CR>"),
        // 0 CTRL-D and ^ CTRL-D take away the line's indent with the 0 or ^ just typed, ^ giving it back to the next line, as . does again.
        Pressing(["    one", "x"], 1, 1, "A 0<C-d>z<Esc>"),
        Pressing(["    one", "x"], 1, 1, "A0<C-d>z<Esc>"),
        Pressing(["    one", "x"], 1, 1, "o0<C-d>z<Esc>"),
        Pressing(["    one", "x"], 1, 1, "o^<C-d>z<CR>w<Esc>"),
        Pressing(["    one", "x"], 1, 1, "o0<C-d>z<CR>w<Esc>"),
        Pressing(["    one", "x"], 1, 1, "o^<C-d>z<CR>w<CR>v<Esc>"),
        Pressing(["    one", "x"], 1, 1, "o^<C-d>z<Esc>j."),
        Pressing(["    one", "x"], 1, 1, "o^<C-d>z<CR>w<Esc>u"),
        Pressing(["    one", "x"], 1, 1, "I0<C-d><Esc>"),
        Pressing(["    one", "x"], 1, 3, "i0<C-d><Esc>"),
        Pressing(["    one", "x"], 1, 1, "o0<C-d><Esc>"),
        Pressing(["    one", "x"], 1, 1, "o^<C-d><CR><Esc>"),
        Pressing(["    one", "x"], 1, 1, "A<CR>^<C-d>x<CR>y<Esc>"),
        Pressing(["    one", "x"], 1, 1, "A<CR>a^<C-d>x<Esc>"),
        Pressing(["    one", "x"], 1, 1, "3o0<C-d>z<Esc>"),
        Pressing(["    one", "x"], 1, 1, "o0<C-d>z<Esc>j."),
        Pressing(["        x0"], 1, 1, "A<C-d>z<Esc>"),
        Pressing(["        x"], 1, 1, "A0<Left><Right><C-d>z<Esc>"),
        Pressing(["        x"], 1, 1, "A00<C-d>z<Esc>"),
        Pressing(["        x"], 1, 1, "A^<C-d><C-d>z<Esc>"),
        Pressing(["        x"], 1, 1, "A^<C-d>z<Esc>ow<Esc>"),
        Pressing(["        x", "y"], 1, 1, "A^<C-d>z<Esc>j."),
        Pressing(["        x", "  y"], 1, 1, "A0<C-d>z<Esc>j."),
        Pressing(["    one", "  two"], 1, 1, "i0<C-d>x<Esc>j0."),
        Pressing([" "], 1, 1, "i0<C-d><Esc>"),
        Pressing(["  a b"], 1, 4, "i^<C-d>x<CR>y<Esc>"),
        // Backspace past where the insert began, as the editor's takes it, made again by ., the insert's count dropped.
        Pressing(["ab cd", "ef gh"], 1, 5, "a<BS><BS>X<Esc>j$."),
        Pressing(["ab cd", "ef gh"], 1, 5, "aY<BS><BS><BS>X<Esc>j$."),
        Pressing(["one two", "three four"], 1, 5, "3a<BS>X<Esc>"),
        Pressing(["one two", "three four"], 1, 5, "3aab<BS><BS>X<Esc>"),
        Pressing(["ab cd", "ef gh"], 1, 5, "a<BS>X<Esc>u"),
        Pressing(["ab", "cd", "ef"], 2, 1, "i<BS>X<Esc>j0."),
        Pressing(["ab", "cd", "ef"], 2, 1, "iX<BS><BS>Y<Esc>j0."),
        Pressing(["ab cd", "ef gh"], 1, 5, "a<BS>X<CR>Y<Esc>j$."),
        Pressing(["ab cd", "ef gh"], 1, 5, "a<BS>X<Esc>j$3."),
        // CTRL-W and CTRL-U past where the insert began made again by ., and one reaching that start typing the insert once whatever its count.
        Pressing(["one two", "three four"], 1, 7, "A<C-w>X<Esc>j$."),
        Pressing(["    one two", "    three four"], 1, 11, "A<C-u>Y<Esc>j."),
        Pressing(["one two", "three four"], 1, 7, "A<C-w>X<C-w><C-w>Y<Esc>j$."),
        Pressing(["one two", "three four"], 1, 7, "A<C-w><CR>Z<Esc>j$.u"),
        Pressing(["one two", "three four"], 1, 5, "3a<C-w>X<Esc>j."),
        Pressing(["one two ", "three four"], 1, 8, "3Aab<C-w>X<Esc>j$."),
        Pressing(["one two", "three four"], 1, 7, "3a ab<C-u>X<Esc>3a ab<C-w>Y<Esc>"),
        // CTRL-R CTRL-O and CTRL-P put a register's lines above the caret's line, the caret at its start, CTRL-P fitting their indent to it, as . and a count put them again.
        Pressing(["    one", "x", "y"], 2, 1, "yjggA <C-r><C-o>0Z<Esc>"),
        Pressing(["    one", "x", "y"], 2, 1, "yjggA <C-r><C-p>0Z<Esc>"),
        Pressing(["    one", "a", "  b"], 2, 1, "yjggA <C-r><C-p>0Z<Esc>"),
        Pressing(["one", "  a", "b"], 2, 1, "yjggA <C-r><C-p>0Z<Esc>"),
        Pressing(["one", "  a", "      b"], 2, 1, "yjggA <C-r><C-p>0Z<Esc>"),
        Pressing(["    one", "a", "", "b"], 2, 1, "y2jggA <C-r><C-p>0Z<Esc>"),
        Pressing(["    one", "x", "y"], 2, 1, "yjggA <C-r><C-o>0Z<Esc>u"),
        Pressing(["    one", "x", "y"], 2, 1, "yjggA <C-r><C-o>0Z<Esc>j."),
        Pressing(["    one", "x", "y"], 2, 1, "yjgg3A <C-r><C-o>0Z<Esc>"),
        Pressing(["    one", "x", "y"], 2, 1, "yjggA <C-r><C-o>0<C-r><C-o>0Z<Esc>"),
        Pressing(["    one", "x", "y"], 2, 1, "yjggo<C-r><C-o>0Z<Esc>"),
        Pressing(["    one", "x", "y"], 2, 1, "yjggA a<CR>b<C-r><C-o>0Z<Esc>j."),
        Pressing(["    one", "x y"], 2, 1, "wywggA <C-r><C-o>0Z<Esc>"),
        Pressing(["    one", "x", "y", "  z"], 4, 1, "\"byyggA <C-r>bZ<Esc>"),
        Pressing(["    one", "x", "y", "  z"], 2, 1, "\"byyggA <C-r>b<Esc>j."),
        // CTRL-R typing in the unnamed register's lines, each line's indent made as Enter makes it, as . makes it again.
        Pressing(["    one", "x", "y"], 2, 1, "yjggA <C-r>\"<Esc>j."),
        Pressing(["    one", "x", "y"], 2, 1, "yjggA <C-r><C-r>\"Z<Esc>u"),
        // Insert mode's CTRL-O: one command between two steps of undo, the count dropped, a caret past the line's end kept so, Escape cancelling, . typing what followed.
        Pressing(["abc def", "ghi jkl"], 1, 1, "ix<C-o>ddy<Esc>"),
        Pressing(["abc def", "ghi jkl"], 1, 1, "ix<C-o>ddy<Esc>u"),
        Pressing(["abc def", "ghi jkl"], 1, 1, "ix<C-o>ddy<Esc>uuu"),
        Pressing(["abc def", "ghi jkl"], 1, 1, "ix<C-o>wy<Esc>j0."),
        Pressing(["abc def", "ghi jkl"], 1, 1, "ix<C-o>w<Esc>j0."),
        Pressing(["abc def", "ghi jkl"], 1, 1, "ix<C-o>dwy<Esc>j0."),
        Pressing(["abc def", "ghi jkl"], 1, 1, "ix<C-o>2wy<Esc>"),
        Pressing(["abc def", "ghi jkl"], 1, 1, "ix<C-o>ay<Esc>"),
        Pressing(["abc def", "ghi jkl"], 1, 1, "ix<C-o>\"ayiwy<C-r>a<Esc>"),
        Pressing(["abc def", "ghi jkl"], 1, 3, "Ax<C-o>ly<Esc>"),
        Pressing(["abc def", "ghi jkl"], 1, 3, "Ax<C-o>hy<Esc>"),
        Pressing(["abc def", "ghi jkl"], 1, 3, "Ax<C-o>jy<Esc>"),
        Pressing(["abc"], 1, 1, "A<C-o>x<Esc>"),
        Pressing(["abc"], 1, 1, "3ix<C-o>0y<Esc>"),
        Pressing(["abc"], 1, 1, "Ax<C-o><Esc>y<Esc>"),
        Pressing(["ab", "cd"], 1, 1, "ix<C-o>v<Esc>y<Esc>u"),
        Pressing(["abc"], 1, 1, "Ax<C-o>:s/a/A/<CR>y<Esc>"),
        // CTRL-O in replace mode, which it resumes, what follows kept for . as an insert, and before a macro, run whole first.
        Pressing(["abcdef", "ghijkl"], 1, 1, "Rxy<C-o>lzw<Esc>"),
        Pressing(["abcdef", "ghijkl"], 1, 1, "Rxy<C-o>lzw<Esc>j0."),
        Pressing(["abcdef", "ghijkl"], 1, 1, "Rxy<C-o>lzw<Esc>u"),
        Pressing(["abcdef", "ghijkl"], 1, 1, "Rxy<C-o>lzw<Esc>uu"),
        Pressing(["abcdef", "ghijkl"], 1, 5, "Rxy<C-o><Esc>zw<Esc>"),
        Pressing(["abcdef", "ghijkl"], 1, 1, "Rxy<C-o>jz<BS><BS><Esc>"),
        Pressing(["abcdef", "ghijkl"], 1, 1, "Rxy<C-o>j<Esc>j0."),
        Pressing(["abcdef", "ghijkl"], 1, 1, "3Rxy<C-o>lz<Esc>"),
        Pressing(["ab"], 1, 1, "Rxy<C-o>lzw<Esc>"),
        Pressing(["abcdef"], 1, 1, "qa0xqAX<C-o>@aY<Esc>"),
        Pressing(["abcdef", "ghijkl"], 1, 1, "qa0xqAX<C-o>@aY<Esc>j."),
        Pressing(["abcdefgh"], 1, 1, "qa0xllqAX<C-o>2@aY<Esc>"),
        // Insert mode's CTRL-T and CTRL-D, the indent rounded to a shiftwidth and the caret kept on its text.
        Pressing(["  one", "      two", "    three"], 1, 3, "i<C-t>x<Esc>jA<C-d>y<Esc>jA<C-d><C-d>z<Esc>"),
        // The command line's Ctrl-W takes back the word before it by its kind, a word's characters or punctuation, not all back to a blank.
        Pressing(["a/b c", "b c"], 1, 1, ":s/b c/b.c<C-w>d/<CR>"),
        // Forced motions: an inclusive end toggled at a line's end and on an empty line, an inner block over lines, a block to the lines' ends after $, and . moving again from its caret.
        Pressing(["one two six", "seven"], 1, 9, "dvw"),
        Pressing(["one two six", "seven"], 1, 1, "$dvl"),
        Pressing(["one two", "  four", "seven", "", "ten"], 2, 3, "dv}"),
        Pressing(["a (b", "  cd e", "  ) f"], 2, 4, "dvi("),
        Pressing(["alpha beta gamma delta epsilon", "ab cd. ef", "alpha beta gamma delta epsilon"], 2, 4, "jmak$d<C-v>'a"),
        Pressing(["one two three", "  four five six", "seven", "", "  eight nine", "ten"], 2, 5, "dvjj."),
        Pressing(["one two three", "  four five six", "seven", "", "  eight nine", "ten"], 2, 5, "d<C-v>jj."),
        // Seeds 61051, 61082 and 61086: ( at the text's end and ]] taking nothing end on the caret's character, cw's end on an empty line takes it.
        Pressing(["."], 1, 1, "cv(bX<Esc>"),
        Pressing(["} "], 1, 2, "cv]] bXb<Esc>"),
        Pressing(["{", ""], 1, 1, "2cVWXba<Esc>"),
        // Seed 71074: a forced block leaves the columns A over lines places itself by, as a selected block does.
        Pressing(["abc def", "ghi jkl", "mno"], 1, 3, "d<C-v>lVjAX<Esc>"),
        // Seed 81005: ]] from a } line's start takes its character forced characterwise, and from past it a block back to that start.
        Pressing(["}1"], 1, 1, "yv]]"),
        Pressing(["}ab"], 1, 3, "y<C-v>]]"),
        // Words forced with a count over a line's end or an empty line go from the places walked, the force turning their end.
        Pressing(["{", ""], 1, 1, "dv2iw"),
        Pressing(["a", "", "b"], 1, 1, "dv2iw"),
        Pressing(["a", "", "b"], 1, 1, "dV2iw"),
        Pressing(["x", "  a b", "", "  c"], 2, 3, "dv4iw"),
        Pressing(["a b", "", "c d"], 1, 3, "dv3aw"),
        // Seeds 61075 and 91038: lines put over a block cutting a control character's mark go below the line its cursor stands on.
        Pressing([" !", "\u0001 ", ""], 2, 1, "V3_2(y<C-v>]]f(p"),
        Pressing(["        ", "    b_c \u001b", ""], 1, 6, "Sa<Esc><C-v>Gp"),
        // gi inserts where insert mode last stopped, a count typing it again and . typing at the caret; with none, at the caret.
        Pressing(["one two", "three four", "five"], 1, 5, "iab<Esc>0xjgiX<Esc>"),
        Pressing(["one two", "three four", "five"], 1, 5, "3iab<Esc>jgiX<Esc>0."),
        Pressing(["one two", "three four", "five"], 1, 5, "<C-v>jAab<Esc>jgiX<Esc>"),
        Pressing(["one two", "three four", "five"], 2, 1, "giX<Esc>"),
        // Seeds 101003 and 101075: a delete of the line insert mode stopped on takes the place away, gi then inserting at the caret.
        Pressing(["one two", "three four", "five six", "seven"], 2, 6, "iab<Esc>ddGgiX<Esc>"),
        Pressing(["", "f"], 1, 1, "CXX  <Esc>mafxd'agi <Esc>"),
        // Marks keep to their lines: lines put above push one down, a case change or split leaves it, J carries ^, r<CR> sets it.
        Pressing(["one", "two", "three"], 2, 1, "ma:1y<CR>gP`a"),
        Pressing(["one two", "three four", "five"], 2, 3, "makg~j`a"),
        Pressing(["one two", "three four"], 1, 6, "ma:s/ /\\r/<CR>`a"),
        Pressing(["one two", "  three four"], 2, 6, "i<Esc>kJgiX<Esc>"),
        Pressing(["one two", "  three four"], 2, 9, "r<CR>kgiX<Esc>"),
        Pressing(["one", "two", "three"], 2, 1, "vl<Esc>:1y<CR>Pgvd"),
        Pressing(["one two", "three four", "five"], 1, 1, "Vj<Esc>G`>"),
        // ' taken away with its line goes nowhere, where never set it goes to the text's start.
        Pressing(["one", "two", "three", "four"], 2, 2, "m'jkdd``"),
        // Seed 101063: gi after lines put above the line insert mode stopped on.
        Pressing([""], 1, 1, "<C-v>ipiwC<Esc>gPgi   b<Esc>"),
        // Seeds 101045, 101063, 101075, 101094, 101100: sentences forced over empty lines, changes forced on an emptied text, a ]] block.
        Pressing(["", ""], 1, 1, "d<C-v>as"),
        Pressing(["", ""], 1, 1, "cvasa<Esc>"),
        Pressing(["", "", ""], 1, 1, "yVis"),
        Pressing([" e"], 1, 1, "\"adascvasba<Esc>"),
        Pressing(["", "o"], 1, 1, ":g/o/d<CR>cv)X<Esc>"),
        Pressing(["", "}x"], 2, 2, "g~<C-v>]]"),
        Pressing(["", "}x"], 2, 1, "g~<C-v>]]"),
        // Seeds 121013, 121016, 121069: an emptied text's line keeps its marks given its break, a put over lines takes ^ away.
        Pressing([""], 1, 1, "dd.ma+c`abXa <Esc>J."),
        Pressing([""], 1, 1, "dVGma[[c`abX<Esc>J."),
        Pressing([""], 1, 1, "cwz<Esc>.Va(a(pgi  <Esc>"),
        Pressing(["one", "", "two"], 2, 1, "maox<Esc>`a"),
        // Seed 121075: a yank over _ forced characterwise ends at the column j and k aim for, a $ cut short aiming at the end.
        Pressing([" e"], 1, 1, "\"b3Dyv_"),
        // Seed 1886439842: $ with a count past the last line takes Ctrl-A and Ctrl-X to the line's end, k and a j or h that fail after it too, o not.
        .. new[] { "vG3$g<C-x>", "vG3$<C-x>", "vG3$", "vG3$y", "vG3$og<C-x>", "vG3$hg<C-x>", "vG3$kg<C-x>", "vG3$jg<C-x>", "v3$g<C-x>", "VG3$g<C-x>", "<C-v>G3$g<C-x>" }
            .Select(keys => Pressing(["|", "01"], 1, 1, keys)),
        .. new[]
        {
            "v9$<C-a>", "v9$<C-a>.", "v9$<C-a>k.", "v9$<C-a>kk3|.", "v9$oo<C-a>", "v9$ho<C-a>", "v9$h<C-a>", "v9$gv<C-a>", "v9$<Esc>gv<C-a>", "v9$<Esc>gvk<C-a>", "vk$<Esc>gvjd", "vk$<Esc>gvoy", "v$h<Esc>gvk<C-a>", "v$y0vgv<C-a>", "v9$d", "v9$r1",
            "vk$<C-a>", "vk$h<C-a>", "vk9$<C-a>", "vkk$g<C-a>",
        }.Select(keys => Pressing(["a 01 02", "b 03 04", "c 05 06"], 3, 3, keys)),
        // Seed 131024: a quote taking all to its line's end ends on its last character, which the force leaves.
        Pressing(["'e'"], 1, 2, "dva'"),
        Pressing(["'e'  "], 1, 2, "dva'"),
        // Seed 131051: sentences forced from a blank opening a line, their end keeping an empty line, go on to the line after it.
        Pressing(["o.", " d", "", "d"], 2, 1, "2><C-v>as"),
        Pressing(["o.", " d", "", "", "d"], 2, 1, "2dvas"),
        // A visual put with every register empty over a line break, after lines yanked in the case before, deletes alone.
        Pressing(["one", "", "two", ""], 1, 1, "yj"),
        Pressing(["one", "", "two", ""], 2, 1, "vjp"),
        Pressing(["one", "", "two", ""], 1, 2, "vjp"),
        Pressing(["one", "", "two", ""], 4, 1, "vjp"),
        // An operator over a jump sets ' where it began, the ' before it standing again where it left the caret there or took that line.
        Pressing(["one two", "three", "", "four x five", "six"], 1, 2, "d/x<CR>0``"),
        Pressing(["one two", "three", "", "four x five", "six"], 1, 1, "jjjm'kkk>}``"),
        Pressing(["one two", "three", "", "four x five", "six"], 1, 1, "jjjm'kkky}``"),
        Pressing(["one two", "three", "", "four x five", "six"], 1, 1, "jjjm'kdgg``"),
        Pressing(["one two", "three", "", "four x five", "six"], 1, 1, "jm'jjj2|cGZ<Esc>``"),
        // [ ] and . about what a yank, put, insert, shift, delete or change of case took.
        Pressing(["one two three", "  four five"], 1, 2, "yiwj`]"),
        Pressing(["one two three", "  four five", "six"], 1, 2, "yyjp`]"),
        Pressing(["one two three", "  four five", "six"], 2, 4, "iZ<CR>Y<Esc>gg`."),
        Pressing(["one two three", "  four five", "six"], 1, 7, "2>>G'["),
        Pressing(["one two three", "  four five", "six"], 2, 8, "ddgg`["),
        Pressing(["one two three", "  four five", "six"], 1, 7, "dwG`."),
        Pressing(["one two three", "  four five", "six"], 1, 7, "gUiw`]"),
        // [ ] and . from ~, r and J: ~'s ] a character before its caret, r's . on its last, J's [ where the first line ended.
        Pressing(["one two three", "  four five six"], 1, 13, "3~`]"),
        Pressing(["one two three", "  four five six"], 1, 5, "3rx0`."),
        Pressing(["  x y", "z"], 1, 5, "r<CR>gg`."),
        Pressing(["one", "  two", "    three", "four"], 1, 2, "3J0`["),
        Pressing(["one", "  two", "    three", "four"], 1, 2, "3Jgg'."),
        // R's [ where it began, . where it last typed or put back, a break's past it where an indent went with nothing after it.
        Pressing(["one two three"], 1, 5, "Rab<BS><Esc>0`."),
        Pressing(["one two three", "four"], 1, 5, "Rabcdefghijk<Esc>0`["),
        Pressing(["  x y", "z"], 1, 5, "Ra<CR><Esc>gg`."),
        // Visual operators and puts as over a motion, over lines from a cursor above's column, r's ] where the stretch ends.
        Pressing(["one two three", "  four five six", "seven eight"], 1, 5, "yiwvlp0`["),
        Pressing(["one two three", "  four five six", "seven eight"], 1, 5, "v$dgg`."),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, "Vkdgg`["),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 1, 5, "Vj>j.gg`["),
        // . after a visual delete or shift over lines leaves the caret at the column j and k aim at, $'s end too, a J with nothing to join between them moving neither; j and k aim afresh from there.
        Pressing(["wo", "oo", "oo"], 3, 1, "V}jxJ."),
        Pressing(["hi", "", "yz", "", "kl"], 1, 2, "vjD."),
        .. new[] { "Vd.", "Vdj.", "Vjd$.", "Vj$dl.", "V>j.", "Vj>$.", "vjD.", "VU$.j", "V<$.k" }
            .Select(keys => Pressing(["abcdef", "    ghijkl", "mnopqr", "st", "uvwxyz", "ab  cdef", "ghijkl"], 2, 7, keys)),
        Pressing(["ab", "", "  cd ef", "g"], 1, 1, "vjrxgg`]"),
        Pressing(["one two three", "  four five six"], 1, 5, "vlpgg`]"),
        // Blocks, forced or selected, and their puts: I's, A's and a change's . past the first line, a shift's at its start.
        Pressing(["one two three", "  four five six", "seven eight"], 1, 5, "<C-v>jlIZ<Esc>gg`."),
        Pressing(["one two three", "  four five six", "seven eight"], 1, 5, "<C-v>jlAZ<Esc>gg`]"),
        Pressing(["one two three", "  four five six", "seven eight"], 1, 5, "<C-v>jlcZ<Esc>gg`."),
        Pressing(["one two three", "  four five six", "seven eight"], 2, 4, "<C-v>jlIZ<CR>Y<Esc>gg`."),
        Pressing(["one two three", "  four five six", "seven eight"], 1, 5, "<C-v>jl$y`]"),
        Pressing(["one two three", "  four five six", "seven eight"], 1, 5, "<C-v>jly$p`]"),
        Pressing(["one two three", "  four five six", "seven eight"], 1, 5, "d<C-v>j`]"),
        Pressing(["one two three", "  four five six", "seven eight"], 1, 5, "<C-v>l<$`."),
        // Ex commands over lines, from their first line's start, :m's . where the lines left, :g's as its last command's.
        Pressing(["one", "two", "three", "four", "five"], 2, 1, ":2,3m$<CR>`."),
        Pressing(["one", "two", "three", "four", "five"], 2, 1, ":2,3y<CR>`]"),
        Pressing(["one", "two", "three", "four", "five"], 2, 1, ":1,4s/e/E/<CR>gg`]"),
        Pressing(["one", "two", "three", "four", "five"], 2, 1, ":g/e/s/e/E/<CR>gg`["),
        Pressing(["one", "two", "three", "four", "five"], 2, 1, ":2,3t$<CR>gg`]"),
        Pressing(["one", "two", "three", "four", "five"], 2, 1, ":3,4><CR>gg`]"),
        // gq's . past its first line where it only joined, gw's [ at the caret.
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, "gqjgg`."),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, "gwwgg`["),
        // Seed 151011: a J that joined nothing on the last line is made again by . elsewhere as a join of two lines.
        Pressing(["", "", ""], 3, 1, "4gJgg~."),
        Pressing(["a", "b", "c", "d", "e"], 5, 1, "4Jgg."),
        // The host's undo and redo mark as Vim's: a put's ] a line past what it put, a delete at the text's end [ a line above, o's . on its line.
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, "yyPugg`]"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, "yypu<C-r>gg`]"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, "Gddugg`["),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, "oab<Esc>ugg`."),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, "Ju<C-r>gg`]"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 1, 1, "vj~ugg`]"),
        // = marks [ and ] where its motion began and ended, . at the first line its layout changed.
        Pressing(["a;", "  b;", "c;", "  d;", "e;"], 1, 1, "=G`."),
        Pressing(["a;", "  b;", "c;", "  d;", "e;"], 2, 3, "==`["),
        Pressing(["a;", "  b;", "c;", "  d;", "e;"], 2, 3, "=j`]"),
        // R's Enter indents the new line as the part before it, the blanks after it going, a bare indent with nothing typed too.
        Pressing(["one two three", "  four five six", "    seven eight"], 2, 8, "Ra<CR>b<Esc>"),
        Pressing(["one two three", "  four five six", "    seven eight"], 3, 3, "R<CR><CR>x<Esc>"),
        Pressing(["one two three", "  four five six", "    seven eight"], 2, 15, "Ra<CR><Esc>"),
        // A change of nothing is a step of undo of its own, u taking it back and not the change before, joined by what a change types; a delete to an empty line's end ($) takes none.
        Pressing(["abc", "def", "ghi"], 2, 2, "A!<Esc>0<<ugg"),
        Pressing(["abc", "", "ghi"], 1, 1, "A!<Esc>jxugg"),
        Pressing(["abc", "def", "ghi"], 2, 2, "A!<Esc>0Xugg"),
        Pressing(["abc", "", "ghi"], 1, 1, "A!<Esc>jDugg"),
        Pressing(["abc", "", "ghi"], 1, 1, "A!<Esc>jcwX<Esc>uugg"),
        Pressing(["abc", "def", "ghi"], 2, 2, "A!<Esc>0<<j.uugg"),
        Pressing(["abc", "def", "ghi"], 2, 2, "A!<Esc>3<<ugg`]"),
        // Where Vim keeps a step as several entries of undo, its undo and redo mark as the entry they took last: a change of lines, :s, :m, a block's I, a put over a stretch.
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, "2ccX<Esc>ugg`."),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, "2ccX<Esc>u<C-r>gg`]"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, ":%s/e/-/<CR>u<C-r>gg`."),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, ":m3<CR>ugg`."),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, ":2,3m0<CR>u<C-r>gg`]"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 4, "<C-v>jjIX<Esc>u<C-r>gg`."),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 4, "yiwVjpugg`]"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 4, "yyvpu<C-r>gg`."),
        Pressing(["one two", "ab", "last line", "z"], 1, 6, "vj~ugg`]"),
        // An undo takes away the marks on lines it puts other lines in place of, but the lowercase ones it puts back where they stood.
        Pressing(["one", "two", "three", "four"], 2, 3, "R<CR><Esc>ugg`^"),
        Pressing(["one", "two", "three", "four"], 2, 3, "Jmbugg`b"),
        Pressing(["one", "two", "three", "four"], 2, 3, "jmakJugg`a"),
        Pressing(["one", "two", "three", "four"], 2, 3, "jmakJu<C-r>gg`a"),
        // = forced characterwise from a line's indent over whole lines leaves ] on the last line's start; = that lays out nothing is a step, its undo marking its lines.
        Pressing(["a;", "  b;", "c;", "  d;", "e;"], 1, 1, "=v2jG`]"),
        Pressing(["a;", "b;", "c;", "d;"], 2, 2, "A!<Esc>==ugg"),
        Pressing(["a;", "b;", "  c;", "d;", "e;"], 2, 2, "=2jugg`["),
        // R's Backspace takes back the indent Enter put a blank at a time, Escape the rest but a last blank; from a line's start it takes [ back to the line before.
        Pressing(["a", "    xy", "z"], 2, 6, "$Ra<CR><BS><Esc>"),
        Pressing(["a", "  xy", "z"], 2, 4, "$Ra<CR><BS><Esc>"),
        Pressing(["one two three", "four five six", "seven"], 2, 1, "R<BS>x<Esc>G`["),
        // Seeds 171051 and 181011: gi into an emptied text writes into its one line, so lines put over what it typed leave the line after them.
        Pressing(["o'"], 1, 1, ":g/o/d<CR>gib<Esc>vwp"),
        Pressing([""], 1, 1, "dd.giXba<Esc>v}p"),
        // Seed 161014: is from an end mark right after a form feed opening its line takes the sentence before, as Kept says.
        Sentences(["", "\f."], 2, 2, "gUvis"),
        // A count before v, V or CTRL-V takes the last visual operation's stretch again, in its mode, times the count; with none before, a block's takes characters.
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "vly0j2vd"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "Vjyjj1vd"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "<C-v>jlygg2<C-v>d"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "vlDgg2vd"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "vjjhygg1vd"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "2<C-v>d"),
        // A block's put is one step of undo; over one line, or a block put over characters, undo's and redo's ] go past as Vim keeps its delete and put.
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "<C-v>jlyG<C-v>lpu"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "yiw<C-v>lpugg`]"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "<C-v>jlyggvjpugg`]"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "yy<C-v>lPu<C-r>gg`]"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten", "eleven"], 2, 9, "yiw2Vpu<C-r>gg`]"),
        // = keeps its lines for its undo however late its layout comes.
        Pressing(["a;", "b;", "  c;", "d;", "e;"], 2, 2, "=2jjugg`[") with { LaysOutLate = true },
        // u and CTRL-R set ' where the caret stood, but where it stands there again while ' is set, or where its line went, ' with it unless set.
        Pressing(["one two", "three four", "five six", "seven", "eight"], 2, 4, "xG$u``"),
        Pressing(["one two", "three four", "five six", "seven", "eight"], 2, 4, "xG$``u``"),
        Pressing(["one two", "three four", "five six", "seven", "eight"], 2, 4, "ddG$``u``"),
        Pressing(["one two", "three four", "five six", "seven", "eight"], 2, 4, "yyPu``"),
        Pressing(["one two", "three four", "five six", "seven", "eight"], 2, 4, "xG$uG<C-r>``"),
        // An uppercase mark on a line an undo takes away keeps that line's number, while the text reaches it.
        Pressing(["one two", "three four", "five six", "seven", "eight"], 2, 4, "jyy2PjmAu`A"),
        Pressing(["one two", "three four", "five six", "seven", "eight"], 2, 4, "oX<Esc>mAu'A"),
        Pressing(["one two", "three four", "five six", "seven", "eight"], 2, 4, "GoX<Esc>mAu'A"),
        // A counted u takes each step's marks in turn: ' set by each, a mark on a line any step takes away gone.
        Pressing(["one two", "three four", "five six", "seven", "eight"], 2, 4, "xjxG$2u``"),
        Pressing(["one two", "three four", "five six", "seven", "eight"], 2, 4, "oab<Esc>maoc<Esc>2u`a"),
        // u and CTRL-R leave the cursor where the change began: dd at its first non-blank, an opened line's redo on the line above, a change of lines on its second, a copy far below at its first non-blank.
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "ddu"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "oab<Esc>u<C-r>"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "2ccX<Esc>u"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, ":1t$<CR>u"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, ":2,3d<CR>u<C-r>"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "jvkgqu"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "Gk:t0<CR>u<C-r>"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "oab<Esc>uG$``<C-r>``"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "ddumA<C-r>`A"),
        // An uppercase mark on lines a delete takes stays on the first line's number, its column too; past the text's end, carried as lines go above it.
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "jmAk2dd`A"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "jmAk2ccx<Esc>`A"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "jmAkv2jd`A"),
        Pressing(["one two", "  three four", "five six", "    seven", "      eight"], 2, 10, "GmAddggdGu`A"),
        // :m's undo and redo leave the caret where it stood only near the lines Vim's two entries of it put or took, else on a line those entries name.
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, ":2,3m0<CR>u"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "j:2m4<CR>u<C-r>"),
        // :m's undo and redo carry ' through Vim's two entries of it, the lines put and those taken, so it goes with a line either takes away.
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, ":2,3m0<CR>u``"),
        Pressing(["one two three", "  four five six", "seven eight", "nine ten"], 2, 8, ":1,2m$<CR>u<C-r>``"),
        // Lines put over a block whose delete begins where they go take the marks on that line down with it, above or below.
        Pressing(["one", "ab", "cd"], 1, 1, "yyjma0<C-v>jlP`a"),
        Pressing(["one", "ab", "cd", "ef"], 1, 1, "yyjjmb0<C-v>klp`b"),
        // ':' from visual mode leaves the caret at the stretch's start: where the cursor went up over whole lines, the cursor; a block's top left.
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "jjVkk:m$<CR>u"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "<C-v>jh:<Esc>"),
        // A visual put over lines keeps an uppercase mark on them below what it puts; a mark on the line a stretch's last break joins stays where a delete leaves it.
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "jmAkyyVjp`A"),
        Pressing(["one two", "  three four", "five six", "    seven", "eight"], 2, 10, "jmakyiwv$p`a"),
        // Seed 201010: as from the white before a paragraph's last sentence takes it to a macro line after it as to an empty one, a last such line no sentence of a count.
        Sentences(["e!", " (", "P", ".P"], 2, 1, "yas"),
        Sentences(["e!", " ( ", "P ", ".P"], 2, 1, "y2as"),
        // as from that white before a last word of one character opening its line after blanks ends at that line, the break before it kept.
        Sentences(["e!", " (", " P"], 2, 1, "yas"),
        // u takes back all a macro, :normal or a mapping changed, with an insert session it left open; keys typed past a mapping are each their own.
        Pressing(["abcdefgh"], 1, 1, "qaxxq@au"),
        Pressing(["abcdefgh"], 1, 1, "qaxxq2@au"),
        Pressing(["abc", "def", "ghi", "jkl"], 3, 2, "qaxkxqjj@au"),
        Pressing(["abc", "def", "ghi", "jkl"], 3, 2, "qaxkxqjj@au<C-r>"),
        Pressing(["abcdefgh"], 1, 1, ":normal xx<CR>u"),
        Mapping(["abcdefgh"], 1, 1, "Qu", "nnoremap Q xx"),
        Mapping(["abcdefgh"], 1, 1, "Qb<Esc>u", "nnoremap Q xiz"),
        Mapping(["abcdefgh"], 1, 1, "xxu", "nnoremap xy dd"),
        // A count after :> and :j takes as many lines from the range's last, :j's two at least; a count of 0, or anything else after it, refused.
        .. new[] { ":>2<CR>", ":2,3>2<CR>", ":>>2 l<CR>", "j:<2<CR>", ":5>9<CR>", ":>0<CR>", ":>x<CR>", ":j3<CR>", ":2,3j3<CR>", ":j1<CR>", ":j!3<CR>", ":6j3<CR>", ":j3x<CR>" }
            .Select(keys => Pressing(["a", "  b", "    c", "d", "  e", "f"], 1, 2, keys)),
        // it and at from the blanks opening a line read from its first non-blank, a tag there or not.
        .. new[] { (2, 1, "dit"), (2, 2, "dat"), (2, 1, "yit"), (2, 1, "citZ<Esc>"), (2, 2, "vit") }.Select(c => Pressing(["<ul>", "  <li>a</li>", "</ul>"], c.Item1, c.Item2, c.Item3)),
        Pressing(["<ul>", "  x <li>a</li>", "</ul>"], 2, 1, "dit"),
        Pressing(["<ul>", "  <br/><li>a</li>", "</ul>"], 2, 1, "dit"),
        Pressing(["<ul>", "  <li>", "  <b>a</b>", "  </li>", "</ul>"], 3, 1, "dit"),
        // A mapping to a key that types nothing presses it: an arrow moves as the keymap's does.
        Mapping(["abc def", "ghi"], 1, 2, "a<C-l>y<Esc>", "inoremap <C-l> <Right>"),
        Mapping(["abc def", "ghi"], 1, 2, "<C-l>x", "nnoremap <C-l> <Right>"),
        Mapping(["abc def", "ghi"], 1, 4, "Q", "nnoremap Q <Left><Left>x"),
        Mapping(["abc def", "ghi"], 1, 2, "Q", "nnoremap Q i<Right>x<Esc>"),
        // :u and :red are :undo and :redo, and every command Vim mode does takes each short name Vim's help gives it.
        .. new[] { "xx:u<CR>", "xx:undo<CR>", "xxuu:red<CR>", "xxu:redo<CR>" }.Select(keys => Pressing(["abcdefgh"], 1, 1, keys)),
        .. new[] { ":dele<CR>", ":jo<CR>", ":yan<CR>p", ":mov 0<CR>", ":subs/o/0/<CR>", ":gl/o/d<CR>", ":vg/o/d<CR>", ":3norma Ax<CR>", ":s/o/0/<CR>j:sg<CR>" }
            .Select(keys => Pressing(["one", "two", "three", "four"], 2, 1, keys)),
        // :s whose replacement is a Vim script expression is refused in words, as Kept says.
        Pressing(["x 21 y"], 1, 1, ":s/\\d\\+/\\=submatch(0)*2/<CR>"),
        // An arrow that moves, Home or End in insert mode begins an insert as i does, u . and [ taking what came after, else the change before; Left and Right keep to their line.
        .. new[] { "ia<Right>b<Esc>u", "ia<Right>b<Esc>0.", "ia<Right>b<Esc>0`[", "3ia<Right><Esc>0.", "cwX<Left>Y<Esc>w.", "Ax<Right>y<Esc>u", "ix<CR><Left>y<Esc>u",
            "Aa<Home>b<Esc>u", "ix<CR><Home>y<Esc>u", "Ax<End>y<Esc>0." }.Select(keys => Pressing(["abc def", "ghi"], 1, 1, keys)),
        // An arrow a mapping presses, in a macro too, begins one the same.
        Mapping(["abc def", "ghi"], 1, 2, "ax<C-l>y<Esc>w.", "inoremap <C-l> <Right>"),
        Mapping(["abc def", "ghi"], 1, 2, "qaax<C-l>y<Esc>qj0@aw.", "inoremap <C-l> <Right>"),
        // Replace mode's arrow begins a new insert too, typing over on: . inserts what came after it, u takes that alone back, Backspace puts back nothing from before it, its count goes.
        .. new[] { "Rx<Right>y<Esc>0.", "Rx<Right>y<Esc>u", "Rx<Right><Esc>0.", "Rxy<Left>z<BS><BS><Esc>", "Rx<Down>y<Esc>0.", "2Rx<Right>y<Esc>", "Rx<Home>y<Esc>u",
            "Rx<Up>y<Esc>u" }.Select(keys => Pressing(["abc def", "ghi"], 1, 1, keys)),
        // An indent o, O, cc, Enter or R's Enter left alone goes as Up or Down leaves its line, in the change before; Up on the first line and Down on the last stay, the insert going on; Home goes to the first column.
        .. new[] { "o<Down>x<Esc>u", "o<Down>x<Esc>uu", "O<Down>x<Esc>", "jcc<Up>x<Esc>u", "ox<CR><Down>y<Esc>0.", "o<Down><Esc>0.", "o<Up><Down>x<Esc>u", "O<Up>x<Esc>",
            "$Ra<CR><Down>x<Esc>u", "Ax<Up>y<Esc>u", "GAx<Down>y<Esc>u", "Gix<Down>y<Esc>0.", "A<Home>x<Esc>", "A<Home>x<Esc>u", "jA<Home><Home>x<Esc>0." }
            .Select(keys => Pressing(["    abc", "    ghi jkl", "mn"], 1, 5, keys)),
    ];

    private static VimCase Pressing(string[] lines, int line, int column, string keys) => new(lines, line, column, [new VimCommand(VimKeys.Written(keys), [])]);

    private static VimCase Mapping(string[] lines, int line, int column, string keys, string map) => Pressing(lines, line, column, keys) with { Maps = [map] };

    private static VimCase Sentences(string[] lines, int line, int column, string keys) =>
        new(lines, line, column, [new VimCommand([.. Each(keys)], [SentenceObject])]);

    /// <summary>A case of 1 to 6 lines and 1 to 4 commands, the cursor anywhere on a character; a visual stretch the
    /// keys leave is left only by the last command, the others' ended by Escape. A command beginning with [ or ] never
    /// follows one ending with Escape: fed to Vim at once, it would read the two as a terminal's code.</summary>
    private static VimCase Make(Random random)
    {
        string[] lines = [.. Enumerable.Range(0, random.Next(1, 7)).Select(_ => Line(random))];
        int line = random.Next(1, lines.Length + 1);
        int column = random.Next(1, Math.Max(1, lines[line - 1].Length) + 1);
        string text = string.Join("\n", lines);
        VimCommand[] commands = new VimCommand[random.Next(1, 5)];
        for (int i = 0; i < commands.Length; i++)
        {
            commands[i] = Command(random, text);
            if (i == 0)
            {
                continue;
            }
            commands[i - 1] = commands[i - 1].Uses.Contains(LeftVisual) ? commands[i - 1] with { Keys = [.. commands[i - 1].Keys, VimKeys.Escape] } : commands[i - 1];
            while (commands[i - 1].Keys[^1] == VimKeys.Escape && commands[i].Keys[0] is "[" or "]")
            {
                commands[i] = Command(random, text);
            }
        }
        return new VimCase(lines, line, column, commands);
    }

    /// <summary>A command that leaves visual mode on.</summary>
    private const string LeftVisual = "visual left on";

    private static readonly string[] Words = ["one", "two", "foo", "bar", "x", "a1", "if", "end", "the", "b_c", "Zed", "-5", "007", "0x1f", "0b10", "42"];

    private static readonly string[] Marks = [".", ",", ";", "(", ")", "\"", "'", "{", "}", "[", "]", "-", "!", "=", "+"];

    /// <summary>Control characters a line shows as marks two columns wide (^L, ^K, ^A, ^[, ^?), a form feed first beginning a section.</summary>
    private static readonly string[] Controls = ["\f", "\v", "\u0001", "\u001b", "\u007f"];

    /// <summary>The names after a dot that begin a line: section and paragraph macros, and two that are neither.</summary>
    private static readonly string[] Macros = ["SH", "NH", "H", "PP", "LP", "P", "IP", "bp", "Px", "XY"];

    private static string Line(Random random)
    {
        if (random.Next(6) == 0)
        {
            return string.Empty;
        }
        // Now and then a brace first, where a section begins or ends.
        if (random.Next(12) == 0)
        {
            return Pick(random, ["{", "}"]) + (random.Next(2) == 0 ? string.Empty : " " + Pick(random, Words));
        }
        // Now and then an nroff macro line, where paragraphs, sections and sentences begin, or a line of a dot that is none.
        if (random.Next(14) == 0)
        {
            return "." + Pick(random, Macros) + (random.Next(2) == 0 ? string.Empty : " " + Pick(random, Words));
        }
        StringBuilder line = new(new string(' ', random.Next(4) switch { 0 => 4, 1 => 2, 2 => 8, _ => 0 }));
        int parts = random.Next(1, 7);
        for (int i = 0; i < parts; i++)
        {
            line.Append(random.Next(40) == 0 ? Pick(random, Controls) : random.Next(3) == 0 ? Pick(random, Marks) : Pick(random, Words));
            if (random.Next(3) > 0 && i < parts - 1)
            {
                line.Append(' ');
            }
        }
        return line.ToString();
    }

    /// <summary>A character to find: one of the text's mostly, so the find lands; never a control character, which Vim
    /// reads typed as a key of its own.</summary>
    private static string Target(Random random, string text) =>
        text.Length > 0 && random.Next(5) > 0 ? text[random.Next(text.Length)] is var c && c != ' ' && ControlCharacters.MarkOf(c) is null ? c.ToString() : "x"
            : Pick(random, ["z", "o", "("]);

    private static string Counted(Random random) => random.Next(10) < 3 ? random.Next(2, 5).ToString(CultureInfo.InvariantCulture) : string.Empty;

    private static IEnumerable<string> Each(string keys) => keys.Select(c => c.ToString());

    /// <summary>Typed text for insert mode, a line break in it now and then, ended by Escape: keys that, where the command
    /// before them failed, are commands both have (no z, which begins Vim's folds and scrolls, no sentence motions, and no
    /// ., which there Vim may repeat for ever).</summary>
    private static IEnumerable<string> Typing(Random random)
    {
        int length = random.Next(0, 5);
        for (int i = 0; i < length; i++)
        {
            yield return random.Next(8) switch
            {
                0 when random.Next(2) == 0 => VimKeys.Enter,
                0 or 1 => " ",
                _ => Pick(random, ["a", "b", "X"]),
            };
        }
        yield return VimKeys.Escape;
    }

    private static readonly string[] Motions = ["h", "j", "k", "l", "w", "b", "e", "W", "B", "E", "ge", "0", "^", "$", "gg", "G", "%", "{", "}", "(", ")", "_", "+", "-",
        "[[", "]]", "[]", "][", "[(", "])", "[{", "]}"];

    private static readonly string[] Objects = ["iw", "aw", "iW", "aW", "i(", "a(", "i\"", "a\"", "i'", "a'", "i{", "a{", "i[", "a[", "ip", "ap", "is", "as", "ib"];

    /// <summary>Changes for . to make again.</summary>
    private static readonly string[][] Changes = [["x"], ["d", "w"], ["c", "w", "z", VimKeys.Escape], ["A", "!", VimKeys.Escape], ["~"], ["J"], [">", ">"],
        ["d", "d"], ["o", "z", VimKeys.Escape], ["g", "U", "w"]];

    private static T Pick<T>(Random random, T[] from) => from[random.Next(from.Length)];

    /// <summary>A motion and its count before it; no count before 0, which a count takes as its digit.</summary>
    private static IEnumerable<string> Motion(Random random, string text, string count = "")
    {
        if (random.Next(6) == 0)
        {
            string find = Pick(random, ["f", "t", "F", "T"]);
            return [.. Each(count), find, Target(random, text)];
        }
        string motion = Pick(random, Motions);
        return motion == "0" ? Each(motion) : Each(count + motion);
    }

    /// <summary>One command: a motion, an operator over a motion or text object, a change, a put, a visual stretch and
    /// what it does, a search, a mark, an ex command, or . again; with what it uses that <see cref="Kept"/> may name.</summary>
    private static VimCommand Command(Random random, string text)
    {
        List<string> keys = [];
        HashSet<string> uses = [];
        string count = Counted(random);
        string register = random.Next(8) == 0 ? "\"" + Pick(random, ["a", "b", "A"]) : string.Empty;
        switch (random.Next(16))
        {
            case 0:
            case 1:
                keys.AddRange(Motion(random, text, count));
                break;
            case 2:
            case 3:
                string op = Pick(random, ["d", "y", "c", ">", "<", "g~", "gu", "gU"]);
                keys.AddRange(Each(register + count + op));
                // Now and then v, V or CTRL-V forcing the motion or object characterwise, linewise or blockwise.
                keys.AddRange(random.Next(3) == 0 ? [Pick(random, ["v", "V", VimKeys.CtrlV])] : []);
                if (random.Next(2) == 0)
                {
                    keys.AddRange(Motion(random, text));
                }
                else
                {
                    string textObject = Pick(random, Objects);
                    keys.AddRange(Each(textObject));
                    uses.UnionWith(textObject is "is" or "as" ? [SentenceObject] : []);
                }
                if (op == "c")
                {
                    keys.AddRange(Typing(random));
                }
                break;
            case 4:
                string acts = Pick(random, ["dd", "yy", ">>", "<<", "x", "X", "D", "Y", "J", "gJ", "~", "p", "P", "gp", "gP"]);
                keys.AddRange(Each(register + count + acts));
                break;
            case 5:
                string inserts = Pick(random, ["i", "a", "I", "A", "o", "O", "cc", "C", "s", "S", "cw", "gi"]);
                keys.AddRange(Each(count + inserts));
                keys.AddRange(Typing(random));
                uses.UnionWith(inserts is "o" or "O" ? [OpensLine] : []);
                break;
            case 6:
                keys.AddRange(Each(count + "r"));
                keys.Add(Pick(random, ["q", "-", " "]));
                break;
            case 7:
            case 8:
                string visual = Pick(random, ["v", "V", VimKeys.CtrlV]);
                keys.Add(visual);
                for (int i = random.Next(1, 3); i > 0; i--)
                {
                    if (random.Next(4) == 0)
                    {
                        string inVisual = Pick(random, ["o", "iw", "ip", "a(", "is", "as"]);
                        keys.AddRange(Each((inVisual is "is" or "as" ? Counted(random) : string.Empty) + inVisual));
                        uses.UnionWith(inVisual is "is" or "as" ? [SentenceObject] : []);
                    }
                    else
                    {
                        // Now and then a column (|), which may stand past a short line's end.
                        keys.AddRange(random.Next(8) == 0 ? Each(random.Next(1, 13).ToString(CultureInfo.InvariantCulture) + "|") : Motion(random, text, Counted(random)));
                    }
                }
                if (random.Next(4) > 0)
                {
                    string does = Pick(random, ["d", "y", "c", ">", "<", "~", "u", "U", "J", "x", "p", "r", "I", "A", "C", "S", "^A", "^X", "g^A", "g^X"]);
                    keys.AddRange(does.Contains('^', StringComparison.Ordinal)
                        ? [.. Each(Counted(random) + does[..does.IndexOf('^', StringComparison.Ordinal)]), does.EndsWith('A') ? VimKeys.CtrlA : VimKeys.CtrlX]
                        : Each(register + does));
                    if (does is "r")
                    {
                        keys.Add("-");
                    }
                    else if (does is "c" or "I" or "A" or "C" or "S")
                    {
                        string[] typed = [.. Typing(random)];
                        keys.AddRange(typed);
                        if (does is "I" or "A" && !typed.Contains(VimKeys.Enter) && random.Next(3) == 0)
                        {
                            // . makes an I or A again over a stretch of the same size from where it is pressed.
                            keys.AddRange(Each(Pick(random, [".", "j.", "k.", "w.", "$.", "0.", "2."])));
                        }
                    }
                }
                else
                {
                    uses.Add(LeftVisual);
                }
                break;
            case 9:
                keys.Add(random.Next(2) == 0 ? "/" : "?");
                keys.AddRange(Each(Pick(random, Words)));
                keys.Add(VimKeys.Enter);
                keys.AddRange(Each(random.Next(2) == 0 ? "n" : "N"));
                break;
            case 10:
                keys.AddRange(Each(count + Pick(random, ["*", "#"])));
                break;
            case 11:
                keys.AddRange(Each("ma"));
                keys.AddRange(Motion(random, text));
                string back = Pick(random, ["d'a", "y`a", "`a", "'a", "c`a"]);
                keys.AddRange(Each(back));
                if (back[0] == 'c')
                {
                    keys.AddRange(Typing(random));
                }
                break;
            case 13:
                // CTRL-A and CTRL-X on the number at or after the cursor, now and then made again by .
                keys.AddRange(Each(count));
                keys.Add(Pick(random, [VimKeys.CtrlA, VimKeys.CtrlX]));
                keys.AddRange(random.Next(3) == 0 ? Each(Pick(random, [".", "w.", "j."])) : []);
                break;
            case 12:
                string command = Pick(random, ["s/o/0/", "s/o/0/g", "%s/a/-/g", "d", ".,+1d", "m0", "t.", "j", ">", "2,3d", "1,$y", "$m-2", "g/o/d", "d 2", "y 3"]);
                keys.AddRange(Each(":" + command));
                keys.Add(VimKeys.Enter);
                break;
            default:
                string[] change = Pick(random, Changes);
                keys.AddRange(change);
                keys.AddRange(Each(count + "."));
                uses.UnionWith(change[0] == "o" ? [OpensLine] : []);
                break;
        }
        uses.UnionWith(keys.Contains(VimKeys.Enter) && keys[0] is not ("/" or "?" or ":") ? [TypedEnter] : []);
        return new VimCommand(keys, [.. uses]);
    }

    /// <summary>The cases through Vim at once, one Vim for them all: each case's text set, its registers, search and
    /// last find and marks emptied and its last change Passenger's too (<see cref="Before"/>), its keys fed as typed, a
    /// visual stretch they leave yanked into z, then Escape. A register is given a character first, as one emptied after
    /// holding lines would still put as lines, where a fresh Vim's puts nothing.</summary>
    private static async Task<IReadOnlyList<VimEnd>> RunVimAsync(string vim, string folder, IReadOnlyList<VimCase> cases)
    {
        string named = Path.Combine(folder, $"cases-{Guid.NewGuid():N}.json");
        string results = Path.ChangeExtension(named, ".results.json");
        string script = Path.ChangeExtension(named, ".vim");
        await File.WriteAllTextAsync(named, JsonSerializer.Serialize(cases.Select(c => new { lines = c.Lines, line = c.Line, col = c.Column, keys = c.Typed, maps = c.Maps })));
        await File.WriteAllTextAsync(script, $$"""
            set nocp sw=4 ts=4 et ai nojoinspaces nrformats=bin,hex nosol nofixeol backspace=indent,eol,start nomore shortmess=aoOstTWAIcCqFS cmdheight=20 noswapfile
            let s:registers = split('{{Registers.Replace("'", "''", StringComparison.Ordinal)}}', '\zs')
            let s:results = []
            " The keys no register holds a character for, an arrow, Home, End and the Page keys, come in Vim's notation: pressed as those keys.
            function! s:Pressed(keys)
              return substitute(a:keys, '<\(Left\|Right\|Up\|Down\|Home\|End\|PageUp\|PageDown\)>', '\=eval(''"\<'' . submatch(1) . ''>"'')', 'g')
            endfunction
            for c in json_decode(join(readfile('{{named.Replace("'", "''", StringComparison.Ordinal)}}'), "\n"))
              silent %delete _
              call setline(1, ['{{Before.Text}}'])
              execute 'normal! {{Before.Keys}}'
              silent %delete _
              call setline(1, c.lines)
              call cursor(c.line, c.col)
              delmarks!
              for r in s:registers
                call setreg(r, ['x'], 'c')
                call setreg(r, [], 'c')
              endfor
              silent! s/\%0l//e
              let @/ = ''
              call setcharsearch({'char': ''})
              for m in c.maps
                execute m
              endfor
              silent! call feedkeys(s:Pressed(c.keys), 'xt')
              let m = mode()
              let visual = []
              if m ==# 'v' || m ==# 'V' || m ==# "\<C-v>"
                let visual = [m, getpos('.')[1:2]]
                silent! call feedkeys('{{string.Concat(Yanked)}}', 'xt')
              endif
              silent! call feedkeys("\<Esc>", 'xt')
              let regs = {}
              for r in s:registers
                let regs[r] = [getreg(r), getregtype(r)]
              endfor
              call add(s:results, {'lines': getline(1, '$'), 'cursor': getpos('.')[1:2], 'visual': visual, 'registers': regs})
              mapclear
              mapclear!
            endfor
            call writefile([json_encode(s:results)], '{{results.Replace("'", "''", StringComparison.Ordinal)}}')
            qa!
            """);
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command(vim, ["-u", "NONE", "-N", "-i", "NONE", "-n", "-X", "--not-a-term", "-S", script], folder),
            limit: VimLimit.Scaled());
        Assert.True(File.Exists(results), $"Vim wrote no results for the cases, so nothing could be compared (it exited with {ran.ExitCode}): {ran.Error}");
        using JsonDocument read = JsonDocument.Parse(await File.ReadAllTextAsync(results));
        List<VimEnd> ends = [.. read.RootElement.EnumerateArray().Select(FromVim)];
        Assert.True(ends.Count == cases.Count, $"Vim gave {ends.Count} results for {cases.Count} cases");
        return ends;
    }

    /// <summary>The fold cases through one Vim, each case's keys typed through Vim's own loop as a person's are (the next
    /// case set up by a call its keys end with), its folds made and closed first at fold level 0; else as
    /// <see cref="RunVimAsync"/>, with the first line of the closed fold the cursor ends in.</summary>
    private static async Task<IReadOnlyList<VimEnd>> RunVimFoldsAsync(string vim, string folder, IReadOnlyList<VimCase> cases)
    {
        string named = Path.Combine(folder, $"folds-{Guid.NewGuid():N}.json");
        string results = Path.ChangeExtension(named, ".results.json");
        string script = Path.ChangeExtension(named, ".vim");
        await File.WriteAllTextAsync(named, JsonSerializer.Serialize(cases.Select(c => new
        {
            lines = c.Lines,
            folds = c.Folds.Select(fold => new[] { fold.First, fold.Last }),
            line = c.Line,
            col = c.Column,
            keys = c.Typed,
        })));
        await File.WriteAllTextAsync(script, $$"""
            set nocp sw=4 ts=4 et ai nojoinspaces nrformats=bin,hex nosol nofixeol backspace=indent,eol,start nomore shortmess=aoOstTWAIcCqFS cmdheight=20 noswapfile
            set foldmethod=manual
            let s:registers = split('{{Registers.Replace("'", "''", StringComparison.Ordinal)}}', '\zs')
            let s:results = []
            let s:cases = json_decode(join(readfile('{{named.Replace("'", "''", StringComparison.Ordinal)}}'), "\n"))
            let s:at = -1
            let s:visual = []
            function! Left()
              let s:visual = []
              let m = mode()
              if m ==# 'v' || m ==# 'V' || m ==# "\<C-v>"
                let s:visual = [m, getpos('.')[1:2]]
                call feedkeys('{{string.Concat(Yanked)}}', 'it')
              endif
            endfunction
            function! Ended()
              let regs = {}
              for r in s:registers
                let regs[r] = [getreg(r), getregtype(r)]
              endfor
              let closed = []
              let l = 1
              while l <= line('$')
                if foldclosed(l) == l
                  call add(closed, [l, foldclosedend(l)])
                  let l = foldclosedend(l)
                endif
                let l += 1
              endwhile
              call add(s:results, {'lines': getline(1, '$'), 'cursor': getpos('.')[1:2], 'fold': foldclosed('.'), 'closed': closed, 'visual': s:visual, 'registers': regs})
            endfunction
            function! Next()
              let s:at += 1
              if s:at >= len(s:cases)
                call writefile([json_encode(s:results)], '{{results.Replace("'", "''", StringComparison.Ordinal)}}')
                qa!
              endif
              let c = s:cases[s:at]
              silent %delete _
              call setline(1, ['{{Before.Text}}'])
              execute 'normal! {{Before.Keys}}'
              silent %delete _
              call setline(1, c.lines)
              set foldlevel=0 foldenable
              normal! zE
              for f in c.folds
                execute f[0] . ',' . f[1] . 'fold'
              endfor
              call cursor(c.line, c.col)
              delmarks!
              for r in s:registers
                call setreg(r, ['x'], 'c')
                call setreg(r, [], 'c')
              endfor
              call setcharsearch({'char': ''})
              call feedkeys("\<Cmd>silent! s/\\%0l//e\<CR>\<Cmd>let @/ = ''\<CR>" . c.keys . "\<Cmd>call Left()\<CR>\<Cmd>call Ended()\<CR>\<Esc>\<Cmd>call Next()\<CR>", 't')
            endfunction
            call Next()
            """);
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.Command(vim, ["-u", "NONE", "-N", "-i", "NONE", "-n", "-X", "--not-a-term", "-S", script], folder),
            limit: VimLimit.Scaled());
        Assert.True(File.Exists(results), $"Vim wrote no results for the fold cases, so nothing could be compared (it exited with {ran.ExitCode}): {ran.Error}");
        using JsonDocument read = JsonDocument.Parse(await File.ReadAllTextAsync(results));
        List<VimEnd> ends = [.. read.RootElement.EnumerateArray().Select(end => FromVim(end) with
        {
            Fold = JsonMembers.Number(end, "fold") is int fold and > 0 ? fold : null,
            Closed = [.. JsonMembers.Items(end, "closed").Select(closed => Place([.. closed.EnumerateArray()]))],
        })];
        Assert.True(ends.Count == cases.Count, $"Vim gave {ends.Count} results for {cases.Count} fold cases");
        return ends;
    }

    private static VimEnd FromVim(JsonElement end)
    {
        IReadOnlyList<JsonElement> visual = JsonMembers.Items(end, "visual");
        Dictionary<char, (string, string)> registers = [];
        foreach (JsonProperty register in JsonMembers.Properties(end, "registers"))
        {
            JsonElement[] pair = [.. register.Value.EnumerateArray()];
            string kind = pair[1].GetString() ?? string.Empty;
            registers[register.Name[0]] = (pair[0].GetString() ?? string.Empty, kind.Length == 0 ? string.Empty : kind[0] == '\u0016' ? "block" : kind);
        }
        return new VimEnd(JsonMembers.Texts(end, "lines"), Place(JsonMembers.Items(end, "cursor")),
            visual.Count == 0 ? null : (ModeOf(visual[0].GetString()), Place([.. visual[1].EnumerateArray()])),
            registers);
    }

    private static (int, int) Place(IReadOnlyList<JsonElement> place) => (place[0].GetInt32(), place[1].GetInt32());

    private static string ModeOf(string? vimMode) => vimMode switch
    {
        "v" => nameof(VimMode.Visual),
        "V" => nameof(VimMode.VisualLine),
        _ => nameof(VimMode.VisualBlock),
    };

    /// <summary>The case through Passenger's Vim mode as an editor drives it; null where a key asks the host for what only
    /// a window does (Vim then has nothing to compare it with).</summary>
    private static VimEnd? RunPassenger(VimCase vimCase)
    {
        Vim vim = new();
        VimTextView view = new(new IndentOptions()) { KeepsFinalLineBreak = true };
        TextSnapshot before = TextSnapshot.From(Before.Text + "\n");
        VimResult made = vim.Press(Before.Keys, before, SelectionSet.Single(0), view);
        // The marks that change sets land on its own text, gone with it as Vim's go with the text the case replaces.
        (before, SelectionSet left) = Applied(made, before, SelectionSet.Single(0), view);
        vim.Press(VimKeys.Escape, before, left, view);
        view = new VimTextView(new IndentOptions()) { KeepsFinalLineBreak = true };
        vim.Registers = new VimRegisters { Mappings = VimMappings.Read(string.Join("\n", vimCase.Maps)) };
        TextSnapshot text = TextSnapshot.From(vimCase.Text);
        view.Hold(text);
        foreach ((int first, int last) in vimCase.Folds)
        {
            view.Fold(text, first - 1, last - 1);
        }
        SelectionSet carets = SelectionSet.Single(vimCase.Offset);
        HashSet<string> seen = [];
        (text, carets) = Drive(vim, text, carets, vimCase.Keys, view, seen, vimCase.LaysOutLate);
        (string, (int, int))? visual = null;
        if (Vim.IsVisual(vim.Mode))
        {
            IReadOnlyList<int> cursors = vim.VisualCursors(carets);
            visual = (vim.Mode.ToString(), cursors.Count > 0 ? PlaceOf(text, cursors[0]) : (0, 0));
            (text, carets) = Drive(vim, text, carets, Yanked, view, seen);
        }
        if (vim.Mode != VimMode.Normal)
        {
            (text, carets) = Drive(vim, text, carets, [VimKeys.Escape], view, seen);
        }
        if (seen.Contains(Asked))
        {
            return null;
        }
        string all = text.ToString();
        List<string> lines = [.. (all.EndsWith('\n') ? all[..^1] : all).Split('\n')];
        Dictionary<char, (string, string)> registers = Registers.ToDictionary(name => name, name => vim.Registers.Get(name) is { } held
            ? (held.Text, held.Blockwise ? "block" : held.Linewise ? "V" : "v") : (string.Empty, string.Empty));
        // A fold's hidden lines are those after its first line.
        return new VimEnd(lines, PlaceOf(text, carets.Primary.Caret), visual, registers)
        {
            Seen = seen,
            Closed = [.. view.Folded(text).Select(hidden => (hidden.First, hidden.Last + 1))],
        };
    }

    private static (int Line, int Column) PlaceOf(TextSnapshot text, int offset)
    {
        int line = text.GetLineFromOffset(offset);
        return (line + 1, offset - text.GetLineStart(line) + 1);
    }

    /// <summary>A change made before each case on a text of its own, so a . the case presses with no change of its own made
    /// before it makes the same change in both.</summary>
    private static readonly (string Text, string Keys) Before = ("ab", "x");

    /// <summary>The keys through Vim mode as an editor takes them: what Vim mode does done, a command line run command by
    /// command, and in insert mode each key typed as the editor types it, Enter carrying its line's indent; a key that
    /// asks the host for more is marked <paramref name="asked"/>. The lines = asks laid out come at once, or once the key
    /// after it is done (<paramref name="late"/>).</summary>
    private static (TextSnapshot Text, SelectionSet Carets) Drive(Vim vim, TextSnapshot text, SelectionSet carets, IEnumerable<string> keys, VimTextView view,
        HashSet<string> seen, bool late = false)
    {
        string previous = string.Empty;
        (VimRequest Layout, int Keys)? laying = null;
        int pressed = 0;
        foreach (string key in keys)
        {
            if (laying is { } due && pressed > due.Keys)
            {
                (text, carets) = LaidOut(vim, text, carets, due.Layout, view);
                laying = null;
            }
            pressed++;
            Observe(text, seen);
            bool charwise = vim.Mode == VimMode.Visual;
            seen.UnionWith(key == "s" && previous is "i" or "a" && Vim.IsVisual(vim.Mode) && NearMacro(text, carets.Primary) ? [VisualSentenceNearMacro] : []);
            previous = key;
            VimMode was = vim.Mode;
            VimResult result = vim.Press(key, text, carets, view);
            seen.UnionWith(result.Action is not (null or EditorActions.Undo or EditorActions.Redo)
                || result.Request is { Kind: not (VimRequestKind.Commands or VimRequestKind.Reformat) } ? [Asked] : []);
            seen.UnionWith(result is { MessageIsError: true, Message: { } refused } ? [refused.English] : []);
            // A key ending a characterwise stretch other than by leaving or yanking it changed it, its text or not.
            seen.UnionWith(charwise && !Vim.IsVisual(vim.Mode) && key is not (VimKeys.Escape or "v" or "y" or "Y" or ":") ? [CharwiseChange] : []);
            if (result.Replay is { } replay)
            {
                // What the key did lands before the keys it presses, as the editor follows a result before replaying.
                (text, carets) = Applied(result, text, carets, view, was, vim.Mode);
                (text, carets) = Played(vim, text, carets, replay, result.Played, view, seen);
                continue;
            }
            if (result.Request is { Kind: VimRequestKind.Commands, Path: { } line })
            {
                foreach (string command in Vim.Bars(line))
                {
                    VimResult ran = vim.RunCommand(command, text, carets, view);
                    seen.UnionWith(ran.Action is not null || ran.Request is not null ? [Asked] : []);
                    if (ran.Replay is { } keysOf)
                    {
                        (text, carets) = Played(vim, text, carets, keysOf, ran.Played, view, seen);
                    }
                    (text, carets) = Applied(ran, text, carets, view);
                    carets = Vim.Settled(text, carets, view.KeepsFinalLineBreak);
                    if (ran.MessageIsError)
                    {
                        break;
                    }
                }
                continue;
            }
            if (!result.Taken && result.Edits is { Count: > 0 })
            {
                // What Vim mode did before the keymap takes the key (an indent a move left taken back) lands first, as the editor applies it.
                (text, carets) = Applied(result, text, carets, view, was, vim.Mode);
                result = result with { Edits = null, Selections = null };
            }
            bool typing = vim.Mode is VimMode.Insert or VimMode.Replace;
            if (!result.Taken && key is VimKeys.Left or VimKeys.Right)
            {
                // The keymap's Left and Right, which Vim mode leaves: a character either way, as the editor's, over a line's end but in insert and replace mode.
                bool forward = key == VimKeys.Right;
                if (typing && carets.Items.All(c => c.IsEmpty && Vim.StaysInLine(text, c.Caret, forward)))
                {
                    // Where every caret stands at its line's edge nothing moves, and no step of undo begins.
                    continue;
                }
                view.BreakUndo();
                carets = carets.With(c => Selection.At(typing && Vim.StaysInLine(text, c.Caret, forward) ? c.Caret
                    : forward ? TextNavigation.NextGrapheme(text, c.Caret) : TextNavigation.PreviousGrapheme(text, c.Caret)));
                carets = vim.Mode == VimMode.Normal ? Vim.Settled(text, carets, view.KeepsFinalLineBreak) : carets;
                continue;
            }
            if (!result.Taken && typing && key is VimKeys.Home or VimKeys.End)
            {
                // The keymap's Home and End in insert and replace mode: the line's start and end, each a step of undo apart, as the editor's.
                view.BreakUndo();
                carets = carets.With(c => Selection.At(key == VimKeys.Home ? text.GetLineStart(text.GetLineFromOffset(c.Caret)) : TextNavigation.LineEnd(text, c.Caret)));
                continue;
            }
            if (!result.Taken && typing && key is VimKeys.Up or VimKeys.Down)
            {
                // The keymap's Up and Down in insert and replace mode, as the editor's: a line either way at the column aimed for, kept to the text's lines.
                int step = key == VimKeys.Up ? -1 : 1;
                if (carets.Items.All(c => StaysOnLine(text, c.Caret, step, view.KeepsFinalLineBreak)))
                {
                    continue;
                }
                view.BreakUndo();
                carets = carets.With(c => StaysOnLine(text, c.Caret, step, view.KeepsFinalLineBreak) ? c : Vertically(text, c, step, view.Indent.TabWidth));
                continue;
            }
            // The keymap's other keys a mapping or macro may press are the window's to do.
            seen.UnionWith(!result.Taken && (key is VimKeys.Up or VimKeys.Down or VimKeys.Home or VimKeys.End or VimKeys.PageUp or VimKeys.PageDown or VimKeys.ShiftTab
                or VimKeys.Delete || VimKeys.Functions.Contains(key)) ? [Asked] : []);
            if (!result.Taken && vim.Mode == VimMode.Insert)
            {
                EditPlan? typed = key switch
                {
                    VimKeys.Enter => TextEditing.NewLine(text, carets, "\n", view.Indent),
                    VimKeys.Backspace => TextEditing.Backspace(text, carets, view.Indent),
                    _ => TextEditing.Insert(text, carets, key),
                };
                if (typed is not null)
                {
                    if (key == VimKeys.Backspace)
                    {
                        // The editor tells Vim mode what its Backspace took.
                        view.Backspaced(typed.Edits);
                    }
                    SelectionSet typedFrom = carets;
                    (text, carets) = (text.Apply(typed.Edits), typed.Selections);
                    view.Follow(typed.Edits, text, EditKind.Joined, typedFrom, carets);
                }
                continue;
            }
            (text, carets) = Applied(result, text, carets, view, was, vim.Mode);
            for (int done = 0; result.Action is EditorActions.Undo or EditorActions.Redo && done < result.Repeat; done++)
            {
                // The host's undo and redo, as an editor's, which puts back the carets the step began from.
                if ((result.Action == EditorActions.Undo ? view.Undo(carets.Primary.Caret, vim) : view.Redo(carets.Primary.Caret, vim)) is not { } undone)
                {
                    break;
                }
                (text, carets) = (undone.Text, undone.Carets);
            }
            if (result.Request is { Kind: VimRequestKind.Reformat } layout)
            {
                if (late)
                {
                    laying = (layout, pressed);
                }
                else
                {
                    (text, carets) = LaidOut(vim, text, carets, layout, view);
                }
            }
            if (vim.Mode == VimMode.Normal)
            {
                carets = Vim.Settled(text, carets, view.KeepsFinalLineBreak);
            }
        }
        if (laying is { } left)
        {
            (text, carets) = LaidOut(vim, text, carets, left.Layout, view);
        }
        Observe(text, seen);
        return (text, carets);
    }

    /// <summary>Whether insert and replace mode's Up (<paramref name="step"/> -1) or Down leaves a caret on its line, the
    /// text's first or the last Vim's text holds, as the editor keeps them there.</summary>
    private static bool StaysOnLine(TextSnapshot text, int caret, int step, bool breakEnds)
    {
        int line = text.GetLineFromOffset(caret) + step;
        return line < 0 || line >= text.LineCount || Vim.PastLastLine(text, line, breakEnds);
    }

    /// <summary>A caret a line up or down at the column its run of vertical moves aims for (kept as its preferred x), or
    /// the line's end where the line is shorter, as the editor's Up and Down go over text of one width a character.</summary>
    private static Selection Vertically(TextSnapshot text, Selection caret, int step, int tabWidth)
    {
        int column = double.IsNaN(caret.PreferredX) ? TextNavigation.VisualColumn(text, caret.Caret, tabWidth) : (int)caret.PreferredX;
        LineSpan line = text.GetLine(text.GetLineFromOffset(caret.Caret) + step);
        int at = line.End;
        for (int p = line.Start, cells = 0; p < line.End; p = TextNavigation.NextGrapheme(text, p))
        {
            if (cells >= column)
            {
                at = p;
                break;
            }
            cells = TextNavigation.ColumnAfter(text, p, TextNavigation.NextGrapheme(text, p), cells, tabWidth);
        }
        return Selection.At(at) with { PreferredX = column };
    }

    /// <summary>Keys a result presses (a macro's, :normal's, a mapping's) driven as the editor presses them, as played, not
    /// typed: what the first <paramref name="played"/> change one step of undo as the editor joins them, where they leave an
    /// insert session open once it ends (<see cref="PlayedOpen"/>), the rest each their own.</summary>
    private static (TextSnapshot Text, SelectionSet Carets) Played(Vim vim, TextSnapshot text, SelectionSet carets, IReadOnlyList<string> keys, int played,
        VimTextView view, HashSet<string> seen)
    {
        bool playing = vim.Playing;
        vim.Playing = true;
        try
        {
            long place = view.UndoPlace;
            (text, carets) = Drive(vim, text, carets, keys.Take(played), view, seen);
            if (played > 0 && vim.Mode is VimMode.Insert or VimMode.Replace)
            {
                PlayedOpen.AddOrUpdate(view, new StrongBox<long>(PlayedOpen.TryGetValue(view, out StrongBox<long>? open) ? Math.Min(open.Value, place) : place));
            }
            else if (played > 0)
            {
                view.JoinUndoSince(place);
            }
            return Drive(vim, text, carets, keys.Skip(played), view, seen);
        }
        finally
        {
            vim.Playing = playing;
        }
    }

    /// <summary>Where the history stood as played keys began that left an insert session open, by the view they played in:
    /// what they changed joins one step with what the session types as it ends (<see cref="Applied"/>).</summary>
    private static readonly ConditionalWeakTable<VimTextView, StrongBox<long>> PlayedOpen = new();

    /// <summary>A key that asked the host for what only a window does.</summary>
    private const string Asked = "asked the host";

    /// <summary>What Passenger's side came through that <see cref="Kept"/> may name: two lines in a row that each hold one
    /// sentence's end mark or closer alone, a control character, a tab, a line opening with a form feed alone or before a
    /// blank or an end mark, a text of end marks, closers and white alone, a line of blanks opening the text or a paragraph,
    /// a word of end marks and closers alone.</summary>
    private static void Observe(TextSnapshot text, HashSet<string> seen)
    {
        seen.UnionWith(Enumerable.Range(1, Math.Max(0, text.LineCount - 1)).Any(line => LoneMark(text, line - 1) && LoneMark(text, line)) ? [LoneMarks] : []);
        string all = text.ToString();
        seen.UnionWith(all.Any(c => ControlCharacters.MarkOf(c) is not null) ? [HoldsControl] : []);
        seen.UnionWith(all.Contains('\t', StringComparison.Ordinal) ? [HoldsTab] : []);
        seen.UnionWith(Enumerable.Range(0, text.LineCount).Any(line => text.GetLine(line) is { Length: > 0 } feed && text[feed.Start] == '\f'
            && (feed.Length == 1 || text[feed.Start + 1] is ' ' or '\t' or '.' or '!' or '?')) ? [FormFeedAlone] : []);
        seen.UnionWith(all.Any(c => c != '\n') && all.All(c => EndMark(c) || c is ' ' or '\t' or '\n') ? [MarksAlone] : []);
        seen.UnionWith(all.Split([' ', '\t', '\n']).Any(word => word.Length > 0 && word.All(EndMark)) ? [MarkWord] : []);
        seen.UnionWith(Enumerable.Range(0, text.LineCount).Any(line => text.GetLine(line) is { Length: > 0 } blanks && TextNavigation.IndentEnd(text, blanks) == blanks.End
            && (line == 0 || text.GetLine(line - 1).Length == 0)) ? [BlankOpening] : []);
    }

    /// <summary>Whether a macro line stands within a line of a stretch.</summary>
    private static bool NearMacro(TextSnapshot text, Selection stretch)
    {
        int first = text.GetLineFromOffset(Math.Min(stretch.Anchor, stretch.Caret));
        int last = text.GetLineFromOffset(Math.Max(stretch.Anchor, stretch.Caret));
        return Enumerable.Range(Math.Max(0, first - 1), Math.Min(text.LineCount - 1, last + 1) - Math.Max(0, first - 1) + 1).Any(line => VimMotions.MacroLine(text, line));
    }

    private static bool LoneMark(TextSnapshot text, int line) => text.GetLine(line) is { Length: 1 } span && EndMark(text[span.Start]);

    /// <summary>Whether a character ends a sentence or closes one, as the cases' texts write them.</summary>
    private static bool EndMark(char c) => c is '.' or '!' or '?' or ')' or ']' or '"' or '\'';

    /// <summary>What Vim mode did applied to the text, its marks carried through the edits as an editor's anchors are and
    /// its steps of undo kept as an editor keeps them: apart where the mode changes (<paramref name="was"/> to
    /// <paramref name="now"/>), a normal-mode command's several edits joined into one as insert mode's are, a change of
    /// nothing a step all the same, played keys' changes joined with the insert session they left open as it ends.</summary>
    private static (TextSnapshot, SelectionSet) Applied(VimResult result, TextSnapshot text, SelectionSet carets, VimTextView view,
        VimMode was = VimMode.Normal, VimMode now = VimMode.Normal)
    {
        bool typing = was is VimMode.Insert or VimMode.Replace;
        bool entering = !typing && now is VimMode.Insert or VimMode.Replace && !result.ResumesInsert;
        bool oneStep = !entering && !typing && result.Edits is { Count: > 1 };
        long place = view.UndoPlace;
        if (entering || oneStep)
        {
            view.BreakUndo();
        }
        // Undo puts back carets at a visual stretch's start, as the editor's does.
        SelectionSet from = Vim.IsVisual(was) && result.Edits is { Count: > 0 } ? carets.With(c => Selection.At(c.Start)) : carets;
        SelectionSet began = from;
        foreach (EditPlan edit in result.Edits ?? [])
        {
            long last = view.UndoPlace;
            (text, carets) = (text.Apply(edit.Edits), edit.Selections);
            view.Follow(edit, text, now == VimMode.Insert ? EditKind.Joined : edit.Kind, from);
            from = carets;
            if (result.Amends && ReferenceEquals(edit, result.Edits![0]))
            {
                // It joins the step the text's last change went into, as the editor joins it.
                view.JoinUndoSince(last - 1);
            }
        }
        if (oneStep)
        {
            view.JoinUndoSince(place);
        }
        if (result.TakesStep && result.ChangesNothing)
        {
            view.Unchanged(now == VimMode.Insert ? EditKind.Joined : EditKind.Other, began, carets);
        }
        if (typing && now is not (VimMode.Insert or VimMode.Replace) && PlayedOpen.TryGetValue(view, out StrongBox<long>? open))
        {
            PlayedOpen.Remove(view);
            view.JoinUndoSince(open.Value);
        }
        if (oneStep || (!entering && now != was))
        {
            view.BreakUndo();
        }
        return result.Edits is not { Count: > 0 } && result.Selections is { } moved ? (text, moved) : (text, carets);
    }

    /// <summary>The lines = asked laid out by the host, which here stands in for the language's Reformat Code by laying each
    /// line flush, as Vim's C-indenting lays out statements below a flush line; each caret on its line at the column = kept
    /// for it, as the window places it. A layout that changes nothing is a step of undo of nothing, as the window takes
    /// one; the step told to Vim mode, as the window tells it.</summary>
    private static (TextSnapshot, SelectionSet) LaidOut(Vim vim, TextSnapshot text, SelectionSet carets, VimRequest layout, VimTextView view)
    {
        (TextSnapshot after, SelectionSet placed) = LaidOut(text, carets, layout.Lines, view);
        vim.LaidOut(layout, view.UndoStep);
        List<Selection> kept = [.. placed.Items.Select((c, i) => i < layout.Columns.Count
            ? Selection.At(Vim.AtColumn(after, after.GetLineFromOffset(c.Caret), layout.Columns[i], view.Indent.TabWidth, view.KeepsFinalLineBreak)) : c)];
        return (after, SelectionSet.Create(kept, placed.PrimaryIndex));
    }

    private static (TextSnapshot, SelectionSet) LaidOut(TextSnapshot text, SelectionSet carets, IReadOnlyList<(int First, int Last)> lines, VimTextView view)
    {
        List<TextEdit> flush = [];
        foreach ((int first, int last) in lines)
        {
            for (int number = first; number <= Math.Min(last, text.LineCount - 1); number++)
            {
                LineSpan line = text.GetLine(number);
                if (TextNavigation.IndentEnd(text, line) is int end && end > line.Start)
                {
                    flush.Add(new TextEdit(line.Start, end - line.Start, string.Empty));
                }
            }
        }
        if (flush.Count == 0)
        {
            view.Unchanged(EditKind.Other, carets, carets);
            return (text, carets);
        }
        TextSnapshot after = view.Change(text, flush);
        return (after, carets.With(c => Selection.At(TextNavigation.IndentEnd(after, after.GetLine(after.GetLineFromOffset(TextEditing.MapOffset(c.Caret, flush, false)))))));
    }

    /// <summary>The smallest case that still differs, found by taking out a command, a line or a character, or a count,
    /// while the case still differs; each round's tries through one Vim, the one taken differing in a Vim of its own too.</summary>
    private static async Task<(VimCase Case, string Differs)> ShrinkAsync(string vim, string folder, VimCase start)
    {
        VimCase best = start;
        string differs = await DiffersAsync(vim, folder, [start]) is [{ } first] ? first : "differs";
        for (int round = 0; round < 200; round++)
        {
            List<VimCase> tries = [.. Smaller(best)];
            IReadOnlyList<string?> found = await DiffersAsync(vim, folder, tries);
            (VimCase Case, string Differs)? taken = null;
            for (int at = 0; at < tries.Count && taken is null; at++)
            {
                // What an earlier try left in Vim may make one differ there alone, so it is taken only where it differs by itself.
                if (found[at] is not null && (await DiffersAsync(vim, folder, [tries[at]]))[0] is { } alone)
                {
                    taken = (tries[at], alone);
                }
            }
            if (taken is not { } smaller)
            {
                break;
            }
            (best, differs) = smaller;
        }
        return (best, differs);
    }

    private static async Task<IReadOnlyList<string?>> DiffersAsync(string vim, string folder, IReadOnlyList<VimCase> cases)
    {
        if (cases.Count == 0)
        {
            return [];
        }
        IReadOnlyList<VimEnd> vims = await RunVimAsync(vim, folder, cases);
        return [.. cases.Select((c, i) => RunPassenger(c) is { } passenger ? Differs(c, vims[i], passenger) : null)];
    }

    /// <summary>The cases one step smaller than <paramref name="from"/>.</summary>
    private static IEnumerable<VimCase> Smaller(VimCase bigger)
    {
        for (int i = 0; i < bigger.Commands.Count && bigger.Commands.Count > 1; i++)
        {
            yield return bigger with { Commands = [.. bigger.Commands.Where((_, j) => j != i)] };
        }
        for (int i = 0; i < bigger.Commands.Count; i++)
        {
            IReadOnlyList<string> keys = bigger.Commands[i].Keys;
            for (int k = 0; k < keys.Count; k++)
            {
                if (keys[k] is [>= '2' and <= '9'])
                {
                    yield return bigger with { Commands = [.. bigger.Commands.Select((c, j) => j != i ? c : c with { Keys = [.. keys.Where((_, m) => m != k)] })] };
                }
            }
        }
        for (int i = 0; i < bigger.Lines.Count && bigger.Lines.Count > 1; i++)
        {
            if (i + 1 != bigger.Line)
            {
                yield return bigger with { Lines = [.. bigger.Lines.Where((_, j) => j != i)], Line = i + 1 < bigger.Line ? bigger.Line - 1 : bigger.Line };
            }
        }
        for (int i = 0; i < bigger.Lines.Count; i++)
        {
            for (int c = 0; c < bigger.Lines[i].Length; c++)
            {
                if (i + 1 == bigger.Line && c + 1 == bigger.Column && bigger.Lines[i].Length > 1)
                {
                    continue;
                }
                int column = i + 1 == bigger.Line && c + 1 < bigger.Column ? bigger.Column - 1 : bigger.Column;
                string[] lines = [.. bigger.Lines];
                lines[i] = lines[i].Remove(c, 1);
                yield return bigger with { Lines = lines, Column = i + 1 == bigger.Line ? Math.Max(1, Math.Min(column, Math.Max(1, lines[i].Length))) : bigger.Column };
            }
        }
    }
}
