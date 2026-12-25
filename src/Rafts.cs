using HarmonyLib;
using Polytopia.Data;
using PolytopiaBackendBase.Common;
using UnityEngine;

namespace PenguinLogistics;

internal static class Rafts
{
    // Change the cloned renderers, never the shared transport prefab or game state.
    [HarmonyPostfix, HarmonyPatch(typeof(Unit), nameof(Unit.CreateUnit))]
    private static void Passenger(Unit __result, UnitState unitState, TribeType tribe)
    {
        if (__result == null || unitState?.type != UnitData.Type.Transportship ||
            !TribeMenu.Penguin(tribe) || unitState.passengerUnit == null) return;
        var id = EnumCache<UnitData.Type>.GetName(unitState.passengerUnit.type);
        var atlas = GameManager.GetSpriteAtlasManager();
        var deck = id + "_raft";
        if (!atlas.cachedSprites.TryGetValue("Heads", out var sprites) ||
            !sprites.ContainsKey(deck) || !sprites.ContainsKey(id + "_body")) return;

        var visuals = __result.GetComponent<SkinVisualsReference>();
        foreach (var part in visuals.visualParts)
        {
            if (part.DefaultSpriteName == "head_pllogistics")
            {
                SetSprite(part, id + "_body", atlas);
                var transform = part.visualPart.transform;
                transform.localScale = new Vector3(0.72f, 0.72f, 1);
                transform.localPosition = new Vector3(0.015f, 0.195f, 0);
            }
            else if (part.DefaultSpriteName == "pltexas_raft")
                SetSprite(part, deck, atlas);
        }
    }

    private static void SetSprite(SkinVisualsReference.VisualPart part, string name, SpriteAtlasManager atlas)
    {
        part.DefaultSpriteName = name;
        part.visualPart.name = name;
        part.outline.name = name + "_Outline";
        part.renderer.SetSprite(atlas.GetSprite(name, "Heads"));
        part.outlineRenderer.SetSprite(atlas.GetSprite(name + "_outline", "Heads"));
    }
}
