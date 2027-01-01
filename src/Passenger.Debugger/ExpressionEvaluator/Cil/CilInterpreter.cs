using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Text;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.ExpressionEvaluator.Compiler;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger.ExpressionEvaluator.Cil;

/// <summary>An expression's value in the program, or a string the evaluation made that the program could not be given
/// (<see cref="Text"/>: it runs no code where it is stopped), with no value in the program, or none at all where it is a
/// call that returns nothing (<see cref="Void"/>).</summary>
internal readonly record struct CilInterpretationResult(ICorDebugValue? Value, ICorDebugHandleValue? OwnedResultHandle, string? Text = null, bool Void = false, ulong? Address = null);

internal sealed class CilInterpreter(ManagedDebugger debugger, RuntimeAssemblyPrimitiveTypeClasses primitiveTypes)
{
    public async Task<CilInterpretationResult> InterpretAsync(CompiledEvaluationMethod compiled, CompiledExpressionEvaluationContext context, Lazy<DelegateMaterializerAssembly> delegateMaterializer,
        bool addressOnly = false)
    {
        using EvaluationHandleScope handles = new EvaluationHandleScope();
        MethodDefinition method = compiled.MetadataReader.GetMethodDefinition(compiled.EntryMethod);
        MethodBodyBlock body = compiled.PeReader.GetMethodBody(method.RelativeVirtualAddress);
        DecodedMethod decoded = compiled.GetDecodedMethod(compiled.EntryMethod);
        if (addressOnly && !decoded.Instructions.All(i => ReadsAddress(i.Code)))
        {
            throw new DebuggerException(DebuggerWords.AddressRunsCode);
        }
        ICorDebugILFrame? frame = context.RootValue is null ? debugger.GetIlFrameForThreadIdAndStackDepth(context.ThreadId, context.StackDepth) : null;
        Func<ICorDebugILFrame> refind = () => debugger.GetIlFrameForThreadIdAndStackDepth(context.ThreadId, context.StackDepth);
        EvaluationMetadataResolver resolver = CreateResolver(compiled, context, frame);
        ICilLocation[] arguments = CreateArguments(frame, context, refind);
        ICilLocation[] locals = CreateLocals(compiled, resolver, frame, body.LocalSignature, context.RootValue is not null, refind, debugger.LocalCountOf, debugger.LocalOf);
        ExpressionTime time = new ExpressionTime(Deadline.In(Extensions.EvaluationTimeout));
        await using DebuggeeDelegateAssemblyLoader delegateAssemblyLoader = new DebuggeeDelegateAssemblyLoader(debugger, compiled, resolver, context, handles, delegateMaterializer, time);
        Interpretation run = new Interpretation(compiled, resolver, context, handles, delegateAssemblyLoader, time, Stopwatch.GetTimestamp(), debugger.EvalStatus.Leaving, addressOnly);
        debugger.EvalStatus.Expression = time;
        try
        {
            if (!addressOnly && resolver.NamesTypesOfItsOwn())
            {
                await delegateAssemblyLoader.LoadOwnTypesAsync();
            }
            CilValue result = await MadeAsync(await InterpretAsync(run, decoded, arguments, locals), run);
            ResolvedCilType returned = resolver.ResolveMethodReturnType(compiled.EntryMethod);
            if (addressOnly)
            {
                ulong? address = ManagedDebugger.ReferencedMemoryAddress(result.CorValue);
                if (address is null && (returned.IsPointer || returned.Primitive is PrimitiveTypeCode.IntPtr or PrimitiveTypeCode.UIntPtr))
                {
                    address = AddressOperand(result).AsUInt64();
                }
                return new CilInterpretationResult(null, null, Address: address
                    ?? throw new DebuggerException(DebuggerWords.AddressNotReferenced));
            }
            if (returned.Primitive is PrimitiveTypeCode.Void)
            {
                return new CilInterpretationResult(null, null, Void: true);
            }
            ICorDebugValue value;
            try
            {
                value = result.Value is EvaluationDelegate
                    ? await MaterializeDelegateAsync(result, compiled, resolver, delegateAssemblyLoader, context, handles)
                    : await MaterializeAsync(result, context, handles, returned, resolver);
            }
            catch (ManagedDebugger.EvalRefusedException) when (result is { Value: string, CorValue: null })
            {
                return new CilInterpretationResult(null, null, (string)result.Value);
            }
            return new CilInterpretationResult(value, handles.DetachIfOwned(value));
        }
        finally
        {
            debugger.EvalStatus.Expression = null;
        }
    }

    /// <summary>Whether an instruction leaves a typeof not yet made as it is: it pushes, copies or drops a value, branches,
    /// returns, or is a call, which makes what it reads itself (<see cref="CallAsync"/>).</summary>
    private static bool PassesTypesOn(ILOpCode code) => code is ILOpCode.Nop or ILOpCode.Break or ILOpCode.Constrained
        or >= ILOpCode.Ldarg_0 and <= ILOpCode.Ldloc_3 or ILOpCode.Ldarg or ILOpCode.Ldarg_s or ILOpCode.Ldarga or ILOpCode.Ldarga_s
        or ILOpCode.Ldloc or ILOpCode.Ldloc_s or ILOpCode.Ldloca or ILOpCode.Ldloca_s or >= ILOpCode.Ldnull and <= ILOpCode.Ldc_r8
        or ILOpCode.Ldstr or ILOpCode.Ldtoken or ILOpCode.Ldftn or ILOpCode.Dup or ILOpCode.Pop or ILOpCode.Br or ILOpCode.Br_s
        or ILOpCode.Call or ILOpCode.Callvirt or ILOpCode.Ret;

    /// <summary>Only instructions that read existing values or compute an address may run for Memory.</summary>
    private static bool ReadsAddress(ILOpCode code) => code is ILOpCode.Nop or ILOpCode.Ret
        or >= ILOpCode.Ldarg_0 and <= ILOpCode.Ldloc_3
        or ILOpCode.Ldarg or ILOpCode.Ldarg_s or ILOpCode.Ldarga or ILOpCode.Ldarga_s
        or ILOpCode.Ldloc or ILOpCode.Ldloc_s or ILOpCode.Ldloca or ILOpCode.Ldloca_s
        or >= ILOpCode.Ldc_i4_m1 and <= ILOpCode.Ldc_i8
        or ILOpCode.Ldfld or ILOpCode.Ldflda or ILOpCode.Sizeof
        or ILOpCode.Add or ILOpCode.Sub or ILOpCode.Mul or ILOpCode.Neg
        or ILOpCode.Conv_i or ILOpCode.Conv_u or ILOpCode.Conv_i4 or ILOpCode.Conv_u4 or ILOpCode.Conv_i8 or ILOpCode.Conv_u8;

    private static CilValue AddressOperand(CilValue value)
    {
        ulong address;
        if (value.CorValue is ICorDebugReferenceValue { Type: CorElementType.PTR } pointer)
        {
            address = pointer.Value.Value;
        }
        else if (value.Location is { } location)
        {
            if (location is not IDebuggeeLocation storage || storage.Value.TryGetAddress(out CORDB_ADDRESS at) != Cor.S_OK || at.Value == 0)
            {
                throw new DebuggerException(DebuggerWords.NoAddress);
            }
            address = at.Value;
        }
        else
        {
            return value;
        }
        return CilValue.FromPrimitive(CilValue.PointerSize == 4 ? (object)(uint)address : address);
    }

    /// <summary>One expression's interpretation, shared by the evaluation methods it calls: what it has made, and when it
    /// is given up (its <see cref="ExpressionTime.Due"/>, or a request that leaves the stop), so a loop it runs never holds
    /// the engine's lock for good. <paramref name="Began"/> is a <see cref="Stopwatch"/> timestamp.</summary>
    private sealed record Interpretation(
        CompiledEvaluationMethod Compiled,
        EvaluationMetadataResolver Resolver,
        CompiledExpressionEvaluationContext Context,
        EvaluationHandleScope Handles,
        DebuggeeDelegateAssemblyLoader Delegates,
        ExpressionTime Time,
        long Began,
        CancellationToken Leaving,
        bool AddressOnly)
    {
        public Dictionary<string, ICilLocation> SyntheticVariables { get; } = new(StringComparer.Ordinal);
        public Dictionary<FieldDefinitionHandle, ICilLocation> StaticFields { get; } = [];
        public HashSet<EvaluationClosure> Closures { get; } = new(ReferenceEqualityComparer.Instance);
    }

    private EvaluationMetadataResolver CreateResolver(CompiledEvaluationMethod compiled, CompiledExpressionEvaluationContext context, ICorDebugILFrame? frame)
    {
        (ICorDebugType[]? typeGenericArguments, ICorDebugType[]? methodGenericArguments) = context.RootValue is not null
            ? (context.RootValue.ExactType.TypeParameters, [])
            : SplitFrameTypeParameters(debugger, frame);
        ICorDebugModule preferredModule = context.RootValue is not null ? context.RootValue.ExactType.Class.Module : frame!.Function.Module;
        ModuleInfo currentFrameModule = debugger.GetModuleInfoForModule(preferredModule);
        return new EvaluationMetadataResolver(
            debugger,
            compiled.MetadataReader,
            compiled.PeReader,
            context.Thread.AppDomain,
            typeGenericArguments,
            methodGenericArguments,
            currentFrameModule);
    }

    private static ICilLocation[] CreateArguments(ICorDebugILFrame? frame, CompiledExpressionEvaluationContext context, Func<ICorDebugILFrame> refind)
    {
        if (context.RootValue is not null)
        {
            return [new CorDebugLocation(context.RootValue)];
        }

        ICorDebugILFrame ilFrame = frame ?? throw new UnreachableException("Arguments need a frame");
        return [.. Enumerable.Range(0, ilFrame.Arguments.Length).Select(i => (ICilLocation)new FrameSlotLocation(ilFrame, i, (at, slot) => at.GetArgument(slot), refind))];
    }

    private static ICilLocation[] CreateLocals(CompiledEvaluationMethod compiled, EvaluationMetadataResolver resolver, ICorDebugILFrame? frame, StandaloneSignatureHandle localSignature, bool isTypeContext, Func<ICorDebugILFrame> refind,
        Func<ICorDebugILFrame, int> frameLocalCount, Func<ICorDebugILFrame, int, ICorDebugValue> frameLocal)
    {
        int localCount = localSignature.IsNil
            ? 0
            : compiled.MetadataReader.GetStandaloneSignature(localSignature)
                .DecodeLocalSignature(LocalCountSignatureProvider.Instance, genericContext: null).Length;
        int frameLocals = localCount == 0 || isTypeContext || frame is null ? 0 : frameLocalCount(frame);
        ICilLocation[] result = new ICilLocation[localCount];
        for (int i = 0; i < result.Length; i++)
        {
            int local = i;
            result[i] = !isTypeContext && i < frameLocals
                ? new FrameSlotLocation(frame!, i, frameLocal, refind)
                : new TemporaryLocation(CilValue.Null(), () => resolver.ResolveEvaluationLocalType(localSignature, local));
        }
        return result;
    }

    private static ICilLocation[] CreateTemporaryLocals(EvaluationMetadataResolver resolver, StandaloneSignatureHandle localSignature)
    {
        int count = resolver.GetEvaluationLocalCount(localSignature);
        ICilLocation[] result = new ICilLocation[count];
        for (int i = 0; i < count; i++)
        {
            int local = i;
            result[i] = new TemporaryLocation(CilValue.Null(), () => resolver.ResolveEvaluationLocalType(localSignature, local));
        }

        return result;
    }

    /// <summary>The types a frame runs its class's type parameters as, its outer classes' first, and its method's own.</summary>
    internal static (ICorDebugType[] TypeArguments, ICorDebugType[] MethodArguments) SplitFrameTypeParameters(ManagedDebugger debugger, ICorDebugILFrame? frame)
    {
        if (frame is null)
        {
            return ([], []);
        }

        ICorDebugType[] typeParameters;
        try
        {
            typeParameters = frame.TypeParameters;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return ([], []);
        }
        int declaringTypeArity = GetDeclaringTypeArity(debugger, frame);
        return (typeParameters.Take(declaringTypeArity).ToArray(), typeParameters.Skip(declaringTypeArity).ToArray());
    }

    private static int GetDeclaringTypeArity(ManagedDebugger debugger, ICorDebugILFrame frame)
    {
        try
        {
            mdTypeDef declaringTypeToken = frame.Function.Class.Token;
            ModuleInfo moduleInfo = debugger.GetModuleInfoForModule(frame.Function.Module);
            return moduleInfo.MetadataReader.PeMetadataReader
                .GetTypeDefinition((TypeDefinitionHandle)MetadataTokens.Handle(declaringTypeToken))
                .GetGenericParameters()
                .Count();
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return 0;
        }
    }

