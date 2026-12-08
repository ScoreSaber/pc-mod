using ScoreSaber.Features.Players.Domain;
using ScoreSaber.Features.Replays.Format;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ScoreSaber.Features.Replays {
    internal enum ReplayPlayback {
        None,
        Legacy,
        Modern
    }

    internal class ReplayState {
        internal BeatmapLevel CurrentBeatmapLevel;
        internal BeatmapKey CurrentBeatmapKey;
        internal GameplayModifiers CurrentModifiers;
        internal string CurrentPlayerName;
        internal Task<PlayerProfile> CurrentPlayerProfile;
        internal List<Z.Keyframe> LoadedLegacyKeyframes;
        internal ReplayFile LoadedReplayFile;

        internal ReplayPlayback Playback { get; private set; }

        internal bool IsPlaybackEnabled => Playback != ReplayPlayback.None;

        internal void Reset() {
            CurrentBeatmapLevel = null;
            CurrentBeatmapKey = default;
            CurrentModifiers = null;
            CurrentPlayerName = null;
            CurrentPlayerProfile = null;
            Playback = ReplayPlayback.None;
            LoadedLegacyKeyframes = null;
            LoadedReplayFile = null;
        }

        internal void BeginReplay(BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, GameplayModifiers modifiers, string playerName, Task<PlayerProfile> playerProfile) {
            CurrentBeatmapLevel = beatmapLevel;
            CurrentBeatmapKey = beatmapKey;
            CurrentModifiers = modifiers;
            CurrentPlayerName = playerName;
            CurrentPlayerProfile = playerProfile;
        }

        internal void LoadLegacyReplay(List<Z.Keyframe> keyframes) {
            LoadedLegacyKeyframes = keyframes;
            LoadedReplayFile = null;
            Playback = ReplayPlayback.Legacy;
        }

        internal void LoadReplay(ReplayFile replay) {
            LoadedReplayFile = replay;
            LoadedLegacyKeyframes = null;
            Playback = ReplayPlayback.Modern;
        }
    }
}
