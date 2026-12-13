// In-game settings: two rows added to Options > Video > Advanced Settings, cloned from the game's own "Noise" row so
// they look and navigate like native options. Changes apply immediately and are saved to the BepInEx config.
using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using TeamCherry.Localization;
using UnityEngine;
using UnityEngine.UI;

namespace Silksong4x3
{
    internal static class MenuOptions
    {
        private const string FillRowName = "Silksong4x3_ScreenFill";
        private const string BoundsRowName = "Silksong4x3_CameraRoomLock";

        // Screen Fill: Off = the game's own limit (bars below 16:10).
        private static readonly string[] FillLabels = { "Off", "4:3", "5:4" };
        private static readonly float[] FillValues = { 1.6f, 4f / 3f, 1.25f };

        private static readonly string[] OnOff = { "Off", "On" };

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(UIManager), "Start"),
                postfix: new HarmonyMethod(typeof(MenuOptions), nameof(UIManagerStartPostfix)));
        }

        private static void UIManagerStartPostfix(UIManager __instance)
        {
            try
            {
                AddRows(__instance.advancedVideoMenuScreen);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"could not add the in-game options (edit the config file instead): {e}");
            }
        }

        private static void AddRows(MenuScreen screen)
        {
            if (screen == null) throw new Exception("no Advanced Settings menu");
            var template = screen.GetComponentsInChildren<MenuOptionHorizontal>(true)
                .FirstOrDefault(o => o.menuSetting != null && o.menuSetting.settingType == MenuSetting.MenuSettingType.Noise);
            if (template == null) throw new Exception("Noise option not found in Advanced Settings");
            var templateRow = template.transform.parent;
            if (templateRow.parent.Find(FillRowName) != null) return; // already added to this menu

            var fill = AddRow(screen, templateRow, FillRowName, "Screen Fill:",
                "Shows more of the level on narrow screens instead of black bars.",
                FillLabels, NearestFillIndex(Plugin.MinAspect.Value),
                i => { Plugin.MinAspect.Value = FillValues[i]; Plugin.ApplyAspect(); },
                insertAfter: template);
            AddRow(screen, templateRow, BoundsRowName, "Camera Room Lock:",
                "Keeps the taller view inside each room's top and bottom.",
                OnOff, Plugin.CameraBounds.Value ? 1 : 0,
                i => { Plugin.CameraBounds.Value = i == 1; Plugin.ApplyBounds(); },
                insertAfter: fill);
            Plugin.Log.LogInfo("added Screen Fill and Camera Room Lock to Options > Video > Advanced Settings");
        }

        private static int NearestFillIndex(float aspect)
        {
            int best = 0;
            for (int i = 1; i < FillValues.Length; i++)
                if (Mathf.Abs(FillValues[i] - aspect) < Mathf.Abs(FillValues[best] - aspect)) best = i;
            return best;
        }

        private static MenuOptionHorizontal AddRow(MenuScreen screen, Transform templateRow, string name, string label,
            string description, string[] options, int selected, Action<int> apply, MenuOptionHorizontal insertAfter)
        {
            var row = UnityEngine.Object.Instantiate(templateRow.gameObject, templateRow.parent, false);
            row.name = name;
            row.transform.SetSiblingIndex(insertAfter.transform.parent.GetSiblingIndex() + 1);

            var option = row.GetComponentInChildren<MenuOptionHorizontal>(true);
            // Drop the game setting the clone still drives (Noise) and the localisation that would overwrite our text.
            var setting = option.GetComponent<MenuSetting>();
            option.menuSetting = null;
            if (setting != null) UnityEngine.Object.DestroyImmediate(setting);
            foreach (var loc in row.GetComponentsInChildren<AutoLocalizeTextUI>(true))
                UnityEngine.Object.DestroyImmediate(loc);

            foreach (var text in option.GetComponentsInChildren<Text>(true))
            {
                if (text.name == "Label") text.text = label;
                else if (text.name == "Description") text.text = description;
            }

            option.localizeText = false;
            option.applySettingOn = MenuOptionHorizontal.ApplyOnType.Scroll;
            option.SetOptionList(options);
            option.selectedOptionIndex = Mathf.Clamp(selected, 0, options.Length - 1);
            option.name = name + "Option";

            var watcher = option.gameObject.AddComponent<OptionWatcher>();
            watcher.Init(option, apply);

            AddToNavigation(screen, insertAfter, option);
            return option;
        }

        // MenuButtonList builds up/down navigation from its private `entries`; add ours right after `after`.
        private static void AddToNavigation(MenuScreen screen, Selectable after, Selectable added)
        {
            var list = screen.GetComponent<MenuButtonList>();
            if (list == null) throw new Exception("Advanced Settings has no MenuButtonList");
            var entriesField = AccessTools.Field(typeof(MenuButtonList), "entries");
            var entryType = AccessTools.Inner(typeof(MenuButtonList), "Entry");
            var selectableField = AccessTools.Field(entryType, "selectable");

            var old = (Array)entriesField.GetValue(list);
            int at = old.Length;
            for (int i = 0; i < old.Length; i++)
                if ((Selectable)selectableField.GetValue(old.GetValue(i)) == after) { at = i + 1; break; }

            var entry = Activator.CreateInstance(entryType, true);
            selectableField.SetValue(entry, added);
            var entries = Array.CreateInstance(entryType, old.Length + 1);
            Array.Copy(old, 0, entries, 0, at);
            entries.SetValue(entry, at);
            Array.Copy(old, at, entries, at + 1, old.Length - at);
            entriesField.SetValue(list, entries);
            // The menu's MenuButtonList normally starts later and builds navigation itself; if it already ran, rebuild.
            if (list.isActiveAndEnabled) list.SetupActive();
        }
    }

    // MenuOptionHorizontal applies changes through a MenuSetting; ours have none, so watch the selected index.
    internal class OptionWatcher : MonoBehaviour
    {
        private MenuOptionHorizontal option;
        private Action<int> apply;
        private int applied;

        public void Init(MenuOptionHorizontal option, Action<int> apply)
        {
            this.option = option;
            this.apply = apply;
            applied = option.selectedOptionIndex;
        }

        private void Update()
        {
            if (option == null || option.selectedOptionIndex == applied) return;
            applied = option.selectedOptionIndex;
            try { apply(applied); }
            catch (Exception e) { Plugin.Log.LogError($"applying {option.name}: {e}"); }
        }
    }
}
