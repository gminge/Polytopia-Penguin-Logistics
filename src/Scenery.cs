using HarmonyLib;

namespace PenguinLogistics;

internal static class Scenery
{
    // PolyMod 2.0 stores external PNGs in the Heads cache as unnamed sprites.
    // Give our map textures stable names so the mesh renderer can distinguish them.
    [HarmonyPostfix, HarmonyPatch(typeof(PolytopiaDataManager), nameof(PolytopiaDataManager.LoadGameLogicData))]
    private static void NameSprites()
    {
        var atlas = GameManager.GetSpriteAtlasManager();
        if (atlas == null || !atlas.cachedSprites.TryGetValue("Heads", out var heads)) return;
        foreach (var entry in heads)
            if (IsScenery(entry.Key) && entry.Value != null && string.IsNullOrEmpty(entry.Value.name))
                entry.Value.name = entry.Key;
    }

    private static bool IsScenery(string name) =>
        name != null && (name.EndsWith("_pllogistics", StringComparison.Ordinal) ||
                         name.EndsWith("_pllogistics_outline", StringComparison.Ordinal));

    // An empty atlas selects PolyMod's standalone material for external textures.
    [HarmonyPrefix, HarmonyPatch(typeof(SpriteAtlasManager), nameof(SpriteAtlasManager.GetAtlasNameForSprite),
        typeof(string))]
    private static bool Standalone(string spriteName, ref string __result)
    {
        if (!IsScenery(spriteName)) return true;
        __result = "";
        return false;
    }
}
