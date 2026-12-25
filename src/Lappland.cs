using HarmonyLib;
using Polytopia.Data;
using Targets = Il2CppSystem.Collections.Generic.List<WorldCoordinates>;

namespace PenguinLogistics;

internal static class Lappland
{
    internal static bool IsLappland(UnitState? u) => u != null && (int)u.type >= 1000 &&
        EnumCache<UnitData.Type>.GetName(u.type) == "pllappland";

    // Check the present owner, including converted units and ships.
    private static bool Penguin(GameState state, UnitState? unit) =>
        unit != null && state.TryGetPlayer(unit.owner, out var owner) && TribeMenu.Penguin(owner.tribe);

    internal static bool Blocked(GameState state, UnitState? attacker, UnitState? target) =>
        Effects.IsSilenced(attacker) && Penguin(state, target);

    [HarmonyPostfix, HarmonyPatch(typeof(AttackCommand), nameof(AttackCommand.IsValid))]
    private static void Validate(AttackCommand __instance, GameState state, ref bool __result, ref string __1)
    {
        if (!__result || !Blocked(state, state.Map.GetTile(__instance.Origin)?.unit,
                state.Map.GetTile(__instance.Target)?.unit)) return;
        __result = false;
        __1 = CommandBase.VALIDATION_ERROR_INVALID_ATTACK_TARGET;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(AttackCommand), nameof(AttackCommand.Execute))]
    private static void Apply(AttackCommand __instance, GameState state)
    {
        var source = state.Map.GetTile(__instance.Origin)?.unit;
        if (!IsLappland(source)) return;
        var target = state.Map.GetTile(__instance.Target)?.unit;
        if (target != null && target.owner != source!.owner) Effects.Silence(target);
    }

    // The battle preview runs before the attack command applies its status.
    [HarmonyPostfix, HarmonyPatch(typeof(BattleHelpers), nameof(BattleHelpers.CanDefenderRetaliate))]
    private static void Retaliation(GameState gameState, UnitState attackingUnit, UnitState defendingUnit,
        ref bool __result)
    {
        if (__result && (IsLappland(attackingUnit) || Effects.IsSilenced(defendingUnit)) &&
            Penguin(gameState, attackingUnit)) __result = false;
    }

    // Area hits can also be queued when the main target belongs to a third tribe.
    [HarmonyPrefix, HarmonyPatch(typeof(AttackAction), nameof(AttackAction.Execute))]
    private static bool AreaHit(AttackAction __instance, GameState state) =>
        __instance.Animation != AttackAction.AnimationType.Splash ||
        !Blocked(state, state.Map.GetTile(__instance.Origin)?.unit, state.Map.GetTile(__instance.Target)?.unit);

    private static void Filter(GameState state, UnitState? attacker, Targets targets)
    {
        if (targets == null || !Effects.IsSilenced(attacker)) return;
        for (int i = targets.Count - 1; i >= 0; --i)
            if (Penguin(state, state.Map.GetTile(targets[i])?.unit)) targets.RemoveAt(i);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.GetAttackOptions))]
    private static void Options(UnitState unit, GameState state, Targets __result) =>
        Filter(state, unit, __result);

    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.GetAttackOptionsAtPosition))]
    private static void OptionsAt(GameState gameState, byte playerId, WorldCoordinates position,
        UnitState customUnitState, Targets __result)
    {
        var u = customUnitState ?? gameState.Map.GetTile(position)?.unit;
        if (u?.owner == playerId) Filter(gameState, u, __result);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.HasAttackOption))]
    private static void Target(UnitState unitState, WorldCoordinates target, GameState gameState, ref bool __result)
    {
        if (__result && Blocked(gameState, unitState, gameState.Map.GetTile(target)?.unit)) __result = false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.CanAttackAnything))]
    private static void HasTargets(UnitState unitState, int range, GameState gameState, ref bool __result)
    {
        if (__result && Effects.IsSilenced(unitState))
            __result = unitState.GetAttackOptions(gameState, range, false).Count != 0;
    }
}
