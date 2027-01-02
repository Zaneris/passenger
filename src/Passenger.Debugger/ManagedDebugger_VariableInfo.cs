using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.PresentationHintModels;
using ZLinq;
using Passenger.Languages.CSharp;

namespace Passenger.Debugger;

public partial class ManagedDebugger
{
    /// <summary>A frame's rows: its arguments, then its locals, those its state machine or closure hoists among them, without
    /// what Razor made for a component's markup (<see cref="RazorNames"/>).</summary>
    private async Task AddFrameVariables(ModuleInfo module, ICorDebugFunction function, List<VariableInfo> result, ThreadId threadId, FrameStackDepth stackDepth)
    {
        List<VariableInfo> named = [];
        ICorDebugValue? hoisted = await AddArguments(module, function, named, threadId, stackDepth);
        await AddLocalVariables(module, function, named, threadId, stackDepth, hoisted);
        if (named.Exists(static v => v.Name.StartsWith("__", StringComparison.Ordinal)))
        {
            string method = module.Module.GetMetaDataInterface<IMetaDataImport>().GetMethodProps(function.Token).szMethod;
            string? file = module.MetadataReader.VisibleSequencePoints(function.Token) is [var first, ..] ? first.Document : null;
            named.RemoveAll(v => RazorNames.IsMade(v.Name, v.Type, method, file));
        }
        result.AddRange(named);
        await AddStaticLocals(module, function, result, threadId, stackDepth);
    }

    /// <summary>The Static locals of a Visual Basic method, which its compiler keeps as fields of the method's type.</summary>
    private async Task AddStaticLocals(ModuleInfo module, ICorDebugFunction function, List<VariableInfo> result, ThreadId threadId, FrameStackDepth stackDepth)
    {
        foreach ((mdFieldDef field, string name, bool shared) in module.MetadataReader.StaticLocalsOf(function.Token))
        {
            await WithFailureHandling(result, name, async () =>
            {
                ICorDebugILFrame frame = GetIlFrameForThreadIdAndStackDepth(threadId, stackDepth);
                ICorDebugValue? value;
                if (shared)
                {
                    int arity = module.MetadataReader.TypeArityOf(function.Token);
                    ICorDebugType type = ((ICorDebugClass2)function.Class).GetParameterizedType(CorElementType.CLASS, arity, [.. frame.TypeParameters.Take(arity)]);
                    value = await GetStaticFieldValueAsync(type, field, threadId, stackDepth);
                }
                else
                {
                    value = frame.Arguments[0].UnwrapDebugValueToObjectOrNull()?.GetFieldValue(function.Class, field);
                }
                if (value is not null)
                {
                    await AddValueRow(result, name, CSharpNames.Written(name), value, threadId, stackDepth);
                }
            });
        }
    }

    private async Task AddLocalVariables(ModuleInfo module, ICorDebugFunction corDebugFunction, List<VariableInfo> result, ThreadId threadId, FrameStackDepth stackDepth, ICorDebugValue? classContainingHoistedLocalsValue)
    {
        if (classContainingHoistedLocalsValue is not null)
        {
            // Captured variables are fields of the closure chain; the lambda's own locals are still read below.
            ICorDebugILFrame holding = GetIlFrameForThreadIdAndStackDepth(threadId, stackDepth);
            IReadOnlySet<int>? inScope = module.MetadataReader.HoistedSlotsInScope(corDebugFunction.Token, holding.IP.pnOffset, module.MetadataReader.VersionOf(holding));
            await AddClosureChainMembers(classContainingHoistedLocalsValue, threadId, stackDepth, result, inScope);
        }
        ICorDebugILFrame corDebugIlFrame = GetIlFrameForThreadIdAndStackDepth(threadId, stackDepth);
        (ICorDebugValue?[]? locals, Words? unread) = LocalsOf(corDebugIlFrame);
        int currentIlOffset = corDebugIlFrame.IP.pnOffset;
        int? version = module.MetadataReader.VersionOf(corDebugIlFrame);
        if (locals is null)
        {
            // Each local the frame's code has in scope, named, saying why its value is not read.
            result.AddRange(Enumerable.Range(0, LocalCountOf(corDebugIlFrame))
                .Select(index => module.MetadataReader.GetLocalVariableName(corDebugFunction.Token, index, currentIlOffset, version))
                .OfType<string>().Where(name => MadeName.Of(name).Kind is MadeKind.None).Select(name => FailedRow(name, unread!)));
            return;
        }
        if (locals.Length is 0)
        {
            return;
        }

        ImmutableArray<DeclaredType?> declared = DeclaredLocals(module, corDebugIlFrame);
        foreach ((int index, ICorDebugValue? localVariableCorDebugValue) in locals.Index())
        {
            string? localVariableName = module.MetadataReader.GetLocalVariableName(corDebugFunction.Token, index, currentIlOffset, version);
            if (localVariableName is null)
            {
                continue; // Compiler generated locals will not be found. E.g. DefaultInterpolatedStringHandler
            }

            bool made = MadeName.Of(localVariableName).Kind is not MadeKind.None;
            if (localVariableCorDebugValue is null)
            {
                if (!made)
                {
                    result.Add(FailedRow(localVariableName, unread!));
                }
                continue;
            }
            if (IsLambdaDisplayClass(localVariableCorDebugValue))
            {
                await AddClosureChainMembers(localVariableCorDebugValue, threadId, stackDepth, result);
                continue;
            }
            if (made)
            {
                continue;
            }
            await AddValueRow(result, localVariableName, CSharpNames.Written(localVariableName), localVariableCorDebugValue, threadId, stackDepth,
                index < declared.Length ? declared[index] : null);
        }
    }

    /// <summary>Whether a value is a closure the compiler made: a class a lambda's captures live in, or a struct a local
    /// function's do, held in place or by reference.</summary>
    private static bool IsLambdaDisplayClass(ICorDebugValue value)
    {
        ICorDebugType type = value.ExactType;
        if (type.Type is CorElementType.BYREF)
        {
            type = type.FirstTypeParameter;
        }
        if (type.Type is not (CorElementType.CLASS or CorElementType.VALUETYPE))
        {
            return false;
        }

        IMetaDataImport metadataImport = type.Class.Module.GetMetaDataInterface<IMetaDataImport>();
        string typeName = metadataImport.GetTypeDefProps(type.Class.Token).szTypeDef;
        return MadeName.Of(typeName).Kind is MadeKind.Closure;
    }

    /// Walks the compiler-generated closure chain from <paramref name="closureValue"/> (a closure or a state machine), listing
    /// the variables each holds, none of its properties. Parent closures are linked by a field of kind <see
    /// cref="MadeKind.Link"/> ("&lt;&gt;8__1"), a closure's parents, or a state machine's closure of each scope with captures; an async lambda's state machine's 'this' is its lambda's closure. A state machine's hoisted
    /// locals and closures are taken only where <paramref name="inScope"/>, when given, holds their slots.
    private async Task AddClosureChainMembers(ICorDebugValue closureValue, ThreadId threadId, FrameStackDepth stackDepth, List<VariableInfo> result,
        IReadOnlySet<int>? inScope = null)
    {
        if (closureValue.UnwrapDebugValueToObjectOrNull() is not { } objectValue)
        {
            return;
        }
        // A captured variable's closure copy is the live one, in place of its own slot, which goes stale.
        List<VariableInfo> members = [];
        await AddHeldVariables(closureValue, objectValue.ExactType, threadId, stackDepth, members, inScope);
        foreach (VariableInfo member in members)
        {
            int existing = result.FindIndex(v => v.Name == member.Name);
            if (existing >= 0)
            {
                result[existing] = member;
            }
            else
            {
                result.Add(member);
            }
        }

        // Read again: showing a member above may have evaluated in the program, which voids the object read before it.
        if (closureValue.UnwrapDebugValueToObjectOrNull() is not { } closure)
        {
            return;
        }
        IMetaDataImport metadataImport = closure.Class.Module.GetMetaDataInterface<IMetaDataImport>();
        mdFieldDef[] links = [.. metadataImport.EnumFields(closure.Class.Token).Where(field => MadeName.Of(metadataImport.GetFieldProps(field).szField) is { Kind: MadeKind.Link } link
            && (inScope is null || link.Slot is not { } slot || inScope.Contains(slot)))];
        foreach (mdFieldDef field in links)
        {
            // Read again for each: what the one before showed may have evaluated in the program.
            if (closureValue.UnwrapDebugValueToObjectOrNull() is not { } holder)
            {
                return;
            }
            await AddClosureChainMembers(holder.GetFieldValue(holder.Class, field), threadId, stackDepth, result);
        }
        if (closureValue.UnwrapDebugValueToObjectOrNull() is { } machine && ThisProxyOf(machine, metadataImport) is { } own && IsLambdaDisplayClass(own))
        {
            await AddClosureChainMembers(own, threadId, stackDepth, result);
        }
    }

