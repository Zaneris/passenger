using System.Buffers.Binary;
using System.Globalization;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.ExpressionEvaluator;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>When Did This Change?: where a value shown at a stop, live or a recorded moment's, was last another, looked for back
/// through what the recorder copied of each call. An object's field is sought in every call given that object, known by its
/// address, which is its own only between two collections, or where a frame still open tells what its this was before one; an
/// argument in the calls of its method, and a returned value in its method's returns. What isn't sure is never said: where
/// nothing tells, the answer says why (#3795).</summary>
public partial class ManagedDebugger
{
    /// <summary>What was asked about: its value there and as shown, what a moment holds of it (null for a moment that says
    /// nothing), the newest moment that may, the one it is asked at (null at the live stop), and whether its change is where it
    /// became what it is (an argument given, a value returned), not where it was last another.</summary>
    private sealed record AskedValue(SeenValue Now, string Shown, Func<KeptMoment, (SeenValue Value, string Shown)?> In, int UpTo, int? At, bool Given)
    {
        /// <summary>For what a call returned, the method's label, as its row's name for an expression says nothing.</summary>
        public Words? Named { get; init; }

        /// <summary>What the search met that nothing sure can be said of: a collection between, or a field past what is copied.</summary>
        public Unsure Met { get; } = new();
    }

    private sealed class Unsure
    {
        public bool Collected { get; set; }
        public bool Deep { get; set; }
    }

    /// <summary>Where the value of <paramref name="expression"/> last changed: asked in a frame of the live stop, or in frame
    /// <paramref name="momentFrame"/> of the moment numbered <paramref name="moment"/>.</summary>
    public async Task<ChangeFound> WhenChanged(string expression, int? frameId, int? moment, int momentFrame, int? line = null)
    {
        if (_recorder is not { } region || (region.State & RecorderLayout.States.Loaded) == 0)
        {
            return new ChangeFound(null, _unrecorded ?? DebuggerWords.ChangeUnrecorded);
        }
        ReadRecorded();
        try
        {
            if (LastChange.PathOf(expression) is [var name] && name != "this" && (moment is int past ? StandingAt(past, momentFrame, line) : StandingLive(frameId)) is var (call, stands)
                && LineChanged(call, name, stands) is { } set)
            {
                return set;
            }
            (AskedValue? asked, Words? why) = moment is int at ? AskedAt(expression, at, momentFrame) : await AskedLiveAsync(expression, frameId);
            return asked is null ? new ChangeFound(null, why ?? DebuggerWords.ChangeOfNoKind(expression)) : ChangeOf(expression, asked);
        }
        catch (Exception error) when (error is EvalException or DebuggerException || Failures.OfRuntime(error))
        {
            _logger?.Invoke($"When {expression} changed could not be told: {error}");
            return new ChangeFound(null, DebuggerWords.CouldNotRead(expression, DebuggerException.Of(error)));
        }
    }

    /// <summary>The recorded call a frame of the live stop is, whose lines go up to where it stands; null for one not recorded.</summary>
    private (KeptMoment Call, int? Line)? StandingLive(int? frameId)
    {
        CompiledExpressionEvaluationContext context = ContextOf(frameId);
        ICorDebugILFrame frame = GetIlFrameForThreadIdAndStackDepth(context.ThreadId, context.StackDepth);
        if (_threads.GetValueOrDefault(context.ThreadId.Value)?.Thread is not { } thread || FindModule(frame.Function.Module) is not { } module)
        {
            return null;
        }
        int token = frame.Function.Token;
        return OwnCallOf(thread, frame, MethodRecorded(module, module.MetadataReader.GetStateMachineKickoffMethodToken(token) ?? token)) is { } own ? (own, null) : null;
    }

