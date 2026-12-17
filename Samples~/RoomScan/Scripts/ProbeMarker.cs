using MixedReality.Toolkit.SpatialManipulation;
using TMPro;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace EnvironmentProbe
{
    public enum MarkerState
    {
        New,
        Saved,
        NotSaved,
        Restored,
        Imported,
    }

    /// <summary>
    /// A small block that can be grabbed until it is turned into an anchor. Its origin is the
    /// middle of its bottom face, so it can be set down on a table corner or the floor.
    /// </summary>
    public class ProbeMarker : MonoBehaviour
    {
        [SerializeField]
        private MeshRenderer body;

        [SerializeField]
        private TMP_Text label;

        [SerializeField]
        private ObjectManipulator manipulator;

        private TrackingState lastTracking;
        private float attachedAt;

        public string Id { get; private set; }

        public ARAnchor Anchor { get; private set; }

        public bool IsTracked => Anchor != null && Anchor.trackingState == TrackingState.Tracking;

        /// <summary>True for an imported anchor that still has to be written to this app's store.</summary>
        public bool NeedsSaving { get; set; }

        public void Initialise(string id, MarkerState state)
        {
            Id = id;
            name = "Marker " + id;
            SetState(state);
        }

        public void SetState(MarkerState state)
        {
            switch (state)
            {
                case MarkerState.New:
                    Paint(Color.yellow, "new, grab me");
                    break;
                case MarkerState.Saved:
                    Paint(Color.green, "saved");
                    break;
                case MarkerState.NotSaved:
                    Paint(Color.red, "NOT saved");
                    break;
                case MarkerState.Restored:
                    Paint(Color.cyan, "restored");
                    break;
                case MarkerState.Imported:
                    Paint(Color.magenta, "imported");
                    break;
            }
        }

        public void Attach(ARAnchor anchor)
        {
            Anchor = anchor;
            attachedAt = Time.unscaledTime;
            lastTracking = TrackingState.None;
            manipulator.enabled = false;
            transform.SetParent(anchor.transform, false);
            transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            ShowWhenLocated();
        }

        public bool TryGetTrackingChange(out string description)
        {
            description = null;
            if (Anchor == null || Anchor.trackingState == lastTracking)
            {
                return false;
            }

            lastTracking = Anchor.trackingState;
            description = $"{Id}: {lastTracking} after {Time.unscaledTime - attachedAt:F1} s";
            ShowWhenLocated();
            return true;
        }

        // Until the headset has located an anchor its position means nothing, so nothing is drawn.
        private void ShowWhenLocated()
        {
            bool located = Anchor.trackingState != TrackingState.None;
            body.enabled = located;
            label.enabled = located;
        }

        private void Paint(Color colour, string text)
        {
            body.material.color = colour;
            label.text = $"{Id}\n{text}";
        }

        private void LateUpdate()
        {
            Camera head = Camera.main;
            if (head != null)
            {
                label.transform.rotation =
                    Quaternion.LookRotation(label.transform.position - head.transform.position, Vector3.up);
            }
        }
    }
}