    /// <summary>What a compiler-made class holds as its 'this' (a closure's the user's, an async lambda's state machine its
    /// lambda's closure); null where it holds none.</summary>
    private static ICorDebugValue? ThisProxyOf(ICorDebugObjectValue holder, IMetaDataImport metadataImport)
    {
        foreach (mdFieldDef field in metadataImport.EnumFields(holder.Class.Token))
        {
            if (MadeName.Of(metadataImport.GetFieldProps(field).szField).Kind is MadeKind.This)
            {
                return holder.GetFieldValue(holder.Class, field);
            }
        }
        return null;
    }

    /// <summary>The variables a closure or state machine holds: its instance fields, each a captured or hoisted variable
    /// under its own name (the compiler's own fields passed over), never a property its interfaces give it; a hoisted local
    /// whose slot <paramref name="inScope"/> leaves out is out of scope where the frame stands, and passed over.</summary>
    private async Task AddHeldVariables(ICorDebugValue holder, ICorDebugType holderType, ThreadId threadId, FrameStackDepth stackDepth, List<VariableInfo> result,
        IReadOnlySet<int>? inScope = null)
    {
        IMetaDataImport metadataImport = holderType.Class.Module.GetMetaDataInterface<IMetaDataImport>();
        mdFieldDef[] fields = metadataImport.EnumFields(holderType.Class.Token).AsValueEnumerable()
            .Where(field => !field.IsStatic(metadataImport) && (inScope is null || InScope(metadataImport.GetFieldProps(field).szField, inScope))).ToArray();
        int first = result.Count;
        await AddFields(fields, metadataImport, holderType, holder, result, threadId, stackDepth);
        Express(result, first, row => CSharpNames.Written(row.Member!));
    }

    /// <summary>Whether a field of a state machine is a variable in scope: any but a hoisted local, which is where its slot is.</summary>
    private static bool InScope(string? field, IReadOnlySet<int> slots) =>
        MadeName.Of(field) is not { Kind: MadeKind.Variable, Slot: { } slot } || slots.Contains(slot);

    /// Returns classContainingHoistedLocalsValue if applicable
    private async Task<ICorDebugValue?> AddArguments(ModuleInfo module, ICorDebugFunction corDebugFunction, List<VariableInfo> result, ThreadId threadId, FrameStackDepth stackDepth)
    {
        ICorDebugILFrame corDebugIlFrame = GetIlFrameForThreadIdAndStackDepth(threadId, stackDepth);
        ICorDebugValue[] arguments = corDebugIlFrame.Arguments;
        if (arguments.Length is 0)
        {
            return null;
        }

        IMetaDataImport metadataImport = module.Module.GetMetaDataInterface<IMetaDataImport>();

        // Frame.Arguments has an instance method's 'this', which GetParamForMethodIndex leaves out.
        (string szMethod, mdTypeDef pClass, CorMethodAttr pdwAttr, nint ppvSigBlob, int pcbSigBlob, int pulCodeRVA, int pdwImplFlags) methodProps = metadataImport!.GetMethodProps(corDebugFunction.Token);
        bool isStatic = methodProps.pdwAttr.IsMdStatic();
        ICorDebugValue? classContainingHoistedLocalsValue = null;
        if (isStatic is false)
        {
            string methodName = methodProps.szMethod;
            ICorDebugValue? implicitThisValue = arguments[0];
            if (methodName is "MoveNext" || MadeName.Of(methodName).Kind is MadeKind.Lambda or MadeKind.LocalFunction)
            {
                string containingClassName = metadataImport.GetTypeDefProps(corDebugFunction.Class.Token).szTypeDef;
                if (MadeName.Of(containingClassName).Kind is MadeKind.StateMachine or MadeKind.Closure)
                {
                    // 'this' is a generated class holding the user's 'this' and the hoisted locals, so it is returned.
                    classContainingHoistedLocalsValue = implicitThisValue;
                    // Null for a static user method, whose MoveNext has a 'this' but no proxy field for one.
                    implicitThisValue = GetAsyncOrLambdaProxyFieldValue(implicitThisValue, metadataImport);
                }
            }
            if (implicitThisValue is not null)
            {
                // Named by C#'s keyword: 'this' has no row in the metadata.
                await AddValueRow(result, "this", "this", implicitThisValue, threadId, stackDepth,
                    DeclaredThis(module, corDebugFunction, generated: classContainingHoistedLocalsValue is not null));
            }
        }
        int skipCount = isStatic ? 0 : 1; // Skip 'this' for instance methods, as we already handled it
        ImmutableArray<DeclaredType?> declared = DeclaredParameters(module, corDebugFunction);
        foreach ((int index, ICorDebugValue? argumentCorDebugValue) in arguments.Skip(skipCount).Index())
        {
            if (IsLambdaDisplayClass(argumentCorDebugValue))
            {
                // A local function's closure, passed by reference: the variables it holds, in its place.
                await AddClosureChainMembers(argumentCorDebugValue, threadId, stackDepth, result);
                continue;
            }
            // Index 0 is the return value; a parameter without a row (emitted code) is named by its place, which no expression reaches.
            string? parameterName = metadataImport!.TryGetParamForMethodIndex(corDebugFunction.Token, checked((uint)(index + 1)), out mdParamDef paramDef) is Cor.S_OK
                ? metadataImport.GetParamProps(paramDef).szName
                : null;
            if (MadeName.Of(parameterName).Kind is MadeKind.RangeVariables)
            {
                // A query clause's range variables after a let or a second from, in the object the compiler carries them in.
                await AddRangeVariables(argumentCorDebugValue, threadId, stackDepth, result);
                continue;
            }
            string? argumentName = parameterName ?? string.Create(CultureInfo.InvariantCulture, $"arg_{index}");
            if (argumentName is null)
            {
                continue;
            }
            await AddValueRow(result, argumentName, parameterName is null ? null : CSharpNames.Written(parameterName), argumentCorDebugValue, threadId, stackDepth,
                index < declared.Length ? declared[index] : null);
        }
        return classContainingHoistedLocalsValue;
    }

    /// <summary>The range variables a query clause's transparent identifier carries (the compiler's anonymous object, after a
    /// let or a second from), each a row under its own name as the query writes it.</summary>
    private async Task AddRangeVariables(ICorDebugValue carrier, ThreadId threadId, FrameStackDepth stackDepth, List<VariableInfo> result)
    {
        if (carrier.UnwrapDebugValueToObjectOrNull() is not { } carried)
        {
            return;
        }
        // Every value read before any is shown, which may evaluate in the program and void the object read before it.
        List<(string Name, ICorDebugValue Value)> variables = [];
        AnonymousMembers(carried, variables);
        foreach ((string name, ICorDebugValue value) in variables)
        {
            await AddValueRow(result, name, CSharpNames.Written(name), value, threadId, stackDepth);
        }
    }

