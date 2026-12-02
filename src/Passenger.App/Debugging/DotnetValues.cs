using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>How .NET's own types read in the debugger (<see cref="DapTypePresentation"/>): an exception opens to what a person
/// reads it for, its message, inner exception, stack trace, data and HResult, then what its own type adds that anyone may
/// read (an argument's name, a file's), its fields under Raw View.</summary>
public static class DotnetValues
{
    public static IReadOnlyList<DapTypePresentation> Presentations { get; } =
    [
        new()
        {
            Type = "System.Exception",
            Assembly = "System.Private.CoreLib",
            Rows =
            [
                new DapPresentedRow("Message", "Message"),
                new DapPresentedRow("InnerException", "InnerException"),
                new DapPresentedRow("StackTrace", "StackTrace"),
                new DapPresentedRow("Data", "Data"),
                new DapPresentedRow("HResult", "HResult"),
            ],
            PublicDeriving = true,
        },
    ];
}
