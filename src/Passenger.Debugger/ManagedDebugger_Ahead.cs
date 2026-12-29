using System.Collections.Immutable;
using System.Globalization;
using System.Reflection.Metadata;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Dap;

namespace Passenger.Debugger;

/// <summary>The code ahead of a stop: its method's IL is followed from where the stop stands with the values the frame holds
/// (locals, arguments, fields, constants and operators, read as a snapshot reads them, running nothing), each branch taken
/// as those values decide, until the method returns or a value can only be known by running code (a call's result, a branch
/// on one). What that path never reaches, nor any path on from where it could no longer tell (handlers included), won't
/// run; the values its locals take on the way are kept by line, the stop's own line's as it runs from the stop. An async
/// method's or an iterator's locals are its state machine's fields, which its own code alone writes, so they are followed
/// as locals are.</summary>
public partial class ManagedDebugger
{
    /// <summary>How many instructions the path is followed for, a loop's turns included, before it is no longer told.</summary>
    internal const int MostAheadSteps = 20_000;

    /// <summary>What the stopped frame's method will do from where it stands, as far as its values tell; null for a frame
    /// that is not the thread's top one at a statement (its code stands part way through one), or one without symbols.</summary>
    public AheadRead? Ahead(int frameId)
    {
        if (_frameReferenceManager.GetFrameInfoById(frameId) is not var (threadId, depth) || depth.Value != 0
            || GetFrameForThreadIdAndStackDepth(threadId, depth) is not ICorDebugILFrame frame || FindModule(frame.Function.Module) is not { } module)
        {
            return null;
        }
        try
        {
            return new AheadRun(this, frame, module).Read();
        }
        catch (Exception error) when (Failures.OfRuntime(error) || error is NotSupportedException or InvalidOperationException)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The code ahead of frame {frameId} is not read: {error.Message}"));
            return null;
        }
    }

    private enum AheadKind
    {
        Unknown,
        Integer,
        Long,
        Real,
        Single,
        Null,
        Text,
        Reference,
        Decimal,
        LocalAddress,
        FieldAddress,
        Struct,
    }

    /// <summary>A value the path holds: a number (a float's <see cref="AheadKind.Single"/>, kept in <c>Real</c>, its arithmetic
    /// rounded as a float's; a decimal's in <c>Exact</c>), null, a string, or an object (by its reference, and where it lies, 0
    /// for a struct or a new object), or one not known; a nullable is its value or null, an enum its number. The address of a
    /// local (its slot in <c>Integer</c>) or of the state machine's own field (its token) is no value: whatever takes it but a
    /// constructor or a read the path knows leaves what it points to not known. A recorded call's (<see cref="ReplayRun"/>) says
    /// in <c>More</c> what was recorded of it: an object's copy, a struct's bytes, what an address points to.</summary>
    private readonly record struct Held(AheadKind Kind, long Integer = 0, double Real = 0, string? Text = null, ICorDebugValue? Value = null, ulong Address = 0,
        decimal Exact = 0, object? More = null)
    {
        public static Held Unknown => default;

        public bool Known => Kind is not (AheadKind.Unknown or AheadKind.LocalAddress or AheadKind.FieldAddress);

        public static Held Of(bool value) => new(AheadKind.Integer, value ? 1 : 0);
    }

    private sealed class AheadRun(ManagedDebugger debugger, ICorDebugILFrame frame, ModuleInfo module)
    {
        private readonly int token = frame.Function.Token;
        private readonly int? version = module.MetadataReader.VersionOf(frame);
        private readonly Dictionary<int, Held> locals = [];
        private readonly Dictionary<int, Held> arguments = [];
        private readonly HashSet<int> addressed = [];
        private readonly HashSet<int> addressedArguments = [];
        private readonly List<Held> stack = [];
        /// <summary>The fields the path set, by where their object lies (0 for a static one) and their token and name.</summary>
        private readonly Dictionary<(ulong Address, string Field), Held> written = [];
        /// <summary>Whether code the path could not follow ran, which may have changed any field.</summary>
        private bool heapMoved;
        /// <summary>Where the frame's state machine lies, whose fields its method alone writes (an async method's or an
        /// iterator's locals among them): its this in a MoveNext of a class the compiler made; 0 for any other frame.</summary>
        private ulong machine;
        /// <summary>The state machine's fields as the path holds them, by token, whatever code it could not follow ran.</summary>
        private readonly Dictionary<int, Held> own = [];
        /// <summary>The state machine's fields whose address went where the path cannot follow: not known from then on.</summary>
        private readonly HashSet<int> ownAddressed = [];
        /// <summary>The values the path stored: in a local's slot, or (a slot of -1) in the state machine's field of a local.</summary>
        private readonly List<(int Offset, int Local, int Field, Held Value)> stored = [];
        /// <summary>How many of <see cref="stored"/> the path made before it first left the stop's line.</summary>
        private int storedAtStop = -1;

        public AheadRead? Read()
        {
            (int ip, CorDebugMappingResult mapping) = frame.IP;
            ModuleMetadataReader reader = module.MetadataReader;
            // Read only from a statement's start, where nothing the frame computed waits on its stack.
            if (!mapping.HasFlag(CorDebugMappingResult.MAPPING_EXACT) || reader.MethodIL(token, version) is not { } il || reader.Regions(token, version) is not { } regions
                || reader.Points(token, version) is not { Count: > 0 } points || points.FirstOrDefault(p => !p.IsHidden).Document is not { } path
                || !points.Any(p => p.Offset == ip))
            {
                return null;
            }
            IMetaDataImport import = module.Module.GetMetaDataInterface<IMetaDataImport>();
            if (import.GetMethodProps(token).szMethod == "MoveNext"
                && MadeName.Of(import.GetTypeDefProps(frame.Function.Class.Token).szTypeDef).Kind is MadeKind.StateMachine
                && Argument(0) is { Kind: AheadKind.Reference, Address: not 0 } self)
            {
                machine = self.Address;
            }
            IReadOnlyList<CilInstruction> code = CilInstructionDecoder.Decode(il);
            Dictionary<int, int> index = [];
            for (int i = 0; i < code.Count; i++)
            {
                index[code[i].Offset] = i;
            }
            if (!index.TryGetValue(ip, out int at))
            {
                return null;
            }
            HashSet<int> visited = [];
            int? unsure = null;
            int? stopLine = LineOf(points, ip);
            Dictionary<int, int> lineAt = [];
            foreach (ModuleMetadataReader.Point point in points.Where(p => !p.IsHidden))
            {
                lineAt.TryAdd(point.Offset, point.StartLine);
            }
            for (int steps = 0; ; steps++)
            {
                CilInstruction instruction = code[at];
                visited.Add(instruction.Offset);
                if (storedAtStop < 0 && lineAt.TryGetValue(instruction.Offset, out int line) && line != stopLine)
                {
                    storedAtStop = stored.Count;
                }
                int? next = steps < MostAheadSteps ? Step(instruction, code, at, regions) : null;
                if (next is not int goes)
                {
                    unsure = instruction.Offset;
                    break;
                }
                if (goes < 0)
                {
                    break;
                }
                if (!index.TryGetValue(goes, out at))
                {
                    unsure = instruction.Offset;
                    break;
                }
            }
            HashSet<int> ahead = Reached([ip], code, index, regions, []);
            // From where it could no longer tell, anything reachable may run; a handler may run wherever the path went.
            HashSet<int> mayRun = Reached(unsure is int from ? [from] : [], code, index, regions, visited);
            List<AheadSpan> wontRun = WontRun(points, code, ahead, visited, mayRun);
            return new AheadRead(path, wontRun, ValuesAhead(points, stopLine), unsure is int stoppedAt && LineOf(points, stoppedAt) is int unsureLine ? unsureLine : null);
        }

        /// <summary>Runs one instruction: the offset the path goes on at, -1 where the method returns, null where it can no
        /// longer tell.</summary>
        private int? Step(CilInstruction instruction, IReadOnlyList<CilInstruction> code, int at, ImmutableArray<ExceptionRegion> regions)
        {
            int next = at + 1 < code.Count ? code[at + 1].Offset : -2;
            switch (instruction.Code)
            {
                case ILOpCode.Nop or ILOpCode.Constrained or ILOpCode.Readonly or ILOpCode.Volatile or ILOpCode.Tail or ILOpCode.Unaligned:
                    return next;
                case ILOpCode.Ldarg_0 or ILOpCode.Ldarg_1 or ILOpCode.Ldarg_2 or ILOpCode.Ldarg_3:
                    stack.Add(Argument((int)instruction.Code - (int)ILOpCode.Ldarg_0));
                    return next;
                case ILOpCode.Ldarg_s or ILOpCode.Ldarg:
                    stack.Add(Argument(instruction.Index));
                    return next;
                case ILOpCode.Starg_s or ILOpCode.Starg:
                    arguments[instruction.Index] = Pop();
                    return next;
                case ILOpCode.Ldloc_0 or ILOpCode.Ldloc_1 or ILOpCode.Ldloc_2 or ILOpCode.Ldloc_3:
                    stack.Add(Local((int)instruction.Code - (int)ILOpCode.Ldloc_0));
                    return next;
                case ILOpCode.Ldloc_s or ILOpCode.Ldloc:
                    stack.Add(Local(instruction.Index));
                    return next;
                case ILOpCode.Stloc_0 or ILOpCode.Stloc_1 or ILOpCode.Stloc_2 or ILOpCode.Stloc_3:
                    Store(instruction.Offset, (int)instruction.Code - (int)ILOpCode.Stloc_0);
                    return next;
                case ILOpCode.Stloc_s or ILOpCode.Stloc:
                    Store(instruction.Offset, instruction.Index);
                    return next;
                case ILOpCode.Ldloca_s or ILOpCode.Ldloca:
                    stack.Add(new Held(AheadKind.LocalAddress, instruction.Index));
                    return next;
                case ILOpCode.Ldarga_s or ILOpCode.Ldarga:
                    addressedArguments.Add(instruction.Index);
                    stack.Add(Held.Unknown);
                    return next;
                case ILOpCode.Ldnull:
                    stack.Add(new Held(AheadKind.Null));
                    return next;
                case >= ILOpCode.Ldc_i4_m1 and <= ILOpCode.Ldc_i4_8:
                    stack.Add(new Held(AheadKind.Integer, (int)instruction.Code - (int)ILOpCode.Ldc_i4_0));
                    return next;
                case ILOpCode.Ldc_i4_s or ILOpCode.Ldc_i4:
                    stack.Add(new Held(AheadKind.Integer, Convert.ToInt64(instruction.Operand, CultureInfo.InvariantCulture)));
                    return next;
                case ILOpCode.Ldc_i8:
                    stack.Add(new Held(AheadKind.Long, (long)instruction.Operand!));
                    return next;
                case ILOpCode.Ldc_r4:
                    stack.Add(new Held(AheadKind.Single, Real: (float)instruction.Operand!));
                    return next;
                case ILOpCode.Ldc_r8:
                    stack.Add(new Held(AheadKind.Real, Real: (double)instruction.Operand!));
                    return next;
                case ILOpCode.Ldstr:
                    stack.Add(new Held(AheadKind.Text, Text: module.MetadataReader.UserString(instruction.Token)));
                    return next;
                case ILOpCode.Dup:
                    Held top = Pop();
                    stack.Add(top);
                    stack.Add(top);
                    return next;
                case ILOpCode.Pop:
                    Pop();
                    return next;
                case ILOpCode.Br_s or ILOpCode.Br:
                    return instruction.Target;
                case ILOpCode.Leave_s or ILOpCode.Leave:
                    // Leaving a try a finally or fault guards runs that block first, which the path does not follow.
                    stack.Clear();
                    return regions.Any(r => r.Kind is ExceptionRegionKind.Finally or ExceptionRegionKind.Fault && Inside(r.TryOffset, r.TryLength, instruction.Offset)
                        && !Inside(r.TryOffset, r.TryLength, instruction.Target)) ? null : instruction.Target;
                case ILOpCode.Brtrue_s or ILOpCode.Brtrue or ILOpCode.Brfalse_s or ILOpCode.Brfalse:
                    return Truth(Pop()) is bool truth ? (truth == (instruction.Code is ILOpCode.Brtrue_s or ILOpCode.Brtrue) ? instruction.Target : next) : null;
                case ILOpCode.Beq_s or ILOpCode.Beq or ILOpCode.Bne_un_s or ILOpCode.Bne_un or ILOpCode.Bge_s or ILOpCode.Bge or ILOpCode.Bge_un_s or ILOpCode.Bge_un
                    or ILOpCode.Bgt_s or ILOpCode.Bgt or ILOpCode.Bgt_un_s or ILOpCode.Bgt_un or ILOpCode.Ble_s or ILOpCode.Ble or ILOpCode.Ble_un_s or ILOpCode.Ble_un
                    or ILOpCode.Blt_s or ILOpCode.Blt or ILOpCode.Blt_un_s or ILOpCode.Blt_un:
                {
                    Held right = Pop();
                    Held left = Pop();
                    return Branches(instruction.Code, left, right) is bool taken ? (taken ? instruction.Target : next) : null;
                }
                case ILOpCode.Switch:
                {
                    int[] targets = (int[])instruction.Operand!;
                    return Pop() is { Kind: AheadKind.Integer } chosen ? (chosen.Integer >= 0 && chosen.Integer < targets.Length ? targets[chosen.Integer] : next) : null;
                }
                case ILOpCode.Ceq or ILOpCode.Cgt or ILOpCode.Cgt_un or ILOpCode.Clt or ILOpCode.Clt_un:
                {
                    Held right = Pop();
                    Held left = Pop();
                    ILOpCode asked = instruction.Code switch
                    {
                        ILOpCode.Ceq => ILOpCode.Beq,
                        ILOpCode.Cgt => ILOpCode.Bgt,
                        ILOpCode.Cgt_un => ILOpCode.Bgt_un,
                        ILOpCode.Clt => ILOpCode.Blt,
                        _ => ILOpCode.Blt_un,
                    };
                    stack.Add(Branches(asked, left, right) is bool holds ? Held.Of(holds) : Held.Unknown);
                    return next;
                }
                case ILOpCode.Add or ILOpCode.Sub or ILOpCode.Mul or ILOpCode.Div or ILOpCode.Rem or ILOpCode.And or ILOpCode.Or or ILOpCode.Xor
                    or ILOpCode.Shl or ILOpCode.Shr or ILOpCode.Shr_un or ILOpCode.Add_ovf or ILOpCode.Sub_ovf or ILOpCode.Mul_ovf:
                {
                    Held right = Pop();
                    Held left = Pop();
                    Held result = Arithmetic(instruction.Code, left, right);
                    stack.Add(result);
                    // Dividing by zero or overflowing throws, where the path can no longer tell where it goes.
                    return result.Known || !left.Known || !right.Known ? next : null;
                }
                case ILOpCode.Neg or ILOpCode.Not:
                    stack.Add(Turned(instruction.Code, Pop()));
                    return next;
                case ILOpCode.Conv_i1 or ILOpCode.Conv_i2 or ILOpCode.Conv_i4 or ILOpCode.Conv_i8 or ILOpCode.Conv_u1 or ILOpCode.Conv_u2 or ILOpCode.Conv_u4
                    or ILOpCode.Conv_u8 or ILOpCode.Conv_r4 or ILOpCode.Conv_r8 or ILOpCode.Conv_i or ILOpCode.Conv_u or ILOpCode.Conv_r_un:
                    stack.Add(Converted(instruction.Code, Pop()));
                    return next;
                case ILOpCode.Box:
                {
                    // A boxed value is an object that is never null, but for a nullable holding none; it is not read on.
                    Held boxed = Pop();
                    stack.Add(boxed.Kind == AheadKind.Null ? boxed : boxed.Known ? new Held(AheadKind.Reference) : Held.Unknown);
                    return next;
                }
                case ILOpCode.Ldfld:
                    stack.Add(Field(Pop(), instruction.Token));
                    return next;
                case ILOpCode.Ldsfld:
                    stack.Add(StaticField(instruction.Token));
                    return next;
                case ILOpCode.Stfld:
                {
                    Held value = Pop();
                    Held owner = Pop();
                    Write(owner, instruction.Token, value, instruction.Offset);
                    return next;
                }
                case ILOpCode.Stsfld:
                    Write(new Held(AheadKind.Reference), instruction.Token, Pop(), instruction.Offset);
                    return next;
                case ILOpCode.Ldflda:
                    stack.Add(Own(Pop()) ? new Held(AheadKind.FieldAddress, instruction.Token) : Held.Unknown);
                    return next;
                case ILOpCode.Ldlen:
                {
                    Held array = Pop();
                    stack.Add(array.Value is ICorDebugReferenceValue reference && reference.Dereference() is ICorDebugArrayValue values
                        ? new Held(AheadKind.Integer, values.Count) : Held.Unknown);
                    return next;
                }
                case ILOpCode.Call or ILOpCode.Callvirt:
                    return Call(instruction.Token, instruction.Offset) ? next : null;
                case ILOpCode.Newobj:
                    if (module.MetadataReader.ShapeOf(instruction.Token) is not { } made)
                    {
                        return null;
                    }
                    // A decimal's or a nullable's constructor runs nothing of the program's.
                    if (Made(made) is { } constructed)
                    {
                        stack.Add(constructed);
                        return next;
                    }
                    PopMany(made.Parameters);
                    stack.Add(new Held(AheadKind.Reference));
                    CodeRan();
                    return next;
                case ILOpCode.Ret:
                    return -1;
                case ILOpCode.Isinst or ILOpCode.Castclass or ILOpCode.Unbox_any or ILOpCode.Ldsflda or ILOpCode.Ldftn or ILOpCode.Ldtoken
                    or ILOpCode.Ldind_i1 or ILOpCode.Ldind_u1 or ILOpCode.Ldind_i2 or ILOpCode.Ldind_u2 or ILOpCode.Ldind_i4 or ILOpCode.Ldind_u4 or ILOpCode.Ldind_i8
                    or ILOpCode.Ldind_i or ILOpCode.Ldind_r4 or ILOpCode.Ldind_r8 or ILOpCode.Ldind_ref or ILOpCode.Ldobj or ILOpCode.Newarr:
                {
                    // What these give is not read: one value in, one unknown out (ldftn and ldtoken take none).
                    if (instruction.Code is not (ILOpCode.Ldftn or ILOpCode.Ldtoken or ILOpCode.Ldsflda))
                    {
                        Pop();
                    }
                    stack.Add(Held.Unknown);
                    return next;
                }
                case ILOpCode.Initobj:
                {
                    // A nullable made to hold none, a decimal made zero; any other struct is not read on.
                    Held target = Take();
                    Held? cleared = module.MetadataReader.TypeNamed(instruction.Token) switch
                    {
                        NullableName => new Held(AheadKind.Null),
                        DecimalName => new Held(AheadKind.Decimal),
                        _ => null,
                    };
                    if (cleared is { } zero && target.Kind is AheadKind.LocalAddress or AheadKind.FieldAddress)
                    {
                        Assign(target, zero, instruction.Offset);
                    }
                    else
                    {
                        Escape(target);
                    }
                    return next;
                }
                default:
                    // Anything else (a throw, a store through an address, an element) is where the path can no longer tell.
                    return null;
            }
        }

        /// <summary>The value on top of the stack, taken off it: an address so taken goes where the path cannot follow.</summary>
        private Held Pop()
        {
            Held top = Take();
            Escape(top);
            return top;
        }

        /// <summary>The value on top of the stack, taken off it by what the path follows whatever it is, an address too.</summary>
        private Held Take()
        {
            if (stack.Count == 0)
            {
                throw new DebuggerException(DebuggerWords.AheadStackRanOut);
            }
            Held top = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            return top;
        }

        /// <summary>An address gone where the path cannot follow: what it points to may be written through it from then on.</summary>
        private void Escape(Held value)
        {
            if (value.Kind == AheadKind.LocalAddress)
            {
                addressed.Add((int)value.Integer);
            }
            else if (value.Kind == AheadKind.FieldAddress)
            {
                ownAddressed.Add((int)value.Integer);
            }
        }

        /// <summary>A value put where an address points, a local's slot or the state machine's field, as a store puts it.</summary>
        private void Assign(Held at, Held value, int offset)
        {
            if (at.Kind == AheadKind.LocalAddress)
            {
                locals[(int)at.Integer] = value;
                if (value.Known)
                {
                    stored.Add((offset, (int)at.Integer, 0, value));
                }
            }
            else
            {
                StoreOwn((int)at.Integer, value, offset);
            }
        }

        /// <summary>What an address points to, as the path holds it.</summary>
        private Held Pointed(Held at) => at.Kind == AheadKind.LocalAddress ? Local((int)at.Integer) : OwnField((int)at.Integer);

        private void PopMany(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Pop();
            }
        }

        /// <summary>Code ran the path could not follow: any field it read may now hold anything.</summary>
        private void CodeRan()
        {
            heapMoved = true;
            written.Clear();
        }

        private Held Argument(int index)
        {
            if (addressedArguments.Contains(index))
            {
                return Held.Unknown;
            }
            if (!arguments.TryGetValue(index, out Held value))
            {
                value = frame.TryGetArgument(checked((uint)index), out ICorDebugValue? read) is Cor.S_OK ? HeldOf(read) : Held.Unknown;
                arguments[index] = value;
            }
            return value;
        }

        private Held Local(int index)
        {
            if (addressed.Contains(index))
            {
                return Held.Unknown;
            }
            if (!locals.TryGetValue(index, out Held value))
            {
                value = debugger.TryLocalOf(frame, index) is { } read ? HeldOf(read) : Held.Unknown;
                locals[index] = value;
            }
            return value;
        }

        private void Store(int offset, int index)
        {
            Held value = Pop();
            locals[index] = value;
            if (value.Known)
            {
                stored.Add((offset, index, 0, value));
            }
        }

        /// <summary>Whether a value is the frame's state machine, whose fields the path holds as locals.</summary>
        private bool Own(Held owner) => machine != 0 && owner.Kind == AheadKind.Reference && owner.Address == machine;

        /// <summary>A field of the frame's state machine as the path holds it: one it set, else as the program holds it.</summary>
        private Held OwnField(int fieldToken)
        {
            if (ownAddressed.Contains(fieldToken))
            {
                return Held.Unknown;
            }
            if (!own.TryGetValue(fieldToken, out Held value))
            {
                value = FieldValue(Argument(0), fieldToken) is { } read ? HeldOf(read) : Held.Unknown;
                own[fieldToken] = value;
            }
            return value;
        }

        /// <summary>A field of the frame's state machine set, kept as a store to a local where it holds one: but null, which is
        /// also how the compiler clears such a local of a reference as its scope ends.</summary>
        private void StoreOwn(int fieldToken, Held value, int offset)
        {
            own[fieldToken] = value;
            if (value.Known && value.Kind != AheadKind.Null && HoistedName(fieldToken) is not null)
            {
                stored.Add((offset, -1, fieldToken, value));
            }
        }

        /// <summary>The name of the local a state machine's field holds ("total" of &lt;total&gt;5__2); null for another field.</summary>
        private string? HoistedName(int fieldToken) => MadeName.Of(module.MetadataReader.FieldName(fieldToken)).Variable;

        /// <summary>A value of the program read as the path holds it: a primitive by its bits, a string, null, an enum by its
        /// number, an object by its reference; anything else not known.</summary>
        internal static Held HeldOf(ICorDebugValue? value)
        {
            switch (value)
            {
                case null:
                    return Held.Unknown;
                case ICorDebugReferenceValue reference when reference.Type is CorElementType.CLASS or CorElementType.STRING or CorElementType.OBJECT
                    or CorElementType.SZARRAY or CorElementType.ARRAY:
                    if (reference.IsNull)
                    {
                        return new Held(AheadKind.Null);
                    }
                    ulong address = reference.TryGetValue(out CORDB_ADDRESS at) is Cor.S_OK ? at.Value : 0;
                    return reference.Dereference() is ICorDebugStringValue text
                        ? new Held(AheadKind.Text, Text: text.String, Value: reference, Address: address)
                        : new Held(AheadKind.Reference, Value: reference, Address: address);
                case ICorDebugReferenceValue:
                    return Held.Unknown;
                case ICorDebugGenericValue primitive when primitive.Type is not CorElementType.VALUETYPE:
                    byte[] bytes = primitive.GetValueAsBytes();
                    return primitive.Type switch
                    {
                        CorElementType.BOOLEAN or CorElementType.U1 => new Held(AheadKind.Integer, bytes[0]),
                        CorElementType.I1 => new Held(AheadKind.Integer, (sbyte)bytes[0]),
                        CorElementType.CHAR or CorElementType.U2 => new Held(AheadKind.Integer, BitConverter.ToUInt16(bytes)),
                        CorElementType.I2 => new Held(AheadKind.Integer, BitConverter.ToInt16(bytes)),
                        CorElementType.I4 => new Held(AheadKind.Integer, BitConverter.ToInt32(bytes)),
                        CorElementType.U4 => new Held(AheadKind.Integer, (int)BitConverter.ToUInt32(bytes)),
                        CorElementType.I8 or CorElementType.U8 => new Held(AheadKind.Long, BitConverter.ToInt64(bytes)),
                        CorElementType.R4 => new Held(AheadKind.Single, Real: BitConverter.ToSingle(bytes)),
                        CorElementType.R8 => new Held(AheadKind.Real, Real: BitConverter.ToDouble(bytes)),
                        _ => Held.Unknown,
                    };
                case ICorDebugObjectValue structure:
                    // An enum is its number, a decimal its value, a nullable its value or null; another struct is read by its fields.
                    if (structure.OwnField("value__") is { } number)
                    {
                        return HeldOf(number);
                    }
                    return NameOf(structure) switch
                    {
                        DecimalName => DecimalBits(structure) is { } bits && DecimalOf(bits) is decimal exact ? new Held(AheadKind.Decimal, Exact: exact) : Held.Unknown,
                        NullableName => structure.OwnField("hasValue") is { } has && has.UnwrapDebugValue() is ICorDebugGenericValue flag
                            ? flag.GetValueAsBytes()[0] == 0 ? new Held(AheadKind.Null) : structure.OwnField("value") is { } inner ? HeldOf(inner) : Held.Unknown
                            : Held.Unknown,
                        _ => new Held(AheadKind.Reference, Value: structure),
                    };
                default:
                    return Held.Unknown;
            }
        }

        /// <summary>A number negated, or its bits turned over.</summary>
        internal static Held Turned(ILOpCode asked, Held value) => value.Kind switch
        {
            AheadKind.Integer => new Held(AheadKind.Integer, asked == ILOpCode.Neg ? unchecked(-(int)value.Integer) : ~(int)value.Integer),
            AheadKind.Long => new Held(AheadKind.Long, asked == ILOpCode.Neg ? unchecked(-value.Integer) : ~value.Integer),
            AheadKind.Real or AheadKind.Single when asked == ILOpCode.Neg => value with { Real = -value.Real },
            _ => Held.Unknown,
        };

        internal static bool? Truth(Held value) => value.Kind switch
        {
            AheadKind.Integer or AheadKind.Long => value.Integer != 0,
            AheadKind.Null => false,
            AheadKind.Text or AheadKind.Reference => true,
            _ => null,
        };

        /// <summary>Whether a comparing branch is taken: numbers by value (an unordered real not told), references by where
        /// they lie, null against anything known.</summary>
        internal static bool? Branches(ILOpCode asked, Held left, Held right)
        {
            bool unsigned = asked is ILOpCode.Bge_un or ILOpCode.Bge_un_s or ILOpCode.Bgt_un or ILOpCode.Bgt_un_s or ILOpCode.Ble_un or ILOpCode.Ble_un_s
                or ILOpCode.Blt_un or ILOpCode.Blt_un_s;
            int? order = (left.Kind, right.Kind) switch
            {
                (AheadKind.Integer or AheadKind.Long, AheadKind.Integer or AheadKind.Long) => unsigned
                    ? ((ulong)left.Integer).CompareTo((ulong)right.Integer)
                    : left.Integer.CompareTo(right.Integer),
                (AheadKind.Real or AheadKind.Single, AheadKind.Real or AheadKind.Single) when !double.IsNaN(left.Real) && !double.IsNaN(right.Real) => left.Real.CompareTo(right.Real),
                _ => null,
            };
            bool? equal = order is int ordered ? ordered == 0 : (left.Kind, right.Kind) switch
            {
                (AheadKind.Null, AheadKind.Null) => true,
                (AheadKind.Null, AheadKind.Text or AheadKind.Reference) or (AheadKind.Text or AheadKind.Reference, AheadKind.Null) => false,
                (AheadKind.Text or AheadKind.Reference, AheadKind.Text or AheadKind.Reference) when left.Address != 0 && right.Address != 0 => left.Address == right.Address,
                _ => null,
            };
            return asked switch
            {
                ILOpCode.Beq or ILOpCode.Beq_s => equal,
                ILOpCode.Bne_un or ILOpCode.Bne_un_s => !equal,
                // An order not known leaves the branch not known, never not taken.
                ILOpCode.Bge or ILOpCode.Bge_s or ILOpCode.Bge_un or ILOpCode.Bge_un_s => order is int ge ? ge >= 0 : null,
                ILOpCode.Bgt or ILOpCode.Bgt_s or ILOpCode.Bgt_un or ILOpCode.Bgt_un_s => order is int gt ? gt > 0 : null,
                ILOpCode.Ble or ILOpCode.Ble_s or ILOpCode.Ble_un or ILOpCode.Ble_un_s => order is int le ? le <= 0 : null,
                _ => order is int lt ? lt < 0 : null,
            };
        }

        /// <summary>Two numbers' result as the runtime computes it, 32-bit ones wrapping, floats rounded as floats; not known
        /// for a division by zero, an overflow a checked operation throws for, or anything but numbers of a kind.</summary>
        internal static Held Arithmetic(ILOpCode asked, Held left, Held right)
        {
            if (left.Kind == AheadKind.Single && right.Kind == AheadKind.Single)
            {
                float x = (float)left.Real;
                float y = (float)right.Real;
                float? single = asked switch
                {
                    ILOpCode.Add or ILOpCode.Add_ovf => x + y,
                    ILOpCode.Sub or ILOpCode.Sub_ovf => x - y,
                    ILOpCode.Mul or ILOpCode.Mul_ovf => x * y,
                    ILOpCode.Div => x / y,
                    ILOpCode.Rem => x % y,
                    _ => null,
                };
                return single is float made ? new Held(AheadKind.Single, Real: made) : Held.Unknown;
            }
            if (left.Kind == AheadKind.Real && right.Kind == AheadKind.Real)
            {
                double? real = asked switch
                {
                    ILOpCode.Add or ILOpCode.Add_ovf => left.Real + right.Real,
                    ILOpCode.Sub or ILOpCode.Sub_ovf => left.Real - right.Real,
                    ILOpCode.Mul or ILOpCode.Mul_ovf => left.Real * right.Real,
                    ILOpCode.Div => left.Real / right.Real,
                    ILOpCode.Rem => left.Real % right.Real,
                    _ => null,
                };
                return real is double done ? new Held(AheadKind.Real, Real: done) : Held.Unknown;
            }
            if (left.Kind is not (AheadKind.Integer or AheadKind.Long) || right.Kind is not (AheadKind.Integer or AheadKind.Long))
            {
                return Held.Unknown;
            }
            bool wide = left.Kind == AheadKind.Long || right.Kind == AheadKind.Long;
            long a = left.Integer;
            long b = right.Integer;
            if (asked is ILOpCode.Div_un or ILOpCode.Rem_un or ILOpCode.Add_ovf_un or ILOpCode.Sub_ovf_un or ILOpCode.Mul_ovf_un)
            {
                return Unsigned(asked, wide, a, b);
            }
            if (asked is ILOpCode.Div or ILOpCode.Rem && (b == 0 || !wide && (int)a == int.MinValue && b == -1 || wide && a == long.MinValue && b == -1))
            {
                return Held.Unknown;
            }
            try
            {
                long result = asked switch
                {
                    ILOpCode.Add => unchecked(a + b),
                    ILOpCode.Sub => unchecked(a - b),
                    ILOpCode.Mul => unchecked(a * b),
                    ILOpCode.Div => a / b,
                    ILOpCode.Rem => a % b,
                    ILOpCode.And => a & b,
                    ILOpCode.Or => a | b,
                    ILOpCode.Xor => a ^ b,
                    ILOpCode.Shl => wide ? a << (int)b : (int)a << (int)b,
                    ILOpCode.Shr => wide ? a >> (int)b : (int)a >> (int)b,
                    ILOpCode.Shr_un => wide ? (long)((ulong)a >> (int)b) : (uint)a >> (int)b,
                    ILOpCode.Add_ovf => wide ? checked(a + b) : checked((int)a + (int)b),
                    ILOpCode.Sub_ovf => wide ? checked(a - b) : checked((int)a - (int)b),
                    _ => wide ? checked(a * b) : checked((int)a * (int)b),
                };
                return wide ? new Held(AheadKind.Long, result) : new Held(AheadKind.Integer, unchecked((int)result));
            }
            catch (OverflowException)
            {
                return Held.Unknown;
            }
        }

        /// <summary>An unsigned operation's result, not known where it throws.</summary>
        private static Held Unsigned(ILOpCode asked, bool wide, long a, long b)
        {
            ulong x = wide ? unchecked((ulong)a) : unchecked((uint)(int)a);
            ulong y = wide ? unchecked((ulong)b) : unchecked((uint)(int)b);
            if (y == 0 && asked is ILOpCode.Div_un or ILOpCode.Rem_un)
            {
                return Held.Unknown;
            }
            Int128 result = asked switch
            {
                ILOpCode.Div_un => x / y,
                ILOpCode.Rem_un => x % y,
                ILOpCode.Add_ovf_un => (Int128)x + y,
                ILOpCode.Sub_ovf_un => (Int128)x - y,
                _ => (Int128)x * y,
            };
            return result < 0 || result > (wide ? ulong.MaxValue : uint.MaxValue) ? Held.Unknown
                : wide ? new Held(AheadKind.Long, unchecked((long)(ulong)result)) : new Held(AheadKind.Integer, unchecked((int)(uint)result));
        }

        internal static Held Converted(ILOpCode asked, Held value)
        {
            if (value.Kind is AheadKind.Integer or AheadKind.Long)
            {
                long a = value.Integer;
                return asked switch
                {
                    ILOpCode.Conv_i1 => new Held(AheadKind.Integer, unchecked((sbyte)a)),
                    ILOpCode.Conv_i2 => new Held(AheadKind.Integer, unchecked((short)a)),
                    ILOpCode.Conv_i4 => new Held(AheadKind.Integer, unchecked((int)a)),
                    ILOpCode.Conv_u1 => new Held(AheadKind.Integer, unchecked((byte)a)),
                    ILOpCode.Conv_u2 => new Held(AheadKind.Integer, unchecked((ushort)a)),
                    ILOpCode.Conv_u4 => new Held(AheadKind.Integer, unchecked((int)(uint)a)),
                    ILOpCode.Conv_i8 or ILOpCode.Conv_i => new Held(AheadKind.Long, value.Kind == AheadKind.Integer ? (int)a : a),
                    ILOpCode.Conv_u8 or ILOpCode.Conv_u => new Held(AheadKind.Long, value.Kind == AheadKind.Integer ? (uint)(int)a : a),
                    ILOpCode.Conv_r4 => new Held(AheadKind.Single, Real: (float)a),
                    ILOpCode.Conv_r8 => new Held(AheadKind.Real, Real: a),
                    // Unsigned as wide as it is held: a 32-bit value's own bits, not its sign spread over 64.
                    _ => new Held(AheadKind.Real, Real: value.Kind == AheadKind.Integer ? (uint)(int)a : (ulong)a),
                };
            }
            if (value.Kind is AheadKind.Real or AheadKind.Single)
            {
                return asked switch
                {
                    ILOpCode.Conv_r4 => new Held(AheadKind.Single, Real: (float)value.Real),
                    ILOpCode.Conv_r8 => value with { Kind = AheadKind.Real },
                    // A real out of a whole number's range converts to what the processor gives: not told.
                    ILOpCode.Conv_i4 when value.Real is > int.MinValue - 1.0 and < int.MaxValue + 1.0 => new Held(AheadKind.Integer, (int)value.Real),
                    ILOpCode.Conv_i8 when value.Real is > -9.2e18 and < 9.2e18 => new Held(AheadKind.Long, (long)value.Real),
                    _ => Held.Unknown,
                };
            }
            return Held.Unknown;
        }

        /// <summary>A field of an object as the path holds it: one it set, else as the program holds it, unless code it could
        /// not follow has run since. The field is the one its token names, a derived type's of the same name passed over: by its
        /// declaring type where the token is this module's own, else by its name where one type alone declares it.</summary>
        private Held Field(Held owner, int fieldToken)
        {
            if (Own(owner))
            {
                return OwnField(fieldToken);
            }
            if (module.MetadataReader.FieldName(fieldToken) is not { } name || owner.Kind is not AheadKind.Reference || owner.Value is null)
            {
                return Held.Unknown;
            }
            if (owner.Address != 0 && written.TryGetValue((owner.Address, string.Create(CultureInfo.InvariantCulture, $"{fieldToken}:{name}")), out Held set))
            {
                return set;
            }
            return heapMoved ? Held.Unknown : FieldValue(owner, fieldToken) is { } read ? HeldOf(read) : Held.Unknown;
        }

        /// <summary>An object's field as the program holds it, the one its token names (<see cref="Field"/>); null where it is
        /// not read.</summary>
        private ICorDebugValue? FieldValue(Held owner, int fieldToken)
        {
            if (module.MetadataReader.FieldName(fieldToken) is not { } name || owner.Value is null)
            {
                return null;
            }
            ICorDebugObjectValue? held = owner.Value switch
            {
                ICorDebugReferenceValue reference => reference.Dereference() as ICorDebugObjectValue,
                ICorDebugObjectValue structure => structure,
                _ => null,
            };
            int? declaredIn = module.MetadataReader.FieldOwner(fieldToken);
            (ICorDebugClass Class, mdFieldDef Field)? named = null;
            for (ICorDebugType? type = held?.ExactType; type is not null && held is not null;)
            {
                ICorDebugClass declaring = type.Class;
                if (declaredIn is int own)
                {
                    if (declaring.Token.Value == (uint)own && debugger.FindModule(declaring.Module) == module)
                    {
                        return held.GetFieldValue(declaring, new mdFieldDef(checked((uint)fieldToken)));
                    }
                }
                else if (declaring.FieldNamed(name) is { IsNil: false } field)
                {
                    if (named is not null)
                    {
                        return null;
                    }
                    named = (declaring, field);
                }
                type = type.TryGetBase(out ICorDebugType? next) is Cor.S_OK ? next : null;
            }
            return named is var (at, found) && held is not null ? held.GetFieldValue(at, found) : null;
        }

        private Held StaticField(int fieldToken)
        {
            if (module.MetadataReader.FieldName(fieldToken) is not { } name)
            {
                return Held.Unknown;
            }
            if (written.TryGetValue((0, string.Create(CultureInfo.InvariantCulture, $"{fieldToken}:{name}")), out Held set))
            {
                return set;
            }
            // A decimal's constants (Zero, One, MinusOne) are fixed.
            if (module.MetadataReader.FieldDeclaringType(fieldToken) == DecimalName && DecimalConstant(name) is decimal constant)
            {
                return new Held(AheadKind.Decimal, Exact: constant);
            }
            if (heapMoved || module.MetadataReader.FieldOwner(fieldToken) is not int owner)
            {
                return Held.Unknown;
            }
            ICorDebugClass declaring = module.Module.GetClassFromToken(new mdTypeDef(checked((uint)owner)));
            return declaring.TryGetStaticFieldValue(new mdFieldDef(checked((uint)fieldToken)), frame, out ICorDebugValue? value) is Cor.S_OK ? HeldOf(value) : Held.Unknown;
        }

        /// <summary>A field the path sets: kept by where its object lies; one of an object it cannot place may be any, so no
        /// field read is told from then on.</summary>
        private void Write(Held owner, int fieldToken, Held value, int offset)
        {
            if (Own(owner))
            {
                StoreOwn(fieldToken, value, offset);
                return;
            }
            string? name = module.MetadataReader.FieldName(fieldToken);
            if (name is null)
            {
                CodeRan();
                return;
            }
            if (owner.Kind == AheadKind.Reference && owner.Value is null)
            {
                // A static field's (or a new object's, which nothing else reads).
                written[(0, string.Create(CultureInfo.InvariantCulture, $"{fieldToken}:{name}"))] = value;
                return;
            }
            if (owner.Address == 0)
            {
                CodeRan();
                return;
            }
            written[(owner.Address, string.Create(CultureInfo.InvariantCulture, $"{fieldToken}:{name}"))] = value;
        }

        /// <summary>A call: a string's equality, length or emptiness answered from the strings, a decimal's operators from
        /// the decimals, a nullable's made or read where it is known, a method that only reads a field read as that field, and
        /// any other run nowhere, its result not known and every field from then on with it. False for a token of no method,
        /// or a decimal's operator that throws for the decimals it is given.</summary>
        private bool Call(int callToken, int offset)
        {
            if (module.MetadataReader.ShapeOf(callToken) is not { } shape)
            {
                return false;
            }
            if (shape.DeclaringType == "System.String" && Strings(shape) is { } answered)
            {
                stack.Add(answered);
                return true;
            }
            if (shape.DeclaringType is DecimalName or NullableName && OwnCall(shape, offset) is { } done)
            {
                return done;
            }
            if (module.MetadataReader.FieldReadBy(callToken) is var (field, isStatic))
            {
                // A struct's getter called at its address reads the struct the address points to, writing nothing through it.
                stack.Add(isStatic ? StaticField(field) : Field(stack.Count > 0 && stack[^1].Kind is AheadKind.LocalAddress or AheadKind.FieldAddress ? Pointed(Take()) : Pop(), field));
                return true;
            }
            PopMany(shape.Parameters + (shape.HasThis ? 1 : 0));
            if (shape.ReturnsValue)
            {
                stack.Add(Held.Unknown);
            }
            CodeRan();
            return true;
        }

        /// <summary>What string.op_Equality, op_Inequality, Length, IsNullOrEmpty answer of strings the path knows, the
        /// operands taken off the stack; null, taking nothing, for any other call or a string not known.</summary>
        private Held? Strings(ModuleMetadataReader.CallShape shape)
        {
            int taken = shape.Parameters + (shape.HasThis ? 1 : 0);
            if (stack.Count < taken || stack.Skip(stack.Count - taken).Any(v => v.Kind is not (AheadKind.Text or AheadKind.Null)))
            {
                return null;
            }
            Held[] operands = [.. stack.Skip(stack.Count - taken)];
            Held? answer = (shape.Name, operands) switch
            {
                ("op_Equality", [var a, var b]) => Held.Of(a.Text == b.Text),
                ("op_Inequality", [var a, var b]) => Held.Of(a.Text != b.Text),
                ("get_Length", [{ Kind: AheadKind.Text } s]) => new Held(AheadKind.Integer, s.Text!.Length),
                ("IsNullOrEmpty", [var s]) => Held.Of(string.IsNullOrEmpty(s.Text)),
                _ => null,
            };
            if (answer is not null)
            {
                PopMany(taken);
            }
            return answer;
        }

        /// <summary>A call of a decimal's or a nullable's that runs nothing of the program's: a constructor of one where an
        /// address points, a nullable's HasValue, Value and GetValueOrDefault where it is known, a nullable's conversions, and a
        /// decimal's operators and conversions from numbers, answered where its values are known and not known where they are
        /// not; true once taken, false for an operator that throws for its values, null, taking nothing, for any other.</summary>
        private bool? OwnCall(ModuleMetadataReader.CallShape shape, int offset)
        {
            int taken = shape.Parameters + (shape.HasThis ? 1 : 0);
            if (stack.Count < taken)
            {
                return null;
            }
            if (shape is { HasThis: true, Name: ".ctor" } && stack[^taken] is { Kind: AheadKind.LocalAddress or AheadKind.FieldAddress } at)
            {
                Held made = Made(shape) ?? Held.Unknown;
                Take();
                Assign(at, made, offset);
                return true;
            }
            if (shape is { DeclaringType: NullableName, HasThis: true, Parameters: 0 } && stack[^1] is { Kind: AheadKind.LocalAddress or AheadKind.FieldAddress } read)
            {
                Held value = Pointed(read);
                Held? answer = shape.Name switch
                {
                    "get_HasValue" when value.Known => Held.Of(value.Kind != AheadKind.Null),
                    "get_Value" or "GetValueOrDefault" when value.Known && value.Kind != AheadKind.Null => value,
                    _ => null,
                };
                if (answer is not { } known)
                {
                    return null;
                }
                Take();
                stack.Add(known);
                return true;
            }
            if (shape.HasThis || !shape.Name.StartsWith("op_", StringComparison.Ordinal))
            {
                return null;
            }
            Held[] operands = [.. stack.Skip(stack.Count - taken)];
            PopMany(taken);
            Held? result = shape.DeclaringType == NullableName
                ? shape.Name switch
                {
                    "op_Implicit" when operands[0].Known => operands[0],
                    "op_Explicit" when operands[0].Known && operands[0].Kind != AheadKind.Null => operands[0],
                    _ => null,
                }
                : DecimalOperator(shape, operands);
            stack.Add(result ?? Held.Unknown);
            // An operator that throws for the values it is given goes where the path cannot tell.
            return result is not { Known: false };
        }

        /// <summary>What a decimal's or a nullable's constructor makes of the values on the stack, taken off it; null, taking
        /// nothing, for any other constructor.</summary>
        private Held? Made(ModuleMetadataReader.CallShape shape)
        {
            if (shape.Name != ".ctor" || shape.DeclaringType is not (DecimalName or NullableName) || stack.Count < shape.Parameters)
            {
                return null;
            }
            Held[] arguments = [.. stack.Skip(stack.Count - shape.Parameters)];
            PopMany(shape.Parameters);
            return shape.DeclaringType == NullableName ? arguments is [var value] ? value : Held.Unknown : DecimalMade(shape.ParameterTypes, arguments);
        }

        /// <summary>A decimal as its constructor makes it of numbers, as the runtime does; not known for one not known, or one
        /// it refuses.</summary>
        private static Held DecimalMade(ImmutableArray<string> types, Held[] arguments)
        {
            try
            {
                decimal? made = (types, arguments) switch
                {
                    (["int"], [{ Kind: AheadKind.Integer } a]) => new decimal((int)a.Integer),
                    (["uint"], [{ Kind: AheadKind.Integer } a]) => new decimal(unchecked((uint)(int)a.Integer)),
                    (["long"], [{ Kind: AheadKind.Long or AheadKind.Integer } a]) => new decimal(a.Integer),
                    (["ulong"], [{ Kind: AheadKind.Long or AheadKind.Integer } a]) => new decimal(unchecked((ulong)a.Integer)),
                    (["float"], [{ Kind: AheadKind.Single or AheadKind.Real } a]) => new decimal((float)a.Real),
                    (["double"], [{ Kind: AheadKind.Single or AheadKind.Real } a]) => new decimal(a.Real),
                    (["int", "int", "int", "bool", "byte"], [{ Kind: AheadKind.Integer } low, { Kind: AheadKind.Integer } middle, { Kind: AheadKind.Integer } high,
                        { Kind: AheadKind.Integer } negative, { Kind: AheadKind.Integer } scale]) =>
                        new decimal((int)low.Integer, (int)middle.Integer, (int)high.Integer, negative.Integer != 0, unchecked((byte)scale.Integer)),
                    _ => null,
                };
                return made is decimal exact ? new Held(AheadKind.Decimal, Exact: exact) : Held.Unknown;
            }
            catch (Exception error) when (error is OverflowException or ArgumentOutOfRangeException)
            {
                return Held.Unknown;
            }
        }

        /// <summary>A decimal's operator or conversion of known values as the runtime computes it, not known where it throws
        /// for them; null for a value not known, or an operator it does not answer.</summary>
        private static Held? DecimalOperator(ModuleMetadataReader.CallShape shape, Held[] operands)
        {
            try
            {
                return (shape.Name, operands) switch
                {
                    ("op_Implicit", [{ Kind: AheadKind.Integer or AheadKind.Long } number]) => shape.ParameterTypes[0] switch
                    {
                        "ulong" => Exact(unchecked((ulong)number.Integer)),
                        "uint" => Exact(unchecked((uint)(int)number.Integer)),
                        "sbyte" or "byte" or "short" or "ushort" or "char" or "int" or "long" => Exact(number.Integer),
                        _ => null,
                    },
                    ("op_Explicit", [{ Kind: AheadKind.Single or AheadKind.Real } real]) when shape.ReturnType == "decimal" =>
                        Exact(shape.ParameterTypes[0] == "float" ? (decimal)(float)real.Real : (decimal)real.Real),
                    ("op_Addition", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Exact(a.Exact + b.Exact),
                    ("op_Subtraction", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Exact(a.Exact - b.Exact),
                    ("op_Multiply", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Exact(a.Exact * b.Exact),
                    ("op_Division", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Exact(a.Exact / b.Exact),
                    ("op_Modulus", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Exact(a.Exact % b.Exact),
                    ("op_UnaryNegation", [{ Kind: AheadKind.Decimal } a]) => Exact(-a.Exact),
                    ("op_UnaryPlus", [{ Kind: AheadKind.Decimal } a]) => a,
                    ("op_Increment", [{ Kind: AheadKind.Decimal } a]) => Exact(a.Exact + 1),
                    ("op_Decrement", [{ Kind: AheadKind.Decimal } a]) => Exact(a.Exact - 1),
                    ("op_Equality", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Held.Of(a.Exact == b.Exact),
                    ("op_Inequality", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Held.Of(a.Exact != b.Exact),
                    ("op_LessThan", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Held.Of(a.Exact < b.Exact),
                    ("op_LessThanOrEqual", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Held.Of(a.Exact <= b.Exact),
                    ("op_GreaterThan", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Held.Of(a.Exact > b.Exact),
                    ("op_GreaterThanOrEqual", [{ Kind: AheadKind.Decimal } a, { Kind: AheadKind.Decimal } b]) => Held.Of(a.Exact >= b.Exact),
                    _ => null,
                };
            }
            catch (Exception error) when (error is OverflowException or DivideByZeroException)
            {
                return Held.Unknown;
            }

            static Held Exact(decimal value) => new(AheadKind.Decimal, Exact: value);
        }

        /// <summary>A decimal's constant field by its name; null for another.</summary>
        private static decimal? DecimalConstant(string name) => name switch
        {
            nameof(decimal.Zero) => decimal.Zero,
            nameof(decimal.One) => decimal.One,
            nameof(decimal.MinusOne) => decimal.MinusOne,
            nameof(decimal.MaxValue) => decimal.MaxValue,
            nameof(decimal.MinValue) => decimal.MinValue,
            _ => null,
        };

        internal static bool Inside(int start, int length, int offset) => offset >= start && offset < start + length;

        /// <summary>The offsets every way on from <paramref name="from"/> may reach, each branch both ways, and a handler
        /// wherever any instruction of its try block is reached (<paramref name="also"/>'s too).</summary>
        private static HashSet<int> Reached(IReadOnlyList<int> from, IReadOnlyList<CilInstruction> code, Dictionary<int, int> index, ImmutableArray<ExceptionRegion> regions,
            HashSet<int> also)
        {
            HashSet<int> reached = [];
            Stack<int> pending = new(from);
            bool grew = true;
            while (grew)
            {
                while (pending.TryPop(out int offset))
                {
                    if (!index.TryGetValue(offset, out int at) || !reached.Add(offset))
                    {
                        continue;
                    }
                    CilInstruction instruction = code[at];
                    int? next = at + 1 < code.Count ? code[at + 1].Offset : null;
                    switch (instruction.Code)
                    {
                        case ILOpCode.Br or ILOpCode.Br_s or ILOpCode.Leave or ILOpCode.Leave_s:
                            pending.Push(instruction.Target);
                            break;
                        case ILOpCode.Ret or ILOpCode.Throw or ILOpCode.Rethrow or ILOpCode.Endfinally or ILOpCode.Endfilter:
                            break;
                        case ILOpCode.Switch:
                            foreach (int target in (int[])instruction.Operand!)
                            {
                                pending.Push(target);
                            }
                            if (next is int after)
                            {
                                pending.Push(after);
                            }
                            break;
                        default:
                            if (instruction.OpCode.FlowControl == System.Reflection.Emit.FlowControl.Cond_Branch)
                            {
                                pending.Push(instruction.Target);
                            }
                            if (next is int on)
                            {
                                pending.Push(on);
                            }
                            break;
                    }
                }
                grew = false;
                foreach (ExceptionRegion region in regions)
                {
                    int entry = region.Kind == ExceptionRegionKind.Filter ? region.FilterOffset : region.HandlerOffset;
                    if (!reached.Contains(entry) && reached.Concat(also).Any(offset => Inside(region.TryOffset, region.TryLength, offset)))
                    {
                        pending.Push(entry);
                        if (region.Kind == ExceptionRegionKind.Filter)
                        {
                            pending.Push(region.HandlerOffset);
                        }
                        grew = true;
                    }
                }
            }
            return reached;
        }

        /// <summary>The statements ahead none of whose code the path runs or may run, as their symbols place them.</summary>
        private static List<AheadSpan> WontRun(IReadOnlyList<ModuleMetadataReader.Point> points, IReadOnlyList<CilInstruction> code, HashSet<int> ahead, HashSet<int> visited,
            HashSet<int> mayRun)
        {
            List<AheadSpan> spans = [];
            for (int i = 0; i < points.Count; i++)
            {
                ModuleMetadataReader.Point point = points[i];
                if (point.IsHidden)
                {
                    continue;
                }
                int end = i + 1 < points.Count ? points[i + 1].Offset : int.MaxValue;
                List<int> its = [.. code.Select(c => c.Offset).Where(offset => offset >= point.Offset && offset < end && ahead.Contains(offset))];
                if (its.Count > 0 && its.All(offset => !visited.Contains(offset) && !mayRun.Contains(offset)))
                {
                    spans.Add(new AheadSpan(point.StartLine, point.StartColumn, point.EndLine, point.EndColumn));
                }
            }
            return spans;
        }

        /// <summary>The line (from one) of the statement an IL offset is in.</summary>
        private static int? LineOf(IReadOnlyList<ModuleMetadataReader.Point> points, int offset) =>
            points.LastOrDefault(p => !p.IsHidden && p.Offset <= offset) is { Document: not null } point ? point.StartLine : null;

        /// <summary>The last value each named local of a number, a bool, a char, an enum, a decimal or a string, or a nullable
        /// of one, takes on each line the path runs; on the stop's line, as it runs from the stop, before the path first leaves
        /// it, never on a later turn of a loop.</summary>
        private List<AheadValue> ValuesAhead(IReadOnlyList<ModuleMetadataReader.Point> points, int? stopLine)
        {
            Dictionary<(int Line, string Name), string> shown = [];
            int first = storedAtStop < 0 ? stored.Count : storedAtStop;
            foreach ((int at, (int offset, int local, int field, Held value)) in stored.Index())
            {
                if (LineOf(points, offset) is not int line || line == stopLine && at >= first || Declared(local, field, offset) is not var (name, declared)
                    || Said(declared, value) is not { } said)
                {
                    continue;
                }
                shown[(line, name)] = said;
            }
            return [.. shown.Select(entry => new AheadValue(entry.Key.Line, entry.Key.Name, entry.Value))];
        }

        /// <summary>The local a store went to, by its name and as the program holds it now: a slot's by its symbols' name in
        /// scope there, a state machine's field by the local it holds; null where either is not read.</summary>
        private (string Name, ICorDebugValue Declared)? Declared(int local, int field, int offset)
        {
            if (local >= 0)
            {
                return module.MetadataReader.GetLocalVariableName(token, local, offset, version) is { } name && debugger.TryLocalOf(frame, local) is { } declared
                    ? (name, declared) : null;
            }
            return HoistedName(field) is { } hoisted && FieldValue(Argument(0), field) is { } held ? (hoisted, held) : null;
        }

        /// <summary>A value as Variables writes one of its local's type (<paramref name="declared"/>, the local as the program
        /// holds it): a bool, a char, a number, an enum, a decimal or a string, a nullable of one or null; null for any other.</summary>
        private static string? Said(ICorDebugValue declared, Held value) => (declared.Type, value.Kind) switch
        {
            (CorElementType.STRING or CorElementType.CLASS, AheadKind.Text) => SymbolDisplay.FormatLiteral(value.Text!, quote: true),
            (CorElementType.STRING or CorElementType.CLASS, AheadKind.Null) => "null",
            (CorElementType.VALUETYPE, _) => declared.UnwrapDebugValue() is ICorDebugObjectValue structure ? StructureSaid(structure, value) : null,
            _ => PrimitiveSaid(declared.Type, value),
        };

        /// <summary>A primitive as Variables writes it (<see cref="PrimitiveText"/>); null for a value not of its kind.</summary>
        private static string? PrimitiveSaid(CorElementType type, Held value)
        {
            byte[]? bytes = (type, value.Kind) switch
            {
                (CorElementType.R4, AheadKind.Real or AheadKind.Single) => BitConverter.GetBytes((float)value.Real),
                (CorElementType.R8, AheadKind.Real or AheadKind.Single) => BitConverter.GetBytes(value.Real),
                (CorElementType.BOOLEAN or CorElementType.CHAR or CorElementType.I1 or CorElementType.U1 or CorElementType.I2 or CorElementType.U2 or CorElementType.I4
                    or CorElementType.U4, AheadKind.Integer) => BitConverter.GetBytes(value.Integer),
                (CorElementType.I8 or CorElementType.U8 or CorElementType.I or CorElementType.U, AheadKind.Integer or AheadKind.Long) => BitConverter.GetBytes(value.Integer),
                _ => null,
            };
            return bytes is null ? null : PrimitiveText(type, bytes);
        }

        /// <summary>A struct's value as Variables writes it: an enum's by its members, a decimal's, a nullable's as its value or
        /// null; null for another struct.</summary>
        private static string? StructureSaid(ICorDebugObjectValue structure, Held value)
        {
            if (structure.OwnField("value__") is { } number)
            {
                return PrimitiveSaid(number.Type, value) is { } text
                    ? GetEnumDisplayValue(structure.Class.Module.GetMetaDataInterface<IMetaDataImport>(), structure.Class.Token, text) : null;
            }
            return (NameOf(structure), value.Kind) switch
            {
                (DecimalName, AheadKind.Decimal) => DecimalText(value.Exact),
                (NullableName, AheadKind.Null) => "null",
                (NullableName, _) => structure.OwnField("value") is { } inner ? Said(inner, value) : null,
                _ => null,
            };
        }

        /// <summary>A struct's type by its full name, a generic one's by its definition's.</summary>
        private static string NameOf(ICorDebugObjectValue structure) => MetadataTypeNames.Of(structure.Class.Module.GetMetaDataInterface<IMetaDataImport>(), structure.Class.Token);

        private const string DecimalName = "System.Decimal";
        private const string NullableName = "System.Nullable`1";
    }
}