    private async Task<CilValue> InterpretAsync(Interpretation run, DecodedMethod decoded, ICilLocation[] arguments, ICilLocation[] locals)
    {
        IReadOnlyList<CilInstruction> instructions = decoded.Instructions;
        IReadOnlyDictionary<int, int> offsets = decoded.Offsets;
        EvaluationMetadataResolver resolver = run.Resolver;
        CompiledExpressionEvaluationContext context = run.Context;
        EvaluationHandleScope handles = run.Handles;
        Stack<CilValue> stack = new Stack<CilValue>();
        int index = 0;
        ResolvedCilType? constrainedType = null;
        CilInstruction? stepped = null;
        long steppedAt = run.Began;
        while (index < instructions.Count)
        {
            long now = Stopwatch.GetTimestamp();
            if (run.Time.Due.PassedAt(now))
            {
                TellPastItsTime(run, instructions[index], stepped, Stopwatch.GetElapsedTime(steppedAt, now));
                // A ret runs nothing more, so stopping there would save no time and only lose the answer already made.
                if (instructions[index].Code is not ILOpCode.Ret)
                {
                    throw new ManagedDebugger.EvalException(DebuggerWords.ExpressionTookTooLong(Durations.Words(Extensions.EvaluationTimeout)));
                }
            }
            steppedAt = now;
            if (run.Leaving.IsCancellationRequested)
            {
                throw new ManagedDebugger.EvalException(Extensions.NotEvaluated);
            }
            CilInstruction instruction = instructions[index++];
            stepped = instruction;
            try
            {
                if (!PassesTypesOn(instruction.Code))
                {
                    await MakeTypesAsync(stack, run);
                }
                switch (instruction.Code)
                {
                    case ILOpCode.Nop or ILOpCode.Break:
                        break;
                    case ILOpCode.Constrained:
                        constrainedType = resolver.ResolveTypeToken(instruction.Token);
                        break;
                    case ILOpCode.Ldnull:
                        stack.Push(CilValue.Null());
                        break;
                    case ILOpCode.Ldstr:
                        stack.Push(CilValue.FromPrimitive(resolver.ResolveUserString(instruction.Token)));
                        break;
                    case ILOpCode.Ldtoken:
                        stack.Push(MetadataTokens.EntityHandle(instruction.Token) is { Kind: HandleKind.FieldDefinition } constants
                            ? CilValue.FromVirtual(new EvaluationFieldToken((FieldDefinitionHandle)constants))
                            : CilValue.FromPrimitive(resolver.ResolveTypeToken(instruction.Token)));
                        break;
                    case >= ILOpCode.Ldc_i4_m1 and <= ILOpCode.Ldc_i4_8:
                        stack.Push(CilValue.FromPrimitive((int)instruction.Code - (int)ILOpCode.Ldc_i4_0));
                        break;
                    case ILOpCode.Ldc_i4 or ILOpCode.Ldc_i4_s:
                        stack.Push(CilValue.FromPrimitive(Convert.ToInt32(instruction.Operand)));
                        break;
                    case ILOpCode.Ldc_i8:
                        stack.Push(CilValue.FromPrimitive((long)instruction.Operand!));
                        break;
                    case ILOpCode.Ldc_r4:
                        stack.Push(CilValue.FromPrimitive((float)instruction.Operand!));
                        break;
                    case ILOpCode.Ldc_r8:
                        stack.Push(CilValue.FromPrimitive((double)instruction.Operand!));
                        break;
                    case >= ILOpCode.Ldarg_0 and <= ILOpCode.Ldarg_3:
                        Load(arguments[(int)instruction.Code - (int)ILOpCode.Ldarg_0]);
                        break;
                    case ILOpCode.Ldarg or ILOpCode.Ldarg_s:
                        Load(arguments[instruction.Index]);
                        break;
                    case ILOpCode.Ldarga or ILOpCode.Ldarga_s:
                        stack.Push(CilValue.FromLocation(arguments[instruction.Index]));
                        break;
                    case ILOpCode.Starg or ILOpCode.Starg_s:
                        await StoreAsync(arguments[instruction.Index], stack.Pop(), context, handles);
                        break;
                    case >= ILOpCode.Ldloc_0 and <= ILOpCode.Ldloc_3:
                        Load(locals[(int)instruction.Code - (int)ILOpCode.Ldloc_0]);
                        break;
                    case ILOpCode.Ldloc or ILOpCode.Ldloc_s:
                        Load(locals[instruction.Index]);
                        break;
                    case ILOpCode.Ldloca or ILOpCode.Ldloca_s:
                        stack.Push(CilValue.FromLocation(locals[instruction.Index]));
                        break;
                    case >= ILOpCode.Stloc_0 and <= ILOpCode.Stloc_3:
                        await StoreAsync(locals[(int)instruction.Code - (int)ILOpCode.Stloc_0], stack.Pop(), context, handles);
                        break;
                    case ILOpCode.Stloc or ILOpCode.Stloc_s:
                        await StoreAsync(locals[instruction.Index], stack.Pop(), context, handles);
                        break;
                    case ILOpCode.Dup:
                        stack.Push(stack.Peek());
                        break;
                    case ILOpCode.Pop:
                        stack.Pop();
                        break;
                    case ILOpCode.Ldftn or ILOpCode.Ldvirtftn:
                        if (instruction.Code is ILOpCode.Ldvirtftn)
                        {
                            stack.Pop();
                        }
                        stack.Push(CilValue.FromVirtual(MetadataTokens.EntityHandle(instruction.Token).Kind == HandleKind.MethodDefinition
                            ? new EvaluationFunctionPointer(instruction.Token)
                            : CreateRuntimeFunctionPointer(resolver.ResolveMethod(instruction.Token))));
                        break;
                    case ILOpCode.Neg:
                        stack.Push(CilNumerics.Negate(stack.Pop()));
                        break;
                    case ILOpCode.Not:
                        stack.Push(CilNumerics.Not(stack.Pop()));
                        break;
                    case ILOpCode.Add or ILOpCode.Sub or ILOpCode.Mul or ILOpCode.Div or ILOpCode.Div_un or ILOpCode.Rem or ILOpCode.Rem_un
                        or ILOpCode.And or ILOpCode.Or or ILOpCode.Xor or ILOpCode.Shl or ILOpCode.Shr or ILOpCode.Shr_un
                        or ILOpCode.Add_ovf or ILOpCode.Add_ovf_un or ILOpCode.Sub_ovf or ILOpCode.Sub_ovf_un or ILOpCode.Mul_ovf or ILOpCode.Mul_ovf_un:
                    {
                        CilValue right = stack.Pop();
                        CilValue left = stack.Pop();
                        stack.Push(run.AddressOnly ? CilNumerics.Binary(instruction.Code, AddressOperand(left), AddressOperand(right))
                            : CilNumerics.Binary(instruction.Code, left, right));
                        break;
                    }
                    case ILOpCode.Ceq or ILOpCode.Cgt or ILOpCode.Cgt_un or ILOpCode.Clt or ILOpCode.Clt_un:
                    {
                        CilValue right = stack.Pop();
                        stack.Push(CilValue.FromPrimitive(CilNumerics.Compare(instruction.Code, stack.Pop(), right) ? 1 : 0));
                        break;
                    }
                    case >= ILOpCode.Conv_i1 and <= ILOpCode.Conv_u8 or ILOpCode.Conv_r_un or >= ILOpCode.Conv_ovf_i1_un and <= ILOpCode.Conv_ovf_u_un
                        or >= ILOpCode.Conv_ovf_i1 and <= ILOpCode.Conv_ovf_u8 or ILOpCode.Conv_u2 or ILOpCode.Conv_u1 or ILOpCode.Conv_i
                        or ILOpCode.Conv_ovf_i or ILOpCode.Conv_ovf_u or ILOpCode.Conv_u:
                    {
                        CilValue value = stack.Pop();
                        stack.Push(CilNumerics.Convert(instruction.Code, run.AddressOnly ? AddressOperand(value) : value));
                        break;
                    }
                    case ILOpCode.Br or ILOpCode.Br_s:
                        index = offsets[instruction.Target];
                        break;
                    case ILOpCode.Brtrue or ILOpCode.Brtrue_s or ILOpCode.Brfalse or ILOpCode.Brfalse_s:
                    {
                        bool onTrue = instruction.Code is ILOpCode.Brtrue or ILOpCode.Brtrue_s;
                        if (stack.Pop().IsTrue() == onTrue)
                        {
                            index = offsets[instruction.Target];
                        }
                        break;
                    }
                    case >= ILOpCode.Beq_s and <= ILOpCode.Blt_un_s or >= ILOpCode.Beq and <= ILOpCode.Blt_un:
                    {
                        CilValue right = stack.Pop();
                        if (CilNumerics.Branch(instruction.Code, stack.Pop(), right))
                        {
                            index = offsets[instruction.Target];
                        }
                        break;
                    }
                    case ILOpCode.Switch:
                    {
                        int selected = stack.Pop().AsInt32();
                        int[] targets = (int[])instruction.Operand!;
                        if ((uint)selected < (uint)targets.Length)
                        {
                            index = offsets[targets[selected]];
                        }
                        break;
                    }
                    case ILOpCode.Ldobj or >= ILOpCode.Ldind_i1 and <= ILOpCode.Ldind_ref:
                        stack.Push(handles.Root(stack.Pop().Dereference()));
                        break;
                    case ILOpCode.Stobj or >= ILOpCode.Stind_ref and <= ILOpCode.Stind_r8 or ILOpCode.Stind_i:
                    {
                        CilValue value = stack.Pop();
                        CilValue address = stack.Pop();
                        ICilLocation target = address.Target ?? throw (address.IsNull
                            ? ThrownAsInTheProgram(new NullReferenceException())
                            : (Exception)new UnreachableException("stind requires a managed location or a pointer"));
                        await StoreAsync(target, value, context, handles);
                        break;
                    }
                    case ILOpCode.Cpobj:
                    {
                        CilValue source = stack.Pop().Dereference();
                        ICilLocation destination = stack.Pop().Location ?? throw new UnreachableException("cpobj requires a managed location");
                        await StoreAsync(destination, source, context, handles);
                        break;
                    }
                    case ILOpCode.Initobj:
                    {
                        ResolvedCilType type = resolver.ResolveTypeToken(instruction.Token);
                        ICilLocation location = stack.Pop().Location ?? throw new UnreachableException("initobj requires a managed location");
                        location.Write(await CreateDefaultValueAsync(type, resolver, context, handles));
                        break;
                    }
                    case ILOpCode.Newarr:
                    {
                        uint length = checked((uint)stack.Pop().AsInt32());
                        ResolvedCilType elementCilType = resolver.ResolveTypeToken(instruction.Token);
                        ICorDebugValue? array = await CreateArrayAsync(elementCilType, resolver.GetCorDebugType(elementCilType), length, resolver, context, handles);
                        stack.Push(array is null ? CilValue.Null() : CilValue.FromCorValue(array));
                        break;
                    }
                    case ILOpCode.Ldlen:
                        stack.Push(CilValue.FromPrimitive(GetArrayValue(stack.Pop()).Count));
                        break;
                    case ILOpCode.Ldelema:
                    {
                        CilValue element = stack.Pop();
                        ICorDebugArrayValue array = GetArrayValue(stack.Pop());
                        stack.Push(CilValue.FromLocation(new CorDebugLocation(array.GetElementAtPosition(Position(array, element)))));
                        break;
                    }
                    case ILOpCode.Ldelem or >= ILOpCode.Ldelem_i1 and <= ILOpCode.Ldelem_ref:
                    {
                        CilValue element = stack.Pop();
                        ICorDebugArrayValue array = GetArrayValue(stack.Pop());
                        stack.Push(handles.Root(new CorDebugLocation(array.GetElementAtPosition(Position(array, element))).Read()));
                        break;
                    }
                    case ILOpCode.Stelem or >= ILOpCode.Stelem_i and <= ILOpCode.Stelem_ref:
                    {
                        CilValue value = stack.Pop();
                        CilValue element = stack.Pop();
                        ICorDebugArrayValue array = GetArrayValue(stack.Pop());
                        int position = Position(array, element);
                        new CorDebugLocation(array.GetElementAtPosition(position)).Write(await MaterializeForStoreAsync(value, context, handles));
                        break;
                    }
                    case ILOpCode.Isinst or ILOpCode.Castclass:
                        stack.Push(await CastAsync(instruction, stack.Pop(), run));
                        break;
                    case ILOpCode.Box:
                        stack.Push(await BoxAsync(stack.Pop(), resolver.GetCorDebugType(resolver.ResolveTypeToken(instruction.Token)), context, handles));
                        break;
                    case ILOpCode.Unbox_any:
                    {
                        ResolvedCilType target = resolver.ResolveTypeToken(instruction.Token);
                        if (IsReferenceType(target))
                        {
                            // A type parameter the frame runs as a class, which unbox.any casts to as castclass does.
                            stack.Push(await CastAsync(instruction, stack.Pop(), run));
                            break;
                        }
                        ICorDebugBoxValue boxed = Unbox(stack.Pop(), target, resolver);
                        stack.Push(await UnboxedAsAsync(boxed.Object, target, run));
                        break;
                    }
                    case ILOpCode.Unbox:
                    {
                        // The address of a box's value, which must be the type asked for, as unbox.any's is.
                        ICorDebugBoxValue boxed = Unbox(stack.Pop(), resolver.ResolveTypeToken(instruction.Token), resolver);
                        stack.Push(CilValue.FromLocation(new CorDebugLocation(boxed.Object)));
                        break;
                    }
                    case ILOpCode.Ldfld or ILOpCode.Ldflda or ILOpCode.Stfld or ILOpCode.Ldsfld or ILOpCode.Ldsflda or ILOpCode.Stsfld:
                        await FieldAsync(instruction, stack, run);
                        break;
                    case ILOpCode.Newobj:
                        stack.Push(await NewObjectAsync(instruction, stack, run));
                        break;
                    case ILOpCode.Call or ILOpCode.Callvirt:
                    {
                        ResolvedCilType? callConstrainedType = constrainedType;
                        constrainedType = null;
                        await CallAsync(instruction, stack, callConstrainedType, run);
                        break;
                    }
                    case ILOpCode.Ret:
                        return stack.Count == 0 ? CilValue.Null() : stack.Pop();
                    default:
                        throw new UnsupportedException(DebuggerWords.InstructionUnsupported(OpName(instruction), instruction.Offset.ToString("X4", CultureInfo.InvariantCulture)));
                }
            }
            catch (ArithmeticException thrown)
            {
                throw ThrownAsInTheProgram(thrown);
            }
            // A refusal of the debugger's own says itself, never as a failure of the instruction it came at.
            catch (Exception ex) when (ex is not NotSupportedException and not ManagedDebugger.EvalException and not IWordedFailure)
            {
                throw new DebuggerException(DebuggerWords.InstructionFailed(instruction.Offset.ToString("X4", CultureInfo.InvariantCulture), OpName(instruction), ex.GetType().Name, SystemFailures.Of(ex)), ex);
            }
        }

        throw new UnreachableException("Generated evaluation method ended without ret");

        void Load(ICilLocation location) => stack.Push(handles.Root(location.Read()).WithSourceLocation(location));
    }

    /// <summary>Says in the engine's log what an expression past its time spent it on, and where the program's threads stand
    /// as it gives up; the last step, which took <paramref name="took"/>, is what it was late from, none at its first.</summary>
    private void TellPastItsTime(Interpretation run, CilInstruction next, CilInstruction? stepped, TimeSpan took)
    {
        string last = stepped is { } step ? $", {step.OpCode.Name} at IL_{step.Offset:X4} having taken {Durations.Said(took)}" : "";
        debugger.Log(string.Create(CultureInfo.InvariantCulture, $"The expression on thread {run.Context.ThreadId.Value} is past its {Durations.Said(Extensions.EvaluationTimeout)} before {next.OpCode.Name} at IL_{next.Offset:X4}{last}: ")
            + run.Time.Spent(Stopwatch.GetElapsedTime(run.Began)));
        debugger.EvalStatus.TellThreads?.Invoke(run.Context.Thread);
    }

