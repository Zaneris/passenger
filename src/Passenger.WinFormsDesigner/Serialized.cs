using System.CodeDom;
using System.ComponentModel;
using System.ComponentModel.Design;
using System.ComponentModel.Design.Serialization;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>What the surface holds as code, as the classic designer would write its InitializeComponent: Windows Forms' own
/// serializers (the root's type serializer, each component's, the designers' shadowed properties) asked for the class, each
/// statement keyed as Passenger's reader keys the file's, so a change between two of these is placed where the file writes it;
/// and the .resx files they wrote with it by culture (the form's own empty), as the session's end writes them.</summary>
internal sealed record Serialized(DesignCode Code, IReadOnlyDictionary<string, string> Resources)
{
    public static Serialized Of(IDesignerHost host, CodeText text, FormResources resources)
    {
        DesignerSerializationManager manager = new(host);
        if (resources.Localizer is { } localizer)
        {
            ((IDesignerSerializationManager)manager).AddSerializationProvider(localizer);
        }
        CodeTypeDeclaration declared;
        resources.Taken();
        using (manager.CreateSession())
        {
            if (manager.GetSerializer(host.RootComponent.GetType(), typeof(TypeCodeDomSerializer)) is not TypeCodeDomSerializer serializer)
            {
                throw new DesignerException(DesignerSays.NoSerializer(host.RootComponent.GetType().Name));
            }
            declared = serializer.Serialize(manager, host.RootComponent, host.Container.Components);
            if (manager.Errors.Count > 0)
            {
                throw new DesignerException(DesignerSays.CodeUnwritten(string.Join("; ", manager.Errors.Cast<object>().Select(e => e is Exception error ? error.Message : e.ToString()))));
            }
        }
        Dictionary<string, string> written = resources.Taken();
        CodeMemberMethod method = declared.Members.OfType<CodeMemberMethod>().FirstOrDefault(m => m.Name == "InitializeComponent")
            ?? throw new DesignerException(DesignerSays.NoInitializeWritten);
        HashSet<string> fields = [.. declared.Members.OfType<CodeMemberField>().Select(f => f.Name)];
        List<DesignLine> lines = [];
        string? section = null;
        string? heading = null;
        foreach (CodeStatement statement in method.Statements)
        {
            if (statement is CodeCommentStatement { Comment.Text: var comment })
            {
                // The serializer heads each component's statements with its name between two empty comments.
                if (comment.Trim() is { Length: > 0 } name)
                {
                    heading = name;
                }
                continue;
            }
            if (statement is CodeAssignStatement { Left: CodePropertyReferenceExpression { PropertyName: "Enabled" or "Visible", TargetObject: var owner }, Right: CodePrimitiveExpression { Value: true } }
                && ComponentOf(host, owner) is System.Windows.Forms.Control or System.Windows.Forms.ToolStripItem)
            {
                // A control designer's shadow asks for its default; a timer's Enabled, whose default is false, is kept.
                continue;
            }
            DesignerStatement neutral = Neutral(statement, fields);
            // A nested component's heading (a split container's panel) stands only over what is its own.
            if (heading is not null && (!heading.Contains('.') || $"{neutral.Target}.{neutral.Member}".StartsWith($"{heading}.", StringComparison.Ordinal)))
            {
                section = heading;
            }
            heading = null;
            lines.Add(new DesignLine(neutral, section, text.Statement(statement), text.Exact(statement), [.. Names(statement).Distinct(StringComparer.Ordinal)]));
        }
        return new Serialized(new DesignCode(lines, [.. declared.Members.OfType<CodeMemberField>().Select(f => new DesignField(f.Name, text.Field(f)))]), written);
    }

    /// <summary>The object a statement's target names: the root, a component by its field, or a property of either (a split
    /// container's panel); null for anything else.</summary>
    private static object? ComponentOf(IDesignerHost host, CodeExpression target) => target switch
    {
        CodeThisReferenceExpression => host.RootComponent,
        CodeFieldReferenceExpression { TargetObject: CodeThisReferenceExpression, FieldName: var field } => host.Container.Components[field],
        CodePropertyReferenceExpression { TargetObject: var owner, PropertyName: var property } when ComponentOf(host, owner) is { } holder =>
            TypeDescriptor.GetProperties(holder)[property]?.GetValue(holder),
        _ => null,
    };

