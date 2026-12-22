using ScoreSaber.Features.Leaderboards.Adapters.LeaderboardCore;
using ScoreSaber.Features.Leaderboards.Services;
using ScoreSaber.Features.Leaderboards.UI;
using Zenject;

namespace ScoreSaber.Features.Leaderboards {
    internal class LeaderboardFeatureInstaller : Installer {
        public override void InstallBindings() {
            Container.Bind<BeatmapMaxScoreCache>().AsSingle();
            Container.Bind<BeatmapScoreTimelineService>().AsSingle();
            Container.Bind<LeaderboardPlayerScoreCache>().AsSingle();
            Container.Bind<LeaderboardScreenLoader>().AsSingle();
            Container.BindInterfacesAndSelfTo<LeaderboardScreenSession>().AsSingle();
            Container.Bind<LeaderboardQueryService>().AsSingle();
            Container.BindInterfacesAndSelfTo<LeaderboardDeviceIconService>().AsSingle();
            Container.BindInterfacesTo<LeaderboardPanelFlow>().AsSingle().NonLazy();
            Container.BindInterfacesTo<LeaderboardBeatmapController>().AsSingle().NonLazy();
            Container.BindInterfacesTo<LeaderboardScreenCoordinator>().AsSingle().NonLazy();
            Container.BindInterfacesTo<LeaderboardStatusController>().AsSingle().NonLazy();
            Container.BindInterfacesAndSelfTo<LeaderboardModalFlow>().AsSingle();
            Container.Bind<LeaderboardMenu>().AsSingle();
            Container.Bind<PlayerPlaysFilterModal>().AsSingle();
            Container.Bind<PPPredictorModal>().AsSingle();

            Container.Bind<PanelView>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<ScoreSaberLeaderboardCoreViewController>().FromNewComponentAsViewController().AsSingle();

            Container.BindInterfacesAndSelfTo<ScoreSaberCustomLeaderboard>().AsSingle();
        }
    }
}
