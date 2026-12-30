using System.Collections.Immutable;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;
using ZLinq;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.Debugger;

/// <summary>
/// Reads module metadata and, when available, portable PDB metadata.
/// </summary>
public partial class ModuleMetadataReader : IDisposable
{
    /// <summary>The module's image; none for one made as the program runs (System.Reflection.Emit), read from its metadata alone.</summary>
    private readonly PEReader? _peReader;
    private readonly MetadataReaderProvider? _metadataProvider;
    private MetadataReader _peMetadataReader;

    /// <summary>The image's own metadata, whose RVAs find its methods' IL, whatever Hot Reload has made of the metadata since.</summary>
    private readonly MetadataReader _imageMetadataReader;
    private MetadataReaderProvider? _pdbProvider;
    private MetadataReader? _pdbMetadataReader;
    internal MetadataReader PeMetadataReader => _peMetadataReader;
    internal MetadataReader? PdbMetadataReader => _pdbMetadataReader;
    private Guid? _mvid;
    internal Guid Mvid => _mvid ??= _peMetadataReader.GetGuid(_peMetadataReader.GetModuleDefinition().Mvid);
    public bool HasSymbols => _pdbMetadataReader is not null;

    /// <summary>The file its symbols were read from, or that they are embedded in the assembly; null with none.</summary>
    public string? SymbolsFrom { get; private set; }

    /// <summary>Why the PDB beside the assembly gave it no symbols (its bytes, or another build's), of the module by the name
    /// given; null where one was read, or none was there.</summary>
    internal Func<string, Core.Words>? SymbolsUnread { get; private set; }

    /// <summary>What a PDB's failure to read is said as, of a module's name.</summary>
    private static Func<string, Core.Words> Unread(string? path, Exception error)
    {
        string file = Path.GetFileName(path ?? string.Empty);
        return module => error is BadImageFormatException ? DebuggerWords.SymbolsDamaged(module: module, file: file) : DebuggerWords.SymbolsUnread(module: module, file: file, why: DebuggerException.Of(error));
    }

    /// <summary>What <see cref="SymbolsFrom"/> says of symbols embedded in the assembly.</summary>
    public const string Embedded = "embedded in the assembly";

    /// <summary>The portable PDB the assembly names, as a symbol server keeps it; null for one naming none, or read from
    /// metadata alone.</summary>
    internal Core.SymbolKey? PdbKey
    {
        get
        {
            try
            {
                return _peReader is null ? null : Core.SymbolKey.Of(_peReader);
            }
            catch (Exception error) when (Failures.OfReading(error))
            {
                return null;
            }
        }
    }

    /// <summary>The pointer size the module is built for: CoreLib's is its runtime's.</summary>
    internal int PointerSize => _peReader?.PEHeaders.PEHeader?.Magic == PEMagic.PE32Plus ? 8 : 4;

    /// <summary>The methods a module's own code says are not the user's: marked [DebuggerNonUserCode],
    /// [DebuggerStepThrough] or [DebuggerHidden], or declared in a type (or a type nested in one) marked with either of
    /// the first two; and, where only some files are the user's (<see cref="OwnFilesOnly"/>), those its symbols place in
    /// none of them. Just My Code leaves them out, and a recording records none.</summary>
    internal HashSet<int> NonUserCodeMethodTokens() => _nonUserCode ??= [.. FindNonUserCodeMethodTokens()];

    /// <summary>Whether a method is not the user's (<see cref="NonUserCodeMethodTokens"/>).</summary>
    internal bool IsNonUserCode(int methodToken) => NonUserCodeMethodTokens().Contains(methodToken);

    /// <summary>The methods whose calls a recording of the user's code takes: those its symbols place in a source file,
    /// written by the user (a lambda and a local function among them, but none of the compiler's own: a state machine's, a
    /// record's or an auto-property's accessor), its own code not saying they are not the user's, nor hidden from debuggers.</summary>
    internal IEnumerable<int> RecordedMethodTokens()
    {
        if (_pdbMetadataReader is not { } pdb)
        {
            yield break;
        }
        foreach (MethodDefinitionHandle method in _peMetadataReader.MethodDefinitions)
        {
            int token = MetadataTokens.GetToken(method);
            MethodDefinition definition = _peMetadataReader.GetMethodDefinition(method);
            if (definition.RelativeVirtualAddress == 0 || !WrittenByUser(definition)
                || MetadataTokens.GetRowNumber(method) > pdb.GetTableRowCount(TableIndex.MethodDebugInformation)
                || pdb.GetMethodDebugInformation(method.ToDebugInformationHandle()).SequencePointsBlob.IsNil
                || IsNonUserCode(token) || IsHidden(token))
            {
                continue;
            }
            yield return token;
        }
    }

    /// <summary>Whether a method is one the user wrote: no compiler's own, but a lambda, a local function and a top-level
    /// program's Main, which the compiler names (and marks) as its own.</summary>
    private bool WrittenByUser(MethodDefinition definition)
    {
        string name = _peMetadataReader.GetString(definition.Name);
        string type = _peMetadataReader.GetString(_peMetadataReader.GetTypeDefinition(definition.GetDeclaringType()).Name);
        return MadeName.Of(name).Kind is MadeKind.LocalFunction or MadeKind.Lambda
            || name == "<Main>$"
            || (!name.Contains('<', StringComparison.Ordinal) && !type.Contains('<', StringComparison.Ordinal) && MadeName.Of(type).Kind is MadeKind.None
                && !HasAttribute(_peMetadataReader, definition.GetCustomAttributes(), CompilerGenerated));
    }

    /// <summary>An async method or an iterator a recording takes: the method the user wrote, which runs none of its code
    /// itself; the MoveNext its state machine runs that code in; the IL offsets there of its first visible point, which a call passes
    /// once as it begins, and its last, which a call that completes passes (an expression body's one point both); the local its result is in there, none for a
    /// method returning no value; its parameters' names, which the state machine keeps as its fields; for an async
    /// iterator, where each yield passes; for any iterator, the IL offset of each yield by the state it leaves the state
    /// machine in, its item in the state machine's current field, none for an async method; and whether it is a plain
    /// iterator (no async one), whose MoveNext runs its code for each item asked of it.</summary>
    internal sealed record AsyncMethod(int Kickoff, int MoveNext, int Begins, int Ends, int? Result, IReadOnlyList<string> Parameters, int? Yields = null,
        IReadOnlyDictionary<int, int>? YieldedAt = null, bool PlainIterator = false)
    {
        /// <summary>The state its state machine is left in once its code has run to its end: an async method's or an async
        /// iterator's -2, a plain iterator's -1.</summary>
        public int Done => PlainIterator ? -1 : AsyncDone;
    }

