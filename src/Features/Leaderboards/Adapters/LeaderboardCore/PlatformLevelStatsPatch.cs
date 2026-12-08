using HarmonyLib;

namespace ScoreSaber.Features.Leaderboards.Adapters.LeaderboardCore {
    [HarmonyPatch(typeof(PlatformLeaderboardViewController), nameof(PlatformLeaderboardViewController.RefreshLevelStats))]
    internal static class PlatformLevelStatsPatch {
        private static void Postfix(PlatformLeaderboardViewController __instance) => ScoreSaberLeaderboardCoreViewController.OnPlatformLevelStatsRefreshed(__instance);
    }
}
