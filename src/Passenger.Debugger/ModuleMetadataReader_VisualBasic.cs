using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

public partial class ModuleMetadataReader
{
    /// <summary>Visual Basic among the languages a PDB's documents are of.</summary>
    internal static readonly Guid VisualBasic = new("3a12d0b8-c26c-11d0-b442-00a0244a1dd2");

    private readonly Dictionary<MethodDefinitionHandle, string> _visualBasicLambdas = [];

    /// <summary>Whether a PDB is of Visual Basic code, by the language of its documents.</summary>
    internal static bool IsVisualBasic(MetadataReader pdb) =>
        pdb.Documents.Select(document => pdb.GetDocument(document).Language).FirstOrDefault(language => !language.IsNil) is { IsNil: false } language && pdb.GetGuid(language) == VisualBasic;

    /// <summary>A method's name in metadata, but a Visual Basic lambda's as the C# compiler names one
    /// (<c>&lt;AddLine&gt;b__</c>), by the method its lines lie in, which Visual Basic's own (<c>_Lambda$__0</c>) does not say;
    /// that one where no symbols place it.</summary>
    internal string MethodName(MethodDefinitionHandle handle)
    {
        MethodDefinition method = _peMetadataReader.GetMethodDefinition(handle);
        string name = _peMetadataReader.GetString(method.Name);
        if (!MadeName.IsVisualBasicLambda(name))
        {
            return name;
        }
        if (!_visualBasicLambdas.TryGetValue(handle, out string? named))
        {
            _visualBasicLambdas[handle] = named = MethodAround(handle, method.GetDeclaringType()) is { } around ? $"<{around}>b__" : name;
        }
        return named;
    }

    /// <summary>How many type parameters the type a method is of has.</summary>
    internal int TypeArityOf(int methodToken) =>
        _peMetadataReader.GetTypeDefinition(_peMetadataReader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(methodToken & 0x00FF_FFFF)).GetDeclaringType()).GetGenericParameters().Count;

    /// <summary>The Static locals a Visual Basic method declares, each the field of its type the compiler keeps it in, its name
    /// and whether it is shared; none for any other method.</summary>
    internal IReadOnlyList<(mdFieldDef Field, string Name, bool Shared)> StaticLocalsOf(int methodToken)
    {
        MethodDefinition method = _peMetadataReader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(methodToken & 0x00FF_FFFF));
        string? declares = null;
        byte[] signature = [];
        List<(mdFieldDef, string, bool)> found = [];
        foreach (FieldDefinitionHandle handle in _peMetadataReader.GetTypeDefinition(method.GetDeclaringType()).GetFields())
        {
            FieldDefinition field = _peMetadataReader.GetFieldDefinition(handle);
            if (!_peMetadataReader.StringComparer.StartsWith(field.Name, MadeName.StaticLocalPrefix))
            {
                continue;
            }
            if (declares is null)
            {
                declares = _peMetadataReader.GetString(method.Name);
                signature = _peMetadataReader.GetBlobBytes(method.Signature);
            }
            if (MadeName.StaticLocal(_peMetadataReader.GetString(field.Name), declares, signature) is { } name)
            {
                found.Add((MetadataTokens.GetToken(handle), name, (field.Attributes & System.Reflection.FieldAttributes.Static) != 0));
            }
        }
        return found;
    }

    /// <summary>The Static locals a method declares (<see cref="StaticLocalsOf"/>), each with its field's name.</summary>
    internal IReadOnlyList<(string Name, string Field, bool Shared)> StaticLocalsIn(int methodToken) =>
        [.. StaticLocalsOf(methodToken).Select(local => (local.Name, FieldName(local.Field)!, local.Shared))];

    /// <summary>The name of the method written around a lambda, of the type its closure is kept in: the one whose lines, its
    /// state machine's where it has one, hold the lambda's most narrowly; null where none does.</summary>
    private string? MethodAround(MethodDefinitionHandle lambda, TypeDefinitionHandle closure)
    {
        if (VisibleSequencePoints(MetadataTokens.GetToken(lambda)) is not [{ } first, ..])
        {
            return null;
        }
        TypeDefinitionHandle written = closure;
        while (IsClosure(_peMetadataReader, written) && _peMetadataReader.GetTypeDefinition(written).GetDeclaringType() is { IsNil: false } outer)
        {
            written = outer;
        }
        (string Name, int Lines)? found = null;
        foreach (MethodDefinitionHandle each in _peMetadataReader.GetTypeDefinition(written).GetMethods())
        {
            string name = _peMetadataReader.GetString(_peMetadataReader.GetMethodDefinition(each).Name);
            int token = MetadataTokens.GetToken(each);
            Point[] points = [.. VisibleSequencePoints(GetStateMachineMoveNextToken(token) ?? token).Where(point => point.Document == first.Document)];
            if (MadeName.IsVisualBasicLambda(name) || points.Length == 0)
            {
                continue;
            }
            int from = points.Min(point => point.StartLine);
            int to = points.Max(point => point.EndLine);
            if (from <= first.StartLine && first.StartLine <= to && (found is not { } narrowest || to - from < narrowest.Lines))
            {
                found = (name, to - from);
            }
        }
        return found?.Name;
    }
}
