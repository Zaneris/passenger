using System.Text;
using Passenger.TestTables;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.UnitTests.Core;

/// <summary>What the native AOT compiler writes read as findings, in the forms it writes them: at a line of the project's
/// code, in a package with symbols of its own or without, a generic's member; any other line none.</summary>
public sealed class AotFindingsTests
{
    [Fact]
    public void A_line_of_the_compilers_is_read_with_its_member_and_place_and_any_other_is_none() => Cases.Each<(string Line, AotFinding? Read)>(
    [
        ("/app/Program.cs(2): Trim analysis warning IL2026: Program.<Main>$(String[]): Using member 'A.B(Object)' which has 'RequiresUnreferencedCodeAttribute': see it",
            new("IL2026", "Program.<Main>$(String[])", "Using member 'A.B(Object)' which has 'RequiresUnreferencedCodeAttribute': see it", "/app/Program.cs", 2)),
        (@"G:\src\Pack(1)\Resolver.cs(95): AOT analysis error IL3050: Pack.Resolver.Cache`1..cctor(): Using it", new("IL3050", "Pack.Resolver.Cache`1..cctor()", "Using it", @"G:\src\Pack(1)\Resolver.cs", 95)),
        ("ILC: Trim analysis warning IL2070: Jint.Native.JsValue.<>c.<To>b__50_0(Type): 'this' argument", new("IL2070", "Jint.Native.JsValue.<>c.<To>b__50_0(Type)", "'this' argument", null, 0)),
        ("ILC: warning IL3000: Mvc.Parts.Load(Assembly,Func`2<String,Boolean>): 'Location' is empty", new("IL3000", "Mvc.Parts.Load(Assembly,Func`2<String,Boolean>)", "'Location' is empty", null, 0)),
        ("ILC: Method '[pkg]Trial.Program.Main()' will always throw because: Failed to load assembly 'Microsoft.Data.Sqlite'", null),
        ("System.OutOfMemoryException: Insufficient memory to continue the execution of the program.", null),
        ("", null),
    ], row => Assert.Equal(row.Read, AotFindings.Read(row.Line)));

    [Fact]
    public void A_findings_member_has_the_key_of_its_node_in_the_compilers_graph() => Cases.Each<(string Member, string Node)>(
    [
        ("Dapper.SqlMapper.Query<T>(IDbConnection,String)", "Dapper_Dapper_SqlMapper__Query_0<System___Canon>"),
        ("Pack.Resolver.Cache`1..cctor()", "Pack_Pack_Resolver_Cache_1<System___Canon>___cctor"),
        ("Pack.Resolver.<>c.<.cctor>b__6_1(Type)", "Pack_Pack_Resolver___c____cctor_b__6_1"),
        ("Mongo.Lookup`2.Lookup`2(Ser`1<TLocal>,Ser`1<!1>)", "Mongo_Mongo_Lookup_2<A__B>___ctor"),
        ("House.Types.Nested.Type.get", "House_House_Types_Nested__get_Type"),
        ("Dapper.Row.Descriptor", "_ZTV22Dapper_Dapper_Row_Descriptor constructed"),
        ("Data.Reader.GetFieldType(Int32)", "VirtualMethodUse [Data]Data.Reader.GetFieldType(int32)"),
        ("Data.Reader.Get<T>(Int32)", "__GenericDict_Data_Data_Reader__Get<String>"),
    ], row =>
    {
        byte[] label = Encoding.UTF8.GetBytes(row.Node), assembly = Encoding.UTF8.GetBytes(row.Member.Split('.')[0] + "_");
        ulong node = AotNames.VirtualCall(label) ?? AotNames.Key(AotNames.Named(label)[assembly.Length..]);
        Assert.Contains(node, AotCalls.KeysOf(row.Member));
    }, row => row.Member);

