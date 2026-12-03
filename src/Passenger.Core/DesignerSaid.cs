using System.Text.Json.Serialization;

namespace Passenger.Core;

/// <summary>The designer's words as the window says them: <see cref="FormDesignerWords"/>' key with the arguments the designer
/// gave, a number or text each, in the person's language; as written where they are Windows Forms' own or a program's, and
/// in the designer's English where this build's resources lack the key or take other arguments.</summary>
public sealed partial record DesignerSaid
{
    [JsonIgnore]
    public Words Said => Words.Of(new KeptWords(English, Key is null ? null : typeof(FormDesignerWords).FullName, Key,
        Arguments is null ? null : [.. Arguments.Select(a => new KeptArgument(a.Name, a.Text, a.Number))]), typeof(FormDesignerWords).Assembly);
}
