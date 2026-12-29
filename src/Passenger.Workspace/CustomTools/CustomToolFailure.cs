using System.Xml;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.Workspace.CustomTools;

/// <summary>Why a custom tool made nothing of its file, and the line and column there it stopped at, from 1; 0 for none.</summary>
public sealed class CustomToolFailure(Words why, int line = 0, int column = 0) : InvalidOperationException(why.English), IWordedFailure
{
    /// <summary>A failure at an element of an XML file.</summary>
    internal static CustomToolFailure At(XElement element, Words why) => element is IXmlLineInfo at && at.HasLineInfo() ? new(why, at.LineNumber, at.LinePosition) : new(why);

    public Words Why { get; } = why;

    public int Line { get; } = line;

    public int Column { get; } = column;
}
