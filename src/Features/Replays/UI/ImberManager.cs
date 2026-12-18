using HMUI;
using IPA.Utilities;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Features.Replays.Playback;
using System;
using UnityEngine;
using UnityEngine.XR;
using Zenject;

namespace ScoreSaber.Features.Replays.UI {
    internal class ImberManager : IInitializable, IDisposable {
        private readonly PosePlayer _posePlayer;
        private readonly ReplayHandPanel _panel;
        private readonly SpectateAreaController _spectateAreaController;
        private readonly ImberUIPositionController _imberUIPositionController;
        private readonly PauseMenuManager _pauseMenu;
        private readonly SettingsService _settings;
        private GameObject _watermark;

        public ImberManager(ReplayHandPanel panel, SpectateAreaController spectateAreaController, ImberUIPositionController imberUIPositionController, PosePlayer posePlayer, PauseMenuManager pauseMenu, SettingsService settings) {
            _panel = panel;
            _posePlayer = posePlayer;
            _spectateAreaController = spectateAreaController;
            _imberUIPositionController = imberUIPositionController;
            _pauseMenu = pauseMenu;
            _settings = settings;
        }

        public void Initialize() {
            _panel.CloseRequested += Close;
            _panel.ExitRequested += Exit;
            _panel.SwapHandRequested += SwapHand;
            _panel.ViewPreviewed += _spectateAreaController.AnimateTo;
            _panel.ViewChosen += ChooseView;
            _imberUIPositionController.VisibilityChanged += VisibilityChanged;
            _spectateAreaController.DidUpdatePlayerSpectatorPose += SpectateAreaController_DidUpdatePlayerSpectatorPose;
            if (!_settings.Current.hasOpenedReplayUI) {
                CreateWatermark();
            }
        }

        private void Close() => _imberUIPositionController.SetVisible(false);

        private void Exit() {
            _imberUIPositionController.SetVisible(false);
            _pauseMenu.InvokeMethod<object, PauseMenuManager>("MenuButtonPressed");
        }

        private void SwapHand() {
            XRNode nextHand = _imberUIPositionController.TrackingHand == XRNode.LeftHand ? XRNode.RightHand : XRNode.LeftHand;
            _settings.Current.leftHandedReplayUI = nextHand == XRNode.RightHand;
            _settings.Save();
            _imberUIPositionController.UpdateTrackingHand(nextHand);
        }

        private void ChooseView(string view) {
            _spectateAreaController.JumpToCallback(view);
            _spectateAreaController.Dismiss();
        }

        private void VisibilityChanged(bool visible) {
            if (!visible) {
                _spectateAreaController.Dismiss();
            } else if (_watermark != null) {
                UnityEngine.Object.Destroy(_watermark);
                _watermark = null;
            }
        }

        private void SpectateAreaController_DidUpdatePlayerSpectatorPose(Vector3 position, Quaternion rotation) {
            _imberUIPositionController.SetControllerOffset(position);
            _posePlayer.SetSpectatorOffset(position);
        }

        public void Dispose() {
            _panel.CloseRequested -= Close;
            _panel.ExitRequested -= Exit;
            _panel.SwapHandRequested -= SwapHand;
            _panel.ViewPreviewed -= _spectateAreaController.AnimateTo;
            _panel.ViewChosen -= ChooseView;
            _imberUIPositionController.VisibilityChanged -= VisibilityChanged;
            _spectateAreaController.DidUpdatePlayerSpectatorPose -= SpectateAreaController_DidUpdatePlayerSpectatorPose;
            if (_watermark != null) {
                UnityEngine.Object.Destroy(_watermark);
                _watermark = null;
            }
        }

        private void CreateWatermark() {
            _watermark = new GameObject("Replay Prompt");
            _watermark.transform.localScale = new Vector3(0.05f, 0.05f, 0.05f);
            _watermark.transform.position = new Vector3(0f, 0.025f, -0.8f);
            _watermark.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Canvas canvas = _watermark.AddComponent<Canvas>();
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(100f, 50f);
            CurvedCanvasSettings curvedCanvasSettings = _watermark.AddComponent<CurvedCanvasSettings>();
            curvedCanvasSettings.SetRadius(0f);
            CurvedTextMeshPro text = CurvedTextFactory.Create((RectTransform)canvas.transform, "Double click either trigger to open the replay controls", new Vector2(0f, 0f));
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.color = new Color(0.95f, 0.95f, 0.95f);
        }
    }
}
