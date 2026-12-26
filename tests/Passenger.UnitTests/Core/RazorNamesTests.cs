using Passenger.Core;

namespace Passenger.UnitTests.Core;

public sealed class RazorNamesTests
{
    private const string Builder = "Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder";
    private const string Page = "/app/Pages/Shelf.razor";

    [Theory]
    [InlineData("__builder", Builder, "BuildRenderTree", Page, true)]
    [InlineData("__builder", Builder, "<BuildRenderTree>g__Row|0_1", Page, true)]
    [InlineData("__builder2", Builder, "<BuildRenderTree>b__0_0", Page, true)]
    [InlineData("__builder3", Builder, "<get_Rows>b__4_0", Page, true)]
    [InlineData("__renderMode", "Microsoft.AspNetCore.Components.Web.InteractiveServerRenderMode", "BuildRenderTree", Page, true)]
    [InlineData("__renderMode", null, "BuildRenderTree", Page, true)]
    [InlineData("__builder", Builder, "Label", Page, false)]
    [InlineData("__builder", Builder, "BuildRenderTree", "/app/Shelf.cs", false)]
    [InlineData("__builder2", "string", "BuildRenderTree", Page, false)]
    [InlineData("__builders", Builder, "BuildRenderTree", Page, false)]
    [InlineData("__renderMode", "string", "BuildRenderTree", Page, false)]
    [InlineData("__size", "int", "BuildRenderTree", Page, false)]
    [InlineData("apple", "string", "BuildRenderTree", Page, false)]
    public void Razors_variables_are_told_from_a_persons_own(string name, string? type, string method, string file, bool made) =>
        Assert.Equal(made, RazorNames.IsMade(name, type, method, file));

    [Theory]
    [InlineData("__tagHelperExecutionContext", "Microsoft.AspNetCore.Razor.Runtime.TagHelpers.TagHelperExecutionContext", true)]
    [InlineData("__tagHelperAttribute_0", "Microsoft.AspNetCore.Razor.TagHelpers.TagHelperAttribute", true)]
    [InlineData("__tagHelperStringValueBuffer", "System.String", true)]
    [InlineData("__Shop_Tags_StampTagHelper", "Shop.Tags.StampTagHelper", true)]
    [InlineData("__stamp", "Shop.Tags.StampTagHelper", false)]
    [InlineData("__copies", "System.Int32", false)]
    [InlineData("__attribute", "Microsoft.AspNetCore.Razor.TagHelpers.TagHelperAttribute", false)]
    [InlineData("Html", "Microsoft.AspNetCore.Mvc.Rendering.IHtmlHelper", false)]
    public void A_pages_members_that_run_its_tag_helpers_are_told_from_its_own(string name, string? type, bool made) => Assert.Equal(made, RazorNames.IsMadeMember(name, type));
}
