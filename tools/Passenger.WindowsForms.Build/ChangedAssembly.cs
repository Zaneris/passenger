using System.Collections.Immutable;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Passenger.WindowsForms.Build;

/// <summary>An assembly the build changed: its names, those of the updates applied to it since, and its helpers.</summary>
internal sealed class ChangedAssembly
{
    private readonly MetadataReader built;
    private readonly Helpers helpers;
    private readonly Dictionary<string, int> named;
    private ImmutableList<MetadataReader> applied = [];
    private MetadataReader? pending;

    private ChangedAssembly(string path, MetadataReader built, Helpers helpers)
    {
        (Path, this.built, this.helpers) = (path, built, helpers);
        named = Helpers.NamedBy(built);
    }

    public string Path { get; }

    /// <summary>The assembly at a path, where it is the module asked for and the build changed it, its helpers beside it.</summary>
    public static ChangedAssembly? Of(string path, Guid module)
    {
        string folder = System.IO.Path.GetDirectoryName(path)!;
        if (!File.Exists(System.IO.Path.Combine(folder, Helpers.FileName)))
        {
            return null;
        }
        try
        {
            using PEReader file = new(new MemoryStream(File.ReadAllBytes(path)));
            if (!file.HasMetadata)
            {
                return null;
            }
            MetadataReader metadata = MetadataReaderProvider.FromMetadataImage(file.GetMetadata().GetContent()).GetMetadataReader();
            // The first is there whatever the calls go to; another only where the app has it.
            IEnumerable<string> helpers = Helpers.In(metadata).Append(Helpers.Assembly).Distinct().OrderBy(name => name.Length).Select(name => System.IO.Path.Combine(folder, name + ".dll"));
            return metadata.GetGuid(metadata.GetModuleDefinition().Mvid) == module && Helpers.AreIn(metadata) ? new ChangedAssembly(path, metadata, Helpers.Of(string.Join(Helpers.Between, helpers))) : null;
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }

    public void Commit()
    {
        if (pending is { } taken)
        {
            applied = applied.Add(taken);
            pending = null;
        }
    }

    public void Discard() => pending = null;

    /// <summary>An update's code with each call a helper stands in for going to it.</summary>
    /// <exception cref="EditException">It can't be told for certain what the code calls, or a call has nothing to go to.</exception>
    public byte[] Through(ImmutableArray<byte> metadata, ImmutableArray<byte> code)
    {
        byte[] update = [.. code];
        try
        {
            Swap(metadata, update);
        }
        catch (Exception unread) when (unread is BadImageFormatException or ArgumentException or InvalidOperationException or IndexOutOfRangeException or NotSupportedException or OverflowException)
        {
            throw new EditException(unread.Message);
        }
        return update;
    }

    private void Swap(ImmutableArray<byte> metadata, byte[] update)
    {
        MetadataReader delta = MetadataReaderProvider.FromMetadataImage(metadata).GetMetadataReader();
        CheckFollows(delta);
        Generations all = new([built, .. applied, delta]);
        Dictionary<int, (Helpers.Helper, bool)?> seen = [];
        foreach (MethodDefinition method in delta.MethodDefinitions.Select(delta.GetMethodDefinition).Where(method => method.RelativeVirtualAddress != 0))
        {
            (int start, int length) = BodyAt(update, method.RelativeVirtualAddress);
            byte[] code = update.AsSpan(start, length).ToArray();
            foreach ((int at, System.Reflection.Emit.OpCode does, _, Helpers.Helper helper) in Swaps.In(code, Helped))
            {
                Swaps.Swap(update.AsSpan(start, length), at, does, named.TryGetValue(helper.Written, out int number) ? number : throw new EditException($"nothing names {helper.Member}"));
            }
        }
        pending = delta;

        (Helpers.Helper, bool)? Helped(int token)
        {
            if (!seen.TryGetValue(token, out (Helpers.Helper, bool)? found))
            {
                seen[token] = found = all.Of(token) is var (member, isStatic) && helpers.InsteadOf.TryGetValue(member, out Helpers.Helper? helper) ? (helper, isStatic) : null;
            }
            return found;
        }
    }

    /// <summary>What an update names of other assemblies it always adds: rows that are not the very next ones were numbered after
    /// another assembly's, or after an update that is missing here, and would be read as names they are not.</summary>
    private void CheckFollows(MetadataReader delta)
    {
        TableIndex[] names = [TableIndex.AssemblyRef, TableIndex.TypeRef, TableIndex.MemberRef, TableIndex.TypeSpec, TableIndex.MethodSpec];
        Dictionary<TableIndex, int> last = names.ToDictionary(table => table, table => applied.Prepend(built).Sum(each => each.GetTableRowCount(table)));
        foreach (EntityHandle row in delta.GetEditAndContinueMapEntries())
        {
            if (MetadataTokens.TryGetTableIndex(row.Kind, out TableIndex table) && last.TryGetValue(table, out int before) && (last[table] = MetadataTokens.GetRowNumber(row)) != before + 1)
            {
                throw new EditException(string.Create(CultureInfo.InvariantCulture, $"it numbers its names after {MetadataTokens.GetRowNumber(row) - 1} of {table}, not after the {before} there are"));
            }
        }
    }

    /// <summary>Where a method's code is in an update's, past its header (ECMA-335, II.25.4).</summary>
    private static (int Start, int Length) BodyAt(byte[] update, int at)
    {
        const int Format = 3, Tiny = 2, Fat = 3, FatHeader = 12, LengthAt = 4;
        return (update[at] & Format) switch
        {
            Tiny => (at + 1, update[at] >> Tiny),
            Fat => (at + FatHeader, BitConverter.ToInt32(update, at + LengthAt)),
            _ => throw new BadImageFormatException("a method's code has no header"),
        };
    }
}

/// <summary>An assembly's names across the updates applied to it, each numbered after those before it.</summary>
internal sealed class Generations(IReadOnlyList<MetadataReader> all) : Names
{
    private readonly MetadataAggregator numbers = new(all[0], [.. all.Skip(1)]);

