using System.Collections;
using TMPro;
using UnityEngine;

namespace HoloDemo
{
    /// <summary>
    /// Shows a short message for a few seconds.
    /// </summary>
    public class NotificationDisplay : MonoBehaviour
    {
        [SerializeField]
        private TMP_Text label;

        [SerializeField]
        private float duration = 2f;

        private Coroutine hideRoutine;

        private void Awake() => label.gameObject.SetActive(false);

        public void Show(string message)
        {
            label.text = message;
            label.gameObject.SetActive(true);

            if (hideRoutine != null)
            {
                StopCoroutine(hideRoutine);
            }
            hideRoutine = StartCoroutine(HideAfterDelay());
        }

        private IEnumerator HideAfterDelay()
        {
            yield return new WaitForSeconds(duration);
            label.gameObject.SetActive(false);
        }
    }
}
