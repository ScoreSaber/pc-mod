using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Leaderboards.Domain;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ScoreSaber.Features.Leaderboards.Services {
    internal sealed class BeatmapScoreTimeline {
        private const float EarlyCutWindowSeconds = 0.25f;

        private readonly float[] _times;
        private readonly int[] _cumulativeMaxScore;

        internal BeatmapScoreTimeline(float[] times, int[] cumulativeMaxScore) {
            _times = times;
            _cumulativeMaxScore = cumulativeMaxScore;
        }

        internal int FullMapMaxScore => _cumulativeMaxScore.Length > 0 ? _cumulativeMaxScore[_cumulativeMaxScore.Length - 1] : 0;

        internal int GetMaxScoreAtTime(float songTime, int observedRawScore = 0) {
            if (_times.Length == 0 || songTime <= 0f) {
                return 0;
            }

            int idx = UpperBound(_times, songTime);
            int maxAtTime = idx > 0 ? _cumulativeMaxScore[idx - 1] : 0;

            if (observedRawScore > maxAtTime) {
                int windowEnd = UpperBound(_times, songTime + EarlyCutWindowSeconds);
                while (idx < windowEnd && _cumulativeMaxScore[idx] < observedRawScore) {
                    idx++;
                }

                if (idx < windowEnd) {
                    maxAtTime = _cumulativeMaxScore[idx];
                } else if (windowEnd > 0) {
                    maxAtTime = _cumulativeMaxScore[windowEnd - 1];
                }
            }

            return maxAtTime;
        }

        internal static BeatmapScoreTimeline FromBeatmapData(IReadonlyBeatmapData beatmapData) {
            if (beatmapData == null) {
                return new BeatmapScoreTimeline(Array.Empty<float>(), Array.Empty<int>());
            }

            IEnumerable<NoteData> notes = beatmapData.GetBeatmapDataItems<NoteData>(0);
            IEnumerable<SliderData> sliders = beatmapData.GetBeatmapDataItems<SliderData>(0);
            var elements = new List<ScoreElement>(1024);

            foreach (NoteData note in notes) {
                if (note.scoringType == NoteData.ScoringType.Ignore || note.scoringType == NoteData.ScoringType.NoScore) {
                    continue;
                }

                ScoreModel.NoteScoreDefinition def = ScoreModel.GetNoteScoreDefinition(note.scoringType);
                if (def == null || def.maxCutScore <= 0) {
                    continue;
                }

                elements.Add(new ScoreElement(note.time, def.maxCutScore, def.executionOrder));
            }

            foreach (SliderData slider in sliders) {
                if (slider.sliderType != SliderData.Type.Burst || slider.sliceCount <= 1) {
                    continue;
                }

#if BEAT_SABER_1_29_0 || BEAT_SABER_1_37_1 || BEAT_SABER_1_38_0
                ScoreModel.NoteScoreDefinition chainDef = ScoreModel.GetNoteScoreDefinition(NoteData.ScoringType.BurstSliderElement);
#else
                ScoreModel.NoteScoreDefinition chainDef = ScoreModel.GetNoteScoreDefinition(NoteData.ScoringType.ChainLink);
#endif
                if (chainDef == null || chainDef.maxCutScore <= 0) {
                    continue;
                }

                for (int i = 1; i < slider.sliceCount; i++) {
                    float t = (float)i / (slider.sliceCount - 1);
                    float time = Mathf.LerpUnclamped(slider.time, slider.tailTime, t);
                    elements.Add(new ScoreElement(time, chainDef.maxCutScore, chainDef.executionOrder));
                }
            }

            elements.Sort();

            var times = new float[elements.Count];
            var cumulative = new int[elements.Count];
            var counter = new ScoreMultiplierCounter();
            counter.Reset();

            int total = 0;
            for (int i = 0; i < elements.Count; i++) {
                ScoreElement el = elements[i];
                counter.ProcessMultiplierEvent(ScoreMultiplierCounter.MultiplierEventType.Positive);
                total += el.MaxCutScore * counter.multiplier;
                times[i] = el.Time;
                cumulative[i] = total;
            }

            return new BeatmapScoreTimeline(times, cumulative);
        }

        private static int UpperBound(float[] values, float target) {
            int lo = 0;
            int hi = values.Length;
            while (lo < hi) {
                int mid = lo + ((hi - lo) >> 1);
                if (values[mid] <= target) {
                    lo = mid + 1;
                } else {
                    hi = mid;
                }
            }

            return lo;
        }

        private readonly struct ScoreElement : IComparable<ScoreElement> {
            internal readonly float Time;
            internal readonly int MaxCutScore;
            internal readonly int ExecutionOrder;

            internal ScoreElement(float time, int maxCutScore, int executionOrder) {
                Time = time;
                MaxCutScore = maxCutScore;
                ExecutionOrder = executionOrder;
            }

            public int CompareTo(ScoreElement other) {
                int cmp = Time.CompareTo(other.Time);
                return cmp != 0 ? cmp : ExecutionOrder.CompareTo(other.ExecutionOrder);
            }
        }
    }

    internal sealed class BeatmapScoreTimelineService {
        private const string OstHashPrefix = "ost_";

        private readonly BeatmapLevelsModel _beatmapLevelsModel;
        private readonly ConcurrentDictionary<string, BeatmapScoreTimeline> _cache = new ConcurrentDictionary<string, BeatmapScoreTimeline>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, Task<BeatmapScoreTimeline>> _inFlight = new ConcurrentDictionary<string, Task<BeatmapScoreTimeline>>(StringComparer.OrdinalIgnoreCase);

#if BEAT_SABER_1_29_0
        private readonly PlayerDataModel _playerDataModel;

        public BeatmapScoreTimelineService(BeatmapLevelsModel beatmapLevelsModel, PlayerDataModel playerDataModel) {
            _beatmapLevelsModel = beatmapLevelsModel;
            _playerDataModel = playerDataModel;
        }
#else
        private readonly BeatmapLevelLoader _beatmapLevelLoader;
        private readonly BeatmapDataLoader _beatmapDataLoader;
        private readonly BeatmapLevelsEntitlementModel _beatmapLevelsEntitlementModel;

        public BeatmapScoreTimelineService(
            BeatmapLevelsModel beatmapLevelsModel,
            BeatmapLevelLoader beatmapLevelLoader,
            BeatmapDataLoader beatmapDataLoader,
            BeatmapLevelsEntitlementModel beatmapLevelsEntitlementModel) {
            _beatmapLevelsModel = beatmapLevelsModel;
            _beatmapLevelLoader = beatmapLevelLoader;
            _beatmapDataLoader = beatmapDataLoader;
            _beatmapLevelsEntitlementModel = beatmapLevelsEntitlementModel;
        }
#endif

        internal async Task<BeatmapScoreTimeline> GetTimeline(BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, CancellationToken cancellationToken = default) {
            if (beatmapLevel == null || string.IsNullOrEmpty(beatmapKey.levelId)) {
                return null;
            }

            string cacheKey = $"level:{beatmapKey.levelId}|{(int)beatmapKey.difficulty}|{beatmapKey.CharacteristicSerializedName()}";
            if (_cache.TryGetValue(cacheKey, out BeatmapScoreTimeline cached)) {
                return cached;
            }

            Task<BeatmapScoreTimeline> loadTask = _inFlight.GetOrAdd(cacheKey, _ => LoadTimelineInternal(cacheKey, beatmapLevel, beatmapKey));
            cancellationToken.ThrowIfCancellationRequested();
            return await loadTask;
        }

        internal async Task<BeatmapScoreTimeline> GetTimeline(string songHash, BeatmapDifficulty difficulty, string characteristic, CancellationToken cancellationToken = default) {
            if (string.IsNullOrEmpty(songHash) || string.IsNullOrEmpty(characteristic)) {
                return null;
            }

            string hashKey = $"hash:{songHash}|{(int)difficulty}|{characteristic}";
            if (_cache.TryGetValue(hashKey, out BeatmapScoreTimeline cached)) {
                return cached;
            }

            (BeatmapLevel Level, BeatmapKey Key)? resolved = await ResolveMap(songHash, difficulty, characteristic, cancellationToken);
            if (resolved == null) {
                return null;
            }

            BeatmapScoreTimeline timeline = await GetTimeline(resolved.Value.Level, resolved.Value.Key, cancellationToken);
            if (timeline != null) {
                _cache[hashKey] = timeline;
            }

            return timeline;
        }

        internal async Task<double?> ComputePartialAccuracy(LeaderboardScore score, LeaderboardDetails leaderboard, CancellationToken cancellationToken = default) {
            if (!NeedsPartialAccuracy(score) || leaderboard == null) {
                return null;
            }

            BeatmapScoreTimeline timeline = await GetTimeline(leaderboard.SongHash, leaderboard.BeatmapDifficulty, leaderboard.CharacteristicName, cancellationToken);
            return ComputePartialAccuracy(score, timeline);
        }

        internal static double? ComputePartialAccuracy(LeaderboardScore score, BeatmapScoreTimeline timeline) {
            if (!NeedsPartialAccuracy(score) || timeline == null || !score.PlayOutcomeTime.HasValue) {
                return null;
            }

            float outcomeTime = (float)score.PlayOutcomeTime.Value;
            int rawScore = ResolveRawScore(score);
            int maxScoreAtOutcome = timeline.GetMaxScoreAtTime(outcomeTime, rawScore);
            if (maxScoreAtOutcome <= 0) {
                return null;
            }

            double ratio = (double)rawScore / maxScoreAtOutcome;
            return Math.Max(0d, Math.Min(1d, ratio));
        }

        internal static bool NeedsPartialAccuracy(LeaderboardScore score) =>
            score != null
            && score.PlayOutcome != ScoreSaberPlayOutcome.Clear
            && score.PlayOutcomeTime.HasValue
            && score.PlayOutcomeTime.Value > 0d;

        private static int ResolveRawScore(LeaderboardScore score) {
            if (score.UnmodifiedScore > 0) {
                return score.UnmodifiedScore;
            }

            if (score.ModifiedScore <= 0) {
                return 0;
            }

            double multiplier = score.Mods != null && score.Mods.Count > 0
                ? ScoreSaberGameplayModifiers.FromCodes(score.Mods.ToArray(), false).TotalMultiplier
                : 1d;
            return multiplier > 0d ? (int)Math.Round(score.ModifiedScore / multiplier) : score.ModifiedScore;
        }

        private async Task<BeatmapScoreTimeline> LoadTimelineInternal(string cacheKey, BeatmapLevel beatmapLevel, BeatmapKey beatmapKey) {
            try {
                IReadonlyBeatmapData beatmapData = await LoadBeatmapData(beatmapLevel, beatmapKey);
                if (beatmapData == null) {
                    return null;
                }

                BeatmapScoreTimeline timeline = await Task.Run(() => BeatmapScoreTimeline.FromBeatmapData(beatmapData));
                _cache[cacheKey] = timeline;
                return timeline;
            } catch (Exception ex) {
                Plugin.Log.Debug($"Failed to build beatmap score timeline for {beatmapKey.levelId}: {ex.Message}");
                return null;
            } finally {
                _inFlight.TryRemove(cacheKey, out _);
            }
        }

        internal async Task<(BeatmapLevel Level, BeatmapKey Key)?> ResolveMap(string songHash, BeatmapDifficulty difficulty, string characteristic, CancellationToken cancellationToken = default) {
            BeatmapLevel level = songHash.StartsWith(OstHashPrefix, StringComparison.OrdinalIgnoreCase)
                ? _beatmapLevelsModel.GetBeatmapLevel(songHash.Substring(OstHashPrefix.Length))
                : await _beatmapLevelsModel.GetLevelByHash(songHash, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (level == null) {
                return null;
            }

            BeatmapKey[] keys = level.GetBeatmapKeys()
                .Where(key => key.difficulty == difficulty && string.Equals(key.CharacteristicSerializedName(), characteristic, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            return keys.Length == 0 ? null : (level, keys[0]);
        }

#if BEAT_SABER_1_29_0
        private async Task<IReadonlyBeatmapData> LoadBeatmapData(BeatmapLevel beatmapLevel, BeatmapKey beatmapKey) {
            IDifficultyBeatmap difficultyBeatmap = beatmapKey.difficultyBeatmap;
            if (difficultyBeatmap == null) {
                return null;
            }

            return await difficultyBeatmap.GetBeatmapDataAsync(difficultyBeatmap.GetEnvironmentInfo(), _playerDataModel.playerData.playerSpecificSettings);
        }
#else
        private async Task<IReadonlyBeatmapData> LoadBeatmapData(BeatmapLevel beatmapLevel, BeatmapKey beatmapKey) {
            var beatmapLevelDataVersion = await _beatmapLevelsEntitlementModel.GetLevelDataVersionAsync(beatmapKey.levelId, CancellationToken.None);
            var beatmapLevelData = (await _beatmapLevelLoader.LoadBeatmapLevelDataAsync(beatmapLevel, beatmapLevelDataVersion, CancellationToken.None)).beatmapLevelData;
            if (beatmapLevelData == null) {
                return null;
            }

            return await _beatmapDataLoader.LoadBeatmapDataAsync(
                beatmapLevelData: beatmapLevelData,
                beatmapKey: beatmapKey,
                startBpm: beatmapLevel.beatsPerMinute,
                loadingForDesignatedEnvironment: false,
#if BEAT_SABER_1_37_1
                environmentInfo: null,
#else
                originalEnvironmentInfo: null,
                targetEnvironmentInfo: null,
#endif
                beatmapLevelDataVersion: beatmapLevelDataVersion,
                gameplayModifiers: null,
                playerSpecificSettings: null,
                enableBeatmapDataCaching: false);
        }
#endif
    }
}
