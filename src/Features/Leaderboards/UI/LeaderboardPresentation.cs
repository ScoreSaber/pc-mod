using ScoreSaber.Features.Players.Domain;
using System;
using System.Globalization;
using UnityEngine;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal static class LeaderboardStyle {
        [Flags]
        private enum PlayerRole {
            RankingTeam = 1 << 0,
            QualityAssuranceTeam = 1 << 1,
            NominationAssessmentTeam = 1 << 2,
            QualityAssuranceHead = 1 << 3,
            Developer = 1 << 4,
            Admin = 1 << 5,
            Supporter = 1 << 6,
            SupporterTier2 = 1 << 7,
            Contributor = 1 << 9,
            CommunityTeam = 1 << 10,
            ContentTeam = 1 << 11,
            QualityAssuranceRecruit = 1 << 12,
            RankingTeamRecruit = 1 << 13
        }

        internal static readonly Color Background = Hex("#090B12");
        internal static readonly Color Panel = Hex("#141926E0");
        internal static readonly Color Foreground = Hex("#F4F6FA");
        internal static readonly Color Muted = Hex("#9CA8BC");
        internal static readonly Color Border = Hex("#3E4A60");
        internal static readonly Color Primary = Hex("#FFD20A");
        internal static readonly Color Accuracy = Hex("#E5B80B");
        internal static readonly Color PP = Hex("#847BFF");
        internal static readonly Color Positive = Hex("#16A34A");
        internal static readonly Color PositiveText = Hex("#22C55E");
        internal static readonly Color Negative = Hex("#EF4444");
        internal static readonly Color Quit = Hex("#F59E0B");
        internal static readonly Color Restart = Hex("#0EA5E9");
        internal static readonly Color Ranked = Hex("#10B981");
        internal static readonly Color RankedText = Hex("#4CE8A8");
        internal static readonly Color Qualified = Hex("#3EACE3");
        internal static readonly Color QualifiedText = Hex("#7DD3FC");
        internal static readonly Color Loved = Hex("#8F48DB");
        internal static readonly Color LovedText = Hex("#C4B5FD");
        internal static readonly Color LeftHand = Hex("#EF4444");
        internal static readonly Color RightHand = Hex("#3B82F6");
        internal static readonly Color PrimaryHover = Hex("#FFE666");
        internal static readonly Color Control = WithAlpha(Color.white, 0.24f);
        internal static readonly Color Disabled = WithAlpha(Muted, 0.4f);
        internal static readonly Color Separator = WithAlpha(Color.white, 0.14f);
        internal static readonly Color Surface = Hex("#FFFFFF14");
        internal static readonly Color Overlay = WithAlpha(Background, 0.93f);
        internal static readonly Color Card = Hex("#0E121CE8");
        internal static readonly Color Hairline = Hex("#FFFFFF24");
        internal static readonly Color AccentWash = Hex("#00B8FF22");
        internal static readonly string MutedHex = "#" + ColorUtility.ToHtmlStringRGB(Muted);

        internal static readonly (string Name, Color Color)[] MarkupColors = {
            ("primary", Primary),
            ("primary-hover", PrimaryHover),
            ("foreground", Foreground),
            ("muted", Muted),
            ("disabled", Disabled),
            ("surface", Surface),
            ("overlay", Overlay),
            ("hairline", Hairline),
            ("accent-wash", AccentWash),
            ("avatar-ring", WithAlpha(Primary, 0.55f)),
            ("skeleton", WithAlpha(Foreground, 0.06f)),
            ("clear", Color.clear)
        };

        private static readonly (PlayerRole Mask, Color Color)[] RoleColors = {
            (PlayerRole.Admin, Hex("#FF05DF")),
            (PlayerRole.Developer, Hex("#C7DBF0")),
            (PlayerRole.NominationAssessmentTeam, Hex("#FF006F")),
            (PlayerRole.QualityAssuranceHead, Hex("#0B60EF")),
            (PlayerRole.RankingTeam, Hex("#1ABC9C")),
            (PlayerRole.RankingTeamRecruit, Hex("#107E69")),
            (PlayerRole.QualityAssuranceTeam, Hex("#F50000")),
            (PlayerRole.QualityAssuranceRecruit, Hex("#E18ABA")),
            (PlayerRole.Contributor, Hex("#914FC9")),
            (PlayerRole.CommunityTeam | PlayerRole.ContentTeam, Hex("#58F50A")),
            (PlayerRole.Supporter | PlayerRole.SupporterTier2, Hex("#F46A58"))
        };

        internal static Color Difficulty(BeatmapDifficulty difficulty) => difficulty switch {
            BeatmapDifficulty.Easy => Hex("#3CB371"),
            BeatmapDifficulty.Normal => Hex("#59B0F4"),
            BeatmapDifficulty.Hard => Hex("#FF6347"),
            BeatmapDifficulty.Expert => Hex("#BF2A42"),
            _ => Loved
        };

        internal static string DifficultyLabel(BeatmapDifficulty difficulty, string characteristic) {
            string name = difficulty == BeatmapDifficulty.ExpertPlus ? "Expert+" : difficulty.ToString();
            return characteristic == "Standard" ? name : $"{characteristic} {name}";
        }

        internal static Color PlayerName(PlayerSummary player) {
            var roles = (PlayerRole)player.Permissions;
            foreach ((PlayerRole mask, Color color) in RoleColors) {
                if ((roles & mask) != 0) {
                    return color;
                }
            }

            return Foreground;
        }

        internal static Color WithAlpha(Color color, float alpha) {
            color.a = alpha;
            return color;
        }

        private static Color Hex(string value) {
            ColorUtility.TryParseHtmlString(value, out Color color);
            return color;
        }
    }

    internal static class LeaderboardFormatting {
        internal static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

        internal static string PP(double value) => value.ToString("N2", CultureInfo.InvariantCulture) + "pp";

        internal static string PPPill(double value) => value.ToString("N2", CultureInfo.InvariantCulture) + "<size=68%><alpha=#B3> PP</size>";

        internal static string Percent(double value) => value.ToString("0.00", CultureInfo.InvariantCulture) + "%";

        internal static string Duration(double seconds) {
            var time = TimeSpan.FromSeconds(Math.Max(0d, seconds));
            return time.TotalHours >= 1d
                ? time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
                : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);
        }

        internal static string Compact(long value) => value switch {
            >= 1_000_000_000 => (value / 1_000_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "B",
            >= 1_000_000 => (value / 1_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "M",
            _ => value.ToString("N0", CultureInfo.InvariantCulture)
        };
    }
}
