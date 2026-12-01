using System.Runtime.InteropServices;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Interop.Extensions;

namespace Passenger.UnitTests.Debugger;

/// <summary>The debugger's walks of the runtime's enumerators, each fed a stand-in that answers Next as the runtime's do: an
/// element, a failure with nothing fetched (a neutered enumerator, a process gone), or S_FALSE at the end.</summary>
public class EnumerationsTests
{
    private const int SFalse = 1;

    [Fact]
    public void An_enumeration_ends_at_S_FALSE_and_a_failure_with_nothing_fetched_is_thrown_rather_than_ending_empty() => Cases.All(
        ("an enumeration failing with nothing fetched throws its failure rather than ending empty", () =>
        {
            TypeParameters frame = new(new TypeEnum(Cor.CORDBG_E_OBJECT_NEUTERED));
            COMException thrown = Assert.Throws<COMException>(() => frame.EnumerateTypeParameters().ToList());
            Assert.True(thrown.HResult == Cor.CORDBG_E_OBJECT_NEUTERED, $"A neutered enumerator was thrown as {thrown.HResult:X8}, so its caller would hear another reason");
        }),
        ("an enumeration ending with nothing fetched ends its walk", () => Assert.Empty(new TypeParameters(new TypeEnum(SFalse)).EnumerateTypeParameters())),
        ("a frame's values end before one it has no home for and throw any other failure", () =>
        {
            Value first = new();
            ICorDebugValue[] read = new Frame(new ValueEnum(first, Cor.CORDBG_E_IL_VAR_NOT_AVAILABLE, new Value())).LocalVariables;
            Assert.True(read is [{ } only] && only == first, $"A frame's locals read {read.Length} values where the first alone stands before one it has no home for");

            COMException thrown = Assert.Throws<COMException>(() => new Frame(new ValueEnum(first, Cor.CORDBG_E_PROCESS_TERMINATED)).LocalVariables);
            Assert.True(thrown.HResult == Cor.CORDBG_E_PROCESS_TERMINATED, $"A frame's locals of a process gone were thrown as {thrown.HResult:X8}");
        }),
        ("a type's parameters are enumerated once however often they are read, a type of none never", () =>
        {
            // Each enumerator a type gives is kept until the program ends, so a read past the first would grow the debugger for good.
            CountedType plain = new(null);
            CountedType generic = new(new CountedType(null));
            ICorDebugType[][] read = [plain.TypeParameters, plain.TypeParameters, generic.TypeParameters, generic.TypeParameters, generic.TypeParameters];
            Assert.True((plain.Enumerated, generic.Enumerated) == (0, 1) && read.Select(each => each.Length).SequenceEqual([0, 0, 1, 1, 1]),
                $"A type of no parameters was enumerated {plain.Enumerated} times and a generic one {generic.Enumerated} times over their reads, where they are enumerated never and once");
        }));

    /// <summary>A type with at most one parameter, counting the enumerators asked of it.</summary>
    private sealed class CountedType(ICorDebugType? parameter) : ICorDebugType
    {
        public int Enumerated { get; private set; }

        public int TryEnumerateTypeParameters(out ICorDebugTypeEnum ppTyParEnum)
        {
            Enumerated++;
            ppTyParEnum = parameter is null ? new TypeEnum() : new TypeEnum(parameter);
            return Cor.S_OK;
        }

        public int TryGetFirstTypeParameter(out ICorDebugType value)
        {
            value = parameter!;
            return parameter is null ? unchecked((int)0x80070057) : Cor.S_OK;
        }

        public int TryGetType(out CorElementType ty) => throw new NotSupportedException();

        public int TryGetClass(out ICorDebugClass ppClass) => throw new NotSupportedException();

        public int TryGetBase(out ICorDebugType pBase) => throw new NotSupportedException();

        public int TryGetStaticFieldValue(mdFieldDef fieldDef, ICorDebugFrame pFrame, out ICorDebugValue ppValue) => throw new NotSupportedException();

        public int TryGetRank(out uint pnRank) => throw new NotSupportedException();
    }