    /// <summary>What the program would throw running an instruction itself, told as code run in the program throws.</summary>
    private static ManagedDebugger.EvalException ThrownAsInTheProgram(Exception thrown) =>
        new ManagedDebugger.EvalException(DebuggerWords.EvaluationThrew(thrown.GetType().FullName ?? thrown.GetType().Name, SystemFailures.Of(thrown)));

    /// <summary>The position an index names in a vector, an int's or a native integer's: outside the vector, ldelem, stelem
    /// and ldelema throw the IndexOutOfRangeException the program's would.</summary>
    private static int Position(ICorDebugArrayValue array, CilValue index) =>
        index.AsInt64() is >= 0 and long position && position < array.Count
            ? (int)position
            : throw ThrownAsInTheProgram(new IndexOutOfRangeException());

    private async Task<CilValue> CastAsync(CilInstruction instruction, CilValue source, Interpretation run)
    {
        if (source.IsNull)
        {
            return CilValue.Null();
        }
        ResolvedCilType targetType = run.Resolver.ResolveTypeToken(instruction.Token);
        if (await IsInstanceOfTypeAsync(source, targetType, run.Resolver, run.Context, run.Handles))
        {
            return source;
        }
        return instruction.Code is ILOpCode.Isinst
            ? CilValue.Null()
            : throw new CastRefusedException(targetType.RuntimeType?.ToString() is { } type ? DebuggerWords.CastRefusedTo(type) : DebuggerWords.CastRefused);
    }

    /// <summary>What unbox.any gives from a box: its value, as the enum it names where the box holds another type
    /// stored as that enum is (an int's box unboxed as an int-based enum).</summary>
    private async Task<CilValue> UnboxedAsAsync(ICorDebugValue held, ResolvedCilType target, Interpretation run)
    {
        if (target is { Primitive: null, RuntimeType: { } enumType } && EvaluationMetadataResolver.EnumUnderlyingType(target) is not null
            && (held.ExactType.Class.Token != enumType.Class.Token || held.ExactType.Class.Module.BaseAddress != enumType.Class.Module.BaseAddress))
        {
            CilValue retyped = await BoxAsync(CilValue.FromCorValue(held), run.Resolver.GetCorDebugType(target), run.Context, run.Handles);
            return CilValue.FromCorValue(retyped.CorValue!.UnwrapDebugValue());
        }
        return CilValue.FromCorValue(held);
    }

    /// <summary>The box unbox and unbox.any take apart, which must hold the very type they name, or, for a primitive or
    /// an enum, one stored as it is.</summary>
    private static ICorDebugBoxValue Unbox(CilValue source, ResolvedCilType targetType, EvaluationMetadataResolver resolver)
    {
        if (source.Location is not null)
        {
            source = source.Dereference();
        }
        if (source.IsNull)
        {
            throw ThrownAsInTheProgram(new NullReferenceException());
        }
        ICorDebugBoxValue boxed = (source.CorValue is ICorDebugReferenceValue reference ? reference.Dereference() as ICorDebugBoxValue : source.CorValue as ICorDebugBoxValue)
            ?? throw new UnreachableException("The CIL value is not boxed");
        if (!IsUnboxCompatible(boxed.Object, targetType, resolver))
        {
            throw new CastRefusedException(targetType.RuntimeType?.ToString() is { } type ? DebuggerWords.UnboxRefusedTo(type) : DebuggerWords.UnboxRefused);
        }
        return boxed;
    }

    /// <summary>ldfld, ldflda, stfld and their static forms, of a field of the program's or of one the expression's
    /// compilation made (a closure's).</summary>
    private async Task FieldAsync(CilInstruction instruction, Stack<CilValue> stack, Interpretation run)
    {
        EvaluationMetadataResolver resolver = run.Resolver;
        if (MetadataTokens.EntityHandle(instruction.Token) is { Kind: HandleKind.FieldDefinition } evaluationField)
        {
            FieldDefinitionHandle handle = (FieldDefinitionHandle)evaluationField;
            switch (instruction.Code)
            {
                case ILOpCode.Ldfld:
                {
                    ICilLocation location = GetEvaluationClosure(stack.Pop()).Fields[handle];
                    stack.Push(run.Handles.Root(location.Read()).WithSourceLocation(location));
                    break;
                }
                case ILOpCode.Ldflda:
                    stack.Push(CilValue.FromLocation(GetEvaluationClosure(stack.Pop()).Fields[handle]));
                    break;
                case ILOpCode.Stfld:
                {
                    CilValue value = stack.Pop();
                    EvaluationClosure receiver = GetEvaluationClosure(stack.Pop());
                    ICilLocation location = receiver.Fields[handle];
                    if (location is TemporaryLocation && value.SourceLocation is { } sourceLocation)
                    {
                        receiver.FieldBindings[handle] = sourceLocation;
                    }
                    location.Write(value);
                    break;
                }
                case ILOpCode.Ldsfld:
                    stack.Push(GetEvaluationStaticField(run.StaticFields, handle).Read());
                    break;
                case ILOpCode.Ldsflda:
                    stack.Push(resolver.HasEvaluationFieldData(handle)
                        ? CilValue.FromVirtual(new EvaluationFieldToken(handle))
                        : CilValue.FromLocation(GetEvaluationStaticField(run.StaticFields, handle)));
                    break;
                default:
                    GetEvaluationStaticField(run.StaticFields, handle).Write(stack.Pop());
                    break;
            }
            return;
        }
        ResolvedRuntimeField field = resolver.ResolveField(instruction.Token);
        switch (instruction.Code)
        {
            case ILOpCode.Ldfld:
                stack.Push(run.Handles.Root(CilValue.FromCorValue(GetFieldReceiver(stack.Pop()).GetFieldValue(field.DeclaringType.Class, field.Token))));
                break;
            case ILOpCode.Ldflda:
                stack.Push(CilValue.FromLocation(new CorDebugLocation(GetFieldReceiver(stack.Pop()).GetFieldValue(field.DeclaringType.Class, field.Token))));
                break;
            case ILOpCode.Stfld:
            {
                CilValue value = stack.Pop();
                ICorDebugObjectValue receiver = GetFieldReceiver(stack.Pop());
                new CorDebugLocation(receiver.GetFieldValue(field.DeclaringType.Class, field.Token)).Write(await MaterializeForStoreAsync(value, run.Context, run.Handles));
                break;
            }
            case ILOpCode.Ldsfld:
                stack.Push(run.Handles.Root(CilValue.FromCorValue(await GetStaticFieldValue(field, resolver, run.Context))));
                break;
            case ILOpCode.Ldsflda:
                stack.Push(CilValue.FromLocation(new CorDebugLocation(await GetStaticFieldValue(field, resolver, run.Context))));
                break;
            default:
                new CorDebugLocation(await GetStaticFieldValue(field, resolver, run.Context)).Write(await MaterializeForStoreAsync(stack.Pop(), run.Context, run.Handles));
                break;
        }
    }

    private async Task<CilValue> NewObjectAsync(CilInstruction instruction, Stack<CilValue> stack, Interpretation run)
    {
        EvaluationMetadataResolver resolver = run.Resolver;
        EvaluationHandleScope handles = run.Handles;
        EntityHandle token = MetadataTokens.EntityHandle(instruction.Token);
        if (token.Kind == HandleKind.MethodDefinition && !resolver.MadeInProgram((MethodDefinitionHandle)token))
        {
            MethodDefinitionHandle constructorHandle = (MethodDefinitionHandle)token;
            MethodSignature<string> signature = resolver.ResolveEvaluationMethodSignature(constructorHandle);
            if (signature.ParameterTypes.Length != 0)
            {
                throw new UnreachableException("Generated evaluation constructors with parameters are not supported");
            }

            EvaluationClosure evaluationClosure = new EvaluationClosure(resolver.GetEvaluationMethodDeclaringType(constructorHandle), constructorHandle);
            foreach (FieldDefinitionHandle field in resolver.GetEvaluationInstanceFields(evaluationClosure.Type))
            {
                evaluationClosure.Fields[field] = new TemporaryLocation(CilValue.Null());
            }
            run.Closures.Add(evaluationClosure);
            return CilValue.FromVirtual(evaluationClosure);
        }
        if (resolver.TryResolveArrayMethod(instruction.Token, out string arrayMethod, out ResolvedCilType? arrayType, out int parameters) && arrayMethod is ".ctor")
        {
            return await NewArrayAsync(arrayType, Pop(stack, parameters), run);
        }
        ResolvedRuntimeMethod constructor;
        if (token.Kind == HandleKind.MethodDefinition)
        {
            // A type of the evaluation's own the program makes (an anonymous type's): in its assembly as the program loaded it.
            await run.Delegates.LoadOwnTypesAsync();
            constructor = resolver.ResolveOwnMethod((MethodDefinitionHandle)token);
        }
        else
        {
            constructor = resolver.ResolveMethod(instruction.Token);
        }
        CilValue[] constructorArguments = Pop(stack, constructor.Signature.ParameterTypes.Length);
        if (constructorArguments is [var delegateTarget, { Value: EvaluationFunctionPointer function }])
        {
            return CilValue.FromVirtual(new EvaluationDelegate(function, delegateTarget, constructor.DeclaringType));
        }
        if (constructorArguments is [{ Value: EvaluationFieldToken constants }, var count]
            && resolver.GetRuntimeTypeName(constructor.DeclaringType) is "System.Span`1" or "System.ReadOnlySpan`1")
        {
            // A span over constants the compilation laid out, as a u8 string makes: over a pinned array of them.
            byte[] data = resolver.GetEvaluationFieldData(constants.Field);
            constructorArguments = [await PinnedArrayAsync(constructor.DeclaringType.TypeArguments[0], count.AsInt32(), made => Fill(made, data), run)];
            constructor = EvaluationMetadataResolver.ResolveMethodOf(constructor.DeclaringType, ".ctor", "!0[]");
        }
        else if (constructor.Signature.ParameterTypes is ["!0&"] && resolver.GetRuntimeTypeName(constructor.DeclaringType) is "System.Span`1" or "System.ReadOnlySpan`1")
        {
            // A span over one value, as a char joined to a string makes: over an array of one, which outlives the call.
            CilValue one = await MaterializeForStoreAsync(constructorArguments[0].Dereference(), run.Context, handles);
            constructorArguments = [await PinnedArrayAsync(constructor.DeclaringType.TypeArguments[0], 1, array => new CorDebugLocation(array.GetElementAtPosition(0)).Write(one), run)];
            constructor = EvaluationMetadataResolver.ResolveMethodOf(constructor.DeclaringType, ".ctor", "!0[]");
        }
        ICorDebugValue[] argumentValues = new ICorDebugValue[constructorArguments.Length];
        List<(ICilLocation Location, ICilLocation Lent)> temporaryByRefArguments = [];
        for (int argument = 0; argument < argumentValues.Length; argument++)
        {
            argumentValues[argument] = constructor.Signature.ParameterTypes[argument].EndsWith('&')
                ? await MaterializeByRefArgumentAsync(constructorArguments[argument], resolver, run.Context, handles, temporaryByRefArguments)
                : await MaterializeForCallAsync(constructorArguments[argument], run.Compiled, resolver, run.Delegates, run.Context, handles);
        }
        if (EvaluationMetadataResolver.IsByRefLike(constructor.DeclaringType))
        {
            RefuseLentCopies(constructor, argumentValues, resolver);
        }
        ICorDebugType[] typeArguments = constructor.DeclaringType.TypeArguments.IsDefaultOrEmpty
            ? []
            : constructor.DeclaringType.TypeArguments.Select(resolver.GetCorDebugType).ToArray();
        ResolvedRuntimeMethod? stringMaker = resolver.GetRuntimeTypeName(constructor.DeclaringType) == "System.String" ? StringMaker(constructor) : null;
        ICorDebugEval eval = run.Context.Thread.CreateEval();
        ICorDebugValue? newValue;
        try
        {
            newValue = handles.Track(stringMaker is { } maker
                ? await eval.CallParameterizedFunctionAsync(
                    debugger.ProcessRuntimeEventsUntilEvalEvent,
                    debugger.EvalStatus,
                    maker.Function,
                    0,
                    null,
                    argumentValues.Length,
                    argumentValues,
                    throwOnException: true)
                : await eval.NewParameterizedObjectAsync(
                    debugger.ProcessRuntimeEventsUntilEvalEvent,
                    debugger.EvalStatus,
                    constructor.Function,
                    typeArguments.Length,
                    typeArguments.Length == 0 ? null : typeArguments,
                    argumentValues.Length,
                    argumentValues,
                    throwOnException: true));
        }
        finally
        {
            WriteBackTemporaryByRefArguments(temporaryByRefArguments, handles);
        }
        return newValue is null ? CilValue.Null() : CilValue.FromCorValue(newValue);
    }

    /// <summary>The static String.Ctor a string's constructor stands for, of the same parameters: the runtime makes a string
    /// only through one, and refuses to make one as an object.</summary>
    private static ResolvedRuntimeMethod StringMaker(ResolvedRuntimeMethod constructor)
    {
        Words refused = DebuggerWords.NoStringMaker(string.Join(", ", constructor.Signature.ParameterTypes));
        ResolvedRuntimeMethod maker;
        try
        {
            maker = EvaluationMetadataResolver.ResolveMethodOf(constructor.DeclaringType, "Ctor", [.. constructor.Signature.ParameterTypes]);
        }
        catch (MissingMethodException)
        {
            throw new ManagedDebugger.EvalException(refused);
        }
        return maker.IsStatic ? maker : throw new ManagedDebugger.EvalException(refused);
    }

    private static CilValue[] Pop(Stack<CilValue> stack, int count)
    {
        CilValue[] values = new CilValue[count];
        for (int i = count - 1; i >= 0; i--)
        {
            values[i] = stack.Pop();
        }
        return values;
    }