    /// <summary>The state an async method's or an async iterator's state machine is left in once its code has run to its end.</summary>
    internal const int AsyncDone = -2;

    /// <summary>The field an iterator's state machine holds the item it yields in, by C#'s compiler and by Visual Basic's.</summary>
    internal static readonly string[] YieldedFields = ["<>2__current", "$Current"];

    /// <summary>The field a state machine holds its state in, by each compiler.</summary>
    internal static readonly string[] StateFields = ["<>1__state", "$State"];

    /// <summary>The field an async method's state machine holds its builder in, by each compiler.</summary>
    internal static readonly string[] BuilderFields = ["<>t__builder", "$Builder"];

    /// <summary>The field the compiler keeps an auto-property's value in.</summary>
    internal static string BackingField(string property) => $"<{property}>k__BackingField";

    private static readonly string[] AsyncStateMachine =
        ["System.Runtime.CompilerServices.AsyncStateMachineAttribute", "System.Runtime.CompilerServices.AsyncIteratorStateMachineAttribute"];

    private static readonly string[] PlainIteratorStateMachine = ["System.Runtime.CompilerServices.IteratorStateMachineAttribute"];

    /// <summary>The async methods and iterators of the user's code a recording takes, as <see cref="RecordedMethodTokens"/>
    /// takes methods.</summary>
    internal IEnumerable<AsyncMethod> RecordedAsyncMethods()
    {
        if (_pdbMetadataReader is null)
        {
            yield break;
        }
        foreach (MethodDefinitionHandle method in _peMetadataReader.MethodDefinitions)
        {
            int token = MetadataTokens.GetToken(method);
            MethodDefinition definition = _peMetadataReader.GetMethodDefinition(method);
            // The compiler marks the method it starts the state machine from [DebuggerStepThrough]: its MoveNext says whose it is.
            bool plain = HasAttribute(_peMetadataReader, definition.GetCustomAttributes(), PlainIteratorStateMachine);
            if (!plain && !HasAttribute(_peMetadataReader, definition.GetCustomAttributes(), AsyncStateMachine) || !WrittenByUser(definition) || IsHidden(token)
                || GetStateMachineMoveNextToken(token) is not int moveNext || IsNonUserCode(moveNext) || VisibleSequencePoints(moveNext) is not { Count: > 0 } points
                || MethodIL(moveNext) is not { } il)
            {
                continue;
            }
            int ends = points[^1].Offset;
            IReadOnlyList<CilInstruction> instructions = CilInstructionDecoder.Decode(il);
            int? result = null;
            int? yields = null;
            for (int i = 3; i < instructions.Count; i++)
            {
                // An async iterator's yields all go on to the promise's SetResult(true), its item already in its current field.
                if (instructions[i].Code is ILOpCode.Call && instructions[i - 1].Code is ILOpCode.Ldc_i4_1 && instructions[i - 2].Code is ILOpCode.Ldflda
                    && instructions[i - 3].Code is ILOpCode.Ldarg_0 && DescribeCall(instructions[i].Token) is { Name: "SetResult", Parameters.Count: 1 })
                {
                    yields = instructions[i - 3].Offset;
                }
            }
            Dictionary<int, int> yieldedAt = [];
            for (int i = 0; (yields is not null || plain) && i < instructions.Count; i++)
            {
                // A yield sets the current item, then the state the state machine goes on from.
                if (instructions[i].Code is ILOpCode.Stfld && YieldedFields.Contains(FieldName(instructions[i].Token)) && YieldState(instructions, i) is int state)
                {
                    yieldedAt[state] = instructions[i].Offset;
                }
            }
            for (int i = 1; i < instructions.Count; i++)
            {
                // The builder's SetResult after the closing brace, given the local the method's value is in.
                if (instructions[i].Offset >= ends && instructions[i].Code is ILOpCode.Call or ILOpCode.Callvirt && DescribeCall(instructions[i].Token) is { Name: "SetResult", Parameters.Count: 1 })
                {
                    result = instructions[i - 1].Code switch
                    {
                        ILOpCode.Ldloc_0 => 0,
                        ILOpCode.Ldloc_1 => 1,
                        ILOpCode.Ldloc_2 => 2,
                        ILOpCode.Ldloc_3 => 3,
                        ILOpCode.Ldloc_s or ILOpCode.Ldloc => instructions[i - 1].Index,
                        _ => null,
                    };
                    break;
                }
            }
            List<string> parameters = [];
            foreach (ParameterHandle parameter in definition.GetParameters())
            {
                if (_peMetadataReader.GetParameter(parameter) is { SequenceNumber: > 0 } named)
                {
                    parameters.Add(_peMetadataReader.GetString(named.Name));
                }
            }
            yield return new AsyncMethod(token, moveNext, points[0].Offset, ends, result, parameters, yields, yields is null && !plain ? null : yieldedAt, plain);
        }
    }

    /// <summary>The state a yield whose item is set at <paramref name="current"/> leaves its state machine in: the number pushed
    /// last before the store of its state field that follows within a few instructions; null where none follows.</summary>
    private int? YieldState(IReadOnlyList<CilInstruction> instructions, int current)
    {
        int? pushed = null;
        for (int i = current + 1; i < Math.Min(instructions.Count, current + 6); i++)
        {
            if (instructions[i].Code is ILOpCode.Stfld)
            {
                return StateFields.Contains(FieldName(instructions[i].Token)) ? pushed : null;
            }
            pushed = instructions[i].Int32Constant ?? pushed;
        }
        return null;
    }

    /// <summary>Whether a method is [DebuggerHidden], which no debugger stops in, Just My Code or not.</summary>
    internal bool IsHidden(int methodToken)
    {
        _hidden ??= [.. _peMetadataReader.MethodDefinitions.Where(m => HasAttribute(_peMetadataReader, _peMetadataReader.GetMethodDefinition(m).GetCustomAttributes(), DebuggerHidden)).Select(m => MetadataTokens.GetToken(m))];
        return _hidden.Contains(methodToken);
    }