    /// <summary>Next's answers in turn, each an element fetched or an HRESULT with nothing fetched; S_FALSE after the last.</summary>
    private abstract class Answers(object[] answers) : ICorDebugEnum
    {
        private int next;

        protected int Next<T>(T[] into, out uint fetched)
        {
            object answer = next < answers.Length ? answers[next++] : SFalse;
            if (answer is T element)
            {
                into[0] = element;
                fetched = 1;
                return Cor.S_OK;
            }
            fetched = 0;
            return (int)answer;
        }

        public int TrySkip(uint celt) => throw new NotSupportedException();

        public int TryReset() => throw new NotSupportedException();

        public int TryClone(out ICorDebugEnum ppEnum) => throw new NotSupportedException();

        public int TryGetCount(out uint pcelt) => throw new NotSupportedException();
    }

    private sealed class TypeEnum(params object[] answers) : Answers(answers), ICorDebugTypeEnum
    {
        public int TryNext(uint celt, ICorDebugType[] values, out uint pceltFetched) => Next(values, out pceltFetched);
    }

    private sealed class ValueEnum(params object[] answers) : Answers(answers), ICorDebugValueEnum
    {
        public int TryNext(uint celt, ICorDebugValue[] values, out uint pceltFetched) => Next(values, out pceltFetched);
    }

    private sealed class TypeParameters(ICorDebugTypeEnum parameters) : ICorDebugILFrame2
    {
        public int TryRemapFunction(uint newILOffset) => throw new NotSupportedException();

        public int TryEnumerateTypeParameters(out ICorDebugTypeEnum ppTyParEnum)
        {
            ppTyParEnum = parameters;
            return Cor.S_OK;
        }
    }

    private sealed class Value : ICorDebugValue
    {
        public int TryGetType(out CorElementType pType) => throw new NotSupportedException();

        public int TryGetSize(out uint pSize) => throw new NotSupportedException();

        public int TryGetAddress(out CORDB_ADDRESS pAddress) => throw new NotSupportedException();

        public int TryCreateBreakpoint(out ICorDebugValueBreakpoint ppBreakpoint) => throw new NotSupportedException();
    }

    private sealed class Frame(ICorDebugValueEnum locals) : ICorDebugILFrame
    {
        public int TryEnumerateLocalVariables(out ICorDebugValueEnum ppValueEnum)
        {
            ppValueEnum = locals;
            return Cor.S_OK;
        }

        public int TryGetChain(out ICorDebugChain ppChain) => throw new NotSupportedException();

        public int TryGetCode(out ICorDebugCode ppCode) => throw new NotSupportedException();

        public int TryGetFunction(out ICorDebugFunction ppFunction) => throw new NotSupportedException();

        public int TryGetFunctionToken(out mdMethodDef pToken) => throw new NotSupportedException();

        public int TryGetStackRange(out CORDB_ADDRESS pStart, out CORDB_ADDRESS pEnd) => throw new NotSupportedException();

        public int TryGetCaller(out ICorDebugFrame ppFrame) => throw new NotSupportedException();

        public int TryGetCallee(out ICorDebugFrame ppFrame) => throw new NotSupportedException();

        public int TryCreateStepper(out ICorDebugStepper ppStepper) => throw new NotSupportedException();

        public int TryGetIP(out uint pnOffset, out CorDebugMappingResult pMappingResult) => throw new NotSupportedException();

        public int TrySetIP(uint nOffset) => throw new NotSupportedException();

        public int TryGetLocalVariable(uint dwIndex, out ICorDebugValue ppValue) => throw new NotSupportedException();

        public int TryEnumerateArguments(out ICorDebugValueEnum ppValueEnum) => throw new NotSupportedException();

        public int TryGetArgument(uint dwIndex, out ICorDebugValue ppValue) => throw new NotSupportedException();

        public int TryGetStackDepth(out uint pDepth) => throw new NotSupportedException();

        public int TryGetStackValue(uint dwIndex, out ICorDebugValue ppValue) => throw new NotSupportedException();

        public int TryCanSetIP(uint nOffset) => throw new NotSupportedException();
    }
}