    /// <summary>call or callvirt: of one of the debugger's intrinsics, of a method the expression's compilation made (run
    /// here), of one the interpreter does itself, or of the program's, run in it.</summary>
    private async Task CallAsync(CilInstruction instruction, Stack<CilValue> stack, ResolvedCilType? constrainedType, Interpretation run)
    {
        EvaluationMetadataResolver resolver = run.Resolver;
        CompiledExpressionEvaluationContext context = run.Context;
        EvaluationHandleScope handles = run.Handles;
        if (resolver.TryResolveDebuggerIntrinsic(instruction.Token, out string? debuggerIntrinsic))
        {
            await DebuggerIntrinsicAsync(debuggerIntrinsic, stack, run);
            return;
        }
        ResolvedRuntimeMethod? typeMethod = resolver.TryResolveEvaluationMethod(instruction.Token, out _)
            || resolver.TryResolveArrayMethod(instruction.Token, out _, out _, out _) ? null : resolver.ResolveMethod(instruction.Token);
        if (typeMethod is { } named && resolver.GetRuntimeTypeName(named.DeclaringType) == "System.Type")
        {
            if (named.Name == "GetTypeFromHandle")
            {
                ResolvedCilType tokenType = stack.Pop().Value as ResolvedCilType
                    ?? throw new UnreachableException("GetTypeFromHandle requires a type token");
                stack.Push(CilValue.FromVirtual(new EvaluationTypeObject(tokenType)));
                return;
            }
            if (named.Name is "op_Equality" or "op_Inequality" && TopTypesAlike(stack, resolver) is bool same)
            {
                stack.Pop();
                stack.Pop();
                stack.Push(CilValue.FromPrimitive(same == (named.Name == "op_Equality")));
                return;
            }
        }
        await MakeTypesAsync(stack, run);
        if (resolver.TryResolveEvaluationMethod(instruction.Token, out ResolvedEvaluationMethod evaluationMethod))
        {
            CilValue[] methodArguments = Pop(stack, evaluationMethod.Signature.ParameterTypes.Length + (evaluationMethod.IsStatic ? 0 : 1));
            ICilLocation[] parameters = new ICilLocation[methodArguments.Length];
            for (int parameter = 0; parameter < parameters.Length; parameter++)
            {
                parameters[parameter] = new TemporaryLocation(await OwnAsync(methodArguments[parameter], context, handles));
            }
            CilValue methodResult = await InterpretAsync(
                run,
                run.Compiled.GetDecodedMethod(evaluationMethod.Handle),
                parameters,
                CreateTemporaryLocals(resolver, resolver.GetEvaluationMethodBody(evaluationMethod.Handle).LocalSignature));
            if (evaluationMethod.Signature.ReturnType != MetadataTypeNames.Of(PrimitiveTypeCode.Void))
            {
                stack.Push(methodResult);
            }
            return;
        }
        if (resolver.TryResolveArrayMethod(instruction.Token, out string accessor, out ResolvedCilType? arrayType, out _) && accessor is not ".ctor")
        {
            await ArrayAccessorAsync(accessor, arrayType.ArrayRank, stack, context, handles);
            return;
        }
        ResolvedRuntimeMethod method = typeMethod ?? resolver.ResolveMethod(instruction.Token);
        CilValue[] argumentValues = Pop(stack, method.Signature.ParameterTypes.Length);
        CilValue? receiverValue = method.IsStatic ? null : stack.Pop();

        if (argumentValues is [.., { Value: EvaluationFieldToken constants }])
        {
            await ConstantsAsync(method, argumentValues, constants, stack, run);
            return;
        }
        (bool Handled, CilValue? Result) intrinsic = await TryExecuteIntrinsicCallAsync(method, receiverValue, argumentValues, resolver, context, handles);
        if (intrinsic.Handled)
        {
            if (intrinsic.Result is not null)
            {
                stack.Push(intrinsic.Result);
            }
            return;
        }
        if (receiverValue?.Value is StringBuilder || receiverValue?.Location?.Read().Value is StringBuilder || argumentValues.Any(a => a.Value is StringBuilder))
        {
            throw new DebuggerException(DebuggerWords.InterpolationCallUnhandled($"{resolver.GetRuntimeTypeName(method.DeclaringType)}.{method.Name}"));
        }

        ICorDebugValue[] callArguments = new ICorDebugValue[method.Signature.ParameterTypes.Length + (method.IsStatic ? 0 : 1)];
        List<(ICilLocation Location, ICilLocation Lent)> temporaryByRefArguments = [];
        (ICilLocation Home, ICorDebugValue Box)? constrainedCopyBack = null;
        if (argumentValues.Index().Any(given => method.Signature.ParameterTypes[given.Index].EndsWith('&') && given.Item.Location is IDebuggeeLocation place && place.Read().Struct is null))
        {
            // Where a call stands is told by its numbers, so before the method may write one it is given a ref to, as an extension's this with no word for it.
            debugger.SettleLines();
        }
        for (int argument = 0; argument < argumentValues.Length; argument++)
        {
            callArguments[argument + (method.IsStatic ? 0 : 1)] = method.Signature.ParameterTypes[argument].EndsWith('&')
                ? await MaterializeByRefArgumentAsync(argumentValues[argument], resolver, context, handles, temporaryByRefArguments)
                : await MaterializeForCallAsync(argumentValues[argument], run.Compiled, resolver, run.Delegates, context, handles);
        }
        if (receiverValue is not null)
        {
            CilValue receiver = receiverValue;
            if (receiver.Location is not null)
            {
                receiver = receiver.Dereference();
            }

            if (receiverValue.Location is TemporaryLocation { Written: false, DeclaredType: { } declared } home && !IsReferenceType(declared))
            {
                // A struct's constructor or method called on a variable of the evaluation's own before it holds anything.
                receiver = await CreateDefaultValueAsync(declared, resolver, context, handles);
                home.Write(receiver);
            }
            if (receiver.IsNull)
            {
                throw ThrownAsInTheProgram(new NullReferenceException());
            }

            callArguments[0] = receiver.Value is EvaluationDelegate or EvaluationClosure
                ? await MaterializeForCallAsync(receiver, run.Compiled, resolver, run.Delegates, context, handles)
                : await MaterializeReceiverAsync(receiver, context, constrainedType, resolver, handles);
            // A constrained call on a struct runs on a boxed copy, whose changes go back where the struct lives.
            if (constrainedType is not null && receiverValue.Location is { } receiverHome
                && callArguments[0] != receiver.CorValue && callArguments[0].UnwrapDebugValue() is ICorDebugGenericValue)
            {
                constrainedCopyBack = (receiverHome, callArguments[0]);
            }
        }

        if (method.Signature.ReturnType.EndsWith('&'))
        {
            RefuseLentCopies(method, callArguments, resolver);
        }

        ICorDebugType[] declaringTypeArguments = DeclaringTypeArguments(method, method.IsStatic ? null : callArguments[0], resolver);
        ICorDebugType[] methodTypeArguments = method.MethodTypeArguments.IsDefaultOrEmpty
            ? []
            : method.MethodTypeArguments.Select(resolver.GetCorDebugType).ToArray();
        ICorDebugType[] typeArguments = [.. declaringTypeArguments, .. methodTypeArguments];
        ICorDebugEval eval = context.Thread.CreateEval();
        ICorDebugValue? callResult;
        try
        {
            callResult = handles.Track(await eval.CallParameterizedFunctionAsync(
                debugger.ProcessRuntimeEventsUntilEvalEvent,
                debugger.EvalStatus,
                method.Function,
                typeArguments.Length,
                typeArguments.Length == 0 ? null : typeArguments,
                callArguments.Length,
                callArguments,
                throwOnException: true));
        }
        finally
        {
            WriteBackTemporaryByRefArguments(temporaryByRefArguments, handles);
            SynchronizeEvaluationClosures(run.Closures.Select(CilValue.FromVirtual), handles);
            if (constrainedCopyBack is { } copy)
            {
                if (copy.Home is IDebuggeeLocation { Value: var home } && home.UnwrapDebugValue() is ICorDebugGenericValue was && copy.Box.UnwrapDebugValue() is ICorDebugGenericValue now
                    && !was.GetValueAsBytes().AsSpan().SequenceEqual(now.GetValueAsBytes()))
                {
                    debugger.SettleLines();
                }
                copy.Home.Write(CilValue.FromDebuggeeValue(copy.Box.UnwrapDebugValue()));
            }
        }
        if (callResult is not null && IsByRefLike(callResult))
        {
            RefuseLentCopies(method, callArguments, resolver);
        }
        if (method.Signature.ReturnType != MetadataTypeNames.Of(PrimitiveTypeCode.Void))
        {
            stack.Push(callResult is null
                ? CilValue.Null()
                : method.Signature.ReturnType.EndsWith('&') ? CilValue.FromLocation(new CorDebugLocation(callResult)) : CilValue.FromCorValue(callResult));
        }
    }

    /// <summary>The type arguments of the generic type declaring a called method: the receiver's own type's or base type's
    /// where that is the type, as the program's runtime made it, else (an interface the receiver implements, a static
    /// method's type) the type as the call names it, which is what the program's own call names.</summary>
    private ICorDebugType[] DeclaringTypeArguments(ResolvedRuntimeMethod method, ICorDebugValue? receiver, EvaluationMetadataResolver resolver)
    {
        if (resolver.GetRuntimeTypeGenericArity(method.DeclaringType) == 0)
        {
            return [];
        }
        if (receiver?.ExactType is { } receiverType)
        {
            mdTypeDef declaring = (mdTypeDef)MetadataTokens.GetToken(method.DeclaringType.Handle);
            for (ICorDebugType? at = receiverType; at is { Type: CorElementType.CLASS or CorElementType.VALUETYPE }; at = at.Base)
            {
                if (at.Class.Token == declaring && debugger.FindModule(at.Class.Module) == method.DeclaringType.Module)
                {
                    return at.TypeParameters;
                }
            }
        }
        return method.DeclaringType.TypeArguments.IsDefaultOrEmpty ? [] : [.. method.DeclaringType.TypeArguments.Select(resolver.GetCorDebugType)];
    }

    /// <summary>A call the expression compiler makes to the debugger itself: a variable the expression declares, its
    /// address or value, the exception the thread is stopped at, or a value a call returned.</summary>
    private async Task DebuggerIntrinsicAsync(string intrinsic, Stack<CilValue> stack, Interpretation run)
    {
        switch (intrinsic)
        {
            case "CreateVariable":
            {
                // The custom type's payload and its id, which the debugger's variables need not.
                stack.Pop();
                stack.Pop();
                string name = stack.Pop().Value as string ?? throw new UnreachableException("Synthetic variable name is unavailable");
                ResolvedCilType type = TypeNamed(stack.Pop()) ?? throw new UnreachableException("Synthetic variable type is unavailable");
                run.SyntheticVariables[name] = await CreateSyntheticVariableLocationAsync(type, run.Resolver, run.Context, run.Handles);
                debugger.Log($"Declared {name}, a {run.Resolver.GetAssemblyQualifiedTypeName(type)}");
                break;
            }
            case "GetVariableAddress":
                stack.Push(CilValue.FromLocation(SyntheticVariable(stack.Pop())));
                break;
            case "GetObjectByAlias":
            {
                // A marked object ($1) through a handle of the evaluation's own, which it lets go of; else its own variable.
                CilValue named = stack.Pop();
                stack.Push(named.Value is string label && label.StartsWith('$') && debugger.Marked(label) is { } marked
                    ? CilValue.FromCorValue(run.Handles.CreateOwnedHandle(marked))
                    : run.Handles.Root(SyntheticVariable(named).Read()));
                break;
            }
            case "GetException":
            {
                ICorDebugValue exception = debugger.GetCurrentException(run.Context.ThreadId)
                    ?? throw new DebuggerException(DebuggerWords.NoCurrentException);
                stack.Push(run.Handles.Root(CilValue.FromCorValue(exception)));
                break;
            }
            case "GetReturnValue":
            {
                int index = stack.Pop().AsInt32();
                (bool found, ICorDebugHandleValue? returned) = await debugger.ReturnedValueAsync(run.Context.ThreadId, index);
                if (!found)
                {
                    throw new DebuggerException(DebuggerWords.NoReturnedValue);
                }
                // As an object, as the compiler takes it: a value type's box, which the code it compiled unboxes.
                stack.Push(returned is null ? CilValue.Null() : CilValue.FromDebuggeeValue(returned));
                break;
            }
            default:
                throw new UnreachableException($"Debugger intrinsic '{intrinsic}' is not supported");
        }

        ICilLocation SyntheticVariable(CilValue nameValue)
        {
            string name = nameValue.Value as string ?? throw new UnreachableException("Synthetic variable name is unavailable");
            return run.SyntheticVariables.TryGetValue(name, out ICilLocation? location)
                ? location
                : throw new DebuggerException(DebuggerWords.SyntheticUnavailable(name));
        }
    }

    private static EvaluationFunctionPointer CreateRuntimeFunctionPointer(ResolvedRuntimeMethod method) =>
        new(MetadataTokens.GetToken(method.Handle), method);

    private static EvaluationClosure GetEvaluationClosure(CilValue value)
    {
        if (value.Location is not null)
        {
            value = value.Dereference();
        }

        return value.Value as EvaluationClosure ?? throw new UnreachableException("Generated evaluation field requires an evaluation object");
    }

    private static void SynchronizeEvaluationClosures(IEnumerable<CilValue> values, EvaluationHandleScope handles)
    {
        HashSet<EvaluationClosure> visited = new HashSet<EvaluationClosure>(ReferenceEqualityComparer.Instance);
        foreach (CilValue value in values)
        {
            SynchronizeEvaluationClosure(value, handles, visited);
        }
    }

    private static void SynchronizeEvaluationClosure(CilValue value, EvaluationHandleScope handles, HashSet<EvaluationClosure> visited)
    {
        if (value.Location is not null)
        {
            value = value.Dereference();
        }

        if (value.Value is EvaluationDelegate evaluationDelegate)
        {
            SynchronizeEvaluationClosure(evaluationDelegate.Target, handles, visited);
            return;
        }
        if (value.Value is not EvaluationClosure evaluationClosure ||
            evaluationClosure.MaterializedValue is null ||
            !visited.Add(evaluationClosure))
        {
            return;
        }

        ICorDebugObjectValue materializedObject = evaluationClosure.MaterializedValue.UnwrapDebugValueToObject();
        ICorDebugClass materializedClass = evaluationClosure.MaterializedValue.ExactType.Class;
        foreach ((FieldDefinitionHandle fieldHandle, ICilLocation? location) in evaluationClosure.Fields)
        {
            CilValue currentValue = location.Read();
            if (currentValue.Value is EvaluationClosure or EvaluationDelegate)
            {
                SynchronizeEvaluationClosure(currentValue, handles, visited);
                continue;
            }
            ICorDebugValue fieldValue = materializedObject.GetFieldValue(materializedClass, (mdFieldDef)MetadataTokens.GetToken(fieldHandle));
            CilValue synchronizedValue = handles.Root(CilValue.FromCorValue(fieldValue));
            location.Write(synchronizedValue);
            if (evaluationClosure.FieldBindings.TryGetValue(fieldHandle, out ICilLocation? binding))
            {
                binding.Write(synchronizedValue);
            }
        }
    }

