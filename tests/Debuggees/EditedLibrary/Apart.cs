using System.Runtime.Versioning;

[assembly: SupportedOSPlatform("windows")]

namespace EditedLibrary;

public static class Apart
{
    public static int Run()
    {
        int answer = 1;
        Thread thread = new(() => answer = 21);
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return answer;
    }
}
