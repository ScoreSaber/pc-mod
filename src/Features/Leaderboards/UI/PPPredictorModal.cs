using BeatSaberMarkupLanguage.Attributes;
using HMUI;
using ScoreSaber.Core;
using ScoreSaber.Core.Api;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards.Domain;
using System;
using System.ComponentModel;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal sealed class PPPredictorModal : INotifyPropertyChanged {
        private const string Resource = "ScoreSaber.Features.Leaderboards.UI.PPPredictorModal.bsml";
        private const float AccuracyPerUnit = 0.035f;

        public event PropertyChangedEventHandler PropertyChanged;

        private readonly IScoreSaberApiClient _apiClient;
        private LeaderboardDetails _leaderboard;
        private PPCurve _curve;
        private bool _failed;
        private float _accuracy = 95f;
        private RangeValuesTextSlider _slider;

        [UIComponent("pp-predictor-modal")]
        private readonly ModalView _modal = null;

        public PPPredictorModal(IScoreSaberApiClient apiClient) {
            _apiClient = apiClient;
        }

        internal void Show(Transform parent, LeaderboardDetails leaderboard) {
            if (_modal == null) {
                BSMLHotReload.ParseResource(Assembly.GetExecutingAssembly(), Resource, parent.gameObject, this);
                ConfigureSlider();
            }

            _leaderboard = leaderboard;
            SetCurve(null);
            UIElements.ShowModal(_modal);
            LoadCurve(leaderboard).RunTask();
        }

        internal void Hide(bool animated = false) => UIElements.HideModal(_modal, animated);

        private void ConfigureSlider() {
            _slider = _modal.GetComponentInChildren<RangeValuesTextSlider>(true);
            _slider.value = _accuracy;
            _slider.valueDidChangeEvent += (_, accuracy) => SetAccuracy(accuracy);

            foreach (Graphic graphic in _slider.GetComponentsInChildren<Graphic>(true)) {
                if (graphic.GetComponentsInParent<Button>(true).Length == 0) {
                    graphic.raycastTarget = false;
                }
            }

            RectTransform dragArea = UIElements.CreateFreeRect((RectTransform)_slider.handleRect.parent, "DragArea");
            dragArea.gameObject.AddComponent<Touchable>();
            dragArea.gameObject.AddComponent<SliderDrag>().Dragged = distance => {
                SetAccuracy(Mathf.Clamp(_accuracy + distance * AccuracyPerUnit, _slider.minValue, _slider.maxValue));
                _slider.value = _accuracy;
            };
        }

        private void SetAccuracy(float accuracy) {
            _accuracy = accuracy;
            NotifyPP();
        }

        [UIValue("pp-text")]
        public string PPText => _failed ? "Unavailable" : _curve == null ? "..." : LeaderboardFormatting.PP(_curve.PP(Math.Round(_accuracy, 2) / 100d));

        [UIValue("pp-color")]
        private string PPColor => "#" + ColorUtility.ToHtmlStringRGB(LeaderboardStyle.PP);

        [UIAction("format-accuracy")]
        private string FormatAccuracy(float accuracy) => LeaderboardFormatting.Percent(accuracy);

        private async Task LoadCurve(LeaderboardDetails leaderboard) {
            PPCurve curve = null;
            try {
                curve = await _apiClient.GetPPCurve(leaderboard, CancellationToken.None);
            } catch (Exception ex) {
                Plugin.Log.Warn($"Failed to load the PP curve for {leaderboard.Id}: {ex.Message}");
            }

            if (_leaderboard == leaderboard) {
                SetCurve(curve, failed: curve == null);
            }
        }

        private void SetCurve(PPCurve curve, bool failed = false) {
            _curve = curve;
            _failed = failed;
            NotifyPP();
        }

        private void NotifyPP() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PPText)));
    }
}