    private static ICilLocation GetEvaluationStaticField(Dictionary<FieldDefinitionHandle, ICilLocation> fields, FieldDefinitionHandle handle)
    {
        if (!fields.TryGetValue(handle, out ICilLocation? field))
        {
            fields[handle] = field = new TemporaryLocation(CilValue.Null());
        }

        return field;
    }

    private async Task<ICorDebugValue> MaterializeAsync(
        CilValue value,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles,
        ResolvedCilType? expectedType = null,
        EvaluationMetadataResolver? resolver = null)
    {
        // A pointer is itself, whatever its pointed-at type reads as.
        if (value.CorValue is not null && (expectedType?.Primitive is null or PrimitiveTypeCode.String or PrimitiveTypeCode.Object
            || value.CorValue is ICorDebugReferenceValue { Type: CorElementType.PTR }))
        {
            return value.CorValue;
        }

        ICorDebugEval eval = context.Thread.CreateEval();
        CorElementType? expectedElementType = GetPrimitiveElementType(expectedType?.Primitive);
        if (value.Value is null && expectedElementType is { } primitiveElementType && value.CorValue?.UnwrapDebugValue() is ICorDebugGenericValue sourceGeneric)
        {
            ICorDebugGenericValue primitiveResult = await CreatePrimitiveAsync(eval, primitiveElementType, resolver, handles);
            byte[] sourceBytes = sourceGeneric.GetValueAsBytes();
            if (sourceBytes.Length != primitiveResult.Size && value.TryGetInt64(out long integer))
            {
                // An enum goes through its value, signed as its type is: an sbyte enum's -1 is never 255.
                sourceBytes = CilValueEncoding.GetBytesForSize(integer, primitiveResult.Size);
            }
            primitiveResult.SetValue(sourceBytes);
            return primitiveResult;
        }
        if (value.Value is null)
        {
            return eval.CreateValue(CorElementType.CLASS, null);
        }

        if (value.Value is string text)
        {
            return handles.Track(await eval.NewStringAsync(debugger.ProcessRuntimeEventsUntilEvalEvent, debugger.EvalStatus, text, throwOnException: true))!;
        }

        if (expectedType?.RuntimeType is { } runtimeType && resolver is not null)
        {
            ICorDebugValue typedResult = handles.Track(await eval.NewParameterizedObjectNoConstructorAsync(
                debugger.ProcessRuntimeEventsUntilEvalEvent,
                debugger.EvalStatus,
                runtimeType.Class,
                0,
                null,
                throwOnException: true)) ?? throw new DebuggerException(DebuggerWords.ResultNotMade);
            // What the new box holds is written: a write to the reference itself would replace it.
            new CorDebugLocation(typedResult.UnwrapDebugValue()).Write(value);
            return typedResult;
        }

        CorElementType elementType = expectedElementType ?? GetPrimitiveElementType(PrimitiveOf(value.Value))
            ?? throw new UnsupportedException(DebuggerWords.ValueNotMaterialized(value.Value.GetType().Name));
        ICorDebugGenericValue generic = await CreatePrimitiveAsync(eval, elementType, resolver, handles);
        object materializedValue = elementType == CorElementType.BOOLEAN ? value.IsTrue() : value.Value;
        generic.SetValue(CilValueEncoding.GetBytes(materializedValue, elementType));
        return generic;
    }

    /// <summary>A primitive value for the debugger to fill. ICorDebug makes a native integer only as a call's result, so one
    /// is what the program's own conversion from a 64-bit integer returns, as wide as the program's native integers.</summary>
    private async Task<ICorDebugGenericValue> CreatePrimitiveAsync(ICorDebugEval eval, CorElementType elementType, EvaluationMetadataResolver? resolver, EvaluationHandleScope handles)
    {
        if (elementType is not (CorElementType.I or CorElementType.U))
        {
            return (ICorDebugGenericValue)eval.CreateValue(elementType, null);
        }
        EvaluationMetadataResolver types = resolver ?? throw new UnsupportedException(DebuggerWords.CannotMakeHere(Words.Named(elementType)));
        ResolvedRuntimeMethod conversion = elementType is CorElementType.I
            ? types.ResolveRuntimeMethod("System", "IntPtr", "op_Explicit", MetadataTypeNames.Of(PrimitiveTypeCode.Int64))
            : types.ResolveRuntimeMethod("System", "UIntPtr", "op_Explicit", MetadataTypeNames.Of(PrimitiveTypeCode.UInt64));
        ICorDebugValue zero = eval.CreateValue(elementType is CorElementType.I ? CorElementType.I8 : CorElementType.U8, null);
        ICorDebugValue made = handles.Track(await eval.CallParameterizedFunctionAsync(
            debugger.ProcessRuntimeEventsUntilEvalEvent,
            debugger.EvalStatus,
            conversion.Function,
            0,
            null,
            1,
            [zero],
            throwOnException: true)) ?? throw new DebuggerException(DebuggerWords.ProgramMadeNoValue(Words.Named(elementType)));
        return made.UnwrapDebugValue() as ICorDebugGenericValue ?? throw new DebuggerException(DebuggerWords.ValueNotWritable(Words.Named(elementType)));
    }

    /// <summary>A primitive value type's element type, null for any other type.</summary>
    private static CorElementType? GetPrimitiveElementType(PrimitiveTypeCode? primitive) =>
        primitive is { } code && PrimitiveTypes.Of(code).IsPrimitiveValue ? MetadataTypeNames.ElementTypeOf(code) : null;

    private async ValueTask<ICorDebugValue> GetStaticFieldValue(ResolvedRuntimeField field, EvaluationMetadataResolver resolver, CompiledExpressionEvaluationContext context)
    {
        ICorDebugType type = resolver.GetCorDebugType(field.DeclaringType);
        return await debugger.GetStaticFieldValueAsync(type, field.Token, context.ThreadId, context.StackDepth);
    }

    /// <summary>An object of a class with its type arguments made in the program with no constructor run, held for the
    /// evaluation; the words why where the program makes none.</summary>
    private async Task<ICorDebugValue> UnconstructedAsync(ICorDebugThread thread, EvaluationHandleScope handles, ICorDebugClass type, ICorDebugType[] typeArguments,
        Words notMade) =>
        handles.Track(await thread.CreateEval().NewParameterizedObjectNoConstructorAsync(
            debugger.ProcessRuntimeEventsUntilEvalEvent,
            debugger.EvalStatus,
            type,
            typeArguments.Length,
            typeArguments.Length == 0 ? null : typeArguments,
            throwOnException: true))
            ?? throw new DebuggerException(notMade);

    private async Task<CilValue> CreateDefaultValueAsync(ResolvedCilType type, EvaluationMetadataResolver resolver, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles)
    {
        if (GetPrimitiveElementType(type.Primitive) is { } primitiveType)
        {
            return primitiveType switch
            {
                CorElementType.R4 => CilValue.FromPrimitive(0f),
                CorElementType.R8 => CilValue.FromPrimitive(0d),
                CorElementType.I8 => CilValue.FromPrimitive(0L),
                CorElementType.U8 => CilValue.FromPrimitive(0UL),
                CorElementType.I when CilValue.PointerSize == 8 => CilValue.FromPrimitive(0L),
                CorElementType.U when CilValue.PointerSize == 8 => CilValue.FromPrimitive(0UL),
                _ => CilValue.FromPrimitive(0)
            };
        }
        if (IsReferenceType(type))
        {
            return CilValue.Null();
        }
        if (type.IsPointer)
        {
            return CilValue.PointerSize == 8 ? CilValue.FromPrimitive(0UL) : CilValue.FromPrimitive(0U);
        }
        ResolvedRuntimeType runtimeType = type.RuntimeType ?? throw new UnsupportedException(DebuggerWords.InitializingUnsupported);
        ICorDebugType[] typeArguments = runtimeType.TypeArguments.IsDefaultOrEmpty
            ? []
            : runtimeType.TypeArguments.Select(resolver.GetCorDebugType).ToArray();
        ICorDebugValue value = await UnconstructedAsync(context.Thread, handles, runtimeType.Class, typeArguments, DebuggerWords.DefaultValueNotMade);
        return CilValue.InBox(value);
    }

    private static bool IsReferenceType(ResolvedCilType type)
    {
        if (type.Primitive is PrimitiveTypeCode.String or PrimitiveTypeCode.Object)
        {
            return true;
        }

        if (type.ElementType is not null)
        {
            return !type.IsPointer;
        }

        return type.RuntimeType is { } runtimeType && !EvaluationMetadataResolver.IsValueType(runtimeType);
    }

    private async Task<ICilLocation> CreateSyntheticVariableLocationAsync(ResolvedCilType type, EvaluationMetadataResolver resolver, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles)
    {
        ICorDebugValue arrayReference = await CreateArrayAsync(type, resolver.GetCorDebugType(type), 1, resolver, context, handles)
            ?? throw new DebuggerException(DebuggerWords.SyntheticStorageNotMade);
        if (arrayReference.UnwrapDebugValue() is not ICorDebugArrayValue)
        {
            throw new DebuggerException(DebuggerWords.SyntheticStorageNotMade);
        }

        return new SyntheticVariableLocation(arrayReference);
    }

    private async Task<ICorDebugValue?> CreateArrayAsync(
        ResolvedCilType elementCilType,
        ICorDebugType elementType,
        uint length,
        EvaluationMetadataResolver resolver,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles)
    {
        ICorDebugEval eval = context.Thread.CreateEval();
        if (IsEvalAllocatableArrayElementType(elementType))
        {
            return handles.Track(await eval.NewParameterizedArrayAsync(debugger.ProcessRuntimeEventsUntilEvalEvent, debugger.EvalStatus, elementType, length, throwOnException: true));
        }

        // NewArray makes only primitive and reference arrays; others come from Array.CreateInstance.
        ICorDebugValue arrayType = await GetSystemTypeAsync(elementCilType, resolver, context, handles) ?? throw new DebuggerException(DebuggerWords.ArrayElementTypeUnresolved);
        ResolvedRuntimeMethod createInstance = resolver.ResolveRuntimeMethod("System", "Array", "CreateInstance", "System.Type", MetadataTypeNames.Of(PrimitiveTypeCode.Int32));
        ICorDebugValue lengthValue = await MaterializeAsync(CilValue.FromPrimitive(checked((int)length)), context, handles);
        return handles.Track(await eval.CallParameterizedFunctionAsync(
            debugger.ProcessRuntimeEventsUntilEvalEvent,
            debugger.EvalStatus,
            createInstance.Function,
            0,
            null,
            2,
            [arrayType, lengthValue],
            throwOnException: true));
    }

    /// <summary>A multi-dimensional array's constructor, of each dimension's length or of its lower bound and length, run as
    /// newobj runs it: the array made in the program by Array.CreateInstance, a negative length throwing as it would there.</summary>
    private async Task<CilValue> NewArrayAsync(ResolvedCilType arrayType, CilValue[] arguments, Interpretation run)
    {
        int rank = arrayType.ArrayRank;
        bool bounded = arguments.Length == 2 * rank;
        if (!bounded && arguments.Length != rank)
        {
            throw new UnsupportedException(DebuggerWords.ArrayConstructorUnsupported(arguments.Length, rank));
        }
        int[] lowerBounds = new int[rank];
        int[] lengths = new int[rank];
        for (int dimension = 0; dimension < rank; dimension++)
        {
            lowerBounds[dimension] = bounded ? arguments[2 * dimension].AsInt32() : 0;
            lengths[dimension] = arguments[bounded ? 2 * dimension + 1 : dimension].AsInt32() is >= 0 and int length ? length : throw new OverflowException();
        }
        EvaluationMetadataResolver resolver = run.Resolver;
        ICorDebugValue elementType = await GetSystemTypeAsync(arrayType.ElementType!, resolver, run.Context, run.Handles)
            ?? throw new DebuggerException(DebuggerWords.ArrayElementTypeUnresolved);
        string integer = MetadataTypeNames.Of(PrimitiveTypeCode.Int32);
        string integers = integer + "[]";
        List<string> parameters = ["System.Type"];
        List<ICorDebugValue> createArguments = [elementType];
        // Each array of integers is a call in the program: bounds from zero need none, and two or three lengths none either.
        if (rank == 1 || lowerBounds.Any(bound => bound != 0))
        {
            parameters.AddRange([integers, integers]);
            createArguments.AddRange([await IntegersAsync(lengths, run), await IntegersAsync(lowerBounds, run)]);
        }
        else if (rank is 2 or 3)
        {
            foreach (int length in lengths)
            {
                parameters.Add(integer);
                createArguments.Add(await MaterializeAsync(CilValue.FromPrimitive(length), run.Context, run.Handles));
            }
        }
        else
        {
            parameters.Add(integers);
            createArguments.Add(await IntegersAsync(lengths, run));
        }
        ResolvedRuntimeMethod createInstance = resolver.ResolveRuntimeMethod("System", "Array", "CreateInstance", [.. parameters]);
        ICorDebugValue? array = run.Handles.Track(await run.Context.Thread.CreateEval().CallParameterizedFunctionAsync(
            debugger.ProcessRuntimeEventsUntilEvalEvent,
            debugger.EvalStatus,
            createInstance.Function,
            0,
            null,
            createArguments.Count,
            [.. createArguments],
            throwOnException: true));
        return array is null ? CilValue.Null() : CilValue.FromCorValue(array);
    }

