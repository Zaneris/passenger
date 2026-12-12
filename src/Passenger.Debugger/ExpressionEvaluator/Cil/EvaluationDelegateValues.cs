using System.Reflection.Metadata;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger.ExpressionEvaluator.Cil;
internal sealed class EvaluationClosure(TypeDefinitionHandle type, MethodDefinitionHandle constructor)
{
    public TypeDefinitionHandle Type { get; } = type;
    public MethodDefinitionHandle Constructor { get; } = constructor;
    public Dictionary<FieldDefinitionHandle, ICilLocation> Fields { get; } = new();
    public Dictionary<FieldDefinitionHandle, ICilLocation> FieldBindings { get; } = new();
    public ICorDebugValue? MaterializedValue { get; set; }
}

internal sealed record EvaluationFunctionPointer(int MethodToken, ResolvedRuntimeMethod? RuntimeMethod = null);
internal sealed record EvaluationDelegate(EvaluationFunctionPointer Function, CilValue Target, ResolvedRuntimeType DelegateType);

/// <summary>A field of the evaluation's own that ldtoken names: the constants the compilation laid out for an array
/// initializer or a span, which the program never loads.</summary>
internal sealed record EvaluationFieldToken(FieldDefinitionHandle Field);

/// <summary>A typeof's System.Type, made in the program only where it reaches a call, the program's memory or the
/// answer (<see cref="Made"/> once it is); two compared with == or != are answered by their types alone.</summary>
internal sealed class EvaluationTypeObject(ResolvedCilType type)
{
    public ResolvedCilType Type { get; } = type;
    public CilValue? Made { get; set; }
}
