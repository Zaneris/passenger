using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.ExpressionEvaluator;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.ExpressionEvaluator;
using Microsoft.CodeAnalysis.PooledObjects;
using Microsoft.VisualStudio.Debugger.Clr;
using Microsoft.VisualStudio.Debugger.Evaluation;
using Passenger.Dap;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;
using Passenger.Languages.CSharp;

namespace Passenger.Debugger.ExpressionEvaluator.Compiler;

internal sealed class CompiledEvaluationMethod : IDisposable
{
    private readonly MemoryStream _peStream;
    private readonly Dictionary<MethodDefinitionHandle, DecodedMethod> _decodedMethods = new();

    public CompiledEvaluationMethod(byte[] assembly, string typeName, string methodName)
    {
        Assembly = assembly;
        TypeName = typeName;
        MethodName = methodName;
        _peStream = new MemoryStream(assembly, writable: false);
        PeReader = new System.Reflection.PortableExecutable.PEReader(_peStream);
        MetadataReader = PeReader.GetMetadataReader();
        EntryMethod = FindEntryMethod(MetadataReader, typeName, methodName);
    }

    public byte[] Assembly { get; }
    public string TypeName { get; }
    public string MethodName { get; }
    public System.Reflection.PortableExecutable.PEReader PeReader { get; }
    public MetadataReader MetadataReader { get; }
    public MethodDefinitionHandle EntryMethod { get; }
    public Guid ModuleVersionId => MetadataReader.GetGuid(MetadataReader.GetModuleDefinition().Mvid);

    /// <summary>
    /// Returns the decoded CIL instructions and branch-target offsets map for a method in the evaluation assembly,
    /// decoding at most once per method body since the assembly is immutable for the lifetime of this object.
    /// </summary>
    public DecodedMethod GetDecodedMethod(MethodDefinitionHandle handle)
    {
        if (_decodedMethods.TryGetValue(handle, out DecodedMethod decoded))
        {
            return decoded;
        }

        MethodDefinition method = MetadataReader.GetMethodDefinition(handle);
        MethodBodyBlock body = PeReader.GetMethodBody(method.RelativeVirtualAddress);
        byte[]? ilBytes = body.GetILBytes();
        ArgumentNullException.ThrowIfNull(ilBytes);
        IReadOnlyList<CilInstruction> instructions = CilInstructionDecoder.Decode(ilBytes);
        Dictionary<int, int> offsets = instructions.Select((instruction, index) => (instruction.Offset, index)).ToDictionary(x => x.Offset, x => x.index);
        decoded = new DecodedMethod(instructions, offsets);
        _decodedMethods[handle] = decoded;
        return decoded;
    }

    public void Dispose()
    {
        PeReader.Dispose();
        _peStream.Dispose();
    }

    private static MethodDefinitionHandle FindEntryMethod(MetadataReader reader, string typeName, string methodName)
    {
        foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(typeHandle);
            if (reader.GetString(type.Name) != typeName)
            {
                continue;
            }

            foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
            {
                if (reader.GetString(reader.GetMethodDefinition(methodHandle).Name) == methodName)
                {
                    return methodHandle;
                }
            }
        }

        throw new System.Diagnostics.UnreachableException($"Generated evaluation method '{typeName}.{methodName}' was not found");
    }
}
internal sealed class CilExpressionCompiler(ManagedDebugger debugger)
{
    /// <summary>The debugger's own methods an expression calls ($exception, $1, a variable it declares), over the debugger's
    /// own CoreLib, which .NET's of every version is by name.</summary>
    private static readonly PortableExecutableReference _intrinsicMethodsReference = MetadataReference.CreateFromImage(CreateIntrinsicMethodsAssembly(typeof(object).Assembly.Location));

    /// <summary>The same over the program's core library, where that is another by name.</summary>
    private PortableExecutableReference? _programsIntrinsics;

    private PortableExecutableReference Intrinsics => debugger.CoreLib is { } coreLib && coreLib.ModuleName != typeof(object).Module.Name
        ? _programsIntrinsics ??= MetadataReference.CreateFromImage(CreateIntrinsicMethodsAssembly(coreLib.ModulePath))
        : _intrinsicMethodsReference;

    /// <summary>The names of System.Linq's Enumerable and of its methods, as the debugger's own runtime has them.</summary>
    private static readonly FrozenSet<string> _linqNames = typeof(Enumerable)
        .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
        .Select(method => method.Name)
        .Append(nameof(Enumerable))
        .ToFrozenSet(StringComparer.Ordinal);

