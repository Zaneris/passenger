using System.Globalization;
using System.Text.Json.Nodes;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;

namespace Passenger.Unity
{
    /// <summary>An asset's objects as Unity imported it, by its guid: each one's local file id, which a reference to it
    /// writes, with its name and type (objects). An imported asset's objects (an Input System action's reference) are named
    /// in a scene by ids its import makes, which the asset's own text does not hold.</summary>
    [NoAutoStaticsCleanup]
    public static partial class PassengerAssets
    {
        [OnCodeInitializing]
        private static void Register()
        {
            if (PassengerLink.MainEditor)
            {
                PassengerLink.Handle("objects", asked => Objects(asked["guid"]?.GetValue<string>()));
            }
        }

        private static JsonObject Objects(string guid)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid ?? string.Empty);
            if (string.IsNullOrEmpty(path))
            {
                throw new PassengerRefused($"No asset of this project has the guid {guid}");
            }
            JsonArray objects = new JsonArray();
            foreach (UnityEngine.Object held in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (held != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(held, out string _, out long local))
                {
                    objects.Add(new JsonObject { ["id"] = local.ToString(CultureInfo.InvariantCulture), ["name"] = held.name, ["type"] = held.GetType().Name });
                }
            }
            return new JsonObject { ["path"] = path, ["objects"] = objects };
        }
    }
}