    /// <summary>An anonymous object's members, each by its name and value in the order declared, those of a transparent
    /// identifier it holds (a query's range variables carried on) in its place.</summary>
    private static void AnonymousMembers(ICorDebugObjectValue anonymous, List<(string Name, ICorDebugValue Value)> members)
    {
        IMetaDataImport metadata = anonymous.Class.Module.GetMetaDataInterface<IMetaDataImport>();
        foreach (mdFieldDef field in metadata.EnumFields(anonymous.Class.Token))
        {
            string declared = metadata.GetFieldProps(field).szField;
            if (!GeneratedNameParser.TryParseGeneratedName(declared, out GeneratedNameKind kind, out int open, out int close) || kind is not GeneratedNameKind.AnonymousTypeField)
            {
                continue;
            }
            string name = declared[(open + 1)..close];
            ICorDebugValue value = anonymous.GetFieldValue(anonymous.Class, field);
            if (MadeName.Of(name).Kind is not MadeKind.RangeVariables)
            {
                members.Add((name, value));
            }
            else if (value.UnwrapDebugValueToObjectOrNull() is { } carried)
            {
                AnonymousMembers(carried, members);
            }
        }
    }

    /// <summary>Whether a thread's exception is held by no object the debugger can read, as the runtime gives it at times under
    /// load; under the test's hold (<see cref="UnplacesCatches"/>) at every stop at a catch.</summary>
    private bool HeldByNoObject(ICorDebugValue exception, ThreadId threadId) =>
        exception is ICorDebugReferenceValue held && (held.TryIsNull(out bool none) is not Cor.S_OK || none)
        || UnplacesCatches && _exceptionBreakModes.GetValueOrDefault(threadId).Caught is not null;

    private async Task AddCurrentException(List<VariableInfo> result, ThreadId threadId, FrameStackDepth stackDepth)
    {
        ICorDebugThread? thread = _threads.GetValueOrDefault(threadId.Value)?.Thread;
        ArgumentNullException.ThrowIfNull(thread);
        thread.TryGetCurrentException(out ICorDebugValue? currentException);
        if (currentException is not null && HeldByNoObject(currentException, threadId))
        {
            // No value to show: its type as its event gave it, and why.
            result.Add(FailedRow(DapRows.Exception, DebuggerWords.ExceptionUnreadable, _exceptionBreakModes.GetValueOrDefault(threadId).Type));
        }
        else if (currentException is not null)
        {
            await AddValueRow(result, DapRows.Exception, DapRows.Exception, currentException, threadId, stackDepth);
        }
    }

    /// <summary>The reference a value's row opens by, 0 for one that opens to nothing: a union opens to the value it holds,
    /// and a pointer (<paramref name="name"/> its row's) to the value it points at. It keeps the type the value's variable is
    /// declared as, where known (<paramref name="declared"/>), and the C# reaching the value (<paramref name="expression"/>),
    /// for its rows' expressions.</summary>
    private int GetVariablesReference(ICorDebugValue corDebugValue, ThreadId threadId, FrameStackDepth stackDepth, ICorDebugValue? debuggerProxyInstance, string? name = null,
        DeclaredType? declared = null, string? expression = null)
    {
        if (corDebugValue is ICorDebugReferenceValue { Type: CorElementType.PTR } pointer)
        {
            return pointer.IsNull || pointer.ExactType.FirstTypeParameter.Type is CorElementType.VOID ? 0
                : _variableManager.CreateReference(new VariablesReference(StoredReferenceKind.Pointer, pointer, threadId, stackDepth, null, Name: name, Expression: expression));
        }
        if (TryGetUnionValue(corDebugValue, out _, out ICorDebugValue? held))
        {
            if (held is null)
            {
                return 0;
            }
            corDebugValue = held;
            declared = null;
        }
        ICorDebugValue unwrappedDebugValue = corDebugValue.UnwrapDebugValue();
        if (unwrappedDebugValue is ICorDebugArrayValue arrayValue)
        {
            if (arrayValue.Count is 0)
            {
                return 0;
            }

            return GenerateUniqueVariableReference(corDebugValue, threadId, stackDepth, debuggerProxyInstance, declared, expression);
        }
        else if (unwrappedDebugValue is ICorDebugObjectValue objectValue)
        {
            if (TryGetNullableUnderlyingValue(corDebugValue, out _, out ICorDebugValue? underlyingValueOrNull))
            {
                if (underlyingValueOrNull is null)
                {
                    return 0;
                }

                if (underlyingValueOrNull.UnwrapDebugValue() is not ICorDebugObjectValue objValue)
                {
                    return 0; // underlying value is primitive
                }

                objectValue = objValue;
            }

            CorElementType type = objectValue.Type;
            // Strings are objects but typically displayed as primitives
            if (type is CorElementType.STRING)
            {
                return 0;
            }
            // Its own type's, never the one its row shows (a dictionary's row shows its value's).
            string friendlyTypeName = GetCorDebugTypeFriendlyName(objectValue.ExactType);
            // Decimal is a struct but should be treated as a primitive
            if (friendlyTypeName is "decimal")
            {
                return 0;
            }
            // a boxed primitive is CorElementType.VALUETYPE but should be displayed as a primitive. They can never be nullable.
            if (PrimitiveTypes.OfKeyword(friendlyTypeName) is { IsPrimitiveValue: true })
            {
                return 0;
            }
            // An enum reads by its names, which say all it holds, as a recorded one does.
            if (type is CorElementType.VALUETYPE && objectValue.ExactType.Base is { } underlying && GetCorDebugTypeFriendlyName(underlying) == "System.Enum")
            {
                return 0;
            }

            if (type is CorElementType.CLASS or CorElementType.VALUETYPE or CorElementType.SZARRAY or CorElementType.ARRAY)
            {
                return GenerateUniqueVariableReference(corDebugValue, threadId, stackDepth, debuggerProxyInstance, declared, expression);
            }
        }
        return 0;
    }

    /// <summary>The one row a pointer opens to: the value it points at, named as C# reads it (*p).</summary>
    private async Task AddPointedAt(VariablesReference pointer, List<VariableInfo> result)
    {
        ICorDebugValue pointedAt = ((ICorDebugReferenceValue)pointer.ObjectValue!).Dereference();
        string name = pointer.Name is { } named ? (SyntaxFacts.IsValidIdentifier(named) ? $"*{named}" : $"*({named})") : "*";
        await AddValueRow(result, name, RowExpressions.Pointed(pointer.Expression), pointedAt, pointer.ThreadId, pointer.FrameStackDepth);
    }

    private int GenerateUniqueVariableReference(ICorDebugValue value, ThreadId threadId, FrameStackDepth stackDepth, ICorDebugValue? debuggerProxyInstance, DeclaredType? declared, string? expression)
    {
        VariablesReference variablesReference = new VariablesReference(StoredReferenceKind.StackVariable, value, threadId, stackDepth, debuggerProxyInstance, Declared: declared, Expression: expression);
        int reference = _variableManager.CreateReference(variablesReference);
        return reference;
    }

    private async Task AddMembersAndStaticPseudoVariable(ICorDebugValue corDebugValue, ICorDebugType corDebugType, ThreadId threadId, FrameStackDepth stackDepth, List<VariableInfo> result, bool includeNonPublicMembers = true,
        DeclaredType? declared = null, string? owner = null, string? listed = null)
    {
        bool requiresStaticPseudoVariable = await AddMembers(corDebugValue, corDebugType, threadId, stackDepth, result, includeNonPublicMembers, declared, owner, listed);
        if (requiresStaticPseudoVariable)
        {
            result.Add(GroupRow(DebuggerWords.StaticMembersRow, new VariablesReference(StoredReferenceKind.StaticClassVariable, corDebugValue, threadId, stackDepth, null)));
        }
    }

