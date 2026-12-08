using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.UnitTests.Languages;

/// <summary>A C# function's cognitive complexity read from its parse as the white paper counts it, each line's increments
/// summed where they stand; read beside the parse before, it is what the parse read alone gives, at the cost of the member
/// typed in.</summary>
public sealed class CognitiveComplexityTests
{
    /// <summary>A function's score reads as the white paper's rules count it.</summary>
    [Fact]
    public void A_functions_cognitive_complexity_counts_as_the_white_paper_counts_it() => Cases.All(
        (nameof(Branches_nesting_and_logical_runs_are_summed_on_their_source_lines), Branches_nesting_and_logical_runs_are_summed_on_their_source_lines),
        (nameof(Every_function_on_shared_lines_keeps_its_own_score), Every_function_on_shared_lines_keeps_its_own_score),
        (nameof(Logical_runs_follow_source_order_across_parentheses_and_reset_at_negation), Logical_runs_follow_source_order_across_parentheses_and_reset_at_negation),
        (nameof(A_parse_read_beside_the_one_before_gives_what_it_gives_read_alone), A_parse_read_beside_the_one_before_gives_what_it_gives_read_alone),
        (nameof(A_key_in_one_method_of_five_hundred_scores_that_method_never_the_file), A_key_in_one_method_of_five_hundred_scores_that_method_never_the_file));

    private void Branches_nesting_and_logical_runs_are_summed_on_their_source_lines()
    {
        FunctionComplexity function = Assert.Single(Read("""
            class Meter
            {
                int Read(bool a, bool b, bool c)
                {
                    if (a && b && c || a)
                    {
                        for (; a;)
                        {
                            if (b) goto Stop;
                        }
                    }
                    else if (b)
                    {
                        return c ? 1 : 0;
                    }
                    else
                    {
                        while (b) break;
                    }
                    Stop:
                    return Read(a, b, c) + this.Read(a, b, c);
                }
            }
            """));

        Assert.Equal(19, function.Score);
        Assert.Equal([(5, 3), (7, 2), (9, 7), (12, 1), (14, 2), (16, 1), (18, 2), (21, 1)],
            function.Lines.Select(line => (line.Line + 1, line.Points)));
    }

    private void Every_function_on_shared_lines_keeps_its_own_score()
    {
        IReadOnlyList<FunctionComplexity> functions = Read("""
            class Meter
            {
                public Meter() { } public Meter(bool a) : this(a ? 1 : 0) { }
                private Meter(int value) { }
                int Read(bool a)
                {
                    int Local() => a ? 1 : 0;
                    static int Other(bool b) => b ? 1 : 0;
                    System.Func<int> read = () => a ? 1 : 0;
                    return Local() + Other(a) + read();
                }
                int Value { get => 0; set { if (value > 0) { } } }
            }
            """);

        Assert.Equal([("Meter", 0), ("Meter", 1), ("Meter", 0), ("Read", 4), ("Local", 1), ("Other", 1), ("lambda", 1),
            ("get", 0), ("set", 1)], functions.Select(function => (function.Name, function.Score)));
        Assert.Equal(functions[0].RowOffset, functions[1].RowOffset);
        Assert.Equal([(7, 2), (9, 2)], functions[3].Lines.Select(line => (line.Line + 1, line.Points)));
    }

    private void Logical_runs_follow_source_order_across_parentheses_and_reset_at_negation()
    {
        FunctionComplexity function = Assert.Single(Read("""
            class Meter
            {
                bool Matches(bool a, bool b, bool c) =>
                    a &&
                    (b && c) ||
                    !(a && b) ||
                    a &&
                    b;
            }
            """));

        Assert.Equal(4, function.Score);
        Assert.Equal([(4, 1), (5, 1), (6, 1), (7, 1)], function.Lines.Select(line => (line.Line + 1, line.Points)));
    }

