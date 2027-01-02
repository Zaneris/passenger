using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Passenger.WindowsForms;

/// <summary>What a menu shows of an item's keys, which Windows Forms asks of Keys' converter and has come here (Passenger.WinFormsPatch). An app that asks the converter itself is answered as
/// on Windows, as it may read that text again.</summary>
[DebuggerNonUserCode]
public static class Shortcuts
{
    public static string? Shown(TypeConverter converter, ITypeDescriptorContext? context, CultureInfo? culture, object keys) =>
        KeySigns.AreShown ? OnMac(converter, culture, keys) : converter.ConvertToString(context, culture, keys);

    public static string OnMac(TypeConverter converter, CultureInfo? culture, object keys) =>
        KeySigns.Of(Convert.ToInt32(keys, CultureInfo.InvariantCulture), key => converter.ConvertToString(null, culture, Enum.ToObject(keys.GetType(), key)));
}
