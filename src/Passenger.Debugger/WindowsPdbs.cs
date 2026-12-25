using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.CodeAnalysis.Debugging;
using Microsoft.DiaSymReader;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>A Windows PDB, as compilers before the portable format write one and .NET Framework's projects may still ask for,
/// made a portable one in memory, which everything that asks a module's symbols reads: its documents, statements, locals by
/// scope, and what an async method's or an iterator's state machine says of itself. Read by the symbol reader .NET
/// Framework itself brings on every Windows (diasymreader.dll), of the debugger's own processor. Constants, a type's
/// usings, and dynamic and tuple names are left out.</summary>
internal static class WindowsPdbs
{
    private static readonly Guid AsyncStepping = new("54FD2AC5-E925-401A-9C2A-F94F171072F8");
    private static readonly Guid HoistedScopes = new("6DA9A61E-F8C7-4874-BE62-68BC5630DF71");

    /// <summary>The symbol reader's class, CorSymReader_SxS.</summary>
    private const string SymbolReader = "0A3976C5-4529-4EF8-B0B0-42EED37082CD";

    /// <summary>The first bytes of a Windows PDB's file, a multi-stream file of pages.</summary>
    private static ReadOnlySpan<byte> Magic => "Microsoft C/C++ MSF 7.00\r\n\u001aDS\0\0\0"u8;

    /// <summary>A Windows PDB's symbols of an image, as a portable PDB of the image's own id; null where it is
    /// another build's, its id not the one the image names. Throws for one that is no Windows PDB, and what its reader refuses.</summary>
    [SupportedOSPlatform("windows")]
    public static ImmutableArray<byte>? Portable(byte[] pdb, PEReader image, Guid named)
    {
        if ((IdOf(pdb) ?? throw new BadImageFormatException()) != named)
        {
            return null;
        }
        MetadataReader reader = image.GetMetadataReader();
        ISymUnmanagedReader symbols = Reader(pdb, reader);
        MetadataBuilder made = new();
        Dictionary<string, ImportScopeHandle> imports = new(StringComparer.Ordinal);
        Dictionary<string, DocumentHandle> documents = new(StringComparer.Ordinal);
        List<(MethodDefinitionHandle Method, Guid Kind, BlobBuilder Blob)> custom = [];
        List<(MethodDefinitionHandle MoveNext, MethodDefinitionHandle Kickoff)> machines = [];
        foreach (MethodDefinitionHandle handle in reader.MethodDefinitions)
        {
            int token = MetadataTokens.GetToken(handle);
            MethodDefinition definition = reader.GetMethodDefinition(handle);
            if (symbols.GetMethod(token) is not { } method)
            {
                made.AddMethodDebugInformation(default, default);
                continue;
            }
            MethodBodyBlock body = image.GetMethodBody(definition.RelativeVirtualAddress);
            int signature = body.LocalSignature.IsNil ? 0 : MetadataTokens.GetRowNumber(body.LocalSignature);
            (DocumentHandle document, BlobHandle points) = Points(made, method, signature, documents);
            made.AddMethodDebugInformation(document, points);
            bool visualBasic = method.GetSequencePoints().FirstOrDefault().Document?.GetLanguage() == ModuleMetadataReader.VisualBasic;
            SortedDictionary<int, (int Start, int End)>? carried = visualBasic ? [] : null;
            AddScope(made, handle, method.GetRootScope(), visualBasic ? VisualBasicImportsOf(symbols, token, made, imports) : ImportsOf(symbols, token, made, imports),
                body.GetILBytes()!.Length, root: true, carried);
            if (carried is { Count: > 0 })
            {
                BlobBuilder scopes = new();
                for (int slot = 0; slot <= carried.Keys.Last(); slot++)
                {
                    (int from, int to) = carried.GetValueOrDefault(slot);
                    scopes.WriteUInt32((uint)from);
                    scopes.WriteUInt32((uint)(to - from));
                }
                custom.Add((handle, HoistedScopes, scopes));
            }
            byte[]? info = visualBasic ? null : CustomInfo(symbols, token);
            if (info is { Length: > 0 } && CustomDebugInfoReader.TryGetCustomDebugInfoRecord(info, CustomDebugInfoKind.StateMachineHoistedLocalScopes) is { IsDefault: false } hoisted)
            {
                BlobBuilder scopes = new();
                foreach (StateMachineHoistedLocalScope scope in CustomDebugInfoReader.DecodeStateMachineHoistedLocalScopesRecord(hoisted))
                {
                    scopes.WriteUInt32((uint)scope.StartOffset);
                    scopes.WriteUInt32((uint)scope.Length);
                }
                custom.Add((handle, HoistedScopes, scopes));
            }
            if (method.AsAsyncMethod() is { } awaits)
            {
                machines.Add((handle, (MethodDefinitionHandle)MetadataTokens.Handle(awaits.GetKickoffMethod())));
                BlobBuilder steps = new();
                steps.WriteUInt32((uint)(awaits.GetCatchHandlerILOffset() + 1));
                foreach (SymUnmanagedAsyncStepInfo step in awaits.GetAsyncStepInfos())
                {
                    steps.WriteUInt32((uint)step.YieldOffset);
                    steps.WriteUInt32((uint)step.ResumeOffset);
                    steps.WriteCompressedInteger(MetadataTokens.GetRowNumber((MethodDefinitionHandle)MetadataTokens.Handle(step.ResumeMethod)));
                }
                custom.Add((handle, AsyncStepping, steps));
            }
        }
        foreach ((MethodDefinitionHandle moveNext, MethodDefinitionHandle kickoff) in machines)
        {
            made.AddStateMachineMethod(moveNext, kickoff);
        }
        foreach ((MethodDefinitionHandle method, Guid kind, BlobBuilder blob) in custom)
        {
            made.AddCustomDebugInformation(method, made.GetOrAddGuid(kind), made.GetOrAddBlob(blob));
        }
        int[] rows = [.. Enumerable.Range(0, MetadataTokens.TableCount).Select(table => reader.GetTableRowCount((TableIndex)table))];
        BlobBuilder written = new();
        new PortablePdbBuilder(made, [.. rows], default, _ => new BlobContentId(named, 0)).Serialize(written);
        return written.ToImmutableArray();
    }

