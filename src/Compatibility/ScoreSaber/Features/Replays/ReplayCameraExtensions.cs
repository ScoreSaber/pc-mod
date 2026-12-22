using UnityEngine;
#if BEAT_SABER_1_46_0
using UnityEngine.Rendering.Universal;
#endif

namespace ScoreSaber.Features.Replays {
    internal static class ReplayCameraExtensions {
        internal static void SetHeadsetRendering(this Camera camera, bool enabled) {
#if BEAT_SABER_1_46_0
            // URP ignores stereoTargetEye
            camera.GetUniversalAdditionalCameraData().allowXRRendering = enabled;
#else
            camera.stereoTargetEye = enabled ? StereoTargetEyeMask.Both : StereoTargetEyeMask.None;
#endif
        }
    }
}
