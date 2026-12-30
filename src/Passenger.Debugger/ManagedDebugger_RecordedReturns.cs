using System.Globalization;
using System.Reflection.Metadata;
using Passenger.Core;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>What the calls of a step returned in a method the recorder moved, whose calls the runtime finds no more (it looks for them
/// in the IL it has now): from what the recorder kept as each returned, a value stored at once from the local it is in, and
/// one of the program's own method, which nothing else tells, from its return's record.</summary>
public partial class ManagedDebugger
{
    /// <summary>A call of a stepped statement in moved code: its offset, the local it is stored in at once and that store's offset,
    /// its method's token and label, and what it returns.</summary>
    private sealed record ReadCall(int Offset, int? Local, int StoredAt, int Token, string Method, RecordedType Returned);

    /// <summary>A step over in moved code: where its thread had read to and how far the calls were recorded as it began, the
    /// recorded call it steps in, and the calls whose values it lists.</summary>
    private sealed record ReadWatch(int ThreadId, ReadsMark Mark, ulong Head, ulong Call, IReadOnlyList<ReadCall> Calls)
    {
        /// <summary>What the statement had read before an await it went on after, on another thread.</summary>
        public IReadOnlyList<KeptRead> Before { get; init; } = [];

        /// <summary>The method the step began straight after the return of, whose value, listed as it returned, is handed over only now.</summary>
        public int? Returned { get; init; }
    }

    /// <summary>The method a step out listed the return of, and how far the calls were recorded then.</summary>
    private (int Token, ulong Head)? _returnListed;

    private ReadWatch? _readWatch;

    /// <summary>Watches a statement's <paramref name="calls"/> in moved code by what is recorded from now on.</summary>
    private void WatchReads(ICorDebugThread thread, ICorDebugILFrame frame, ModuleInfo module, int? version, IReadOnlyList<(int Offset, int Token, string Method)> calls)
    {
        if (calls.Count == 0 || _recorder is not { } region || module.MetadataReader.MethodIL(frame.Function.Token, version) is not { } il
            || RecorderSlots.Open(region, (uint)thread.Id) is not [.., { Position: not RecorderLayout.NoPosition } open])
        {
            return;
        }
        IReadOnlyList<CilInstruction> code = CilInstructionDecoder.Decode(il);
        List<ReadCall> watched = [];
        foreach ((int offset, int called, string method) in calls)
        {
            int next = code.Index().FirstOrDefault(each => each.Item.Offset == offset).Index + 1;
            int? local = next < code.Count ? code[next].Code switch
            {
                ILOpCode.Stloc_0 or ILOpCode.Stloc_1 or ILOpCode.Stloc_2 or ILOpCode.Stloc_3 => (int)code[next].Code - (int)ILOpCode.Stloc_0,
                ILOpCode.Stloc or ILOpCode.Stloc_s => code[next].Index,
                _ => null,
            } : null;
            watched.Add(new ReadCall(offset, local, next < code.Count ? code[next].Offset : -1, called, method, RecordedTypes.Returned(module.MetadataReader, called)));
        }
        region.Write64(RecorderLayout.Header.Stepped, (ulong)(Planned(module, frame.Function.Token) ?? 0));
        _readWatch = new ReadWatch(thread.Id, KeptReads.MarkOf(region, (uint)thread.Id), region.Read64(RecorderLayout.Header.Head), open.Position, watched)
        {
            Returned = _returnListed is var (token, head) && head == region.Read64(RecorderLayout.Header.Head) ? token : null,
        };
    }

    /// <summary>Follows the watched statement to where its await resumed, on <paramref name="thread"/>, in a run of its own.</summary>
    private void FollowReads(ICorDebugThread thread)
    {
        if (_readWatch is { } watch && _recorder is { } region
            && RecorderSlots.Open(region, (uint)thread.Id) is [.., { Position: not RecorderLayout.NoPosition } open])
        {
            _readWatch = watch with
            {
                ThreadId = thread.Id,
                Before = [.. watch.Before, .. KeptReads.Since(region, (uint)watch.ThreadId, watch.Mark, watch.Call)],
                Mark = KeptReads.MarkOf(region, (uint)thread.Id),
                Call = open.Position,
            };
        }
    }

    /// <summary>Lists what the watched calls returned, the step having stopped where <paramref name="frame"/> stands.</summary>
    private async Task TakeReads(ICorDebugThread thread, ICorDebugILFrame frame)
    {
        if (_readWatch is not { } watch)
        {
            return;
        }
        _readWatch = null;
        // By its recorded call, as a handler's frame there is another.
        if (watch.ThreadId != thread.Id || _recorder is not { } region || FindModule(frame.Function.Module) is not { } module
            || RecorderSlots.Open(region, (uint)thread.Id) is not [.., var open] || open.Position != watch.Call)
        {
            return;
        }
        IReadOnlyList<KeptRead> reads = [.. watch.Before, .. KeptReads.Since(region, (uint)thread.Id, watch.Mark, watch.Call)];
        List<RingRecord> returns = [.. RingRecords.Read(region, watch.Head, region.Read64(RecorderLayout.Header.Head), out _)
            .Where(record => record.Kind == RecorderLayout.RecordKind.Return && record.Thread == (uint)thread.Id)];
        static bool Gave(ReadCall call, KeptRead read) =>
            read.Kind != RecorderLayout.ReadKind.Back && (read.Offset == call.Offset || call.Local is not null && read.Offset == call.StoredAt);
        KeptRead? listed = watch.Returned is int left ? reads.FirstOrDefault(each => watch.Calls.Any(call => call.Token == left && Gave(call, each))) : null;
        foreach (ReadCall call in watch.Calls)
        {
            KeptRead? read = reads.LastOrDefault(each => !ReferenceEquals(each, listed) && Gave(call, each));
            if (read is not null && call.Local is int local && watch.Calls.Count(each => each.Local == local) == 1 && TryLocalOf(frame, local) is { } held)
            {
                await Take(thread, Referred(held), call.Method);
            }
            else if (read is { Kind: RecorderLayout.ReadKind.Bytes } referred && call.Returned.Pointee is { } to)
            {
                if (referred.Words.Length == 0 || IsReference(to.Element))
                {
                    TakeObject(thread, module, call.Method, to, referred.Words is [var address, ..] ? address : 0, referred.Collections);
                }
                else
                {
                    await TakeBytes(thread, module, call.Method, to, [.. referred.Words.SelectMany(BitConverter.GetBytes)], referred.Collections);
                }
            }
            else if (read is { Kind: RecorderLayout.ReadKind.Whole } whole)
            {
                await TakeBytes(thread, module, call.Method, call.Returned, BitConverter.GetBytes(whole.Words[0]), whole.Collections);
            }
            else if (read is { Kind: RecorderLayout.ReadKind.Reference } reference)
            {
                TakeObject(thread, module, call.Method, call.Returned, reference.Words.Length == 0 ? 0 : reference.Words[0], reference.Collections);
            }
            else if (read is null && returns.LastOrDefault(record => FunctionOf(region, record.Function) is { } method && ReferenceEquals(method.Module, module)
                && method.Token == call.Token) is { Kind: RecorderLayout.RecordKind.Return } returned)
            {
                await TakeRecord(thread, region, returned, call.Method);
            }
            frame = StoppedFrame(thread) as ICorDebugILFrame ?? frame;
        }
    }

    /// <summary>What the method a step just left returned to moved code, by its return's record, the newest of its thread's; false where
    /// it isn't recorded.</summary>
    private async Task<bool> TakeRecordedReturn(ICorDebugThread thread)
    {
        if (_recorder is not { } region || _stepBegan is not { } began || began.ThreadId != thread.Id)
        {
            return false;
        }
        ulong head = region.Read64(RecorderLayout.Header.Head);
        ulong from = head > RecentRecords ? head - RecentRecords : 0;
        // From a chunk's start, where a record begins.
        from -= from % region.Read32(RecorderLayout.Header.ChunkSize);
        if (RingRecords.Read(region, from, head, out _).LastOrDefault(record => record.Thread == (uint)thread.Id) is not { Kind: RecorderLayout.RecordKind.Return } record
            || FunctionOf(region, record.Function) is not { Returned.Element: not CorElementType.END } method || method.Module.MetadataReader.DescribeCall(method.Token) is not { } called
            || MethodLabel(called) != began.Method)
        {
            return false;
        }
        await TakeRecord(thread, region, record, began.Method);
        _returnListed = (method.Token, head);
        return true;
    }

    /// <summary>How much of the ring is looked through for the newest record of a thread's.</summary>
    private const ulong RecentRecords = 1 << 20;

    private async Task TakeRecord(ICorDebugThread thread, RecorderRegion region, RingRecord record, string label)
    {
        if (FunctionOf(region, record.Function) is not { } method || record.Values(region) is not [var value, ..])
        {
            return;
        }
        if (value.Kind == RecorderLayout.ValueKind.Object)
        {
            TakeObject(thread, method.Module, label, method.Returned, value.Address ?? 0, record.Collections);
        }
        else if (value.Kind == RecorderLayout.ValueKind.Bytes && !value.Cut)
        {
            await TakeBytes(thread, method.Module, label, method.Returned, value.Bytes, record.Collections);
        }
    }

    /// <summary>Lists a value of bytes, by the type the runtime made of the one declared; none where it made none, nor of a struct holding
    /// an object a collection may have moved since.</summary>
    private async Task TakeBytes(ICorDebugThread thread, ModuleInfo module, string label, RecordedType returned, byte[] bytes, uint collections)
    {
        if (PrimitiveSize(returned.Element) is int width && width <= bytes.Length)
        {
            // A value of the primitive's own type, which a class of its name's is not.
            if (thread.CreateEval().CreateValue(returned.Element, null) is ICorDebugGenericValue made)
            {
                made.SetValue(bytes[..width]);
                await Take(thread, made, label);
            }
            return;
        }
        // Read as wide as a register, or as the struct with what lies past it.
        if (RuntimeTypeOf(module, returned) is not { } type || DeclaredLayout(module, returned) is not { } layout || SizeOf(layout) is not (> 0 and int size) || size > bytes.Length
            || collections != CollectionsNow && HoldsReferences(layout))
        {
            return;
        }
        // As long as its box may ask, whose end is padded.
        byte[] whole = new byte[(size + 15) & ~15];
        bytes.AsSpan(0, size).CopyTo(whole);
        TakeOn(thread);
        _returned.Add(await Box(new Unboxed(label, type, whole, GetCorDebugTypeFriendlyName(type), AliasTypeName(type)), thread));
    }

    private bool HoldsReferences(ObjectLayout layout) =>
        layout.Fields.Any(field => IsReference(field.Kind) || field.Kind == CorElementType.VALUETYPE && (LayoutOf(field.Type.token1) is not { } inner || HoldsReferences(inner)));

    /// <summary>Lists an object where it lies, or null; none where a collection may have moved it since.</summary>
    private void TakeObject(ICorDebugThread thread, ModuleInfo module, string label, RecordedType returned, ulong address, uint collections)
    {
        if (address == 0)
        {
            TakeOn(thread);
            _returned.Add(new ReturnedValue(label, null, returned.Name, RuntimeTypeOf(module, returned) is { } type ? AliasTypeName(type) : "System.Object", null));
            return;
        }
        if (collections != CollectionsNow || _process is not ICorDebugProcess5 heap || TableAt(address) is null
            || heap.TryGetObject(new CORDB_ADDRESS(address), out ICorDebugObjectValue? found) is not Cor.S_OK || found is not ICorDebugHeapValue2 held)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"What {label} returned was moved by a collection since, or can't be read"));
            return;
        }
        ICorDebugType its = found.ExactType;
        TakeOn(thread);
        _returned.Add(new ReturnedValue(label, held.CreateHandle(CorDebugHandleType.HANDLE_STRONG), GetCorDebugTypeFriendlyName(its), AliasTypeName(its), null));
    }
}
