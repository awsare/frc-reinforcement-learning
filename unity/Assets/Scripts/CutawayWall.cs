using UnityEngine;

namespace FrcRl
{
    /// <summary>Wall visuals the follow camera hides while it is behind them, so they do not cover the robot.</summary>
    public class CutawayWall : MonoBehaviour
    {
        [Tooltip("A point on the face of the wall and the direction into the field, relative to the field")]
        [SerializeField] Vector3 face, inward;

        public bool Hidden { get; private set; }

        public void Configure(Vector3 point, Vector3 intoField)
        {
            face = point;
            inward = intoField;
        }

        public bool IsInFrontOf(Vector3 camera) => Vector3.Dot(transform.parent.InverseTransformPoint(camera) - face, inward) < 0f;

        public void SetHidden(bool hidden)
        {
            if (hidden == Hidden) return;
            Hidden = hidden;
            foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = !hidden;
        }
    }
}
