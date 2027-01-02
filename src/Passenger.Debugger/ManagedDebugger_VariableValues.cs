using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Debugger.ExpressionEvaluator;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.ExpressionEvaluator.Compiler;
using Passenger.Debugger.Interop;
using Passenger.Dap;

namespace Passenger.Debugger;

public enum CorDebugValueFormatKind
{
    None,
    DebuggerDisplay,
    ToString,
    /// <summary>An exception whose types all write System.Exception's ToString, written from what it stores.</summary>
    Exception,
    Tuple,
    AnonymousType
}

public readonly record struct CorDebugValueValueResult(string FriendlyTypeName, string Value, CorDebugValueFormatKind FormatKind, string? DebuggerProxyTypeName, DebuggerDisplay? Display = null);

/// <summary>A value as a variables window shows it: its type and value columns, the proxy its children
/// come from, whether it is an error, and the name its [DebuggerDisplay] gives the row, if any.</summary>
public readonly record struct FormattedValue(string FriendlyTypeName, string Value, string? DebuggerProxyTypeName, bool ResultIsError, string? DisplayName = null)
{
    /// <summary>The debugger's words in the value's place, which the IDE says in the person's language; null for a value read.</summary>
    public Words? Said { get; init; }
}
public partial class ManagedDebugger
{
    public async Task<(string friendlyTypeName, string value, ICorDebugValue? debuggerProxyInstance, bool resultIsError)> GetValueForCorDebugValueAsync(ICorDebugValue corDebugValue, ThreadId threadId, FrameStackDepth frameStackDepth, bool escapeStringValue)
    {
        (string friendlyTypeName, string value, ICorDebugValue? proxyInstance, bool resultIsError, _, _) = await GetDisplayedValueAsync(corDebugValue, threadId, frameStackDepth, escapeStringValue);
        return (friendlyTypeName, value, proxyInstance, resultIsError);
    }

    /// <summary>A value as its row shows it, with the name its [DebuggerDisplay] gives the row, which a
    /// member or an element takes in place of its own, and the debugger's words where they stand in its place.</summary>
    public async Task<(string friendlyTypeName, string value, ICorDebugValue? debuggerProxyInstance, bool resultIsError, string? displayName, Words? said)> GetDisplayedValueAsync(ICorDebugValue corDebugValue, ThreadId threadId, FrameStackDepth frameStackDepth, bool escapeStringValue)
    {
        ArgumentNullException.ThrowIfNull(corDebugValue);
        ResolvedCorDebugValue resolvedValue = ResolveCorDebugValue(corDebugValue);
        FormattedValue formatted = await FormatCorDebugValueAsync(resolvedValue, threadId, frameStackDepth, escapeStringValue);
        ICorDebugValue? proxyInstance = null;
        // A view is made by running its constructor, which no read may while code may not run, nor one of what is listed as stored.
        if (resolvedValue.Value is { } valueToProxy && formatted.DebuggerProxyTypeName is { } debuggerProxyTypeName && !CodeMayNotRun
            && !(valueToProxy.UnwrapDebugValue() is ICorDebugObjectValue held && ListedAsStored(held) is not null))
        {
            (ICorDebugModule? module, string proxyName) = FindProxyType(debuggerProxyTypeName, valueToProxy.ExactType.Class.Module);
            if (module is not null)
            {
                // A view of one construction of a generic type may itself be generic in nothing.
                proxyInstance = await CreateDebuggerProxyInstance(valueToProxy, threadId, module, proxyName,
                    ProxyTypeArguments(debuggerProxyTypeName, valueToProxy.ExactType.Class.Module) ?? (proxyName.Contains('`', StringComparison.Ordinal) ? valueToProxy.ExactType.TypeParameters : []));
            }
            else
            {
                _logger?.Invoke($"The proxy {debuggerProxyTypeName} is in no module the program has loaded");
            }
        }
        return (formatted.FriendlyTypeName, formatted.Value, proxyInstance, formatted.ResultIsError, formatted.DisplayName, formatted.Said);
    }