    /// <summary>Whether a method's code hides it from debuggers and stack traces alike, [DebuggerHidden] with
    /// [StackTraceHidden] on it or its type, so no frame of it is shown, as its exception's stack trace shows none: the
    /// runtime's helpers that compiled code calls, its exception dispatch, and a program's own method marked so. The
    /// dispatch's walk of the stack is one too on .NET 9 and 10, which left it unmarked.</summary>
    internal bool IsHiddenFrame(int methodToken)
    {
        if (!_hiddenFrames.TryGetValue(methodToken, out bool hidden))
        {
            MethodDefinitionHandle handle = MetadataTokens.MethodDefinitionHandle(methodToken);
            hidden = MetadataTokens.GetRowNumber(handle) <= _peMetadataReader.GetTableRowCount(TableIndex.MethodDef) && Hides(_peMetadataReader.GetMethodDefinition(handle));
            _hiddenFrames[methodToken] = hidden;
        }
        return hidden;

        bool Hides(MethodDefinition method) =>
            IsExceptionWalk(method.GetDeclaringType()) || HasAttribute(_peMetadataReader, method.GetCustomAttributes(), DebuggerHidden)
            && (HasAttribute(_peMetadataReader, method.GetCustomAttributes(), StackTraceHidden)
                || HasAttribute(_peMetadataReader, _peMetadataReader.GetTypeDefinition(method.GetDeclaringType()).GetCustomAttributes(), StackTraceHidden));
    }

    /// <summary>Whether a type is the CoreLib's walk of the stack for an exception being dispatched.</summary>
    private bool IsExceptionWalk(TypeDefinitionHandle handle)
    {
        TypeDefinition type = _peMetadataReader.GetTypeDefinition(handle);
        return _peMetadataReader.StringComparer.Equals(type.Name, "StackFrameIterator") && _peMetadataReader.StringComparer.Equals(type.Namespace, "System.Runtime")
            && _peMetadataReader.StringComparer.Equals(_peMetadataReader.GetAssemblyDefinition().Name, "System.Private.CoreLib");
    }

    private static readonly string[] DebuggerHidden = ["System.Diagnostics.DebuggerHiddenAttribute"];
    private static readonly string[] StackTraceHidden = ["System.Diagnostics.StackTraceHiddenAttribute"];
    internal static readonly string[] CompilerGenerated = ["System.Runtime.CompilerServices.CompilerGeneratedAttribute"];

    private HashSet<int>? _nonUserCode;
    private HashSet<int>? _hidden;
    private readonly Dictionary<int, bool> _hiddenFrames = [];

    /// <summary>Which source files are the user's, where only those are (<see cref="OwnFilesOnly"/>); null where every one is.</summary>
    private Func<string, bool>? _ownFile;

    /// <summary>Takes a method its symbols place only in files that are not the user's as not the user's either (a session
    /// whose own code is its folders' alone: a generator's code its build writes beside them is the build's).</summary>
    internal void OwnFilesOnly(Func<string, bool> own)
    {
        _ownFile = own;
        _nonUserCode = null;
    }

