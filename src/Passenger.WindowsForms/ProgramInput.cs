using System.Diagnostics;
using System.Text;

namespace Passenger.WindowsForms;

/// <summary>What an app writes to a program it started, which off Windows ends its lines with "\n" and would take the "\r" before one for
/// a letter of the line: that is left out of each text written. Messages with headers, as language servers and debug adapters
/// take them, end those with "\r\n" on every system, so from the first of them on all goes as it is written.</summary>
[DebuggerNonUserCode]
internal sealed class ProgramInput(Stream stream, Encoding? encoding, int bufferSize, bool leaveOpen) : StreamWriter(stream, encoding, bufferSize, leaveOpen)
{
    private const string Header = "Content-";

    private bool hasHeaders;

    private string? Fit(string? text)
    {
        hasHeaders |= text?.StartsWith(Header, StringComparison.OrdinalIgnoreCase) == true;
        return hasHeaders ? text : text?.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    public override void Write(string? value) => base.Write(Fit(value));

    public override void Write(char[]? buffer) => Write(new string(buffer));

    public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));

    public override void Write(ReadOnlySpan<char> buffer) => Write(new string(buffer));

    public override void WriteLine(string? value) => base.WriteLine(Fit(value));

    // The end the writer has, the app's own where it gave it one.
    public override void WriteLine() => base.Write(NewLine);
}
