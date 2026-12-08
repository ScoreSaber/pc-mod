using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Replays.Format;
using ScoreSaber.Features.Replays.Playback;
using System;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.Replays.UI {
    internal sealed class ReplayStatsReporter : IInitializable, IDisposable {
        private readonly PosePlayer _posePlayer;
        private readonly SaberManager _saberManager;
        private readonly ReplayTimeSyncController _timeSync;

        public ReplayStatsReporter(PosePlayer posePlayer, SaberManager saberManager, ReplayTimeSyncController timeSync) {
            _posePlayer = posePlayer;
            _saberManager = saberManager;
            _timeSync = timeSync;
        }

        internal int Fps { get; private set; }
        internal Color FpsColor => Fps >= 85 ? LeaderboardStyle.Positive : Fps >= 55 ? LeaderboardStyle.Primary : LeaderboardStyle.Negative;
        internal float LeftSaberSpeed { get; private set; }
        internal float RightSaberSpeed { get; private set; }

        public void Initialize() => _posePlayer.DidUpdatePose += PosePlayer_DidUpdatePose;

        public void Dispose() => _posePlayer.DidUpdatePose -= PosePlayer_DidUpdatePose;

        private void PosePlayer_DidUpdatePose(VRPoseGroup pose) {
            float speedRatio = _timeSync.SpeedRatio > 0f ? 1f / _timeSync.SpeedRatio : 1f;
            Fps = pose.FPS;
            LeftSaberSpeed = Displayed(_saberManager.leftSaber.GetMovementDataForLogic().bladeSpeed * speedRatio);
            RightSaberSpeed = Displayed(_saberManager.rightSaber.GetMovementDataForLogic().bladeSpeed * speedRatio);
        }

        private static float Displayed(float speed) => (float)Math.Round(speed * 10f, MidpointRounding.AwayFromZero) / 10f;
    }
}
