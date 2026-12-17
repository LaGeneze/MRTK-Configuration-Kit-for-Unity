using System.Collections;
using MixedReality.Toolkit;
using MixedReality.Toolkit.Subsystems;
using UnityEngine;
using UnityEngine.Events;

namespace HoloDemo
{
    /// <summary>
    /// Binds one spoken keyword to a UnityEvent through MRTK's keyword recognition subsystem
    /// (on HoloLens 2 this is the on-device Windows recognizer, which works offline).
    /// Add one component per command.
    /// </summary>
    public class VoiceCommand : MonoBehaviour
    {
        [SerializeField]
        private string keyword = "stop";

        [SerializeField]
        private UnityEvent onRecognized = new UnityEvent();

        private const float SubsystemTimeoutSeconds = 10f;
        private UnityEvent keywordEvent;

        public string Keyword => keyword;

        public UnityEvent OnRecognized => onRecognized;

        private void OnEnable() => StartCoroutine(Register());

        private void OnDisable()
        {
            StopAllCoroutines();
            keywordEvent?.RemoveListener(HandleKeyword);
            keywordEvent = null;
        }

        private IEnumerator Register()
        {
            // The subsystem starts during app load, so it may not be running on the first frame.
            float deadline = Time.unscaledTime + SubsystemTimeoutSeconds;
            KeywordRecognitionSubsystem subsystem = XRSubsystemHelpers.GetFirstRunningSubsystem<KeywordRecognitionSubsystem>();
            while (subsystem == null && Time.unscaledTime < deadline)
            {
                yield return null;
                subsystem = XRSubsystemHelpers.GetFirstRunningSubsystem<KeywordRecognitionSubsystem>();
            }

            if (subsystem == null)
            {
                Debug.LogWarning($"No keyword recognition subsystem is running; \"{keyword}\" will not be heard.", this);
                yield break;
            }

            keywordEvent = subsystem.CreateOrGetEventForKeyword(keyword);
            keywordEvent.AddListener(HandleKeyword);
        }

        private void HandleKeyword()
        {
            Debug.Log($"Voice command recognized: {keyword}", this);
            onRecognized.Invoke();
        }
    }
}
