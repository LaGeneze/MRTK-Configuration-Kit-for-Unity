using System;
using System.Collections;
using System.IO;
using System.Text;
using MixedReality.Toolkit;
using MixedReality.Toolkit.SpatialManipulation;
using MixedReality.Toolkit.Subsystems;
using MixedReality.Toolkit.UX;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace Remi.HoloKit
{
    /// <summary>
    /// A small developer panel for the headset. Say "Debug" (or press F1 in the editor) to show or hide it. It follows your head lazily,
    /// at arm's length, and shows: frame rate and the slowest recent frame, CPU / GPU time, memory, slow frames ("hitches", also written to
    /// hitches.txt in the app's LocalState folder) and whether the hands and the eyes are tracked.
    ///
    /// The voice command goes through MRTK's keyword recognition subsystem, which shares the microphone with the rest of the app. If your
    /// app uses its own KeywordRecognizer, untick <see cref="listenForVoice"/> and call <see cref="Toggle"/> yourself.
    /// The small button is optional (<see cref="showButton"/>): leave it off for a clean app, the voice command still works.
    /// </summary>
    [AddComponentMenu("HoloLens/Kit Debug Panel")]
    public class KitDebugPanel : MonoBehaviour
    {
        public static KitDebugPanel Instance { get; private set; }

        [Tooltip("Show a small DBG button that opens the panel. Off = only the voice command (and F1 in the editor).")]
        public bool showButton;

        [Tooltip("Listen for the keyword with MRTK's keyword recognition. Turn off if your app has its own KeywordRecognizer.")]
        public bool listenForVoice = true;

        public string voiceKeyword = "Debug";

        [Tooltip("A frame longer than this (seconds) counts as a hitch.")]
        public float hitchSeconds = 0.12f;

        public float distance = 0.6f;
        public float canvasScale = 0.0004f;

        private GameObject panel;
        private TextMeshProUGUI body;
        private bool open;
        private float nextRefresh;
        private readonly float[] frames = new float[120];
        private int frameIndex;
        private int hitchCount;
        private float worstHitch;
        private string lastHitch = "none";
        private readonly FrameTiming[] timings = new FrameTiming[1];
        private UnityEvent keywordEvent;

        void Awake()
        {
            Instance = this;
        }

        void OnEnable()
        {
            if (listenForVoice)
            {
                StartCoroutine(RegisterVoice());
            }
        }

        void OnDisable()
        {
            StopAllCoroutines();
            keywordEvent?.RemoveListener(Toggle);
            keywordEvent = null;
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        void Start()
        {
            BuildUi();
            SetOpen(false);
        }

        public void Toggle() => SetOpen(!open);

        public void SetOpen(bool value)
        {
            open = value;
            if (panel != null)
            {
                panel.SetActive(value);
            }
            nextRefresh = 0f;
        }

        private IEnumerator RegisterVoice()
        {
            // The subsystem starts while the app loads, so it may not be running on the first frame.
            float deadline = Time.unscaledTime + 10f;
            KeywordRecognitionSubsystem subsystem = XRSubsystemHelpers.GetFirstRunningSubsystem<KeywordRecognitionSubsystem>();
            while (subsystem == null && Time.unscaledTime < deadline)
            {
                yield return null;
                subsystem = XRSubsystemHelpers.GetFirstRunningSubsystem<KeywordRecognitionSubsystem>();
            }

            if (subsystem == null)
            {
                Debug.LogWarning("KitDebugPanel: no keyword recognition subsystem is running, so \"" + voiceKeyword + "\" will not be heard.", this);
                yield break;
            }

            keywordEvent = subsystem.CreateOrGetEventForKeyword(voiceKeyword);
            keywordEvent.AddListener(Toggle);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            frames[frameIndex] = dt;
            frameIndex = (frameIndex + 1) % frames.Length;

            if (dt >= hitchSeconds)
            {
                hitchCount++;
                worstHitch = Mathf.Max(worstHitch, dt);
                lastHitch = (dt * 1000f).ToString("0") + " ms at " + Time.realtimeSinceStartup.ToString("0") + " s";
                WriteHitch(dt);
            }

#if UNITY_EDITOR
            if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
            {
                Toggle();
            }
#endif
            if (!open || Time.unscaledTime < nextRefresh || body == null)
            {
                return;
            }
            nextRefresh = Time.unscaledTime + 0.25f;
            body.text = BuildText();
        }

        private void WriteHitch(float seconds)
        {
            try
            {
                File.AppendAllText(Path.Combine(Application.persistentDataPath, "hitches.txt"),
                    DateTime.Now.ToString("HH:mm:ss") + "  " + (seconds * 1000f).ToString("0") + " ms  (app time " + Time.realtimeSinceStartup.ToString("0.0") + " s)\n");
            }
            catch (Exception)
            {
                // a log must never break the app
            }
        }

        private string BuildText()
        {
            float sum = 0f, max = 0f;
            for (int i = 0; i < frames.Length; i++)
            {
                sum += frames[i];
                max = Mathf.Max(max, frames[i]);
            }
            float avg = sum / frames.Length;
            float fps = avg > 0f ? 1f / avg : 0f;

            string cpu = "n/a", gpu = "n/a";
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
            {
                if (timings[0].cpuMainThreadFrameTime > 0) cpu = timings[0].cpuMainThreadFrameTime.ToString("0.0");
                if (timings[0].gpuFrameTime > 0) gpu = timings[0].gpuFrameTime.ToString("0.0");
            }

            var sb = new StringBuilder(400);
            sb.Append("<b>DEBUG</b>   ").Append(KitAppInfo.Label).Append("   say \"").Append(voiceKeyword).Append("\" to close\n");
            sb.Append("FPS ").Append(Colored(fps, 55f, 40f, fps.ToString("0"))).Append("   slowest frame ").Append((max * 1000f).ToString("0")).Append(" ms   average ").Append((avg * 1000f).ToString("0.0")).Append(" ms\n");
            sb.Append("CPU main ").Append(cpu).Append(" ms   GPU ").Append(gpu).Append(" ms\n");
            sb.Append("Memory ").Append((UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576f).ToString("0")).Append(" MB\n");
            sb.Append("Slow frames (> ").Append((hitchSeconds * 1000f).ToString("0")).Append(" ms): ").Append(hitchCount > 0 ? "<color=#f66>" + hitchCount + "</color>" : "<color=#6f6>0</color>")
              .Append("   last: ").Append(lastHitch).Append('\n');
            sb.Append("Hands: left ").Append(HandState(XRNode.LeftHand)).Append("   right ").Append(HandState(XRNode.RightHand)).Append('\n');
            sb.Append("Eye tracking: ").Append(EyeState());
            return sb.ToString();
        }

        private static string Colored(float value, float good, float warn, string text)
        {
            string color = value >= good ? "#6f6" : value >= warn ? "#fd5" : "#f66";
            return "<color=" + color + ">" + text + "</color>";
        }

        private static string HandState(XRNode node)
        {
            var hands = XRSubsystemHelpers.HandsAggregator;
            if (hands == null) return "<color=#f66>no subsystem</color>";
            return hands.TryGetJoint(TrackedHandJoint.Palm, node, out _) ? "<color=#6f6>tracked</color>" : "<color=#aaa>not seen</color>";
        }

        private static string EyeState()
        {
            var devices = new System.Collections.Generic.List<UnityEngine.XR.InputDevice>();
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.EyeTracking, devices);
            return devices.Count > 0 ? "<color=#6f6>eye tracker found</color>" : "<color=#aaa>none (gaze follows the head)</color>";
        }

        // ------------------------------------------------------------------ UI, built from code (no prefab to keep)

        private void BuildUi()
        {
            GameObject root = new GameObject("KitDebugPanel_UI");
            root.transform.SetParent(transform, false);

            SolverHandler handler = root.AddComponent<SolverHandler>();
            handler.TrackedTargetType = TrackedObjectType.Head;
            Follow follow = root.AddComponent<Follow>();
            follow.OrientationType = SolverOrientationType.FaceTrackedObject;
            follow.MinDistance = distance - 0.1f;
            follow.DefaultDistance = distance;
            follow.MaxDistance = distance + 0.15f;
            follow.MaxViewHorizontalDegrees = 30f;
            follow.MaxViewVerticalDegrees = 18f;
            follow.AngularClampMode = Follow.AngularClampType.ViewDegrees;
            follow.IgnoreReferencePitchAndRoll = true;
            follow.PitchOffset = -20f;
            follow.Smoothing = true;
            follow.MoveLerpTime = 0.9f;
            follow.RotateLerpTime = 0.7f;

            const float width = 640f, height = 300f;
            panel = NewCanvas(root.transform, "Panel", new Vector2(width, height));
            panel.transform.localPosition = new Vector3(0.03f, 0.02f, 0f);

            Image background = Child(panel, "Background").AddComponent<Image>();
            background.color = new Color(0.03f, 0.04f, 0.07f, 0.9f);
            background.raycastTarget = false;
            Stretch((RectTransform)background.transform);

            body = Child(panel, "Body").AddComponent<TextMeshProUGUI>();
            body.fontSize = 21f;
            body.color = Color.white;
            body.richText = true;
            body.raycastTarget = false;
            body.alignment = TextAlignmentOptions.TopLeft;
            body.textWrappingMode = TextWrappingModes.NoWrap;
            RectTransform rt = (RectTransform)body.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(18f, 80f);
            rt.offsetMax = new Vector2(-18f, -14f);

            MakeButton(panel, "Close", new Vector2(-width * 0.5f + 80f, -height * 0.5f + 40f), new Vector2(120f, 56f), () => SetOpen(false));

            if (showButton)
            {
                GameObject opener = NewCanvas(root.transform, "Opener", new Vector2(130f, 64f));
                opener.transform.localPosition = new Vector3(-0.16f, -0.07f, 0f);
                MakeButton(opener, "DBG", Vector2.zero, new Vector2(130f, 64f), Toggle);
            }
        }

        private GameObject NewCanvas(Transform parent, string objectName, Vector2 size)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * canvasScale;
            return go;
        }

        private static GameObject Child(GameObject parent, string objectName)
        {
            GameObject go = new GameObject(objectName, typeof(RectTransform));
            go.transform.SetParent(parent.transform, false);
            return go;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private void MakeButton(GameObject canvas, string label, Vector2 position, Vector2 size, Action onPress)
        {
            GameObject go = Child(canvas, "Btn_" + label);
            RectTransform rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.anchoredPosition = position;

            GameObject visual = Child(go, "Visual");
            Stretch((RectTransform)visual.transform);
            Image image = visual.AddComponent<Image>();
            image.color = new Color(0.16f, 0.22f, 0.38f, 1f);
            image.raycastTarget = false;

            TextMeshProUGUI text = Child(visual, "Label").AddComponent<TextMeshProUGUI>();
            Stretch((RectTransform)text.transform);
            text.text = label;
            text.fontSize = 22f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.raycastTarget = false;

            // a collider a bit larger than the button, so a finger or a far pinch does not have to be exact
            BoxCollider collider = go.AddComponent<BoxCollider>();
            collider.size = new Vector3(size.x * 1.1f, size.y * 1.15f, 70f);
            collider.center = new Vector3(0f, 0f, 12f);

            PressableButton button = go.AddComponent<PressableButton>();
            button.DistanceSpaceMode = PressableButton.SpaceMode.Local;
            button.StartPushPlane = -20f;
            button.EndPushPlane = -2f;

            float last = -10f;
            Action fire = () =>
            {
                if (Time.unscaledTime - last < 0.4f) return;
                last = Time.unscaledTime;
                onPress?.Invoke();
            };
            button.OnClicked.AddListener(() => fire());
            // a far pinch (eye or hand ray + pinch) is not a "poke": react to the selection itself
            button.selectEntered.AddListener(args => { if (!(args.interactorObject is IPokeInteractor)) fire(); });
        }
    }
}
