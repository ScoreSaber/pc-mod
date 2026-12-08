using HMUI;
using ScoreSaber.Features.Leaderboards.Domain;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using ControllerRule = (string Match, string Left, string Right);

namespace ScoreSaber.Features.Leaderboards.UI {
    internal sealed class LeaderboardDeviceIconService : IDisposable {
        private const string ResourcePrefix = "ScoreSaber.Resources.devices.";

        private static readonly string[] WindowsMixedRealityNames = {
            "Windows MR", "WMR", "Acer", "ASUS", "Dell", "Fujitsu", "HP", "Huawei", "Lenovo", "Medion", "Odyssey", "Samsung"
        };

        private static readonly (string Match, string Icon)[] HeadsetRules = new[] {
            ("Rift CV1", "headset_oculus_rift_cv1"),
            ("Rift DK1", "headset_oculus_dk1"),
            ("Rift DK2", "headset_oculus_dk2"),
            ("Rift S", "headset_oculus_rift_rifts"),
            ("Quest", "headset_oculus_rift_quest"),
            ("Valve Index", "headset_valve_index"),
            ("Steam Frame", "headset_steam_frame"),
            ("Vive Cosmos", "headset_vive_cosmos"),
            ("Vive XR Elite", "headset_vive_cosmos"),
            ("Vive Focus", "headset_vive_focus_vision"),
            ("Vive Pro", "headset_htc_vive_pro"),
            ("Vive", "headset_htc_vive"),
            ("Varjo VR-3", "headset_varjo_vr3"),
            ("Varjo XR-3", "headset_varjo_xr3"),
            ("Varjo XR-4", "headset_varjo_xr4"),
            ("Varjo", "headset_varjo_aero"),
            ("PICO 4", "headset_pico_4"),
            ("Pico", "headset_pico_neo_3"),
            ("Pimax", "headset_pimax"),
            ("DPVR", "headset_dpvr_e4"),
            ("PSVR2", "headset_psvr2"),
            ("Bigscreen", "headset_bigscreen_beyond")
        }.Concat(WindowsMixedRealityNames.Select(name => (name, "headset_windows_mr"))).ToArray();

        private static readonly ControllerRule[] ControllerRules = new[] {
            Sided("Quest 1 Touch", "controller_oculus_rift_s"),
            Sided("Quest 2 Touch", "controller_oculus_touch_2"),
            Sided("Quest", "controller_oculus_touch_3"),
            Sided("Rift S", "controller_oculus_rift_s"),
            Sided("Rift", "controller_oculus_touch_cv1"),
            Single("Oculus Remote", "controller_oculus_touch_cv1_left"),
            Sided("Touch", "controller_oculus_touch_3"),
            Sided("Index", "controller_valve_index_knuckles"),
            Sided("Knuckles", "controller_valve_index_knuckles"),
            Sided("Steam Frame", "controller_steam_frame"),
            Sided("Vive Cosmos", "controller_vive_cosmos"),
            Single("Tundra Tracker", "tracker_tundra_tracker"),
            Single("Tracker", "tracker_vive_tracker"),
            Single("Vive", "controller_htc_vive_wand"),
            Sided("Varjo", "controller_varjo"),
            Sided("Pico", "controller_pico_neo_3"),
            Single("Pimax", "controller_pimax"),
            Sided("E4 Controller", "controller_dpvr_e4"),
            Sided("PSVR2", "controller_psvr2_sense"),
            Sided("ContactGlove", "controller_contactglove_2"),
            Sided("etee", "controller_etee"),
            Single("NOLO", "controller_nolo")
        }.Concat(WindowsMixedRealityNames.Select(name => Sided(name, "controller_windows_mr"))).ToArray();

        private static readonly (string Headset, string Controller)[] HeadsetControllerOverrides = {
            ("PSVR2", "PSVR2 Sense"),
            ("Steam Frame", "Steam Frame")
        };

        private static readonly ControllerRule[] TouchRulesByHeadset = {
            Sided("Rift CV1", "controller_oculus_touch_cv1"),
            Sided("Rift DK2", "controller_oculus_touch_cv1"),
            Sided("Rift S", "controller_oculus_rift_s"),
            Sided("Quest 1", "controller_oculus_rift_s"),
            Sided("Quest 2", "controller_oculus_touch_2")
        };

        private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();