    /// <summary>The import scope of a method's usings, one within another as its namespaces lie, the innermost given. The
    /// outermost of all is the project's own and empty: a reader takes that one for no usings of a file's.</summary>
    private static ImportScopeHandle ImportsOf(ISymUnmanagedReader symbols, int method, MetadataBuilder made, Dictionary<string, ImportScopeHandle> known)
    {
        ImmutableArray<ImmutableArray<string>> groups = CustomDebugInfoReader.GetCSharpGroupedImportStrings(method, symbols, static (token, reader) => CustomInfo(reader, token),
            static (token, reader) => ImportStrings(reader.GetMethod(token)), out _);
        string chain = "";
        if (!known.TryGetValue(chain, out ImportScopeHandle scope))
        {
            known[chain] = scope = made.AddImportScope(default, default);
        }
        // None at all for a method whose compiler wrote nothing of its usings; the innermost comes first.
        foreach (ImmutableArray<string> group in groups.IsDefault ? [] : groups.Reverse())
        {
            chain += string.Join('\n', group) + '\0';
            if (known.TryGetValue(chain, out ImportScopeHandle within))
            {
                scope = within;
                continue;
            }
            BlobBuilder blob = new();
            foreach (string import in group)
            {
                if (CustomDebugInfoReader.TryParseCSharpImportString(import, out string? alias, out _, out string? target, out ImportTargetKind kind)
                    && kind is ImportTargetKind.Namespace && target is { Length: > 0 })
                {
                    Import(made, blob, alias, target);
                }
            }
            known[chain] = scope = made.AddImportScope(scope, made.GetOrAddBlob(blob));
        }
        return scope;
    }

