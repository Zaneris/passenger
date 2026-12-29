using Passenger.Core;

namespace Passenger.Workspace.CustomTools;

public sealed partial record ToolSaid
{
    /// <summary>Its words: the compiler's or the template's own, or that a library is nowhere.</summary>
    public static Words Shown(ToolSaid said) => said.Library is { } library ? CustomToolWords.NoLibrary(Words.Code(library)) : Theirs(said.Code is { } code ? $"{code}: {said.Text}" : said.Text);

    private static Words Theirs([VerbatimWords("what a compiler or a template says of itself")] string text) => Words.Verbatim(text);
}
