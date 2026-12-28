using BepInEx.Logging;
using HarmonyLib;
using Polytopia.Data;
using PolytopiaBackendBase.Common;

namespace PenguinLogistics;

public static class Operators
{
    public static void Load(ManualLogSource logger)
    {
        TribeMusic.RegisterTheme();
        var harmony = new Harmony("penguin_logistics.operators");
        harmony.PatchAll(typeof(Operators));
        harmony.PatchAll(typeof(Effects));
        harmony.PatchAll(typeof(Sora));
        harmony.PatchAll(typeof(Lappland));
        harmony.PatchAll(typeof(Croissant));
        harmony.PatchAll(typeof(Exusiai));
        harmony.PatchAll(typeof(SkillBar));
        harmony.PatchAll(typeof(TribeMenu));
        harmony.PatchAll(typeof(TribeMusic));
        harmony.PatchAll(typeof(Rafts));
        harmony.PatchAll(typeof(Scenery));
        logger.LogMessage("Penguin Logistics skills loaded.");
    }

    internal static Skill Identify(UnitState? unit)
    {
        if (unit == null || (int)unit.type < 1000) return Skill.None;
        return Rules.For(EnumCache<UnitData.Type>.GetName(unit.type));
    }

    // Vanilla giants use the same hull. Check the passenger even after a save or conversion.
    internal static bool IsEmperorShip(UnitState? unit)
    {
        if (unit?.type != UnitData.Type.Juggernaut) return false;
        var passenger = unit.passengerUnit;
        return passenger != null && (int)passenger.type >= 1000 &&
            EnumCache<UnitData.Type>.GetName(passenger.type) == "plemperor";
    }

    // Let the game handle the attack and the original Stomp independently.
    [HarmonyPostfix, HarmonyPatch(typeof(UnitDataExtensions), nameof(UnitDataExtensions.HasAbility),
        typeof(UnitState), typeof(UnitAbility.Type))]
    private static void EmperorDash(UnitState unit, UnitAbility.Type ability, ref bool __result)
    {
        if (!__result && ability == UnitAbility.Type.Dash && IsEmperorShip(unit)) __result = true;
    }

    internal static int Remaining(UnitState u, GameState state, Skill skill) =>
        Rules.Remaining(Rules.Period(skill), state.CurrentTurn, u.createdTurn, Effects.Recharge(u));

    private static bool Enemy(GameState state, PlayerState player, TileData tile)
    {
        var other = tile.unit;
        return other != null && other.health > 0 && other.owner != player.Id &&
               tile.GetExplored(player.Id) && !other.IsInvisible(state, player.Id) &&
               !other.HasActivePeaceTreaty(state, player);
    }

    private static IEnumerable<UnitState> Targets(GameState state, UnitState u, Skill skill)
    {
        if (!state.TryGetPlayer(u.owner, out var player)) yield break;
        var center = u.coordinates;
        if (skill == Skill.Volley)
        {
            foreach (var tile in state.Map.Tiles)
                if (Enemy(state, player, tile) && !Lappland.Blocked(state, u, tile.unit)) yield return tile.unit;
            yield break;
        }
        if (skill == Skill.Guard)
        {
            var gld = state.GameLogicData;
            var operators = gld.GetTribeData(EnumCache<TribeType>.GetType("pllogistics")).unitOverrides;
            foreach (var tile in state.Map.GetArea(center, 1, true, true))
            {
                var ally = tile.unit;
                if (ally == null || ally.owner != u.owner || ally.health == 0) continue;
                var recipient = ally.passengerUnit ?? ally;
                if (Effects.CanGuard(recipient) && operators.ContainsValue(gld.GetUnitData(recipient.type)))
                    yield return recipient;
            }
            yield break;
        }
        int radius = skill == Skill.Stasis ? 2 : 1;
        foreach (var tile in state.Map.GetArea(center, radius, true, false))
        {
            var pos = tile.coordinates;
            if (tile.unit == null || !Rules.InRange(skill, pos.X - center.X, pos.Y - center.Y)) continue;
            if (Enemy(state, player, tile) && !Lappland.Blocked(state, u, tile.unit))
                yield return tile.unit;
        }
    }

    internal static bool CanCast(GameState state, UnitState u, Skill skill)
    {
        if (skill == Skill.None || state.CurrentPlayer != u.owner || u.attacked ||
            u.health == 0 || u.HasEffect(UnitEffect.Frozen) || Remaining(u, state, skill) != 0) return false;
        // Dash may have used movement already. DoubleReady is consumed by the first attack.
        if (skill == Skill.Overload) return u.HasEffect(UnitEffect.DoubleReady) && !Effects.Overloaded(u);
        return !u.moved && (skill == Skill.Burst || Targets(state, u, skill).Any());
    }