    /// <summary>An int array of the program's holding the values given, for a call that takes one.</summary>
    private async Task<ICorDebugValue> IntegersAsync(int[] values, Interpretation run)
    {
        ResolvedCilType int32 = new ResolvedCilType(PrimitiveTypeCode.Int32, null);
        ICorDebugValue array = await CreateArrayAsync(int32, run.Resolver.GetCorDebugType(int32), (uint)values.Length, run.Resolver, run.Context, run.Handles)
            ?? throw new DebuggerException(DebuggerWords.NoArrayForIntegers);
        ICorDebugArrayValue elements = (ICorDebugArrayValue)array.UnwrapDebugValue();
        for (int position = 0; position < values.Length; position++)
        {
            new CorDebugLocation(elements.GetElementAtPosition(position)).Write(CilValue.FromPrimitive(values[position]));
        }
        return array;
    }

    private bool IsEvalAllocatableArrayElementType(ICorDebugType elementType)
    {
        if (elementType.Type is not CorElementType.VALUETYPE)
        {
            return true;
        }

        // A token names a type only within its module: a struct of the user's can share a primitive's token.
        ICorDebugClass elementClass = elementType.Class;
        return primitiveTypes.CorElementToValueClassMap.Values.Any(valueClass => valueClass.Token == elementClass.Token
            && valueClass.Module.BaseAddress == elementClass.Module.BaseAddress);
    }

    /// <summary>Whether unbox and unbox.any take a box apart as <paramref name="targetType"/>, as the runtime does: a
    /// primitive or an enum from a box of either whose underlying type is the same (an int's box as an int-based enum, an
    /// enum's as its int), any other struct from a box of that very type.</summary>
    private static bool IsUnboxCompatible(ICorDebugValue boxedObject, ResolvedCilType targetType, EvaluationMetadataResolver resolver)
    {
        ICorDebugValue unwrapped = boxedObject.UnwrapDebugValue();
        if (resolver.StoredAs(targetType) is { } storedAs)
        {
            CorElementType? expectedElementType = GetPrimitiveElementType(storedAs);
            return expectedElementType is not null && CilValue.StoredAs(unwrapped) == expectedElementType;
        }
        if (targetType.RuntimeType is { } runtimeType)
        {
            ICorDebugType exactType = boxedObject.ExactType;
            if (exactType.Type is not (CorElementType.VALUETYPE or CorElementType.CLASS))
            {
                return false;
            }

            // The same definition, and, for a generic one, the same arguments: a Pair<int> is no Pair<string>.
            return exactType.Class.Token == runtimeType.Class.Token
                && exactType.Class.Module.BaseAddress == runtimeType.Class.Module.BaseAddress
                && (runtimeType.TypeArguments.IsDefaultOrEmpty
                    || exactType.TypeParameters.Select(ManagedDebugger.GetCorDebugTypeFriendlyName)
                        .SequenceEqual(runtimeType.TypeArguments.Select(a => ManagedDebugger.GetCorDebugTypeFriendlyName(resolver.GetCorDebugType(a)))));
        }
        return false;
    }

    private async Task<bool> IsInstanceOfTypeAsync(CilValue value, ResolvedCilType targetType, EvaluationMetadataResolver resolver, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles)
    {
        ICorDebugValue typeValue = await GetSystemTypeAsync(targetType, resolver, context, handles)
            ?? throw new DebuggerException(DebuggerWords.TargetTypeUnresolved);
        ResolvedRuntimeMethod method = resolver.ResolveRuntimeMethod("System", "Type", "IsInstanceOfType", MetadataTypeNames.Of(PrimitiveTypeCode.Object));
        ICorDebugValue sourceValue = value.CorValue ?? throw new UnsupportedException(DebuggerWords.TypeCheckNeedsValue);
        ICorDebugEval eval = context.Thread.CreateEval();
        ICorDebugValue? result = handles.Track(await eval.CallParameterizedFunctionAsync(
            debugger.ProcessRuntimeEventsUntilEvalEvent,
            debugger.EvalStatus,
            method.Function,
            0,
            null,
            2,
            [typeValue, sourceValue],
            throwOnException: true));
        return result is not null && CilValue.FromCorValue(result).IsTrue();
    }

    /// <summary>The type a typeof's value names, made in the program or not yet; null for any other value.</summary>
    private static ResolvedCilType? TypeNamed(CilValue value) => value.Value switch
    {
        EvaluationTypeObject unmade => unmade.Type,
        ResolvedCilType made when value.CorValue is not null => made,
        _ => null,
    };

    /// <summary>Whether the two values on top of the stack, both typeof's, are one type, as == between them answers in
    /// the program, each type one System.Type there; null where either is no typeof or their types cannot be told apart
    /// here.</summary>
    private static bool? TopTypesAlike(Stack<CilValue> stack, EvaluationMetadataResolver resolver) =>
        stack.Count >= 2 && TypeNamed(stack.ElementAt(1)) is { } left && TypeNamed(stack.Peek()) is { } right ? resolver.SameType(left, right) : null;

    /// <summary>Makes in the program each typeof the stack holds not yet made, before an instruction that reads it.</summary>
    private async Task MakeTypesAsync(Stack<CilValue> stack, Interpretation run)
    {
        if (!stack.Any(value => value.Value is EvaluationTypeObject))
        {
            return;
        }
        CilValue[] held = [.. stack];
        stack.Clear();
        for (int below = held.Length - 1; below >= 0; below--)
        {
            stack.Push(await MadeAsync(held[below], run));
        }
    }

    /// <summary>A typeof's value made in the program (once, however often it is read), or any other value as it is.</summary>
    private async Task<CilValue> MadeAsync(CilValue value, Interpretation run)
    {
        if (value.Value is not EvaluationTypeObject unmade)
        {
            return value;
        }
        if (unmade.Made is null)
        {
            ICorDebugValue? typeValue = await GetSystemTypeAsync(unmade.Type, run.Resolver, run.Context, run.Handles);
            // A typeof may be the expression's answer, which a weak handle kept for the session would not hold.
            typeValue = typeValue is ICorDebugHandleValue held && debugger.SystemTypes.Holds(held) ? run.Handles.CreateOwnedHandle(held) : typeValue;
            unmade.Made = typeValue is null ? CilValue.Null() : CilValue.FromTypeToken(unmade.Type, typeValue);
        }
        return unmade.Made;
    }

    /// <summary>The program's System.Type for <paramref name="type"/>: made there by its name (two calls in the program) the
    /// first time in the session, then the one kept (<see cref="SystemTypes"/>), which is held weakly, so a caller whose
    /// value may outlive the expression roots it.</summary>
    private async Task<ICorDebugValue?> GetSystemTypeAsync(ResolvedCilType type, EvaluationMetadataResolver resolver, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles)
    {
        ICorDebugType? exact = ExactType(type, resolver);
        if (exact is not null && debugger.SystemTypes.Find(exact) is { } kept)
        {
            return kept;
        }
        ResolvedRuntimeMethod getType = resolver.ResolveRuntimeMethod("System", "Type", "GetType", MetadataTypeNames.Of(PrimitiveTypeCode.String));
        ICorDebugEval eval = context.Thread.CreateEval();
        ICorDebugValue typeName = handles.Track(await eval.NewStringAsync(
            debugger.ProcessRuntimeEventsUntilEvalEvent,
            debugger.EvalStatus,
            resolver.GetAssemblyQualifiedTypeName(type),
            throwOnException: true))!;
        ICorDebugValue? made = handles.Track(await eval.CallParameterizedFunctionAsync(
            debugger.ProcessRuntimeEventsUntilEvalEvent,
            debugger.EvalStatus,
            getType.Function,
            0,
            null,
            1,
            [typeName],
            throwOnException: true));
        // Kept by the type as the runtime knows it once made: one the program had not loaded had no identity before.
        if (made is not null && ExactType(type, resolver) is { } loaded)
        {
            debugger.SystemTypes.Keep(loaded, made);
        }
        return made;
    }

    /// <summary>The runtime's own type for <paramref name="type"/>, or null for one it has none of (an open generic).</summary>
    private static ICorDebugType? ExactType(ResolvedCilType type, EvaluationMetadataResolver resolver)
    {
        try
        {
            return resolver.GetCorDebugType(type);
        }
        catch (Exception error) when (error is NotSupportedException or InvalidOperationException || Failures.OfRuntime(error))
        {
            return null;
        }
    }

    /// <summary>The array an instruction reads, writes or measures; a null one throws the NullReferenceException the
    /// program's would.</summary>
    private static ICorDebugArrayValue GetArrayValue(CilValue value) =>
        value.IsNull
            ? throw ThrownAsInTheProgram(new NullReferenceException())
            : value.CorValue?.UnwrapDebugValue() as ICorDebugArrayValue ?? throw new UnreachableException("The CIL value is not an array");

    /// <summary>A multi-dimensional array's Get, Set or Address, on the element its indices name, as ldelem, stelem and
    /// ldelema are on a vector's; an index outside its dimension throws as the program would.</summary>
    private async Task ArrayAccessorAsync(string accessor, int rank, Stack<CilValue> stack, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles)
    {
        CilValue? stored = accessor == "Set" ? stack.Pop() : null;
        CilValue[] indices = Pop(stack, rank);
        ICorDebugArrayValue array = GetArrayValue(stack.Pop());
        uint[] dimensions = array.GetDimensions(rank);
        uint[] lowest = array.HasBaseIndicies() ? array.GetBaseIndicies(rank) : new uint[rank];
        uint[] at = new uint[rank];
        for (int dimension = 0; dimension < rank; dimension++)
        {
            long index = indices[dimension].AsInt32();
            if (index < (int)lowest[dimension] || index - (int)lowest[dimension] >= dimensions[dimension])
            {
                throw ThrownAsInTheProgram(new IndexOutOfRangeException());
            }
            at[dimension] = unchecked((uint)index);
        }
        CorDebugLocation element = new(array.GetElement(rank, at));
        switch (accessor)
        {
            case "Get":
                stack.Push(handles.Root(element.Read()));
                break;
            case "Address":
                stack.Push(CilValue.FromLocation(element));
                break;
            default:
                element.Write(await MaterializeForStoreAsync(stored!, context, handles));
                break;
        }
    }

    /// <summary>The object or struct whose field ldfld, ldflda or stfld reaches; a null reference throws the
    /// NullReferenceException the program's would.</summary>
    private static ICorDebugObjectValue GetFieldReceiver(CilValue receiver)
    {
        CilValue held = receiver.Location is null or IDebuggeeLocation ? receiver : receiver.Location.Read();
        ICorDebugValue? corValue = held.CorValue ?? (receiver.Location as IDebuggeeLocation)?.Value;
        if (corValue is null ? held.IsNull : corValue is ICorDebugReferenceValue { IsNull: true })
        {
            throw ThrownAsInTheProgram(new NullReferenceException());
        }
        return corValue?.UnwrapDebugValueToObject() ?? throw new DebuggerException(DebuggerWords.FieldReceiverNotObject);
    }

    private async Task<CilValue> BoxAsync(CilValue value, ICorDebugType targetType, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles)
    {
        if (value.Location is not null)
        {
            value = value.Dereference();
        }

        byte[] sourceBytes = value.CorValue?.UnwrapDebugValue() is ICorDebugGenericValue sourceGeneric
            ? sourceGeneric.GetValueAsBytes()
            : value.Value is { } primitive
                ? CilValueEncoding.GetBytes(primitive, GetPrimitiveElementType(primitive))
                : throw new UnreachableException("Cannot box a null value");
        ICorDebugType[] typeArguments = targetType.TypeParameters;
        ICorDebugValue boxed = await UnconstructedAsync(context.Thread, handles, targetType.Class, typeArguments, DebuggerWords.ValueNotBoxed);
        ((ICorDebugGenericValue)boxed.UnwrapDebugValue()).SetValue(sourceBytes);
        return CilValue.FromCorValue(boxed);
    }

    private async Task<ICorDebugValue> MaterializeForCallAsync(CilValue value, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles)
    {
        if (value.Location is not null)
        {
            value = value.Dereference();
        }

        if (value.CorValue is not null)
        {
            return value.CorValue;
        }

        return await MaterializeAsync(value, context, handles);
    }

    private async Task<ICorDebugValue> MaterializeForCallAsync(
        CilValue value,
        CompiledEvaluationMethod compiled,
        EvaluationMetadataResolver resolver,
        DebuggeeDelegateAssemblyLoader delegateAssemblyLoader,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles)
    {
        if (value.Location is not null)
        {
            value = value.Dereference();
        }

        return value.Value switch
        {
            EvaluationDelegate => await MaterializeDelegateAsync(value, compiled, resolver, delegateAssemblyLoader, context, handles),
            EvaluationClosure evaluationClosure => await MaterializeEvaluationClosureAsync(evaluationClosure, compiled, resolver, delegateAssemblyLoader, context, handles),
            _ => await MaterializeForCallAsync(value, context, handles)
        };
    }

    private async Task<ICorDebugValue> MaterializeDelegateAsync(
        CilValue value,
        CompiledEvaluationMethod compiled,
        EvaluationMetadataResolver resolver,
        DebuggeeDelegateAssemblyLoader delegateAssemblyLoader,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles)
    {
        EvaluationDelegate delegateValue = value.Value as EvaluationDelegate ?? throw new UnreachableException("CIL value is not an evaluation delegate");
        return await delegateAssemblyLoader.MadeAsync(() => MakeDelegateAsync(delegateValue, compiled, resolver, delegateAssemblyLoader, context, handles));
    }

