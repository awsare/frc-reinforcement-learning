using UnityEngine;

namespace FrcRl
{
    /// <summary>Draws the climbing arms. One pair holds the current rung while the other reaches for the next.</summary>
    public class ClimberArms : MonoBehaviour
    {
        [SerializeField] Climber climber;
        [Tooltip("Two pairs, holding left and right then reaching left and right. Each has a tube one metre long, then a hook")]
        [SerializeField] Transform[] arms;

        const float ArmX = 0.27f, AnchorHeight = 0.66f;
        bool stowed;

        public void Configure(Climber target, Transform[] parts)
        {
            climber = target;
            arms = parts;
            Stow();
        }

        void LateUpdate()
        {
            if (!climber.OffFloor)
            {
                if (!stowed) Stow();
                return;
            }
            stowed = false;
            bool climbing = climber.State == ClimbState.Climbing;
            float reach = climbing ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.28f, climber.Progress)) : 0f;
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? -ArmX : ArmX;
                Vector3 anchor = new Vector3(x, AnchorHeight, 0f);
                Place(arms[side], anchor, climber.Rung == Rung.None ? Rest(x) : HookOn(climber.Rung, x));
                Place(arms[2 + side], anchor, climbing ? Vector3.Lerp(Rest(x), HookOn(climber.Goal, x), reach) : Rest(x));
            }
        }

        void Stow()
        {
            stowed = true;
            for (int i = 0; i < arms.Length; i++)
            {
                float x = i % 2 == 0 ? -ArmX : ArmX;
                Place(arms[i], new Vector3(x, 0.2f, 0f), Rest(x));
            }
        }

        static Vector3 Rest(float x) => new Vector3(x, 0.78f, 0f);

        /// <summary>The point on a rung straight across from one arm, in robot space.</summary>
        Vector3 HookOn(Rung rung, float x)
        {
            Transform field = climber.Hangar == null ? null : climber.transform.parent;
            Vector3 onRung = climber.Hangar.Point(FieldSpec.RungFromWall(rung), Hangar.LaneFromRail(climber.Lane), FieldSpec.RungHeight(rung));
            Vector3 local = climber.transform.InverseTransformPoint(field ? field.TransformPoint(onRung) : onRung);
            local.x = x;
            return local;
        }

        static void Place(Transform arm, Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            arm.localPosition = from;
            arm.localRotation = Quaternion.LookRotation(Vector3.Cross(Vector3.right, d), d);
            arm.GetChild(0).localScale = new Vector3(1f, d.magnitude, 1f);
            arm.GetChild(1).localPosition = Vector3.up * d.magnitude;
        }
    }
}
