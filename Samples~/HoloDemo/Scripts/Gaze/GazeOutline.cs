using Microsoft.MixedReality.GraphicsTools;
using MixedReality.Toolkit;
using UnityEngine;

namespace HoloDemo
{
    /// <summary>
    /// Outlines this object while the MRTK gaze interactor is on it. The gaze interactor follows
    /// the eyes, and falls back to head gaze when eye tracking is unavailable or not authorized.
    /// </summary>
    [RequireComponent(typeof(MeshOutline))]
    public class GazeOutline : MonoBehaviour
    {
        [SerializeField]
        private MRTKBaseInteractable interactable;

        private MeshOutline outline;

        private void Awake()
        {
            outline = GetComponent<MeshOutline>();
            if (interactable == null)
            {
                interactable = GetComponent<MRTKBaseInteractable>();
            }
        }

        private void OnEnable()
        {
            interactable.IsGazeHovered.OnEntered.AddListener(Show);
            interactable.IsGazeHovered.OnExited.AddListener(Hide);
            outline.enabled = interactable.IsGazeHovered;
        }

        private void OnDisable()
        {
            interactable.IsGazeHovered.OnEntered.RemoveListener(Show);
            interactable.IsGazeHovered.OnExited.RemoveListener(Hide);
            outline.enabled = false;
        }

        private void Show(float timestamp) => outline.enabled = true;

        private void Hide(float timestamp) => outline.enabled = false;
    }
}