    private async Task<FormattedValue> FormatCorDebugValueAsync(ResolvedCorDebugValue resolvedValue, ThreadId threadId, FrameStackDepth frameStackDepth, bool escapeStringValue, int nesting = 0)
    {
        if (resolvedValue.Value is not { } valueToFormat)
        {
            return new FormattedValue(resolvedValue.FriendlyTypeNameOverride!, "null", null, false);
        }

        (string? friendlyTypeName, string? value, CorDebugValueFormatKind formatKind, string? debuggerProxyTypeName, DebuggerDisplay? display) = GetValueForCorDebugValue(valueToFormat, escapeStringValue);
        friendlyTypeName = resolvedValue.FriendlyTypeNameOverride ?? friendlyTypeName;
        bool resultIsError = false;
        if (formatKind is CorDebugValueFormatKind.Exception)
        {
            // Its trace is read rather than formatted in the program; where it cannot be, its ToString runs.
            if (await ExceptionTextAsync(valueToFormat, threadId, frameStackDepth) is { } written)
            {
                return new FormattedValue(friendlyTypeName, written, debuggerProxyTypeName, false);
            }
            formatKind = CorDebugValueFormatKind.ToString;
        }
        if (CodeMayNotRun && valueToFormat.UnwrapDebugValue() is ICorDebugObjectValue stored and not ICorDebugStringValue)
        {
            // A well-known collection's count, or a record's members, read from what it stores.
            if (formatKind is CorDebugValueFormatKind.DebuggerDisplay && StoredOf(stored) is { } collection)
            {
                return new FormattedValue(friendlyTypeName, CountShown(collection), null, false);
            }
            if (formatKind is CorDebugValueFormatKind.ToString && nesting < DisplayNesting && await RecordShownAsync(stored, threadId, frameStackDepth, nesting) is { } record)
            {
                return new FormattedValue(friendlyTypeName, record, debuggerProxyTypeName, false);
            }
        }
        if (EvalStatus.ImplicitOff is not null && !EvalStatus.Explicit && formatKind is CorDebugValueFormatKind.ToString)
        {
            // Its ToString does not run while implicit evaluation is off: its type in braces.
            return new FormattedValue(friendlyTypeName, TypeAlone(friendlyTypeName), debuggerProxyTypeName, false);
        }
        string? displayName = null;
        if (formatKind is CorDebugValueFormatKind.Tuple or CorDebugValueFormatKind.AnonymousType)
        {
            ICorDebugObjectValue objectValue = valueToFormat.UnwrapDebugValue() as ICorDebugObjectValue
                ?? throw new DebuggerException(DebuggerWords.NotFormattable(Words.Named(formatKind)));
            (value, resultIsError) = await FormatCompositeValueAsync(objectValue, threadId, frameStackDepth, formatKind);
        }
        else if (formatKind is CorDebugValueFormatKind.ToString)
        {
            // Fast path to avoid EE, which is far slower
            ICorDebugFunction toStringFunction = FindMethodOnType(valueToFormat.ExactType, "ToString", [], false, false) ?? throw new DebuggerException(DebuggerWords.NoToString(friendlyTypeName));
            ICorDebugThread thread = _process!.GetThread(threadId.Value);
            ICorDebugType[] typeParameters = DeclaringTypeOf(valueToFormat.ExactType, toStringFunction).TypeParameters;
            ICorDebugValue result;
            try
            {
                result = await thread.CreateEval().CallParameterizedFunctionAsync(ProcessRuntimeEventsUntilEvalEvent, EvalStatus, toStringFunction, typeParameters.Length, typeParameters, 1, [valueToFormat], throwOnException: true) ?? throw new DebuggerException(DebuggerWords.ToStringNoValue(friendlyTypeName));
            }
            catch (EvalException)
            {
                // A ToString that throws, never returns or cannot run: its type in braces, its fields there to open.
                return new FormattedValue(friendlyTypeName, TypeAlone(friendlyTypeName), debuggerProxyTypeName, false);
            }
            try
            {
                value = (result.UnwrapDebugValue() as ICorDebugStringValue)?.String ?? throw new DebuggerException(DebuggerWords.ToStringNotString(friendlyTypeName));
            }
            finally
            {
                if (result is ICorDebugHandleValue handle)
                {
                    handle.TryDispose();
                }
            }
        }
        else if (formatKind is CorDebugValueFormatKind.DebuggerDisplay && display is not null)
        {
            if (DisplayFormat.DisplayMisread(display.Value) is { } misread)
            {
                // Its braces would be read otherwise than its type's author meant: how to write one, in its place.
                return new FormattedValue(display.Type ?? friendlyTypeName, misread.English, debuggerProxyTypeName, true) { Said = misread };
            }
            if (nesting >= DisplayNesting)
            {
                value = TypeAlone(friendlyTypeName);
            }
            else
            {
                (value, resultIsError, string? shownType) = await RenderDebuggerDisplayAsync(display.Value, valueToFormat, threadId, frameStackDepth, nesting);
                if (resultIsError && EvalStatus.ImplicitOff is not null && !EvalStatus.Explicit)
                {
                    // While implicit evaluation is off a display reads only fields, which run no code: one needing more is its type in braces.
                    return new FormattedValue(friendlyTypeName, TypeAlone(friendlyTypeName), debuggerProxyTypeName, false);
                }
                if (display.Name is { } nameFormat)
                {
                    (displayName, _, _) = await RenderDebuggerDisplayAsync(nameFormat, valueToFormat, threadId, frameStackDepth, nesting);
                    // A row named by its display that shows one value alone (a dictionary's key and value) stands for that value.
                    friendlyTypeName = shownType ?? friendlyTypeName;
                }
            }
            friendlyTypeName = display.Type ?? friendlyTypeName;
        }
        return new FormattedValue(friendlyTypeName, value, debuggerProxyTypeName, resultIsError, displayName);
    }

