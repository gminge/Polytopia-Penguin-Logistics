using HarmonyLib;
using Il2CppInterop.Runtime;
using Polytopia.Data;

namespace PenguinLogistics;

internal static class SkillBar
{
    private static string Key(Skill skill) => "pl." + skill.ToString().ToLowerInvariant();

    private static string Icon(Skill skill) => skill switch
    {
        Skill.Burst => "UI_StarIcon",
        Skill.Volley or Skill.Overload => "UI_attack",
        Skill.Stasis => "UI_freezearea",
        Skill.Guard => "UI_rewards_citywall",
        _ => "UI_boost"
    };

    // Reuse the game's promotion bubble, including its animation and lifetime.
    // Keep capture, promotion and other native hints first.
    [HarmonyPostfix, HarmonyPatch(typeof(Unit), nameof(Unit.CheckOverheadHintBubble))]
    private static void ReadyHint(Unit __instance)
    {
        var u = __instance.UnitState;
        var skill = Operators.Identify(u);
        if (skill == Skill.None || (__instance.overHeadIcon != null &&
            __instance.overHeadIcon.Type != HintIcon.IconTypes.None)) return;
        var state = GameManager.GameState;
        var selection = LevelManager.GetClientInteraction();
        if (state == null || selection == null || selection.selectedUnit != null ||
            !GameManager.IsPlayerLocal(u.owner) || !Operators.CanCast(state, u, skill)) return;
        __instance.ShowOverheadHintBubble(HintIcon.IconTypes.Promote, new BoostCommand(u.owner, u.coordinates));
        var hint = __instance.overHeadIcon;
        // SetIcon sizes to source pixels. Keep the promotion marker's UI rect.
        if (hint == null) return;
        hint.icon.sprite = GameManager.GetSpriteAtlasManager().GetSprite(Icon(skill), "UI");
        hint.icon.rectTransform.sizeDelta = UnityEngine.Vector2.one * (hint.currTypeData.iconSize * 0.72f);
    }

    private static bool IsSkillHint(Unit unit)
    {
        var hint = unit.overHeadIcon;
        return hint != null && hint.Type == HintIcon.IconTypes.Promote &&
               hint.icon.sprite != hint.currTypeData.icon && Operators.Identify(unit.UnitState) != Skill.None;
    }

