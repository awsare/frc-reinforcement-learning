using System.Collections.Generic;
using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// The shared hub. A ball scores when it drops fully through a goal's opening, waits inside, then
    /// comes back out of a random exit: down a chute from the upper goal, along the floor from the lower.
    /// </summary>
    public class Hub : Goals
    {
        [Tooltip("Seconds a ball spends in the upper hub (manual: about 7)")] [SerializeField] float upperDelay = 7f;
        [Tooltip("Seconds a ball spends in the lower hub (manual: about 5)")] [SerializeField] float lowerDelay = 5f;
        [Tooltip("Random variation either way, seconds")] [SerializeField] float delayVariation = 1f;

        struct Waiting { public Cargo cargo; public Goal goal; public float left; }

        readonly List<Waiting> waiting = new List<Waiting>();

        public int Count => waiting.Count;

        public bool CheckScored(Vector3 previousWorld, Vector3 currentWorld, out Goal goal)
        {
            Vector3 a = transform.InverseTransformPoint(previousWorld);
            Vector3 b = transform.InverseTransformPoint(currentWorld);
            goal = Goal.Upper;
            if (Crossed(a, b, FieldSpec.UpperRimHeight, FieldSpec.UpperRimRadius)) return true;
            goal = Goal.Lower;
            return Crossed(a, b, FieldSpec.LowerRimHeight, FieldSpec.LowerRimRadius);
        }

        /// <summary>A ball counts for the alliance of its color, whoever shot it.</summary>
        public override bool CheckScored(Cargo ball, out Goal goal, out Alliance side)
        {
            side = ball.Alliance;
            return CheckScored(ball.PreviousPosition, ball.Body.position, out goal);
        }

        public override int Tally(Goal goal, Alliance side) => FieldSpec.Points(goal);

        public override Vector3 Target(Goal goal, Alliance side) => transform.position;

        public override float Flight(Vector3 from, Goal goal, Alliance side, RobotSpec spec, out float distance, out float up)
        {
            Vector3 toHub = transform.position - from;
            distance = new Vector2(toHub.x, toHub.z).magnitude;
            float rim = goal == Goal.Upper ? FieldSpec.UpperRimHeight : FieldSpec.LowerRimHeight;
            float rise = goal == Goal.Upper ? 0.35f + 0.12f * distance : 0.25f + 0.03f * distance;
            float start = from.y - transform.position.y;
            float apex = Mathf.Max(rim, start) + rise;
            float g = -Physics.gravity.y;
            up = Mathf.Sqrt(2f * g * (apex - start));
            return up / g + Mathf.Sqrt(2f * (apex - rim) / g);
        }

        static bool Crossed(Vector3 a, Vector3 b, float rimHeight, float rimRadius)
        {
            float plane = rimHeight - FieldSpec.CargoRadius; // top of the ball level with the rim
            if (a.y <= plane || b.y > plane) return false;
            Vector3 p = Vector3.Lerp(a, b, (a.y - plane) / (a.y - b.y));
            return p.x * p.x + p.z * p.z < rimRadius * rimRadius;
        }

        public override void Take(Cargo cargo, Goal goal, Field field)
        {
            waiting.RemoveAll(w => w.cargo == cargo);
            cargo.HoldInHub(transform.position);
            float delay = goal == Goal.Upper ? upperDelay : lowerDelay;
            waiting.Add(new Waiting { cargo = cargo, goal = goal, left = delay + delayVariation * (2f * field.Random01() - 1f) });
        }

        public override void Clear() => waiting.Clear();

        public override void Step(float dt, Field field)
        {
            for (int i = waiting.Count - 1; i >= 0; i--)
            {
                Waiting w = waiting[i];
                w.left -= dt;
                // A ball moved elsewhere by a reset or a test is no longer the hub's to release.
                if (w.cargo.State != CargoState.InHub || (w.left <= 0f && TryExit(w.cargo, w.goal, field)))
                {
                    waiting.RemoveAt(i);
                    continue;
                }
                waiting[i] = w;
            }
        }

        /// <summary>Tries the four exits starting from a random one. If all are blocked, the ball waits.</summary>
        bool TryExit(Cargo cargo, Goal goal, Field field)
        {
            int first = Mathf.Min(3, (int)(field.Random01() * 4f));
            for (int i = 0; i < 4; i++)
            {
                Quaternion turn = transform.rotation * Quaternion.Euler(0f, 45f + 90f * (first + i), 0f);
                Vector3 position = transform.position + turn * (goal == Goal.Upper ? new Vector3(0f, 2.05f, 0.62f) : new Vector3(0f, 0.123f, 1.52f));
                if (!field.IsClear(position, FieldSpec.CargoRadius)) continue;
                Vector3 push = goal == Goal.Upper ? new Vector3(0f, -0.15f, 0.8f) : new Vector3(0f, 0f, 1.4f);
                cargo.Release(position, turn * push);
                return true;
            }
            return false;
        }
    }
}
