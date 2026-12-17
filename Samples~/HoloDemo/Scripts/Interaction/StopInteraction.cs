using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace HoloDemo
{
    /// <summary>
    /// Forces the user to let go of the listed objects and says so. Wired to the "stop" voice command.
    /// </summary>
    public class StopInteraction : MonoBehaviour
    {
        [SerializeField]
        private XRBaseInteractable[] targets;

        [SerializeField]
        private NotificationDisplay notification;

        public void Stop()
        {
            int released = 0;
            foreach (XRBaseInteractable target in targets)
            {
                if (target != null && target.isSelected)
                {
                    target.interactionManager.CancelInteractableSelection((IXRSelectInteractable)target);
                    released++;
                }
            }

            notification.Show(released > 0 ? "STOP - object released" : "STOP heard");
        }
    }
}