    /// <summary>The module holding the type a [DebuggerTypeProxy] names, and its name there: in the assembly an
    /// assembly-qualified name gives, else in the shown type's own module or CoreLib, as the runtime resolves it. A null
    /// module where no module the program has loaded holds it, so the value opens into its own members.</summary>
    private (ICorDebugModule? Module, string TypeName) FindProxyType(string proxyTypeName, ICorDebugModule shownModule)
    {
        int depth = 0;
        int comma = -1;
        for (int at = 0; at < proxyTypeName.Length && comma < 0; at++)
        {
            depth += proxyTypeName[at] switch { '[' => 1, ']' => -1, _ => 0 };
            comma = proxyTypeName[at] == ',' && depth == 0 ? at : -1;
        }
        string typeName = (comma < 0 ? proxyTypeName : proxyTypeName[..comma]).Trim();
        // A generic proxy is found by its definition, made with the type arguments its name gives, else the value's own.
        typeName = typeName.IndexOf('[', StringComparison.Ordinal) is var arguments and >= 0 ? typeName[..arguments] : typeName;
        string? assemblyName = comma < 0 ? null : proxyTypeName[(comma + 1)..].Split(',')[0].Trim();
        ModuleInfo? coreLib = CoreLib;
        // One a reference assembly names (System.Runtime) is defined where it forwards to, which is CoreLib or another loaded.
        IEnumerable<ICorDebugModule> candidates = assemblyName is null
            ? [shownModule, .. coreLib is not null ? [coreLib.Module] : Array.Empty<ICorDebugModule>()]
            : _modules.Values.OrderBy(module => string.Equals(AssemblyNameOf(module), assemblyName, StringComparison.OrdinalIgnoreCase) ? 0 : module == coreLib ? 1 : 2)
                .Select(module => module.Module);
        foreach (ICorDebugModule candidate in candidates)
        {
            if (candidate.GetMetaDataInterface<IMetaDataImport>().FindMaybeNestedTypeDefByNameOrNull(typeName) is not null)
            {
                return (candidate, typeName);
            }
        }
        return (null, typeName);
    }

    /// <summary>The type arguments a [DebuggerTypeProxy] names for its generic type (typeof(View&lt;Variant&gt;) on a type that
    /// is not generic), each found as <see cref="FindProxyType"/> finds the proxy: View`1[Variant] where it is the attribute's
    /// assembly's, View`1[[Int32, System.Runtime]] where another's. Null for a name that gives none, or one no module the
    /// program has loaded holds, where the value's own type arguments instantiate it.</summary>
    private ICorDebugType[]? ProxyTypeArguments(string proxyTypeName, ICorDebugModule shownModule)
    {
        int open = proxyTypeName.IndexOf('[', StringComparison.Ordinal);
        if (open < 0 || !proxyTypeName.Contains('`', StringComparison.Ordinal))
        {
            return null;
        }
        List<ICorDebugType> arguments = [];
        int depth = 0;
        int start = open + 1;
        for (int at = open + 1; at < proxyTypeName.Length; at++)
        {
            char c = proxyTypeName[at];
            if (c == '[')
            {
                depth++;
            }
            else if ((c is ',' or ']') && depth == 0)
            {
                string argument = proxyTypeName[start..at].Trim();
                if (ProxyTypeArgument(argument.StartsWith('[') && argument.EndsWith(']') ? argument[1..^1] : argument, shownModule) is not { } found)
                {
                    return null;
                }
                arguments.Add(found);
                start = at + 1;
                if (c == ']')
                {
                    break;
                }
            }
            else if (c == ']')
            {
                depth--;
            }
        }
        return [.. arguments];
    }

    /// <summary>One type argument of a proxy's name, as an attribute writes it, with its own arguments.</summary>
    private ICorDebugType? ProxyTypeArgument(string name, ICorDebugModule shownModule)
    {
        (ICorDebugModule? module, string typeName) = FindProxyType(name, shownModule);
        if (module?.GetMetaDataInterface<IMetaDataImport>().FindMaybeNestedTypeDefByNameOrNull(typeName) is not { } definition)
        {
            return null;
        }
        ICorDebugType[] arguments = ProxyTypeArguments(name, module) ?? [];
        bool valueType = EvaluationMetadataResolver.IsValueType(new ResolvedRuntimeType(GetModuleInfoForModule(module), MetadataTokens.TypeDefinitionHandle(definition.Rid)));
        return ((ICorDebugClass2)module.GetClassFromToken(definition)).GetParameterizedType(valueType ? CorElementType.VALUETYPE : CorElementType.CLASS, arguments.Length, arguments);
    }

    private static string? AssemblyNameOf(ModuleInfo module) => AssemblyNameOf(module.MetadataReader);

    private static string? AssemblyNameOf(ModuleMetadataReader metadata) =>
        metadata.PeMetadataReader is { IsAssembly: true } reader ? reader.GetString(reader.GetAssemblyDefinition().Name) : null;

    /// <summary>The [DebuggerTypeProxy] made for a value, or null when no constructor of it takes the value or the one that
    /// does throws, so the value opens into its own members rather than the exception's.</summary>
    private async Task<ICorDebugValue?> CreateDebuggerProxyInstance(ICorDebugValue value, ThreadId threadId, ICorDebugModule module, string proxyTypeName, ICorDebugType[] typeArguments)
    {
        IMetaDataImport metadataImport = module.GetMetaDataInterface<IMetaDataImport>();
        mdTypeDef? proxyTypeDef = metadataImport.FindMaybeNestedTypeDefByNameOrNull(proxyTypeName);
        ArgumentNullException.ThrowIfNull(proxyTypeDef);
        if (ConstructorTaking(module, proxyTypeDef.Value, value.ExactType, typeArguments) is not { } constructor)
        {
            _logger?.Invoke($"The proxy {proxyTypeName} has no constructor taking a {GetCorDebugTypeFriendlyName(value.ExactType)}");
            return null;
        }
        ICorDebugEval eval = _process!.GetThread(threadId.Value).CreateEval();
        try
        {
            return await eval.NewParameterizedObjectAsync(ProcessRuntimeEventsUntilEvalEvent, EvalStatus, module.GetFunctionFromToken(constructor), typeArguments.Length, typeArguments, 1, [value], throwOnException: true);
        }
        catch (EvalException error)
        {
            _logger?.Invoke($"The proxy {proxyTypeName} failed: {error.Message}");
            return null;
        }
    }

