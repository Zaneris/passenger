using Passenger.App.Endpoints;
using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Endpoints;

/// <summary>Which projects' routes are read again after a change, and what the answer leaves of the rest.</summary>
public sealed class RouteCatalogTests
{
    private static readonly string First = Path.Join(Path.GetTempPath(), "First", "First.csproj");
    private static readonly string Harness = Path.Join(Path.GetTempPath(), "Harness", "Harness.csproj");

    /// <summary>An app's change has its routes alone read again, every other app's staying the very ones read before, and
    /// projects loaded again have every app's.</summary>
    [Fact]
    public void A_change_in_one_app_reads_its_routes_again_and_leaves_every_other_apps()
    {
        RouteCatalog catalog = new();
        WebRoute orders = Route(First, "/mvc/orders");
        WebRoute test = Route(Harness, "/test");
        Assert.Empty(catalog.ToRead().Projects);
        catalog.Took(new RoutesFound([orders, test], [First, Harness]), catalog.ToRead());

        catalog.Stale(First);
        RoutesAsked asked = catalog.ToRead();
        Assert.Equal([First], asked.Projects);
        WebRoute moved = orders with { Template = "/v2/orders" };
        catalog.Took(new RoutesFound([moved], [First]), asked);
        Assert.Equal(2, catalog.All.Count);
        Assert.Same(moved, catalog.All[0]);
        Assert.Same(test, catalog.All[1]);
        Assert.False(catalog.Wants, "With the changed app's routes read, a read is still due");

        catalog.Forget();
        Assert.True(catalog.Wants && catalog.ToRead().Projects.Count == 0, "Projects loaded again do not have every app's routes read again");
    }

    private static WebRoute Route(string project, string template) =>
        new(project, RouteKinds.Minimal, ["GET"], template, null, [], "lambda", Path.Join(Path.GetDirectoryName(project), "Program.cs"), new Place(2, 4), new Place(2, 18), "hash");
}