    /// <summary>The call a past stop's frame is, and which of its lines it stands at: the one asked for, a return's last, a caller's
    /// that made the call; null where that isn't known.</summary>
    private (KeptMoment Call, int? Line)? StandingAt(int moment, int frame, int? line)
    {
        if (Find(moment) is not { } kept || CallOfFrame(kept, frame) is not { } call || LinesOf(call.Moment.Index) is not { } lines)
        {
            return null;
        }
        if (frame == 0)
        {
            return kept.Moment.Kind switch
            {
                MomentKind.Call => (call, line ?? 0),
                MomentKind.Return when lines.Runs[^1].Gap == LineGap.None => (call, null),
                _ => LineHolding(lines, kept, kept.Moment.Place.Line) is int its ? (call, its) : null,
            };
        }
        KeptMoment below = kept;
        while (below.Parent is int above && above != call.Moment.Index && Find(above) is { } up)
        {
            below = up;
        }
        return below.Moment.CalledAt is int called && LineHolding(lines, below, called) is int made ? (call, made) : null;
    }

    /// <summary>The change looked for from the moment asked at back, and what is said of it.</summary>
    private ChangeFound ChangeOf(string expression, AskedValue asked)
    {
        Words value = asked.Named ?? Words.Verbatim(expression);
        Dictionary<int, string> shown = [];
        LastChange change = LastChange.Find(asked.Now, Seen(asked.UpTo));
        string now = asked.Shown;
        if (change.Was is not { } was)
        {
            KeptMoment? first = change.Since is { } oldest ? Find(oldest.Moment) : null;
            Words said = first is null ? asked.Met.Deep ? DebuggerWords.ChangeTooDeep(value) : DebuggerWords.ChangeNeverSeen(value)
                : asked.Met.Collected ? DebuggerWords.NoOtherValueCollected(value, Words.Verbatim(now), first.Moment.Said)
                : _momentsDropped > 0 ? DebuggerWords.NoOtherValueLetGo(value, Words.Verbatim(now), first.Moment.Said)
                : DebuggerWords.NoOtherValue(value, Words.Verbatim(now), first.Moment.Said);
            return new ChangeFound(null, said);
        }
        KeptMoment last = Find(was.Moment)!;
        KeptMoment? since = change.Since is { } seen ? Find(seen.Moment) : null;
        // Two objects of one type read alike.
        Words then = shown[was.Moment] == now ? DebuggerWords.AnotherValue(Words.Verbatim(now)) : Words.Verbatim(shown[was.Moment]), became = Words.Verbatim(now);
        // Asked where it became what it is already, it goes on to the one before, which had another.
        if (asked.Given && since is not null && since.Moment.Index != asked.At)
        {
            return new ChangeFound(since.Moment, since.Moment.Kind != MomentKind.Return ? DebuggerWords.GivenAnother(value, became, then)
                : since.Yielded ? DebuggerWords.YieldedAnother(became, then) : DebuggerWords.ReturnedAnother(became, then));
        }
        if (asked.Named is not null)
        {
            return new ChangeFound(last.Moment, last.Yielded ? DebuggerWords.YieldedBefore(then, became) : DebuggerWords.ReturnedBefore(then, became));
        }
        Words between = since is null ? DebuggerWords.ChangedBeforeStop(value, then, last.Moment.Said, became) : DebuggerWords.ChangedBetween(value, then, last.Moment.Said, became, since.Moment.Said);
        // Numbers are given in turn, so a gap among them since is moments let go.
        int kept = _moments.Count(each => each.Moment.Index > was.Moment);
        return new ChangeFound(last.Moment, _momentsRecorded - was.Moment > kept ? DebuggerWords.ChangesSinceLetGo(between) : between);

        IEnumerable<Sighting> Seen(int upTo)
        {
            for (int i = _moments.Count - 1; i >= 0; i--)
            {
                if (_moments[i].Moment.Index <= upTo && asked.In(_moments[i]) is ({ } read, { } text))
                {
                    shown[_moments[i].Moment.Index] = text;
                    yield return new Sighting(_moments[i].Moment.Index, read);
                }
            }
        }
    }

