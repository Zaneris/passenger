namespace Passenger.Debugger.Models.Response;

public class ExceptionInfo
{
    public string ExceptionId { get; set; } = null!;
    public Core.Words Description { get; set; } = null!;
    public ExceptionBreakMode BreakMode { get; set; }

    /// <summary>Where the exception is caught, for one stopped as its handler was found; null where nothing catches it, or
    /// that is not known at its stop.</summary>
    public ExceptionCatch? CaughtIn { get; set; }
    public int Code { get; set; }

    /// <summary>What the exception holds; null where the runtime holds it by no object the debugger can read.</summary>
    public ExceptionDetails? Details { get; set; }

    public class ExceptionDetails
    {
        public string Message { get; set; } = null!;
        public string TypeName { get; set; } = null!;
        public string FullTypeName { get; set; } = null!;
        public string EvaluateName { get; set; } = null!;
        public string StackTrace { get; set; } = null!;
        public List<ExceptionDetails> InnerException { get; set; } = null!;
        public string FormattedDescription { get; set; } = null!;
        public int HResult { get; set; }
        public string Source { get; set; } = null!;
    }
}

/// <summary>The handler that catches an exception: its method as a sentence names it ("Bank.Close"), and the catch's file and
/// line (from 1) where its symbols place it.</summary>
public sealed record ExceptionCatch(string Method, string? Path, int? Line)
{
    /// <summary>Its method in words where they say more than its code as written (a program's top-level statements); null
    /// otherwise, <see cref="Method"/> holding their English.</summary>
    public Core.Words? MethodWords { get; init; }
}

public enum ExceptionBreakMode
{
    Never = 0,
    Always = 1,
    Unhandled = 2,
    UserUnhandled = 3,
    Unknown = 2147483647
}
