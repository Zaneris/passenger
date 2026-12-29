using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>The debugger's code says each of its own rows by one name and takes each failure of the runtime's interfaces
/// one way: no string outside <see cref="DapRows"/> is one of its rows' names (the words naming a group row say its name),
/// no catch lists the runtime's failures by hand rather than through Failures.OfRuntime, a frame's locals are read in one
/// place, and the runtime's interface pointers are wrapped one way. Its tests say where their processes stood only once
/// they failed.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class DebuggerRulesTests
{
    [Fact]
    public void A_row_the_debugger_adds_is_named_only_in_DapRows()
    {
        HashSet<string> names = [.. typeof(DapRows).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string)).Select(field => (string)field.GetRawConstantValue()!)];
        List<string> found = Written(["src"], "src/Passenger.Dap/DapNames.cs", node => node switch
        {
            LiteralExpressionSyntax plain when plain.IsKind(SyntaxKind.StringLiteralExpression) && names.Contains(plain.Token.ValueText) && !XmlName(plain) && !LanguagesName(plain) && !PagesName(plain) => plain.Token.ValueText,
            // A name numbered after its row's ($ReturnValue1 on), made by a hole after the name.
            InterpolatedStringExpressionSyntax { Contents: [InterpolatedStringTextSyntax text, InterpolationSyntax, ..] } when names.Contains(text.TextToken.ValueText) =>
                text.TextToken.ValueText + "{}",
            _ => null,
        });
        Assert.True(found.Count == 0, $"{found.Count} strings write a row's name outside DapRows, so the debugger and the window can come to name one "
            + $"row two ways and the window no longer tells it apart (Set Value offered on Raw View, the exception or a value returned not marked "
            + $"as one): name each through DapRows:\n{string.Join("\n", found)}");
        // A group row is named in the debugger's words, whose English is the name the window tells it apart by.
        (string Name, Words Said)[] grouping = [(DapRows.RawView, DebuggerWords.RawViewRow), (DapRows.StaticMembers, DebuggerWords.StaticMembersRow),
            (DapRows.Results, DebuggerWords.ResultsRow), (DapRows.QuerySql, DebuggerWords.QuerySqlRow)];
        Assert.True(grouping.All(row => row.Said.English == row.Name), "The debugger's words for its group rows say "
            + $"{string.Join(", ", grouping.Where(row => row.Said.English != row.Name).Select(row => $"{row.Said.English} for {row.Name}"))} in English, "
            + "so the window no longer tells those rows apart: say each row's name");

        // A language's name as its entry declares it (Language.Sql's "SQL"), the language's own word, never a row's.
        static bool LanguagesName(LiteralExpressionSyntax literal) => literal.Parent is ArgumentSyntax { NameColon: null, Parent: ArgumentListSyntax list } argument
            && list.Arguments.IndexOf(argument) == 1
            && list.Parent is ImplicitObjectCreationExpressionSyntax { Parent: EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Type: IdentifierNameSyntax { Identifier.ValueText: "Language" } } } } }
            && literal.Ancestors().OfType<ClassDeclarationSyntax>().Any(type => type.Identifier.ValueText == "Language");

        // A Settings page's name as the dialog declares it (SqlCodeStylePage's "SQL"), the page's own word, never a row's.
        static bool PagesName(LiteralExpressionSyntax literal) => literal.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Parent: FieldDeclarationSyntax field } } }
            && field.Modifiers.Any(SyntaxKind.ConstKeyword) && field.Parent is ClassDeclarationSyntax { Identifier.ValueText: "SettingsDialog" };

        // An element's or attribute's name in an XML namespace (ns + "Results"), another format's word, never a row's.
        static bool XmlName(LiteralExpressionSyntax literal) => literal.Parent is BinaryExpressionSyntax join && join.IsKind(SyntaxKind.AddExpression) && join.Right == literal
            && join.Left switch
            {
                IdentifierNameSyntax space => literal.SyntaxTree.GetRoot().DescendantNodes().OfType<VariableDeclarationSyntax>().Any(declared =>
                    declared.Type is IdentifierNameSyntax { Identifier.ValueText: "XNamespace" } && declared.Variables.Any(named => named.Identifier.ValueText == space.Identifier.ValueText)),
                MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "XNamespace" } } => true,
                _ => false,
            };
    }

    /// <summary>Every interface of the runtime's debugger declares its marshalling through InterfacePointers, and the engine
    /// wraps a pointer through no other marshaller or ComWrappers: one native object is one wrapper however it was reached,
    /// and every wrapper's casts look its interfaces up where InterfaceWrappers keeps them.</summary>
    [Fact]
    public void An_interface_pointer_of_the_runtimes_debugger_is_wrapped_only_through_InterfaceWrappers()
    {
        List<string> unmarshalled = Written(["src", "Passenger.Debugger.Interop"], "src/Passenger.Debugger.Interop/InterfaceWrappers.cs", node =>
            node is InterfaceDeclarationSyntax declared && declared.AttributeLists.SelectMany(list => list.Attributes) is var attributes
                && attributes.Any(attribute => attribute.Name.ToString() == "GeneratedComInterface")
                && !attributes.Any(attribute => attribute.Name.ToString() == "NativeMarshalling"
                    && attribute.ArgumentList?.Arguments.FirstOrDefault()?.Expression.ToString() == $"typeof(InterfacePointers<{declared.Identifier.ValueText}>)")
                ? declared.Identifier.ValueText
                : null);
        List<string> found = [.. Written(["src"], "src/Passenger.Debugger.Interop/InterfaceWrappers.cs", node => node switch
        {
            GenericNameSyntax { Identifier.ValueText: "ComInterfaceMarshaller" or "UniqueComInterfaceMarshaller" } named => named.ToString(),
            IdentifierNameSyntax { Identifier.ValueText: "StrategyBasedComWrappers" } named => named.ToString(),
            _ => null,
        }).Where(place => place.StartsWith("src/Passenger.Debug", StringComparison.Ordinal))];
        Assert.True(unmarshalled.Count == 0 && found.Count == 0, $"{unmarshalled.Count} interfaces declare no marshalling through InterfacePointers of their own "
            + $"({string.Join("; ", unmarshalled)}) and {found.Count} places wrap pointers otherwise, so the runtime's own strategy reads an interface's "
            + $"attributes again for every value read and one object can be two wrappers, which a module's lookup takes for two modules:\n{string.Join("\n", found)}");
    }

    [Fact]
    public void A_catch_around_the_runtime_takes_all_its_failures_through_Failures_OfRuntime()
    {
        List<string> found = Written(["src", "Passenger.Debugger"], "src/Passenger.Debugger/Failures.cs", node =>
            node is CatchFilterClauseSyntax filter && !filter.FilterExpression.DescendantNodes().OfType<IdentifierNameSyntax>().Any(name => name.Identifier.ValueText == "HResult")
                && filter.FilterExpression.DescendantNodesAndSelf().Any(test => test is TypeSyntax type && type.ToString().EndsWith("COMException", StringComparison.Ordinal))
                ? filter.ToString()
                : null);
        Assert.True(found.Count == 0, $"{found.Count} catches list the runtime's failures by hand, so the ones they leave out (an E_INVALIDARG's "
            + $"ArgumentException, an E_NOTIMPL's NotImplementedException) escape the read they guard and fail the request around it: take them "
            + $"through Failures.OfRuntime:\n{string.Join("\n", found)}");
    }

    /// <summary>Every read of a frame's locals, all at once or one by its slot, goes through ManagedDebugger's LocalsOf, LocalOf
    /// and TryLocalOf, which read a frame running code an update changed as that code keeps them: read from the IL of each
    /// assembly src builds, which names the type each call's member is on, as the source alone does not.</summary>
    [Fact]
    public void A_frames_locals_are_read_only_through_LocalsOf_LocalOf_and_TryLocalOf()
    {
        string[] through = ["LocalsOf", "LocalOf", "TryLocalOf"];
        List<string> found = [];
        List<string> read = [];
        foreach ((string project, string assembly) in SrcAssemblies.Built().Where(built => built.Project != "Passenger.Debugger.Interop"))
        {
            read.Add(project);
            using PEReader pe = new(File.OpenRead(assembly));
            MetadataReader metadata = pe.GetMetadataReader();
            foreach (TypeDefinitionHandle typeHandle in metadata.TypeDefinitions)
            {
                TypeDefinition type = metadata.GetTypeDefinition(typeHandle);
                foreach (MethodDefinition method in type.GetMethods().Select(metadata.GetMethodDefinition).Where(m => m.RelativeVirtualAddress != 0))
                {
                    string name = metadata.GetString(method.Name);
                    // One of the three, or a lambda or local function written in one.
                    if (through.Any(own => (name == own && metadata.GetString(type.Name) == "ManagedDebugger") || name.StartsWith($"<{own}>", StringComparison.Ordinal)))
                    {
                        continue;
                    }
                    BlobReader il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();
                    while (il.RemainingBytes > 0)
                    {
                        int code = il.ReadByte();
                        code = code == 0xFE ? 0xFE00 | il.ReadByte() : code;
                        if (code is not (0x28 or 0x6F or 0xFE06 or 0xFE07))
                        {
                            // Its size first: a switch's is read past the count of its targets.
                            int operand = DroppedTasks.OperandSize(ref il, code);
                            il.Offset += operand;
                        }
                        else if (ReadsALocal(metadata, MetadataTokens.EntityHandle(il.ReadInt32())) is { } reads)
                        {
                            found.Add($"{project}: {metadata.GetString(type.Name)}.{name} calls {reads}");
                        }
                    }
                }
            }
        }
        Assert.Contains("Passenger.Debugger", read);
        Assert.True(found.Count == 0, $"{Plural.Of(found.Count, "method")} {Plural.Agreeing(found.Count, "reads", "read")} a frame's locals from the runtime itself, which lays "
            + $"out a frame its interpreter runs in code an update changed by the build's code, so those locals come back not read or wrong: read them through "
            + $"ManagedDebugger's LocalsOf, LocalOf or TryLocalOf:\n{string.Join("\n", found)}");

        // A member of an IL frame's interface, or of the extensions over it, that reads its locals.
        static string? ReadsALocal(MetadataReader metadata, EntityHandle called)
        {
            (StringHandle member, EntityHandle owner) = called.Kind switch
            {
                HandleKind.MemberReference => (metadata.GetMemberReference((MemberReferenceHandle)called).Name, metadata.GetMemberReference((MemberReferenceHandle)called).Parent),
                HandleKind.MethodDefinition => (metadata.GetMethodDefinition((MethodDefinitionHandle)called).Name, metadata.GetMethodDefinition((MethodDefinitionHandle)called).GetDeclaringType()),
                HandleKind.MethodSpecification => (default, metadata.GetMethodSpecification((MethodSpecificationHandle)called).Method),
                _ => (default, default),
            };
            if (called.Kind is HandleKind.MethodSpecification)
            {
                return ReadsALocal(metadata, owner);
            }
            string type = owner.Kind switch
            {
                HandleKind.TypeReference => metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)owner).Name),
                HandleKind.TypeDefinition => metadata.GetString(metadata.GetTypeDefinition((TypeDefinitionHandle)owner).Name),
                _ => string.Empty,
            };
            string name = member.IsNil ? string.Empty : metadata.GetString(member);
            return type.Contains("ILFrame", StringComparison.Ordinal) && name.Contains("LocalVariable", StringComparison.Ordinal) ? $"{type}.{name}" : null;
        }
    }

    /// <summary>A failed debugging test says where the adapter and the program stood: on macOS it samples each for a second
    /// (NativeStacks), or attaches to it (ManagedStacks), so a test makes those words only once it has failed, never as
    /// the message of an Assert that may hold, which is made whether it holds or not.</summary>
    [Fact]
    public void A_debugging_tests_account_of_where_its_processes_stood_is_made_only_once_it_has_failed()
    {
        string[] describing = ["Heard", "Stacks", "ProgramStacks"];
        List<string> found = [
            .. Written(["tests", "Passenger.Tests"], "tests/Passenger.Tests/Rig.cs", node => node is InvocationExpressionSyntax
                {
                    Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "NativeStacks" or "ManagedStacks" }, Name.Identifier.ValueText: "Describe" },
                } call && !OnceFailed(call, describing) ? call.ToString() : null),
            .. Written(["tests", "Passenger.Tests", "Debugging"], "", node => node is InvocationExpressionSyntax { Expression: IdentifierNameSyntax name, ArgumentList.Arguments.Count: 0 } call
                && describing.Contains(name.Identifier.ValueText) && !OnceFailed(call, describing) ? call.ToString() : null),
        ];
        Assert.True(found.Count == 0, $"{Plural.Of(found.Count, "call")} {Plural.Agreeing(found.Count, "describes", "describe")} where a debugging test's processes stood whether it failed or "
            + $"not, which samples each for a second at every pass where NativeStacks can, the test waiting meanwhile: make them only in a throw or an Assert.Fail:\n"
            + string.Join("\n", found));

        // Inside a throw, an Assert.Fail, or a member making those words itself.
        static bool OnceFailed(InvocationExpressionSyntax call, string[] describing) => call.Ancestors().Any(around => around is ThrowStatementSyntax or ThrowExpressionSyntax
            || around is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Assert" }, Name.Identifier.ValueText: "Fail" } }
            || around is MethodDeclarationSyntax method && describing.Contains(method.Identifier.ValueText));
    }

    /// <summary>What the window says of a debugged program is said one way wherever it is said: a thread named only through
    /// ThreadNames, a value drawn after a line ("total: 10", cut past 60 characters) only through InlineValues.Said.</summary>
    [Fact]
    public void A_thread_and_a_value_after_a_line_are_said_only_through_ThreadNames_and_InlineValues_Said() => Cases.All(
        ("a debugged thread is named only through ThreadNames", () =>
        {
            List<string> found = Written(["src", "Passenger.App"], "src/Passenger.App/Debugging/ThreadNames.cs", node => node is MemberAccessExpressionSyntax
            {
                Expression: IdentifierNameSyntax { Identifier.ValueText: "DebuggingWords" }, Name.Identifier.ValueText: "ThreadNumbered" or "ThreadNamed",
            } ? node.ToString() : null);
            Assert.True(found.Count == 0, $"{Plural.Of(found.Count, "place")} {Plural.Agreeing(found.Count, "names", "name")} a thread in words of {Plural.Agreeing(found.Count, "its", "their")} "
                + $"own, so the Debug window's threads, the status bar's stop and a snapshot's words come to call one thread two names: name it through "
                + $"ThreadNames:\n{string.Join("\n", found)}");
        }),
        ("a value after a line is said only through InlineValues.Said", () =>
        {
            List<string> found = Written(["src", "Passenger.App"], "src/Passenger.App/Debugging/InlineValues.Said.cs", node => node switch
            {
                // "name: value" with the value cut, written in place.
                InterpolatedStringExpressionSyntax written when written.Contents.Zip(written.Contents.Skip(1)).Any(pair => pair.First is InterpolatedStringTextSyntax text
                    && text.TextToken.ValueText.EndsWith(": ", StringComparison.Ordinal)
                    && pair.Second is InterpolationSyntax { Expression: InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Cut" } or MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Cut" } } })
                    => written.ToString(),
                // A cut of its own at the value's length.
                VariableDeclaratorSyntax { Identifier.ValueText: "Longest", Initializer.Value: LiteralExpressionSyntax { Token.ValueText: "60" } } longest => longest.ToString(),
                _ => null,
            });
            Assert.True(found.Count == 0, $"{Plural.Of(found.Count, "place")} {Plural.Agreeing(found.Count, "says", "say")} a value drawn after a line by a rule of {Plural.Agreeing(found.Count, "its", "their")} "
                + $"own, so a stop's locals, the values ahead of it, a running game's members and a binding's value read and cut apart: say it through "
                + $"InlineValues.Said:\n{string.Join("\n", found)}");
        }));

    /// <summary>The program is stopped and let go only through ManagedDebugger's StopProgram and ContinueProgram, which time
    /// how long the debugger holds it, so a recorded time leaves that out; but in an evaluation's own run, inside a hold, and
    /// as the session ends, when nothing more is read of a recording.</summary>
    [Fact]
    public void The_program_is_stopped_and_let_go_only_through_StopProgram_and_ContinueProgram()
    {
        HashSet<string> apart = ["RunEvalAsync", "LetPastThenHoldAsync", "LetPastTheirStartsAsync", "LetAbandonedReturnAsync", "RunOffDispatch", "EndAbandonedEvaluations",
            "ContinueEveryHold", "TerminateAsync", "LetGoAsync", "EndAsync"];
        List<string> found = Written(["src", "Passenger.Debugger"], "src/Passenger.Debugger/ManagedDebugger_Holds.cs", node =>
            node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Stop" or "TryStop" or "Continue" or "TryContinue" } }
                && !(node.Ancestors().OfType<BaseMethodDeclarationSyntax>().FirstOrDefault() is MethodDeclarationSyntax method && apart.Contains(method.Identifier.ValueText))
                ? node.ToString()
                : null);
        Assert.True(found.Count == 0, $"{found.Count} places stop or let go of the program past StopProgram and ContinueProgram, so the time the debugger holds it "
            + $"there counts as the program's in a recorded call's time and how long before the stop a moment was:\n{string.Join("\n", found)}");
    }

    [Fact]
    public void The_recorders_layout_is_the_debuggers()
    {
        // Each of the recorder's numbers in its module (header::HEAD), beside the debugger's of the same name (Header.Head).
        string rust = File.ReadAllText(Path.Combine(Debuggees.Root, "src", "Passenger.Recorder", "src", "layout.rs"));
        SyntaxTree source = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(Debuggees.Root, "src", "Passenger.Core", "RecorderLayout.cs")),
            cancellationToken: TestContext.Current.CancellationToken);
        CSharpCompilation compiled = CSharpCompilation.Create("Layout", [source], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        SemanticModel model = compiled.GetSemanticModel(source);
        Dictionary<string, ulong> theirs = [];
        Dictionary<string, string> texts = [];
        foreach (SyntaxNode node in source.GetRoot(TestContext.Current.CancellationToken).DescendantNodes())
        {
            if (node is VariableDeclaratorSyntax or EnumMemberDeclarationSyntax && model.GetDeclaredSymbol(node, TestContext.Current.CancellationToken) is IFieldSymbol { HasConstantValue: true } field)
            {
                string home = field.ContainingType.Name == "RecorderLayout" ? string.Empty : field.ContainingType.Name + ".";
                if (field.ConstantValue is string words)
                {
                    texts[home + field.Name] = words;
                    continue;
                }
                theirs[home + field.Name] = Convert.ToUInt64(field.ConstantValue, CultureInfo.InvariantCulture);
            }
        }
        List<string> unlike = [];
        int compared = 0;
        string? module = null;
        foreach (string line in rust.Split('\n'))
        {
            if (System.Text.RegularExpressions.Regex.Match(line, @"^pub mod (\w+) \{") is { Success: true } opened)
            {
                module = opened.Groups[1].Value;
            }
            else if (line.StartsWith('}'))
            {
                module = null;
            }
            else if (System.Text.RegularExpressions.Regex.Match(line, @"^pub const (\w+): &str = ""(.*)"";") is { Success: true } said)
            {
                compared++;
                if (texts.GetValueOrDefault(Pascal(said.Groups[1].Value)) != said.Groups[2].Value)
                {
                    unlike.Add($"{said.Groups[1].Value} is another text in RecorderLayout");
                }
            }
            else if (System.Text.RegularExpressions.Regex.Match(line, @"pub const (\w+): \w+ = (0x[0-9A-Fa-f_]+|[0-9_]+|u64::MAX);") is { Success: true } declared)
            {
                string name = Pascal(declared.Groups[1].Value);
                string text = declared.Groups[2].Value.Replace("_", string.Empty);
                ulong value = text == "u64::MAX" ? ulong.MaxValue : text.StartsWith("0x", StringComparison.Ordinal) ? Convert.ToUInt64(text[2..], 16) : ulong.Parse(text, CultureInfo.InvariantCulture);
                string home = module is null ? string.Empty : (module == "state" ? "States" : Pascal(module)) + ".";
                ulong? read = theirs.TryGetValue(home + name, out ulong found) ? found : null;
                compared++;
                if (read != value)
                {
                    unlike.Add($"{module}::{declared.Groups[1].Value} is {value} in the recorder and {(read is { } got ? got.ToString(CultureInfo.InvariantCulture) : "missing")} in RecorderLayout");
                }
            }
        }
        Assert.True(compared > 60 && unlike.Count == 0, $"The recorder and the debugger read the region they share otherwise ({compared} numbers compared), so the debugger "
            + $"would read the recorder's records wrong:\n{string.Join("\n", unlike)}");

        static string Pascal(string snake) => string.Concat(snake.Split('_').Select(part => part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant()));
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<(string Relative, SyntaxNode Root)>> ParsedTrees = new(StringComparer.Ordinal);

    /// <summary>Each C# node under the folder (from the repository's root) that <paramref name="written"/> names, by file
    /// and line, <paramref name="home"/> and the build's output passed over.</summary>
    private static List<string> Written(string[] folder, string home, Func<SyntaxNode, string?> written)
    {
        string root = Debuggees.Root;
        string key = string.Join('/', folder);
        IReadOnlyList<(string Relative, SyntaxNode Root)> files = ParsedTrees.GetOrAdd(key, _ =>
        {
            string[] paths = [.. Directory.EnumerateFiles(Path.Combine([root, .. folder]), "*.cs", SearchOption.AllDirectories)
                .Order(StringComparer.Ordinal)
                .Where(file =>
                {
                    string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                    return !relative.Contains("/obj/", StringComparison.Ordinal) && !relative.Contains("/bin/", StringComparison.Ordinal);
                })];
            return [.. paths.AsParallel().AsOrdered().Select(file =>
                (Path.GetRelativePath(root, file).Replace('\\', '/'),
                    CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot()))];
        });
        List<string> found = [];
        foreach ((string relative, SyntaxNode treeRoot) in files)
        {
            if (relative == home)
            {
                continue;
            }
            foreach (SyntaxNode node in treeRoot.DescendantNodes())
            {
                if (written(node) is { } said)
                {
                    found.Add($"{relative}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {said}");
                }
            }
        }
        return found;
    }
}
