using HMUI;
using ScoreSaber.Features.MainMenu.MainFlow.Teams.UI;
using Zenject;

namespace ScoreSaber.Features.MainMenu.MainFlow.About {
    internal sealed class AboutFlowCoordinator : FlowCoordinator, IScoreSaberFlowCoordinator {
        private FlowCoordinator _lastFlowCoordinator;
        private AboutViewController _aboutViewController;
        private TeamViewController _teamViewController;

        FlowCoordinator IScoreSaberFlowCoordinator.FlowCoordinator => this;

        [Inject]
        private void Construct(AboutViewController aboutViewController, TeamViewController teamViewController) {
            _aboutViewController = aboutViewController;
            _teamViewController = teamViewController;
            _aboutViewController.TeamSelected += OnTeamSelected;
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            if (firstActivation) {
                SetTitle("About ScoreSaber");
                showBackButton = true;
                ProvideInitialViewControllers(_aboutViewController);
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController) {
            if (topViewController == _teamViewController) {
                SetTitle("About ScoreSaber");
                DismissViewController(_teamViewController);
                return;
            }

            SetLeftScreenViewController(null, ViewController.AnimationType.None);
            SetRightScreenViewController(null, ViewController.AnimationType.None);
            _lastFlowCoordinator?.DismissFlowCoordinator(this);
        }

        public void SetPresentingFlowCoordinator(FlowCoordinator flowCoordinator) => _lastFlowCoordinator = flowCoordinator;

        private void OnTeamSelected() {
            if (topViewController == _teamViewController) {
                return;
            }

            SetTitle("Team & Contributors");
            PresentViewController(_teamViewController);
        }

        private void OnDestroy() {
            if (_aboutViewController != null) {
                _aboutViewController.TeamSelected -= OnTeamSelected;
            }
        }
    }
}
