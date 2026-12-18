using HMUI;
using ScoreSaber.Core.Configuration;
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR;
using VRUIControls;
using Zenject;

namespace ScoreSaber.Features.Replays.UI {
    internal class ImberUIPositionController : IInitializable, ITickable, IDisposable {
        private const float TriggerThreshold = 0.5f;
        private const float DoubleClickSeconds = 0.75f;

        private readonly IGamePause _gamePause;
        private readonly ReplayHandPanel _panel;
        private readonly SettingsService _settings;
        private readonly VRController _leftController;
        private readonly VRController _rightController;
        private readonly VRGraphicRaycaster _vrGraphicsRaycaster;
        private readonly Transform _menuControllerTransform;
        private readonly Transform _menuWrapperTransform;
        private readonly Transform _pauseMenuManagerTransform;
        private readonly CurvedCanvasSettings _curve;
        private readonly Canvas _canvas;

        private TriggerDoubleClick _leftTrigger;
        private TriggerDoubleClick _rightTrigger;
        private bool _isPaused;
        private XRNode _handTrack = XRNode.LeftHand;
        private Coroutine _followCoroutine;

        internal event Action<bool> VisibilityChanged;

        internal XRNode TrackingHand => _handTrack;

        public ImberUIPositionController(IGamePause gamePause, PauseMenuManager pauseMenuManager, ReplayHandPanel panel, SettingsService settings) {
            _gamePause = gamePause;
            _panel = panel;
            _settings = settings;
            _leftController = pauseMenuManager.transform.Find("MenuControllers/ControllerLeft").GetComponent<VRController>();
            _rightController = pauseMenuManager.transform.Find("MenuControllers/ControllerRight").GetComponent<VRController>();
            _menuWrapperTransform = pauseMenuManager.transform.Find("Wrapper/MenuWrapper");
            _pauseMenuManagerTransform = pauseMenuManager.transform;
            _menuControllerTransform = _leftController.transform.parent;
            _vrGraphicsRaycaster = _menuWrapperTransform.GetComponentInChildren<VRGraphicRaycaster>();
            _canvas = _vrGraphicsRaycaster.GetComponent<Canvas>();
            _curve = _canvas.GetComponent<CurvedCanvasSettings>();
        }

        private VRController Controller => _handTrack == XRNode.LeftHand ? _leftController : _rightController;

        public void Initialize() {
            _gamePause.didPauseEvent += GamePause_didPauseEvent;
            _gamePause.didResumeEvent += GamePause_didResumeEvent;
            _pauseMenuManagerTransform.position = new Vector3(0f, 0f, -2f);
            if (_settings.Current.leftHandedReplayUI) {
                _handTrack = XRNode.RightHand;
            }
        }

        public void Tick() {
            bool leftDoubleClicked = _leftTrigger.Update(_leftController.triggerValue);
            bool rightDoubleClicked = _rightTrigger.Update(_rightController.triggerValue);

            if (!_panel.Visible) {
                if (leftDoubleClicked) {
                    OpenOnHand(XRNode.LeftHand);
                } else if (rightDoubleClicked) {
                    OpenOnHand(XRNode.RightHand);
                }
            } else if ((_handTrack == XRNode.LeftHand && leftDoubleClicked) || (_handTrack == XRNode.RightHand && rightDoubleClicked)) {
                SetVisible(false);
            }

            if (_panel.Visible && !_settings.Current.lockedReplayUIMode) {
                FollowController(Controller);
            }
        }

        private void OpenOnHand(XRNode hand) {
            _handTrack = hand;
            SetVisible(true);
        }

        internal void SetVisible(bool visible) {
            StopFollowCoroutine();
            _leftTrigger.ResetClick();
            _rightTrigger.ResetClick();
            _panel.Visible = visible;
            if (visible) {
                MarkOpened();
                _followCoroutine = _panel.StartCoroutine(FollowAfterLayout(Controller));
            }

            if (!_isPaused) {
                ApplyMenuControllerState(visible);
            }

            VisibilityChanged?.Invoke(visible);
        }

        internal void UpdateTrackingHand(XRNode node) {
            _handTrack = node;
            _leftTrigger.ResetClick();
            _rightTrigger.ResetClick();
            if (_panel.Visible) {
                FollowController(Controller);
            }
        }

        internal void SetControllerOffset(Vector3 value) => _pauseMenuManagerTransform.position = value;

        private void GamePause_didPauseEvent() {
            _isPaused = true;
            _menuWrapperTransform.gameObject.SetActive(false);
            _curve.enabled = true;
            _canvas.enabled = true;
            _menuWrapperTransform.gameObject.SetActive(true);
        }

        private void GamePause_didResumeEvent() {
            _isPaused = false;
            ApplyMenuControllerState(_panel.Visible);
        }

        public void Dispose() {
            StopFollowCoroutine();
            _gamePause.didResumeEvent -= GamePause_didResumeEvent;
            _gamePause.didPauseEvent -= GamePause_didPauseEvent;
        }

        private void ApplyMenuControllerState(bool panelVisible) {
            _curve.enabled = !panelVisible;
            _canvas.enabled = !panelVisible;
            _menuWrapperTransform.gameObject.SetActive(panelVisible);
            _menuControllerTransform.gameObject.SetActive(panelVisible);
            _vrGraphicsRaycaster.enabled = panelVisible;
        }

        private void StopFollowCoroutine() {
            if (_followCoroutine != null && _panel != null) {
                _panel.StopCoroutine(_followCoroutine);
            }

            _followCoroutine = null;
        }

        private void FollowController(VRController controller) {
            Vector3 offset = _handTrack == XRNode.LeftHand ? new Vector3(0.3f, 0.2f, 0.25f) : new Vector3(-0.3f, 0.2f, 0.25f);
            _panel.Transform.SetLocalPositionAndRotation(controller.transform.TransformPoint(offset), controller.transform.rotation);
        }

        private void MarkOpened() {
            if (_settings.Current.hasOpenedReplayUI) {
                return;
            }

            _settings.Current.hasOpenedReplayUI = true;
            _settings.Save();
        }

        private IEnumerator FollowAfterLayout(VRController controller) {
            for (int i = 0; i < 5; i++) {
                yield return new WaitForEndOfFrame();
            }

            _followCoroutine = null;
            if (_panel.Visible) {
                FollowController(controller);
            }
        }

        private struct TriggerDoubleClick {
            private bool _held;
            private float? _firstClickTime;

            internal bool Update(float triggerValue) {
                if (_firstClickTime.HasValue && Time.unscaledTime - _firstClickTime.Value > DoubleClickSeconds) {
                    _firstClickTime = null;
                }

                if (triggerValue >= TriggerThreshold && !_held) {
                    _held = true;
                    if (_firstClickTime.HasValue) {
                        _firstClickTime = null;
                        return true;
                    }

                    _firstClickTime = Time.unscaledTime;
                } else if (triggerValue < TriggerThreshold && _held) {
                    _held = false;
                }

                return false;
            }

            internal void ResetClick() => _firstClickTime = null;
        }
    }
}
