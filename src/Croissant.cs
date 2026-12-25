using HarmonyLib;
using Polytopia.Data;

namespace PenguinLogistics;

internal static class Croissant
{
    internal const int Period = 3;

    // The passenger keeps the same cooldown across boarding and landing.
    internal static int? Remaining(GameState? state, UnitState? unit)
    {
        var u = unit?.passengerUnit ?? unit;
        if (state == null || u == null || (int)u.type < 1000 ||
            u.type != EnumCache<UnitData.Type>.GetType("plcroissant")) return null;
        return Rules.Remaining(Period, state.CurrentTurn, u.createdTurn, Effects.Recharge(u));
    }

    internal static int DamageTaken(GameState state, UnitState target, int damage) =>
        damage > 0 && Remaining(state, target) == 0 ? 0 : damage;

    // The engine queues the advance before it executes any damage. Keep the
    // raw damage on the action so zero damage never consumes the shield.
    [HarmonyPostfix, HarmonyPatch(typeof(BattleHelpers), nameof(BattleHelpers.GetBattleResults))]
    private static void PreventAdvance(GameState gameState, UnitState defendingUnit, ref BattleResults __result)
    {
        if (__result.shouldMoveToDefeatedEnemyTile && Remaining(gameState, defendingUnit) == 0)
            __result.shouldMoveToDefeatedEnemyTile = false;
    }

    private static bool Block(GameState state, WorldCoordinates at, int damage)
    {
        if (damage <= 0) return false;
        var target = state.Map.GetTile(at)?.unit;
        if (target == null || target.health == 0 || Remaining(state, target) != 0) return false;
        Effects.Charge(target.passengerUnit ?? target, Period);
        return true;
    }

    // Run after Lappland has had a chance to cancel a silenced splash.
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(AttackAction), nameof(AttackAction.Execute))]
    private static void Absorb(AttackAction __instance, GameState state, bool __runOriginal)
    {
        if (!__runOriginal || !Block(state, __instance.Target, __instance.Damage)) return;
        __instance.Damage = 0;
        __instance.ShouldMoveToTarget = false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(FreezeUnitAction), nameof(FreezeUnitAction.Execute))]
    private static void Freeze(FreezeUnitAction __instance, GameState gameState)
    {
        if (Block(gameState, __instance.Target, __instance.Damage)) __instance.Damage = 0;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(DamageIndicator), nameof(DamageIndicator.Show))]
    private static void Preview(Unit unit, ref float damage)
    {
        if (damage > 0 && Remaining(GameManager.GameState, unit?.UnitState) == 0) damage = 0;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Unit), nameof(Unit.ShowDeathIndicator))]
    private static bool ShowDeath(Unit __instance) =>
        Remaining(GameManager.GameState, __instance.UnitState) != 0;
}