    /// <summary>Seeded random edits to a file of types, members (async ones, which the parser takes from no tree before),
    /// lambdas and local functions (words, branches, braces and line breaks typed in, stretches deleted, some on a function's
    /// own row), each parsed incrementally and read beside the read before it: the functions, their places and their lines
    /// are those of the same parse read alone.</summary>
    private void A_parse_read_beside_the_one_before_gives_what_it_gives_read_alone()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string[] typed = ["a", " ", "\n", "\n    ", "if (a) { }", " && b", "{", "}", ";", "x => x ? 1 : 0", "int Local() => a ? 1 : 0;", "// note\n", "void Added() { while (a) { } }\n", "(", ")"];
        foreach (int seed in (int[])[2807, 5, 71])
        {
            Random random = new(seed);
            string code = string.Concat(Enumerable.Range(0, 6).Select(type => $"namespace N{type % 2}\n{{\n    class C{type}(bool p) : B(() => p ? 1 : 0)\n    {{\n"
                + string.Concat(Enumerable.Range(0, 8).Select(member => member % 4 == 3
                    ? $"        int P{member} {{ get => a ? 1 : 0; set {{ if (value > 0) {{ }} }} }} int Q{member} => a && b ? 1 : 0;\n"
                    : $"        {(member % 4 == 1 ? "async System.Threading.Tasks.Task<int>" : "int")} M{member}(bool a, bool b)\n        {{\n            System.Func<int, int> f = x => x > 0 && a ? x : 0;\n"
                        + $"            if (a || b)\n            {{\n                return {(member % 4 == 1 ? "await " : string.Empty)}M{member}(b, a);\n            }}\n            return f(1);\n        }}\n\n"))
                + "    }\n}\n"));
            SyntaxTree tree = CSharpSyntaxTree.ParseText(code, cancellationToken: cancel);
            TextSnapshot text = TextSnapshot.From(code);
            FileComplexity beside = CognitiveComplexity.Of(new ParsedText(tree, text), null, cancel);
            for (int step = 0; step < 150; step++)
            {
                int at = random.Next(text.Length + 1);
                int taken = random.Next(4) == 0 ? Math.Min(random.Next(1, 30), text.Length - at) : 0;
                string put = taken > 0 && random.Next(2) == 0 ? string.Empty : typed[random.Next(typed.Length)];
                tree = tree.WithChangedText(tree.GetText(cancel).WithChanges(new TextChange(new TextSpan(at, taken), put)));
                text = text.Replace(at, taken, put);
                ParsedText parsed = new(tree, text);
                beside = CognitiveComplexity.Of(parsed, beside, cancel);
                string[] alone = [.. CognitiveComplexity.Of(parsed, cancel).Select(Said)];
                string[] found = [.. beside.Functions.Select(Said)];
                int differs = Enumerable.Range(0, Math.Max(alone.Length, found.Length)).FirstOrDefault(i => i >= alone.Length || i >= found.Length || alone[i] != found[i], -1);
                Assert.True(differs < 0, $"After step {step} (seed {seed}), '{put.Replace("\n", "\\n", StringComparison.Ordinal)}' put for {taken} at {at}, the parse read beside the one before gave "
                    + $"{(differs >= 0 && differs < found.Length ? found[differs] : "nothing")} as function {differs} of {found.Length}, read alone "
                    + $"{(differs >= 0 && differs < alone.Length ? alone[differs] : "nothing")} of {alone.Length}: a signpost would say another score or stand on another row");
            }
        }

        static string Said(FunctionComplexity function) =>
            $"{function.Name} at {function.Offset} row {function.RowOffset} scoring {function.Score} on {string.Join(' ', function.Lines.Select(line => $"{line.Line}+{line.Points}"))}";
    }

    /// <summary>A digit typed in one method of a class of five hundred, every other one async, parsed incrementally and read
    /// beside the read before it, scores that method and its lambda alone and allocates a small part of what reading the
    /// parse alone does: the tree's nodes are made only where the text changed, though the parser made each async method anew.</summary>
    private void A_key_in_one_method_of_five_hundred_scores_that_method_never_the_file()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string code = "class Many\n{\n" + string.Concat(Enumerable.Range(0, 500).Select(i =>
            $"    {(i % 2 == 1 ? "async System.Threading.Tasks.Task<int>" : "int")} M{i}(bool a, bool b)\n    {{\n        System.Func<int, int> f = x => x > 0 && a ? x : 0;\n        if (a || b)\n        {{\n"
            + $"            return f({i});\n        }}\n        {(i % 2 == 1 ? "await System.Threading.Tasks.Task.Yield();\n        " : string.Empty)}return 0;\n    }}\n\n")) + "}\n";
        SyntaxTree tree = CSharpSyntaxTree.ParseText(code, cancellationToken: cancel);
        TextSnapshot text = TextSnapshot.From(code);
        FileComplexity before = CognitiveComplexity.Of(new ParsedText(tree, text), null, cancel);
        int at = code.IndexOf("return f(250)", StringComparison.Ordinal) + "return f(".Length;
        long alone = 0;
        long beside = 0;
        for (int key = 0; key < 3; key++)
        {
            tree = tree.WithChangedText(tree.GetText(cancel).WithChanges(new TextChange(new TextSpan(at, 0), "1")));
            text = text.Replace(at, 0, "1");
            ParsedText parsed = new(tree, text);
            _ = parsed.Root;
            long start = GC.GetAllocatedBytesForCurrentThread();
            FileComplexity read = CognitiveComplexity.Of(parsed, before, cancel);
            beside = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.Equal(1000, read.Functions.Count);
            Assert.True(read.Scored == 2, $"A key in one method of 500 scored {read.Scored} functions again, where the method and its lambda alone changed");
            before = read;
            ParsedText again = new(CSharpSyntaxTree.ParseText(tree.GetText(cancel), cancellationToken: cancel), text);
            _ = again.Root;
            start = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(1000, CognitiveComplexity.Of(again, cancel).Count);
            alone = GC.GetAllocatedBytesForCurrentThread() - start;
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"A key in one method of 500 allocated {beside:N0} bytes read beside the read before it, {alone:N0} read alone");
        Assert.True(beside * 10 < alone,
            $"A key in one method of 500, read beside the read before it, allocated {beside / 1024} KB against {alone / 1024} KB for the file read alone: each pause in typing walked the whole file's tree");
    }

    private static IReadOnlyList<FunctionComplexity> Read(string code)
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        return CognitiveComplexity.Of(new ParsedText(CSharpSyntaxTree.ParseText(code, cancellationToken: cancel), TextSnapshot.From(code)), cancel);
    }
}
