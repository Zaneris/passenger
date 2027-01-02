namespace Passenger.Core;

/// <summary>The runtime options a Windows Forms project may give its program (its RuntimeHostConfigurationOption items) that
/// change how Windows Forms lays out a form.</summary>
[IdentifierHome]
public static class WindowsFormsSwitches
{
    /// <summary>Windows Forms' second anchor layout, off on every .NET unless a project turns it on.</summary>
    public const string AnchorLayoutV2 = "System.Windows.Forms.AnchorLayoutV2";
}
