using System.Globalization;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>The program's culture read from its memory, none of its code run, for the numbers the debugger writes where the
/// program can run none: the culture CultureInfo.CurrentCulture gives the thread (its own, else the default for threads,
/// else the user's), its numbers' separators, signs, symbols, digits and patterns as the program holds them, else as a
/// culture of that name has them.</summary>
public partial class ManagedDebugger
{
    /// <summary>The static fields CultureInfo.CurrentCulture reads the culture from, in its order.</summary>
    private static readonly string[] CurrentCultureFields = ["s_currentThreadCulture", "s_DefaultThreadCurrentCulture", "s_userDefaultCulture"];

    /// <summary>NumberFormatInfo's fields, each by the property that sets it.</summary>
    private static readonly (string Field, Action<NumberFormatInfo, string> Set)[] NumberTexts =
    [
        ("_positiveSign", (numbers, text) => numbers.PositiveSign = text),
        ("_negativeSign", (numbers, text) => numbers.NegativeSign = text),
        ("_numberDecimalSeparator", (numbers, text) => numbers.NumberDecimalSeparator = text),
        ("_numberGroupSeparator", (numbers, text) => numbers.NumberGroupSeparator = text),
        ("_currencyDecimalSeparator", (numbers, text) => numbers.CurrencyDecimalSeparator = text),
        ("_currencyGroupSeparator", (numbers, text) => numbers.CurrencyGroupSeparator = text),
        ("_currencySymbol", (numbers, text) => numbers.CurrencySymbol = text),
        ("_nanSymbol", (numbers, text) => numbers.NaNSymbol = text),
        ("_positiveInfinitySymbol", (numbers, text) => numbers.PositiveInfinitySymbol = text),
        ("_negativeInfinitySymbol", (numbers, text) => numbers.NegativeInfinitySymbol = text),
        ("_percentDecimalSeparator", (numbers, text) => numbers.PercentDecimalSeparator = text),
        ("_percentGroupSeparator", (numbers, text) => numbers.PercentGroupSeparator = text),
        ("_percentSymbol", (numbers, text) => numbers.PercentSymbol = text),
        ("_perMilleSymbol", (numbers, text) => numbers.PerMilleSymbol = text),
    ];

    private static readonly (string Field, Action<NumberFormatInfo, int> Set)[] NumberCounts =
    [
        ("_numberDecimalDigits", (numbers, count) => numbers.NumberDecimalDigits = count),
        ("_currencyDecimalDigits", (numbers, count) => numbers.CurrencyDecimalDigits = count),
        ("_percentDecimalDigits", (numbers, count) => numbers.PercentDecimalDigits = count),
        ("_numberNegativePattern", (numbers, pattern) => numbers.NumberNegativePattern = pattern),
        ("_currencyPositivePattern", (numbers, pattern) => numbers.CurrencyPositivePattern = pattern),
        ("_currencyNegativePattern", (numbers, pattern) => numbers.CurrencyNegativePattern = pattern),
        ("_percentPositivePattern", (numbers, pattern) => numbers.PercentPositivePattern = pattern),
        ("_percentNegativePattern", (numbers, pattern) => numbers.PercentNegativePattern = pattern),
    ];

    private static readonly (string Field, Action<NumberFormatInfo, int[]> Set)[] NumberGroups =
    [
        ("_numberGroupSizes", (numbers, sizes) => numbers.NumberGroupSizes = sizes),
        ("_currencyGroupSizes", (numbers, sizes) => numbers.CurrencyGroupSizes = sizes),
        ("_percentGroupSizes", (numbers, sizes) => numbers.PercentGroupSizes = sizes),
    ];

    /// <summary>How the program's culture writes numbers on a thread, read in the frame given; null where no culture is set
    /// for it yet (the user's is made as the program first asks for it) or one cannot be read.</summary>
    internal NumberFormatInfo? ProgramNumberFormat(ThreadId threadId, FrameStackDepth stackDepth) =>
        ProgramNumberFormat(() => GetIlFrameForThreadIdAndStackDepth(threadId, stackDepth), CurrentCultureFields, _process?.GetThread(threadId.Value));

    /// <summary>How the program's culture writes numbers on a thread a recording read values of, as the program holds it at
    /// the stop: the thread's own where it still runs, else, its own gone with it, the one a thread that sets none takes (the
    /// default for threads, else the user's); read once a stop, null where the program holds none.</summary>
    private NumberFormatInfo? RecordedNumberFormat(uint thread)
    {
        if (_recordedNumbers.TryGetValue(thread, out NumberFormatInfo? known))
        {
            return known;
        }
        ICorDebugFrame? own = _threads.GetValueOrDefault((int)thread)?.Thread is { } running ? FirstIlFrame(running) : null;
        ICorDebugFrame? any = own ?? _threads.Values.Select(each => FirstIlFrame(each.Thread)).FirstOrDefault(frame => frame is not null);
        NumberFormatInfo? numbers = any is null ? null : ProgramNumberFormat(() => any, own is null ? CurrentCultureFields[1..] : CurrentCultureFields);
        _recordedNumbers[thread] = numbers;
        return numbers;
    }

