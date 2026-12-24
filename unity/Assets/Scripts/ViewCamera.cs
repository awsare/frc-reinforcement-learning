using UnityEngine;
using UnityEngine.InputSystem;

namespace FrcRl
{
    /// <summary>Press C to switch between the angled view and straight down.</summary>
    [RequireComponent(typeof(Camera))]
    public class ViewCamera : MonoBehaviour
    {
        public static readonly Vector3 AngledPosition = new Vector3(0f, 10.5f, -10.5f);
        public static readonly Quaternion AngledRotation = Quaternion.Euler(47f, 0f, 0f);
        public static readonly Vector3 TopPosition = new Vector3(0f, 14f, 0f);
        public static readonly Quaternion TopRotation = Quaternion.Euler(90f, 0f, 0f);

        bool top;

        void Update()
        {
            if (Keyboard.current == null || !Keyboard.current.cKey.wasPressedThisFrame) return;
            top = !top;
            transform.SetPositionAndRotation(top ? TopPosition : AngledPosition, top ? TopRotation : AngledRotation);
        }
    }
}