    /// <summary>The import scope of a Visual Basic method's imports, its file's and its project's together, whose names alone
    /// are read; a type's is left out, written by a name a portable PDB has no place for.</summary>
    private static ImportScopeHandle VisualBasicImportsOf(ISymUnmanagedReader symbols, int method, MetadataBuilder made, Dictionary<string, ImportScopeHandle> known)
    {
        ImmutableArray<string> listed = CustomDebugInfoReader.GetVisualBasicImportStrings(method, symbols, static (token, reader) => ImportStrings(reader.GetMethod(token)));
        string all = listed.IsDefault ? string.Empty : string.Join('\n', listed);
        if (known.TryGetValue(all, out ImportScopeHandle scope))
        {
            return scope;
        }
        BlobBuilder blob = new();
        foreach (string import in listed.IsDefault ? [] : listed)
        {
            if (import.Length > 0 && CustomDebugInfoReader.TryParseVisualBasicImportString(import, out string? alias, out string? target, out ImportTargetKind kind, out _)
                && kind is ImportTargetKind.Namespace or ImportTargetKind.NamespaceOrType && target is { Length: > 0 })
            {
                Import(made, blob, alias, target);
            }
        }
        return known[all] = made.AddImportScope(default, made.GetOrAddBlob(blob));
    }

    private static void Import(MetadataBuilder made, BlobBuilder blob, string? alias, string target)
    {
        blob.WriteCompressedInteger((int)(alias is null ? ImportDefinitionKind.ImportNamespace : ImportDefinitionKind.AliasNamespace));
        if (alias is not null)
        {
            blob.WriteCompressedInteger(MetadataTokens.GetHeapOffset(made.GetOrAddBlobUTF8(alias)));
        }
        blob.WriteCompressedInteger(MetadataTokens.GetHeapOffset(made.GetOrAddBlobUTF8(target)));
    }

    /// <summary>What a method's compiler wrote of it beside its lines (its hoisted locals' scopes, its usings), under the name
    /// every reader knows it by: .NET Framework's knows no ISymUnmanagedReader3, which asks for it by version.</summary>
    private static byte[]? CustomInfo(ISymUnmanagedReader symbols, int method)
    {
        const string Named = "MD2";
        Marshal.ThrowExceptionForHR(symbols.GetSymAttribute(method, Named, 0, out int length, null));
        if (length == 0)
        {
            return null;
        }
        byte[] info = new byte[length];
        Marshal.ThrowExceptionForHR(symbols.GetSymAttribute(method, Named, length, out _, info));
        return info;
    }

    /// <summary>The usings a method lists of its own, on its scope or on the first within it, as its compiler wrote them.</summary>
    private static ImmutableArray<string> ImportStrings(ISymUnmanagedMethod? method)
    {
        if (method?.GetRootScope() is not { } root)
        {
            return [];
        }
        ISymUnmanagedNamespace[] listed = root.GetNamespaces();
        if (listed.Length == 0 && root.GetChildren() is [var first, ..])
        {
            listed = first.GetNamespaces();
        }
        return [.. listed.Select(each => each.GetName())];
    }

    /// <summary>The id in a Windows PDB's second stream (after its version, signature and age), found by the pages its
    /// directory lists; null for a file that is none, or cut short.</summary>
    internal static Guid? IdOf(ReadOnlySpan<byte> pdb)
    {
        const int PageSizeAt = 32, DirectoryPagesAt = 52, IdAt = 12;
        if (!pdb.StartsWith(Magic) || pdb.Length < DirectoryPagesAt + sizeof(int))
        {
            return null;
        }
        int pageSize = BinaryPrimitives.ReadInt32LittleEndian(pdb[PageSizeAt..]);
        int directory = BinaryPrimitives.ReadInt32LittleEndian(pdb[DirectoryPagesAt..]);
        if (pageSize < sizeof(int) || Listed(pdb, 0) is not { } streams || Listed(pdb, 1) is not { } first)
        {
            return null;
        }
        // The directory: its count of streams, each one's size, then each one's pages, the first stream's before the second's.
        long pagesOfFirst = first <= 0 ? 0 : ((long)first + pageSize - 1) / pageSize;
        return streams > 1 && Listed(pdb, 1 + streams + pagesOfFirst) is { } page && page > 0 && ((long)page * pageSize) + IdAt is var at && at + 16 <= pdb.Length
            ? new Guid(pdb.Slice((int)at, 16)) : null;

        // The nth number of the directory, whose own pages a page of their numbers lists.
        int? Listed(ReadOnlySpan<byte> file, long index)
        {
            int numbers = pageSize / sizeof(int);
            return index >= 0 && index / numbers < numbers && Number(file, directory, index / numbers) is { } page ? Number(file, page, index % numbers) : null;
        }

        int? Number(ReadOnlySpan<byte> file, int page, long index) =>
            ((long)page * pageSize) + (index * sizeof(int)) is var at && page > 0 && at + sizeof(int) <= file.Length ? BinaryPrimitives.ReadInt32LittleEndian(file[(int)at..]) : null;
    }