    /// <summary>The proxy's constructor of one parameter typed as the value's type, a type it derives from or an interface it
    /// implements (by their definitions), or as a type argument the proxy is made with that is one of those: a constructor
    /// given a value of another type reads it at that type's fields' places, which may end the program (PriorityQueue's
    /// view has one for the queue and one for its UnorderedItems).</summary>
    private mdMethodDef? ConstructorTaking(ICorDebugModule module, mdTypeDef proxy, ICorDebugType valueType, ICorDebugType[] typeArguments)
    {
        MetadataReader reader = GetModuleInfoForModule(module).MetadataReader.PeMetadataReader;
        foreach (MethodDefinitionHandle handle in reader.GetTypeDefinition(MetadataTokens.TypeDefinitionHandle(proxy.Rid)).GetMethods())
        {
            MethodDefinition method = reader.GetMethodDefinition(handle);
            if ((method.Attributes & System.Reflection.MethodAttributes.Static) == 0 && reader.GetString(method.Name) == ".ctor"
                && method.DecodeSignature(SignatureKeyProvider.Dotted, genericContext: null).ParameterTypes is [string parameter]
                && ParameterDefinition(parameter, typeArguments) is { } taken && IsOrInherits(valueType, taken))
            {
                return new mdMethodDef((uint)MetadataTokens.GetToken(handle));
            }
        }
        return null;
    }

