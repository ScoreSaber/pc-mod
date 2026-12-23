using Newtonsoft.Json;

namespace ScoreSaber.Features.CustomSabers.Domain {
    [JsonObject(MemberSerialization.OptIn)]
    internal class PlayedSaber {
        internal SaberFile File { get; set; }

        [JsonProperty("sha256")]
        internal string Sha256 => File.Sha256;
        [JsonProperty("length")]
        internal float Length { get; set; } = 1f;
        [JsonProperty("width")]
        internal float Width { get; set; } = 1f;
        [JsonProperty("trail")]
        internal PlayedTrail Trail { get; set; }
    }

    [JsonObject(MemberSerialization.OptIn)]
    internal class PlayedTrail {
        internal SaberFile File { get; set; }

        [JsonProperty("sha256")]
        internal string Sha256 => File?.Sha256;
        [JsonProperty("duration")]
        internal float? Duration { get; set; }
        [JsonProperty("width")]
        internal float? Width { get; set; }
        [JsonProperty("white")]
        internal float White { get; set; }
    }
}
