using Passenger.Core;

namespace Passenger.App.DependencyMap;

/// <summary>The IDE's refactorings a class diagram runs on its chosen type or member: each the editor's own action, run at
/// the declaration as the editor runs it there, so the diagram is never a second way of changing code. Which it offers, in
/// its menu's order, what each acts on, and why one can't act on what is chosen.</summary>
public static class DiagramRefactorings
{
    /// <summary>The refactorings a diagram's type or member offers, each with what it acts on: Generate adds a type's
    /// members, Change Signature changes a method's parameters and type.</summary>
    private static readonly (string Action, DiagramTarget Target)[] Each =
    [
        (AppActions.Rename, DiagramTarget.TypeOrMember), (AppActions.ChangeSignature, DiagramTarget.Method), (AppActions.EncapsulateField, DiagramTarget.Field),
        (AppActions.Generate, DiagramTarget.Type), (AppActions.Move, DiagramTarget.Type), (AppActions.ExtractInterface, DiagramTarget.Type),
        (AppActions.PullMembersUp, DiagramTarget.Member), (AppActions.PushMembersDown, DiagramTarget.Member), (AppActions.SafeDelete, DiagramTarget.TypeOrMember),
    ];

    /// <summary>The refactorings offered, in the menu's order.</summary>
    public static readonly IReadOnlyList<string> Offered = [.. Each.Select(e => e.Action)];

    /// <summary>A refactoring's title, as its menus show it.</summary>
    public static Words TitleOf(string action) => action switch
    {
        AppActions.Rename => ActionTitles.Rename,
        AppActions.ChangeSignature => ActionTitles.ChangeSignature,
        AppActions.EncapsulateField => ActionTitles.EncapsulateField,
        AppActions.Generate => ActionTitles.Generate,
        AppActions.Move => ActionTitles.Move,
        AppActions.ExtractInterface => ActionTitles.ExtractInterface,
        AppActions.PullMembersUp => ActionTitles.PullMembersUp,
        AppActions.PushMembersDown => ActionTitles.PushMembersDown,
        _ => ActionTitles.SafeDelete,
    };

    /// <summary>Why a refactoring can't act on a diagram's node: it acts on another kind, or the type is no longer in the
    /// code; null where it can, its own checks left to it at the declaration.</summary>
    public static Words? WhyNot(string action, MapNode node)
    {
        DiagramTarget target = Each.First(e => e.Action == action).Target;
        if (!MapDiagram.Takes(target, node))
        {
            Words title = TitleOf(action).TrimmedEnd('…');
            return target switch
            {
                DiagramTarget.TypeOrMember => Refusals.DiagramTakesTypeOrMember(title),
                DiagramTarget.Type => Refusals.DiagramTakesType(title),
                DiagramTarget.Member => Refusals.DiagramTakesMember(title),
                DiagramTarget.Method => Refusals.DiagramTakesMethod(title),
                _ => Refusals.DiagramTakesField(title),
            };
        }
        return node.Given.Path is null ? Refusals.DiagramTypeNotInCode : null;
    }
}