    /// <summary>A statement as Passenger's reader reads the same code, as far as its key needs: what it does to which
    /// component's which member, a call's components, a hook's method.</summary>
    private static DesignerStatement Neutral(CodeStatement statement, HashSet<string> fields)
    {
        switch (statement)
        {
            case CodeAssignStatement { Left: CodeFieldReferenceExpression { TargetObject: CodeThisReferenceExpression, FieldName: var field } } when fields.Contains(field):
                return new DesignerStatement(DesignerAct.Create, field, null, 0);
            case CodeAssignStatement { Left: var left } when Path(left) is { } path:
                return Of(DesignerAct.Assign, path, fields);
            case CodeAttachEventStatement { Event: var hooked, Listener: var listener } when Path(hooked.TargetObject) is { } on:
                return Of(DesignerAct.Hook, [.. on, hooked.EventName], fields) with
                {
                    Value = new DesignerValue(DesignerValueKinds.Name) { Name = listener is CodeDelegateCreateExpression { MethodName: var handler } ? handler : null },
                };
            case CodeExpressionStatement { Expression: CodeMethodInvokeExpression { Method: var method, Parameters: var parameters } }
                when (method.TargetObject is CodeCastExpression { Expression: var cast } ? Path(cast) : Path(method.TargetObject)) is { } target:
                return Of(DesignerAct.Call, [.. target, method.MethodName], fields) with
                {
                    Arguments = [.. parameters.Cast<CodeExpression>().Select(p => p is CodeThisReferenceExpression ? new DesignerValue(DesignerValueKinds.Name) { Name = "this" }
                        : (Path(p) ?? Static(p)) is [.., var last] ? new DesignerValue(DesignerValueKinds.Name) { Name = last }
                        : new DesignerValue(DesignerValueKinds.Unread))],
                };
            case CodeVariableDeclarationStatement local:
                return new DesignerStatement(DesignerAct.Other, local.Name, null, 0);
        }
        return new DesignerStatement(DesignerAct.Other, string.Empty, null, 0);
    }

    /// <summary>A static member's name (an enum's member), which the reader reads as a name too; null for anything else.</summary>
    private static List<string>? Static(CodeExpression expression) => expression switch
    {
        CodeFieldReferenceExpression { TargetObject: CodeTypeReferenceExpression, FieldName: var field } => [field],
        CodePropertyReferenceExpression { TargetObject: CodeTypeReferenceExpression, PropertyName: var property } => [property],
        _ => null,
    };

    /// <summary>The components and locals a statement or a value names.</summary>
    private static IEnumerable<string> Names(CodeObject? code) => code switch
    {
        CodeAssignStatement assigned => [.. Names(assigned.Left), .. Names(assigned.Right)],
        CodeAttachEventStatement hooked => Names(hooked.Event.TargetObject),
        CodeExpressionStatement { Expression: var expression } => Names(expression),
        CodeVariableDeclarationStatement local => [local.Name, .. Names(local.InitExpression)],
        CodeFieldReferenceExpression { TargetObject: CodeThisReferenceExpression, FieldName: var field } => [field],
        CodeFieldReferenceExpression field => Names(field.TargetObject),
        CodePropertyReferenceExpression property => Names(property.TargetObject),
        CodeVariableReferenceExpression variable => [variable.VariableName],
        CodeMethodInvokeExpression call => [.. Names(call.Method.TargetObject), .. Names(call.Parameters)],
        CodeObjectCreateExpression made => Names(made.Parameters),
        CodeArrayCreateExpression array => Names(array.Initializers),
        CodeCastExpression cast => Names(cast.Expression),
        CodeBinaryOperatorExpression operation => [.. Names(operation.Left), .. Names(operation.Right)],
        CodeIndexerExpression indexed => [.. Names(indexed.TargetObject), .. Names(indexed.Indices)],
        CodeArrayIndexerExpression indexed => [.. Names(indexed.TargetObject), .. Names(indexed.Indices)],
        _ => [],
    };

    private static IEnumerable<string> Names(CodeExpressionCollection expressions) => expressions.Cast<CodeExpression>().SelectMany(Names);

    private static DesignerStatement Of(DesignerAct act, IReadOnlyList<string> path, HashSet<string> fields) =>
        fields.Contains(path[0]) && path.Count > 1
            ? new DesignerStatement(act, path[0], string.Join('.', path.Skip(1)), 0)
            : new DesignerStatement(act, string.Empty, string.Join('.', path), 0);

    /// <summary>The names an expression reads, outermost first, the class itself left out; null for one that is no chain of
    /// names (a call's result, a new object).</summary>
    private static List<string>? Path(CodeExpression? expression) => expression switch
    {
        null or CodeThisReferenceExpression => [],
        CodeFieldReferenceExpression field when Path(field.TargetObject) is { } on => [.. on, field.FieldName],
        CodePropertyReferenceExpression property when Path(property.TargetObject) is { } on => [.. on, property.PropertyName],
        CodeVariableReferenceExpression variable => [variable.VariableName],
        _ => null,
    };
}
