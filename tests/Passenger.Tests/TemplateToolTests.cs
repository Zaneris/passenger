using Passenger.Core;
using Passenger.Host;
using Passenger.Tests.Debugging.Helpers;
using Passenger.Workspace;
using Passenger.Workspace.CustomTools;

namespace Passenger.Tests;

/// <summary>What T4 templates come to, run by the program the app carries for them, with no window: the text each writes, what becomes of
/// one that never ends or grows without end, and the classes of an Entity Framework model.</summary>
[Collection(Beside.Name)]
public sealed class TemplateToolTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("templates-"));

    public void Dispose() => TestFolders.Delete(folder);

    private Task<ToolMade> MadeAsync(string name, string text, TemplateTool? tool = null, CancellationToken? stopping = null) => MadeAsync(folder, name, text, tool, stopping);

    /// <summary>What a template written into a folder comes to, as an item of a project there, run with no window.</summary>
    internal static Task<ToolMade> MadeAsync(string folder, string name, string text, TemplateTool? tool = null, CancellationToken? stopping = null)
    {
        string path = TestFolders.Write(folder, name, text);
        EvaluatedItem item = new(MSBuildNames.None, path, Tool: new ItemTool("TextTemplatingFileGenerator", null, null));
        EvaluatedProject read = new()
        {
            Path = Path.Combine(folder, name.EndsWith("Vb.tt", StringComparison.Ordinal) ? "Shop.vbproj" : "Shop.csproj"),
            OutputType = "Library",
            Items = [item],
            Properties = new Dictionary<string, EvaluatedProperty> { [CarriedProperties.RootNamespace] = new("Shop", Own: true), [CarriedProperties.TargetPath] = new(Path.Combine(folder, "bin", "Shop.dll"), Own: true) },
        };
        return (tool ?? new TemplateTool("TextTemplatingFileGenerator", isClass: false)).MakeAsync(new ToolAsk(ProjectModel.From(read.Path, read), item, text, path => File.Exists(path) ? File.ReadAllText(path) : null),
            stopping ?? TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_template_writes_its_text_its_lines_and_their_indent()
    {
        TestFolders.Write(folder, "Rows.ttinclude", "<#+\nprivate void Row(string name)\n{\n#>\nrow <#= name #>\n<#+\n}\n#>\n");
        await Cases.EachAsync<(string Name, string Text, string Made)>(
        [
            ("a control block's own line leaves none", "<# for (int i = 1; i < 3; i++)\n{ #>\nrow <#= i #>\n<# } #>\nend\n", "row 1\nrow 2\nend\n"),
            ("a blank line after a block stays", "<# int n = 1; #>\n\n<#= n #>\n", "\n1\n"),
            ("a line's end after an expression stays", "a <#= 1 #>\nb\n", "a 1\nb\n"),
            ("a template of Windows' line breaks keeps them", "one\r\n<# if (true) { #>\r\ntwo\r\n<# } #>\r\n", "one\r\ntwo\r\n"),
            ("a helper's text is written where it is called", "<#@ include file=\"Rows.ttinclude\" #>\n<# Row(\"a\"); Row(\"b\"); #>\n", "row a\nrow b\n"),
            ("an indent goes before every line, an empty one's too", "a\n<# PushIndent(\"  \"); #>\nb\n\nc\n<# PopIndent(); #>\nd\n", "a\n  b\n  \n  c\nd\n"),
        ],
        async row => Assert.Equal(row.Made, Assert.Single((await MadeAsync("Case.tt", "<#@ template language=\"C#\" #>\n<#@ output extension=\".txt\" #>\n" + row.Text)).Files).Text), row => row.Name);
    }

    [Fact]
    public async Task A_template_gives_its_file_its_ending_and_encoding_and_says_which_library_is_nowhere()
    {
        ToolFile made = Assert.Single((await MadeAsync("Wide.tt", "<#@ template language=\"C#\" #>\n<#@ output extension=\"sql\" encoding=\"utf-16\" #>\nselect 1\n")).Files);
        Assert.Equal((Path.Combine(folder, "Wide.sql"), "utf-16", "select 1\n"), (made.Path, made.Encoding, made.Text));
        CustomToolFailure failed = await Assert.ThrowsAsync<CustomToolFailure>(() => MadeAsync("Lost.tt", "<#@ template language=\"C#\" #>\n<#@ assembly name=\"Shop.Nowhere\" #>\n"));
        Assert.Equal(CustomToolWords.NoLibrary(Words.Code("Shop.Nowhere")), failed.Why);
        foreach (string older in (string[])["include file=\"EF.Utility.CS.ttinclude\"", "assembly name=\"System.Data.Entity.Design\""])
        {
            failed = await Assert.ThrowsAsync<CustomToolFailure>(() => MadeAsync("Older.tt", $"<#@ template language=\"C#\" #>\n<#@ {older} #>\n"));
            Assert.Equal((CustomToolWords.OlderEntityFramework, 2), (failed.Why, failed.Line));
        }
    }

    /// <summary>One that never ends is ended at its limit, or as it is stopped, and one that holds too much at its bound, each saying which;
    /// what they started is gone with them.</summary>
    [Fact]
    public async Task A_template_that_never_ends_or_holds_too_much_is_ended()
    {
        const string Endless = "<#@ template language=\"C#\" #>\n<# System.IO.File.WriteAllText(System.IO.Path.ChangeExtension(Host.TemplateFile, \".pid\"), System.Environment.ProcessId.ToString()); System.Threading.Thread.Sleep(-1); #>\n";
        string hosted = Endless.Replace("language=\"C#\"", "language=\"C#\" hostspecific=\"true\"", StringComparison.Ordinal);
        TimeSpan limit = TimeSpan.FromSeconds(5);
        CustomToolFailure late = await Assert.ThrowsAsync<CustomToolFailure>(() => MadeAsync("Endless.tt", hosted, new TemplateTool("TextTemplatingFileGenerator", isClass: false) { Longest = limit }));
        Assert.Equal(CustomToolWords.TemplateTookLong(Durations.Words(limit)), late.Why);

        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Task<ToolMade> stopped = MadeAsync("Stopped.tt", hosted, stopping: stop.Token);
        string started = Path.Combine(folder, "Stopped.pid");
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Assert.True(await Waiting.UntilAsync(() => stopped.IsCompleted || File.Exists(started) && File.ReadAllText(started).Length > 0, TimeSpan.FromMinutes(1), cancel), "The template never ran");
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopped);
        int id = int.Parse(await File.ReadAllTextAsync(started, cancel), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(await Waiting.UntilAsync(() => !DotnetProcesses.Runs(id), TimeSpan.FromMinutes(1), cancel), "The stopped template's process ran on");

        const string Growing = "<#@ template language=\"C#\" #>\n<# var held = new System.Collections.Generic.List<byte[]>(); while (true) { byte[] more = new byte[16 << 20]; System.Array.Fill(more, (byte)1); held.Add(more); System.Threading.Thread.Sleep(20); } #>\n";
        CustomToolFailure large = await Assert.ThrowsAsync<CustomToolFailure>(() => MadeAsync("Growing.tt", Growing, new TemplateTool("TextTemplatingFileGenerator", isClass: false) { Most = () => 600L << 20 }));
        Assert.Equal(CustomToolWords.TemplateHeldMuch(string.Empty).Key, large.Why.Key);
    }

    [Fact]
    public void A_model_has_the_templates_that_name_it_run_unless_it_says_not_to()
    {
        string model = Path.Combine(folder, "Shop.edmx");
        EvaluatedItem item = new(MSBuildNames.None, Path.Combine(folder, "Shop.tt"), Tool: new ItemTool("TextTemplatingFileGenerator", null, null));
        EvaluatedProject read = new() { Path = Path.Combine(folder, "Shop.csproj"), OutputType = "Library", Items = [item], Properties = new Dictionary<string, EvaluatedProperty>() };
        string off = EntityModel.Text.Replace("</edmx:Runtime>", "</edmx:Runtime>\n  <Designer xmlns=\"http://schemas.microsoft.com/ado/2009/11/edmx\"><Options><DesignerInfoPropertySet><DesignerProperty Name=\"ProcessDependentTemplatesOnSave\" Value=\"False\" /></DesignerInfoPropertySet></Options></Designer>", StringComparison.Ordinal);
        Assert.True(Runs(EntityModel.Template("CSharpDbContext.Types.tt"), EntityModel.Text));
        Assert.False(Runs(EntityModel.Template("CSharpDbContext.Types.tt"), off));
        Assert.False(Runs("<#@ template language=\"C#\" #>\n", EntityModel.Text));

        bool Runs(string template, string text) => TemplateTool.Includes(new ToolAsk(ProjectModel.From(read.Path, read), item, template, path => path == model ? text : null), model);
    }

    /// <summary>Entity Framework's own templates, in Visual Basic, over a model: a class for each entity beside the template, and the
    /// context's. The C# ones are run in the window (<see cref="CustomToolsTests"/>).</summary>
    [Fact]
    public async Task An_Entity_Framework_model_makes_its_classes_in_Visual_Basic()
    {
        TestFolders.Write(folder, "Shop.edmx", EntityModel.Text);
        EntityModel.CopyLibrary(Path.Combine(folder, "bin"));
        ToolMade types = await MadeAsync("ShopVb.tt", EntityModel.Template("VBDbContext.Types.tt"));
        Assert.Equal(["Line.vb", "Note.vb", "Order.vb", "ShopVb.vb"], types.Files.Select(f => Path.GetFileName(f.Path)).Order(StringComparer.Ordinal));
        string order = types.Files.Single(f => f.Path == Path.Combine(folder, "Order.vb")).Text;
        Assert.Contains("    Public Property Placed As Nullable(Of Date)\n", order.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("Public Overridable Property Lines As ICollection(Of Line) = New HashSet(Of Line)", order, StringComparison.Ordinal);
        ToolFile context = Assert.Single((await MadeAsync("Shop.ContextVb.tt", EntityModel.Template("VBDbContext.Context.tt"))).Files);
        Assert.Contains("Public Overridable Property Orders() As DbSet(Of Order)", context.Text, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(folder, "Order.vb")), "The template wrote its entities' files itself, past the window's own writes");
    }
}