    private const int CacheCapacity = 256;
    private readonly record struct CompileCacheKey(int ModuleVersion, CompileContextKind ContextKind, CORDB_ADDRESS Module, int Token, int IlOffset, string Expression, string? Exception, string ReturnValues, string? ExactType = null);
    private enum CompileContextKind { Method, Type }
    private readonly Dictionary<CompileCacheKey, CacheEntry> _compileCache = new();
    private readonly LinkedList<CompileCacheKey> _compileLru = new();
    private readonly record struct CacheEntry(CompiledEvaluationMethod Value, LinkedListNode<CompileCacheKey> Node);

    private readonly record struct MetadataBlocksKey(int ModuleVersion, CORDB_ADDRESS PreferredModule);
    private readonly Dictionary<MetadataBlocksKey, ImmutableArray<MetadataBlock>> _metadataBlocksCache = new();

    /// <summary>Each module's metadata as <see cref="SpelledNames"/> spells it, empty for one it leaves as it is.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModuleInfo, byte[]> _spelled = [];

    private readonly SpelledUpdates _updated = new();

    private DelegateMaterializerAssembly? _delegateMaterializer;
    private int _cachedModuleVersion = -1;

    public CompiledEvaluationMethod? TryCompile(string expression, CompiledExpressionEvaluationContext context, out Passenger.Core.Words? errorMessage) =>
        TryCompile(expression, context, out errorMessage, out _, out _);

