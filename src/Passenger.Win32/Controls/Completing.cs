using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Passenger.Win32;

/// <summary>IAutoComplete2, its calls in their table's order.</summary>
[GeneratedComInterface, Guid("EAC04BC0-3791-11D2-BB95-0060977B464C")]
internal unsafe partial interface ICompleting
{
    [PreserveSig]
    int Init(nint box, nint strings, char* key, char* format);

    [PreserveSig]
    int Enable(int enabled);

    [PreserveSig]
    int SetOptions(uint options);

    [PreserveSig]
    int GetOptions(uint* options);
}

/// <summary>What completes the text of a box by a program's own words (AutoCompleteMode). It completes nothing yet: one types as in any other box.</summary>
[GeneratedComClass]
internal sealed unsafe partial class Completing : ICompleting
{
    private uint asked;

    public int Init(nint box, nint strings, char* key, char* format) => Results.Ok;

    public int Enable(int enabled) => Results.Ok;

    public int SetOptions(uint options)
    {
        asked = options;
        return Results.Ok;
    }

    public int GetOptions(uint* options)
    {
        *options = asked;
        return Results.Ok;
    }
}
