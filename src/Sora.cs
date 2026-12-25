using System.Reflection;
using HarmonyLib;
using Polytopia.Data;

namespace PenguinLogistics;

// Each board (including an AI simulation or replay) owns its own aura markers.
[HarmonyPatch]
internal static class Sora
{
    internal static bool IsSora(UnitState? u) =>
        u != null && (int)u.type >= 1000 && u.type == EnumCache<UnitData.Type>.GetType("plsora");

    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> BoardChanges()
    {
        foreach (var type in new[]
        {
            typeof(MoveAction), typeof(TrainAction), typeof(ConvertAction), typeof(KillUnitAction),
            typeof(DisbandUnitAction), typeof(EmbarkAction), typeof(DisembarkAction), typeof(UpgradeAction),
            typeof(StartTurnAction), typeof(EndCommandAction)
        })
            yield return AccessTools.Method(type, nameof(ActionBase.Execute));
    }

    // Boats carry over the occupant's HP when swapping unit states. Transfer
    // the base HP and let Refresh apply the aura to the new state exactly once.
    [HarmonyPrefix]
    private static void BeforeSwap(ActionBase __instance, GameState __0)
    {
        var at = __instance.TryCast<EmbarkAction>()?.Coordinates
            ?? __instance.TryCast<DisembarkAction>()?.Coordinates
            ?? __instance.TryCast<UpgradeAction>()?.Coordinates;
        if (at.HasValue && __0.Map.GetTile(at.Value)?.unit is { } unit)
            Effects.SetInspired(unit, __0, false);
    }

    [HarmonyPostfix]
    private static void Refresh(GameState __0)
    {
        var map = __0.Map;
        var units = new Il2CppSystem.Collections.Generic.List<UnitState>();
        map.GetAllUnitStates(units);
        // Merge coverage before changing HP. Moving between two overlapping
        // auras must not remove and reapply the bonus.
        var covered = new HashSet<uint>();
        foreach (var source in units)
        {
            if (source.health == 0 || !IsSora(source.passengerUnit ?? source)) continue;
            var center = source.coordinates;
            foreach (var tile in map.GetArea(center, 2, true, false))
            {
                var ally = tile.unit;
                if (ally == null || ally.owner != source.owner) continue;
                var pos = tile.coordinates;
                if (Math.Abs(pos.X - center.X) + Math.Abs(pos.Y - center.Y) <= 2)
                    covered.Add(ally.id);
            }
        }
        foreach (var unit in units) Effects.SetInspired(unit, __0, covered.Contains(unit.id));
    }
}
