namespace Passenger.Win32;

/// <summary>What a COM call answers (HRESULT).</summary>
internal static class Results
{
    public const int Ok = 0, False = 1, NotImplemented = unchecked((int)0x80004001), NoInterface = unchecked((int)0x80004002), Failed = unchecked((int)0x80004005), InvalidArgument = unchecked((int)0x80070057),
        NotRegistered = unchecked((int)0x80040154), NoFormat = unchecked((int)0x80040064), BadClip = unchecked((int)0x800401D3), NoAdvise = unchecked((int)0x80040003);
}
