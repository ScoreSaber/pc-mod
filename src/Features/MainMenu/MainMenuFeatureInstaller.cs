using ScoreSaber.Features.MainMenu.MainFlow;
using ScoreSaber.Features.MainMenu.MainFlow.About;
using ScoreSaber.Features.MainMenu.MainFlow.GlobalLeaderboard;
using ScoreSaber.Features.MainMenu.MainFlow.PlayerProfile;
using ScoreSaber.Features.MainMenu.MainFlow.Teams.UI;
using ScoreSaber.Features.SettingsMenu;
using Zenject;

namespace ScoreSaber.Features.MainMenu {
    internal class MainMenuFeatureInstaller : Installer {
        public override void InstallBindings() {
            Container.Bind<TeamViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<AboutViewController>().FromNewComponentAsViewController().AsSingle();
            Container.BindInterfacesAndSelfTo<AboutFlowCoordinator>().FromNewComponentOnNewGameObject().AsSingle();
            Container.Bind<GlobalViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<PlayerScoresViewController>().FromNewComponentAsViewController().AsSingle();
            Container.Bind<PlayerOverviewViewController>().FromNewComponentAsViewController().AsSingle();
            Container.BindInterfacesAndSelfTo<PlayerProfileFlowCoordinator>().FromNewComponentOnNewGameObject().AsSingle();
            Container.BindInterfacesAndSelfTo<ScoreSaberMenuNavigator>().AsSingle();

            Container.BindInterfacesAndSelfTo<ScoreSaberFlowCoordinator>().FromNewComponentOnNewGameObject().AsSingle();
            Container.Bind<SettingsModal>().AsSingle();
        }
    }
}