    /// <summary>The method of another assembly a number names, and whether it is static; null for anything else.</summary>
    public (string Member, bool IsStatic)? Of(int token)
    {
        if (MetadataTokens.EntityHandle(token) is not { Kind: HandleKind.MemberReference } handle)
        {
            return null;
        }
        (MetadataReader reader, Handle row) = In(handle);
        MemberReference member = reader.GetMemberReference((MemberReferenceHandle)row);
        if (member.Parent.Kind != HandleKind.TypeReference)
        {
            return null;
        }
        BlobReader signature = Blob(member.Signature);
        if (signature.ReadSignatureHeader().Kind != SignatureKind.Method)
        {
            return null;
        }
        signature.Reset();
        MethodSignature<string> read = new SignatureDecoder<string, object?>(this, reader, null).DecodeMethodSignature(ref signature);
        return (Members.Written(Reference((TypeReferenceHandle)member.Parent), Text(member.Name), read.ParameterTypes, read.Header.IsInstance), !read.Header.IsInstance);
    }

    public override string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => Reference(handle);

    /// <summary>A type of the assembly's own, which no helper's member names.</summary>
    public override string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => "own";

    public override string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte rawTypeKind)
    {
        (MetadataReader home, Handle row) = In(handle);
        BlobReader signature = Blob(home.GetTypeSpecification((TypeSpecificationHandle)row).Signature);
        return new SignatureDecoder<string, object?>(this, home, context).DecodeType(ref signature);
    }

    private string Reference(TypeReferenceHandle handle)
    {
        (MetadataReader reader, Handle row) = In(handle);
        TypeReference type = reader.GetTypeReference((TypeReferenceHandle)row);
        return type.ResolutionScope.Kind == HandleKind.TypeReference ? $"{Reference((TypeReferenceHandle)type.ResolutionScope)}+{Text(type.Name)}"
            : type.Namespace.IsNil ? Text(type.Name) : $"{Text(type.Namespace)}.{Text(type.Name)}";
    }

    private (MetadataReader Reader, Handle Row) In(Handle handle)
    {
        Handle row = numbers.GetGenerationHandle(handle, out int generation);
        return (all[generation], row);
    }

    private string Text(StringHandle handle)
    {
        (MetadataReader reader, Handle row) = In(handle);
        return reader.GetString((StringHandle)row);
    }

    private BlobReader Blob(BlobHandle handle)
    {
        (MetadataReader reader, Handle row) = In(handle);
        return reader.GetBlobReader((BlobHandle)row);
    }
}
