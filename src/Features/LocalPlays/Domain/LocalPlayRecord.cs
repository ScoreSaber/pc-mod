using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Players.Domain;
using System;
using System.Collections.Generic;

namespace ScoreSaber.Features.LocalPlays.Domain {
    internal sealed class LocalLeaderboardPlaysFile {
        [JsonProperty("version")]
        public int Version { get; set; } = 1;

        [JsonProperty("songHash")]
        public string SongHash { get; set; } = string.Empty;

        [JsonProperty("difficulty")]
        public int Difficulty { get; set; }

        [JsonProperty("gameMode")]
        public string GameMode { get; set; } = string.Empty;

        [JsonProperty("plays")]
        public List<LocalPlayRecord> Plays { get; set; } = new List<LocalPlayRecord>();
    }

    internal sealed class LocalPlayRecord {
        [JsonProperty("playId")]
        public string PlayId { get; set; } = string.Empty;

        [JsonProperty("serverScoreId")]
        public int? ServerScoreId { get; set; }

        [JsonProperty("playerId")]
        public string PlayerId { get; set; } = string.Empty;

        [JsonProperty("playerName")]
        public string PlayerName { get; set; } = string.Empty;

        [JsonProperty("createdAtUtc")]
        public DateTime CreatedAtUtc { get; set; }

        [JsonProperty("songHash")]
        public string SongHash { get; set; } = string.Empty;

        [JsonProperty("difficulty")]
        public int Difficulty { get; set; }

        [JsonProperty("gameMode")]
        public string GameMode { get; set; } = string.Empty;

        [JsonProperty("songName")]
        public string SongName { get; set; } = string.Empty;

        [JsonProperty("songSubName")]
        public string SongSubName { get; set; } = string.Empty;

        [JsonProperty("songAuthorName")]
        public string SongAuthorName { get; set; } = string.Empty;

        [JsonProperty("levelAuthorName")]
        public string LevelAuthorName { get; set; } = string.Empty;

        [JsonProperty("bpm")]
        public int Bpm { get; set; }

        [JsonProperty("unmodifiedScore")]
        public int UnmodifiedScore { get; set; }

        [JsonProperty("modifiedScore")]
        public int ModifiedScore { get; set; }

        [JsonProperty("fullMapMaxScore")]
        public int FullMapMaxScore { get; set; }

        [JsonProperty("maxScoreAtOutcome")]
        public int MaxScoreAtOutcome { get; set; }

        [JsonProperty("fullMapAccuracy")]
        public double FullMapAccuracy { get; set; }

        [JsonProperty("partialAccuracy")]
        public double? PartialAccuracy { get; set; }

        [JsonProperty("mods")]
        public List<string> Mods { get; set; } = new List<string>();

        [JsonProperty("badCuts")]
        public int BadCuts { get; set; }

        [JsonProperty("missedNotes")]
        public int MissedNotes { get; set; }

        [JsonProperty("maxCombo")]
        public int MaxCombo { get; set; }

        [JsonProperty("fullCombo")]
        public bool FullCombo { get; set; }

        [JsonProperty("playOutcome")]
        [JsonConverter(typeof(StringEnumConverter))]
        public ScoreSaberPlayOutcome PlayOutcome { get; set; }

        [JsonProperty("playOutcomeTime")]
        public double PlayOutcomeTime { get; set; }

        [JsonProperty("deviceHmd")]
        public string DeviceHmd { get; set; } = string.Empty;

        [JsonProperty("deviceControllerLeft")]
        public string DeviceControllerLeft { get; set; } = string.Empty;

        [JsonProperty("deviceControllerRight")]
        public string DeviceControllerRight { get; set; } = string.Empty;

        [JsonProperty("replayFileName")]
        public string ReplayFileName { get; set; }

        [JsonProperty("statsFileName")]
        public string StatsFileName { get; set; }

        [JsonProperty("uploaded")]
        public bool Uploaded { get; set; }

        [JsonIgnore]
        internal double DisplayAccuracy =>
            PlayOutcome != ScoreSaberPlayOutcome.Clear && PartialAccuracy.HasValue
                ? PartialAccuracy.Value
                : FullMapAccuracy;

        internal LeaderboardScore ToLeaderboardScore(PlayerSummary playerFallback = null, bool hasReplayFile = false) {
            PlayerSummary player = playerFallback != null
                ? new PlayerSummary {
                    Id = !string.IsNullOrEmpty(PlayerId) ? PlayerId : playerFallback.Id,
                    Name = !string.IsNullOrEmpty(playerFallback.Name) ? playerFallback.Name : PlayerName,
                    Country = playerFallback.Country,
                    Role = playerFallback.Role,
                    Avatar = playerFallback.Avatar,
                    Permissions = playerFallback.Permissions
                }
                : new PlayerSummary {
                    Id = PlayerId ?? string.Empty,
                    Name = PlayerName ?? string.Empty
                };

            return new LeaderboardScore {
                Id = ServerScoreId ?? 0,
                Rank = 0,
                UnmodifiedScore = UnmodifiedScore,
                ModifiedScore = ModifiedScore,
                Accuracy = DisplayAccuracy,
                PP = 0d,
                Weight = 0d,
                Mods = Mods != null ? new List<string>(Mods) : new List<string>(),
                BadCuts = BadCuts,
                MissedNotes = MissedNotes,
                MaxCombo = MaxCombo,
                FullCombo = FullCombo,
                HasReplay = hasReplayFile,
                PersonalBest = false,
                PlayOutcome = PlayOutcome,
                PlayOutcomeTime = PlayOutcomeTime,
                CreatedAt = CreatedAtUtc,
                Player = player,
                Device = new PlayerDevice {
                    HMD = DeviceHmd ?? string.Empty,
                    ControllerLeft = DeviceControllerLeft ?? string.Empty,
                    ControllerRight = DeviceControllerRight ?? string.Empty
                }
            };
        }
    }
}
