using System;
using System.Collections.Generic;

namespace ScoreSaber.Features.Leaderboards.UI.ScoreDetails {
    internal static class ScoreAgeFormatter {
        internal static string FormatAgo(DateTime createdAt) {
            DateTime utcCreatedAt = createdAt.Kind == DateTimeKind.Local ? createdAt.ToUniversalTime() : createdAt;
            TimeSpan age = DateTime.UtcNow - utcCreatedAt;
            if (age.TotalSeconds < 1) {
                return "just now";
            }

            var parts = new List<string>(2);
            void Add(int value, string unit) {
                if (parts.Count < 2) {
                    parts.Add($"{value} {unit}{(value > 1 ? "s" : string.Empty)}");
                }
            }

            void ReduceDays(int unitDays, string unit) {
                if (age.TotalDays >= unitDays) {
                    int count = (int)Math.Floor(age.TotalDays / unitDays);
                    Add(count, unit);
                    age -= TimeSpan.FromDays(unitDays * count);
                }
            }

            ReduceDays(365, "year");
            ReduceDays(30, "month");
            ReduceDays(7, "week");
            if (age.TotalDays >= 1) {
                Add(age.Days, "day");
                age -= TimeSpan.FromDays(age.Days);
            }
            if (age.TotalHours >= 1 && age.Hours > 0) {
                Add(age.Hours, "hour");
                age -= TimeSpan.FromHours(age.Hours);
            }
            if (age.TotalMinutes >= 1 && age.Minutes > 0) {
                Add(age.Minutes, "minute");
                age -= TimeSpan.FromMinutes(age.Minutes);
            }
            if (age.TotalSeconds >= 1 && age.Seconds > 0) {
                Add(age.Seconds, "second");
            }

            if (parts.Count == 0) {
                return "just now";
            }

            return parts.Count == 1 ? $"{parts[0]} ago" : $"{parts[0]} and {parts[1]} ago";
        }
    }
}
