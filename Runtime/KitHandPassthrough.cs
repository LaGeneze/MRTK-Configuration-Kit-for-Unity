using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using MixedReality.Toolkit;
using MixedReality.Toolkit.Subsystems;

namespace Remi.HoloKit
{
    /// <summary>
    /// Makes your hands hide the holograms behind them. A capsule is stretched along every finger bone (and a few across the palm)
    /// using MRTK's hand joints, so it works the same on HoloLens 2 and in the MRTK input simulator. The capsules write depth only
    /// (see Remi/DepthOccluder), so the real hand stays visible and anything virtual behind it disappears.
    /// Performance: ~60 tiny capsules for two hands, submitted in ONE instanced draw call, no GameObjects, no allocation per frame.
    /// </summary>
    [DisallowMultipleComponent]
    public class KitHandPassthrough : MonoBehaviour
    {
        [Tooltip("Depth-only occluder material (HoloKit/DepthOccluder).")]
        public Material material;

        [Tooltip("Optional tinted material, only used in the editor to SEE the capsules (the real hands are not drawn on the PC).")]
        public Material tint;

        [Tooltip("In the editor, draw the capsules with the tint so you can check them. Never on the headset.")]
        public bool tintInEditor;

        [Tooltip("Makes the occluder slightly fatter than the tracked joints (metres). Hides the ragged edge between virtual and real.")]
        [Range(0f, 0.01f)] public float padding = 0.003f;

        [Tooltip("Never thinner than this radius (metres), tracking joint radii can be very small.")]
        [Range(0.004f, 0.02f)] public float minRadius = 0.008f;

        private struct Bone
        {
            public TrackedHandJoint a, b;
            public float minRadius; // 0 = use the joints' own radius
            public Bone(TrackedHandJoint a, TrackedHandJoint b, float minRadius = 0f) { this.a = a; this.b = b; this.minRadius = minRadius; }
        }

        private static readonly Bone[] Bones = BuildBones();

        private static Bone[] BuildBones()
        {
            var list = new List<Bone>
            {
                // thumb
                new Bone(TrackedHandJoint.Wrist, TrackedHandJoint.ThumbMetacarpal, 0.014f),
                new Bone(TrackedHandJoint.ThumbMetacarpal, TrackedHandJoint.ThumbProximal, 0.012f),
                new Bone(TrackedHandJoint.ThumbProximal, TrackedHandJoint.ThumbDistal),
                new Bone(TrackedHandJoint.ThumbDistal, TrackedHandJoint.ThumbTip),
                // palm: thick central capsules + knuckle line
                new Bone(TrackedHandJoint.Wrist, TrackedHandJoint.Palm, 0.02f),
                new Bone(TrackedHandJoint.Palm, TrackedHandJoint.MiddleProximal, 0.02f),
                new Bone(TrackedHandJoint.IndexProximal, TrackedHandJoint.MiddleProximal, 0.013f),
                new Bone(TrackedHandJoint.MiddleProximal, TrackedHandJoint.RingProximal, 0.013f),
                new Bone(TrackedHandJoint.RingProximal, TrackedHandJoint.LittleProximal, 0.012f),
            };

            AddFinger(list, TrackedHandJoint.IndexMetacarpal, TrackedHandJoint.IndexProximal, TrackedHandJoint.IndexIntermediate, TrackedHandJoint.IndexDistal, TrackedHandJoint.IndexTip);
            AddFinger(list, TrackedHandJoint.MiddleMetacarpal, TrackedHandJoint.MiddleProximal, TrackedHandJoint.MiddleIntermediate, TrackedHandJoint.MiddleDistal, TrackedHandJoint.MiddleTip);
            AddFinger(list, TrackedHandJoint.RingMetacarpal, TrackedHandJoint.RingProximal, TrackedHandJoint.RingIntermediate, TrackedHandJoint.RingDistal, TrackedHandJoint.RingTip);
            AddFinger(list, TrackedHandJoint.LittleMetacarpal, TrackedHandJoint.LittleProximal, TrackedHandJoint.LittleIntermediate, TrackedHandJoint.LittleDistal, TrackedHandJoint.LittleTip);
            return list.ToArray();
        }

        private static void AddFinger(List<Bone> list, TrackedHandJoint meta, TrackedHandJoint prox, TrackedHandJoint inter, TrackedHandJoint dist, TrackedHandJoint tip)
        {
            list.Add(new Bone(TrackedHandJoint.Wrist, meta, 0.013f));
            list.Add(new Bone(meta, prox, 0.011f));
            list.Add(new Bone(prox, inter));
            list.Add(new Bone(inter, dist));
            list.Add(new Bone(dist, tip));
        }

        private Mesh capsule;
        private readonly Matrix4x4[] matrices = new Matrix4x4[128];

        void Awake()
        {
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule = tmp.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Destroy(tmp); else DestroyImmediate(tmp);
        }

        void LateUpdate()
        {
            Material drawn = Application.isEditor && tintInEditor && tint != null ? tint : material;
            if (drawn == null || capsule == null) return;

            IHandsAggregatorSubsystem hands = XRSubsystemHelpers.HandsAggregator;
            if (hands == null) return;

            int count = 0;
            count = AddHand(hands, XRNode.LeftHand, count);
            count = AddHand(hands, XRNode.RightHand, count);
            if (count == 0) return;

            Graphics.DrawMeshInstanced(capsule, 0, drawn, matrices, count, null, ShadowCastingMode.Off, false, gameObject.layer);
        }

        private int AddHand(IHandsAggregatorSubsystem hands, XRNode node, int count)
        {
            if (!hands.TryGetEntireHand(node, out IReadOnlyList<HandJointPose> joints) || joints.Count < (int)TrackedHandJoint.TotalJoints)
                return count;

            for (int i = 0; i < Bones.Length && count < matrices.Length; i++)
            {
                HandJointPose pa = joints[(int)Bones[i].a];
                HandJointPose pb = joints[(int)Bones[i].b];
                Vector3 a = pa.Position, b = pb.Position;
                if (a == Vector3.zero || b == Vector3.zero) continue; // untracked joint

                Vector3 axis = b - a;
                float length = axis.magnitude;
                if (length < 1e-4f) continue;

                float radius = Mathf.Max(Mathf.Max(pa.Radius, pb.Radius), Mathf.Max(Bones[i].minRadius, minRadius)) + padding;
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, axis / length);
                // Unity's capsule is 2 tall with radius 0.5: x/z scale = diameter, y scale = half the total length.
                Vector3 scale = new Vector3(radius * 2f, (length + radius * 2f) * 0.5f, radius * 2f);
                matrices[count++] = Matrix4x4.TRS((a + b) * 0.5f, rot, scale);
            }
            return count;
        }
    }
}