        internal void ShowDevices(ImageView headsetImage, ImageView leftControllerImage, ImageView rightControllerImage, LeaderboardScore score, bool visible = true) {
            string headset = visible ? score.HeadsetName : null;
            ShowHeadset(headsetImage, headset);
            ShowController(leftControllerImage, visible ? score.Device.ControllerLeft : null, headset, true);
            ShowController(rightControllerImage, visible ? score.Device.ControllerRight : null, headset, false);
        }

        internal static float MeasureRow(ImageView headsetImage, ImageView leftControllerImage, ImageView rightControllerImage, float spacing) {
            float width = 0f;
            int count = 0;
            AddWidth(headsetImage, ref width, ref count);
            AddWidth(leftControllerImage, ref width, ref count);
            AddWidth(rightControllerImage, ref width, ref count);
            return count > 0 ? width + spacing * (count - 1) : 0f;
        }

        internal static void LayOutRow(ImageView headsetImage, ImageView leftControllerImage, ImageView rightControllerImage, float leftX, float y, float spacing) {
            float x = leftX;
            Place(headsetImage, ref x, y, spacing);
            Place(leftControllerImage, ref x, y, spacing);
            Place(rightControllerImage, ref x, y, spacing);
        }

        internal void ShowHeadset(ImageView image, string headset) {
            string icon = string.IsNullOrEmpty(headset)
                ? null
                : HeadsetRules.FirstOrDefault(rule => Contains(headset, rule.Match)).Icon ?? "headset_generic";
            Show(image, icon, headset);
        }

        internal void ShowController(ImageView image, string controller, string headset, bool left) {
            string resolved = ResolveControllerName(controller, headset);
            ControllerRule rule = ControllerRuleFor(resolved, headset);
            Show(image, left ? rule.Left : rule.Right, resolved);
        }

        private void Show(ImageView image, string icon, string name) {
            bool visible = icon != null;
            image.sprite = visible ? Load(icon) : null;
            image.gameObject.SetActive(visible);
            image.GetComponent<HoverHint>().text = name ?? string.Empty;
        }

        private static void AddWidth(ImageView image, ref float width, ref int count) {
            if (image.gameObject.activeSelf) {
                width += image.rectTransform.sizeDelta.x;
                count++;
            }
        }

        private static void Place(ImageView image, ref float x, float y, float spacing) {
            if (!image.gameObject.activeSelf) {
                return;
            }

            float width = image.rectTransform.sizeDelta.x;
            image.rectTransform.anchoredPosition = new Vector2(x + width / 2f, y);
            x += width + spacing;
        }

        private static string ResolveControllerName(string controller, string headset) {
            if (string.IsNullOrEmpty(controller)) {
                return null;
            }

            (string Headset, string Controller) overrideRule = HeadsetControllerOverrides.FirstOrDefault(rule => Contains(headset, rule.Headset));
            return overrideRule.Controller ?? controller;
        }

        private static ControllerRule ControllerRuleFor(string controller, string headset) {
            if (string.IsNullOrEmpty(controller)) {
                return default;
            }

            ControllerRule touchRule = string.Equals(controller, "Touch", StringComparison.OrdinalIgnoreCase) ? Find(TouchRulesByHeadset, headset) : default;
            return touchRule.Match != null ? touchRule : Find(ControllerRules, controller);
        }

        private static ControllerRule Find(ControllerRule[] rules, string name) => rules.FirstOrDefault(rule => Contains(name, rule.Match));

        private static bool Contains(string value, string match) =>
            !string.IsNullOrEmpty(value) && value.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0;

        private static ControllerRule Sided(string match, string icon) => (match, icon + "_left", icon + "_right");

        private static ControllerRule Single(string match, string icon) => (match, icon, icon);

        private Sprite Load(string icon) {
            if (_sprites.TryGetValue(icon, out Sprite sprite)) {
                return sprite;
            }

            sprite = SpriteFactory.Create(EmbeddedResources.Read(Assembly.GetExecutingAssembly(), ResourcePrefix + icon + ".png"));
            sprite.name = "ScoreSaberDevice_" + icon;
            sprite.texture.wrapMode = TextureWrapMode.Clamp;
            _sprites.Add(icon, sprite);
            return sprite;
        }

        public void Dispose() {
            foreach (Sprite sprite in _sprites.Values) {
                SpriteFactory.Destroy(sprite);
            }

            _sprites.Clear();
        }
    }
}