    /// <summary>The Framework's symbol reader over a PDB held in memory, so the file stays its build's to write.</summary>
    [SupportedOSPlatform("windows")]
    private static unsafe ISymUnmanagedReader Reader(byte[] pdb, MetadataReader metadata)
    {
        string folder = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X86 => "Framework",
            Architecture.X64 => "Framework64",
            _ => "FrameworkArm64",
        };
        nint library = NativeLibrary.Load(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Microsoft.NET", folder, "v4.0.30319", "diasymreader.dll"));
        delegate* unmanaged[Stdcall]<Guid*, Guid*, nint*, int> classObject = (delegate* unmanaged[Stdcall]<Guid*, Guid*, nint*, int>)NativeLibrary.GetExport(library, "DllGetClassObject");
        Guid symbolReader = new(SymbolReader);
        Guid classFactory = new("00000001-0000-0000-C000-000000000046");
        Guid unknown = new("00000000-0000-0000-C000-000000000046");
        nint factory = 0;
        nint made = 0;
        try
        {
            Marshal.ThrowExceptionForHR(classObject(&symbolReader, &classFactory, &factory));
            // IClassFactory::CreateInstance, the first method after IUnknown's three.
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)(*(void***)factory)[3])(factory, 0, &unknown, &made));
            ISymUnmanagedReader symbols = InterfacePointers<ISymUnmanagedReader>.ConvertToManaged((void*)made)!;
            Marshal.ThrowExceptionForHR(symbols.Initialize(SymUnmanagedReaderFactory.CreateSymReaderMetadataImport(new Provider(metadata)), null, null, new ComStreamWrapper(new MemoryStream(pdb))));
            return symbols;
        }
        finally
        {
            if (made != 0)
            {
                Marshal.Release(made);
            }
            if (factory != 0)
            {
                Marshal.Release(factory);
            }
        }
    }

    /// <summary>A method's scope and those within it, in the order the portable format keeps them: by where they begin, the
    /// outer first. The method's own is always there, holding its first locals; an inner one with none is left out. Visual
    /// Basic's end on their last instruction, and list what a state machine carries as locals, which go to
    /// <paramref name="carried"/> by their slot there; null for another language's.</summary>
    private static void AddScope(MetadataBuilder made, MethodDefinitionHandle method, ISymUnmanagedScope scope, ImportScopeHandle imports, int size, bool root,
        SortedDictionary<int, (int Start, int End)>? carried)
    {
        int start = root ? 0 : scope.GetStartOffset();
        int end = root ? size : Math.Min(size, scope.GetEndOffset() + (carried is null ? 0 : 1));
        LocalVariableHandle first = MetadataTokens.LocalVariableHandle(made.GetRowCount(TableIndex.LocalVariable) + 1);
        ISymUnmanagedVariable[] locals = [.. scope.GetLocals().Where(local => !Carried(local))];
        foreach (ISymUnmanagedVariable local in locals.OrderBy(local => local.GetSlot()))
        {
            made.AddLocalVariable((LocalVariableAttributes)local.GetAttributes(), local.GetSlot(), made.GetOrAddString(local.GetName()));
        }
        if (root || locals.Length > 0)
        {
            made.AddLocalScope(method, imports, first, MetadataTokens.LocalConstantHandle(1), start, Math.Max(1, end - start));
        }
        foreach (ISymUnmanagedScope child in scope.GetChildren().OrderBy(child => child.GetStartOffset()).ThenByDescending(child => child.GetEndOffset()))
        {
            AddScope(made, method, child, imports, size, root: false, carried);
        }

        bool Carried(ISymUnmanagedVariable local)
        {
            if (carried is null || MadeName.Of(local.GetName()).Slot is not { } slot)
            {
                return false;
            }
            carried[slot] = (start, end);
            return true;
        }
    }

    /// <summary>A method's statements as the portable format writes them, and its one document, where it has only one.</summary>
    private static (DocumentHandle, BlobHandle) Points(MetadataBuilder made, ISymUnmanagedMethod method, int signature, Dictionary<string, DocumentHandle> documents)
    {
        SymUnmanagedSequencePoint[] points = [.. method.GetSequencePoints().OrderBy(point => point.Offset).DistinctBy(point => point.Offset)];
        if (points.Length == 0)
        {
            return default;
        }
        string[] named = [.. points.Select(point => point.Document.GetName())];
        DocumentHandle single = named.Distinct().Count() == 1 ? Document(named[0], points[0].Document) : default;
        SequencePointBlob written = new(signature);
        DocumentHandle current = single;
        if (single.IsNil)
        {
            current = Document(named[0], points[0].Document);
            written.Blob.WriteCompressedInteger(MetadataTokens.GetRowNumber(current));
        }
        foreach ((SymUnmanagedSequencePoint point, string name) in points.Zip(named))
        {
            DocumentHandle document = Document(name, point.Document);
            if (document != current)
            {
                written.Blob.WriteCompressedInteger(0);
                written.Blob.WriteCompressedInteger(MetadataTokens.GetRowNumber(document));
                current = document;
            }
            written.Add(point.Offset, point.IsHidden ? null : (point.StartLine, point.StartColumn, point.EndLine, point.EndColumn));
        }
        return (single, made.GetOrAddBlob(written.Blob));

        DocumentHandle Document(string name, ISymUnmanagedDocument document)
        {
            if (!documents.TryGetValue(name, out DocumentHandle known))
            {
                documents[name] = known = made.AddDocument(made.GetOrAddDocumentName(name), made.GetOrAddGuid(document.GetHashAlgorithm()), made.GetOrAddBlob(document.GetChecksum().ToArray()),
                    made.GetOrAddGuid(document.GetLanguage()));
            }
            return known;
        }
    }

    /// <summary>What the reader asks of the image's metadata.</summary>
    private sealed class Provider(MetadataReader reader) : ISymReaderMetadataProvider
    {
        public unsafe bool TryGetStandaloneSignature(int token, out byte* signature, out int length)
        {
            StandaloneSignatureHandle handle = (StandaloneSignatureHandle)MetadataTokens.Handle(token);
            if (handle.IsNil)
            {
                signature = null;
                length = 0;
                return false;
            }
            BlobReader blob = reader.GetBlobReader(reader.GetStandaloneSignature(handle).Signature);
            signature = blob.StartPointer;
            length = blob.Length;
            return true;
        }

        public bool TryGetTypeDefinitionInfo(int token, out string space, out string name, out TypeAttributes attributes)
        {
            TypeDefinition type = reader.GetTypeDefinition((TypeDefinitionHandle)MetadataTokens.Handle(token));
            (space, name, attributes) = (reader.GetString(type.Namespace), reader.GetString(type.Name), type.Attributes);
            return true;
        }

        public bool TryGetTypeReferenceInfo(int token, out string space, out string name)
        {
            TypeReference type = reader.GetTypeReference((TypeReferenceHandle)MetadataTokens.Handle(token));
            (space, name) = (reader.GetString(type.Namespace), reader.GetString(type.Name));
            return true;
        }
    }
}