    private void AddEnumerablePseudoVariables(VariablesReference variablesReference, List<VariableInfo> result)
    {
        result.Add(GroupRow(DebuggerWords.RawViewRow, variablesReference with { ReferenceKind = StoredReferenceKind.RawView }));
        result.Add(GroupRow(DebuggerWords.ResultsRow, variablesReference with { ReferenceKind = StoredReferenceKind.EnumerableResults }, said: DebuggerWords.ResultsUnread));
    }

    /// <summary>Whether a type is a list, whose elements C# reaches by their index.</summary>
    private bool IsList(ICorDebugType type) => Implements(type, static name =>
        name is "System.Collections.IList" || name.StartsWith("System.Collections.Generic.IList`1<", StringComparison.Ordinal));

    private bool IsEnumerable(ICorDebugType type) => Implements(type, static name =>
        name is "System.Collections.IEnumerable" || name.StartsWith("System.Collections.Generic.IEnumerable`1<", StringComparison.Ordinal));

    /// <summary>Whether a type, or a type it derives from, implements an interface its full name says (a generic one's with
    /// its arguments in angle brackets).</summary>
    private bool Implements(ICorDebugType type, Func<string, bool> named)
    {
        for (ICorDebugType? currentType = type; currentType is not null; currentType = currentType.Base)
        {
            IMetaDataImport metadataReader = currentType.Class.Module.GetMetaDataInterface<IMetaDataImport>();
            foreach (mdInterfaceImpl interfaceImpl in metadataReader.EnumInterfaceImpls(currentType.Class.Token))
            {
                mdToken interfaceToken = metadataReader.GetInterfaceImplProps(interfaceImpl).ptkIface;
                Handle interfaceHandle = MetadataTokens.Handle(checked((int)interfaceToken.Value));
                MetadataReader peMetadataReader = GetModuleInfoForModule(currentType.Class.Module).MetadataReader.PeMetadataReader;
                string? interfaceName = interfaceHandle.Kind switch
                {
                    HandleKind.TypeDefinition => MetadataTypeNames.Of(peMetadataReader, (TypeDefinitionHandle)interfaceHandle, '.'),
                    HandleKind.TypeReference => MetadataTypeNames.Of(peMetadataReader, (TypeReferenceHandle)interfaceHandle, '.'),
                    HandleKind.TypeSpecification => peMetadataReader.GetTypeSpecification((TypeSpecificationHandle)interfaceHandle).DecodeSignature(SignatureKeyProvider.Dotted, null),
                    _ => null
                };
                if (interfaceName is not null && named(interfaceName))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private async Task AddEnumerableResults(VariablesReference variablesReference, List<VariableInfo> result)
    {
        ModuleInfo? linqModule = _modules.Values.FirstOrDefault(module => module.ModuleName == $"{Runtime.LinqAssembly}.dll");
        if (linqModule is null)
        {
            throw new DebuggerException(DebuggerWords.LinqNotLoaded);
        }

        ICorDebugValue proxyInstance = await CreateDebuggerProxyInstance(variablesReference.ObjectValue!, variablesReference.ThreadId, linqModule.Module, "System.Linq.SystemCore_EnumerableDebugView", [])
            ?? throw new DebuggerException(DebuggerWords.EnumeratingThrew);
        try
        {
            ICorDebugObjectValue proxyObject = proxyInstance.UnwrapDebugValueToObject();
            await AddMembers(proxyInstance, proxyObject.ExactType, variablesReference.ThreadId, variablesReference.FrameStackDepth, result, false);
        }
        finally
        {
            if (proxyInstance is ICorDebugHandleValue handle)
            {
                handle.TryDispose();
            }
        }
    }

    /// <summary>A type's members and its base types', <paramref name="levels"/> of them at most, each reached from
    /// <paramref name="owner"/> (the value's expression; none where null), a list's view's elements by index from
    /// <paramref name="listed"/>; true where a Static members row is needed. A member the value's variable (declared as
    /// <paramref name="declared"/>, else as its own type) reaches only through a cast says its declaring type: one of a type
    /// below the declared one but a property a declared interface reaches by name, or one a type between them hides.</summary>
    private Task<bool> AddMembers(ICorDebugValue corDebugValue, ICorDebugType corDebugType, ThreadId threadId, FrameStackDepth stackDepth, List<VariableInfo> result, bool includeNonPublicMembers = true,
        DeclaredType? declared = null, string? owner = null, string? listed = null, int levels = int.MaxValue)
    {
        int below = Below(corDebugType, declared);
        return AddMembers(corDebugValue, corDebugType, threadId, stackDepth, result, includeNonPublicMembers, below, new HashSet<string>(StringComparer.Ordinal),
            below > 0 ? ThroughInterface(corDebugType, declared) : null, owner, listed, levels);
    }

    /// <summary>Has each of a type's members listed from <paramref name="first"/> say whether it is a field (before
    /// <paramref name="properties"/>) or a property, and whether code outside its type reads it; a row a member opens into
    /// in its place (a hidden root's elements) says neither.</summary>
    private static void Kinds(List<VariableInfo> result, int first, int properties, IMetaDataImport metadataImport, mdFieldDef[] fields, mdProperty[] declared)
    {
        if (first == result.Count)
        {
            return;
        }
        HashSet<string> open = new(StringComparer.Ordinal);
        foreach (mdFieldDef field in fields)
        {
            if (field.IsPublic(metadataImport) && metadataImport.GetFieldProps(field).szField is { } name)
            {
                open.Add(name);
            }
        }
        foreach (mdProperty property in declared)
        {
            if (property.IsPublic(metadataImport) && metadataImport.GetPropertyProps(property).szProperty is { } name)
            {
                open.Add(name);
            }
        }
        for (int at = first; at < result.Count; at++)
        {
            if (result[at] is { Member: { } member, PresentationHint: not { Kind: not null } } row)
            {
                row.PresentationHint = (row.PresentationHint ?? new VariablePresentationHint()) with
                {
                    Kind = at < properties ? PresentationHintKind.Data : PresentationHintKind.Property,
                    NotPublic = !open.Contains(member),
                };
            }
        }
    }

    /// <summary>A type's members and then its base types', each saying its type where it lies <paramref name="below"/> the
    /// declared type (more than none) or a type between the declared one and its own took its name (<paramref name="hidden"/>),
    /// but for the first property, at or above the type implementing it, of each name a declared interface reaches
    /// (<paramref name="reach"/>).</summary>
    private async Task<bool> AddMembers(ICorDebugValue corDebugValue, ICorDebugType corDebugType, ThreadId threadId, FrameStackDepth stackDepth, List<VariableInfo> result, bool includeNonPublicMembers,
        int below, HashSet<string> hidden, InterfaceReach? reach, string? owner, string? listed, int levels)
    {
        int first = result.Count;
        bool hasStaticMembers = false;
        ICorDebugClass corDebugClass = corDebugType.Class;
        ICorDebugModule module = corDebugClass.Module;
        mdTypeDef mdTypeDef = corDebugClass.Token;
        IMetaDataImport metadataImport = module.GetMetaDataInterface<IMetaDataImport>();
        IEnumerable<mdFieldDef> mdFieldDefs = includeNonPublicMembers ? metadataImport.EnumFields(mdTypeDef) : metadataImport.EnumFields(mdTypeDef).AsValueEnumerable().Where(s => s.IsPublic(metadataImport)).ToArray();
        IEnumerable<mdProperty> mdProperties = includeNonPublicMembers ? metadataImport.EnumProperties(mdTypeDef) : metadataImport.EnumProperties(mdTypeDef).AsValueEnumerable().Where(s => s.IsPublic(metadataImport)).ToArray();
        mdFieldDef[] staticFieldDefs = mdFieldDefs.AsValueEnumerable().Where(s => s.IsStatic(metadataImport)).ToArray();
        mdFieldDef[] nonStaticFieldDefs = mdFieldDefs.AsValueEnumerable().Except(staticFieldDefs).ToArray();
        mdProperty[] staticProperties = mdProperties.AsValueEnumerable().Where(p => p.IsStatic(metadataImport)).ToArray();
        mdProperty[] nonStaticProperties = mdProperties.AsValueEnumerable().Except(staticProperties).ToArray();
        if (staticFieldDefs.Length > 0 || staticProperties.Length > 0)
        {
            hasStaticMembers = true;
        }

        await AddFields(nonStaticFieldDefs, metadataImport, corDebugType, corDebugValue, result, threadId, stackDepth, owner, listed);
        int properties = result.Count;
        // The reference itself, not unwrapped: the getters are called on it.
        await AddProperties(nonStaticProperties, metadataImport, corDebugType, threadId, stackDepth, corDebugValue, result, owner, listed);
        Kinds(result, first, properties, metadataImport, nonStaticFieldDefs, nonStaticProperties);
        if (below > 0 || hidden.Count > 0)
        {
            for (int at = first; at < result.Count; at++)
            {
                bool reached = at >= properties && reach is { Below: <= 0 } && reach.Names.Remove(result[at].Name);
                if (!reached && (below > 0 || hidden.Contains(result[at].Name)))
                {
                    result[at].DeclaringType = GetCorDebugTypeFriendlyName(corDebugType);
                }
            }
        }
        Express(result, first, row => RowExpressions.Member(owner, row.Member!, row.Interface ?? row.DeclaringType));

        ICorDebugType? baseType = corDebugType.Base;
        if (baseType is null || levels <= 1)
        {
            return hasStaticMembers;
        }

        string baseTypeName = GetCorDebugTypeFriendlyName(baseType);
        if (baseTypeName is "System.Object" or "System.ValueType" or "System.Enum")
        {
            return hasStaticMembers;
        }

        // Only the declared type and those above it hide a name from its variable's expression.
        HashSet<string> taken = new(hidden, StringComparer.Ordinal);
        if (below <= 0)
        {
            taken.UnionWith(result.Skip(first).Select(member => member.Name));
        }
        return hasStaticMembers | await AddMembers(corDebugValue, baseType, threadId, stackDepth, result, includeNonPublicMembers, below - 1, taken, reach is null ? null : reach with { Below = reach.Below - 1 }, owner, listed,
            levels - 1);
    }

    /// <summary>Gives each member row from <paramref name="from"/> on the expression <paramref name="of"/> makes for it, which
    /// the rows under it, when it opens, are reached from too.</summary>
    private void Express(List<VariableInfo> rows, int from, Func<VariableInfo, string?> of)
    {
        for (int at = from; at < rows.Count; at++)
        {
            VariableInfo row = rows[at];
            if (row.Member is null || row.EvaluateName is not null)
            {
                continue;
            }
            row.EvaluateName = of(row);
            if (row.VariablesReference > 0)
            {
                _variableManager.Express(row.VariablesReference, row.EvaluateName);
            }
        }
    }

    /// <summary>Marks rows lying in a copy the debugger made to show a value (a debugger view's): each says it is read-only,
    /// and one holding its value in place (a struct, a range of the copy's elements) opens to rows of the copy too, where one
    /// holding a reference opens to the program's own object.</summary>
    private void Copies(List<VariableInfo> rows)
    {
        foreach (VariableInfo row in rows)
        {
            if (row.PresentationHint?.Attributes is AttributesValue.FailedEvaluation or AttributesValue.FailedNeedingThreads)
            {
                continue;
            }
            row.PresentationHint = (row.PresentationHint ?? new VariablePresentationHint()) with { Attributes = AttributesValue.ReadOnly };
            if (row.VariablesReference > 0 && _variableManager.GetReference(row.VariablesReference) is { } opened
                && (opened.ReferenceKind is StoredReferenceKind.ArrayRange || opened is { ReferenceKind: StoredReferenceKind.StackVariable, ObjectValue: not ICorDebugReferenceValue }))
            {
                _variableManager.Copy(row.VariablesReference);
            }
        }
    }

    /// <summary>The static members of a type and of its base types, each reached through the type declaring it
    /// (Shelf.Reads), but an interface's static member a type implements explicitly, which no expression names.</summary>
    private async Task AddStaticMembers(ICorDebugValue corDebugValue, ICorDebugType corDebugType, ThreadId threadId, FrameStackDepth stackDepth, List<VariableInfo> result)
    {
        ICorDebugClass corDebugClass = corDebugType.Class;
        ICorDebugModule module = corDebugClass.Module;
        mdTypeDef mdTypeDef = corDebugClass.Token;
        IMetaDataImport metadataImport = module.GetMetaDataInterface<IMetaDataImport>();
        mdFieldDef[] staticFieldDefs = metadataImport.EnumFields(mdTypeDef).AsValueEnumerable().Where(s => s.IsStatic(metadataImport)).ToArray();
        mdProperty[] staticProperties = metadataImport.EnumProperties(mdTypeDef).AsValueEnumerable().Where(s => s.IsStatic(metadataImport)).ToArray();

        int first = result.Count;
        string declaring = GetCorDebugTypeFriendlyName(corDebugType);
        string? owner = CodeBrackets.ReadsAsType(declaring) ? declaring : null;
        await AddFields(staticFieldDefs, metadataImport, corDebugType, corDebugValue, result, threadId, stackDepth, owner);
        // The reference itself, not unwrapped: the getters are called on it.
        await AddProperties(staticProperties, metadataImport, corDebugType, threadId, stackDepth, corDebugValue, result, owner);
        Express(result, first, row => row.Interface is null ? RowExpressions.Member(owner, row.Member!) : null);

        ICorDebugType? baseType = corDebugType.Base;
        if (baseType is null)
        {
            return;
        }

        string baseTypeName = GetCorDebugTypeFriendlyName(baseType);
        if (baseTypeName is "System.Object" or "System.ValueType" or "System.Enum")
        {
            return;
        }

        await AddStaticMembers(corDebugValue, baseType, threadId, stackDepth, result);
    }

    /// <summary>The fields given, each a row named as C# reaches it (<see cref="VariableInfo.Member"/>), a RootHidden one's
    /// elements or members in its place reached from <paramref name="owner"/> (a list's view's elements from
    /// <paramref name="listed"/>), and an enum's value as its number.</summary>
    private async Task AddFields(mdFieldDef[] mdFieldDefs, IMetaDataImport metadataImport, ICorDebugType corDebugType, ICorDebugValue corDebugValue, List<VariableInfo> result, ThreadId threadId, FrameStackDepth stackDepth,
        string? owner = null, string? listed = null)
    {
        ICorDebugClass corDebugClass = corDebugType.Class;
        foreach (mdFieldDef mdFieldDef in mdFieldDefs)
        {
            (string szField, mdTypeDef pClass, CorFieldAttr pdwAttr, nint ppvSigBlob, int pcbSigBlob, CorElementType pdwCPlusTypeFlag, nint ppValue, int pcchValue) fieldProps = metadataImport.GetFieldProps(mdFieldDef);
            string? fieldName = fieldProps.szField;
            if (fieldName is null || fieldName.StartsWith("__", StringComparison.Ordinal) && RazorNames.IsMadeMember(fieldName, DeclaredField(corDebugClass, mdFieldDef)?.Name))
            {
                continue;
            }

            await WithFailureHandling(result, fieldName, async () =>
            {
                MadeName made = MadeName.Of(fieldName);
                if (made.Kind is MadeKind.Variable)
                {
                    fieldName = made.Variable!;
                }
                else if (made.Kind is not MadeKind.None)
                {
                    return;
                }
                bool isStatic = fieldProps.pdwAttr.IsFdStatic();
                bool isLiteral = fieldProps.pdwAttr.IsFdLiteral();
                DebuggerBrowsableState? browsable = BrowsableOf(metadataImport, mdFieldDef);
                if (browsable is DebuggerBrowsableState.Never)
                {
                    return;
                }
                bool debuggerBrowsableRootHidden = browsable is DebuggerBrowsableState.RootHidden;
                if (isLiteral)
                {
                    object? literalValue = GetLiteralValue(fieldProps.ppValue, fieldProps.pdwCPlusTypeFlag, fieldProps.pcchValue);
                    (string FriendlyName, ModuleInfo Module, EntityHandle Handle)? fieldType = GetFieldType(corDebugClass, mdFieldDef);
                    string? fieldTypeName = fieldType?.FriendlyName ?? GetFriendlyTypeName(fieldProps.pdwCPlusTypeFlag);
                    string literalValueFormatted = literalValue switch
                    {
                        null => "null",
                        bool b => b.ToString().ToLowerInvariant(),
                        char c => string.Create(CultureInfo.InvariantCulture, $"{(int)c} '{c}'"),
                        string str => SymbolDisplay.FormatLiteral(str, quote: true),
                        _ => literalValue.ToString()!
                    };
                    if (fieldType is { } declaredType && TryGetEnumDisplayValue(declaredType, literalValueFormatted, out string? enumDisplayValue))
                    {
                        literalValueFormatted = enumDisplayValue;
                    }
                    VariableInfo literalVariableInfo = new VariableInfo
                    {
                        Name = fieldName,
                        Member = fieldName,
                        Value = literalValueFormatted,
                        Type = fieldTypeName,
                        VariablesReference = 0
                    };
                    result.Add(literalVariableInfo);
                    return;
                }

                ICorDebugObjectValue objectValue = corDebugValue.UnwrapDebugValueToObject();
                ICorDebugValue fieldCorDebugValue = isStatic ? await GetStaticFieldValueAsync(corDebugType, mdFieldDef, threadId, stackDepth) : objectValue.GetFieldValue(corDebugClass, mdFieldDef);
                if (debuggerBrowsableRootHidden)
                {
                    ICorDebugValue unwrappedDebugValue = fieldCorDebugValue.UnwrapDebugValue();
                    if (unwrappedDebugValue is ICorDebugArrayValue arrayValue)
                    {
                        await AddArrayElements(arrayValue, threadId, stackDepth, result, referenceValue: fieldCorDebugValue, expression: listed ?? RowExpressions.Member(owner, fieldName));
                        return;
                    }
                    if (unwrappedDebugValue is ICorDebugObjectValue and not ICorDebugStringValue)
                    {
                        await AddRootHiddenObject(fieldCorDebugValue, threadId, stackDepth, result, RowExpressions.Member(owner, fieldName));
                        return;
                    }
                }
                VariableInfo row = await ValueRow(fieldName, null, fieldCorDebugValue, threadId, stackDepth, DeclaredField(corDebugClass, mdFieldDef), displayed: true);
                // An enum's value__ is its number, which C# reaches by a cast.
                bool number = fieldName is "value__" && fieldProps.pdwAttr.HasFlag(CorFieldAttr.fdRTSpecialName);
                row.EvaluateName = number && row.Type is { } type ? RowExpressions.Cast(owner, type) : null;
                row.Member = number ? null : fieldName;
                result.Add(row);
            });
        }
    }

    private (string FriendlyName, ModuleInfo Module, EntityHandle Handle)? GetFieldType(ICorDebugClass corDebugClass, mdFieldDef mdFieldDef)
    {
        if (FindModule(corDebugClass.Module) is not { } moduleInfo)
        {
            return null;
        }

        Handle handle = MetadataTokens.Handle(mdFieldDef);
        if (handle.Kind is not HandleKind.FieldDefinition)
        {
            return null;
        }

        MetadataReader reader = moduleInfo.MetadataReader.PeMetadataReader;
        FieldDefinition field = reader.GetFieldDefinition((FieldDefinitionHandle)handle);
        string typeName = field.DecodeSignature(SignatureKeyProvider.Dotted, null);
        EntityHandle typeHandle = field.DecodeSignature(FieldTypeHandleProvider.Instance, null);
        return (PrimitiveTypes.Named(typeName)?.Keyword ?? typeName, moduleInfo, typeHandle);
    }

    /// <summary>An evaluation that did not give a value, its words kept: the debugger's refusal, or what the program threw.</summary>
    internal class EvalException(Words why) : Exception(why.English), IWordedFailure
    {
        public Words Why { get; } = why;
    }

    /// <summary>An evaluation the runtime would not start on the thread where it is stopped (a pause can catch it in
    /// the runtime's optimized or native code): nothing ran. Its HResult is the runtime's.</summary>
    internal sealed class EvalRefusedException : EvalException
    {
        /// <summary>One the debugger never asked of the runtime, which would not have refused it.</summary>
        public EvalRefusedException(Words why) : base(why)
        {
        }

        public EvalRefusedException(System.Runtime.InteropServices.COMException refused) : base(Said(refused)) => HResult = refused.HResult;

        private static Words Said(System.Runtime.InteropServices.COMException refused) => refused.HResult switch
        {
            Cor.CORDBG_E_ILLEGAL_IN_OPTIMIZED_CODE => DebuggerWords.EvaluationInOptimizedCode,
            Cor.CORDBG_E_ILLEGAL_AT_GC_UNSAFE_POINT => DebuggerWords.EvaluationAtUnsafePoint,
            _ => DebuggerWords.EvaluationWhereStopped(SystemFailures.Of(refused)),
        };
    }

    /// <summary>Whether a property is a record's EqualityContract as the compiler writes it, which says only the record's own
    /// type, as its row's type does: a value's members and its printing leave it out.</summary>
    private static bool IsEqualityContract(IMetaDataImport metadata, string name, mdMethodDef getter) =>
        name is "EqualityContract" && !getter.IsNil && IsCompilerGenerated(metadata, getter);

    /// <summary>The properties <paramref name="declaringType"/> declares, each read by its getter called with the type
    /// arguments the value's type gives that type (a closed generic base's own), never the value's type's.</summary>
    private async Task AddProperties(mdProperty[] mdProperties, IMetaDataImport metadataImport, ICorDebugType declaringType, ThreadId threadId, FrameStackDepth stackDepth, ICorDebugValue corDebugValue, List<VariableInfo> result,
        string? owner = null, string? listed = null)
    {
        ICorDebugClass corDebugClass = declaringType.Class;
        foreach (mdProperty mdProperty in mdProperties)
        {
            (string szProperty, mdTypeDef pClass, CorPropertyAttr pdwPropFlags, nint ppvSig, int pbSig, CorElementType pdwCPlusTypeFlag, nint ppDefaultValue, int pcchDefaultValue, mdMethodDef pmdSetter, mdMethodDef pmdGetter, mdMethodDef rmdOtherMethod, int pcOtherMethod) propertyProps = metadataImport.GetPropertyProps(mdProperty);
            string? propertyName = propertyProps.szProperty;
            if (propertyName is null || TakesParameters(propertyProps.ppvSig, propertyProps.pbSig) || IsEqualityContract(metadataImport, propertyName, propertyProps.pmdGetter)
                || propertyName.StartsWith("__", StringComparison.Ordinal) && RazorNames.IsMadeMember(propertyName, DeclaredProperty(corDebugClass, mdProperty)?.Name))
            {
                continue;
            }

            await WithFailureHandling(result, propertyName, async () =>
            {
                ICorDebugILFrame variablesReferenceIlFrame = GetIlFrameForThreadIdAndStackDepth(threadId, stackDepth);

                mdMethodDef getMethodDef = propertyProps.pmdGetter;
                if (getMethodDef == 0)
                {
                    return;
                }

                (string szMethod, mdTypeDef pClass, CorMethodAttr pdwAttr, nint ppvSigBlob, int pcbSigBlob, int pulCodeRVA, int pdwImplFlags) getterMethodProps = metadataImport.GetMethodProps(getMethodDef);
                CorMethodAttr getterAttr = getterMethodProps.pdwAttr;

                bool isStatic = getterAttr.IsMdStatic();

                DebuggerBrowsableState? browsable = BrowsableOf(metadataImport, mdProperty);
                if (browsable is DebuggerBrowsableState.Never)
                {
                    return;
                }
                bool debuggerBrowsableRootHidden = browsable is DebuggerBrowsableState.RootHidden;
                if (!isStatic && propertyName is "StackTrace" && GetCorDebugTypeFriendlyName(declaringType) == "System.Exception"
                    && corDebugValue.UnwrapDebugValueToObjectOrNull() is { } thrown && TryStoredStackTrace(thrown, _process!.GetThread(threadId.Value), out string? trace))
                {
                    // Read from what the exception stores, never formatted in the program.
                    result.Add(new VariableInfo
                    {
                        Name = propertyName,
                        Member = propertyName,
                        Value = trace is null ? "null" : SymbolDisplay.FormatLiteral(trace, quote: true),
                        Type = "string",
                        VariablesReference = 0,
                    });
                    return;
                }

                if (EvalStatus.ImplicitOff is { } off && !EvalStatus.Explicit)
                {
                    // An auto-property's value is its field's, read there while its getter may not run; another's says why it is not read.
                    if (IsCompilerGenerated(metadataImport, getMethodDef)
                        && metadataImport.EnumFieldsWithName(corDebugClass.Token, ModuleMetadataReader.BackingField(propertyName)).FirstOrDefault() is { IsNil: false } backing)
                    {
                        ICorDebugValue stored = isStatic ? await GetStaticFieldValueAsync(declaringType, backing, threadId, stackDepth)
                            : corDebugValue.UnwrapDebugValueToObject().GetFieldValue(corDebugClass, backing);
                        VariableInfo kept = await ValueRow(propertyName, null, stored, threadId, stackDepth, DeclaredProperty(corDebugClass, mdProperty), displayed: true, namesPointee: false);
                        kept.Member = propertyName;
                        result.Add(kept);
                    }
                    else
                    {
                        result.Add(FailedRow(propertyName, off));
                    }
                    return;
                }

                ICorDebugFunction getMethod = corDebugClass.Module.GetFunctionFromToken(getMethodDef);
                ICorDebugEval eval = variablesReferenceIlFrame.Chain.Thread.CreateEval();

                ICorDebugType[] typeParameterTypes = declaringType.TypeParameters;

                ICorDebugValue[] corDebugValues = isStatic ? [] : [corDebugValue];

                ICorDebugValue? returnValue = await eval.CallParameterizedFunctionAsync(ProcessRuntimeEventsUntilEvalEvent, EvalStatus, getMethod, typeParameterTypes.Length, typeParameterTypes, corDebugValues.Length, corDebugValues);

                if (returnValue is null)
                {
                    return;
                }

                bool retainReturnValue = false;
                try
                {
                    if (debuggerBrowsableRootHidden)
                    {
                        ICorDebugValue unwrappedDebugValue = returnValue.UnwrapDebugValue();
                        if (unwrappedDebugValue is ICorDebugArrayValue arrayValue)
                        {
                            retainReturnValue = await AddArrayElements(arrayValue, threadId, stackDepth, result, referenceValue: returnValue, expression: listed ?? RowExpressions.Member(owner, propertyName));
                            return;
                        }
                        if (unwrappedDebugValue is ICorDebugObjectValue and not ICorDebugStringValue)
                        {
                            // Its children are read from it later, as they open.
                            retainReturnValue = true;
                            await AddRootHiddenObject(returnValue, threadId, stackDepth, result, RowExpressions.Member(owner, propertyName));
                            return;
                        }
                    }
                    VariableInfo row = await ValueRow(propertyName, null, returnValue, threadId, stackDepth, DeclaredProperty(corDebugClass, mdProperty), displayed: true, namesPointee: false);
                    (string Interface, string Member)? implemented = propertyName.Contains('.') ? ExplicitOf(declaringType, propertyName) : null;
                    row.Member = implemented?.Member ?? propertyName;
                    row.Interface = implemented?.Interface;
                    retainReturnValue = row.VariablesReference != 0;
                    result.Add(row);
                }
                finally
                {
                    if (!retainReturnValue && returnValue is ICorDebugHandleValue handle)
                    {
                        handle.TryDispose();
                    }
                }
            });
        }
    }

    /// <summary>Whether a property's signature (<paramref name="length"/> bytes at <paramref name="signature"/>) has
    /// parameters, as an indexer's has: no row shows one, its getter having nothing to be called with.</summary>
    private static unsafe bool TakesParameters(nint signature, int length)
    {
        if (signature == 0 || length < 2)
        {
            return false;
        }
        BlobReader blob = new((byte*)signature, length);
        blob.ReadSignatureHeader();
        return blob.ReadCompressedInteger() > 0;
    }

    /// <summary>The interface and member an explicit implementation's property, named <paramref name="name"/> in
    /// <paramref name="declaringType"/>, is: the interface closed by the type arguments the value's type gives.</summary>
    private (string Interface, string Member)? ExplicitOf(ICorDebugType declaringType, string name)
    {
        if (FindModule(declaringType.Class.Module) is not { } module)
        {
            return null;
        }
        MetadataReader reader = module.MetadataReader.PeMetadataReader;
        TypeDefinition type = reader.GetTypeDefinition(MetadataTokens.TypeDefinitionHandle(declaringType.Class.Token.Rid));
        List<string> parameters = [.. type.GetGenericParameters().Select(parameter => reader.GetString(reader.GetGenericParameter(parameter).Name))];
        return RowExpressions.Explicit(name, parameters, [.. declaringType.TypeParameters.Select(GetCorDebugTypeFriendlyName)]);
    }

    /// <summary>A RootHidden member that is an object, not an array: its children in its place, as they would show
    /// under it, its proxy's if it has one, reached from <paramref name="expression"/>, the member's.</summary>
    private async Task AddRootHiddenObject(ICorDebugValue value, ThreadId threadId, FrameStackDepth stackDepth, List<VariableInfo> result, string? expression)
    {
        (_, _, ICorDebugValue? proxy, _, _, _) = await GetDisplayedValueAsync(value, threadId, stackDepth, true);
        if (proxy is not null)
        {
            ICorDebugType view = proxy.UnwrapDebugValueToObject().ExactType;
            await AddMembers(proxy, view, threadId, stackDepth, result, includeNonPublicMembers: false, owner: RowExpressions.Viewed(expression, GetCorDebugTypeFriendlyName(view)));
        }
        else
        {
            await AddMembers(value, value.UnwrapDebugValueToObject().ExactType, threadId, stackDepth, result, owner: expression);
        }
    }

    /// <summary>An array's rows under <paramref name="indexPrefix"/>, its outer dimensions' indices, over the dimension from
    /// <paramref name="startOffset"/> for <paramref name="count"/> (whole but in a range): over 100 long in ranges nested as
    /// <see cref="ValueRanges"/> nests them, an outer dimension's indices each opening to the next, the last's elements, typed as
    /// <paramref name="declared"/>'s element (else the array's), reached from <paramref name="expression"/>, at most
    /// <paramref name="most"/> rows. Ranges and outer indices are virtual rows. True when they open through the array.</summary>
    private async Task<bool> AddArrayElements(ICorDebugArrayValue arrayValue, ThreadId threadId, FrameStackDepth stackDepth, List<VariableInfo> result, uint[]? indexPrefix = null, uint? startOffset = null, uint? count = null, ICorDebugValue? referenceValue = null,
        DeclaredType? declared = null, string? expression = null, int most = int.MaxValue)
    {
        int rank = arrayValue.Rank;
        indexPrefix ??= [];
        uint[] dimensions = arrayValue.GetDimensions(rank);
        uint[] baseIndices = arrayValue.HasBaseIndicies() ? arrayValue.GetBaseIndicies(rank) : new uint[rank];
        int currentDimension = indexPrefix.Length;
        uint currentDimensionStart = baseIndices[currentDimension];
        uint currentDimensionLength = dimensions[currentDimension];
        bool outer = currentDimension < rank - 1;
        uint first = startOffset ?? 0;
        uint span = count ?? currentDimensionLength;

        if (span > ValueRanges.Most)
        {
            foreach ((ulong rangeStart, ulong rangeCount) in ValueRanges.Of(first, span))
            {
                if (result.Count >= most)
                {
                    break;
                }
                ulong firstIndex = currentDimensionStart + rangeStart;
                ulong lastIndex = firstIndex + rangeCount - 1;
                string name = ValueRanges.Name($"{string.Concat(indexPrefix.Select(index => $"{index}, "))}{firstIndex}", $"{lastIndex}{(outer ? ", ..." : "")}");
                result.Add(GroupRow(name, new VariablesReference(StoredReferenceKind.ArrayRange, referenceValue ?? arrayValue, threadId, stackDepth, null, indexPrefix, (uint)rangeStart, (uint)rangeCount,
                    Declared: declared, Expression: expression), PresentationHintKind.Virtual));
            }
            return true;
        }
        if (outer)
        {
            for (uint offset = first; offset < first + span && result.Count < most; offset++)
            {
                uint[] indices = [.. indexPrefix, currentDimensionStart + offset];
                string name = $"[{string.Join(", ", indices)}, ...]";
                result.Add(GroupRow(name, new VariablesReference(StoredReferenceKind.ArrayRange, referenceValue ?? arrayValue, threadId, stackDepth, null, indices, Declared: declared,
                    Expression: expression), PresentationHintKind.Virtual));
            }
            return true;
        }

        // The elements first: an evaluation below may neuter the array value.
        DeclaredType? elementDeclared = declared?.Element ?? DeclaredAs(arrayValue.ExactType.FirstTypeParameter);
        uint elementCount = Math.Min(span, (uint)Math.Max(0, most - result.Count));
        (uint[] Indices, ICorDebugValue Element)[] elements = ValueEnumerable.Range(0, checked((int)elementCount))
            .Select(offset =>
            {
                uint[] indices = [.. indexPrefix, currentDimensionStart + first + checked((uint)offset)];
                return (Indices: indices, Element: arrayValue.GetElement(rank, indices));
            })
            .ToArray();
        foreach ((uint[]? indices, ICorDebugValue? element) in elements)
        {
            string name = indices.Length == 1 ? $"[{indices[0]}]" : $"[{string.Join(", ", indices)}]";
            await WithFailureHandling(result, name, async () =>
            {
                VariableInfo row = await ValueRow(name, RowExpressions.Element(expression, indices), element, threadId, stackDepth, elementDeclared, displayed: true, namesPointee: false);
                row.PresentationHint ??= new VariablePresentationHint { Kind = PresentationHintKind.Data };
                result.Add(row);
            });
        }
        return false;
    }

    /// <summary>A row's value read, any failure of it (the runtime's, the program's, an evaluation's) shown as the row's
    /// value, so the rows beside it are read on.</summary>
    private async Task WithFailureHandling(List<VariableInfo> result, string fieldName, Func<Task> func)
    {
        try
        {
            await func();
        }
        catch (Exception ex)
        {
            _logger?.Invoke($"{fieldName} could not be read: {ex}");
            result.Add(FailedRow(fieldName, DebuggerException.Of(ex)));
        }
    }

    /// <summary>A value's row (<see cref="ValueRow"/>) added, or, where reading it throws, a row saying why.</summary>
    private Task AddValueRow(List<VariableInfo> result, string name, string? expression, ICorDebugValue value, ThreadId threadId, FrameStackDepth stackDepth,
        DeclaredType? declared = null) =>
        WithFailureHandling(result, name, async () => result.Add(await ValueRow(name, expression, value, threadId, stackDepth, declared)));

    /// <summary>A value's row: its value and type as shown, a failed read marked, reached by <paramref name="expression"/>
    /// and opening to the rows of what <paramref name="opens"/> gives once the value is read (else the value's own), kept with
    /// the type it is <paramref name="declared"/> as; named by its [DebuggerDisplay] where <paramref name="displayed"/>, and a
    /// pointer's row naming what it points at after it where <paramref name="namesPointee"/>.</summary>
    private async Task<VariableInfo> ValueRow(string name, string? expression, ICorDebugValue value, ThreadId threadId, FrameStackDepth stackDepth,
        DeclaredType? declared = null, bool displayed = false, bool namesPointee = true, Func<ICorDebugValue>? opens = null)
    {
        (string type, string shown, ICorDebugValue? proxy, bool failed, string? displayName, Words? said) = await GetDisplayedValueAsync(value, threadId, stackDepth, true);
        return new VariableInfo
        {
            Name = displayed ? (displayName ?? name) : name,
            EvaluateName = expression,
            Value = shown,
            Failure = said,
            Type = type,
            PresentationHint = failed ? FailedHint(shown) : null,
            VariablesReference = GetVariablesReference(opens?.Invoke() ?? value, threadId, stackDepth, proxy, namesPointee ? name : null, declared, expression),
            MemoryReference = !failed && ReferencedMemoryAddress(value) is ulong address && address != 0 ? Address(address) : null,
            Mark = MarkOf(value),
        };
    }

    /// <summary>A row saying why its value could not be read, which opens to nothing.</summary>
    private static VariableInfo FailedRow(string name, Words why, string? type = null) =>
        new() { Name = name, Value = why.English, Failure = why, Type = type, PresentationHint = FailedHint(why.English), VariablesReference = 0 };

    /// <summary>A row the debugger names in words of its own (<see cref="DebuggerWords.ErrorRow"/>) saying why its value could not be read.</summary>
    private static VariableInfo FailedRow(Words name, Words why)
    {
        VariableInfo row = FailedRow(name.English, why);
        row.NameWords = name;
        return row;
    }

    /// <summary>The hint of a row whose value is why it could not be read, marked where that says it probably needs another
    /// thread to run, to be run again with every thread let go.</summary>
    private static VariablePresentationHint FailedHint(string why) => why.Contains(DebuggerWords.NeedsThreads.English, StringComparison.Ordinal) ? FailedNeedingThreads : FailedRead;

    private static readonly VariablePresentationHint FailedRead = new() { Attributes = AttributesValue.FailedEvaluation };

    private static readonly VariablePresentationHint FailedNeedingThreads = new() { Attributes = AttributesValue.FailedNeedingThreads };

    /// <summary>A row the debugger adds to group values under it (a range of an array's elements), which no expression
    /// reaches and which opens to <paramref name="opens"/>.</summary>
    private VariableInfo GroupRow(string name, VariablesReference opens, PresentationHintKind kind = PresentationHintKind.Class) => new()
    {
        Name = name,
        Value = "",
        Type = "",
        PresentationHint = new VariablePresentationHint { Kind = kind },
        VariablesReference = _variableManager.CreateReference(opens),
    };

    /// <summary>A group row of <see cref="DapRows"/>' own, named in the debugger's words, which the IDE tells apart by their
    /// English; with <paramref name="said"/>, what it says before it is opened.</summary>
    private VariableInfo GroupRow(Words name, VariablesReference opens, Words? said = null)
    {
        VariableInfo row = GroupRow(name.English, opens);
        row.NameWords = name;
        row.Value = said?.English ?? "";
        row.Failure = said;
        return row;
    }

    /// <summary>How a field's or property's [DebuggerBrowsable] has its row shown; null where it has none.</summary>
    private static DebuggerBrowsableState? BrowsableOf(IMetaDataImport metadata, mdToken member) =>
        metadata.TryGetCustomAttributeByName(member, "System.Diagnostics.DebuggerBrowsableAttribute", out nint blob, out uint size) is Cor.S_OK
            ? (DebuggerBrowsableState)GetDebuggerBrowsableCustomAttributeResultInt(blob, size)
            : null;
}
