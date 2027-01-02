using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.App.Workspace;
using Passenger.Languages;
using Passenger.Languages.CSharp;
using Passenger.Text;
using Passenger.Xaml.Pages;

namespace Passenger.App;

/// <summary>Go to Related File: a file's code-behind or markup, a view's action in its controller, and from an action its view.</summary>
public sealed partial class MainWindow
{
    /// <summary>The file a file goes with, and the action to stand at there; null for a file that goes with none.</summary>
    private (string Path, string? Action)? RelatedOf(OpenDocument file)
    {
        if (Navigation.CodeBehind.PartnerOf(file.Path) is { } partner)
        {
            return (partner, null);
        }
        if (file.Language == Language.RazorView)
        {
            return ViewPlace.ActionOf(file.Path) is ({ } controller, { } action) ? (controller, action) : null;
        }
        return ViewPlace.IsController(file.Path) && Editors.CodeEditor is { } editor && file.Syntax is { } syntax && MethodAt(syntax.Current, editor.Selections.Primary.Caret) is { } method
            && ViewPlace.ViewOf(file.Path, method) is { } view ? (view, null) : null;
    }

    private static string? MethodAt(ParsedText syntax, int caret) => syntax.Root is { FullSpan.Length: > 0 } root
        ? root.FindToken(Math.Clamp(caret, 0, root.FullSpan.End - 1)).Parent?.AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText : null;

    private void GoToRelated(OpenDocument file)
    {
        if (RelatedOf(file) is not ({ } path, var action) || OpenFile(path) is not null || action is null || Editors.Active?.Syntax is not { } syntax)
        {
            return;
        }
        if (syntax.Current.Root.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText.Equals(action, StringComparison.OrdinalIgnoreCase)) is { } method)
        {
            Editors.CodeEditor.GoTo(Editors.Active.Text.Snapshot.GetPosition(method.Identifier.SpanStart));
        }
    }
}
