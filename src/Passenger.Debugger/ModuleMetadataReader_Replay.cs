using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Passenger.Core;

namespace Passenger.Debugger;

/// <summary>What following a recorded call's code asks of its metadata.</summary>
public partial class ModuleMetadataReader
{
    /// <summary>A method's locals' signature, as built.</summary>
    internal StandaloneSignatureHandle LocalSignature(int methodToken) => Body(methodToken, null)?.LocalSignature ?? default;

    /// <summary>Whether a Hot Reload update gave a method another body.</summary>
    internal bool WasChanged(int methodToken) => GenerationOf(methodToken, null) > 0;

    internal bool IsConstructor(int methodToken) =>
        _peMetadataReader.GetString(_peMetadataReader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(methodToken)).Name) is ".ctor" or ".cctor";

    /// <summary>What a method's lines need of what its code reads, by its symbols as built.</summary>
    internal RecorderLayout.Told Told(int methodToken)
    {
        if (_pdbMetadataReader is not { } pdb || MetadataTokens.GetRowNumber(MetadataTokens.MethodDefinitionHandle(methodToken)) is var row && row > pdb.GetTableRowCount(TableIndex.MethodDebugInformation))
        {
            return RecorderLayout.Told.All;
        }
        _named ??= [.. pdb.LocalScopes.Select(pdb.GetLocalScope).Where(scope => scope.GetLocalVariables().Count > 0).Select(scope => MetadataTokens.GetRowNumber(scope.Method))];
        return _named.Contains(row) ? RecorderLayout.Told.All
            : pdb.GetMethodDebugInformation(MetadataTokens.MethodDebugInformationHandle(row)).GetSequencePoints().Where(point => !point.IsHidden).Take(2).Count() < 2
                ? RecorderLayout.Told.Nothing : RecorderLayout.Told.Ways;
    }

    /// <summary>The rows of the methods with a local that has a name.</summary>
    private HashSet<int>? _named;

    /// <summary>Whether a method is an iterator's whose finallies are methods of their own.</summary>
    internal bool HasFinallyApart(int methodToken) =>
        _peMetadataReader.GetTypeDefinition(_peMetadataReader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(methodToken)).GetDeclaringType()).GetMethods()
            .Any(method => _peMetadataReader.GetString(_peMetadataReader.GetMethodDefinition(method).Name).StartsWith("<>m__Finally", StringComparison.Ordinal));

    /// <summary>Whether a call's token is of a method this module declares, one given type arguments or of a type given some too.</summary>
    internal bool IsOwnMethod(int token)
    {
        EntityHandle called = MetadataTokens.EntityHandle(token);
        if (called.Kind == HandleKind.MethodSpecification)
        {
            called = _peMetadataReader.GetMethodSpecification((MethodSpecificationHandle)called).Method;
        }
        if (called.Kind != HandleKind.MemberReference || _peMetadataReader.GetMemberReference((MemberReferenceHandle)called).Parent is not { Kind: HandleKind.TypeSpecification } parent)
        {
            return called.Kind == HandleKind.MethodDefinition;
        }
        BlobReader type = _peMetadataReader.GetBlobReader(_peMetadataReader.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);
        return type.ReadSignatureTypeCode() == SignatureTypeCode.GenericTypeInstance && type.ReadByte() != 0 && type.ReadTypeHandle().Kind == HandleKind.TypeDefinition;
    }

    /// <summary>Whether a method, or the type it is of, takes type arguments.</summary>
    internal bool IsGeneric(int methodToken)
    {
        MethodDefinition method = _peMetadataReader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(methodToken));
        return method.GetGenericParameters().Count > 0 || _peMetadataReader.GetTypeDefinition(method.GetDeclaringType()).GetGenericParameters().Count > 0;
    }

    /// <summary>Whether a field's value never changes once its object is made: a readonly one, or one the compiler made for itself.
    /// The recorder hands every other's over as it is read (reads.rs, field_of).</summary>
    internal bool IsFixed(int fieldToken)
    {
        EntityHandle handle = MetadataTokens.EntityHandle(fieldToken);
        if (handle.Kind != HandleKind.FieldDefinition)
        {
            return false;
        }
        FieldDefinition field = _peMetadataReader.GetFieldDefinition((FieldDefinitionHandle)handle);
        return field.Attributes.HasFlag(System.Reflection.FieldAttributes.InitOnly);
    }

    /// <summary>Whether a type is one of this module's the compiler keeps what lambdas take of their method in.</summary>
    internal bool IsClosure(EntityHandle type) => type.Kind == HandleKind.TypeDefinition && !type.IsNil && IsClosure(_peMetadataReader, type);

    /// <summary>Whether no code but a method's sets a field of its lambdas' object: none of the lambdas', of any method beside it.</summary>
    internal bool SetsAlone(int methodToken, int fieldToken)
    {
        EntityHandle field = MetadataTokens.EntityHandle(fieldToken);
        if (field.Kind != HandleKind.FieldDefinition)
        {
            return false;
        }
        TypeDefinitionHandle outer = _peMetadataReader.GetTypeDefinition(_peMetadataReader.GetFieldDefinition((FieldDefinitionHandle)field).GetDeclaringType()).GetDeclaringType();
        if (!_setByLambdas.TryGetValue(outer, out Dictionary<int, HashSet<int>>? set))
        {
            _setByLambdas[outer] = set = [];
            // An async lambda's code is in a type of its own, nested in the object's.
            foreach (TypeDefinitionHandle nested in outer.IsNil ? [] : NestedIn(outer))
            {
                foreach (int method in _peMetadataReader.GetTypeDefinition(nested).GetMethods().Select(each => MetadataTokens.GetToken(each)))
                {
                    set[method] = MethodIL(method, null) is not { } il ? [] : [.. ExpressionEvaluator.Cil.CilInstructionDecoder.Decode(il)
                        .Where(each => each.Code is ILOpCode.Stfld or ILOpCode.Ldflda).Select(each => each.Token)];
                }
            }
        }
        return set.All(of => of.Key == methodToken || !of.Value.Contains(fieldToken));
    }

    private IEnumerable<TypeDefinitionHandle> NestedIn(TypeDefinitionHandle type) =>
        _peMetadataReader.GetTypeDefinition(type).GetNestedTypes().SelectMany(nested => NestedIn(nested).Prepend(nested));

    /// <summary>The fields each method of a type's nested types sets or takes the address of, by the type.</summary>
    private readonly Dictionary<TypeDefinitionHandle, Dictionary<int, HashSet<int>>> _setByLambdas = [];

    /// <summary>Whether a type this module defines is a ref struct.</summary>
    internal bool IsRefStruct(int typeToken) =>
        HasAttribute(_peMetadataReader, _peMetadataReader.GetTypeDefinition(MetadataTokens.TypeDefinitionHandle(typeToken)).GetCustomAttributes(), RefStruct);

    private static readonly string[] RefStruct = ["System.Runtime.CompilerServices.IsByRefLikeAttribute"];
}