    /// <summary>The definition a parameter's type is, without its type arguments ("System.Collections.Generic.ICollection`1"),
    /// a type parameter's as the proxy is made; null for one no value is (an array, a pointer, a reference).</summary>
    private static string? ParameterDefinition(string parameter, ICorDebugType[] typeArguments)
    {
        if (parameter.StartsWith('!') && !parameter.StartsWith("!!", StringComparison.Ordinal))
        {
            return int.TryParse(parameter.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < typeArguments.Length
                && HasDefinition(typeArguments[index])
                ? DefinitionOf(typeArguments[index])
                : null;
        }
        return parameter.EndsWith(']') || parameter.EndsWith('*') || parameter.EndsWith('&') ? null : CSharpTypeNames.WithoutTypeArguments(parameter);
    }

    /// <summary>Whether a type is the definition named, derives from it, or implements it.</summary>
    private bool IsOrInherits(ICorDebugType type, string definition)
    {
        for (ICorDebugType? current = type; current is not null && HasDefinition(current); current = current.Base)
        {
            if (DefinitionOf(current) == definition)
            {
                return true;
            }
        }
        return Implements(type, name => CSharpTypeNames.WithoutTypeArguments(name) == definition);
    }

    private static bool HasDefinition(ICorDebugType type) =>
        type.Type is CorElementType.CLASS or CorElementType.VALUETYPE or CorElementType.OBJECT or CorElementType.STRING;

    /// <summary>A class's or struct's definition by name, its nested types joined by '.' as <see cref="SignatureKeyProvider.Dotted"/> writes them.</summary>
    private static string DefinitionOf(ICorDebugType type) =>
        MetadataTypeNames.Of(type.Class.Module.GetMetaDataInterface<IMetaDataImport>(), type.Class.Token, '.');

    private CorDebugValueValueResult GetValueForCorDebugValue(ICorDebugValue corDebugValue, bool escapeStringValue)
    {
        return corDebugValue switch
        {
            ICorDebugBoxValue corDebugBoxValue => GetCorDebugBoxValue_Value_AsString(corDebugBoxValue, escapeStringValue),
            ICorDebugArrayValue corDebugArrayValue => Get_CorDebugArrayValue_AsString(corDebugArrayValue),
            ICorDebugStringValue stringValue => Get_CorDebugStringValue_AsString(stringValue, escapeStringValue),

            ICorDebugContext corDebugContext => throw new NotImplementedException(),
            ICorDebugObjectValue corDebugObjectValue => GetCorDebugObjectValue_Value_AsString(corDebugObjectValue, escapeStringValue),
            ICorDebugReferenceValue corDebugReferenceValue => GetCorDebugReferenceValue_Value_AsString(corDebugReferenceValue, escapeStringValue),

            ICorDebugHeapValue corDebugHeapValue => throw new NotImplementedException(),
            ICorDebugGenericValue corDebugGenericValue => GetCorDebugGenericValue_Value_AsString(corDebugGenericValue),  // This should be already handled by the above classes, so we should never get here
            _ => throw new ArgumentOutOfRangeException(nameof(corDebugValue))
        };
    }

    private static CorDebugValueValueResult Get_CorDebugStringValue_AsString(ICorDebugStringValue corDebugStringValue, bool escapeStringValue)
    {
        string text = corDebugStringValue.String;
        if (escapeStringValue)
        {
            text = SymbolDisplay.FormatLiteral(text, quote: true);
        }

        return new("string", text, CorDebugValueFormatKind.None, null);
    }

    public static CorDebugValueValueResult Get_CorDebugArrayValue_AsString(ICorDebugArrayValue corDebugArrayValue)
    {
        string typeName = GetCorDebugTypeFriendlyName(corDebugArrayValue.ExactType);
        return new(typeName, ArrayShown(typeName, corDebugArrayValue.GetDimensions(corDebugArrayValue.Rank)), CorDebugValueFormatKind.None, null);
    }

    /// <summary>An array's text as Variables shows it, live or recorded: its element type as C# writes it, then its first
    /// brackets holding each dimension's length, then the rest of its type's brackets ("int[2, 3]", "Item[3][]").</summary>
    private static string ArrayShown(string typeName, IReadOnlyList<uint> dimensions)
    {
        (string element, string rest) = ArrayParts(TypeNames.Short(typeName));
        return string.Create(CultureInfo.InvariantCulture, $"{element}[{string.Join(", ", dimensions)}]{rest}");
    }

    /// <summary>An array type's name in two, about its own brackets, the first after its element type's name: that name, and
    /// the brackets after its own, an array's elements' own ("int" and "" of "int[,]", "int" and "[]" of "int[][]").</summary>
    private static (string Element, string After) ArrayParts(string typeName)
    {
        ReadOnlySpan<char> typeNameSpan = typeName.AsSpan();
        int arraySuffixStart = typeNameSpan.Length;
        while (arraySuffixStart > 0 && typeNameSpan[arraySuffixStart - 1] == ']')
        {
            arraySuffixStart = typeNameSpan[..arraySuffixStart].LastIndexOf('[');
        }
        int own = typeNameSpan[arraySuffixStart..].IndexOf(']');
        return own < 0 ? (typeName, string.Empty) : (typeName[..arraySuffixStart], typeName[(arraySuffixStart + own + 1)..]);
    }

    private CorDebugValueValueResult GetCorDebugBoxValue_Value_AsString(ICorDebugBoxValue corDebugBoxValue, bool escapeStringValue)
    {
        ICorDebugObjectValue unboxedValue = corDebugBoxValue.Object;
        return BoxedPrimitive(unboxedValue) ?? GetValueForCorDebugValue(unboxedValue, escapeStringValue);
    }

    /// <summary>A boxed primitive as the primitive itself reads (true, 65 'A', 1.5), none of its code run; null for any other
    /// boxed value.</summary>
    private static CorDebugValueValueResult? BoxedPrimitive(ICorDebugObjectValue unboxed)
    {
        string typeName = GetCorDebugTypeFriendlyName(unboxed.ExactType);
        return PrimitiveTypes.OfKeyword(typeName) is { IsPrimitiveValue: true, Code: { } code } && unboxed is ICorDebugGenericValue held
            ? new(typeName, PrimitiveText(MetadataTypeNames.ElementTypeOf(code), held.GetValueAsBytes()), CorDebugValueFormatKind.None, null)
            : null;
    }

    private CorDebugValueValueResult GetCorDebugObjectValue_Value_AsString(ICorDebugObjectValue corDebugObjectValue, bool escapeStringValue)
    {
        ICorDebugModule module = corDebugObjectValue.Class.Module;
        IMetaDataImport metaDataImport = module.GetMetaDataInterface<IMetaDataImport>();
        string? baseTypeName = corDebugObjectValue.ExactType.Base is { } baseType ? GetCorDebugTypeFriendlyName(baseType) : null; // ExactType.Base is null when ExactType is System.Object
        if (baseTypeName is "System.Enum")
        {
            mdFieldDef valueFieldDef = metaDataImport.FindField(corDebugObjectValue.Class.Token, "value__", 0, 0);
            ICorDebugValue valueField = corDebugObjectValue.GetFieldValue(corDebugObjectValue.Class, valueFieldDef);
            CorDebugValueValueResult value = GetValueForCorDebugValue(valueField, escapeStringValue);

            string enumDisplayValue = GetEnumDisplayValue(metaDataImport, corDebugObjectValue.Class.Token, value.Value);
            return new(GetCorDebugTypeFriendlyName(corDebugObjectValue.ExactType), enumDisplayValue, CorDebugValueFormatKind.None, null);
        }
        string typeName = GetCorDebugTypeFriendlyName(corDebugObjectValue.ExactType);
        bool hasDebuggerTypeProxyAttribute = metaDataImport.TryGetCustomAttributeByName(corDebugObjectValue.Class.Token, "System.Diagnostics.DebuggerTypeProxyAttribute", out nint debuggerTypeProxyAttributePointer, out uint debuggerTypeProxyAttributeSize) is Cor.S_OK;

        // A view an assembly declares for the type is taken as its own, before the one it carries.
        string? debugProxyTypeName = TargetedAt(corDebugObjectValue.ExactType).LastOrDefault(t => t.Proxy is not null)?.Proxy
            ?? (hasDebuggerTypeProxyAttribute ? GetCustomAttributeResultString(debuggerTypeProxyAttributePointer, debuggerTypeProxyAttributeSize) : null);
        if (IsTupleType(typeName))
        {
            return new(typeName, "", CorDebugValueFormatKind.Tuple, debugProxyTypeName);
        }
        if (typeName.StartsWith("<>f__AnonymousType", StringComparison.Ordinal))
        {
            return new(typeName, "", CorDebugValueFormatKind.AnonymousType, debugProxyTypeName);
        }
        if (FindDebuggerDisplay(corDebugObjectValue.ExactType) is { } display)
        {
            return new(typeName, display.Value, CorDebugValueFormatKind.DebuggerDisplay, debugProxyTypeName, display);
        }
        if (corDebugObjectValue.ExactType.IsExceptionType())
        {
            return new(typeName, "", Declares(corDebugObjectValue.ExactType, "ToString") ? CorDebugValueFormatKind.ToString : CorDebugValueFormatKind.Exception, debugProxyTypeName);
        }
        if (typeName == "decimal")
        {
            // Read from its fields, not by its ToString, which would run the program.
            string decimalString = GetDecimalValueString(corDebugObjectValue);
            return new(typeName, decimalString, CorDebugValueFormatKind.None, null);
        }
        if (TypeOverridesToString(corDebugObjectValue.ExactType))
        {
            return new(typeName, "", CorDebugValueFormatKind.ToString, debugProxyTypeName);
        }

        return new(typeName, TypeAlone(typeName), CorDebugValueFormatKind.None, debugProxyTypeName);
    }

    /// Returns true if <paramref name="corDebugType"/> or any of its base types (up to but not
    /// including System.Object / System.ValueType) declares a no-arg "ToString" method directly on itself.
    private static bool TypeOverridesToString(ICorDebugType corDebugType)
    {
        ICorDebugType? type = corDebugType;
        while (type is not null)
        {
            ICorDebugClass cls = type.Class;
            ICorDebugModule module = cls.Module;
            IMetaDataImport metaDataImport = module.GetMetaDataInterface<IMetaDataImport>();
            string typeName = metaDataImport.GetTypeDefProps(cls.Token).szTypeDef;
            if (typeName is "System.Object" or "System.ValueType")
            {
                return false;
            }

            foreach (mdMethodDef methodToken in metaDataImport.EnumMethods(cls.Token))
            {
                (string szMethod, mdTypeDef pClass, CorMethodAttr pdwAttr, nint ppvSigBlob, int pcbSigBlob, int pulCodeRVA, int pdwImplFlags) methodProps = metaDataImport.GetMethodProps(methodToken);
                CorMethodAttr methodAttr = methodProps.pdwAttr;
                if (methodProps.szMethod is "ToString" && methodAttr.IsMdStatic() is false && methodAttr.IsMdVirtual() && methodAttr.IsMdNewSlot() is false && Marshal.ReadByte(methodProps.ppvSigBlob, 1) is var parameterCount && parameterCount is 0)
                {
                    return true;
                }
            }
            type = type.Base;
        }
        return false;
    }

    private static ICorDebugValue? GetUnderlyingValueOrNullFromNullableStruct(ICorDebugObjectValue corDebugObjectValue)
    {
        ICorDebugModule module = corDebugObjectValue.Class.Module;
        IMetaDataImport metaDataImport = module.GetMetaDataInterface<IMetaDataImport>();
        mdFieldDef hasValueFieldDef = metaDataImport.FindField(corDebugObjectValue.Class.Token, "hasValue", 0, 0);
        mdFieldDef valueFieldDef = metaDataImport.FindField(corDebugObjectValue.Class.Token, "value", 0, 0);

        ICorDebugValue hasValueDebugObjectValue = corDebugObjectValue.GetFieldValue(corDebugObjectValue.Class, hasValueFieldDef);
        CorDebugValueValueResult hasValueValue = GetCorDebugGenericValue_Value_AsString((ICorDebugGenericValue)hasValueDebugObjectValue.UnwrapDebugValue());
        if (hasValueValue.Value is "false")
        {
            return null;
        }

        ICorDebugValue valueValue = corDebugObjectValue.GetFieldValue(corDebugObjectValue.Class, valueFieldDef);
        return valueValue;
    }

    private static bool TryGetNullableUnderlyingValue(ICorDebugValue corDebugValue, out string nullableTypeName, out ICorDebugValue? underlyingValue)
    {
        nullableTypeName = "";
        underlyingValue = null;
        if (corDebugValue.UnwrapDebugValue() is not ICorDebugObjectValue objectValue)
        {
            return false;
        }

        IMetaDataImport metadata = objectValue.Class.Module.GetMetaDataInterface<IMetaDataImport>();
        if (metadata.GetTypeDefProps(objectValue.Class.Token).szTypeDef is not "System.Nullable`1")
        {
            return false;
        }

        nullableTypeName = GetCorDebugTypeFriendlyName(objectValue.ExactType);
        underlyingValue = GetUnderlyingValueOrNullFromNullableStruct(objectValue);
        return true;
    }

    private readonly record struct ResolvedCorDebugValue(ICorDebugValue? Value, string? FriendlyTypeNameOverride);

    /// <summary>A value as it is shown: a by-reference slot's (a ref, in or out parameter, a ref local, a struct's this) what
    /// it refers to, as a copy of it shows; a nullable's underlying value under its own type's name, and a union's (C# 15)
    /// the value it holds, as that value's type; either holding none, null.</summary>
    private static ResolvedCorDebugValue ResolveCorDebugValue(ICorDebugValue corDebugValue)
    {
        if (corDebugValue is ICorDebugReferenceValue { Type: CorElementType.BYREF, IsNull: false } byReference)
        {
            corDebugValue = byReference.Dereference();
        }
        if (TryGetNullableUnderlyingValue(corDebugValue, out string? nullableTypeName, out ICorDebugValue? underlyingValue))
        {
            return new(underlyingValue, nullableTypeName);
        }
        return TryGetUnionValue(corDebugValue, out string? unionTypeName, out ICorDebugValue? held)
            ? new(held, held is null ? unionTypeName : null)
            : new(corDebugValue, null);
    }

    /// <summary>Whether a value is a union the compiler made ([Union], its value in an auto-property's field), with the
    /// union's type name and the value it holds, null when none.</summary>
    private static bool TryGetUnionValue(ICorDebugValue corDebugValue, out string unionTypeName, out ICorDebugValue? held)
    {
        unionTypeName = "";
        held = null;
        if (corDebugValue.UnwrapDebugValue() is not ICorDebugObjectValue objectValue || objectValue.Type is CorElementType.STRING)
        {
            return false;
        }
        IMetaDataImport metadata = objectValue.Class.Module.GetMetaDataInterface<IMetaDataImport>();
        if (metadata.TryGetCustomAttributeByName(objectValue.Class.Token, "System.Runtime.CompilerServices.UnionAttribute", out _, out _) is not Cor.S_OK
            || metadata.EnumFieldsWithName(objectValue.Class.Token, ModuleMetadataReader.BackingField("Value")).SingleOrDefault() is not { IsNil: false } field)
        {
            return false;
        }
        unionTypeName = GetCorDebugTypeFriendlyName(objectValue.ExactType);
        ICorDebugValue value = objectValue.GetFieldValue(objectValue.Class, field);
        held = value is ICorDebugReferenceValue { IsNull: true } ? null : value;
        return true;
    }

    private CorDebugValueValueResult GetCorDebugReferenceValue_Value_AsString(ICorDebugReferenceValue corDebugReferenceValue, bool escapeStringValue)
    {
        if (corDebugReferenceValue.Type is CorElementType.PTR)
        {
            // A pointer is its address, never the value it points at, which it opens to.
            return new(GetCorDebugTypeFriendlyName(corDebugReferenceValue.ExactType), Address(corDebugReferenceValue), CorDebugValueFormatKind.None, null);
        }
        if (corDebugReferenceValue.IsNull)
        {
            // Its type even though it is null, where the runtime gives one: a null it holds of no type is an object's.
            string typeName = corDebugReferenceValue.ExactType is { } type ? GetCorDebugTypeFriendlyName(type) : "object";
            return new(typeName, "null", CorDebugValueFormatKind.None, null);
        }
        ICorDebugValue referencedValue = corDebugReferenceValue.Dereference();
        CorDebugValueValueResult value = GetValueForCorDebugValue(referencedValue, escapeStringValue);
        return value;
    }

    /// <summary>A pointer's address, as C# writes one in hexadecimal.</summary>
    internal static string Address(ICorDebugReferenceValue pointer) => Address(pointer.Value.Value);

    private static string Address(ulong address) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"0x{address:x16}");

