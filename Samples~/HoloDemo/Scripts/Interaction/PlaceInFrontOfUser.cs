using System.Collections;
using UnityEngine;
using UnityEngine.XR;

namespace HoloDemo
{
    /// <summary>
    /// Moves this object within arm's reach once head tracking is valid, so its starting position
    /// does not depend on where the headset was when the app launched.
    /// </summary>
    public class PlaceInFrontOfUser : MonoBehaviour
    {
        [SerializeField]
        private float distance = 0.55f;

        [SerializeField]
        private float heightOffset = -0.12f;

        private const float TrackingTimeoutSeconds = 2f;

        private IEnumerator Start()
        {
            float deadline = Time.unscaledTime + TrackingTimeoutSeconds;
            while (!IsHeadTracked() && Time.unscaledTime < deadline)
            {
                yield return null;
            }

            // One more frame so the camera has received the tracked pose.
            yield return null;
            Place();
        }

        public void Place()
        {
            Transform head = Camera.main.transform;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            forward = forward.sqrMagnitude < 0.01f ? Vector3.forward : forward.normalized;

            transform.SetPositionAndRotation(
                head.position + forward * distance + Vector3.up * heightOffset,
                Quaternion.LookRotation(forward, Vector3.up));
        }

        private static bool IsHeadTracked()
        {
            InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            return head.isValid && head.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked;
        }
    }
}
