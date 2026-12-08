using ScoreSaber.Features.Live.Compete.Domain;
using BeatSaberMarkupLanguage.Attributes;
using System;

namespace ScoreSaber.Features.Live.Compete.UI.Cells {
    internal class CompetePlayerCell : CompeteListRowCell {
        private const string DefaultAvatar = "ScoreSaber.Resources.user.png";

        private CompetePlayer _player;
        private readonly Action<string> _profileClicked;
        private string _key;

        [UIValue("avatar-url")]
        private string avatarUrl => string.IsNullOrEmpty(_player.AvatarUrl) ? DefaultAvatar : _player.AvatarUrl;

        internal CompetePlayerCell(CompetePlayer player, Action<string> profileClicked)
            : base(
                player.IsLocalPlayer ? $"{player.DisplayName} (you)" : player.DisplayName,
                player.Rank,
                player.Status) {

            _player = player;
            _profileClicked = profileClicked;
            _key = PlayerKey(player);
        }

        internal bool Matches(CompetePlayer player) {
            return _key == PlayerKey(player);
        }

        internal void Update(CompetePlayer player) {
            string previousAvatarUrl = avatarUrl;
            _player = player;
            _key = PlayerKey(player);
            rowTitle = player.IsLocalPlayer ? $"{player.DisplayName} (you)" : player.DisplayName;
            rowDetail = player.Rank;
            rowStatus = player.Status;

            if (avatarUrl != previousAvatarUrl) {
                NotifyPropertyChanged(nameof(avatarUrl));
            }
        }

        [UIAction("profile-clicked")]
        private void ProfileClicked() {
            if (string.IsNullOrEmpty(_player.PlayerId) || _player.IsBot) {
                return;
            }

            _profileClicked?.Invoke(_player.PlayerId);
        }

        private static string PlayerKey(CompetePlayer player) {
            if (!string.IsNullOrEmpty(player.PlayerId)) {
                return player.PlayerId;
            }

            return $"{player.TeamId}:{player.Name}:{player.IsBot}";
        }
    }
}
