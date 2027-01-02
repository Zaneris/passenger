namespace System.Security.Principal;

/// <summary>Why something of a Windows account isn't answered here, by its name: never an answer made up, which a program would act on.</summary>
internal static class Refusals
{
    public static PlatformNotSupportedException Of(string member) => new($"{member} is Windows' own and isn't answered on this system.");
}
