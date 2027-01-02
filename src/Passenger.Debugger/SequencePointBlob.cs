using System.Reflection.Metadata;

namespace Passenger.Debugger;

/// <summary>A method's sequence points as a portable PDB writes them, in the order of their offsets, each told by what it
/// adds to the one before.</summary>
internal sealed class SequencePointBlob
{
    private int offset = -1;
    private int line = -1;
    private int column;

    /// <param name="localSignature">The row of the method's signature of locals, 0 for none.</param>
    public SequencePointBlob(int localSignature) => Blob.WriteCompressedInteger(localSignature);

    public BlobBuilder Blob { get; } = new();

    /// <summary>The next point: its offset, and its place, null for a hidden one.</summary>
    public void Add(int at, (int StartLine, int StartColumn, int EndLine, int EndColumn)? place)
    {
        Blob.WriteCompressedInteger(offset < 0 ? at : at - offset);
        offset = at;
        if (place is not { } shown)
        {
            Blob.WriteInt16(0);
            return;
        }
        int lines = shown.EndLine - shown.StartLine;
        int columns = shown.EndColumn - shown.StartColumn;
        Blob.WriteCompressedInteger(lines);
        if (lines == 0)
        {
            Blob.WriteCompressedInteger(columns);
        }
        else
        {
            Blob.WriteCompressedSignedInteger(columns);
        }
        if (line < 0)
        {
            Blob.WriteCompressedInteger(shown.StartLine);
            Blob.WriteCompressedInteger(shown.StartColumn);
        }
        else
        {
            Blob.WriteCompressedSignedInteger(shown.StartLine - line);
            Blob.WriteCompressedSignedInteger(shown.StartColumn - column);
        }
        (line, column) = (shown.StartLine, shown.StartColumn);
    }
}