    /// <summary>What is asked about at the live stop, its frame's own value read with no code run; else why nothing is.</summary>
    private async Task<(AskedValue?, Words?)> AskedLiveAsync(string expression, int? frameId)
    {
        CompiledExpressionEvaluationContext context = ContextOf(frameId);
        ICorDebugILFrame frame = GetIlFrameForThreadIdAndStackDepth(context.ThreadId, context.StackDepth);
        ICorDebugThread? thread = _threads.GetValueOrDefault(context.ThreadId.Value)?.Thread;
        if (thread is null || FindModule(frame.Function.Module) is not { } module)
        {
            return (null, null);
        }
        if (ReturnValueIndex(expression) is int index)
        {
            // The newest return of its method on the thread is the one the step just listed.
            string? label = _returnedThread == thread.Id && _returned.ElementAtOrDefault(index == 0 ? _returned.Count - 1 : index - 1) is { } given ? given.Method : null;
            KeptMoment? newest = _moments.FindLast(kept => kept is { Moment.Kind: MomentKind.Return, Yielded: false } && kept.Moment.ThreadId == thread.Id && kept.Copied?.Method.Label.English == label);
            return newest is null ? (null, DebuggerWords.ChangeNeverSeen(Words.Verbatim(expression))) : (ReturnedIn(newest, null), null);
        }
        if (LastChange.PathOf(expression) is not { } names)
        {
            return (null, null);
        }
        int token = frame.Function.Token;
        RecordedMethod method = MethodRecorded(module, module.MetadataReader.GetStateMachineKickoffMethodToken(token) ?? token);
        KeptMoment? own = OwnCallOf(thread, frame, method);
        if (names.Count == 1 && names[0] != "this" && method.Names.Contains(names[0]))
        {
            return own is null ? (null, DebuggerWords.ChangeCallUnrecorded(Words.Verbatim(expression))) : await ArgumentLiveAsync(own, names[0], frameId);
        }
        (ICorDebugObjectValue? owner, IReadOnlyList<string> within) = await OwnerAsync(frame, names, context);
        if (owner is null || owner.TryGetAddress(out CORDB_ADDRESS address) is not Cor.S_OK || BytesOf(owner) is not { } live)
        {
            return (null, null);
        }
        Dictionary<uint, ulong> places = KnownPlaces(thread).FirstOrDefault(each => each.Live == address.Value).Places ?? [];
        uint collections = (uint)_recorder!.Read64(RecorderLayout.Header.Collections);
        places[collections] = address.Value;
        return FieldAsked(expression, places, within, FieldIn(live.Bytes, within, collections, fresh: true), null);
    }

    /// <summary>An argument of an open call: where its value is no longer what it was given, changed inside the call; else sought
    /// in the calls before.</summary>
    private async Task<(AskedValue?, Words?)> ArgumentLiveAsync(KeptMoment own, string name, int? frameId)
    {
        if (ArgumentIn(own, name) is not { } asked)
        {
            return (null, null);
        }
        using EvaluationResult now = await _expressionEvaluator!.Evaluate(name, ContextOf(frameId));
        return (asked.Now.Text is not null && PlainText(now.Value) is { } text && text != asked.Shown
            ? asked with { Now = new SeenValue(text, null, null, 0), Shown = text, At = null, Given = false } : asked with { At = null }, null);
    }

    /// <summary>A number's, a bool's, a char's or a string's text, as a recorded one's row writes it; null for any other value.</summary>
    private static string? PlainText(ICorDebugValue? value) => value is null || value is ICorDebugReferenceValue { IsNull: true } ? null
        : value.UnwrapDebugValue() switch
        {
            ICorDebugStringValue text => Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(text.String, quote: true),
            ICorDebugGenericValue plain when IsPrimitive(plain.ExactType) => PrimitiveText(plain.ExactType.Type, plain.GetValueAsBytes()),
            _ => null,
        };

