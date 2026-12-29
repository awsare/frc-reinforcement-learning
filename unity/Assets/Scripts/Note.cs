using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// A foam ring from Crescendo. It flies edge first like a thrown disc and lies flat on the floor, where robots drive
    /// over it. It belongs to whoever picked it up last. One that comes out of a source is kept for that alliance until one
    /// of its robots has had it.
    /// </summary>
    public class Note : Cargo
    {
        const float TurnSpeed = 900f; // degrees per second
        const float FlatBelow = 0.4f; // metres above the floor where it levels out

        public override float Radius => CrescendoSpec.NoteRadius;
        public override float RestHeight => CrescendoSpec.NoteThickness * 0.5f + 0.001f;
        public override bool IsAnyones => true;

        public override void Release(Vector3 position, Vector3 velocity, Robot releasedBy = null)
        {
            base.Release(position, velocity, releasedBy);
            Turn(Attitude(position.y, velocity));
        }

        public override void Restore(Vector3 position, Vector3 velocity, Vector3 spin, (float peak, float rise) bounce)
        {
            base.Restore(position, velocity, spin, bounce);
            Turn(Attitude(position.y, velocity));
        }

        public override void Store(Transform slot)
        {
            base.Store(slot);
            transform.localRotation = Quaternion.identity;
        }

        public override void Step(float dt, float floorHeight)
        {
            base.Step(dt, floorHeight);
            if (Body.IsSleeping()) return;
            Quaternion goal = Attitude(Body.position.y - floorHeight, Body.linearVelocity);
            if (Quaternion.Angle(Body.rotation, goal) > 0.5f) Turn(Quaternion.RotateTowards(Body.rotation, goal, TurnSpeed * dt));
        }

        void Turn(Quaternion to)
        {
            Body.rotation = to;
            Body.angularVelocity = Vector3.zero;
        }

        /// <summary>In the air the flat side lines up with the way it flies.</summary>
        static Quaternion Attitude(float height, Vector3 velocity)
        {
            Vector3 along = new Vector3(velocity.x, 0f, velocity.z);
            if (along.magnitude < 0.5f) return Quaternion.identity;
            float climb = Mathf.Atan2(velocity.y, along.magnitude) * Mathf.Rad2Deg;
            if (velocity.y < 0f) climb *= Mathf.Clamp01(height / FlatBelow - 0.25f);
            return Quaternion.LookRotation(along) * Quaternion.Euler(-climb, 0f, 0f);
        }
    }
}