    /// <summary>Compiles an expression in the frame or type context, or says why not, with its errors' ids (CS8331), and
    /// which assemblies it needs that the program has not loaded (System.Linq, for a LINQ method on a list where the program
    /// has used none yet), to be loaded and the expression compiled again. One nested too deep for the parser is refused.</summary>
    public CompiledEvaluationMethod? TryCompile(string expression, CompiledExpressionEvaluationContext context, out Passenger.Core.Words? errorMessage, out ImmutableArray<string> errors,
        out ImmutableArray<string> missingAssemblies)
    {
        errorMessage = null;
        errors = [];
        missingAssemblies = [];
        if (CodeBrackets.Expression(expression) is not { } syntax)
        {
            errorMessage = DebuggerWords.ExpressionNestedTooDeep;
            return null;
        }
        if (context.RootValue is not null)
        {
            expression = CodeBrackets.OnStack(expression, () => new RemoveFormatSpecifierAlignmentRewriter().Visit(syntax)!.ToFullString());
        }
        ICorDebugILFrame frame = debugger.GetIlFrameForThreadIdAndStackDepth(context.ThreadId, context.StackDepth);
        ICorDebugModule preferredModule = context.RootValue is not null ? context.RootValue.ExactType.Class.Module : frame.Function.Module;
        // The exception's type in the program's assemblies, where the compiler looks, not the debugger's runtime's.
        string? exception = debugger.GetCurrentException(context.ThreadId) is { } thrown ? debugger.AliasTypeName(thrown.ExactType) : null;
        IReadOnlyList<(string Name, string Type)> returnValues = context.RootValue is null ? debugger.ReturnValueAliases(context.ThreadId) : [];
        IReadOnlyList<(string Name, string Type)> marks = context.RootValue is null ? debugger.MarkAliases() : [];
        EnsureModuleVersion();
        CompileCacheKey key = CreateCacheKey(expression, context, frame, preferredModule, exception,
            string.Join(';', returnValues.Select(r => r.Type).Concat(marks.Select(m => $"{m.Name} {m.Type}"))));
        if (TryGetCachedCompiled(key, out CompiledEvaluationMethod? cached))
        {
            return cached;
        }
        string? exactType = context.RootValue is { } root ? ExactGenericType(root) : null;
        CompileCacheKey exactKey = key with { ExactType = exactType };
        if (TryGetCachedCompiled(exactKey, out cached))
        {
            return cached;
        }

        ImmutableArray<MetadataBlock> blocks = GetMetadataBlocks(preferredModule);
        NamedTypeSymbol? definition = null;
        CapturedNames? captured = null;
        EvaluationContext evaluationContext = context.RootValue is null
            ? CreateMethodContext(blocks, frame, out captured)
            : CreateTypeContext(blocks, context.RootValue, out definition);

        DiagnosticBag diagnostics = DiagnosticBag.GetInstance();
        try
        {
            ImmutableArray<Alias> aliases = GetAliases(exception, returnValues, marks);
            (CompileResult? result, bool atExactType) = CodeBrackets.OnStack(expression, () => Compile(evaluationContext, captured?.Rewritten(expression) ?? expression, aliases, diagnostics, exactType, definition));
            if (result is null || diagnostics.HasAnyErrors())
            {
                // The compiler's own words, as it writes them, but for a member that is in the code and not in the program.
                errorMessage = diagnostics.AsEnumerable().Select(LeftOut).FirstOrDefault(said => said is not null) ?? Passenger.Core.Words.Verbatim(string.Join("; ", diagnostics.AsEnumerable()
                    .Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Select(d => d.GetMessage())));
                if (context.RootValue is null && IsVisualBasic(frame))
                {
                    errorMessage = DebuggerWords.ReadAsCSharp(errorMessage);
                }
                errors = [.. diagnostics.AsEnumerable().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id)];
                evaluationContext.GetErrorMessageAndMissingAssemblyIdentities(diagnostics, DebuggerDiagnosticFormatter.Instance, preferredUICulture: null,
                    EvaluationContextBase.SystemLinqIdentity, out _, out ImmutableArray<AssemblyIdentity> missing);
                missingAssemblies = [.. missing.Select(debugger.Runtime.LoadedBy)];
                string linq = debugger.Runtime.LoadedBy(EvaluationContextBase.SystemLinqIdentity);
                if (!missingAssemblies.Contains(linq) && NamesLinq(expression) && !Loaded(debugger.Runtime.LinqAssembly))
                {
                    missingAssemblies = [.. missingAssemblies, linq];
                }
                return null;
            }

            return CacheCompiled(atExactType ? exactKey : key, new CompiledEvaluationMethod(result.Assembly, result.TypeName, result.MethodName));
        }
        finally
        {
            diagnostics.Free();
        }
    }

    /// <summary>Said of a member a COM type put in the program has in the code alone: the compiler puts in only the members the code uses
    /// (EmbedInteropTypes), marking the type with its identifier; null for any other error.</summary>
    private static Passenger.Core.Words? LeftOut(Diagnostic error) =>
        error is { Id: "CS1061", Arguments: [NamedTypeSymbol type, { } member, ..] } && type.GetAttributes().Any(a => a.AttributeClass?.Name == "TypeIdentifierAttribute")
            ? DebuggerWords.MemberNotEmbedded(type: type.Name, member: member.ToString()!) : null;

    /// <summary>An expression compiled in a context, which parses and binds it as deep as it nests (<see
    /// cref="CodeBrackets.OnStack{T}"/>): with the variables it declares scoped, else as written, else at the exact type of
    /// the value whose definition the context is, as AtExactType says.</summary>
    private static (CompileResult? Result, bool AtExactType) Compile(EvaluationContext context, string expression, ImmutableArray<Alias> aliases, DiagnosticBag diagnostics,
        string? exactType, NamedTypeSymbol? definition)
    {
        string scoped = ScopeDeclaredVariables(expression);
        CompileResult? result = context.CompileExpression(scoped, DkmEvaluationFlags.TreatAsExpression, aliases, diagnostics, out _, testData: null);
        if ((result is null || diagnostics.HasAnyErrors()) && scoped != expression)
        {
            // The expression as written, whose errors (or success) name what was written.
            diagnostics.Clear();
            result = context.CompileExpression(expression, DkmEvaluationFlags.TreatAsExpression, aliases, diagnostics, out _, testData: null);
        }
        if ((result is null || diagnostics.HasAnyErrors()) && exactType is not null && definition is not null)
        {
            (HashSet<string> instanceMembers, HashSet<string> staticMembers) = MemberNames(definition);
            if (ExactFragment.Of(expression, exactType, instanceMembers, staticMembers) is { } rewritten)
            {
                // What the definition's type parameters can't say, and its errors, are the construction's.
                diagnostics.Clear();
                return (context.CompileExpression(ScopeDeclaredVariables(rewritten), DkmEvaluationFlags.TreatAsExpression, aliases, diagnostics, out _, testData: null), true);
            }
        }
        return (result, false);
    }

    /// <summary>A value's type where it is a construction of a generic type, as an expression names it from any scope; null for
    /// any other type, and for one no expression can name: a compiler's own, or a shared instantiation's stand-in.</summary>
    private static string? ExactGenericType(ICorDebugValue value)
    {
        ICorDebugType type = value.ExactType;
        if (type.Type is not (CorElementType.CLASS or CorElementType.VALUETYPE) || type.TypeParameters.Length == 0)
        {
            return null;
        }
        string name = ManagedDebugger.GetCorDebugTypeGlobalName(type);
        return name.Contains("System.__Canon", StringComparison.Ordinal) || !CodeBrackets.ReadsAsType(name) ? null : name;
    }

    /// <summary>The names of the members a type and those it derives from hold, its instances' and its own.</summary>
    private static (HashSet<string> Instance, HashSet<string> Static) MemberNames(NamedTypeSymbol type)
    {
        HashSet<string> instance = new(StringComparer.Ordinal);
        HashSet<string> shared = new(StringComparer.Ordinal);
        for (NamedTypeSymbol? each = type; each is not null; each = each.BaseTypeNoUseSiteDiagnostics)
        {
            foreach (Symbol member in each.GetMembers().Where(member => member.Kind is SymbolKind.Field or SymbolKind.Property or SymbolKind.Method or SymbolKind.Event))
            {
                (member.IsStatic ? shared : instance).Add(member.Name);
            }
        }
        return (instance, shared);
    }

    /// <summary>Whether an expression is a query, names Enumerable or calls a member by a name Enumerable's methods have: a
    /// LINQ call, which binds only once the program has loaded System.Linq, whatever another method of that name (an
    /// extension of a span's, a property) makes its compile's error say without it.</summary>
    internal static bool NamesLinq(string expression) =>
        CodeBrackets.Expression(expression)?.DescendantNodesAndSelf().Any(node => node switch
        {
            QueryExpressionSyntax => true,
            MemberAccessExpressionSyntax access => _linqNames.Contains(access.Name.Identifier.ValueText),
            MemberBindingExpressionSyntax binding => _linqNames.Contains(binding.Name.Identifier.ValueText),
            IdentifierNameSyntax { Identifier.ValueText: nameof(Enumerable) } => true,
            _ => false,
        }) == true;

    /// <summary>Whether the program has loaded an assembly of this name.</summary>
    private bool Loaded(string assembly) => debugger.AllModules.Any(module =>
        module.MetadataReader.PeMetadataReader is { IsAssembly: true } reader && reader.StringComparer.Equals(reader.GetAssemblyDefinition().Name, assembly));

    private CompileCacheKey CreateCacheKey(string expression, CompiledExpressionEvaluationContext context, ICorDebugILFrame frame, ICorDebugModule preferredModule, string? exception, string returnValues)
    {
        if (context.RootValue is not null)
        {
            return new CompileCacheKey(
                debugger.ModuleSet_Version,
                CompileContextKind.Type,
                preferredModule.BaseAddress,
                context.RootValue.ExactType.Class.Token,
                0,
                expression,
                exception,
                returnValues);
        }
        return new CompileCacheKey(
            debugger.ModuleSet_Version,
            CompileContextKind.Method,
            preferredModule.BaseAddress,
            frame.Function.Token,
            EvaluationContextBase.NormalizeILOffset((uint)frame.IP.pnOffset),
            expression,
            exception,
            returnValues);
    }

    private bool TryGetCachedCompiled(CompileCacheKey key, out CompiledEvaluationMethod result)
    {
        if (_compileCache.TryGetValue(key, out CacheEntry entry))
        {
            _compileLru.Remove(entry.Node);
            _compileLru.AddFirst(entry.Node);
            result = entry.Value;
            return true;
        }
        result = null!;
        return false;
    }

    private CompiledEvaluationMethod CacheCompiled(CompileCacheKey key, CompiledEvaluationMethod compiled)
    {
        if (_compileCache.Count >= CacheCapacity)
        {
            LinkedListNode<CompileCacheKey> evictedKey = _compileLru.Last!;
            _compileLru.RemoveLast();
            if (_compileCache.Remove(evictedKey.Value, out CacheEntry evicted))
            {
                evicted.Value.Dispose();
            }
        }
        _compileCache[key] = new CacheEntry(compiled, _compileLru.AddFirst(key));
        return compiled;
    }

    private void EnsureModuleVersion()
    {
        if (debugger.ModuleSet_Version == _cachedModuleVersion)
        {
            return;
        }

        _cachedModuleVersion = debugger.ModuleSet_Version;
        foreach (CacheEntry entry in _compileCache.Values)
        {
            entry.Value.Dispose();
        }

        _compileCache.Clear();
        _compileLru.Clear();
        _metadataBlocksCache.Clear();
        _updated.Clear();
    }

    /// <summary>The debugger's own names an expression may use: $exception while the thread has one, the values the last
    /// step's calls returned and the objects marked ($1), each typed as it is.</summary>
    private static ImmutableArray<Alias> GetAliases(string? exception, IReadOnlyList<(string Name, string Type)> returnValues, IReadOnlyList<(string Name, string Type)> marks) =>
    [
        .. exception is not null ? [new Alias(DkmClrAliasKind.Exception, "Error", DapRows.Exception, exception, Guid.Empty, null!)] : ImmutableArray<Alias>.Empty,
        .. returnValues.Select(returned => new Alias(DkmClrAliasKind.ReturnValue, returned.Name, returned.Name, returned.Type, Guid.Empty, null!)),
        .. marks.Select(marked => new Alias(DkmClrAliasKind.ObjectId, marked.Name, marked.Name, marked.Type, Guid.Empty, null!)),
    ];

    internal DelegateMaterializerAssembly GetDelegateMaterializer(CompiledExpressionEvaluationContext context)
    {
        if (_delegateMaterializer is { } cached)
        {
            return cached;
        }

        ICorDebugILFrame frame = debugger.GetIlFrameForThreadIdAndStackDepth(context.ThreadId, context.StackDepth);
        ICorDebugModule preferredModule = context.RootValue is not null ? context.RootValue.ExactType.Class.Module : frame.Function.Module;
        CSharpCompilation referenceCompilation = GetMetadataBlocks(preferredModule)
            .ToCompilation(moduleId: default, MakeAssemblyReferencesKind.AllAssemblies);
        return _delegateMaterializer = DelegateMaterializerCompiler.Compile(referenceCompilation.References, debugger.Runtime.HasLoadContexts);
    }

    /// <summary>The metadata blocks Roslyn's evaluator binds against, one module per assembly identity (one assembly
    /// may be loaded into several load contexts): the module the evaluation binds against (the frame's, or the root
    /// value's for DebuggerDisplay) first, since the tokens emitted must match the instance being debugged.</summary>
    private ImmutableArray<MetadataBlock> GetMetadataBlocks(ICorDebugModule preferredModule)
    {
        MetadataBlocksKey key = new MetadataBlocksKey(debugger.ModuleSet_Version, preferredModule.BaseAddress);
        if (_metadataBlocksCache.TryGetValue(key, out ImmutableArray<MetadataBlock> cached))
        {
            return cached;
        }

        ImmutableArray<MetadataBlock> blocks = BuildMetadataBlocks(preferredModule);
        _metadataBlocksCache[key] = blocks;
        return blocks;
    }

    private ImmutableArray<MetadataBlock> BuildMetadataBlocks(ICorDebugModule preferredModule)
    {
        List<ModuleInfo> modules = GetMetadataModulesPreferringModule(preferredModule);
        ImmutableArray<MetadataBlock>.Builder builder = ImmutableArray.CreateBuilder<MetadataBlock>(modules.Count);
        foreach (ModuleInfo moduleInfo in modules)
        {
            nint pointer;
            int size;
            Guid generationId;
            if (moduleInfo.CurrentMetadata is { } updated)
            {
                // Hot Reload changed the module: its metadata as the updates made it, each update a generation of its own.
                byte[] held = _updated.Of(updated);
                pointer = System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(held, 0);
                size = held.Length;
                generationId = new Guid([.. BitConverter.GetBytes(moduleInfo.MetadataReader.Generations), .. new byte[12]]);
            }
            else
            {
                IMetaDataTables2 tables = moduleInfo.Module.GetMetaDataInterface<IMetaDataTables2>();
                (pointer, size) = tables.MetaDataStorage;
                if (!_spelled.TryGetValue(moduleInfo, out byte[]? spelled))
                {
                    _spelled.Add(moduleInfo, spelled = SpelledNames.In(pointer, size) ?? []);
                }
                if (spelled.Length > 0)
                {
                    pointer = System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(spelled, 0);
                }
                MetadataReader reader = moduleInfo.MetadataReader.PeMetadataReader;
                ModuleDefinition module = reader.GetModuleDefinition();
                generationId = module.GenerationId.IsNil ? Guid.Empty : reader.GetGuid(module.GenerationId);
            }
            builder.Add(new MetadataBlock(
                new ModuleId(moduleInfo.MetadataReader.Mvid, moduleInfo.ModuleName),
                generationId,
                pointer,
                checked((int)size)));
        }
        return builder.ToImmutable();
    }

    private List<ModuleInfo> GetMetadataModulesPreferringModule(ICorDebugModule preferredModule)
    {
        Dictionary<string, List<ModuleInfo>> modulesByKey = new Dictionary<string, List<ModuleInfo>>(StringComparer.Ordinal);
        // An emitted module's metadata is the runtime's own, moved as types are emitted into it, so no compilation holds it.
        foreach (ModuleInfo moduleInfo in debugger.AllModules.Where(module => !module.IsDynamic))
        {
            string key = GetAssemblyIdentityKey(moduleInfo);
            if (!modulesByKey.TryGetValue(key, out List<ModuleInfo>? list))
            {
                modulesByKey[key] = list = [];
            }

            list.Add(moduleInfo);
        }

        List<ModuleInfo> result = new List<ModuleInfo>(modulesByKey.Count);
        foreach (List<ModuleInfo> group in modulesByKey.Values)
        {
            result.Add(group.FirstOrDefault(module => module.Module == preferredModule) ?? group[0]);
        }
        return result;
    }

    private static string GetAssemblyIdentityKey(ModuleInfo moduleInfo)
    {
        MetadataReader reader = moduleInfo.MetadataReader.PeMetadataReader;
        if (!reader.IsAssembly)
        {
            return $"{moduleInfo.ModuleName}|{moduleInfo.MetadataReader.Mvid}";
        }

        AssemblyDefinition assembly = reader.GetAssemblyDefinition();
        string culture = reader.GetString(assembly.Culture);
        string publicKey = assembly.PublicKey.IsNil ? string.Empty : ToHexString(reader.GetBlobBytes(assembly.PublicKey));
        return $"{reader.GetString(assembly.Name)}|{assembly.Version}|{culture}|{publicKey}";
    }

    private static string ToHexString(byte[] bytes) => Convert.ToHexString(bytes);

    /// <summary>Whether the compiler has been warmed in this process (<see cref="WarmUp"/>).</summary>
    private static int _warmed;

    /// <summary>Compiles an expression in a method of the debugger's own runtime, once a process, as a frame's is compiled, so
    /// the compiler's code is ready before the session's first condition, message, watch or snapshot needs it: a first
    /// compile costs about half a second more than any after. Off every lock; it reads nothing of the program.</summary>
    public static unsafe void WarmUp()
    {
        if (Interlocked.Exchange(ref _warmed, 1) != 0 || !typeof(object).Assembly.TryGetRawMetadata(out byte* metadata, out int length))
        {
            return;
        }
        System.Reflection.Module own = typeof(object).Module;
        ModuleId moduleId = new(own.ModuleVersionId, own.Name);
        ImmutableArray<MetadataBlock> blocks = [new MetadataBlock(moduleId, Guid.Empty, (nint)metadata, length)];
        CSharpCompilation compilation = AddRuntimeAccessAttributes(blocks.ToCompilation(moduleId: default, MakeAssemblyReferencesKind.AllAssemblies).AddReferences(_intrinsicMethodsReference));
        MethodDefinitionHandle method = (MethodDefinitionHandle)MetadataTokens.Handle(typeof(object).GetMethod(nameof(ToString))!.MetadataToken);
        PEMethodSymbol frame = compilation.GetMethod(moduleId, method);
        EvaluationContext context = new(new MethodContextReuseConstraints(moduleId, MetadataTokens.GetToken(method), methodVersion: 1, ILSpan.MaxValue), compilation, frame,
            compilation.GetSourceMethod(moduleId, method), [], ImmutableSortedSet<int>.Empty, MethodDebugInfo<TypeSymbol, LocalSymbol>.None);
        DiagnosticBag diagnostics = DiagnosticBag.GetInstance();
        try
        {
            context.CompileExpression("GetHashCode() * 10 + ToString().Length", DkmEvaluationFlags.TreatAsExpression, [], diagnostics, out _, testData: null);
        }
        finally
        {
            diagnostics.Free();
        }
    }

    /// <summary>Whether a frame's code is Visual Basic's, whose expressions are C#'s here all the same.</summary>
    private bool IsVisualBasic(ICorDebugILFrame frame)
    {
        ModuleMetadataReader read = debugger.GetModuleInfoForModule(frame.Function.Module).MetadataReader;
        return read.DebugOf(frame.Function.Token, read.VersionOf(frame) ?? 1)?.Reader is { } pdb && ModuleMetadataReader.IsVisualBasic(pdb);
    }

    /// <summary>The compilation an evaluation binds in, over the program's metadata, with the module it stands in and its id.</summary>
    private (ModuleInfo Module, ModuleId Id, CSharpCompilation Compilation) CompilationIn(ImmutableArray<MetadataBlock> blocks, ICorDebugModule module)
    {
        ModuleInfo moduleInfo = debugger.GetModuleInfoForModule(module);
        return (moduleInfo, new ModuleId(moduleInfo.MetadataReader.Mvid, moduleInfo.ModuleName),
            AddRuntimeAccessAttributes(blocks.ToCompilation(moduleId: default, MakeAssemblyReferencesKind.AllAssemblies).AddReferences(Intrinsics)));
    }

    private EvaluationContext CreateMethodContext(ImmutableArray<MetadataBlock> blocks, ICorDebugILFrame frame, out CapturedNames? captured)
    {
        (ModuleInfo moduleInfo, ModuleId moduleId, CSharpCompilation compilation) = CompilationIn(blocks, frame.Function.Module);
        mdMethodDef methodToken = frame.Function.Token;
        MethodDefinitionHandle methodHandle = (MethodDefinitionHandle)MetadataTokens.Handle(methodToken);
        PEMethodSymbol currentSourceMethod = compilation.GetSourceMethod(moduleId, methodHandle);
        PEMethodSymbol currentFrame = compilation.GetMethod(moduleId, methodHandle);
        CSharpEESymbolProvider symbolProvider = new CSharpEESymbolProvider(compilation.SourceAssembly, (PEModuleSymbol)currentFrame.ContainingModule, currentFrame);
        MetadataDecoder metadataDecoder = new MetadataDecoder((PEModuleSymbol)currentFrame.ContainingModule, currentFrame);
        // The frame's version of the method, read from the PDB delta of the update that made it, as Roslyn's reader reads one.
        int version = moduleInfo.MetadataReader.VersionOf(frame) ?? 1;
        // Its locals as that version declares them: the runtime's code of an interpreted frame an update changed is another's.
        StandaloneSignatureHandle localSignature = moduleInfo.MetadataReader.LocalSignature(methodToken, version)
            ?? (frame.Function.LocalVarSigToken == 0 ? default : (StandaloneSignatureHandle)MetadataTokens.Handle(frame.Function.LocalVarSigToken));
        ImmutableArray<LocalInfo<TypeSymbol>> localInfo = metadataDecoder.GetLocalInfo(localSignature);
        int ilOffset = EvaluationContextBase.NormalizeILOffset((uint)frame.IP.pnOffset);
        MetadataReader? pdbReader = moduleInfo.MetadataReader.DebugOf(methodToken, version)?.Reader;
        bool visualBasic = pdbReader is not null && ModuleMetadataReader.IsVisualBasic(pdbReader);
        MethodDebugInfo<TypeSymbol, LocalSymbol> debugInfo = pdbReader is null
            ? MethodDebugInfo<TypeSymbol, LocalSymbol>.None
            : MethodDebugInfo<TypeSymbol, LocalSymbol>.ReadFromPortable(pdbReader, methodToken, ilOffset, symbolProvider, visualBasic);
        debugInfo = visualBasic ? VisualBasicImports.Of(debugInfo, currentFrame, compilation) : debugInfo;
        ILSpan reuseSpan = debugInfo.ReuseSpan;
        ArrayBuilder<LocalSymbol> locals = ArrayBuilder<LocalSymbol>.GetInstance();
        MethodDebugInfo<TypeSymbol, LocalSymbol>.GetLocals(
            locals,
            symbolProvider,
            debugInfo.LocalVariableNames.IsDefault ? debugInfo.LocalVariableNames : [.. debugInfo.LocalVariableNames.Select(name => name is null ? null! : SpelledNames.Of(name))],
            localInfo,
            debugInfo.DynamicLocalMap,
            debugInfo.TupleLocalMap);
        ImmutableSortedSet<int> hoistedLocals = debugInfo.GetInScopeHoistedLocalIndices(ilOffset, ref reuseSpan);
        locals.AddRange(debugInfo.LocalConstants);
        ImmutableArray<LocalSymbol> named = locals.ToImmutableAndFree();
        // Never by the look of a name: C#'s state machine of a top-level program's method holds a '$' too.
        captured = visualBasic
            ? CapturedNames.Of(moduleInfo.MetadataReader, currentFrame, named, hoistedLocals, type => MemberNames(type).Instance) : null;

        return new EvaluationContext(
            new MethodContextReuseConstraints(moduleId, methodToken, methodVersion: version, reuseSpan),
            compilation,
            currentFrame,
            currentSourceMethod,
            named,
            hoistedLocals,
            debugInfo);
    }

    private EvaluationContext CreateTypeContext(ImmutableArray<MetadataBlock> blocks, ICorDebugValue rootValue, out NamedTypeSymbol definition)
    {
        ICorDebugType rootType = rootValue.ExactType;
        (_, ModuleId moduleId, CSharpCompilation compilation) = CompilationIn(blocks, rootType.Class.Module);
        PENamedTypeSymbol currentType = compilation.GetType(moduleId, rootType.Class.Token);
        definition = currentType;
        SynthesizedContextMethodSymbol currentFrame = new SynthesizedContextMethodSymbol(currentType);
        return new EvaluationContext(
            null,
            compilation,
            currentFrame,
            currentSourceMethod: null,
            locals: default,
            inScopeHoistedLocalSlots: ImmutableSortedSet<int>.Empty,
            methodDebugInfo: MethodDebugInfo<TypeSymbol, LocalSymbol>.None);
    }

    private static CSharpCompilation AddRuntimeAccessAttributes(CSharpCompilation compilation)
    {
        string attributes = string.Join("\n", compilation.ReferencedAssemblyNames.Select(identity =>
            $"[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo({SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(identity.Name))})]"));
        string source = $$"""
			{{attributes}}

			namespace System.Runtime.CompilerServices
			{
				[System.AttributeUsage(System.AttributeTargets.Assembly, AllowMultiple = true)]
				internal sealed class IgnoresAccessChecksToAttribute : System.Attribute
				{
					public IgnoresAccessChecksToAttribute(string assemblyName) { }
				}
			}
			""";
        return compilation.AddSyntaxTrees(SyntaxFactory.ParseSyntaxTree(source));
    }

    private static ImmutableArray<byte> CreateIntrinsicMethodsAssembly(string coreLib)
    {
        const string source = """
			namespace Microsoft.VisualStudio.Debugger.Clr;

			public static class IntrinsicMethods
			{
				public static void CreateVariable(System.Type type, string name, System.Guid customTypeInfoPayloadTypeId, byte[] customTypeInfoPayload) { }
				public static object GetObjectByAlias(string name) => throw null;
				public static ref T GetVariableAddress<T>(string name) => throw null;
				public static System.Exception GetException() => throw null;
				public static object GetReturnValue(int index) => throw null;
			}
			""";
        CSharpCompilation compilation = CSharpCompilation.Create(
            "Passenger.DebuggerIntrinsics",
            [SyntaxFactory.ParseSyntaxTree(source)],
            [MetadataReference.CreateFromFile(coreLib)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using MemoryStream stream = new MemoryStream();
        EmitResult result = compilation.Emit(stream);
        if (!result.Success)
        {
            throw new InvalidOperationException(string.Join("; ", result.Diagnostics.Select(diagnostic => diagnostic.GetMessage())));
        }
        return ImmutableArray.Create(stream.ToArray());
    }

    /// <summary>An expression that declares variables (a pattern's, an out argument's) as the one arm of a switch,
    /// <c>0 switch { _ => (e) }</c>, any format specifiers after it kept: a variable declared at an expression's top
    /// compiles as a debugger variable, which a pattern never assigns, and one an arm declares as a local of the
    /// expression's own. A deconstruction that declares its variables stays as written, no arm taking a declaration.</summary>
    private static string ScopeDeclaredVariables(string expression)
    {
        DiagnosticBag diagnostics = DiagnosticBag.GetInstance();
        try
        {
            ExpressionSyntax? syntax = SyntaxHelpers.ParseExpression(expression, isInFieldKeywordContext: false, diagnostics, allowFormatSpecifiers: true, out _);
            if (syntax is null || syntax is AssignmentExpressionSyntax { Left: DeclarationExpressionSyntax }
                || !syntax.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Any())
            {
                return expression;
            }
            return $"0 switch {{ _ => ({expression[..syntax.FullWidth]}) }}{expression[syntax.FullWidth..]}";
        }
        finally
        {
            diagnostics.Free();
        }
    }

    // Takes off an interpolation's alignment that is no number: a DebuggerDisplay fragment's format specifier (nq).
    private sealed class RemoveFormatSpecifierAlignmentRewriter : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitInterpolation(InterpolationSyntax node)
        {
            InterpolationSyntax result = (InterpolationSyntax)base.VisitInterpolation(node)!;
            if (result.AlignmentClause is not null && result.AlignmentClause.Value is not LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NumericLiteralExpression })
            {
                result = result.WithAlignmentClause(null);
            }
            return result;
        }
    }
}
