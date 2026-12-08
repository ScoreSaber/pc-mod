using HMUI;
using ScoreSaber.Features.MainMenu.MainFlow.GlobalLeaderboard;
using ScoreSaber.Features.Players.Domain;
using System;
using Zenject;

namespace ScoreSaber.Features.MainMenu.MainFlow {
    internal class ScoreSaberFlowCoordinator : FlowCoordinator, IInitializable, IScoreSaberFlowCoordinator {

        private FlowCoordinator _lastFlowCoordinator;
        private GlobalViewController _globalViewController;

        internal event Action<string> PlayerScoresSelected;

        FlowCoordinator IScoreSaberFlowCoordinator.FlowCoordinator => this;

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            if (firstActivation) {
                SetTitle("ScoreSaber");
                showBackButton = true;
                ProvideInitialViewControllers(_globalViewController);
            }
        }

        [Inject]
        internal void Construct(GlobalViewController globalViewController) {
            _globalViewController = globalViewController;
            _globalViewController.PlayerScoresSelected += OnPlayerScoresSelected;
            Plugin.Log.Debug("ScoreSaberFlowCoordinator Setup");
        }

        protected override void BackButtonWasPressed(ViewController topViewController) {
            SetLeftScreenViewController(null, ViewController.AnimationType.None);
            SetRightScreenViewController(null, ViewController.AnimationType.None);
            _lastFlowCoordinator.DismissFlowCoordinator(this);
        }

        internal void Prepare(GlobalPlayerScope scope, int page = 1) => _globalViewController.Prepare(scope, page);

        public void SetPresentingFlowCoordinator(FlowCoordinator flowCoordinator) => _lastFlowCoordinator = flowCoordinator;

        public void Initialize() { }

        private void OnPlayerScoresSelected(string playerId) => PlayerScoresSelected?.Invoke(playerId);

        private void OnDestroy() {
            if (_globalViewController != null) {
                _globalViewController.PlayerScoresSelected -= OnPlayerScoresSelected;
            }
        }
    }
}
