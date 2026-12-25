using HarmonyLib;

namespace PenguinLogistics;

// Stored on UnitState so clones, saves and replays carry their own skill state.
// Vanilla 2.18.3 uses UnitEffect 0..8. Keep markers within a single byte.
internal static class Effects
{
    private const UnitEffect OneTurn = (UnitEffect)201;
    private const UnitEffect Slowed = (UnitEffect)204;
    private const UnitEffect Inspired = (UnitEffect)205;
    private const UnitEffect Silenced = (UnitEffect)206;
    private const UnitEffect OverloadActive = (UnitEffect)207;
    private const UnitEffect Guarded = (UnitEffect)208;

    internal static int Recharge(UnitState u)
    {
        for (int i = 0; i < 3; i++)
            if (u.HasEffect(OneTurn + i)) return i + 1;
        return 0;
    }

    internal static void Charge(UnitState u, int turns)
    {
        if (turns > 0) u.AddEffect(OneTurn + (turns - 1));
    }

    private static void Tick(UnitState u)
    {
        int remaining = Recharge(u);
        if (remaining == 0) return;
        u.RemoveEffect(OneTurn + (remaining - 1));
        Charge(u, remaining - 1);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(StartTurnAction), nameof(StartTurnAction.Execute))]
    private static void StartTurn(StartTurnAction __instance, GameState state)
    {
        foreach (var tile in state.Map.Tiles)
        {
            var u = tile.unit;
            if (u == null || u.owner != __instance.PlayerId) continue;
            Tick(u);
            // A newly boarded ship shares the passenger's effect list. A
            // round-trip through a save can give them separate lists.
            var passenger = u.passengerUnit;
            if (passenger != null && passenger.effects?.Pointer != u.effects?.Pointer)
                Tick(passenger);
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(EndTurnAction), nameof(EndTurnAction.Execute))]
    private static void EndTurn(EndTurnAction __instance, GameState state)
    {
        foreach (var tile in state.Map.Tiles)
        {
            var u = tile.unit;
            if (u == null || u.owner != __instance.PlayerId) continue;
            ClearTemporary(u);
            if (u.passengerUnit != null) ClearTemporary(u.passengerUnit);
        }
    }

    private static void ClearTemporary(UnitState u)
    {
        if (u.HasEffect(Slowed)) u.RemoveEffect(Slowed);
        if (u.HasEffect(Silenced)) u.RemoveEffect(Silenced);
        if (Overloaded(u)) u.RemoveEffect(OverloadActive);
    }

    internal static bool Overloaded(UnitState u) => u.HasEffect(OverloadActive);
    internal static void Overload(UnitState u) => u.AddEffect(OverloadActive);

    internal static bool CanGuard(UnitState u) => !u.HasEffect(Guarded);

    internal static void Guard(UnitState u)
    {
        if (CanGuard(u)) u.AddEffect(Guarded);
    }

    internal static void SpendGuard(UnitState u)
    {
        var recipient = u.passengerUnit ?? u;
        if (recipient.HasEffect(Guarded)) recipient.RemoveEffect(Guarded);
    }

    // Consume Guard after the protected hit, never on a preview or cancelled splash.
    [HarmonyPostfix, HarmonyPatch(typeof(AttackAction), nameof(AttackAction.Execute))]
    private static void Hit(AttackAction __instance, GameState state, bool __runOriginal)
    {
        if (!__runOriginal || __instance.Origin == __instance.Target || __instance.Damage < 0) return;
        var target = state.Map.GetTile(__instance.Target)?.unit;
        if (target == null) return;
        var attacker = state.Map.GetTile(__instance.Origin)?.unit;
        if ((attacker?.owner ?? __instance.PlayerId) != target.owner) SpendGuard(target);
    }

    // The passenger survives swapping a ship for its land unit and vice versa.
    internal static bool IsSilenced(UnitState? u) =>
        u != null && (u.HasEffect(Silenced) || u.passengerUnit?.HasEffect(Silenced) == true);

    internal static void Silence(UnitState u)
    {
        if (!u.HasEffect(Silenced)) u.AddEffect(Silenced);
        var passenger = u.passengerUnit;
        if (passenger != null && !passenger.HasEffect(Silenced)) passenger.AddEffect(Silenced);
    }

    internal static void Slow(UnitState u)
    {
        if (!u.HasEffect(Slowed)) u.AddEffect(Slowed);
    }

    internal static void SetInspired(UnitState u, GameState state, bool active)
    {
        if (u.health == 0 || u.HasEffect(Inspired) == active) return;
        if (active)
        {
            int max = u.GetMaxHealth(state);
            u.AddEffect(Inspired);
            u.health = (ushort)(Math.Min(u.health, max) + Rules.BonusHealth(max));
        }
        else
        {
            u.RemoveEffect(Inspired);
            int max = u.GetMaxHealth(state);
            // Remove the temporary HP once, without killing a wounded ally.
            u.health = (ushort)Math.Clamp(u.health - Rules.BonusHealth(max), Math.Min(10, (int)u.health), max);
        }
        SkillBar.AuraChanged(state, u);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.GetMovement))]
    private static void Movement(UnitState unitState, ref int __result)
    {
        if (unitState == null) return;
        // Escape enforces the single extra move. The engine sets moved before
        // finishing its path, so keep the bonus until the attack flag resets.
        if (unitState.attacked && Lappland.IsLappland(unitState)) __result++;
        if (unitState.HasEffect(Slowed)) __result = Math.Max(0, __result - 1);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.GetAttack),
        new[] { typeof(UnitState), typeof(GameState) })]
    private static void Attack(UnitState unitState, ref int __result)
    {
        if (unitState != null && unitState.HasEffect(Inspired)) __result += 50;
    }

    // Guard stays on the operator, including while they travel aboard a ship.
    internal static int GuardBonus(UnitState? unit) =>
        unit != null && (unit.passengerUnit ?? unit).HasEffect(Guarded) ? 50 : 0;

    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.GetDefence))]
    private static void Defence(UnitState unit, ref int __result) => __result += GuardBonus(unit);

    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.GetMaxHealth))]
    private static void Health(UnitState unitState, ref int __result)
    {
        if (unitState != null && unitState.HasEffect(Inspired)) __result += Rules.BonusHealth(__result);
    }
}
