using System.CodeDom;

namespace Passenger.TextTemplates;

/// <summary>The class a run-time template is written as, given the writing of <see cref="Transformation"/>: its writer leaves the indent
/// out of the template's own text, so a class made again would print another text than the one Visual Studio made did.</summary>
internal static class IndentedClass
{
    private const string Ended = "endsWithNewline", Text = "textToAppend", Indented = "indented", Format = "format", Arguments = "args", Write = "Write", WriteLine = "WriteLine";

    private static readonly CodeExpression This = new CodeThisReferenceExpression();
    private static readonly CodeExpression Made = new CodePropertyReferenceExpression(This, "GenerationEnvironment");
    private static readonly CodeExpression Indent = new CodePropertyReferenceExpression(This, "CurrentIndent");
    private static readonly CodeExpression LineEnded = new CodeFieldReferenceExpression(This, Ended);
    private static readonly CodeExpression Given = new CodeArgumentReferenceExpression(Text);

    public static void Mend(CodeCompileUnit unit)
    {
        foreach (CodeTypeDeclaration type in unit.Namespaces.Cast<CodeNamespace>().SelectMany(n => n.Types.Cast<CodeTypeDeclaration>()).ToList())
        {
            CodeMemberMethod[] writes = [.. type.Members.OfType<CodeMemberMethod>().Where(m => m.Name is Write or WriteLine && m.Parameters.Count is 1 or 2)];
            if (writes.Length == 0)
            {
                continue;
            }
            type.Members.Add(new CodeMemberField(typeof(bool), Ended));
            foreach (CodeMemberMethod write in writes)
            {
                write.Statements.Clear();
                write.Statements.AddRange(write.Parameters.Count == 2 ? Formatted(write) : write.Name == Write ? Written() : Lined());
            }
        }
    }

    private static CodeStatementCollection Written()
    {
        CodeExpression lineBreak = new CodePrimitiveExpression("\n"), indented = new CodeVariableReferenceExpression(Indented);
        CodeStatement[] ending = [new CodeExpressionStatement(Call(Made, "Append", indented, new CodePrimitiveExpression(0), new CodeBinaryOperatorExpression(Length(indented), CodeBinaryOperatorType.Subtract, Length(Indent))))];
        return
        [
            new CodeConditionStatement(Call(new CodeTypeReferenceExpression(typeof(string)), nameof(string.IsNullOrEmpty), Given), new CodeMethodReturnStatement()),
            new CodeConditionStatement(new CodeBinaryOperatorExpression(new CodeBinaryOperatorExpression(Length(Made), CodeBinaryOperatorType.ValueEquality, new CodePrimitiveExpression(0)), CodeBinaryOperatorType.BooleanOr, LineEnded),
                new CodeExpressionStatement(Call(Made, "Append", Indent))),
            new CodeAssignStatement(LineEnded, Call(Given, nameof(string.EndsWith), lineBreak, new CodeFieldReferenceExpression(new CodeTypeReferenceExpression(new CodeTypeReference(typeof(StringComparison), CodeTypeReferenceOptions.GlobalReference)), nameof(StringComparison.Ordinal)))),
            new CodeVariableDeclarationStatement(typeof(string), Indented, Call(Given, nameof(string.Replace), lineBreak, Call(new CodeTypeReferenceExpression(typeof(string)), nameof(string.Concat), lineBreak, Indent))),
            new CodeConditionStatement(LineEnded, ending, [new CodeExpressionStatement(Call(Made, "Append", indented))]),
        ];
    }

    private static CodeStatementCollection Lined() =>
        [new CodeExpressionStatement(Call(This, Write, Given)), new CodeExpressionStatement(Call(Made, "AppendLine")), new CodeAssignStatement(LineEnded, new CodePrimitiveExpression(true))];

    private static CodeStatementCollection Formatted(CodeMemberMethod write) =>
        [new CodeExpressionStatement(Call(This, write.Name, Call(new CodeTypeReferenceExpression(typeof(string)), nameof(string.Format), new CodeArgumentReferenceExpression(Format), new CodeArgumentReferenceExpression(Arguments))))];

    private static CodePropertyReferenceExpression Length(CodeExpression of) => new(of, "Length");

    private static CodeMethodInvokeExpression Call(CodeExpression of, string method, params CodeExpression[] with) => new(of, method, with);
}
