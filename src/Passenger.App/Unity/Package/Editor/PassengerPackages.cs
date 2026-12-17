using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor.PackageManager;

namespace Passenger.Unity
{
    /// <summary>The project's packages resolved where Passenger asks (resolve), once it has written the manifest: the
    /// Package Manager reads the manifest again and fetches what it names, as its own window's changes have it do.</summary>
    public static partial class PassengerPackages
    {
        [OnCodeInitializing]
        private static void Register()
        {
            if (PassengerLink.MainEditor)
            {
                PassengerLink.Handle("resolve", _ =>
                {
                    Client.Resolve();
                    return new JsonObject { ["resolving"] = true };
                });
            }
        }
    }
}