    internal static string GetCorDebugTypeFriendlyName(ICorDebugType corDebugType) => TypeName(corDebugType, global: false);

    /// <summary>A type as an expression names it from any scope: from the global namespace, where nothing in scope hides it.</summary>
    internal static string GetCorDebugTypeGlobalName(ICorDebugType corDebugType) => TypeName(corDebugType, global: true);

    [VerbatimWords("a type, as C# writes it")]
    private static string TypeName(ICorDebugType corDebugType, bool global)
    {
        string? primitiveName = GetFriendlyTypeName(corDebugType.Type);
        if (primitiveName is not null)
        {
            return primitiveName;
        }
        if (corDebugType.Type is CorElementType.PTR)
        {
            return $"{TypeName(corDebugType.FirstTypeParameter, global)}*";
        }
        if (corDebugType.Type is CorElementType.BYREF)
        {
            return $"ref {TypeName(corDebugType.FirstTypeParameter, global)}";
        }

        if (corDebugType.Type is CorElementType.SZARRAY)
        {
            string elementName = TypeName(corDebugType.FirstTypeParameter, global);
            return $"{elementName}[]";
        }
        if (corDebugType.Type is CorElementType.ARRAY)
        {
            string elementName = TypeName(corDebugType.FirstTypeParameter, global);
            return $"{elementName}[{new string(',', corDebugType.Rank - 1)}]";
        }
        // Type parameters cover enclosing types too, each level taking as many as its arity (`1, `2), outermost first.
        ICorDebugClass corDebugClass = corDebugType.Class;
        string name = MetadataTypeNames.Of(corDebugClass.Module.GetMetaDataInterface<IMetaDataImport>(), corDebugClass.Token, '.');
        string[] typeArguments = [.. corDebugType.TypeParameters.Select(argument => TypeName(argument, global))];
        string closed = CSharpTypeNames.Closed(name, typeArguments, spelledNullable: false) ?? name;
        return PrimitiveTypes.Named(closed)?.Keyword ?? (global ? $"global::{closed}" : closed);
    }

