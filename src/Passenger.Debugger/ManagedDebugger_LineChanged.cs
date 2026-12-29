using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;

namespace Passenger.Debugger;

/// <summary>When Did This Change? of a local, or of a parameter its method set: the line that gave it the value it has, looked for back
/// through the lines its call is known to have run; where some between aren't known, that is what is said.</summary>
public partial class ManagedDebugger
{
    /// <summary>The line of a call's that last changed a name's value, asked at its line <paramref name="at"/>, null for the live stop
    /// it stands at; null where the name is none of its lines', or a parameter still what the call was given.</summary>
    private ChangeFound? LineChanged(KeptMoment call, string name, int? at)
    {
        if (LinesOf(call.Moment.Index) is not { } lines)
        {
            return null;
        }
        int line = at ?? lines.Lines.Count - 1;
        if (line < 0 || line >= lines.Lines.Count)
        {
            return null;
        }
        Words value = Words.Verbatim(name);
        CallLine asked = lines.Lines[line];
        LineName named = NamesAt(lines, line, lines.Runs[asked.Run].At(asked.Line)).FirstOrDefault(each => each.Name == name);
        if (named.Slot is not int slot)
        {
            return named.Name is null ? null : new ChangeFound(null, DebuggerWords.ChangeLinesUnrecorded(value));
        }
        Capture capture = NewRecordingCapture(null, (uint)call.Moment.ThreadId);
        for (int run = asked.Run; run >= 0; run--)
        {
            Replayed came = lines.Runs[run];
            int until = run < asked.Run || at is null && came.Gap == LineGap.None ? came.Changes.Count : came.Lines[asked.Line].Changes;
            int began = came.Lines.Count == 0 ? until : came.Lines[0].Changes;
            for (int change = LastBefore(came.Changes, until, slot); change >= began; change = LastBefore(came.Changes, change, slot))
            {
                int before = LastBefore(came.Changes, change, slot);
                // Not known just before is not known to have changed here.
                if (Said(came.Changes[change].Value) is not { } now || before >= 0 && Said(came.Changes[before].Value) is null)
                {
                    return new ChangeFound(null, DebuggerWords.ChangeLinesUnrecorded(value));
                }
                string? was = before < 0 ? null : Said(came.Changes[before].Value);
                if (was == now)
                {
                    continue;
                }
                int made = came.Lines.Index().LastOrDefault(each => each.Item.Changes <= change).Index;
                // A local holds nothing before its first line sets it.
                bool first = was is null || before < began && run == 0 && !IsGiven(named, lines);
                return new ChangeFound(call.Moment, first ? DebuggerWords.SetAtLine(value, Words.Verbatim(now)) : DebuggerWords.ChangedAtLine(value, Words.Verbatim(was!), Words.Verbatim(now)))
                {
                    Line = lines.Lines.Index().First(each => each.Item.Run == run && each.Item.Line == made).Index,
                };
            }
            if (came.Lines.Count == 0 || came.Lines[0].Gap != LineGap.None)
            {
                return new ChangeFound(null, DebuggerWords.ChangeLinesUnrecorded(value));
            }
        }
        return null;

        string? Said(Held held) => HeldText(LineRow(capture, lines.Method.Module, name, named.Type, held, named.Field));
    }

    /// <summary>A row's value, null for one not known, or cut short.</summary>
    [VerbatimWords("a value the program held, as its row writes it")]
    private static string? HeldText(VariableInfo row) => row.Failure is null && !row.Value.EndsWith('…') ? row.Value : null;

    private static int LastBefore(IReadOnlyList<ReplayedChange> changes, int before, int slot)
    {
        for (int change = before - 1; change >= 0; change--)
        {
            if (changes[change].Slot == slot)
            {
                return change;
            }
        }
        return -1;
    }

    /// <summary>Whether a name is a parameter, which holds what the call was given before any line sets it.</summary>
    private static bool IsGiven(LineName named, CallLines lines) => named.Slot < 0 || lines.Method.Names.Contains(named.Name);
}
