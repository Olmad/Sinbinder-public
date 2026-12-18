// Unity scene selection and the separately tested lords/recipes mode only.
// Upgrade state, delivery, placement and save restoration run production code.
namespace UnityEngine.SceneManagement
{
    internal static class SceneManager
    {
        internal static string SceneName = "Crypt_Entrance";
        internal static (string name, int handle) GetActiveScene() => (SceneName, 0);
    }
}

namespace Sinbinder.Gameplay
{
    internal static class Lords
    {
        internal static bool Active { get; set; }
        internal static string Player => "player";
    }

    internal static class Trophies
    {
        internal enum Kind { GolemRecipe }
        internal static bool HasRecipe { get; set; }
        internal static bool Has(string lord, Kind kind) => HasRecipe && lord == "player" && kind == Kind.GolemRecipe;
    }
}