    private async Task<ICorDebugValue> MakeDelegateAsync(
        EvaluationDelegate delegateValue,
        CompiledEvaluationMethod compiled,
        EvaluationMetadataResolver resolver,
        DebuggeeDelegateAssemblyLoader delegateAssemblyLoader,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles)
    {
        DelegateMaterializerAssembly materializer = delegateAssemblyLoader.Materializer;
        int delegateAssemblySessionId = 0;
        Guid methodModuleVersionId;
        if (delegateValue.Function.RuntimeMethod is { } runtimeMethod)
        {
            methodModuleVersionId = runtimeMethod.DeclaringType.Module.MetadataReader.Mvid;
        }
        else
        {
            methodModuleVersionId = compiled.ModuleVersionId;
            delegateAssemblySessionId = await delegateAssemblyLoader.GetSessionIdAsync();
        }

        ICorDebugValue target = delegateValue.Target.IsNull
            ? await MaterializeAsync(CilValue.Null(), context, handles)
            : await MaterializeForCallAsync(delegateValue.Target, compiled, resolver, delegateAssemblyLoader, context, handles);
        ICorDebugFunction factory = await delegateAssemblyLoader.GetMaterializerFunctionAsync(materializer.MethodName);
        ICorDebugValue sessionIdArgument = await MaterializeAsync(CilValue.FromPrimitive(delegateAssemblySessionId), context, handles);
        ICorDebugValue methodModule = await MaterializeAsync(CilValue.FromPrimitive(methodModuleVersionId.ToString("D")), context, handles);
        ICorDebugValue methodToken = await MaterializeAsync(CilValue.FromPrimitive(delegateValue.Function.MethodToken), context, handles);
        string delegateTypeName = resolver.GetAssemblyQualifiedTypeName(new ResolvedCilType(null, delegateValue.DelegateType));
        ICorDebugValue delegateType = await MaterializeAsync(CilValue.FromPrimitive(delegateTypeName), context, handles);
        ICorDebugValue contextModule = await MaterializeAsync(CilValue.FromPrimitive(resolver.CurrentFrameModuleVersionId.ToString("D")), context, handles);
        ICorDebugValue result = await context.Thread.CreateEval().CallParameterizedFunctionAsync(
            debugger.ProcessRuntimeEventsUntilEvalEvent,
            debugger.EvalStatus,
            factory,
            0,
            null,
            6,
            [sessionIdArgument, methodModule, methodToken, delegateType, contextModule, target],
            throwOnException: true) ?? throw new DebuggerException(DebuggerWords.DelegateNotMade);
        return handles.Root(CilValue.FromCorValue(result)).CorValue!;
    }

    private async Task<ICorDebugValue> MaterializeEvaluationClosureAsync(
        EvaluationClosure evaluationClosure,
        CompiledEvaluationMethod compiled,
        EvaluationMetadataResolver resolver,
        DebuggeeDelegateAssemblyLoader delegateAssemblyLoader,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles)
    {
        return evaluationClosure.MaterializedValue
            ?? await delegateAssemblyLoader.MadeAsync(() => MakeEvaluationClosureAsync(evaluationClosure, compiled, resolver, delegateAssemblyLoader, context, handles));
    }

    private async Task<ICorDebugValue> MakeEvaluationClosureAsync(
        EvaluationClosure evaluationClosure,
        CompiledEvaluationMethod compiled,
        EvaluationMetadataResolver resolver,
        DebuggeeDelegateAssemblyLoader delegateAssemblyLoader,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles)
    {
        int delegateAssemblySessionId = await delegateAssemblyLoader.GetSessionIdAsync();
        ICorDebugFunction createObject = await delegateAssemblyLoader.GetMaterializerFunctionAsync("CreateObject");
        ICorDebugValue sessionIdArgument = await MaterializeAsync(CilValue.FromPrimitive(delegateAssemblySessionId), context, handles);
        ICorDebugValue constructorToken = await MaterializeAsync(CilValue.FromPrimitive(MetadataTokens.GetToken(evaluationClosure.Constructor)), context, handles);
        ICorDebugValue created = await context.Thread.CreateEval().CallParameterizedFunctionAsync(
            debugger.ProcessRuntimeEventsUntilEvalEvent,
            debugger.EvalStatus,
            createObject,
            0,
            null,
            2,
            [sessionIdArgument, constructorToken],
            throwOnException: true) ?? throw new DebuggerException(DebuggerWords.ClosureNotMade);
        ICorDebugValue value = handles.Root(CilValue.FromCorValue(created)).CorValue!;
        evaluationClosure.MaterializedValue = value;
        ICorDebugFunction setField = await delegateAssemblyLoader.GetMaterializerFunctionAsync("SetField");
        foreach ((FieldDefinitionHandle fieldHandle, ICilLocation? location) in evaluationClosure.Fields)
        {
            CilValue fieldValue = location.Read();
            if (fieldValue.Location is not null)
            {
                fieldValue = fieldValue.Dereference();
            }

            ICorDebugValue materializedField = await MaterializeForCallAsync(fieldValue, compiled, resolver, delegateAssemblyLoader, context, handles);
            if (materializedField.UnwrapDebugValue() is ICorDebugGenericValue
                {
                    Type: not (CorElementType.CLASS or CorElementType.OBJECT or CorElementType.STRING or CorElementType.SZARRAY or CorElementType.ARRAY)
                })
            {
                materializedField = (await BoxAsync(CilValue.FromCorValue(materializedField), resolver.GetCorDebugType(resolver.ResolveEvaluationFieldType(fieldHandle)), context, handles)).CorValue!;
            }
            ICorDebugValue fieldToken = await MaterializeAsync(CilValue.FromPrimitive(MetadataTokens.GetToken(fieldHandle)), context, handles);
            await context.Thread.CreateEval().CallParameterizedFunctionAsync(
                debugger.ProcessRuntimeEventsUntilEvalEvent,
                debugger.EvalStatus,
                setField,
                0,
                null,
                4,
                [sessionIdArgument, fieldToken, value, materializedField],
                throwOnException: true);
        }
        return value;
    }

    /// <summary>
    /// Normalizes a value before it is written into a debuggee location. Host values that have no debuggee
    /// representation yet (e.g. strings produced by <c>ldstr</c>) must be materialized into the debuggee first,
    /// because <see cref="CorDebugLocation.Write"/> can only persist values backed by an ICorDebugValue.
    /// </summary>
    private async Task<CilValue> MaterializeForStoreAsync(CilValue value, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles)
    {
        if (value.Location is not null)
        {
            value = value.Dereference();
        }

        if (value.CorValue is not null || value.IsNull)
        {
            return value;
        }

        if (value.Value is string text)
        {
            ICorDebugEval eval = context.Thread.CreateEval();
            ICorDebugValue? materialized = handles.Track(await eval.NewStringAsync(
                debugger.ProcessRuntimeEventsUntilEvalEvent,
                debugger.EvalStatus,
                text,
                throwOnException: true));
            return CilValue.FromDebuggeeValue(materialized ?? throw new DebuggerException(DebuggerWords.StringNotMade(text)));
        }
        return value;
    }

    /// <summary>stloc, starg, stobj and cpobj: into a variable of the evaluation's own, a struct as a copy of its own.</summary>
    private async Task StoreAsync(ICilLocation location, CilValue value, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles)
    {
        CilValue stored = await MaterializeForStoreAsync(value, context, handles);
        location.Write(location is TemporaryLocation ? await OwnAsync(stored, context, handles) : stored);
    }

    /// <summary>A value as a variable or argument of the evaluation's own holds it: a struct copied into a box of the
    /// evaluation's, so a call or a field's store through that variable changes the copy, never the program's variable,
    /// field or element the struct was read from.</summary>
    private async Task<CilValue> OwnAsync(CilValue value, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles) =>
        value.Struct is { } read ? CilValue.InBox((await BoxAsync(value, read.ExactType, context, handles)).CorValue!) : value;

    private async Task<ICorDebugValue> MaterializeByRefArgumentAsync(
        CilValue value,
        EvaluationMetadataResolver resolver,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles,
        List<(ICilLocation Location, ICilLocation Lent)> temporaryArguments)
    {
        if (value.Location is IDebuggeeLocation location)
        {
            return location.Value;
        }

        if (value.Location is SyntheticVariableLocation synthetic)
        {
            return synthetic.StorageValue;
        }

        if (value.Location is null)
        {
            throw new UnreachableException("A by-reference argument requires a managed location");
        }

        ResolvedCilType? declared = (value.Location as TemporaryLocation)?.DeclaredType;
        if (value.Location is TemporaryLocation { Written: false } && declared is not null)
        {
            value.Location.Write(await CreateDefaultValueAsync(declared, resolver, context, handles));
        }
        CilValue held = value.Location.Read();
        if (held.Struct is not null)
        {
            // The evaluation's box, changed by the call where it is.
            return await MaterializeForCallAsync(held, context, handles);
        }
        if ((declared ?? PrimitiveCilType(held.Value)) is { } type)
        {
            // Lent from an array of one, whose element the runtime writes the call's change back to.
            SyntheticVariableLocation home = new(await CreateArrayAsync(type, resolver.GetCorDebugType(type), 1, resolver, context, handles)
                ?? throw new DebuggerException(DebuggerWords.NoArrayForByRef));
            home.Write(await MaterializeForStoreAsync(held, context, handles));
            temporaryArguments.Add((value.Location, home));
            return home.StorageValue;
        }
        ICorDebugValue materialized = await MaterializeForCallAsync(held, context, handles);
        temporaryArguments.Add((value.Location, new CorDebugLocation(materialized)));
        return materialized;
    }

    /// <summary>An array of the evaluation's own, filled and pinned until the evaluation ends: a home for values a span keeps
    /// a reference to, which no collection moves while the evaluation reads through the span.</summary>
    private async Task<CilValue> PinnedArrayAsync(ResolvedCilType elementType, int length, Action<ICorDebugArrayValue> fill, Interpretation run)
    {
        ICorDebugValue array = await CreateArrayAsync(elementType, run.Resolver.GetCorDebugType(elementType), checked((uint)length), run.Resolver, run.Context, run.Handles)
            ?? throw new DebuggerException(DebuggerWords.NoArrayForSpan);
        ICorDebugValue held = array.UnwrapDebugValue();
        fill((ICorDebugArrayValue)held);
        run.Handles.Track(((ICorDebugHeapValue2)held).CreateHandle(CorDebugHandleType.HANDLE_PINNED));
        return CilValue.FromCorValue(array);
    }

    /// <summary>RuntimeHelpers' InitializeArray and CreateSpan over constants the expression's compilation laid out in its own
    /// image, which the program never loads: the array's elements written from them, or a span over a pinned array of them.</summary>
    private async Task ConstantsAsync(ResolvedRuntimeMethod method, CilValue[] arguments, EvaluationFieldToken constants, Stack<CilValue> stack, Interpretation run)
    {
        EvaluationMetadataResolver resolver = run.Resolver;
        string name = $"{resolver.GetRuntimeTypeName(method.DeclaringType)}.{method.Name}";
        byte[] data = resolver.GetEvaluationFieldData(constants.Field);
        switch (name)
        {
            case "System.Runtime.CompilerServices.RuntimeHelpers.InitializeArray" when arguments.Length == 2:
                Fill(GetArrayValue(arguments[0]), data);
                break;
            case "System.Runtime.CompilerServices.RuntimeHelpers.CreateSpan" when method.MethodTypeArguments is [var element]
                && EvaluationMetadataResolver.SizeOf(element) is > 0 and var size && data.Length % size == 0:
            {
                CilValue array = await PinnedArrayAsync(element, data.Length / size, made => Fill(made, data), run);
                ResolvedRuntimeMethod constructor = resolver.ResolveRuntimeMethod("System", "ReadOnlySpan`1", ".ctor", "!0[]");
                ICorDebugType[] typeArguments = [resolver.GetCorDebugType(element)];
                ICorDebugValue? span = run.Handles.Track(await run.Context.Thread.CreateEval().NewParameterizedObjectAsync(
                    debugger.ProcessRuntimeEventsUntilEvalEvent,
                    debugger.EvalStatus,
                    constructor.Function,
                    typeArguments.Length,
                    typeArguments,
                    1,
                    [array.CorValue!],
                    throwOnException: true));
                stack.Push(span is null ? CilValue.Null() : CilValue.FromCorValue(span));
                break;
            }
            default:
                throw new UnsupportedException(DebuggerWords.ConstantsUnsupported(name));
        }
    }

    /// <summary>An array's elements written from their values' bytes laid out one after another, as the runtime holds them.</summary>
    private static void Fill(ICorDebugArrayValue array, byte[] data)
    {
        int offset = 0;
        for (int position = 0; position < array.Count; position++)
        {
            ICorDebugGenericValue element = array.GetElementAtPosition(position) as ICorDebugGenericValue
                ?? throw new UnreachableException("The array's elements are not values constants can fill");
            int size = element.Size;
            if (offset + size > data.Length)
            {
                throw new UnreachableException($"The expression's constants fill {Numbers.Said(data.Length)} bytes, fewer than the array's {Numbers.Said(array.Count)} elements hold");
            }
            element.SetValue(data.AsSpan(offset, size));
            offset += size;
        }
    }

    /// <summary>Refuses a call that may keep a reference to a by-ref argument the runtime lends it as a copy of its own,
    /// gone once the call returns (a primitive, wherever it lives): what the call made would read whatever comes there next.</summary>
    private static void RefuseLentCopies(ResolvedRuntimeMethod method, ICorDebugValue[] arguments, EvaluationMetadataResolver resolver)
    {
        int first = method.IsStatic || method.Name == ".ctor" ? 0 : 1;
        for (int parameter = 0; parameter < method.Signature.ParameterTypes.Length; parameter++)
        {
            if (method.Signature.ParameterTypes[parameter].EndsWith('&') && IsLentACopy(arguments[first + parameter]))
            {
                string name = $"{resolver.GetRuntimeTypeName(method.DeclaringType)}.{method.Name}";
                throw new ManagedDebugger.EvalException(DebuggerWords.LentCopyRefused(name, parameter + 1));
            }
        }
    }

    /// <summary>Whether the runtime passes a call this by-ref argument as a copy of its own: anything but a struct with a
    /// home in the program's memory, or the box the evaluation holds a struct in.</summary>
    private static bool IsLentACopy(ICorDebugValue argument) => argument is ICorDebugReferenceValue reference
        ? reference.IsNull || reference.Dereference() is not ICorDebugBoxValue
        : argument.UnwrapDebugValue() is not ICorDebugGenericValue { Type: CorElementType.VALUETYPE }
            || argument.TryGetAddress(out CORDB_ADDRESS address) != Cor.S_OK || address.Value == 0;

