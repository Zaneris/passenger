using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using Passenger.Debugger.Interop;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Models.Response;

namespace Passenger.Debugger;

public partial class ManagedDebugger
{
    /// <summary>'Module.dll!Namespace.Type.Method&lt;T&gt;(ParamType paramName, ...)', named as <see cref="FrameNames"/> names it;
    /// <paramref name="inSentence"/>, as a sentence names it (<see cref="FrameNames.Short"/>).</summary>
    private static string GetMethodFormattedName(ModuleInfo moduleInfo, int methodToken, IReadOnlyList<ICorDebugType> typeAndMethodTypeArguments, bool inSentence = false) =>
        GetMethodNamed(moduleInfo, methodToken, typeAndMethodTypeArguments, inSentence).Name;

    /// <summary>A frame's name as <see cref="GetMethodFormattedName"/> gives it, in English, and its method's words where they
    /// say more than its code as written (a program's top-level statements), its module left out; null words otherwise.</summary>
    private static (string Name, Words? Words) GetMethodNamed(ModuleInfo moduleInfo, int methodToken, IReadOnlyList<ICorDebugType> typeAndMethodTypeArguments, bool inSentence = false)
    {
        try
        {
            ICorDebugModule module = moduleInfo.Module;
            MetadataReader reader = moduleInfo.MetadataReader.PeMetadataReader;
            MethodDefinitionHandle handle = (MethodDefinitionHandle)MetadataTokens.Handle(methodToken);
            MethodDefinition methodDefinition = reader.GetMethodDefinition(handle);
            int typeArgumentCount = reader.GetTypeDefinition(methodDefinition.GetDeclaringType()).GetGenericParameters().Count;
            int methodArgumentCount = methodDefinition.GetGenericParameters().Count;
            if (typeAndMethodTypeArguments.Count < typeArgumentCount + methodArgumentCount)
            {
                throw new DebuggerException(DebuggerWords.FrameTypeArgumentsMissing);
            }
            List<string> typeArgumentNames = typeAndMethodTypeArguments
                .Take(typeArgumentCount)
                .Select(GetCorDebugTypeFriendlyName)
                .ToList();
            List<string> methodArgumentNames = typeAndMethodTypeArguments
                .Skip(typeArgumentCount)
                .Take(methodArgumentCount)
                .Select(GetCorDebugTypeFriendlyName)
                .ToList();
            if (inSentence)
            {
                Words said = FrameNames.Short(reader, handle, typeArgumentNames, methodArgumentNames);
                return (said.English, said.IsVerbatim ? null : said);
            }
            Words method = FrameNames.Of(reader, handle, typeArgumentNames, methodArgumentNames);
            return ($"{Path.GetFileName(module.Name)}!{method.English}", method.IsVerbatim ? null : method);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return ("Unknown", null);
        }
    }

    /// <summary>Where an exception is caught: the method of <paramref name="handler"/>, its async method's where the compiler
    /// made it a state machine, as a sentence names it, and the catch at <paramref name="offset"/> in its source where its
    /// symbols place it; null for a frame of no managed code.</summary>
    private ExceptionCatch? CaughtAt(ICorDebugFrame? handler, uint offset)
    {
        try
        {
            return handler is ICorDebugILFrame frame && FindModule(frame.Function.Module) is { } module
                ? CaughtIn(module, frame.Function.Token, frame.TypeParameters, (int)offset, module.MetadataReader.VersionOf(frame))
                : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"Where the exception is caught is unknown: {error.Message}");
            return null;
        }
    }

    /// <summary>Where an exception is caught by the person's catch it was known to reach past its awaits, as
    /// <see cref="CaughtAt(ICorDebugFrame?, uint)"/> says it.</summary>
    private ExceptionCatch? CaughtAt(CatchAhead ahead)
    {
        try
        {
            return CaughtIn(ahead.Module, ahead.MoveNext, ahead.TypeArguments, ahead.HandlerOffset, version: null);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"Where the exception is caught is unknown: {error.Message}");
            return null;
        }
    }

    /// <summary>The catch at an IL offset of a module's method run with the type arguments given, named by its async method
    /// where the method is a state machine's.</summary>
    private static ExceptionCatch CaughtIn(ModuleInfo module, int token, IReadOnlyList<ICorDebugType> typeArguments, int offset, int? version)
    {
        (string method, Words? words) = GetMethodNamed(module, module.MetadataReader.GetStateMachineKickoffMethodToken(token) ?? token, typeArguments, inSentence: true);
        (string Path, int Line, int, int, int)? place = module.MetadataReader.HasSymbols ? module.MetadataReader.GetSourceLocationForOffset(token, offset, version) : null;
        return new ExceptionCatch(method, place?.Path, place?.Line) { MethodWords = words };
    }
}
