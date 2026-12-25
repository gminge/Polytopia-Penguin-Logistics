using HarmonyLib;
using Polytopia.Data;
using PolytopiaBackendBase.Common;
using UnityEngine;
using UnityEngine.UI;

namespace PenguinLogistics;

internal static class TribeMenu
{
    private const float ListPortraitScale = 0.65f;
    private const float DetailPortraitScale = 0.70f;
    private const float ScorePortraitScale = 0.80f;

    internal static bool Penguin(TribeType tribe) =>
        (int)tribe >= 1000 && EnumCache<TribeType>.GetName(tribe) == "pllogistics";

    private static SkinType Night => EnumCache<SkinType>.GetType("plnight");

    // The HUD sizes faces by height, so the Emperor's wide brim and beak
    // extend past the round button. Fit the sprite to its own icon slot.
    [HarmonyPostfix, HarmonyPatch(typeof(HudButtonBar), nameof(HudButtonBar.RefreshStatsButton))]
    private static void StatsButton(HudButtonBar __instance)
    {
        var button = __instance.statsButton;
        if (button != null) FitPortrait(button.icon, button.iconContainer, 1f);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(StatsRowView), nameof(StatsRowView.RunLayoutInternal))]
    private static void ScorePortrait(StatsRowView __instance)
    {
        var icon = __instance.iconContainerPlayerInfoIcon;
        if (icon != null) FitPortrait(icon.HeadImage, icon.rectTransform, ScorePortraitScale);
    }

    // Always use the sprite and frame dimensions, never the previous layout.
    private static void FitPortrait(Image image, RectTransform frame, float fraction)
    {
        if (image == null || frame == null || image.sprite?.name != "head_pllogistics") return;
        var size = image.sprite.rect.size;
        var slot = frame.rect.size;
        float scale = fraction * Mathf.Min(slot.x / size.x, slot.y / size.y);
        if (scale <= 0) return;
        image.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x * scale);
        image.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y * scale);
    }

    // UI2 fills the button pool during layout. Set the icon's absolute scale so
    // reopening the picker or resizing the window cannot shrink it repeatedly.
    [HarmonyPostfix, HarmonyPatch(typeof(TribePickerScreen_UI2), nameof(TribePickerScreen_UI2.RunLayout))]
    private static void ListPortrait(TribePickerScreen_UI2 __instance)
    {
        const float pickerIconScale = 5f; // Native scale in 2.18.3
        var buttons = __instance.tribeButtons;
        if (buttons == null || !buttons.TryGetValue(EnumCache<TribeType>.GetType("pllogistics"), out var button))
            return;
        button.icon.rectTransform.localScale = Vector3.one * (pickerIconScale * ListPortraitScale);
    }

    private static void SetPortrait(UIRoundButton button)
    {
        var icon = GameManager.GetSpriteAtlasManager().GetSprite("head_pllogistics", "Heads");
        if (icon == null) return;
        button.SetFaceIcon(icon);
        button.icon.transform.localScale = Vector3.one * DetailPortraitScale;
    }

    // Linux 2.18.3 can fail to resolve the stock Default skin in the pick dialog.
    // Use our named skin for this tribe there, leaving other tribes and the store alone.
    [HarmonyPostfix, HarmonyPatch(typeof(GameSettings), nameof(GameSettings.GetSelectedSkin))]
    private static void SelectedSkin(TribeType tribeType, ref SkinType __result)
    {
        if (OperatingSystem.IsLinux() && Penguin(tribeType) && __result is SkinType.Default or SkinType.None)
            __result = Night;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(TribeSelectorScreen), nameof(TribeSelectorScreen.SetPopupButtons))]
    private static void Pick(TribeSelectorScreen __instance, TribeData tribeData, ref SkinType skinType)
    {
        if (OperatingSystem.IsLinux() && tribeData != null && Penguin(tribeData.type))
            __instance.selectedSkin = skinType = Night;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(SelectTribePopup), nameof(SelectTribePopup.SetTribeSkins))]
    private static bool ShowSkins(SelectTribePopup __instance)
    {
        if (!OperatingSystem.IsLinux() || __instance.tribeData == null || !Penguin(__instance.tribeData.type))
            return true;
        __instance.SkinType = Night;
        var row = __instance.skinButtonsParent;
        for (int i = 1; i < row.childCount; i++)
            row.GetChild(i).gameObject.SetActive(false);
        var badge = row.GetComponentInChildren<UIRoundButton>(true);
        if (badge != null)
        {
            badge.ShowLabel = false;
            badge.BlockButton = true;
            badge.SetText("");
            SetPortrait(badge);
        }
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(SelectTribePopup), nameof(SelectTribePopup.SetTribeSkins))]
    private static void SkinIcons(SelectTribePopup __instance)
    {
        if (OperatingSystem.IsLinux() || __instance.tribeData == null || !Penguin(__instance.tribeData.type)) return;
        foreach (var item in __instance.skinButtons)
            SetPortrait(item.RoundButton);
    }
}
