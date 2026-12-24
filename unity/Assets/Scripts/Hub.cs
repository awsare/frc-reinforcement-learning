using UnityEngine;

namespace FrcRl
{
    /// <summary>The shared hub. A ball scores when it drops fully through a goal's opening.</summary>
    public class Hub : MonoBehaviour
    {
        public bool CheckScored(Vector3 previousWorld, Vector3 currentWorld, out Goal goal)
        {
            Vector3 a = transform.InverseTransformPoint(previousWorld);
            Vector3 b = transform.InverseTransformPoint(currentWorld);
            goal = Goal.Upper;
            if (Crossed(a, b, FieldSpec.UpperRimHeight, FieldSpec.UpperRimRadius)) return true;
            goal = Goal.Lower;
            return Crossed(a, b, FieldSpec.LowerRimHeight, FieldSpec.LowerRimRadius);
        }

        static bool Crossed(Vector3 a, Vector3 b, float rimHeight, float rimRadius)
        {
            float plane = rimHeight - FieldSpec.CargoRadius; // top of the ball level with the rim
            if (a.y <= plane || b.y > plane) return false;
            Vector3 p = Vector3.Lerp(a, b, (a.y - plane) / (a.y - b.y));
            return p.x * p.x + p.z * p.z < rimRadius * rimRadius;
        }
    }
}
