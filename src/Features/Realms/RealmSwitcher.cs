using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.Tags;
using HMUI;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Core.Presentation.BSML;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Players.Services;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace ScoreSaber.Features.Realms {
    internal sealed class RealmSwitcher : MonoBehaviour {
        [UIComponent("modal")]
        private readonly ModalView _modal = null;
        [UIComponent("trigger")]
        private readonly ClickableImage _trigger = null;
        [UIComponent("main")]
        private readonly ScoreSaberButton _main = null;
        [UIComponent("ppv3")]
        private readonly ScoreSaberButton _ppv3 = null;

        private RealmSelection _realms;
        private GameSessionService _sessions;

        [Inject]
        private void Construct(RealmSelection realms, GameSessionService sessions) {
            _realms = realms;
            _sessions = sessions;
            _realms.Changed += Render;
            _realms.AccessChanged += Render;
            Render();
        }

        private void OnDestroy() {
            if (_realms != null) {
                _realms.Changed -= Render;
                _realms.AccessChanged -= Render;
            }
        }

        private void Render() {
            bool ppv3 = _realms.IsPPv3;
            bool unlocked = _realms.CanViewPPv3;
            _trigger.DefaultColor = ppv3 ? LeaderboardStyle.PP : LeaderboardStyle.Muted;
            _main.Icon.gameObject.SetActive(!ppv3);
            _ppv3.Icon.gameObject.SetActive(ppv3);
            _main.Background.DefaultColor = ppv3 ? LeaderboardStyle.Control : LeaderboardStyle.Primary;
            _ppv3.Background.DefaultColor = ppv3 ? LeaderboardStyle.Primary : LeaderboardStyle.Control;
            _ppv3.Background.raycastTarget = unlocked;
            _ppv3.Label.color = unlocked ? LeaderboardStyle.Foreground : LeaderboardStyle.Muted;
            _ppv3.Label.text = unlocked ? "PPv3" : "PPv3  <size=75%>·  Locked</size>";
        }

        internal void Hide(bool animated = false) => UIElements.HideModal(_modal, animated);

        [UIAction("open")]
        private void Open() {
            UIElements.ShowModal(_modal);
            _sessions.RefreshRealms();
        }

        [UIAction("select-main")]
        private void SelectMain() {
            Hide(true);
            _realms.Select(false);
        }

        [UIAction("select-ppv3")]
        private void SelectPPv3() {
            Hide(true);
            _realms.Select(true);
        }
    }

    internal sealed class RealmSwitcherTag : BSMLTag {
        private const string Resource = "ScoreSaber.Features.Realms.RealmSwitcher.bsml";
        private const float TriggerSize = 3.4f;

        public override string[] Aliases => new[] { "ss-realm-switcher" };

        public override GameObject CreateObject(Transform parent) {
            var gameObject = new GameObject("ScoreSaberRealmSwitcher", typeof(RectTransform)) { layer = 5 };
            gameObject.transform.SetParent(parent, false);
            LayoutElement layout = gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = TriggerSize;
            layout.preferredHeight = TriggerSize;
            BSMLHotReload.ParseResource(Assembly.GetExecutingAssembly(), Resource, gameObject, gameObject.AddComponent<RealmSwitcher>());
            return gameObject;
        }
    }
}