    /// <summary>What is asked about at a recorded moment, in the call its frame <paramref name="frame"/> is.</summary>
    private (AskedValue?, Words?) AskedAt(string expression, int moment, int frame)
    {
        if (Find(moment) is not { } kept)
        {
            return (null, DebuggerWords.MomentLetGo(moment.ToString(CultureInfo.InvariantCulture)));
        }
        if (ReturnValueIndex(expression) is not null)
        {
            return kept.Moment.Kind == MomentKind.Return && frame == 0 ? (ReturnedIn(kept, moment), null) : (null, null);
        }
        if (LastChange.PathOf(expression) is not { } names)
        {
            return (null, null);
        }
        if (CallOfFrame(kept, frame) is not { Copied: ({ } method, { } values, uint collections) } call)
        {
            return (null, DebuggerWords.ChangeCallUnrecorded(Words.Verbatim(expression)));
        }
        if (names.Count == 1 && names[0] != "this" && method.Names.Contains(names[0]))
        {
            return (ArgumentIn(call, names[0]), null);
        }
        int root = method.Names.ToList().IndexOf(names[0]);
        IReadOnlyList<string> path = root < 0 ? ["this", .. names] : names;
        root = root < 0 ? method.Names.ToList().IndexOf("this") : root;
        if (root < 0 || root >= values.Count || values[root] is not { Kind: RecorderLayout.ValueKind.Object, Address: ulong at and not 0 } held)
        {
            return (null, null);
        }
        (ulong owner, byte[] bytes, IReadOnlyList<string> within) = (at, held.Bytes, [.. path.Skip(1)]);
        while (Followed(bytes, within) is ({ } next, { } rest))
        {
            // The object a field refers to, as a call no later was given it.
            byte[]? seen = _moments.Where(each => each.Moment.Index <= call.Moment.Index && each.Copied?.Collections == collections).Reverse()
                .SelectMany(each => each.Copied!.Value.Values).FirstOrDefault(value => value.Kind == RecorderLayout.ValueKind.Object && value.Address == next)?.Bytes;
            if (seen is null)
            {
                return (null, DebuggerWords.ChangeNeverSeen(Words.Verbatim(expression)));
            }
            (owner, bytes, within) = (next, seen, rest);
        }
        Dictionary<uint, ulong> places = _threads.Values.SelectMany(each => KnownPlaces(each.Thread)).Select(each => each.Places)
            .FirstOrDefault(each => each.GetValueOrDefault(collections) == owner) ?? [];
        places[collections] = owner;
        return FieldAsked(expression, places, within, FieldIn(bytes, within, collections, fresh: false, call), call.Moment.Index);
    }

    /// <summary>The call a past stop's frame is: the moment's own (a return's, an event's in its frame), or the recorded call
    /// whose frame it is below that, as <see cref="MomentAt"/> lists them.</summary>
    private KeptMoment? CallOfFrame(KeptMoment kept, int frame)
    {
        if (frame == 0)
        {
            return kept.Moment.Kind == MomentKind.Call ? kept : kept.Call is int own ? Find(own) : null;
        }
        KeptMoment? at = kept;
        for (int below = 0; at is { Callers.Count: > 0 } && below < frame; )
        {
            below += at.Callers.Count;
            at = at.Parent is int above ? Find(above) : null;
            if (below == frame)
            {
                return at;
            }
        }
        return null;
    }

    /// <summary>The recorded call a frame of the live stop is; null for one not recorded, or let go.</summary>
    private KeptMoment? OwnCallOf(ICorDebugThread thread, ICorDebugILFrame frame, RecordedMethod method)
    {
        if (OpenAt(thread, frame) is not var (open, own))
        {
            return null;
        }
        if (own)
        {
            return _callMoments.TryGetValue(open.Position, out int moment) ? Find(moment) : null;
        }
        // An async method's code runs in its state machine, whose run is of the call.
        return _runsOn.GetValueOrDefault((uint)thread.Id)?.LastOrDefault().Run is { Call: int called } run && run.Kickoff == method ? Find(called) : null;
    }

