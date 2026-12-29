using UnityEngine;

namespace FrcRl
{
    public enum CargoState { Free, Stored, InHub }

    /// <summary>What robots collect and score: the big balls of Rapid React, or a Note.</summary>
    [RequireComponent(typeof(Rigidbody), typeof(Collider))]
    public class Cargo : MonoBehaviour
    {
        [SerializeField] Alliance alliance;
        [Tooltip("Slowdown while rolling on carpet, m/s^2")]
        [SerializeField] float rollingDeceleration = 0.35f;
        [Tooltip("Most of its height a ball can keep in a bounce off the carpet")]
        [SerializeField] float bounceShare = 0.83f;
        [Tooltip("Extra height the carpet absorbs from every bounce, m. This is what brings small bounces to rest")]
        [SerializeField] float carpetLoss = 0.03f;

        Rigidbody body;
        Collider shape;
        Renderer visual;
        Transform home;
        float peak, lastRise;

        public Alliance Alliance => alliance;
        public virtual float Radius => FieldSpec.CargoRadius;
        /// <summary>Height of its middle above the floor while it lies there.</summary>
        public virtual float RestHeight => FieldSpec.CargoRadius;
        /// <summary>True if both alliances may use it. It then belongs to the one that had it last.</summary>
        public virtual bool IsAnyones => false;
        /// <summary>The only alliance that may pick it up: the one whose source put it out. Null if anybody may.</summary>
        public Alliance? KeptFor { get; set; }
        /// <summary>Points it was worth the last time it was scored.</summary>
        public int Worth { get; set; }
        public CargoState State { get; private set; } = CargoState.Free;
        public Rigidbody Body => body;
        /// <summary>World position at the end of the previous step, used to detect crossing a goal opening.</summary>
        public Vector3 PreviousPosition { get; private set; }
        /// <summary>The robot that last released this ball, and when, so an intake does not grab its own ejected ball.</summary>
        public Robot ReleasedBy { get; private set; }
        public float ReleasedAt { get; private set; } = float.NegativeInfinity;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            shape = GetComponent<Collider>();
            visual = GetComponentInChildren<Renderer>();
            home = transform.parent;
            PreviousPosition = transform.position;
            peak = transform.position.y;
        }

        public void SetAlliance(Alliance value) => alliance = value;

        public bool MayTake(Alliance side) => KeptFor == null || KeptFor == side;

        /// <summary>Puts the ball in play at a position and velocity.</summary>
        public virtual void Release(Vector3 position, Vector3 velocity, Robot releasedBy = null)
        {
            transform.SetParent(home, true);
            transform.SetPositionAndRotation(position, Quaternion.identity);
            body.position = position;
            body.rotation = Quaternion.identity;
            shape.enabled = true;
            if (visual) visual.enabled = true;
            body.isKinematic = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.zero;
            State = CargoState.Free;
            KeptFor = null;
            PreviousPosition = position;
            peak = position.y;
            lastRise = velocity.y;
            ReleasedBy = releasedBy;
            ReleasedAt = releasedBy ? Time.fixedTime : float.NegativeInfinity;
        }

        /// <summary>How high the ball has been since its last bounce, and how fast it was rising a step ago.</summary>
        public (float peak, float rise) Bounce => (peak, lastRise);

        /// <summary>For a copy of a match: puts the ball exactly where it is in the real one, in play.</summary>
        public virtual void Restore(Vector3 position, Vector3 velocity, Vector3 spin, (float peak, float rise) bounce)
        {
            if (State != CargoState.Free) Release(position, velocity);
            transform.position = position;
            body.position = position;
            body.interpolation = RigidbodyInterpolation.None;
            body.linearVelocity = velocity;
            body.angularVelocity = spin;
            PreviousPosition = position;
            (peak, lastRise) = bounce;
        }

        public virtual void Store(Transform slot)
        {
            Hold(CargoState.Stored, true);
            transform.SetParent(slot, false);
            transform.localPosition = Vector3.zero;
        }

        public void HoldInHub(Vector3 position)
        {
            Hold(CargoState.InHub, false);
            transform.SetParent(home, true);
            transform.position = position;
        }

        void Hold(CargoState state, bool visible)
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.interpolation = RigidbodyInterpolation.None;
            body.isKinematic = true;
            shape.enabled = false;
            if (visual) visual.enabled = visible;
            State = state;
            KeptFor = null;
        }

        public virtual void Step(float dt, float floorHeight)
        {
            PreviousPosition = body.position;
            LimitBounce(dt, floorHeight + RestHeight);
            if (body.IsSleeping() || body.position.y > floorHeight + RestHeight + 0.02f) return;

            Vector3 v = body.linearVelocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            if (speed < 1e-3f) return;
            float keep = Mathf.Max(0f, 1f - rollingDeceleration * dt / speed);
            body.linearVelocity = new Vector3(v.x * keep, v.y, v.z * keep);
            body.angularVelocity *= keep;
        }

        /// <summary>
        /// Keeps bounces shrinking. Gravity is added in steps, which gives each bounce a little extra
        /// speed. Large bounces hide it, but small ones would go on forever.
        /// </summary>
        void LimitBounce(float dt, float restHeight)
        {
            Vector3 v = body.linearVelocity;
            float y = body.position.y;
            peak = Mathf.Max(peak, y);
            if (lastRise < 0f && v.y > 0f && y < restHeight + 0.02f + 2f * v.y * dt)
            {
                float allowed = (peak - restHeight) * bounceShare - carpetLoss - (y - restHeight);
                v.y = Mathf.Min(v.y, allowed > 0f ? Mathf.Sqrt(2f * -Physics.gravity.y * allowed) : 0f);
                body.linearVelocity = v;
                peak = y;
            }
            lastRise = v.y;
        }
    }
}