    // Keep every movement target clickable even when a nearby operator is ready.
    [HarmonyPostfix, HarmonyPatch(typeof(ClientInteraction), nameof(ClientInteraction.SelectUnit))]
    private static void HideWhileMoving()
    {
        var units = MapRenderer.Current?.RenderedUnits;
        if (units == null) return;
        foreach (var unit in units)
            if (unit != null && IsSkillHint(unit)) unit.HideOverheadHintBubble();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ClientInteraction), nameof(ClientInteraction.DeselectUnit))]
    private static void RestoreHints(ClientInteraction __instance)
    {
        var units = MapRenderer.Current?.RenderedUnits;
        if (units == null || __instance.selectedUnit != null) return;
        foreach (var unit in units)
            if (unit != null && Operators.Identify(unit.UnitState) != Skill.None)
                ReadyHint(unit);
    }

    // An advisor heart at the same coordinates would steal clicks from the hint.
    [HarmonyPostfix, HarmonyPatch(typeof(AdvisorManager), nameof(AdvisorManager.CanShowSuggestionForCommand))]
    private static void Suggestion(AdvisorManager __instance, CommandBase command, ref bool __result)
    {
        if (!__result || command == null) return;
        var unit = MapRenderer.Current?.GetTileInstance(__instance.GetCoordinates(command))?.unit;
        if (unit != null && IsSkillHint(unit)) __result = false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Unit), nameof(Unit.OnOverheadHintBubbleClicked))]
    private static bool HintClicked(Unit __instance, CommandBase command)
    {
        var u = __instance.UnitState;
        var skill = Operators.Identify(u);
        if (skill == Skill.None || command?.TryCast<BoostCommand>() == null) return true;
        var state = GameManager.GameState;
        if (state != null && GameManager.IsPlayerLocal(u.owner) && Operators.CanCast(state, u, skill))
        {
            GameManager.Client.SendCommand(command);
            LevelManager.GetClientInteraction()?.ClearSelection();
        }
        return false;
    }

    // A moving Sora changes the HP of allies that have no move reaction of
    // their own. Only redraw changed, visible units after animations finish.
    private static readonly HashSet<uint> AuraChanges = new();

    internal static void AuraChanged(GameState state, UnitState unit)
    {
        if (GameManager.GameState?.Pointer == state.Pointer) AuraChanges.Add(unit.id);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(EndCommandReaction), nameof(EndCommandReaction.Execute))]
    private static void RefreshAfterCommand(EndCommandReaction __instance)
    {
        var state = GameManager.GameState;
        var renderer = MapRenderer.Current;
        if (state == null || renderer == null) return;
        foreach (var id in AuraChanges)
        {
            var unit = renderer.GetUnitInstance(id);
            if (unit?.UnitState != null) unit.statusDisplay?.SetState(unit.UnitState);
        }
        AuraChanges.Clear();

        // Our Boost commands don't play the stock spent-unit animation.
        if (__instance.action.commandType != CommandType.Boost) return;
        int index = state.CurrentCommand - 1;
        if (index < 0 || index >= state.CommandStack.Count) return;
        var command = state.CommandStack[index].TryCast<BoostCommand>();
        if (command == null) return;
        var caster = state.Map.GetTile(command.Coordinates)?.unit;
        var skill = Operators.Identify(caster);
        if (skill == Skill.None || caster!.owner != command.PlayerId) return;
        renderer.GetTileInstance(caster.coordinates)?.RenderUnit();
        if (skill != Skill.Guard) return;
        foreach (var tile in state.Map.GetArea(caster.coordinates, 1, true, false))
            if (tile.unit?.owner == caster.owner)
                renderer.GetTileInstance(tile.coordinates)?.RenderUnit();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(InteractionBar), nameof(InteractionBar.AddUnitActionButtons))]
    private static void Show(InteractionBar __instance, Il2CppSystem.Collections.Generic.List<CommandBase> availableActions)
    {
        var state = GameManager.GameState;
        var u = __instance.tile?.unitState;
        var skill = Operators.Identify(u);
        if (state == null || skill == Skill.None || u!.owner != state.CurrentPlayer ||
            !GameManager.IsPlayerLocal(u.owner)) return;

        if (skill == Skill.Overload) ShowBreakIce(__instance, state, u, availableActions);

        var label = Localization.Get(Key(skill));
        int turns = Operators.Remaining(u, state, skill);
        if (skill == Skill.Overload && Effects.Overloaded(u))
            label = Localization.Get("pl.overload.active");
        else if (turns > 0) label += $" ({turns})";
        var button = __instance.CreateRoundBottomBarButton(label, true);
        button.SetText(label);
        button.SetSprite(Icon(skill), false);

        button.buttonActive = Operators.CanCast(state, u, skill);
        if (!button.buttonActive) return;
        uint id = u.id;
        var at = u.coordinates;
        button.OnClickedSignal.Add(DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(() =>
        {
            var current = GameManager.GameState;
            var selected = current?.Map.GetTile(at)?.unit;
            if (selected == null || selected.id != id || !Operators.CanCast(current!, selected, skill)) return;
            GameManager.Client.SendCommand(new BoostCommand(selected.owner, at));
            LevelManager.GetClientInteraction()?.ClearSelection();
        }));
    }

    // The default menu only looks next to the unit even when the command is
    // valid at a longer range. Keep any native entry and never duplicate it.
    private static void ShowBreakIce(InteractionBar bar, GameState state, UnitState u,
        Il2CppSystem.Collections.Generic.List<CommandBase> actions)
    {
        foreach (var action in actions)
            if (action.GetCommandType() == CommandType.BreakIce) return;
        var at = u.coordinates;
        var command = new BreakIceCommand(u.owner, at);
        if (!command.IsValid(state, out _)) return;
        uint id = u.id;
        var label = Localization.Get("pl.breakice");
        var button = bar.CreateRoundBottomBarButton(label, true);
        button.SetText(label);
        button.SetSprite("UI_breakice", false);
        button.buttonActive = true;
        button.OnClickedSignal.Add(DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(() =>
        {
            var now = GameManager.GameState;
            if (now?.Map.GetTile(at)?.unit?.id != id || !command.IsValid(now, out _)) return;
            GameManager.Client.SendCommand(command);
            LevelManager.GetClientInteraction()?.ClearSelection();
        }));
    }

    // The detail popup reads the base defence from UnitData, bypassing GetDefence.
    [HarmonyPrefix, HarmonyPatch(typeof(UnitPopup), nameof(UnitPopup.AddStatsRow),
        new[] { typeof(string), typeof(string) })]
    private static void ShowDefence(UnitPopup __instance, string name, ref string value)
    {
        if (name != "world.unit.defence" || __instance.unit == null) return;
        var u = __instance.unit.UnitState;
        int bonus = Effects.GuardBonus(u);
        if (bonus == 0) return;
        // The flat bonus is applied after any terrain or fortification multiplier.
        float total = u.GetDefence(GameManager.GameState) / 100f;
        value = __instance.defenceBonus == 1f
            ? total.ToString("0.##")
            : $"{value} + {bonus / 100f:0.##} = {total:0.##}";
    }

    // The popup receives the shared hull's abilities. Add Dash to a display copy only.
    [HarmonyPrefix, HarmonyPatch(typeof(UnitPopup), nameof(UnitPopup.AddAbilityButtons))]
    private static void ShowEmperorDash(UnitPopup __instance,
        ref Il2CppSystem.Collections.Generic.List<UnitAbility.Type> abilities)
    {
        if (__instance.unit == null || !Operators.IsEmperorShip(__instance.unit.UnitState) ||
            abilities == null || abilities.Contains(UnitAbility.Type.Dash)) return;
        var display = new Il2CppSystem.Collections.Generic.List<UnitAbility.Type>();
        foreach (var ability in abilities) display.Add(ability);
        display.Add(UnitAbility.Type.Dash);
        abilities = display;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(InteractionBar), nameof(InteractionBar.GetUnitTip))]
    private static void Tip(Unit unit, ref string __result)
    {
        if (Operators.IsEmperorShip(unit?.UnitState))
        {
            __result = Localization.Get("pl.emperor.tip");
            return;
        }
        if (Croissant.Remaining(GameManager.GameState, unit?.UnitState) is int turns)
        {
            __result = turns == 0 ? Localization.Get("pl.shield.ready")
                : Localization.Get("pl.shield.charging").Replace("{turns}", turns.ToString());
            return;
        }
        if (Sora.IsSora(unit?.UnitState))
        {
            __result = Localization.Get("pl.encore.tip");
            return;
        }
        if (Lappland.IsLappland(unit?.UnitState))
        {
            __result = Localization.Get("pl.lappland.tip");
            return;
        }
        var skill = Operators.Identify(unit?.UnitState);
        if (skill != Skill.None)
            __result = Localization.Get(Key(skill) + ".tip");
    }
}