    /// <summary>B is asked for by A and by both C and D together; the call of a generic virtual member has its answer in the
    /// program only once the answer's type is made.</summary>
    [Fact]
    public async Task What_the_graph_has_in_a_program_only_once_two_others_are_is_there_with_both_alone()
    {
        string[] nodes = ["App_One__Go", "(x, y)", "Kit_Kit_C__M", "Kit_Kit_D__M", "Kit_Kit_B__M", "__GVMDependenciesNode_Kit_Kit_I__G", "__GVMImplNode_Kit_Kit_E__G", "_ZTV9Kit_Kit_E constructed"];
        string graph = "<DirectedGraph>\n<Nodes>\n" + string.Concat(nodes.Select((n, i) => $"  <Node Id=\"{i}\" Label=\"{n}\" />\n")) + "</Nodes>\n<Links>\n"
            + "  <Link Source=\"2\" Target=\"1\" Reason=\"Primary\" Stroke=\"#00FF00\" />\n  <Link Source=\"3\" Target=\"1\" Reason=\"Secondary\" Stroke=\"#00FF00\" />\n"
            + "  <Link Source=\"1\" Target=\"4\" Reason=\"call\" Stroke=\"#0000FF\" />\n  <Link Source=\"5\" Target=\"6\" Reason=\"impl\" Stroke=\"#0000FF\" />\n</Links>\n</DirectedGraph>\n";
        AotAssembly[] assemblies = [new("/app/App.dll", null, Own: true), new("/packages/kit/Kit.dll", "Kit", Own: false)];
        async Task<AotGraph?> Read(string text) => await AotGraph.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(text)), assemblies, static () => { }, TestContext.Current.CancellationToken);
        AotGraph read = (await Read(graph))!;
        Assert.True(read.Kinds[0].HasFlag(AotGraph.Node.Own) && read.Kinds[1].HasFlag(AotGraph.Node.Both) && read.AssemblyOf(4)?.Package == "Kit");
        Assert.Equal([2, 3], read.AskersOf(1).ToArray().Order());
        int both = Assert.Single(read.AskersOf(6).ToArray());
        Assert.True(read.Kinds[both].HasFlag(AotGraph.Node.Both));
        Assert.Equal([5, 7], read.AskersOf(both).ToArray().Order());
        Assert.Null(await Read(graph[..graph.IndexOf("</Links>", StringComparison.Ordinal)]));
    }

    /// <summary>The program's start calls Main, which calls M, as Read does; M has what is bad in the program, with something of
    /// the start's own. Other calls N, and what is worse comes only with both M and N, so it is at no line.</summary>
    [Fact]
    public async Task A_finding_stands_at_every_call_that_brings_it_alone_and_what_takes_two_methods_calls_at_none()
    {
        string[] nodes = ["Start", "App_Program___Main__", "Kit_Kit_C__M", "Kit_Kit_C__Bad", "App_Later__Read", "Kit_Kit_C__N", "(m, n)", "Kit_Kit_C__Worse", "App_Later__Other", "(m, start)"];
        (int From, int To, string Why)[] links = [(0, 1, "root"), (1, 2, "call"), (2, 9, "Primary"), (0, 9, "Secondary"), (9, 3, "call"), (4, 2, "call"), (8, 5, "call"), (2, 6, "Primary"), (5, 6, "Secondary"), (6, 7, "call")];
        string graph = string.Concat(nodes.Select((n, i) => $"<Node Id=\"{i}\" Label=\"{n}\" />\n")) + string.Concat(links.Select(l => $"<Link Source=\"{l.From}\" Target=\"{l.To}\" Reason=\"{l.Why}\" />\n")) + "</Links>\n";
        AotGraph read = (await AotGraph.ReadAsync(new MemoryStream(Encoding.UTF8.GetBytes(graph)), [new("/app/App.dll", null, Own: true), new("/packages/kit/Kit.dll", "Kit", Own: false)], static () => { },
            TestContext.Current.CancellationToken))!;
        AotSites sites = new();
        AotSite Site(int line, string called) => new("/app/Program.cs", line, 1, line, 9, called);
        void Calls(string type, string method, int line, string called) => sites.Add(AotNames.OfMember(type, method), [new AotSites.Named(Site(line, called), AotNames.OfMember("Kit.C", called), null)]);
        Calls("Program", "<Main>$", 1, "M");
        Calls("Later", "Read", 5, "M");
        Calls("Later", "Other", 9, "N");
        (IReadOnlyList<AotCall> calls, IReadOnlyList<AotUnplaced> unplaced) = AotCalls.Of([new AotFinding("IL3050", "Kit.C.Bad()", "bad", null, 0), new AotFinding("IL2026", "Kit.C.Worse()", "worse", null, 0)], read, sites,
            TestContext.Current.CancellationToken);
        Assert.Equal([(Site(1, "M"), "Kit", 0), (Site(5, "M"), "Kit", 0)], calls.Select(c => (c.Site, c.From, Assert.Single(c.Findings))));
        Assert.Equal(("Kit", 1), (Assert.Single(unplaced).From, Assert.Single(unplaced[0].Findings)));
    }

    [Fact]
    public void An_entry_goes_with_its_statement_and_says_it_was_edited_only_where_it_was() => Cases.Each<(string Holds, string Now, (int, int, bool)? Moved)>(
    [
        ("nothing edited", "a b c d", (1, 2, false)),
        ("lines put in above", "a x y b c d", (3, 4, false)),
        ("a line put in right above", "a x b c d", (2, 3, false)),
        ("a line put in right below", "a b c x d", (1, 2, false)),
        ("a line put in within", "a b x c d", (1, 1, true)),
        ("its last line edited", "a b x d", (1, 1, true)),
        ("the line above taken out", "b c d", (0, 1, false)),
        ("itself taken out", "a d", null),
    ], row => Assert.Equal(row.Moved, LineDiff.Moved(LineDiff.Hunks("a b c d".Split(' '), row.Now.Split(' ')), 1, 2)), row => row.Holds);
}
