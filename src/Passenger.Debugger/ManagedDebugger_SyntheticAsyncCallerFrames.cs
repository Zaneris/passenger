using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

// After a continuation, async methods are resumed on a different thread, so the caller of the async method is not visible in the physical stack trace
// This class provides a way to synthesize the caller frames of async methods by inspecting the state machine and its associated task continuation chain
internal sealed record SyntheticAsyncCallerFrame(
    ModuleInfo Module,
    int KickoffMethodToken,
    int MoveNextToken,
    ICorDebugValue StateMachine,
    ManagedDebugger.FrameNamed Named);

public partial class ManagedDebugger
{
    internal const int SyntheticAsyncCallerDepthLimit = 100;
    private const int MaxStateMachineSearchDepth = 100;

    private IEnumerable<SyntheticAsyncCallerFrame> GetSyntheticAsyncCallerFrames(ICorDebugILFrame physicalFrame)
    {
        if (FindModule(physicalFrame.Function.Module) is not { } physicalModule ||
            physicalModule.MetadataReader.GetStateMachineKickoffMethodToken(physicalFrame.Function.Token) is null)
        {
            yield break;
        }

        if (physicalFrame.TryGetArgument(0, out ICorDebugValue? stateMachine) < 0 || stateMachine is null)
        {
            yield break;
        }

        HashSet<CORDB_ADDRESS> visitedTasks = new HashSet<CORDB_ADDRESS>();
        HashSet<CORDB_ADDRESS> visitedStateMachines = new HashSet<CORDB_ADDRESS>();
        if (stateMachine is ICorDebugReferenceValue initialStateMachineReference)
        {
            visitedStateMachines.Add(initialStateMachineReference.Value);
        }

        for (int syntheticFrameIndex = 0; syntheticFrameIndex < SyntheticAsyncCallerDepthLimit; syntheticFrameIndex++)
        {
            ICorDebugValue? task = GetStateMachineTask(stateMachine);
            if (task is null)
            {
                yield break;
            }

            if (task is ICorDebugReferenceValue taskReference && !visitedTasks.Add(taskReference.Value))
            {
                yield break;
            }

            ICorDebugObjectValue? taskObject = task.UnwrapDebugValueToObjectOrNull();
            if (taskObject is null)
            {
                yield break;
            }

            ICorDebugValue? continuation = taskObject.FieldNamed("m_continuationObject");
            if (continuation is null)
            {
                yield break;
            }

            stateMachine = FindStateMachine(continuation, 0)!;
            if (stateMachine is null)
            {
                yield break;
            }

            // A repeated state machine is a cyclic continuation chain (two methods awaiting each other): stop.
            if (stateMachine is ICorDebugReferenceValue stateMachineReference && !visitedStateMachines.Add(stateMachineReference.Value))
            {
                yield break;
            }

            SyntheticAsyncCallerFrame? frame = CreateSyntheticAsyncCallerFrame(stateMachine);
            if (frame is null)
            {
                yield break;
            }

            yield return frame;
        }
    }

    private static ICorDebugValue? GetStateMachineTask(ICorDebugValue stateMachine)
    {
        ICorDebugObjectValue? stateMachineObject = stateMachine.UnwrapDebugValueToObjectOrNull();
        ICorDebugValue? builder = ModuleMetadataReader.BuilderFields.Select(name => stateMachineObject?.FieldNamed(name)).FirstOrDefault(field => field is not null);
        ICorDebugObjectValue? builderObject = builder?.UnwrapDebugValueToObjectOrNull();
        // .NET Framework's builder of an async Task holds its task in the builder it wraps.
        return builderObject?.FieldNamed("m_task") ?? builderObject?.FieldNamed("_task") ?? builderObject?.FieldNamed("m_builder")?.UnwrapDebugValueToObjectOrNull()?.FieldNamed("m_task");
    }

