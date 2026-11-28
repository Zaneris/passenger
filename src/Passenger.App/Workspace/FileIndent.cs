using Passenger.Core;
using Passenger.Languages;
using Passenger.Text;

namespace Passenger.App.Workspace;

/// <summary>Where a file's indentation comes from: the person's choice on the indent widget, else the first of these that
/// says: an .editorconfig, the file's own lines, the language's default.</summary>
public enum IndentSource
{
    EditorConfig,
    Detected,
    Default,
    Chosen,
}

/// <summary>How a file indents and why, as the status bar's indent widget names it.</summary>
public sealed record FileIndent(IndentOptions Options, IndentSource Source, string? EditorConfig = null)
{
    /// <summary>A file's indentation: the one chosen for it, else its .editorconfig's, else what its own lines showed, else
    /// its language's.</summary>
    public static FileIndent Choose(EditorConfig conventions, IndentOptions? detected, IndentOptions language, IndentOptions? chosen = null) =>
        chosen is { } person ? new FileIndent(person, IndentSource.Chosen, conventions.IndentFrom)
        : conventions.Indent(language) is { } configured ? new FileIndent(configured, IndentSource.EditorConfig, conventions.IndentFrom)
        : detected is { } own ? new FileIndent(own, IndentSource.Detected)
        : new FileIndent(language, IndentSource.Default);

    /// <summary>How a file not open indents, read from disk as an open one's is.</summary>
    public static IndentOptions Of(string path, string text)
    {
        Language language = Language.ForPath(path);
        return Choose(Text.EditorConfig.For(path), language.Detect(text), language.Indent).Options;
    }

    /// <summary>The widget's words for the indentation: "Tab", "4 spaces".</summary>
    public Words Name => NameOf(Options);

    /// <summary>The widget's text: the indentation and where it comes from.</summary>
    public Words Shown => Source switch
    {
        IndentSource.EditorConfig => WorkspaceWords.IndentFromEditorConfig(Name),
        IndentSource.Detected => WorkspaceWords.IndentDetected(Name),
        IndentSource.Chosen => WorkspaceWords.IndentChosen(Name),
        _ => WorkspaceWords.IndentDefault(Name),
    };

    /// <summary>The widget's tip, naming the .editorconfig that gives the indentation.</summary>
    public Words Tip(string language) => Source switch
    {
        IndentSource.EditorConfig => WorkspaceWords.IndentTipFrom(Name, Words.Verbatim(EditorConfig ?? string.Empty)),
        IndentSource.Detected => WorkspaceWords.IndentTipDetected(Name),
        IndentSource.Chosen => EditorConfig is null ? WorkspaceWords.IndentTipChosen(Name) : WorkspaceWords.IndentTipChosenOver(Name, Words.Verbatim(EditorConfig)),
        _ => WorkspaceWords.IndentTipDefault(Name, Words.Verbatim(language)),
    };

    /// <summary>What the indent widget's menu offers: a tab, then two, four and eight spaces, at the tab width in force.</summary>
    public static IReadOnlyList<IndentOptions> Offered(IndentOptions now) =>
        [new IndentOptions(now.TabWidth, true, now.TabWidth), .. ((int[])[2, 4, 8]).Select(size => new IndentOptions(size, false, now.TabWidth))];

    /// <summary>The words an indentation is offered in: "Tab", "4 spaces".</summary>
    public static Words NameOf(IndentOptions options) => options.UseTabs ? WorkspaceWords.IndentTab : WorkspaceWords.IndentSpaces(options.Size);
}
