using Passenger.App.CSharp;
using Passenger.App.Run;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>What is known of namespaces words C#'s problems short and leaves the rest as it was said.</summary>
[Collection(Beside.Name)]
public sealed class KnownNamespacesTests
{
    private const string Whole = "Cannot convert from 'Acme.Orders.Order' to 'System.Collections.Generic.List<int>'";

    [Fact]
    public async Task A_builds_problem_in_code_is_shown_with_its_types_short_and_copied_whole()
    {
        KnownNamespaces known = KnownNamespaces.None.With(await KnownNamespaces.OfRuntimeAsync()).With(["Acme.Orders"]);
        Problem told = known.Told(In("Program.cs", "CS1503"));
        Assert.Equal("Cannot convert from 'Order' to 'List<int>'", told.Shown);
        Assert.Equal(Whole, told.Message);
        Assert.Equal(Whole, told.Copied);
        // An analyzer's in a file of code too, and the compiler's own of no file; never another compiler's.
        Assert.Equal(told.Shown, known.Told(In("Page.razor", "ACME1")).Shown);
        Assert.Equal(told.Shown, known.Told(In(null, "CS1503")).Shown);
        Assert.Equal(Whole, known.Told(In("Page.xaml", "ACME1")).Shown);
    }

    [Fact]
    public void More_namespaces_word_again_what_fewer_left_whole_and_none_new_change_nothing()
    {
        KnownNamespaces few = KnownNamespaces.None.With(["System.Collections.Generic"]);
        Assert.Equal("Cannot convert from 'Acme.Orders.Order' to 'List<int>'", few.Told(In("Program.cs", "CS1503")).Shown);
        Assert.Same(few, few.With(["System.Collections", "System"]));
        KnownNamespaces more = few.With(["Acme.Orders"]);
        Assert.Equal("Cannot convert from 'Order' to 'List<int>'", more.Told(few.Told(In("Program.cs", "CS1503"))).Shown);
    }

    [Fact]
    public void A_problem_about_a_namespace_keeps_the_ones_it_names_whole()
    {
        const string Folder = "IDE0130", Said = "Namespace \"Acme.Shops.Web\" does not match folder structure, expected \"Acme.Orders.Models\"";
        KnownNamespaces known = KnownNamespaces.None.With(["Acme.Shops", "Acme.Orders"]);
        Assert.Equal(Said, known.Told(In("Program.cs", Folder) with { Message = Said }).Shown);
        Assert.Null(known.Worded(new Passenger.Lsp.Diagnostic { Message = Said, Code = Folder }));
        Assert.NotNull(known.Worded(new Passenger.Lsp.Diagnostic { Message = Whole, Code = "CS1503" }));
    }

    private static Problem In(string? path, string code) => new(ProblemSeverity.Error, Whole, code, path, new TextPosition(0, 0), "App");
}