    /// <summary>Each object that is the this of a frame open on a thread, where it lies now, and where it lay as the frame's
    /// call was recorded, by the collections begun by then: the same object, however collections moved it since.</summary>
    private List<(ulong Live, Dictionary<uint, ulong> Places)> KnownPlaces(ICorDebugThread thread)
    {
        List<(ulong Live, Dictionary<uint, ulong> Places)> known = [];
        try
        {
            foreach (ICorDebugILFrame frame in EnumerateFramesForThread(thread).OfType<ICorDebugILFrame>().Take(MostFramesAsked))
            {
                if (OpenAt(thread, frame) is not (var open, true) || !_callMoments.TryGetValue(open.Position, out int moment)
                    || Find(moment)?.Copied is not ({ Names: ["this", ..] }, [{ Kind: RecorderLayout.ValueKind.Object, Address: ulong was and not 0 }, ..], uint collections)
                    || frame.Arguments is not [ICorDebugReferenceValue { IsNull: false } self, ..] || self.TryDereference(out ICorDebugValue? held) is not Cor.S_OK
                    || held?.TryGetAddress(out CORDB_ADDRESS address) is not Cor.S_OK)
                {
                    continue;
                }
                int at = known.FindIndex(each => each.Live == address.Value);
                Dictionary<uint, ulong> places = at < 0 ? [] : known[at].Places;
                places[collections] = was;
                if (at < 0)
                {
                    known.Add((address.Value, places));
                }
            }
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The objects the frames of thread {thread.Id} run on were not all read: {error.Message}"));
        }
        return known;
    }

    /// <summary>How many of a thread's frames are asked what their this is.</summary>
    private const int MostFramesAsked = 64;

    /// <summary>An argument of a recorded call, sought in its method's calls.</summary>
    private AskedValue? ArgumentIn(KeptMoment call, string name)
    {
        RecordedMethod method = call.Copied!.Value.Method;
        int at = method.Names.ToList().IndexOf(name);
        return Read(call) is ({ } now, { } shown)
            ? new AskedValue(now, shown, kept => kept.Moment.Kind == MomentKind.Call && kept.Copied?.Method == method ? Read(kept) : null, call.Moment.Index, call.Moment.Index, Given: true) : null;

        (SeenValue, string)? Read(KeptMoment kept) => kept.TopRows.FirstOrDefault(row => row.Name == name) is { } row
            ? WholeOf(row, kept.Copied!.Value.Values.ElementAtOrDefault(at), kept.Copied!.Value.Collections) : null;
    }

    /// <summary>What a recorded return or yield gave, sought in its method's returns or yields.</summary>
    private static AskedValue? ReturnedIn(KeptMoment returned, int? at)
    {
        RecordedMethod method = returned.Copied!.Value.Method;
        return Read(returned) is ({ } now, { } shown)
            ? new AskedValue(now, shown, kept => kept.Moment.Kind == MomentKind.Return && kept.Yielded == returned.Yielded && kept.Copied?.Method == method ? Read(kept) : null, returned.Moment.Index, at, Given: true) { Named = method.Label } : null;

        static (SeenValue, string)? Read(KeptMoment kept) => kept.TopRows is [var row, ..] ? WholeOf(row, kept.Copied!.Value.Values.FirstOrDefault(), kept.Copied!.Value.Collections) : null;
    }

    /// <summary>A whole recorded value by its row and what was copied of it: one its row says whole by its text, an object by its
    /// address, a struct by its bytes.</summary>
    private static (SeenValue, string) WholeOf(VariableInfo row, RingValue? copied, uint collections)
    {
        if (row.Failure is not null)
        {
            return (SeenValue.Unknown, row.Value);
        }
        ulong? address = copied is { Kind: RecorderLayout.ValueKind.Object } ? copied.Address ?? 0 : null;
        // A text cut short ends so, and is another's too.
        string? text = row.VariablesReference == 0 && !row.Value.EndsWith('…') ? row.Value : null;
        return (new SeenValue(text, address, address is null && copied is { Cut: false } ? copied.Bytes : null, collections), row.Value);
    }

