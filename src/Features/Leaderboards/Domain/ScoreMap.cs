using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.LocalPlays.Domain;
using ScoreSaber.Features.Replays;
using System;

namespace ScoreSaber.Features.Leaderboards.Domain {
    internal class ScoreMap {

        internal LeaderboardScore Score { get; private set; }
        internal LeaderboardInfoMap Parent { get; set; }
        internal bool HasLocalReplay { get; set; }
        internal double Accuracy { get; set; }
        internal GameplayModifiers GameplayModifiers { get; set; }
        internal string ModifierText { get; private set; }
        internal LocalPlayRecord LocalRecord { get; set; }
        internal bool IsPlayerPlayHistory { get; set; }

        internal ScoreMap(
            LeaderboardScore score,
            LeaderboardInfoMap leaderboardInfo,
            int maxMultipliedScore,
            ReplayStorageService replayStorageService,
            double? accuracyOverridePercent = null,
            LocalPlayRecord localRecord = null,
            bool isPlayerPlayHistory = false,
            bool hasLocalPlayReplay = false) {
            Score = score;
            LocalRecord = localRecord;
            IsPlayerPlayHistory = isPlayerPlayHistory;
            ModifierText = string.Join(",", score.Mods);

            GameplayModifiersMap replayMods = new GameplayModifiersMap();
            if (score.Mods.Count > 0) {
                replayMods = ScoreSaberGameplayModifiers.FromCodes(score.Mods.ToArray(), false);
            }

            double maxScore = maxMultipliedScore * replayMods.TotalMultiplier;

            Parent = leaderboardInfo;
            HasLocalReplay = hasLocalPlayReplay
                || (!isPlayerPlayHistory && replayStorageService.LocalReplayExists(leaderboardInfo.BeatmapLevel, leaderboardInfo.BeatmapKey, this))
                || (isPlayerPlayHistory && score.PersonalBest && replayStorageService.LocalReplayExists(leaderboardInfo.BeatmapLevel, leaderboardInfo.BeatmapKey, this));
            Score.Weight = Math.Round(score.Weight * 100, 2);
            Score.PP = Math.Round(score.PP, 2);
            Accuracy = accuracyOverridePercent.HasValue
                ? Math.Round(accuracyOverridePercent.Value, 2)
                : (maxScore > 0d ? Math.Round((score.ModifiedScore / maxScore) * 100, 2) : Math.Round(score.Accuracy * 100, 2));
            GameplayModifiers = replayMods.GameplayModifiers;
            if (HasLocalReplay) {
                Score.HasReplay = true;
            }
        }
    }
}
