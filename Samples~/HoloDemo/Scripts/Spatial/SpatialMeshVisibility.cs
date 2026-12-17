using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace HoloDemo
{
    /// <summary>
    /// Shows or hides the scanned room mesh. Hidden meshes keep their colliders.
    /// </summary>
    public class SpatialMeshVisibility : MonoBehaviour
    {
        [SerializeField]
        private ARMeshManager meshManager;

        [SerializeField]
        private bool visible;

        private const float RefreshSeconds = 0.25f;
        private float nextRefresh;

        public void Show() => SetVisible(true);

        public void Hide() => SetVisible(false);

        private void SetVisible(bool value)
        {
            visible = value;
            nextRefresh = 0f;
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh)
            {
                return;
            }
            nextRefresh = Time.unscaledTime + RefreshSeconds;

            // New mesh chunks appear while scanning, so the setting is re-applied periodically.
            foreach (MeshFilter mesh in meshManager.meshes)
            {
                if (mesh != null && mesh.TryGetComponent(out MeshRenderer meshRenderer))
                {
                    meshRenderer.enabled = visible;
                }
            }
        }
    }
}