    /// <summary>A field of an object known by where it lay between each two collections, sought in every call given it.</summary>
    private (AskedValue?, Words?) FieldAsked(string expression, Dictionary<uint, ulong> places, IReadOnlyList<string> within, (SeenValue Value, string Shown)? now, int? at)
    {
        if (now is not ({ } value, { } shown) || !value.IsKnown)
        {
            return (null, now is null ? null : DebuggerWords.ChangeTooDeep(Words.Verbatim(expression)));
        }
        AskedValue asked = null!;
        asked = new AskedValue(value, shown, kept =>
        {
            if (kept.Copied is not ({ }, { } values, uint collections))
            {
                return null;
            }
            if (!places.TryGetValue(collections, out ulong place))
            {
                asked.Met.Collected |= values.Any(each => each is { Kind: RecorderLayout.ValueKind.Object, Address: not (null or 0) } && FieldIn(each.Bytes, within, collections, fresh: false) is not null);
                return null;
            }
            foreach (RingValue each in values)
            {
                if (each.Kind == RecorderLayout.ValueKind.Object && each.Address == place && FieldIn(each.Bytes, within, collections, fresh: false, kept) is ({ } seen, { } said))
                {
                    asked.Met.Deep |= !seen.IsKnown;
                    return (seen, said);
                }
            }
            return null;
        }, at ?? int.MaxValue, at, Given: false);
        return (asked, null);
    }

