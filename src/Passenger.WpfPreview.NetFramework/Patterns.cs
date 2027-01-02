using System.Text.RegularExpressions;

namespace Passenger.WpfPreview;

/// <summary>The patterns .NET's compiler generates (Previewer.cs), made as they are first asked for.</summary>
internal sealed partial class Previewer
{
    private static readonly Regex wpfPlace = new(WpfPlaceWords);
    private static readonly Regex xmlPlace = new(XmlPlaceWords);

    private static partial Regex WpfPlace() => wpfPlace;

    private static partial Regex XmlPlace() => xmlPlace;
}
