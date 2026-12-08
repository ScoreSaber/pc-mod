using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using ScoreSaber.Core;
using System;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.MainMenu.MainFlow.About {
    [HotReload(RelativePathToLayout = @"./AboutViewController.bsml")]
    [ViewDefinition("ScoreSaber.Features.MainMenu.MainFlow.About.AboutViewController.bsml")]
    internal sealed class AboutViewController : BSMLAutomaticViewController {
        private ScoreSaberRuntimeInfo _runtimeInfo;
        private string _scoreSaberImage = "ScoreSaber.Resources.logo-large.png";
        private string _bsmgImage = "ScoreSaber.Resources.bsmg.jpg";
        private int _scoreSaberCounter;
        private int _bsmgCounter;

        internal event Action TeamSelected;

        [Inject]
        private void Construct(ScoreSaberRuntimeInfo runtimeInfo) {
            _runtimeInfo = runtimeInfo;
        }

        [UIValue("version-text")]
        private string VersionText => _runtimeInfo != null ? $"v{_runtimeInfo.PluginSemVer}" : string.Empty;

        [UIValue("scoresaber-image")]
        private string ScoreSaberImage {
            get => _scoreSaberImage;
            set {
                _scoreSaberImage = value;
                NotifyPropertyChanged();
            }
        }

        [UIValue("bsmg-image")]
        private string BsmgImage {
            get => _bsmgImage;
            set {
                _bsmgImage = value;
                NotifyPropertyChanged();
            }
        }

        [UIAction("team-clicked")]
        private void TeamClicked() => TeamSelected?.Invoke();

        [UIAction("website-clicked")]
        private void WebsiteClicked() => Application.OpenURL(ScoreSaberEndpoints.WebsiteBaseUrl);

        [UIAction("discord-clicked")]
        private void DiscordClicked() => Application.OpenURL("https://bit.ly/350Fd7Y");

        [UIAction("twitter-clicked")]
        private void TwitterClicked() => Application.OpenURL("https://bit.ly/3b0aN9x");

        [UIAction("patreon-clicked")]
        private void PatreonClicked() => Application.OpenURL("https://bit.ly/3nXRT6S");

        [UIAction("wiki-clicked")]
        private void WikiClicked() => Application.OpenURL(ScoreSaberEndpoints.RankingSystemWikiUrl);

        [UIAction("bsmg-discord-clicked")]
        private void BsmgDiscordClicked() => Application.OpenURL("https://bit.ly/3pP8F91");

        [UIAction("bsmg-wiki-clicked")]
        private void BsmgWikiClicked() => Application.OpenURL("https://bit.ly/3rGGsme");

        [UIAction("bsmg-patreon-clicked")]
        private void BsmgPatreonClicked() => Application.OpenURL("https://bit.ly/34ZRmdb");

        [UIAction("scoresaber-image-clicked")]
        private void ScoreSaberImageClicked() {
            _scoreSaberCounter++;
            if (_scoreSaberCounter == 5) {
                ScoreSaberImage = "ScoreSaber.Resources.logo-flushed.png";
            } else if (_scoreSaberCounter == 10) {
                ScoreSaberImage = "ScoreSaber.Resources.logo-large.png";
                _scoreSaberCounter = 0;
            }
        }

        [UIAction("bsmg-image-clicked")]
        private void BsmgImageClicked() {
            _bsmgCounter++;
            if (_bsmgCounter == 5) {
                BsmgImage = "ScoreSaber.Resources.cmb.png";
            } else if (_bsmgCounter == 10) {
                BsmgImage = "ScoreSaber.Resources.cmb-blush.png";
            } else if (_bsmgCounter == 15) {
                BsmgImage = "ScoreSaber.Resources.bsmg.jpg";
                _bsmgCounter = 0;
            }
        }
    }
}