    private IEnumerable<int> FindNonUserCodeMethodTokens()
    {
        MetadataReader reader = _peMetadataReader;
        Dictionary<TypeDefinitionHandle, bool> typeOptsOut = [];
        foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
        {
            bool wholeType = OptsOut(typeHandle);
            foreach (MethodDefinitionHandle methodHandle in reader.GetTypeDefinition(typeHandle).GetMethods())
            {
                if (wholeType || HasAttribute(reader, reader.GetMethodDefinition(methodHandle).GetCustomAttributes(), AttributeConstants.JmcMethodAttributeNames))
                {
                    yield return MetadataTokens.GetToken(methodHandle);
                }
            }
        }
        if (_ownFile is { } own && _pdbMetadataReader is { } pdb)
        {
            Dictionary<DocumentHandle, bool> owned = [];
            foreach (MethodDebugInformationHandle handle in pdb.MethodDebugInformation)
            {
                MethodDebugInformation method = pdb.GetMethodDebugInformation(handle);
                if (!method.SequencePointsBlob.IsNil && !PlacedInOwn(method))
                {
                    yield return MetadataTokens.GetToken(handle.ToDefinitionHandle());
                }
            }

            // A method spanning several files is the user's where any of them is.
            bool PlacedInOwn(MethodDebugInformation method) => !method.Document.IsNil ? Owned(method.Document)
                : method.GetSequencePoints().Any(point => !point.IsHidden && Owned(point.Document));

            bool Owned(DocumentHandle document)
            {
                if (!owned.TryGetValue(document, out bool mine))
                {
                    owned[document] = mine = own(pdb.GetString(pdb.GetDocument(document).Name));
                }
                return mine;
            }
        }

        bool OptsOut(TypeDefinitionHandle handle)
        {
            if (!typeOptsOut.TryGetValue(handle, out bool optsOut))
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                TypeDefinitionHandle declaring = type.GetDeclaringType();
                optsOut = HasAttribute(reader, type.GetCustomAttributes(), AttributeConstants.JmcTypeAttributeNames)
                    || (!declaring.IsNil && OptsOut(declaring));
                typeOptsOut[handle] = optsOut;
            }
            return optsOut;
        }
    }

    /// <summary>Whether a method of the module is one the compiler wrote and marked so (an auto-property's or a record's
    /// accessor), by its token.</summary>
    internal bool IsCompilerGenerated(int methodToken) => MetadataTokens.EntityHandle(methodToken) is { Kind: HandleKind.MethodDefinition } handle
        && HasAttribute(_peMetadataReader, _peMetadataReader.GetMethodDefinition((MethodDefinitionHandle)handle).GetCustomAttributes(), CompilerGenerated);

    /// <summary>Whether a method is an iterator, an async one too, by its token: its call only makes its state machine, whose
    /// body runs later, as what the call returned is read.</summary>
    internal bool IsIterator(int methodToken) => MetadataTokens.EntityHandle(methodToken) is { Kind: HandleKind.MethodDefinition } handle
        && HasAttribute(_peMetadataReader, _peMetadataReader.GetMethodDefinition((MethodDefinitionHandle)handle).GetCustomAttributes(), IteratorStateMachine);

    private static readonly string[] IteratorStateMachine =
        ["System.Runtime.CompilerServices.IteratorStateMachineAttribute", "System.Runtime.CompilerServices.AsyncIteratorStateMachineAttribute"];

    internal static bool HasAttribute(MetadataReader reader, CustomAttributeHandleCollection attributes, string[] names)
    {
        foreach (CustomAttributeHandle handle in attributes)
        {
            if (Core.AssemblyFacts.TypeOf(reader, reader.GetCustomAttribute(handle)) is { } name && names.Contains(name, StringComparer.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    internal (int MethodToken, int ILOffset)? ResolveManagedEntryPoint()
    {
        CorHeader? corHeader = _peReader?.PEHeaders.CorHeader;
        if (corHeader is null || (corHeader.Flags & CorFlags.NativeEntryPoint) != 0)
        {
            return null;
        }

        int entryPointToken = corHeader.EntryPointTokenOrRelativeVirtualAddress;
        if (entryPointToken == 0)
        {
            return null;
        }
        // A program a tool has start at a method of its own is entered, to its author, at the Main its symbols name.
        if (_pdbMetadataReader?.DebugMetadataHeader is { EntryPoint: { IsNil: false } main } && !Points(entryPointToken).Any(point => !point.IsHidden))
        {
            entryPointToken = MetadataTokens.GetToken(main);
        }

        Handle entryPointHandle = MetadataTokens.Handle(entryPointToken);
        if (entryPointHandle.Kind is not HandleKind.MethodDefinition)
        {
            return null;
        }

        MethodDefinition entryPoint = _peMetadataReader.GetMethodDefinition((MethodDefinitionHandle)entryPointHandle);
        if (_peMetadataReader.GetString(entryPoint.Name) is "<Main>" && TryResolveAsyncMainEntryPoint(entryPoint.GetDeclaringType()) is { } asyncEntryPoint)
        {
            return asyncEntryPoint;
        }

        return (entryPointToken, ResolveBreakpointAtMethodEntry(entryPointToken)?.ILOffset ?? 0);
    }

    /// Lines and columns are 1 based
    public record ResolvedBreakpoint(
        int MethodToken,
        int ILOffset,
        int StartLine,
        int EndLine,
        int StartColumn,
        int EndColumn,
        string DocumentPath
    )
    {
        /// <summary>Where the breakpoint goes in the IL: its sequence point's own offset, or for a point the JIT maps no
        /// code to (Avalonia's XAML compiler writes them mid-expression) the nearest before it that it does map.</summary>
        public int BindOffset { get; init; } = ILOffset;

        /// <summary>Whether a frame stopped here shows this place rather than its IL offset's sequence point: bound short of
        /// its point, or an XAML attribute with no point of its own.</summary>
        public bool Placed => BindOffset != ILOffset || Attributed;

        /// <summary>An XAML attribute's setter that XamlIl compiled under the point of its element (or of an attribute before
        /// it): bound at that point, and shown at the attribute.</summary>
        public bool Attributed { get; init; }

        /// <summary>Whether an update rewrote this place's lines after the code it was found in: that code's statement is no
        /// longer in the text.</summary>
        public bool Rewritten { get; init; }
    }

    /// <summary>
    /// Information about an await block in an async method
    /// </summary>
    public record AsyncAwaitInfo(uint YieldOffset, uint ResumeOffset);

    /// <summary>
    /// Complete async method stepping information
    /// </summary>
    public class AsyncMethodSteppingInfo
    {
        public List<AsyncAwaitInfo> AwaitInfos { get; set; } = new();
        public int LastUserCodeIlOffset { get; set; }
    }

    private ModuleMetadataReader(PEReader peReader)
    {
        _peReader = peReader;
        _peMetadataReader = peReader.GetMetadataReader(MetadataReaderOptions.None);
        _imageMetadataReader = _peMetadataReader;
    }

    private ModuleMetadataReader(MetadataReaderProvider metadataProvider)
    {
        _metadataProvider = metadataProvider;
        _peMetadataReader = metadataProvider.GetMetadataReader(MetadataReaderOptions.None);
        _imageMetadataReader = _peMetadataReader;
    }

    /// <summary>A module known by its metadata alone, a copy of the runtime's (a module emitted as the program runs), with
    /// no symbols; null when the bytes are not metadata.</summary>
    public static ModuleMetadataReader? TryLoadFromMetadata(byte[] metadata)
    {
        MetadataReaderProvider? provider = null;
        try
        {
            provider = MetadataReaderProvider.FromMetadataImage(ImmutableArray.Create(metadata));
            return new ModuleMetadataReader(provider);
        }
        catch (Exception error) when (Failures.OfReading(error))
        {
            provider?.Dispose();
            return null;
        }
    }

    /// <summary>
    /// Try to load module metadata and any matching portable PDB.
    /// </summary>
    /// <param name="assemblyPath">Path to the assembly (.dll)</param>
    /// <returns>A reader for a valid managed PE, whether or not symbols were found.</returns>
    public static ModuleMetadataReader? TryLoad(string assemblyPath)
    {
        if (!File.Exists(assemblyPath))
        {
            return null;
        }

        try
        {
            using FileStream stream = File.OpenRead(assemblyPath);
            return TryLoadInternal(stream, assemblyPath);
        }
        catch (Exception error) when (Failures.OfReading(error))
        {
            return null;
        }
    }

    public bool TryLoadSymbols(string pdbPath)
    {
        if (!File.Exists(pdbPath))
        {
            return false;
        }

        MetadataReaderProvider? provider = null;
        try
        {
            // Read whole and closed at once, sharing delete: another adapter may rename a fresh copy over it meanwhile.
            provider = MetadataReaderProvider.FromPortablePdbStream(new FileStream(pdbPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete),
                MetadataStreamOptions.PrefetchMetadata);
            SetPdbProvider(provider);
            SymbolsFrom = pdbPath;
            return true;
        }
        catch (Exception error) when (Failures.OfReading(error))
        {
            provider?.Dispose();
            return false;
        }
    }

    /// <summary>A module loaded from memory, its image's bytes, with its symbols where its image names them: a path named
    /// whole as it is, one named relative under <paramref name="pathsFrom"/>, the folder the program's builds name their
    /// paths from, where given.</summary>
    public static ModuleMetadataReader? TryLoadFromBytes(byte[] inMemoryModuleBytes, string? pathsFrom = null)
    {
        try
        {
            using MemoryStream stream = new MemoryStream(inMemoryModuleBytes, writable: false);
            return TryLoadInternal(stream, pathsFrom: pathsFrom);
        }
        catch (Exception error) when (Failures.OfReading(error))
        {
            return null;
        }
    }

    private static ModuleMetadataReader? TryLoadInternal(Stream assemblyStream, string? assemblyPath = null, string? pathsFrom = null)
    {
        PEReader? peReader = null;
        try
        {
            peReader = new PEReader(assemblyStream, PEStreamOptions.PrefetchEntireImage);
            ModuleMetadataReader result = new ModuleMetadataReader(peReader);

            DebugDirectoryEntry codeViewEntry = default;
            DebugDirectoryEntry embeddedPdbEntry = default;
            DebugDirectoryEntry windowsPdbEntry = default;

            foreach (DebugDirectoryEntry entry in peReader.ReadDebugDirectory())
            {
                if (entry.Type == DebugDirectoryEntryType.CodeView)
                {
                    const ushort PortableCodeViewVersionMagic = 0x504d;
                    if (entry.MinorVersion == PortableCodeViewVersionMagic)
                    {
                        codeViewEntry = entry;
                    }
                    else
                    {
                        windowsPdbEntry = entry;
                    }
                }
                else if (entry.Type == DebugDirectoryEntryType.EmbeddedPortablePdb)
                {
                    embeddedPdbEntry = entry;
                }
            }

            if (codeViewEntry.DataSize != 0)
            {
                result.TryLoadFromCodeView(codeViewEntry, assemblyPath, pathsFrom);
            }

            if (embeddedPdbEntry.DataSize != 0)
            {
                result.TryLoadEmbeddedPdb(embeddedPdbEntry);
            }

            if (!result.HasSymbols && windowsPdbEntry.DataSize != 0 && OperatingSystem.IsWindows())
            {
                result.TryLoadWindowsPdb(windowsPdbEntry, assemblyPath, pathsFrom);
            }

            return result;
        }
        catch (Exception error) when (Failures.OfReading(error))
        {
            peReader?.Dispose();
            return null;
        }
    }

    private bool TryLoadFromCodeView(DebugDirectoryEntry codeViewEntry, string? assemblyPath, string? pathsFrom)
    {
        MetadataReaderProvider? provider = null;
        string? pdbPath = null;
        try
        {
            CodeViewDebugDirectoryData codeViewData = _peReader!.ReadCodeViewDebugDirectoryData(codeViewEntry);
            pdbPath = SymbolsBeside(codeViewData.Path, assemblyPath, pathsFrom);

            if (pdbPath is null || !File.Exists(pdbPath))
            {
                return false;
            }

            // Don't need to dispose stream, FromPortablePdbStream disposes of it internally
            FileStream pdbStream = File.OpenRead(pdbPath);
            provider = MetadataReaderProvider.FromPortablePdbStream(pdbStream);
            // Metadata without a PDB's header is no portable PDB of the assembly's.
            if (provider.GetMetadataReader().DebugMetadataHeader is not { } header)
            {
                provider.Dispose();
                SymbolsUnread = Unread(pdbPath, new BadImageFormatException());
                return false;
            }
            BlobContentId pdbId = new BlobContentId(header.Id);
            BlobContentId expectedId = new BlobContentId(codeViewData.Guid, codeViewEntry.Stamp);

            if (codeViewData.Age == 1 && pdbId == expectedId)
            {
                SetPdbProvider(provider);
                SymbolsFrom = pdbPath;
                return true;
            }

            provider.Dispose();
            SymbolsUnread = module => DebuggerWords.SymbolsOfAnotherBuild(module: module, file: Path.GetFileName(pdbPath));
            return false;
        }
        catch (Exception error) when (Failures.OfReading(error))
        {
            provider?.Dispose();
            SymbolsUnread = Unread(pdbPath, error);
            return false;
        }
    }

    /// <summary>Where a module with no file of its own has its symbols, by the path its image names: one named whole as it
    /// is, where it may be asked of the disk; one named relative under <paramref name="pathsFrom"/>, never out of it; null
    /// for any other.</summary>
    private static string? NamedSymbols(string named, string? pathsFrom) =>
        named.Length == 0 ? null
        : MappedSources.NamedWhole(named) ? (FoundPaths.Askable(named) ? named : null)
        : pathsFrom is null ? null
        : FoldersUp.Found(pathsFrom, named.Replace('\\', '/'));

    /// <summary>Where the PDB an image names is looked for: beside the module's file, else as <see cref="NamedSymbols"/> says.
    /// The name is a path of the machine that built it, Windows' or not.</summary>
    private static string? SymbolsBeside(string named, string? assemblyPath, string? pathsFrom) => Path.GetDirectoryName(assemblyPath) is { } folder
        ? Path.Combine(folder, Path.GetFileName(named))
        : NamedSymbols(named, pathsFrom);

    /// <summary>Takes the symbols of a Windows PDB the image names, its own by its id, as a portable one made of them
    /// (<see cref="WindowsPdbs"/>).</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private void TryLoadWindowsPdb(DebugDirectoryEntry entry, string? assemblyPath, string? pathsFrom)
    {
        string? path = null;
        try
        {
            CodeViewDebugDirectoryData named = _peReader!.ReadCodeViewDebugDirectoryData(entry);
            path = SymbolsBeside(named.Path, assemblyPath, pathsFrom);
            if (path is null || !File.Exists(path))
            {
                return;
            }
            if (WindowsPdbs.Portable(File.ReadAllBytes(path), _peReader, named.Guid) is not { } made)
            {
                SymbolsUnread = module => DebuggerWords.SymbolsOfAnotherBuild(module: module, file: Path.GetFileName(path));
                return;
            }
            SetPdbProvider(MetadataReaderProvider.FromPortablePdbImage(made));
            SymbolsFrom = path;
        }
        catch (Exception error)
        {
            // Whatever a PDB of any compiler's holds that the conversion did not expect: said, never the module's load.
            SymbolsUnread = Unread(path, error);
        }
    }

    private bool TryLoadEmbeddedPdb(DebugDirectoryEntry embeddedPdbEntry)
    {
        try
        {
            if (PortablePdbs.Embedded(_peReader!, embeddedPdbEntry) is not { } embedded)
            {
                return false;
            }
            SetPdbProvider(embedded);
            SymbolsFrom = Embedded;
            return true;
        }
        catch (Exception error) when (Failures.OfReading(error))
        {
            return false;
        }
    }

    private void SetPdbProvider(MetadataReaderProvider provider)
    {
        MetadataReader reader = provider.GetMetadataReader();
        _pdbProvider?.Dispose();
        _pdbProvider = provider;
        _pdbMetadataReader = reader;
    }

    /// <summary>Where a method's code at an IL offset is written, for the code at a version (the newest without one).</summary>
    public (string sourceFilePath, int startLine, int endLine, int startColumn, int endColumn)? GetSourceLocationForOffset(int methodToken, int ilOffset, int? version = null)
    {
        if (GetSequencePointForOffset(methodToken, ilOffset, version, skipHidden: true) is not { Document: { } document } point)
        {
            return null;
        }
        return (document, point.StartLine, point.EndLine, point.StartColumn, point.EndColumn);
    }

    /// <summary>
    /// Returns whether the sequence point containing <paramref name="ilOffset"/> is hidden.
    /// Unlike source-location lookup, this must retain hidden points so stepping does not
    /// incorrectly map a compiler-generated async continuation back to prior user code.
    /// </summary>
    public bool IsCurrentSequencePointHidden(int methodToken, int ilOffset, int? version = null) => GetSequencePointForOffset(methodToken, ilOffset, version)?.IsHidden is true;

    /// <summary>The statement a method's code at a version is in at an IL offset: its last visible sequence point at or before it.</summary>
    internal Point? StatementAt(int methodToken, int ilOffset, int version) => GetSequencePointForOffset(methodToken, ilOffset, version, skipHidden: true);

    private Point? GetSequencePointForOffset(int methodToken, int ilOffset, int? version, bool skipHidden = false)
    {
        // PDB sequence points are ordered by offset; retain the last eligible point at or before the IP.
        Point? currentPoint = null;
        foreach (Point sequencePoint in Points(methodToken, version))
        {
            if (sequencePoint.Offset > ilOffset)
            {
                break;
            }

            if (skipHidden && sequencePoint.IsHidden)
            {
                continue;
            }

            currentPoint = sequencePoint;
        }

        return currentPoint;
    }

    internal ResolvedBreakpoint? ResolveBreakpointAtMethodEntry(int methodToken)
    {
        if (Points(methodToken).FirstOrDefault(p => !p.IsHidden) is not { Document: { } document } point)
        {
            return null;
        }
        return new ResolvedBreakpoint(methodToken, point.Offset, point.StartLine, point.EndLine, point.StartColumn, point.EndColumn, document);
    }

    public ImmutableArray<string> GetImportedNamespaces(int methodToken)
    {
        Handle handle = MetadataTokens.Handle(methodToken);
        if (handle.Kind is not HandleKind.MethodDefinition)
        {
            throw new ArgumentException("methodToken is not a valid MethodDefinition token");
        }

        MethodDefinitionHandle methodHandle = (MethodDefinitionHandle)handle;
        ImmutableArray<string>.Builder namespaces = ImmutableArray.CreateBuilder<string>();

        if (DebugOf(methodToken) is { Reader: { } reader } debug)
        {
            foreach (LocalScopeHandle scopeHandle in reader.GetLocalScopes(debug.Handle))
            {
                LocalScope scope = reader.GetLocalScope(scopeHandle);
                ImportScope importScope = reader.GetImportScope(scope.ImportScope);
                foreach (ImportDefinition import in importScope.GetImports())
                {
                    if (import.Kind == ImportDefinitionKind.ImportNamespace)
                    {
                        BlobReader blobReader = reader.GetBlobReader(import.TargetNamespace);
                        string namespaceName = blobReader.ReadUTF8(blobReader.Length);
                        namespaces.Add(namespaceName);
                    }
                }
            }
        }
        MethodDefinition methodDef = _peMetadataReader.GetMethodDefinition(methodHandle);
        TypeDefinitionHandle typeDef = methodDef.GetDeclaringType();
        TypeDefinition typeDefObj = _peMetadataReader.GetTypeDefinition(typeDef);
        string typeNamespaceName = _peMetadataReader.GetString(typeDefObj.Namespace);
        if (string.IsNullOrEmpty(typeNamespaceName) is false && namespaces.Contains(typeNamespaceName) is false)
        {
            namespaces.Add(typeNamespaceName);
        }
        namespaces.Add(""); // global namespace

        return namespaces.ToImmutable();
    }

    public string? GetLocalVariableName(int methodToken, int localIndex, int currentIlOffset, int? version = null)
    {
        if (DebugOf(methodToken, version) is not { Reader: { } reader } debug)
        {
            return null;
        }

        LocalScopeHandleCollection localScopes = reader.GetLocalScopes(debug.Handle);
        foreach (LocalScopeHandle scopeHandle in localScopes)
        {
            LocalScope scope = reader.GetLocalScope(scopeHandle);

            if (currentIlOffset < scope.StartOffset || currentIlOffset >= scope.StartOffset + scope.Length)
            {
                continue;
            }

            foreach (LocalVariableHandle variableHandle in scope.GetLocalVariables())
            {
                LocalVariable variable = reader.GetLocalVariable(variableHandle);

                if (variable.Index == localIndex)
                {
                    if (variable.Attributes is LocalVariableAttributes.DebuggerHidden)
                    {
                        return "HIDDEN";
                    }

                    if (variable.Name.IsNil)
                    {
                        return "NIL";
                    }

                    return reader.GetString(variable.Name);
                }
            }
        }

        return null;
    }

    public string? GetArgumentName(int methodToken, int paramIndex)
    {
        MethodDefinitionHandle methodHandle = MetadataTokens.MethodDefinitionHandle(methodToken);
        MethodDefinition methodDef = _peMetadataReader.GetMethodDefinition(methodHandle);

        ParameterHandleCollection parameters = methodDef.GetParameters();

        int currentIndex = 0;
        foreach (ParameterHandle paramHandle in parameters)
        {
            if (currentIndex == paramIndex)
            {
                Parameter param = _peMetadataReader.GetParameter(paramHandle);

                if (param.Name.IsNil)
                {
                    return null;
                }

                return _peMetadataReader.GetString(param.Name);
            }
            currentIndex++;
        }

        return null;
    }

    public (int ilStartOffset, int ilEndOffset)? GetStartAndEndSequencePointIlOffsetsForIlOffset(int methodToken, int ip, int? version = null)
    {
        List<Point?> points = Points(methodToken, version)
            .Where(sp => sp.StartLine != 0 && sp.IsHidden is false)
            .OrderBy(sp => sp.Offset)
            .Cast<Point?>()
            .ToList();

        if (points.Count is 0)
        {
            return null;
        }

        Point? startPoint = points.LastOrDefault(sp => sp!.Value.Offset <= ip); // e.g. ip = 0, it is possible that there is no matching sequence point

        Point? endPoint = points.FirstOrDefault(sp => sp!.Value.Offset > ip);

        int ilStartOffset = startPoint?.Offset ?? ip;
        int ilEndOffset = endPoint?.Offset ?? ilStartOffset;

        // Calling method will handle when ilEndOffset == ilStartOffset, and change it to method size
        return (ilStartOffset, ilEndOffset);
    }

    public (int currentIlOffset, int? nextUserCodeIlOffset) GetFrameCurrentIlOffsetAndNextUserCodeIlOffset(ICorDebugILFrame ilFrame)
    {
        ICorDebugFunction method = ilFrame.Function;
        mdMethodDef methodToken = method.Token;
        (int pnOffset, CorDebugMappingResult pMappingResult) ipResult = ilFrame.IP;
        if (ipResult.pMappingResult is CorDebugMappingResult.MAPPING_UNMAPPED_ADDRESS or CorDebugMappingResult.MAPPING_NO_INFO)
        {
            throw new DebuggerException(DebuggerWords.FramePlaceUnmapped);
        }
        int? nextUserCodeIlOffset = GetNextUserCodeIlOffset(methodToken, ipResult.pnOffset, VersionOf(ilFrame));
        return (ipResult.pnOffset, nextUserCodeIlOffset);
    }

    public int? GetNextUserCodeIlOffset(int methodToken, int currentIlOffset, int? version = null)
    {
        foreach (Point sequencePoint in Points(methodToken, version))
        {
            if (sequencePoint.StartLine is 0 or SequencePoint.HiddenLine)
            {
                continue;
            }

            if (sequencePoint.Offset >= currentIlOffset)
            {
                int nextUserCodeIlOffset = sequencePoint.Offset;
                return nextUserCodeIlOffset;
            }
        }
        return null;
    }

    // Guid for async method stepping information from Roslyn
    // https://github.com/dotnet/roslyn/blob/afd10305a37c0ffb2cfb2c2d8446154c68cfa87a/src/Dependencies/CodeAnalysis.Debugging/PortableCustomDebugInfoKinds.cs#L13
    private static readonly Guid _asyncMethodSteppingInformationBlob = new("54FD2AC5-E925-401A-9C2A-F94F171072F8");

    /// <summary>The catch the compiler writes around an async method's body in its MoveNext, taking what the body throws to
    /// fault the method's task, by its handler's IL offset, and whether the symbols record it, as Roslyn does an async void
    /// method's and the async Main's, whose exceptions go unhandled; null where the method is no async state machine's.</summary>
    public (int Offset, bool Recorded)? AsyncCatch(int moveNextToken, int? version = null)
    {
        if (DebugOf(moveNextToken, version) is { Reader: { } reader } debug)
        {
            foreach (CustomDebugInformationHandle handle in reader.GetCustomDebugInformation(debug.Handle))
            {
                CustomDebugInformation information = reader.GetCustomDebugInformation(handle);
                // Recorded as the offset plus one, so 0 says it is not recorded.
                if (reader.GetGuid(information.Kind) == _asyncMethodSteppingInformationBlob && reader.GetBlobReader(information.Value).ReadUInt32() is var recorded and > 0)
                {
                    return ((int)(recorded - 1), true);
                }
            }
        }
        if (GetStateMachineKickoffMethodToken(moveNextToken) is null || Body(moveNextToken, version) is not { } body)
        {
            return null;
        }
        // The builder's catch of Exception encloses the whole body, so it is the last region, the outermost.
        return body.ExceptionRegions is [.., { Kind: ExceptionRegionKind.Catch } outermost]
            && outermost.CatchType.Kind is HandleKind.TypeReference && MetadataTypeNames.Of(_imageMetadataReader, (TypeReferenceHandle)outermost.CatchType) == "System.Exception"
            ? (outermost.HandlerOffset, false)
            : null;
    }

    /// <summary>Whether the catch whose handler starts at an IL offset is one the compiler wrote rather than the person: a
    /// catch of no filter whose handler begins at a hidden sequence point (an async method's or async iterator's, faulting
    /// its task, or one keeping what a try throws until its finally's awaits have run), where the person's begins at its
    /// clause's line. False where the body is not read (an update's, or a module's with no image).</summary>
    internal bool IsCompilersCatch(int methodToken, int handlerOffset, int? version = null) =>
        Body(methodToken, version) is { } body
        && body.ExceptionRegions.Any(region => region.Kind == ExceptionRegionKind.Catch && region.HandlerOffset == handlerOffset)
        && BeginsHidden(methodToken, handlerOffset, version);

    /// <summary>Whether a method's code at an IL offset begins at a hidden sequence point.</summary>
    private bool BeginsHidden(int methodToken, int offset, int? version) => Points(methodToken, version).Any(point => point.Offset == offset && point.IsHidden);

    /// <summary>A method's body as built, null where it is not read (an update's, or a module's with no image).</summary>
    private MethodBodyBlock? Body(int methodToken, int? version)
    {
        if (GenerationOf(methodToken, version) > 0 || _peReader is null)
        {
            return null;
        }
        MethodDefinitionHandle handle = MetadataTokens.MethodDefinitionHandle(methodToken);
        return MetadataTokens.GetRowNumber(handle) <= _imageMetadataReader.GetTableRowCount(TableIndex.MethodDef)
            && _imageMetadataReader.GetMethodDefinition(handle).RelativeVirtualAddress is > 0 and int rva
            ? _peReader.GetMethodBody(rva)
            : null;
    }

    /// <summary>Whether a catch or filter of a method whose handler holds <paramref name="handlerOffset"/> (<see cref="Holds"/>)
    /// guards the IL offset <paramref name="ilOffset"/>; false where the body is not read (an update's, or a module's with no
    /// image).</summary>
    internal bool GuardsAt(int methodToken, int ilOffset, int handlerOffset, int? version = null) =>
        Body(methodToken, version) is { } body && body.ExceptionRegions.Any(region => Holds(region, handlerOffset)
            && ilOffset >= region.TryOffset && ilOffset < region.TryOffset + region.TryLength);

    /// <summary>Whether a method has a catch or filter whose handler holds <paramref name="handlerOffset"/> (<see
    /// cref="Holds"/>); null where its body is not read (an update's, or a module's with no image).</summary>
    internal bool? CatchesAt(int methodToken, int handlerOffset, int? version = null) =>
        Body(methodToken, version) is { } body ? body.ExceptionRegions.Any(region => Holds(region, handlerOffset)) : null;

    /// <summary>Whether a catch's or filter's handler holds the IL offset the runtime gives a catch found at: its first in code
    /// built for debugging, one inside it in optimized code, whose handler's start maps to the IL nearest it (the reflection
    /// invoker's filter in .NET's own library, at 82 of a handler beginning at 81).</summary>
    private static bool Holds(ExceptionRegion region, int handlerOffset) => region.Kind is ExceptionRegionKind.Catch or ExceptionRegionKind.Filter
        && handlerOffset >= region.HandlerOffset && handlerOffset < region.HandlerOffset + region.HandlerLength;

    /// <summary>Whether a catch the person wrote in a method may take an exception thrown at an IL offset inside its try, of
    /// <paramref name="thrown"/>'s types (full names, the exception's own and each it derives from): a catch of one of them,
    /// of a type it cannot name (generic), or a filter, which only running it would tell. The compiler's catches
    /// (<see cref="IsCompilersCatch"/>) and the one at <paramref name="besides"/> pass what they take on, so take nothing.
    /// True where the body is not read (an update's, or a module's with no image).</summary>
    internal bool MayCatchAt(int methodToken, int ilOffset, int besides, IReadOnlySet<string> thrown, int? version = null) =>
        Body(methodToken, version) is not { } body
        || PersonsCatches(body, methodToken, ilOffset, besides, version).Any(each => each.Region.Kind is ExceptionRegionKind.Filter || each.Caught is null || thrown.Contains(each.Caught));

    /// <summary>The handler's IL offset of the catch the person wrote in a method that takes an exception thrown at an IL
    /// offset inside its try, of <paramref name="thrown"/>'s types, where it surely does: the first that may take it
    /// (<see cref="MayCatchAt"/>), a catch of one of them, no filter or type it cannot name. Null where none surely does,
    /// or the body is not read.</summary>
    internal int? SurelyCaughtAt(int methodToken, int ilOffset, int besides, IReadOnlySet<string> thrown, int? version = null)
    {
        if (Body(methodToken, version) is not { } body)
        {
            return null;
        }
        foreach ((ExceptionRegion region, string? caught) in PersonsCatches(body, methodToken, ilOffset, besides, version))
        {
            if (region.Kind is ExceptionRegionKind.Filter || caught is null)
            {
                return null;
            }
            if (thrown.Contains(caught))
            {
                return region.HandlerOffset;
            }
        }
        return null;
    }

    /// <summary>The catches and filters of a method's body whose try holds an IL offset, in the order the runtime tries them
    /// (nested ones innermost first), each with the full name of the type a catch takes (null for a filter's, or a type it
    /// cannot name), leaving out the compiler's catches and the one at <paramref name="besides"/>.</summary>
    private IEnumerable<(ExceptionRegion Region, string? Caught)> PersonsCatches(MethodBodyBlock body, int methodToken, int ilOffset, int besides, int? version)
    {
        foreach (ExceptionRegion region in body.ExceptionRegions)
        {
            if (region.Kind is not (ExceptionRegionKind.Catch or ExceptionRegionKind.Filter) || region.HandlerOffset == besides
                || ilOffset < region.TryOffset || ilOffset >= region.TryOffset + region.TryLength
                || region.Kind is ExceptionRegionKind.Catch && BeginsHidden(methodToken, region.HandlerOffset, version))
            {
                continue;
            }
            yield return (region, region.Kind is ExceptionRegionKind.Filter ? null : region.CatchType.Kind switch
            {
                HandleKind.TypeReference => MetadataTypeNames.Of(_imageMetadataReader, (TypeReferenceHandle)region.CatchType),
                HandleKind.TypeDefinition => MetadataTypeNames.Of(_imageMetadataReader, (TypeDefinitionHandle)region.CatchType),
                _ => null,
            });
        }
    }

    /// <summary>A method's async stepping information: its awaits' yield and resume offsets, and the last IL offset of
    /// its user code; null for a method without awaits.</summary>
    public AsyncMethodSteppingInfo? GetAsyncMethodSteppingInfo(int methodToken, int? version = null)
    {
        if (DebugOf(methodToken, version) is not { Reader: { } reader } debug)
        {
            return null;
        }

        AsyncMethodSteppingInfo result = new AsyncMethodSteppingInfo();
        bool foundOffset = false;
        foreach (CustomDebugInformationHandle cdiHandle in reader.GetCustomDebugInformation(debug.Handle))
        {
            CustomDebugInformation cdi = reader.GetCustomDebugInformation(cdiHandle);

            if (reader.GetGuid(cdi.Kind) == _asyncMethodSteppingInformationBlob)
            {
                BlobReader blobReader = reader.GetBlobReader(cdi.Value);

                // Skip catch_handler_offset
                blobReader.ReadUInt32();

                // Read yield_offset, resume_offset, compressed_token tuples
                while (blobReader.Offset < blobReader.Length)
                {
                    uint yieldOffset = blobReader.ReadUInt32();
                    uint resumeOffset = blobReader.ReadUInt32();
                    uint token = (uint)blobReader.ReadCompressedInteger();

                    result.AwaitInfos.Add(new AsyncAwaitInfo(yieldOffset, resumeOffset));
                }
            }
        }

        if (result.AwaitInfos.Count == 0)
        {
            return null;
        }

        foreach (Point sp in Points(methodToken, version))
        {
            if (sp.StartLine == 0 || sp.IsHidden || sp.Offset < 0)
            {
                continue;
            }

            result.LastUserCodeIlOffset = sp.Offset;
            foundOffset = true;
        }

        if (!foundOffset)
        {
            return null;
        }

        return result;
    }

    // Roslyn's kind for the IL scopes of a state machine's hoisted locals, one a slot.
    // https://github.com/dotnet/roslyn/blob/main/src/Dependencies/CodeAnalysis.Debugging/PortableCustomDebugInfoKinds.cs
    private static readonly Guid _stateMachineHoistedLocalScopes = new("6DA9A61E-F8C7-4874-BE62-68BC5630DF71");

    /// <summary>The slots of a state machine's hoisted locals in scope at an IL offset of its MoveNext, as the compiler
    /// recorded each slot's scope; null where it recorded none (an optimized build's), which leaves every one in scope.</summary>
    public IReadOnlySet<int>? HoistedSlotsInScope(int moveNextToken, int ilOffset, int? version = null)
    {
        if (DebugOf(moveNextToken, version) is not { Reader: { } reader } debug)
        {
            return null;
        }
        foreach (CustomDebugInformationHandle cdiHandle in reader.GetCustomDebugInformation(debug.Handle))
        {
            CustomDebugInformation cdi = reader.GetCustomDebugInformation(cdiHandle);
            if (reader.GetGuid(cdi.Kind) != _stateMachineHoistedLocalScopes)
            {
                continue;
            }
            HashSet<int> slots = [];
            BlobReader blobReader = reader.GetBlobReader(cdi.Value);
            for (int slot = 0; blobReader.RemainingBytes >= 8; slot++)
            {
                long start = blobReader.ReadUInt32();
                long length = blobReader.ReadUInt32();
                if (start <= ilOffset && ilOffset < start + length)
                {
                    slots.Add(slot);
                }
            }
            return slots;
        }
        return null;
    }

    /// <summary>
    /// Get all source files referenced in the PDB
    /// </summary>
    public IEnumerable<string> GetSourceFiles() => DocumentNames();

    public void Dispose()
    {
        foreach (MetadataReaderProvider updated in _updatedMetadata)
        {
            updated.Dispose();
        }
        foreach (Generation generation in _generations)
        {
            generation.Dispose();
        }
        _pdbProvider?.Dispose();
        _peReader?.Dispose();
        _metadataProvider?.Dispose();
    }
}
