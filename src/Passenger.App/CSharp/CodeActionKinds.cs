using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.App.CSharp;

/// <summary>What Show Fixes and Refactorings says beside a language server's action: what it is, a quick-fix or a
/// refactoring, never the protocol's own kind ("quickfix", "refactor.inline"); a kind with no such name says
/// nothing.</summary>
internal static class CodeActionKinds
{
    public static Words Shown(string? kind) => kind switch
    {
        null => string.Empty,
        _ when Is(kind, "quickfix") => AssistWords.QuickFixKind,
        _ when Is(kind, "refactor") => AssistWords.RefactoringKind,
        _ => string.Empty,
    };

    /// <summary>Whether a server's action fixes one of the problems shown where it was asked for, rather than refactors, has
    /// one left unsaid (a suppression, a severity configured) or answers for a suggestion no one is shown: Roslyn names the
    /// diagnostics an action answers for, none for such a one, and says nothing for a fix of several choices.</summary>
    public static bool Fixes(CodeAction action, IReadOnlyCollection<Diagnostic> shown) => shown.Count > 0 && action.Kind is { } kind && Is(kind, "quickfix")
        && (action.Diagnostics is not { } answered || answered.Any(a => shown.Any(s => s.Code == a.Code)))
        && !Silences(action) && !ServerTitles.Begins(action.Title, RoslynNames.Suppress) && !ServerTitles.Begins(action.Title, RoslynNames.Configure);

    /// <summary>Whether a server's action only has a trim or AOT warning said no more, in the code itself: the app published
    /// fails as it did, so it stands after everything else offered and lights no mark.</summary>
    public static bool Silences(CodeAction action) => ServerTitles.FixOf(action.Title) == RoslynNames.SuppressTrimming;

    /// <summary>Whether a server's action hands a trim or AOT warning on to a member's callers, which mends nothing here.</summary>
    public static bool HandsOn(CodeAction action) => ServerTitles.FixOf(action.Title) is var fix && fix.StartsWith(RoslynNames.Requires, StringComparison.Ordinal)
        && fix.EndsWith("attribute to parent method", StringComparison.Ordinal);

    /// <summary>Whether a server's action would part a code-behind from its markup: Roslyn's rename of a file after its type
    /// alone, which takes Form.razor.cs from Form.razor.</summary>
    public static bool PartsFile(CodeAction action, string path) =>
        path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && ServerTitles.Holes(action.Title, RoslynNames.RenameFile) is not null && Navigation.CodeBehind.PartnerOf(path) is not null;

    /// <summary>Whether a kind is the one named or under it, as the protocol's kinds nest by their dots.</summary>
    private static bool Is(string kind, string name) =>
        kind == name || kind.StartsWith(name + ".", StringComparison.Ordinal);
}
