using Microsoft.AspNetCore.Razor.TagHelpers;

namespace MinimalApiApp;

public sealed class StampTagHelper : TagHelper
{
    public string? Kind { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output) => output.Content.SetContent(Kind);
}
