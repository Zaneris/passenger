using System.Collections.Immutable;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Passenger.Core;
using Passenger.Debugger.ExpressionEvaluator.Cil;

namespace Passenger.Debugger;

/// <summary>What a method's IL calls between two offsets, for the values a step's calls return and for Smart Step Into:
/// each call, object creation and delegate made of a method (a lambda's body, a method group), with what it names.</summary>
public partial class ModuleMetadataReader
{
    internal enum CallKind
    {
        Call,
        NewObject,

        /// <summary>A delegate made of a method (ldftn, ldvirtftn): what runs when the delegate is invoked.</summary>
        Delegate,
    }

    /// <summary>A call at an IL offset and the token (a MethodDef, MemberRef or MethodSpec) it names.</summary>
    internal readonly record struct CallSite(int Offset, CallKind Kind, int Token);

    /// <summary>A called method as its token names it: its name, its declaring type's (simple) name, and its parameters'
    /// and return type's, as a C# reader writes them; and the type its code is written in, past the closures the compiler
    /// keeps a lambda in (<see cref="IsClosure"/>).</summary>
    internal sealed record CalledMethod(string Name, string? DeclaringType, IReadOnlyList<string> Parameters, string ReturnType, string? WrittenIn);

    /// <summary>The calls in [start, end) of a method's IL, in IL order: the order they run, within a statement. None for
    /// a module with no image (one emitted as the program runs).</summary>
    internal IReadOnlyList<CallSite> CallSites(int methodToken, int start, int end, int? version = null)
    {
        if (MethodIL(methodToken, version) is not { } il)
        {
            return [];
        }
        List<CallSite> calls = [];
        foreach (CilInstruction instruction in CilInstructionDecoder.Decode(il))
        {
            if (instruction.Offset < start || instruction.Offset >= end)
            {
                continue;
            }
            CallKind? kind = instruction.Code switch
            {
                ILOpCode.Call or ILOpCode.Callvirt => CallKind.Call,
                ILOpCode.Newobj => CallKind.NewObject,
                ILOpCode.Ldftn or ILOpCode.Ldvirtftn => CallKind.Delegate,
                _ => null,
            };
            if (kind is { } found)
            {
                calls.Add(new CallSite(instruction.Offset, found, instruction.Token));
            }
        }
        return calls;
    }

    /// <summary>An await of a call's value: the call awaited, with its token, the call giving what the await gives (its
    /// awaiter's GetResult; none for the runtime's await helper, as what it gives after a wait is in no place the runtime
    /// reads), and the ConfigureAwait between them, if one is.</summary>
    internal readonly record struct AwaitedCall(int Awaited, int AwaitedToken, int? Giving, int? Configured);

    /// <summary>The awaits in [start, end) of a method's IL whose awaitable is a call's value, in IL order: that call right
    /// before the await's GetAwaiter (or the runtime's await helper), past a ConfigureAwait and a struct's store and load.</summary>
    internal IReadOnlyList<AwaitedCall> AwaitedCalls(int methodToken, int start, int end, int? version = null)
    {
        if (MethodIL(methodToken, version) is not { } il)
        {
            return [];
        }
        IReadOnlyList<CilInstruction> code = CilInstructionDecoder.Decode(il);
        List<AwaitedCall> found = [];
        for (int at = 0; at < code.Count; at++)
        {
            CilInstruction awaiting = code[at];
            bool runtime = IsRuntimeAwait(awaiting);
            if (awaiting.Offset < start || awaiting.Offset >= end || !runtime && !IsCallOf(awaiting, "GetAwaiter"))
            {
                continue;
            }
            int before = Unstored(code, at - 1);
            int? configured = null;
            if (before >= 0 && IsCallOf(code[before], "ConfigureAwait"))
            {
                configured = code[before].Offset;
                before = Unstored(code, before - 1 - (before > 0 && code[before - 1].Code is >= ILOpCode.Ldc_i4_0 and <= ILOpCode.Ldc_i4 ? 1 : 0));
            }
            if (before < 0 || code[before].Code is not (ILOpCode.Call or ILOpCode.Callvirt) || code[before].Offset < start)
            {
                continue;
            }
            int? giving = null;
            for (int next = at + 1; !runtime && giving is null && next < code.Count && code[next].Offset < end; next++)
            {
                giving = IsCallOf(code[next], "GetResult") ? code[next].Offset : null;
            }
            found.Add(new AwaitedCall(code[before].Offset, code[before].Token, giving, configured));
        }
        return found;

        bool IsCallOf(CilInstruction instruction, string name) =>
            instruction.Code is ILOpCode.Call or ILOpCode.Callvirt && DescribeCall(instruction.Token)?.Name == name;
    }

    /// <summary>The instruction a struct's value comes from, from the one at <paramref name="at"/>: past a load of a local's
    /// address right after its store, as C# keeps an awaitable struct to call its methods.</summary>
    private static int Unstored(IReadOnlyList<CilInstruction> code, int at)
    {
        if (at >= 1 && code[at].Code is ILOpCode.Ldloca or ILOpCode.Ldloca_s && StoredLocal(code[at - 1]) == code[at].Index)
        {
            return at - 2;
        }
        return at;

        static int? StoredLocal(CilInstruction instruction) => instruction.Code switch
        {
            ILOpCode.Stloc_0 => 0,
            ILOpCode.Stloc_1 => 1,
            ILOpCode.Stloc_2 => 2,
            ILOpCode.Stloc_3 => 3,
            ILOpCode.Stloc or ILOpCode.Stloc_s => instruction.Index,
            _ => null,
        };
    }

