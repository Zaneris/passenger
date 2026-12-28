using System.Reflection.Metadata;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.ExpressionEvaluator;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>An expression the client has evaluated once, unseen, as the program first calls a method it names
/// (<see cref="DapFirstCall"/>): in a program that runs no startup hook (a Godot game, whose engine first calls into
/// GodotPlugins), Passenger's hook does there what it does before Main elsewhere. Bound as the method's module loads, on the
/// runtimes the call names alone; its hit stops nothing, the program going on once the evaluation has ended, however it
/// ended, and one that failed is told (<see cref="OnFirstCallFailed"/>).</summary>
public partial class ManagedDebugger
{
    private DapFirstCall? _firstCall;

    /// <summary>The breakpoint at the first call's method, from its module's load until its hit.</summary>
    private ICorDebugFunctionBreakpoint? _firstCallBreakpoint;

    /// <summary>Takes what to evaluate at a method's first call, or nothing.</summary>
    public void EvaluateAtFirstCall(DapFirstCall? call) => _firstCall = call;

    /// <summary>Binds the first call's breakpoint where <paramref name="module"/> is its method's assembly and the program
    /// runs on one of its runtimes.</summary>
    private void TryBindFirstCall(ModuleInfo module)
    {
        if (_firstCall is not { } call || _firstCallBreakpoint is not null || !call.Runtimes.Contains(CilValue.RuntimeVersion)
            || AssemblyNameOf(module.MetadataReader) != call.Assembly)
        {
            return;
        }
        if (MethodNamed(module.MetadataReader.PeMetadataReader, call.Type, call.Method) is not { } method)
        {
            _logger?.Invoke($"The first call's method {call.Type}.{call.Method} is not in {module.ModuleName}");
            return;
        }
        try
        {
            int token = System.Reflection.Metadata.Ecma335.MetadataTokens.GetToken(method);
            Pin(module, token);
            ICorDebugFunctionBreakpoint breakpoint = module.Module.GetFunctionFromToken(token).ILCode.CreateBreakpoint(0);
            breakpoint.Activate(true);
            _firstCallBreakpoint = breakpoint;
            _logger?.Invoke($"The first call of {call.Type}.{call.Method} is awaited in {module.ModuleName}");
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"The first call of {call.Type}.{call.Method} could not be awaited: {error.Message}");
            OnFirstCallFailed?.Invoke(SystemFailures.Of(error));
        }
    }

    /// <summary>The method of a type, by the type's full name, a module declares, the first of its name.</summary>
    private static MethodDefinitionHandle? MethodNamed(MetadataReader reader, string type, string method)
    {
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition definition = reader.GetTypeDefinition(handle);
            string named = definition.Namespace.IsNil ? reader.GetString(definition.Name) : $"{reader.GetString(definition.Namespace)}.{reader.GetString(definition.Name)}";
            if (named != type)
            {
                continue;
            }
            foreach (MethodDefinitionHandle each in definition.GetMethods())
            {
                if (reader.StringComparer.Equals(reader.GetMethodDefinition(each).Name, method))
                {
                    return each;
                }
            }
        }
        return null;
    }

    /// <summary>Whether a hit is the first call's: its breakpoint let go, its expression evaluated in the thread's top frame,
    /// and the program let go on, whatever the evaluation came to.</summary>
    private async Task<bool> TookFirstCallAsync(ICorDebugThread thread, ICorDebugFunctionBreakpoint hit)
    {
        if (_firstCallBreakpoint is not { } breakpoint || breakpoint != hit || _firstCall is not { } call)
        {
            return false;
        }
        _firstCallBreakpoint = null;
        breakpoint.TryActivate(false);
        try
        {
            using EvaluationResult result = await _expressionEvaluator.Evaluate(call.Expression,
                new CompiledExpressionEvaluationContext(thread, new ThreadId(thread.Id), new FrameStackDepth(0)));
            _logger?.Invoke(result.Error is { } error ? $"At the first call of {call.Type}.{call.Method}, {call.Expression} failed: {error.English}"
                : $"At the first call of {call.Type}.{call.Method}, {call.Expression} was evaluated");
            if (result.Error is { } why)
            {
                OnFirstCallFailed?.Invoke(why);
            }
        }
        catch (Exception error)
        {
            _logger?.Invoke($"At the first call of {call.Type}.{call.Method}, {call.Expression} failed: {error}");
            OnFirstCallFailed?.Invoke(SystemFailures.Of(error));
        }
        Continue(clearVariables: true);
        return true;
    }
}