    private static readonly string[] StateMachineFieldNameCandidates = ["StateMachine", "m_stateMachine", "m_action", "m_continuation"];
    private static ICorDebugValue? FindStateMachine(ICorDebugValue value, int depth)
    {
        if (depth >= MaxStateMachineSearchDepth)
        {
            return null;
        }

        ICorDebugObjectValue? objectValue = value.UnwrapDebugValueToObjectOrNull();
        if (objectValue is null)
        {
            return null;
        }

        foreach (string fieldName in StateMachineFieldNameCandidates)
        {
            ICorDebugValue? nested = objectValue.FieldNamed(fieldName);
            if (nested is null)
            {
                continue;
            }

            ICorDebugValue? stateMachine = FindStateMachine(nested, depth + 1);
            if (stateMachine is not null)
            {
                return stateMachine;
            }
        }

        IMetaDataImport metadata = objectValue.Class.Module.GetMetaDataInterface<IMetaDataImport>();
        if (metadata.EnumMethodsWithName(objectValue.Class.Token, "MoveNext").Any())
        {
            return value;
        }

        if (objectValue is ICorDebugDelegateObjectValue delegateValue)
        {
            return delegateValue.Target.IsNull ? null : FindStateMachine(delegateValue.Target, depth + 1);
        }

        // .NET Framework's debugging interface knows no delegates, whose target is a field of theirs like any other.
        return objectValue.FieldNamed("_target") is ICorDebugReferenceValue { IsNull: false } target ? FindStateMachine(target, depth + 1) : null;
    }

    private SyntheticAsyncCallerFrame? CreateSyntheticAsyncCallerFrame(ICorDebugValue stateMachine)
    {
        ICorDebugObjectValue? objectValue = stateMachine.UnwrapDebugValueToObjectOrNull();
        if (objectValue is null || FindModule(objectValue.Class.Module) is not { } module)
        {
            return null;
        }

        IMetaDataImport metadata = objectValue.Class.Module.GetMetaDataInterface<IMetaDataImport>();
        mdMethodDef moveNext = metadata.EnumMethodsWithName(objectValue.Class.Token, "MoveNext").FirstOrDefault();
        if (moveNext.IsNil)
        {
            return null;
        }

        int moveNextToken = (int)moveNext;
        int? kickoffToken = module.MetadataReader.GetStateMachineKickoffMethodToken(moveNextToken);
        if (kickoffToken is null)
        {
            return null;
        }

        return new SyntheticAsyncCallerFrame(module, kickoffToken.Value, moveNextToken, stateMachine,
            GetMethodNamed(module, kickoffToken.Value, objectValue.ExactType.TypeParameters));
    }

    /// Source info for a synthetic frame is the location of the await the caller is currently suspended on. It is
    /// resolved on demand so that a stack trace request never reads decompiled PDBs; pass decompiled when resolving an
    /// individual frame, to take the module's decompiled symbols from the cache when it has none of its own.
    private SourceInfo? GetSyntheticAsyncFrameSourceInfo(SyntheticAsyncCallerFrame frame, ThreadId threadId, FrameStackDepth physicalFrameStackDepth, bool decompiled)
    {
        ModuleInfo module = frame.Module;
        if (decompiled)
        {
            LoadKeptSymbols(module);
        }
        if (module.MetadataReader.HasSymbols is false)
        {
            return null;
        }

        int? state = AwaitsAt(frame.StateMachine);
        ModuleMetadataReader.AsyncMethodSteppingInfo? steppingInfo = module.MetadataReader.GetAsyncMethodSteppingInfo(frame.MoveNextToken);
        if (state is null || steppingInfo is null || state >= steppingInfo.AwaitInfos.Count)
        {
            return null;
        }

        ModuleMetadataReader.AsyncAwaitInfo awaitInfo = steppingInfo.AwaitInfos[state.Value];
        (string sourceFilePath, int startLine, int endLine, int startColumn, int endColumn)? source = module.MetadataReader.GetSourceLocationForOffset(frame.MoveNextToken, checked((int)awaitInfo.YieldOffset));
        if (source is null)
        {
            return null;
        }

        DecompiledSourceInfo? decompiledSourceInfo = null;
        if (module.SymbolsFromDecompiled)
        {
            // A synthetic frame has no physical callers: the search starts at the frame its chain was built from.
            ICorDebugFrame originatingFrame = GetFrameForThreadIdAndStackDepth(threadId, physicalFrameStackDepth);
            string? callingUserCodeAssemblyPath = FindCallingUserCodeAssemblyPath(originatingFrame);
            decompiledSourceInfo = CreateDecompiledSourceInfo(module, frame.MoveNextToken, callingUserCodeAssemblyPath);
        }

        return new SourceInfo(source.Value.sourceFilePath, source.Value.startLine, source.Value.endLine, source.Value.startColumn, source.Value.endColumn, decompiledSourceInfo);
    }

    private static int? ReadInt32Field(ICorDebugObjectValue objectValue, string name)
    {
        try
        {
            ICorDebugGenericValue? field = objectValue.FieldNamed(name)?.UnwrapDebugValue() as ICorDebugGenericValue;
            return field is null ? null : BitConverter.ToInt32(field.GetValueAsBytes());
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return null;
        }
    }
}