    /// <summary>Whether a value is a ref struct's, which may hold a reference to where another value lives.</summary>
    private static bool IsByRefLike(ICorDebugValue value)
    {
        try
        {
            if (value.ExactType is not { Type: CorElementType.VALUETYPE } type)
            {
                return false;
            }
            ICorDebugClass corClass = type.Class;
            return corClass.Module.GetMetaDataInterface<IMetaDataImport>()
                .TryGetCustomAttributeByName(corClass.Token, EvaluationMetadataResolver.ByRefLikeAttribute, out _, out _) is Cor.S_OK;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    private static void WriteBackTemporaryByRefArguments(IEnumerable<(ICilLocation Location, ICilLocation Lent)> arguments, EvaluationHandleScope handles)
    {
        foreach ((ICilLocation? location, ICilLocation? lent) in arguments)
        {
            location.Write(handles.Root(lent.Read()));
        }
    }

    /// <summary>The primitive type a value the interpreter holds itself is of; null for any other value.</summary>
    private static ResolvedCilType? PrimitiveCilType(object? value) => PrimitiveOf(value) is { } code ? new(code, null) : null;

    /// <summary>The primitive a value the interpreter holds itself is (a bool, a char or a number); null for any other.</summary>
    private static PrimitiveTypeCode? PrimitiveOf(object? value) =>
        value is not null && PrimitiveTypes.Of(value.GetType()) is { IsPrimitiveValue: true, Code: { } code } ? code : null;

    /// <summary>A number the interpreter holds itself as the type the expression gives it, which the evaluation stack forgets: a bool, a
    /// char, a small or an unsigned integer and an enum are each an int or a long there. Any other value as it is.</summary>
    private async Task<CilValue> AsTypeAsync(CilValue value, ResolvedCilType type, EvaluationMetadataResolver resolver, CompiledExpressionEvaluationContext context, EvaluationHandleScope handles)
    {
        if (PrimitiveOf(value.Value) is null)
        {
            return value;
        }
        object? typed = type.Primitive switch
        {
            PrimitiveTypeCode.Boolean => value.IsTrue(),
            PrimitiveTypeCode.Char => unchecked((char)value.AsInt32()),
            PrimitiveTypeCode.SByte => unchecked((sbyte)value.AsInt32()),
            PrimitiveTypeCode.Byte => unchecked((byte)value.AsInt32()),
            PrimitiveTypeCode.Int16 => unchecked((short)value.AsInt32()),
            PrimitiveTypeCode.UInt16 => unchecked((ushort)value.AsInt32()),
            PrimitiveTypeCode.UInt32 => unchecked((uint)value.AsInt32()),
            PrimitiveTypeCode.UInt64 => value.AsUInt64(),
            PrimitiveTypeCode.Single when value.Value is double wide => (float)wide,
            _ => null,
        };
        return typed is not null ? CilValue.FromPrimitive(typed)
            : type.RuntimeType is { } named && EvaluationMetadataResolver.IsValueType(named) ? await BoxAsync(value, resolver.GetCorDebugType(type), context, handles) : value;
    }

    private async Task<ICorDebugValue> MaterializeReceiverAsync(
        CilValue value,
        CompiledExpressionEvaluationContext context,
        ResolvedCilType? constrainedType,
        EvaluationMetadataResolver resolver,
        EvaluationHandleScope handles)
    {
        ICorDebugThread thread = context.Thread;
        if (constrainedType is not null)
        {
            value = await AsTypeAsync(value, constrainedType, resolver, context, handles);
        }
        // A reference is the receiver itself: an object's, or a box the evaluation holds a struct in.
        if (constrainedType is not null && value.CorValue is not ICorDebugReferenceValue && value.CorValue?.UnwrapDebugValue() is ICorDebugGenericValue sourceGeneric)
        {
            ICorDebugType exactType = value.CorValue.ExactType;
            ICorDebugType[] typeArguments = exactType.TypeParameters;
            ICorDebugValue constrainedBox = await UnconstructedAsync(thread, handles, exactType.Class, typeArguments, DebuggerWords.ConstrainedReceiverNotBoxed);
            ((ICorDebugGenericValue)constrainedBox.UnwrapDebugValue()).SetValue(sourceGeneric.GetValueAsBytes());
            return constrainedBox;
        }
        if (value.CorValue is not null)
        {
            return value.CorValue;
        }

        // A string the expression wrote is made in the program, as an argument's is.
        if (value.Value is null or string)
        {
            return await MaterializeForCallAsync(value, context, handles);
        }

        CorElementType elementType = GetPrimitiveElementType(value.Value);
        if (!primitiveTypes.CorElementToValueClassMap.TryGetValue(elementType, out ICorDebugClass? boxedClass))
        {
            return await MaterializeForCallAsync(value, context, handles);
        }
        byte[] data = CilValueEncoding.GetBytes(value.Value, elementType);

        ICorDebugEval eval = thread.CreateEval();
        ICorDebugValue boxed = handles.Track(await eval.NewParameterizedObjectNoConstructorAsync(
            debugger.ProcessRuntimeEventsUntilEvalEvent,
            debugger.EvalStatus,
            boxedClass,
            0,
            null,
            throwOnException: true)) ?? throw new DebuggerException(DebuggerWords.ReceiverNotBoxed);
        ((ICorDebugGenericValue)boxed.UnwrapDebugValue()).SetValue(data);
        return boxed;
    }

    /// <summary>The element type of a primitive value the interpreter holds itself.</summary>
    private static CorElementType GetPrimitiveElementType(object value) =>
        GetPrimitiveElementType(PrimitiveOf(value)) ?? throw new UnreachableException($"Value '{value.GetType().Name}' is not a primitive CIL value");

    /// <summary>A string's text as the debugger reads it, running nothing: an expression's own, or the program's from its
    /// memory; null for a null one. False for what is no string.</summary>
    private static bool TryReadText(CilValue value, out string? text)
    {
        CilValue held = value.Location is null ? value : value.Dereference();
        text = held.Value as string ?? (held.CorValue is { } read && !held.IsNull ? read.UnwrapDebugValue() as ICorDebugStringValue : null)?.String;
        return text is not null || held.IsNull;
    }

    // The calls run here rather than in the program: a string's == and !=, read from its memory; and those it cannot run,
    // of DefaultInterpolatedStringHandler that interpolated strings are lowered to, and Unsafe.AsRef and
    // Nullable.GetValueRefOrDefaultRef of a reference, which it could only be lent a copy of. Pointer and span arithmetic (the
    // rest of Unsafe, MemoryMarshal, span-based String.Join) is not modelled: such an expression fails, never a wrong value.
    private async Task<(bool Handled, CilValue? Result)> TryExecuteIntrinsicCallAsync(
        ResolvedRuntimeMethod method,
        CilValue? receiver,
        CilValue[] arguments,
        EvaluationMetadataResolver resolver,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles)
    {
        string declaringType = resolver.GetRuntimeTypeName(method.DeclaringType);
        if (declaringType == "System.Runtime.CompilerServices.Unsafe" && method.Name == "AsRef"
            && method.Signature.ParameterTypes is [{ } parameter] && parameter.EndsWith('&') && arguments is [{ Location: not null } readOnly])
        {
            // A readonly reference made writable is the very location it was.
            return (true, readOnly);
        }
        if (declaringType == "System.Nullable" && method.Name == "GetValueRefOrDefaultRef" && arguments is [{ Location: not null } nullable])
        {
            // Where the nullable keeps its value, which a write through the reference changes.
            ICorDebugObjectValue held = GetFieldReceiver(nullable);
            mdFieldDef value = held.Class.Module.GetMetaDataInterface<IMetaDataImport>().FindField(held.Class.Token, "value", 0, 0);
            return (true, CilValue.FromLocation(new CorDebugLocation(held.GetFieldValue(held.Class, value))));
        }
        if (declaringType == "System.String" && method.Name is "op_Equality" or "op_Inequality" && arguments is [{ } left, { } right]
            && TryReadText(left, out string? one) && TryReadText(right, out string? other))
        {
            // Made in the program and compared there, a literal costs each hit of a condition two calls.
            return (true, CilValue.FromPrimitive(string.Equals(one, other, StringComparison.Ordinal) == (method.Name == "op_Equality")));
        }
        if (declaringType != "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler")
        {
            return (false, null);
        }

        ICilLocation? receiverLocation = receiver?.Location;
        if (method.Name == ".ctor")
        {
            receiverLocation?.Write(CilValue.FromPrimitive(new StringBuilder()));
            return (true, null);
        }
        StringBuilder builder = receiverLocation?.Read().Value as StringBuilder
            ?? receiver?.Value as StringBuilder
            ?? throw new UnreachableException("Interpolated string handler receiver is unavailable");
        if (method.Name == "AppendLiteral")
        {
            builder.Append(arguments[0].Value as string);
            return (true, null);
        }
        if (method.Name == "AppendFormatted")
        {
            int alignment = arguments.Skip(1).Select(a => a.Value).OfType<int>().FirstOrDefault();
            string? format = arguments.Skip(1).Select(a => a.Value).OfType<string>().FirstOrDefault();
            ResolvedCilType? type = method.MethodTypeArguments.IsDefaultOrEmpty ? null : method.MethodTypeArguments[0];
            string text = await FormatInterpolatedValueAsync(arguments[0], type, format, resolver, context, handles);
            if (alignment != 0)
            {
                text = alignment > 0 ? text.PadLeft(alignment) : text.PadRight(-alignment);
            }

            builder.Append(text);
            return (true, null);
        }
        if (method.Name is "ToStringAndClear" or "ToString")
        {
            return (true, CilValue.FromPrimitive(builder.ToString()));
        }
        return (false, null);
    }

    /// <summary>A hole of an interpolated string written as its value's type writes it, <paramref name="type"/> where the hole's is known.</summary>
    private async Task<string> FormatInterpolatedValueAsync(
        CilValue value,
        ResolvedCilType? type,
        string? format,
        EvaluationMetadataResolver resolver,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles)
    {
        if (value.Location is not null)
        {
            value = value.Dereference();
        }

        if (value.IsNull)
        {
            return string.Empty;
        }
        if (type is not null)
        {
            value = await AsTypeAsync(value, type, resolver, context, handles);
        }

        // The program's culture decides a number's separators, signs and symbols, so the program writes it.
        IFormattable? number = value.Value is { } primitive && PrimitiveCilType(primitive) is not null && !WrittenAlikeInEveryCulture(primitive, format)
            ? (IFormattable)primitive
            : null;
        if (number is null && value.Value is IFormattable formattable)
        {
            return formattable.ToString(format, null);
        }
        if (number is null && value.Value is not null)
        {
            return value.Value.ToString() ?? string.Empty;
        }
        if (number is null && value.GetStringText() is { } text)
        {
            return text;
        }
        try
        {
            return await WrittenByProgramAsync(value, format, resolver, context, handles);
        }
        catch (ManagedDebugger.EvalRefusedException refused) when (number is not null)
        {
            // Nothing ran: the program runs no code where it is stopped, so its culture is read and the number written here.
            debugger.Log($"The program could not write {number}: {refused.Message}");
            if (debugger.ProgramNumberFormat(context.ThreadId, context.StackDepth) is { } numbers)
            {
                return number.ToString(format, numbers);
            }
            debugger.Say("A number in the interpolated string is written in the invariant culture: the program runs no code where it is stopped, and its culture could not be read.");
            return number.ToString(format, CultureInfo.InvariantCulture);
        }
        catch (ManagedDebugger.EvalRefusedException refused)
        {
            throw new ManagedDebugger.EvalException(DebuggerWords.ToStringNeedsProgram(TypeNameOf(value), DebuggerException.Of(refused)));
        }
    }

    /// <summary>A value of the program written by the program: a number in its culture, anything else by its own ToString,
    /// both with the hole's format.</summary>
    private async Task<string> WrittenByProgramAsync(
        CilValue value,
        string? format,
        EvaluationMetadataResolver resolver,
        CompiledExpressionEvaluationContext context,
        EvaluationHandleScope handles)
    {
        ICorDebugValue receiver;
        if (value.Value is not null)
        {
            receiver = await MaterializeReceiverAsync(value, context, null, resolver, handles);
        }
        else
        {
            receiver = value.CorValue ?? throw new UnreachableException("Interpolated value is unavailable");
            if (receiver.ExactType.Type == CorElementType.VALUETYPE)
            {
                receiver = (await BoxAsync(value, receiver.ExactType, context, handles)).CorValue!;
            }
        }
        ICorDebugEval eval = context.Thread.CreateEval();
        ICorDebugValue? result;
        if (format is null)
        {
            ResolvedRuntimeMethod concat = resolver.ResolveRuntimeMethod("System", "String", "Concat", MetadataTypeNames.Of(PrimitiveTypeCode.Object));
            result = handles.Track(await eval.CallParameterizedFunctionAsync(
                debugger.ProcessRuntimeEventsUntilEvalEvent, debugger.EvalStatus, concat.Function, 0, null, 1, [receiver], throwOnException: true));
        }
        else
        {
            // The program's string.Format gives the hole as its value's IFormattable.ToString(format, null) gives it.
            ResolvedRuntimeMethod formatted = resolver.ResolveRuntimeMethod("System", "String", "Format", MetadataTypeNames.Of(PrimitiveTypeCode.String), MetadataTypeNames.Of(PrimitiveTypeCode.Object));
            ICorDebugValue composite = handles.Track(await eval.NewStringAsync(
                debugger.ProcessRuntimeEventsUntilEvalEvent, debugger.EvalStatus, $"{{0:{format}}}", throwOnException: true))!;
            result = handles.Track(await context.Thread.CreateEval().CallParameterizedFunctionAsync(
                debugger.ProcessRuntimeEventsUntilEvalEvent, debugger.EvalStatus, formatted.Function, 0, null, 2, [composite, receiver], throwOnException: true));
        }
        return result?.UnwrapDebugValue() is ICorDebugStringValue stringValue ? stringValue.String : string.Empty;
    }

    /// <summary>A value's type as the debugger names it (System.Version), or "this value" where it cannot be read.</summary>
    private static Words TypeNameOf(CilValue value)
    {
        try
        {
            return value.CorValue?.UnwrapDebugValue().ExactType is { } type ? Words.Verbatim(ManagedDebugger.GetCorDebugTypeFriendlyName(type)) : DebuggerWords.ThisValue;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return DebuggerWords.ThisValue;
        }
    }

    /// <summary>Whether a primitive is written alike in every culture, as the program would write it: a bool or a char, or
    /// an integer at or above zero with no format, all digits.</summary>
    private static bool WrittenAlikeInEveryCulture(object primitive, string? format) => primitive switch
    {
        bool or char => true,
        byte or ushort or uint or ulong => format is null,
        sbyte number => format is null && number >= 0,
        short number => format is null && number >= 0,
        int number => format is null && number >= 0,
        long number => format is null && number >= 0,
        _ => false,
    };

    /// <summary>An instruction's name as IL writes it (ldloc.s), else as its opcode is named.</summary>
    private static Words OpName(CilInstruction instruction) => instruction.OpCode.Name is { } name ? Words.Verbatim(name) : Words.Named(instruction.Code);
}