    /// <summary>What a call's token names; null for a token of another kind.</summary>
    internal CalledMethod? DescribeCall(int token)
    {
        EntityHandle handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind == HandleKind.MethodSpecification)
        {
            handle = _peMetadataReader.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        }
        switch (handle.Kind)
        {
            case HandleKind.MethodDefinition:
            {
                MethodDefinition method = _peMetadataReader.GetMethodDefinition((MethodDefinitionHandle)handle);
                MethodSignature<string> signature = method.DecodeSignature(CallLabelProvider.Instance, null);
                TypeDefinitionHandle written = method.GetDeclaringType();
                while (IsClosure(_peMetadataReader, written) && _peMetadataReader.GetTypeDefinition(written).GetDeclaringType() is { IsNil: false } outer)
                {
                    written = outer;
                }
                return new CalledMethod(MethodName(MetadataTokens.MethodDefinitionHandle(token & 0x00FF_FFFF)), MetadataTypeNames.WithoutArity(GetTypeName(method.GetDeclaringType()).Name), signature.ParameterTypes,
                    signature.ReturnType, MetadataTypeNames.WithoutArity(GetTypeName(written).Name));
            }
            case HandleKind.MemberReference:
            {
                MemberReference member = _peMetadataReader.GetMemberReference((MemberReferenceHandle)handle);
                if (member.GetKind() != MemberReferenceKind.Method)
                {
                    return null;
                }
                MethodSignature<string> signature = member.DecodeMethodSignature(CallLabelProvider.Instance, null);
                string? declaring = member.Parent.Kind switch
                {
                    HandleKind.TypeDefinition => MetadataTypeNames.WithoutArity(GetTypeName((TypeDefinitionHandle)member.Parent).Name),
                    HandleKind.TypeReference => MetadataTypeNames.WithoutArity(GetTypeName((TypeReferenceHandle)member.Parent).Name),
                    HandleKind.TypeSpecification => _peMetadataReader.GetTypeSpecification((TypeSpecificationHandle)member.Parent).DecodeSignature(CallLabelProvider.Instance, null),
                    _ => null,
                };
                return new CalledMethod(_peMetadataReader.GetString(member.Name), declaring, signature.ParameterTypes, signature.ReturnType, declaring);
            }
            default:
                return null;
        }
    }

    /// <summary>A method's sequence points that show a line, in IL order.</summary>
    internal IReadOnlyList<Point> VisibleSequencePoints(int methodToken, int? version = null) =>
        [.. Points(methodToken, version).Where(point => !point.IsHidden).OrderBy(point => point.Offset)];

    /// <summary>The file a sequence point of a method is in.</summary>
    internal static string? DocumentOf(Point point) => point.Document;

    /// <summary>The MoveNext an async or iterator method's state machine runs its body in, found by the attribute the
    /// compiler puts on the method; null for a method without one.</summary>
    internal int? GetStateMachineMoveNextToken(int kickoffMethodToken)
    {
        MethodDefinition kickoff = _peMetadataReader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(kickoffMethodToken));
        TypeDefinition declaringType = _peMetadataReader.GetTypeDefinition(kickoff.GetDeclaringType());
        foreach (TypeDefinitionHandle stateMachineHandle in declaringType.GetNestedTypes())
        {
            if (!kickoff.GetCustomAttributes().Any(attribute => StateMachineAttributeMatches(attribute, stateMachineHandle)))
            {
                continue;
            }
            foreach (MethodDefinitionHandle methodHandle in _peMetadataReader.GetTypeDefinition(stateMachineHandle).GetMethods())
            {
                if (_peMetadataReader.GetString(_peMetadataReader.GetMethodDefinition(methodHandle).Name) == "MoveNext")
                {
                    return MetadataTokens.GetToken(methodHandle);
                }
            }
        }
        return null;
    }

    /// <summary>Types as a call's label shows them: C#'s keywords, other types by their simple name.</summary>
    private sealed class CallLabelProvider : ISignatureTypeProvider<string, object?>
    {
        public static CallLabelProvider Instance { get; } = new();

        public string GetArrayType(string elementType, ArrayShape shape) => $"{elementType}[{new string(',', shape.Rank - 1)}]";
        public string GetByReferenceType(string elementType) => "ref " + elementType;
        public string GetFunctionPointerType(MethodSignature<string> signature) => "delegate*";
        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => $"{genericType}<{string.Join(", ", typeArguments)}>";
        public string GetGenericMethodParameter(object? genericContext, int index) => index == 0 ? "T" : string.Create(CultureInfo.InvariantCulture, $"T{index + 1}");
        public string GetGenericTypeParameter(object? genericContext, int index) => index == 0 ? "T" : string.Create(CultureInfo.InvariantCulture, $"T{index + 1}");
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
        public string GetPinnedType(string elementType) => elementType;
        public string GetPointerType(string elementType) => elementType + "*";
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => PrimitiveTypes.Of(typeCode).CSharpName;
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => MetadataTypeNames.WithoutArity(reader.GetString(reader.GetTypeDefinition(handle).Name));
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => MetadataTypeNames.WithoutArity(reader.GetString(reader.GetTypeReference(handle).Name));
        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
    }
}
