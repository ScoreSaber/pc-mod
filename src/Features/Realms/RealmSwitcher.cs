using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Tags;
using HMUI;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.UI;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace ScoreSaber.Features.Realms {
    internal sealed class RealmSwitcher : MonoBehaviour {
        [UIComponent("modal")]
        private readonly ModalView _modal = null;

        internal void Hide(bool animated = false) => _modal?.Hide(animated);

        [UIAction("open")]
        private void Open() => UIElements.ShowModal(_modal);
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
