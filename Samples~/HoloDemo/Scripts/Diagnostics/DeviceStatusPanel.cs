using MixedReality.Toolkit.Input;
using TMPro;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_WSA
using UnityEngine.Windows.Speech;
#endif

namespace HoloDemo
{
    /// <summary>
    /// Shows, on the device, which input features are actually live: eye or head gaze,
    /// the speech recognizer, and spatial mapping.
    /// </summary>
    public class DeviceStatusPanel : MonoBehaviour
    {
        [SerializeField]
        private TMP_Text label;

        [SerializeField]
        private TrackedPoseDriverLookup poseDrivers;

        [SerializeField]
        private ARMeshManager meshManager;

        [SerializeField]
        private ARPlaneManager planeManager;

        private const float RefreshSeconds = 0.5f;
        private float nextRefresh;

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh)
            {
                return;
            }
            nextRefresh = Time.unscaledTime + RefreshSeconds;

            label.text =
                $"Gaze: {DescribeGaze()}\n" +
                $"Voice: {DescribeVoice()}\n" +
                $"Spatial: {meshManager.meshes.Count} meshes, {planeManager.trackables.count} planes\n" +
                "Say \"stop\", \"show mesh\" or \"hide mesh\"";
        }

        private string DescribeGaze()
        {
            const InputTrackingState Pose = InputTrackingState.Position | InputTrackingState.Rotation;

            if (poseDrivers == null || poseDrivers.GazeTrackedPoseDriver == null)
            {
                return "unavailable";
            }

            // The driver's primary source is the eyes; without a valid eye pose it uses the head.
            bool eyesTracked = (poseDrivers.GazeTrackedPoseDriver.GetInputTrackingState() & Pose) == Pose;
            return eyesTracked ? "eyes" : "head (eye tracking unavailable)";
        }

        private static string DescribeVoice()
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN || UNITY_WSA
            if (!PhraseRecognitionSystem.isSupported)
            {
                return "not supported on this device";
            }
            return PhraseRecognitionSystem.Status == SpeechSystemStatus.Running
                ? "listening"
                : $"not listening ({PhraseRecognitionSystem.Status}); check microphone permission";
#else
            return "not supported on this platform";
#endif
        }
    }
}
