using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Remi.HoloKit
{
    /// <summary>
    /// Makes an object "passthrough": it draws nothing, but it still hides every hologram behind it, so on a HoloLens you see the REAL
    /// world through it (the shader writes depth and no colour). Typical uses: the scanned room mesh (real walls and furniture hide
    /// holograms placed behind them), a hole in a virtual floor, a window onto the real room, your hands (see KitHandPassthrough).
    ///
    /// Add it from the kit window (HoloLens > MRTK Configuration Kit > Passthrough) on the selected objects: it remembers the original materials so
    /// "Restore" brings them back. In the editor the object is drawn with a pink tint so you can still see and select it
    /// (<see cref="tintInEditor"/>); on the headset it is invisible.
    /// </summary>
    [AddComponentMenu("HoloLens/Kit Passthrough")]
    public class KitPassthrough : MonoBehaviour
    {
        [Serializable]
        public struct Saved
        {
            public Renderer renderer;
            public Material[] materials;
            public ShadowCastingMode shadows;
            public bool receiveShadows;
        }

        [Tooltip("Depth-only material: invisible, hides holograms behind it.")]
        public Material occluder;

        [Tooltip("Pink see-through material, so the object can be seen in the editor.")]
        public Material tint;

        [Tooltip("Draw the pink tint while you work in the editor (Scene view and Play mode on the PC). The headset always gets the invisible one.")]
        public bool tintInEditor = true;

        [Tooltip("What the renderers were before, for Restore.")]
        public Saved[] originals = new Saved[0];

        private void OnEnable() => Apply(Application.isEditor && tintInEditor && tint != null ? tint : occluder);

        /// <summary>Puts one material on every renderer of the list (all their slots) and stops them casting / receiving shadows.</summary>
        public void Apply(Material material)
        {
            if (material == null)
            {
                return;
            }

            foreach (Saved saved in originals)
            {
                if (saved.renderer == null)
                {
                    continue;
                }

                var slots = new Material[Mathf.Max(1, saved.materials != null ? saved.materials.Length : 1)];
                for (int i = 0; i < slots.Length; i++)
                {
                    slots[i] = material;
                }
                saved.renderer.sharedMaterials = slots;
                saved.renderer.shadowCastingMode = ShadowCastingMode.Off;
                saved.renderer.receiveShadows = false;
            }
        }

        /// <summary>Puts the original materials and shadow settings back. Does not remove the component.</summary>
        public void RestoreOriginals()
        {
            foreach (Saved saved in originals)
            {
                if (saved.renderer == null)
                {
                    continue;
                }
                saved.renderer.sharedMaterials = saved.materials;
                saved.renderer.shadowCastingMode = saved.shadows;
                saved.renderer.receiveShadows = saved.receiveShadows;
            }
        }
    }
}
