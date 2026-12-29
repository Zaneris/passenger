using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;

namespace Passenger.Roslyn.Extension;

/// <summary>The actions, controllers and views a .NET Framework view names in strings (<c>Html.ActionLink("Pay", "Index", "Orders")</c>,
/// <c>Html.Partial("_Row")</c>, <c>Layout = "…"</c>), each with where its action or controller is declared, by what the call takes the
/// string for; and at a place in one, what may stand there.</summary>
public sealed class RazorViewNames : IExtensionWorkspaceMessageHandler<RazorViewNamesAsked, RazorViewNamesFound>
{
    public async Task<RazorViewNamesFound> ExecuteAsync(RazorViewNamesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await XamlCodeDocument.MakeAsync(context.Solution, message.Path, message.Code, cancellationToken).ConfigureAwait(false) is not { } made
            || await SyntaxReads.BoundAsync(made.Document, cancellationToken).ConfigureAwait(false) is not (var root, { } model))
        {
            return new RazorViewNamesFound([], []);
        }
        MvcNames read = new(context.Solution, model, cancellationToken);
        List<RazorViewName> names = [];
        List<string> offered = [];
        foreach (MvcName name in read.In(root, _ => (message.Controller, message.Area ?? string.Empty)))
        {
            if (made.WrittenAt(name.Start) is not int start || made.WrittenAt(Math.Max(name.Start, name.End)) is not int end)
            {
                continue;
            }
            names.Add(new RazorViewName(start, end, name.Kind, name.Value, name.Controller, name.Declared is null ? null : SymbolNames.Named(context.Solution, name.Declared), name.Missing) { Ids = [.. name.Ids] });
            if (message.At is { } at && start <= at && at <= end)
            {
                offered = [.. name.Offered()];
            }
        }
        return new RazorViewNamesFound(names, [.. offered.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)]);
    }
}
