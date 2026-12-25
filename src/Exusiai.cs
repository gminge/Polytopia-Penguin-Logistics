using HarmonyLib;
using Polytopia.Data;

namespace PenguinLogistics;

internal static class Exusiai
{
    private const int Radius = 3;

    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.GetSightRange))]
    private static void Sight(UnitData unitData, ref int __result)
    {
        if (unitData != null && (int)unitData.type >= 1000 &&
            EnumCache<UnitData.Type>.GetName(unitData.type) == "plexusiai") __result = Radius;
    }

    // Let the regular Break Ice command handle action costs and frozen terrain.
    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.CanBreakIce))]
    private static void FindIce(UnitState unitState, GameState gameState, ref bool __result)
    {
        if (__result || Operators.Identify(unitState) != Skill.Overload) return;
        foreach (var tile in gameState.Map.GetArea(unitState.coordinates, Radius, true, false))
        {
            if (!tile.GetExplored(unitState.owner) || !tile.HasBreakableIce(gameState, unitState.owner)) continue;
            __result = true;
            break;
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(BreakIceCommand), nameof(BreakIceCommand.Execute))]
    private static void BreakIce(BreakIceCommand __instance, GameState state)
    {
        var at = __instance.Coordinates;
        if (Operators.Identify(state.Map.GetTile(at)?.unit) != Skill.Overload) return;
        var stack = state.ActionStack;
        for (int i = stack.Count - 1; i >= 0; i--)
        {
            var ice = stack[i].TryCast<BreakIceAreaAction>();
            if (ice == null || ice.Coordinates != at || ice.PlayerId != __instance.PlayerId) continue;
            stack[i] = new BreakIceAreaAction(ice.PlayerId, at, Radius);
            return;
        }
    }

    // DoubleAttack gives two independent target selections. Add exactly one
    // further exchange to each, before the native reselect / end-command actions.
    [HarmonyPostfix, HarmonyPatch(typeof(AttackCommand), nameof(AttackCommand.Execute))]
    private static void SecondShot(AttackCommand __instance, GameState state)
    {
        var from = __instance.Origin;
        var to = __instance.Target;
        var shooter = state.Map.GetTile(from)?.unit;
        if (shooter == null || Operators.Identify(shooter) != Skill.Overload || !Effects.Overloaded(shooter)) return;
        var defender = state.Map.GetTile(to)?.unit;
        if (defender == null || defender.health == 0 || Lappland.Blocked(state, shooter, defender)) return;

        var stack = state.ActionStack;
        int first = stack.Count - 1;
        if (first < 0) return;
        var shot = stack[first].TryCast<AttackAction>();
        if (shot == null || shot.Origin != from || shot.Target != to) return;
        int firstDamage = Croissant.DamageTaken(state, defender, shot.Damage);
        if (firstDamage >= defender.health) return;

        int counterDamage = 0;
        var counter = first > 0 ? stack[first - 1].TryCast<AttackAction>() : null;
        var nextShooter = shooter;
        if (counter != null && counter.Origin == to && counter.Target == from)
        {
            counterDamage = counter.Damage;
            if (counterDamage >= shooter.health) return;
            nextShooter = Operators.AfterHit(state, shooter, counterDamage);
            first--;
        }
        var next = BattleHelpers.GetBattleResults(state, nextShooter,
            Operators.AfterHit(state, defender, shot.Damage), true, false);
        // LIFO, so the second shot runs before its own counterattack.
        if (next.retaliationDamage > 0 && next.attackDamage < defender.health - firstDamage)
            stack.Insert(first++, new AttackAction(defender.owner, to, from, next.retaliationDamage, false,
                AttackAction.AnimationType.Normal, 0));
        stack.Insert(first,
            new AttackAction(shooter.owner, from, to, next.attackDamage, false, AttackAction.AnimationType.Normal, 0));
    }
}