    public static unsafe CorDebugValueValueResult GetCorDebugGenericValue_Value_AsString(ICorDebugGenericValue corDebugGenericValue)
    {
        int size = corDebugGenericValue.Size;
        // Read by its type's width, never past the room, whatever size the value says: what it leaves unwritten reads as zero.
        nint buffer = (nint)NativeMemory.AllocZeroed((nuint)Math.Max(size, sizeof(long)));
        try
        {
            corDebugGenericValue.GetValue(buffer);
            string value = PrimitiveText(corDebugGenericValue.Type, new ReadOnlySpan<byte>((void*)buffer, size));
            string friendlyTypeName = GetFriendlyTypeName(corDebugGenericValue.Type) ?? throw new ArgumentOutOfRangeException();
            return new(friendlyTypeName, value, CorDebugValueFormatKind.None, null);
        }
        finally
        {
            NativeMemory.Free((void*)buffer);
        }
    }

    /// <summary>A primitive's value as its row shows it, from its bytes as the runtime holds them (little-endian on every
    /// processor it runs on): as wide as its type, what the bytes leave out read as zero, a native integer as wide as they are.</summary>
    internal static string PrimitiveText(CorElementType type, ReadOnlySpan<byte> bytes)
    {
        Span<byte> room = stackalloc byte[sizeof(long)];
        room.Clear();
        bytes[..Math.Min(bytes.Length, room.Length)].CopyTo(room);
        return type switch
        {
            CorElementType.VOID => "void",
            CorElementType.BOOLEAN => room[0] != 0 ? "true" : "false",
            CorElementType.CHAR => BinaryPrimitives.ReadUInt16LittleEndian(room) is var v ? string.Create(CultureInfo.InvariantCulture, $"{v} '{(char)v}'") : throw new UnreachableException(),
            CorElementType.I1 => ((sbyte)room[0]).ToString(CultureInfo.InvariantCulture),
            CorElementType.I2 => BinaryPrimitives.ReadInt16LittleEndian(room).ToString(CultureInfo.InvariantCulture),
            CorElementType.I4 => BinaryPrimitives.ReadInt32LittleEndian(room).ToString(CultureInfo.InvariantCulture),
            CorElementType.I8 => BinaryPrimitives.ReadInt64LittleEndian(room).ToString(CultureInfo.InvariantCulture),
            CorElementType.U1 => room[0].ToString(CultureInfo.InvariantCulture),
            CorElementType.U2 => BinaryPrimitives.ReadUInt16LittleEndian(room).ToString(CultureInfo.InvariantCulture),
            CorElementType.U4 => BinaryPrimitives.ReadUInt32LittleEndian(room).ToString(CultureInfo.InvariantCulture),
            CorElementType.U8 => BinaryPrimitives.ReadUInt64LittleEndian(room).ToString(CultureInfo.InvariantCulture),
            CorElementType.R4 => BinaryPrimitives.ReadSingleLittleEndian(room).ToString(CultureInfo.InvariantCulture),
            CorElementType.R8 => BinaryPrimitives.ReadDoubleLittleEndian(room).ToString(CultureInfo.InvariantCulture),
            CorElementType.I => bytes.Length is 4 ? BinaryPrimitives.ReadInt32LittleEndian(room).ToString(CultureInfo.InvariantCulture) : BinaryPrimitives.ReadInt64LittleEndian(room).ToString(CultureInfo.InvariantCulture),
            CorElementType.U => bytes.Length is 4 ? BinaryPrimitives.ReadUInt32LittleEndian(room).ToString(CultureInfo.InvariantCulture) : BinaryPrimitives.ReadUInt64LittleEndian(room).ToString(CultureInfo.InvariantCulture),
            CorElementType.STRING or CorElementType.PTR or CorElementType.BYREF => throw new ArgumentOutOfRangeException(nameof(type)),
            CorElementType.VALUETYPE or CorElementType.CLASS => throw new NotImplementedException(),
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
    }

    private static object? GetLiteralValue(IntPtr ppValue, CorElementType elementType, int pcchValue)
    {
        if (ppValue == IntPtr.Zero)
        {
            return elementType is CorElementType.STRING or CorElementType.CLASS or CorElementType.OBJECT or CorElementType.VOID ? null : throw new ArgumentNullException(nameof(ppValue));
        }

        object? result = elementType switch
        {
            CorElementType.BOOLEAN => Marshal.ReadByte(ppValue) != 0,
            CorElementType.CHAR => (char)Marshal.ReadInt16(ppValue),
            CorElementType.I1 => (sbyte)Marshal.ReadByte(ppValue),
            CorElementType.I2 => Marshal.ReadInt16(ppValue),
            CorElementType.I4 => Marshal.ReadInt32(ppValue),
            CorElementType.I8 => Marshal.ReadInt64(ppValue),
            CorElementType.U1 => Marshal.ReadByte(ppValue),
            CorElementType.U2 => (ushort)Marshal.ReadInt16(ppValue),
            CorElementType.U4 => (uint)Marshal.ReadInt32(ppValue),
            CorElementType.U8 => (ulong)Marshal.ReadInt64(ppValue),
            CorElementType.R4 => BitConverter.Int32BitsToSingle(Marshal.ReadInt32(ppValue)),
            CorElementType.R8 => BitConverter.Int64BitsToDouble(Marshal.ReadInt64(ppValue)),
            CorElementType.STRING => Marshal.PtrToStringUni(ppValue, pcchValue),
            CorElementType.CLASS => null,
            CorElementType.OBJECT => null,
            CorElementType.VOID => null,
            _ => throw new ArgumentOutOfRangeException(nameof(elementType), $"Unsupported literal type: {elementType}"),
        };
        return result;
    }

    private static string? GetFriendlyTypeName(CorElementType elementType) => MetadataTypeNames.PrimitiveOf(elementType)?.Keyword;
}
