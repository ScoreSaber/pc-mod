namespace ScoreSaber.Features.Players.Domain {
    internal sealed class LocalPlayerPanelState {
        internal static readonly LocalPlayerPanelState Loading = new LocalPlayerPanelState(null, null);

        internal PlayerProfile Player { get; }
        internal string Message { get; }

        private LocalPlayerPanelState(PlayerProfile player, string message) {
            Player = player;
            Message = message;
        }

        internal static LocalPlayerPanelState Loaded(PlayerProfile player) => new LocalPlayerPanelState(player, null);

        internal static LocalPlayerPanelState Unavailable(string message = "ScoreSaber profile unavailable") => new LocalPlayerPanelState(null, message);
    }
}
