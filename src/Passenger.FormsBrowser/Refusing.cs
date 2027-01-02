using Passenger.Win32;
using Windows.Win32.Foundation;

namespace Passenger.FormsBrowser;

/// <summary>What is not answered of Internet Explorer's objects, each member told of once by its name.</summary>
internal abstract class Refusing
{
    protected static HRESULT Refused(string member)
    {
        Failures.Tell($"{member} of Internet Explorer's isn't answered: a web page is shown by the system's own web view");
        return HRESULT.E_NOTIMPL;
    }
}
