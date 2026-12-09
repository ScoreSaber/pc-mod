using IPA.Utilities;
using ScoreSaber.Features.Replays.Format;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.Replays.Playback {
    internal class ReplayTimeSyncController : TimeSynchronizer, ITickable {
        private static readonly FieldAccessor<BeatmapCallbacksController.InitData, float>.Accessor InitialStartFilterTime =
            FieldAccessor<BeatmapCallbacksController.InitData, float>.GetAccessor("startFilterTime");
        private static readonly FieldAccessor<BeatmapCallbacksController, float>.Accessor CallbackStartFilterTime =
            FieldAccessor<BeatmapCallbacksController, float>.GetAccessor("_startFilterTime");
        internal const float SeekSeconds = 5f;
        internal const float SpeedStep = 0.05f;
        private const float MinSpeed = 0.1f;
        private const float MaxSpeed = 2f;

        private static readonly KeyCode[] TimeJumpKeys = {
            KeyCode.Alpha1,
            KeyCode.Alpha2,
            KeyCode.Alpha3,
            KeyCode.Alpha4,
            KeyCode.Alpha5,
            KeyCode.Alpha6,
            KeyCode.Alpha7,
            KeyCode.Alpha8,
            KeyCode.Alpha9,
            KeyCode.Alpha0
        };

        private readonly List<IScroller> _scrollers;
        private readonly AudioManager _audioManager;
        private readonly IGamePause _gamePause;
        private readonly float _failLimit;
        private readonly float _recordedEndTime;
        private AudioTimeSyncController.InitData _audioInitData;
        private BasicBeatmapObjectManager _basicBeatmapObjectManager;
        private NoteCutSoundEffectManager _noteCutSoundEffectManager;
        private BeatmapCallbacksController.InitData _callbackInitData;
        private BeatmapCallbacksController _beatmapObjectCallbackController;

        public ReplayTimeSyncController(
            List<IScroller> scrollers,
            BasicBeatmapObjectManager basicBeatmapObjectManager,
            NoteCutSoundEffectManager noteCutSoundEffectManager,
            AudioTimeSyncController.InitData audioInitData,
            BeatmapCallbacksController.InitData initData,
            BeatmapCallbacksController beatmapObjectCallbackController,
            [InjectOptional] IGamePause gamePause,
            [InjectOptional] ReplayFile replayFile) {

            _scrollers = scrollers;
            _callbackInitData = initData;
            _audioInitData = audioInitData;
            _basicBeatmapObjectManager = basicBeatmapObjectManager;
            _noteCutSoundEffectManager = noteCutSoundEffectManager;
            _beatmapObjectCallbackController = beatmapObjectCallbackController;
            _audioManager = noteCutSoundEffectManager._audioManager;
            _gamePause = gamePause;
            bool canPlayPastFail = replayFile != null && replayFile.metadata.Modifiers?.Contains("NF") == true;
            _failLimit = replayFile != null && !canPlayPastFail && replayFile.metadata.FailTime > 0f ? replayFile.metadata.FailTime : 0f;
            _recordedEndTime = replayFile?.poseKeyframes != null && replayFile.poseKeyframes.Count > 0
                ? replayFile.poseKeyframes[replayFile.poseKeyframes.Count - 1].Time
                : 0f;
        }

        internal bool IsPlaying => audioTimeSyncController.IsPlaying();

        internal float SongTime => audioTimeSyncController.songTime;

        internal float SongLength => audioTimeSyncController.songLength;

        internal float SpeedRatio => audioTimeSyncController.timeScale / _audioInitData.timeScale;

        private float SeekLimit {
            get {
                float limit = audioTimeSyncController.songLength;
                if (_failLimit > 0f) {
                    limit = Mathf.Min(_failLimit, limit);
                } else if (_recordedEndTime > 0f && _recordedEndTime < limit - 0.5f) {
                    limit = _recordedEndTime;
                }

                return limit;
            }
        }

        public void Tick() {
            if (_gamePause?.isPaused == true) {
                return;
            }

            int index = TimeJumpKeyIndex();
            if (index >= 0) {
                OverrideTime(Mathf.Clamp(audioTimeSyncController.songLength * (index * 0.1f), 0f, SeekLimit));
            }

            if (Input.GetKeyDown(KeyCode.Minus)) {
                StepSpeed(-SpeedStep * 2f);
            }

            if (Input.GetKeyDown(KeyCode.Equals)) {
                StepSpeed(SpeedStep * 2f);
            }

            if (Input.GetKeyDown(KeyCode.R)) {
                OverrideTime(0f);
            }

            if (Input.GetKeyDown(KeyCode.Space)) {
                TogglePause();
            }

            if (Input.GetKeyDown(KeyCode.LeftArrow)) {
                SeekBy(-SeekSeconds);
            }
            if (Input.GetKeyDown(KeyCode.RightArrow)) {
                SeekBy(SeekSeconds);
            }
        }

        internal void TogglePause() {
            if (IsPlaying) {
                CancelAllHitSounds();
                audioTimeSyncController.Pause();
            } else if (audioTimeSyncController.IsPaused()) {
                audioTimeSyncController.Resume();
            }
        }

        internal void StepSpeed(float delta) {
            float ratio = Mathf.Round(SpeedRatio / SpeedStep) * SpeedStep + delta;
            OverrideTimeScale(Mathf.Clamp(ratio, MinSpeed, MaxSpeed) * _audioInitData.timeScale);
        }

        internal void SetSpeed(float ratio) => OverrideTimeScale(Mathf.Clamp(ratio, MinSpeed, MaxSpeed) * _audioInitData.timeScale);

        internal void ResetSpeed() => OverrideTimeScale(_audioInitData.timeScale);

        internal void SeekBy(float seconds) => OverrideTime(Mathf.Clamp(audioTimeSyncController.songTime + seconds, 0f, SeekLimit));

        public void OverrideTime(float time) {

            if (Mathf.Abs(time - audioTimeSyncController.songTime) <= 0.25f)
                return;

            var _audioTimeSyncController = audioTimeSyncController;
            HarmonyPatches.CutSoundEffectOverride.Buffer = true;
            CancelAllHitSounds();

            ResetBeatmapObjects(_basicBeatmapObjectManager._basicGameNotePoolContainer.activeItems);
            ResetBeatmapObjects(_basicBeatmapObjectManager._burstSliderHeadGameNotePoolContainer.activeItems);
            ResetBeatmapObjects(_basicBeatmapObjectManager._burstSliderGameNotePoolContainer.activeItems);
            ResetBeatmapObjects(_basicBeatmapObjectManager._bombNotePoolContainer.activeItems);
            ResetBeatmapObjects(_basicBeatmapObjectManager.activeObstacleControllers);

            bool wasPlaying = audioTimeSyncController.IsPlaying();

            audioTimeSyncController.Pause();
            audioTimeSyncController.SeekTo(time / audioTimeSyncController.timeScale);

            if (wasPlaying)
                audioTimeSyncController.Resume();

            InitialStartFilterTime(ref _callbackInitData) = time;
            CallbackStartFilterTime(ref _beatmapObjectCallbackController) = time;

            foreach (var callback in _beatmapObjectCallbackController._callbacksInTimes) {

                if (callback.Value.lastProcessedNode != null && callback.Value.lastProcessedNode.Value.time > time)
                    callback.Value.lastProcessedNode = null;
            }

            _audioTimeSyncController._songTime = time;

            audioTimeSyncController.Update();
            UpdateTimes();
        }

        private static int TimeJumpKeyIndex() {
            for (int i = 0; i < TimeJumpKeys.Length; i++) {
                if (Input.GetKeyDown(TimeJumpKeys[i])) {
                    return i;
                }
            }

            return -1;
        }

        private void CancelAllHitSounds() {

            var activeItems = _noteCutSoundEffectManager._noteCutSoundEffectPoolContainer.activeItems;
            for (int i = 0; i < activeItems.Count; i++) {
                var effect = activeItems[i];
                if (effect.isActiveAndEnabled)
                    effect.StopPlayingAndFinish();
            }
            _noteCutSoundEffectManager._prevNoteATime = -1f;
            _noteCutSoundEffectManager._prevNoteBTime = -1f;
        }

        private void OverrideTimeScale(float newScale) {

            CancelAllHitSounds();
            var _audioTimeSyncController = audioTimeSyncController;
            _audioTimeSyncController._audioSource.pitch = newScale;

            _audioTimeSyncController._timeScale = newScale;
            _audioTimeSyncController._audioStartTimeOffsetSinceStart
                = (Time.timeSinceLevelLoad * _audioTimeSyncController.timeScale) - (_audioTimeSyncController.songTime + _audioInitData.songTimeOffset);

            _audioManager.musicPitch = 1f / newScale;
            _audioTimeSyncController.Update();
        }

        private static void ResetBeatmapObjects<T>(IEnumerable<T> controllers) where T : Behaviour, IBeatmapObjectController {
            foreach (var controller in controllers) {
                controller.Hide(false);
                controller.Pause(false);
                controller.enabled = true;
                controller.gameObject.SetActive(true);
                controller.Dissolve(0f);
            }
        }

        private void UpdateTimes() {
            foreach (var scroller in _scrollers)
                scroller.TimeUpdate(audioTimeSyncController.songTime);
        }
    }
}