    /// <summary>A field of an object by the names that lead to it, each past the first in a struct the one before holds, from the
    /// object's bytes; null for one its type hasn't, and not known where the bytes end before it. A string's text is that of the
    /// row <paramref name="of"/>'s moment keeps, as the string itself may be gone.</summary>
    private (SeenValue Value, string Shown)? FieldIn(byte[] bytes, IReadOnlyList<string> within, uint collections, bool fresh, KeptMoment? of = null)
    {
        if (RecordedLayoutOf(bytes) is not { } layout || Placed(layout, within) is not (var field, var at))
        {
            return null;
        }
        RecordedField placed = field with { Offset = (uint)at };
        Capture capture = NewRecordingCapture(null, 0);
        if (IsReference(field.Kind))
        {
            if (at + 8 > bytes.Length)
            {
                return (SeenValue.Unknown, string.Empty);
            }
            ulong address = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(at));
            VariableInfo row = of is not null && within is [var name] && RowOf(of, bytes, name) is { Failure: null } known ? known : FieldRow(capture, field.Name, placed, bytes, fresh);
            string? text = address == 0 ? "null" : row.Failure is null && row.Value.StartsWith('"') && !row.Value.EndsWith('…') ? row.Value : null;
            return (new SeenValue(text, address, null, collections), row.Failure is null ? row.Value : TypeAlone(FieldTypeName(field)));
        }
        VariableInfo whole = FieldRow(capture, field.Name, placed, bytes, fresh);
        return whole.Failure is not null ? (SeenValue.Unknown, string.Empty)
            : whole.VariablesReference == 0 ? (new SeenValue(whole.Value, null, null, collections), whole.Value)
            : (new SeenValue(null, null, SizeOf(field) is int size && at + size <= bytes.Length ? bytes[at..(at + size)] : null, collections), whole.Value);
    }

    /// <summary>The row a moment keeps of a field of an object it was given, told by the object's bytes.</summary>
    private static VariableInfo? RowOf(KeptMoment kept, byte[] bytes, string name)
    {
        IReadOnlyList<RingValue> values = kept.Copied!.Value.Values;
        int at = values.ToList().FindIndex(each => ReferenceEquals(each.Bytes, bytes));
        string? named = kept.Moment.Kind == MomentKind.Call ? kept.Copied!.Value.Method.Names.ElementAtOrDefault(at) : null;
        VariableInfo? row = named is null ? kept.Moment.Kind == MomentKind.Return ? kept.TopRows.FirstOrDefault() : null : kept.TopRows.FirstOrDefault(each => each.Name == named);
        return row is { VariablesReference: > 0 } && kept.Values.TryGetValue(row.VariablesReference, out IReadOnlyList<VariableInfo>? members) ? members.FirstOrDefault(each => each.Name == name) : null;
    }

    /// <summary>Where the names lead in an object of a layout: the field and its place, each before it a struct held in place; null
    /// where one names no field, or more than one, or a field before the last is no such struct.</summary>
    private (RecordedField Field, int At)? Placed(ObjectLayout layout, IReadOnlyList<string> within)
    {
        int at = 0;
        for (int i = 0; i < within.Count; i++)
        {
            if (layout.Fields.Where(field => field.Name == within[i]).ToList() is not [var field])
            {
                return null;
            }
            at += (int)field.Offset;
            if (i == within.Count - 1)
            {
                return (field, at);
            }
            if (field.Kind != CorElementType.VALUETYPE || LayoutOf(field.Type.token1) is not { } inner)
            {
                return null;
            }
            layout = inner;
        }
        return null;
    }

    /// <summary>Where the names pass through a field that refers to another object: that object, and the names from there; null
    /// where they end in this one.</summary>
    private (ulong Next, IReadOnlyList<string> From)? Followed(byte[] bytes, IReadOnlyList<string> within)
    {
        for (int i = 1; i < within.Count; i++)
        {
            if (RecordedLayoutOf(bytes) is { } layout && Placed(layout, [.. within.Take(i)]) is (var field, var at) && IsReference(field.Kind) && at + 8 <= bytes.Length
                && BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(at)) is var next and not 0)
            {
                return (next, [.. within.Skip(i)]);
            }
        }
        return null;
    }

    /// <summary>The bytes a struct field takes in its object, by its own fields; null where one of them isn't known.</summary>
    private int? SizeOf(RecordedField field)
    {
        if (IsReference(field.Kind))
        {
            return 8;
        }
        if (PrimitiveSize(field.Kind is CorElementType.PTR ? CorElementType.I : field.Kind) is int size)
        {
            return size;
        }
        return LayoutOf(field.Type.token1) is { } layout
            ? layout.Fields.Aggregate((int?)0, (most, each) => most is int by && SizeOf(each) is int own ? Math.Max(by, (int)each.Offset + own) : null) : null;
    }

    /// <summary>The object whose field the names lead to at the live stop, and the names within it, walked by fields alone, so no
    /// code of the program's runs; no object where a name is a property code computes, a static or a value in no object.</summary>
    private async Task<(ICorDebugObjectValue? Owner, IReadOnlyList<string> Within)> OwnerAsync(ICorDebugILFrame frame, IReadOnlyList<string> names,
        CompiledExpressionEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(_expressionEvaluator);
        using EvaluationResult self = await _expressionEvaluator.Evaluate("this", context);
        if (names[0] == "this")
        {
            return Walked(self.Value, [.. names.Skip(1)]);
        }
        if (self.Value?.UnwrapDebugValue() is ICorDebugObjectValue own && FieldOf(own.ExactType, names[0]) is not (null, _, null))
        {
            return Walked(self.Value, names);
        }
        ICorDebugClass written = frame.Function.Class;
        if (names.Count == 1 || written.Module.GetMetaDataInterface<IMetaDataImport>().GetPropertyWithName(written.Token, names[0]) is { IsNil: false })
        {
            // A local alone, which no recording holds, or a static property, whose getter is code.
            return (null, []);
        }
        using EvaluationResult root = await _expressionEvaluator.Evaluate(names[0], context);
        return Walked(root.Value, [.. names.Skip(1)]);

        static (ICorDebugObjectValue?, IReadOnlyList<string>) Walked(ICorDebugValue? from, IReadOnlyList<string> path)
        {
            (ICorDebugObjectValue? owner, int within, ICorDebugValue? at) = (null, 0, from);
            for (int i = 0; i < path.Count; i++)
            {
                if (at?.UnwrapDebugValue() is not ICorDebugObjectValue held)
                {
                    return (null, []);
                }
                if (held.ExactType.Type is not CorElementType.VALUETYPE)
                {
                    (owner, within) = (held, i);
                }
                (ICorDebugClass? declaring, mdFieldDef field, _) = FieldOf(held.ExactType, path[i]);
                if (declaring is null)
                {
                    return (null, []);
                }
                at = held.GetFieldValue(declaring, field);
            }
            return path.Count == 0 ? (null, []) : (owner, [.. path.Skip(within)]);
        }
    }
}