    // Boost is a serializable coordinate command. Only operators with active skills repurpose it.
    [HarmonyPrefix, HarmonyPatch(typeof(BoostCommand), nameof(BoostCommand.IsValid))]
    private static bool Validate(BoostCommand __instance, GameState gameState, ref bool __result, ref string __1)
    {
        var u = gameState.Map.GetTile(__instance.Coordinates)?.unit;
        var skill = Identify(u);
        if (skill == Skill.None) return true;
        __result = u!.owner == __instance.PlayerId && CanCast(gameState, u, skill);
        __1 = __result ? "" : CommandBase.VALIDATION_ERROR_MISSING_TARGET;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(BoostCommand), nameof(BoostCommand.Execute))]
    private static bool Cast(BoostCommand __instance, GameState state)
    {
        var u = state.Map.GetTile(__instance.Coordinates)?.unit;
        var skill = Identify(u);
        if (skill == Skill.None) return true;
        if (u!.owner != __instance.PlayerId || !CanCast(state, u, skill)) return false;

        var actions = new List<ActionBase>();
        if (skill == Skill.Overload)
        {
            Effects.Overload(u);
        }
        else if (skill == Skill.Guard)
        {
            foreach (var ally in Targets(state, u, skill)) Effects.Guard(ally);
        }
        else
        {
            // Use a detached attacker with the requested attack stat. No shared GLD is mutated.
            var type = skill == Skill.Volley ? UnitData.Type.Catapult : EnumCache<UnitData.Type>.GetType("pltexas");
            var attacker = CopyForBattle(state, u, type);
            var targets = Targets(state, u, skill).ToList();
            if (skill == Skill.Volley)
                Volley(state, attacker, targets, actions);
            else
            {
                foreach (var enemy in targets)
                {
                    if (skill == Skill.Stasis) Effects.Slow(enemy);
                    Hit(state, attacker, enemy, actions);
                }
                if (skill == Skill.Burst) actions.Add(new IncreaseCurrencyAction(u.owner, u.coordinates, 1, 0));
            }
        }

        if (skill != Skill.Overload) u.MakeExhauseted(state);
        Effects.Charge(u, Rules.Period(skill));
        // ActionStack is LIFO. Resolve hits before the UI refresh and end-of-command bookkeeping.
        state.ActionStack.Add(new EndCommandAction(u.owner, CommandType.Boost));
        state.ActionStack.Add(new RunDeferredAction(u.owner));
        for (int i = actions.Count - 1; i >= 0; i--) state.ActionStack.Add(actions[i]);
        return false;
    }

    private static UnitState CopyForBattle(GameState state, UnitState u, UnitData.Type type)
    {
        var copy = UnitState.Create(u.owner, state.GameLogicData.GetUnitData(type), u.coordinates,
            u.home, u.createdTurn, state.Map.Width, state.Map.Height, u.birthClimate, u.birthClimateSkinType);
        copy.promotionLevel = u.promotionLevel;
        copy.health = u.health;
        return copy;
    }

    // Multiple hits are queued before the first one lands. The next hit sees
    // post-hit HP and spent shields, without changing the live effect list.
    internal static UnitState AfterHit(GameState state, UnitState unit, int damage)
    {
        int taken = Croissant.DamageTaken(state, unit, damage);
        if (damage <= 0 && Effects.GuardBonus(unit) == 0) return unit;
        var copy = CopyForBattle(state, unit, unit.type);
        copy.health = (ushort)(unit.health - taken);
        copy.effects = unit.effects;
        var passenger = unit.passengerUnit;
        copy.passengerUnit = passenger;
        if (taken != damage || Effects.GuardBonus(unit) != 0)
        {
            if (passenger != null)
                copy.passengerUnit = CopyForBattle(state, passenger, passenger.type);
            var recipient = copy.passengerUnit ?? copy;
            recipient.effects = new Il2CppSystem.Collections.Generic.List<UnitEffect>();
            foreach (var effect in (passenger ?? unit).effects) recipient.AddEffect(effect);
            Effects.SpendGuard(copy);
            if (taken != damage) Effects.Charge(recipient, Croissant.Period);
        }
        return copy;
    }

    private static int Hit(GameState state, UnitState attacker, UnitState target, List<ActionBase> actions)
    {
        int damage = BattleHelpers.GetBattleResults(state, attacker, target, true, false).attackDamage;
        actions.Add(new AttackAction(attacker.owner, attacker.coordinates, target.coordinates, damage,
            false, AttackAction.AnimationType.Splash, 0));
        return damage;
    }

    private static void Volley(GameState state, UnitState attacker, List<UnitState> targets, List<ActionBase> actions)
    {
        // Both choices must be identical when replaying the same command.
        var rng = new Random(unchecked(state.Seed + (int)state.CurrentTurn * 397
            + state.CurrentCommand * 31 + attacker.coordinates.ToIndex(state.Map.Width)));
        int index = rng.Next(targets.Count);
        var first = targets[index];
        int damage = Hit(state, attacker, first, actions);
        if (Croissant.DamageTaken(state, first, damage) >= first.health) targets.RemoveAt(index);
        if (targets.Count == 0) return;
        var second = targets[rng.Next(targets.Count)];
        if (second.Pointer == first.Pointer)
            second = AfterHit(state, first, damage);
        Hit(state, attacker, second, actions);
    }

    // Native splash only applies to ranged units. Keep Mostima's melee range and persist.
    [HarmonyPostfix, HarmonyPatch(typeof(AttackCommand), nameof(AttackCommand.Execute))]
    private static void Splash(AttackCommand __instance, GameState state)
    {
        var u = state.Map.GetTile(__instance.Origin)?.unit;
        if (Identify(u) != Skill.Stasis || !state.TryGetPlayer(u!.owner, out var owner)) return;
        foreach (var tile in state.Map.GetArea(__instance.Target, 1, true, false))
        {
            if (!Enemy(state, owner, tile) || Lappland.Blocked(state, u, tile.unit)) continue;
            int damage = BattleHelpers.GetBattleResults(state, u, tile.unit, true, false).GetFlooredHalfAttackDamage();
            if (damage > 0) state.ActionStack.Add(new AttackAction(u.owner, u.coordinates, tile.coordinates,
                damage, false, AttackAction.AnimationType.Splash, 0));
        }
    }
}