    /// <summary>Each recorded thread's numbers read at this stop (<see cref="RecordedNumberFormat"/>), forgotten as the program
    /// runs on.</summary>
    private readonly Dictionary<uint, NumberFormatInfo?> _recordedNumbers = [];

    /// <summary>A thread's newest frame of IL, by which its statics are read; null for none, or a thread it cannot be read of.</summary>
    private ICorDebugFrame? FirstIlFrame(ICorDebugThread thread)
    {
        try
        {
            return EnumerateFramesForThread(thread).FirstOrDefault(frame => frame is ICorDebugILFrame);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return null;
        }
    }

    /// <summary>How the program's culture writes numbers, read in the frame <paramref name="frameOf"/> gives from the first of
    /// <paramref name="fields"/> (of <see cref="CurrentCultureFields"/>) that holds one, <paramref name="thread"/>'s own first where the
    /// runtime keeps it in the thread (<see cref="DebuggedRuntime.ThreadCulture"/>); null where none does or it cannot be read.</summary>
    private NumberFormatInfo? ProgramNumberFormat(Func<ICorDebugFrame> frameOf, IReadOnlyList<string> fields, ICorDebugThread? thread = null)
    {
        try
        {
            if (CoreLib is not { } coreLib
                || coreLib.Module.GetMetaDataInterface<IMetaDataImport>().FindTypeDefByNameOrNull("System.Globalization.CultureInfo", mdToken.Nil) is not { } cultureType)
            {
                return null;
            }
            ICorDebugClass cultureClass = coreLib.Module.GetClassFromToken(cultureType);
            ICorDebugFrame frame = frameOf();
            ICorDebugObjectValue? threads = Runtime.ThreadCulture is { } held && thread is not null && thread.TryGetObject(out ICorDebugValue? its) is Cor.S_OK
                ? its.UnwrapDebugValueToObjectOrNull()?.FieldNamed(held)?.UnwrapDebugValueToObjectOrNull() : null;
            ICorDebugObjectValue? culture = threads ?? fields
                .Select(field => cultureClass.FieldNamed(field) is { IsNil: false } token && cultureClass.TryGetStaticFieldValue(token, frame, out ICorDebugValue? value) is Cor.S_OK
                    ? value.UnwrapDebugValueToObjectOrNull()
                    : null)
                .FirstOrDefault(found => found is not null);
            if (culture is null || culture.OwnField(Runtime.Field("_name"))?.UnwrapDebugValue() is not ICorDebugStringValue { String: { } name })
            {
                return null;
            }
            // The user's overrides (Windows' regional settings) are this user's, the debugger's too.
            bool overridden = culture.OwnField(Runtime.Field("_cultureData"))?.UnwrapDebugValue() is ICorDebugObjectValue data && data.OwnField(Runtime.Field("_bUseOverrides"))?.UnwrapDebugValue() is ICorDebugGenericValue flag
                && flag.GetValueAsBytes() is [not 0, ..];
            NumberFormatInfo numbers = (NumberFormatInfo)new CultureInfo(name, overridden).NumberFormat.Clone();
            if (culture.OwnField(Runtime.Field("_numInfo"))?.UnwrapDebugValue() is ICorDebugObjectValue own and not ICorDebugStringValue)
            {
                Copy(own, numbers);
            }
            return NumberFormatInfo.ReadOnly(numbers);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            Log($"The program's culture could not be read: {error.Message}");
            return null;
        }
    }

    /// <summary>A line the Debug Console shows.</summary>
    internal void Say(string line) => OnConsole?.Invoke($"{line}\n");

    /// <summary>The program's NumberFormatInfo's values in place of the culture's: each field read as the type its property
    /// sets, one not read (a runtime naming it otherwise) left as the culture has it.</summary>
    private void Copy(ICorDebugObjectValue held, NumberFormatInfo numbers)
    {
        foreach ((string field, Action<NumberFormatInfo, string> set) in NumberTexts)
        {
            if (held.OwnField(Runtime.Field(field))?.UnwrapDebugValue() is ICorDebugStringValue { String: { } text })
            {
                set(numbers, text);
            }
        }
        foreach ((string field, Action<NumberFormatInfo, int> set) in NumberCounts)
        {
            if (held.OwnField(Runtime.Field(field))?.UnwrapDebugValue() is ICorDebugGenericValue { Size: 4 } count)
            {
                set(numbers, BitConverter.ToInt32(count.GetValueAsBytes()));
            }
        }
        foreach ((string field, Action<NumberFormatInfo, int[]> set) in NumberGroups)
        {
            if (held.OwnField(Runtime.Field(field))?.UnwrapDebugValue() is ICorDebugArrayValue sizes)
            {
                set(numbers, [.. Enumerable.Range(0, sizes.Count).Select(at => BitConverter.ToInt32(((ICorDebugGenericValue)sizes.GetElementAtPosition(at)).GetValueAsBytes()))]);
            }
        }
    }
}
