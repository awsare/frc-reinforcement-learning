using UnityEngine;

namespace FrcRl
{
    public enum CargoState { Free, Stored, InHub }

    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public class Cargo : MonoBehaviour
    {
        [SerializeField] Alliance alliance;
        [Tooltip("Slowdown while rolling on carpet, m/s^2")]
        [SerializeField] float rollingDeceleration = 0.35f;

        Rigidbody body;
        SphereCollider sphere;
        Renderer visual;
        Transform home;

        public Alliance Alliance => alliance;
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
            sphere = GetComponent<SphereCollider>();
            visual = GetComponentInChildren<Renderer>();
            home = transform.parent;
            PreviousPosition = transform.position;
        }

        public void SetAlliance(Alliance value) => alliance = value;

        /// <summary>Puts the ball in play at a position and velocity.</summary>
        public void Release(Vector3 position, Vector3 velocity, Robot releasedBy = null)
        {
            transform.SetParent(home, true);
            transform.SetPositionAndRotation(position, Quaternion.identity);
            body.position = position;
            body.rotation = Quaternion.identity;
            sphere.enabled = true;
            visual.enabled = true;
            body.isKinematic = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.zero;
            State = CargoState.Free;
            PreviousPosition = position;
            ReleasedBy = releasedBy;
            ReleasedAt = releasedBy ? Time.fixedTime : float.NegativeInfinity;
        }

        public void Store(Transform slot)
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
            sphere.enabled = false;
            visual.enabled = visible;
            State = state;
        }

        public void Step(float dt, float floorHeight)
        {
            PreviousPosition = body.position;
            if (body.IsSleeping() || body.position.y > floorHeight + FieldSpec.CargoRadius + 0.02f) return;

            Vector3 v = body.linearVelocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            if (speed < 1e-3f) return;
            float keep = Mathf.Max(0f, 1f - rollingDeceleration * dt / speed);
            body.linearVelocity = new Vector3(v.x * keep, v.y, v.z * keep);
            body.angularVelocity *= keep;
        }
    }
}
