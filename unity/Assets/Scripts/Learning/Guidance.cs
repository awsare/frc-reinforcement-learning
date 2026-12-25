using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Early help for one robot: a little reward for closing in on the nearest cargo it could collect, or for
    /// closing in on and turning toward the hub once it has something to shoot. Moving away costs the same, so
    /// going back and forth earns nothing. Turning toward cargo earns nothing either: which ball is nearest
    /// keeps changing, so a robot could collect that reward by just swinging around. Shots earn by how well they are aimed, or robots fire every ball the
    /// moment they have it. Training fades this out so that it does not shape the final play.
    /// </summary>
    public class Guidance
    {
        const float PerMetre = 0.02f, PerHalfTurn = 0.1f, PerShot = 0.15f;
        const float WideMiss = 1.5f; // metres from the middle of the hub at which a shot earns nothing
        const float CloseEnough = 4f; // no pull closer to the hub than this: where to shoot from is up to the policy

        readonly Robot robot;
        Cargo target;
        bool tracking, loaded;
        float distance, angle;

        public Guidance(Robot robot) => this.robot = robot;

        public void Forget() => tracking = false;

        /// <summary>Reward for what changed since the last call.</summary>
        public float Step()
        {
            bool wasTracking = tracking, wasLoaded = loaded;
            Cargo lastTarget = target;
            float lastDistance = distance, lastAngle = angle;

            tracking = !robot.Climber.OffFloor && Look();
            if (!tracking || !wasTracking || loaded != wasLoaded || target != lastTarget) return 0f;
            return PerMetre * (lastDistance - distance) + (loaded ? PerHalfTurn * (lastAngle - angle) / 180f : 0f);
        }

        /// <summary>Reward for a shot, from how far off the middle of the hub it is heading. A wild one can cost up to a share of a good one.</summary>
        public float Shot(Cargo ball, float wildCost) =>
            ball.Alliance == robot.Alliance ? PerShot * Mathf.Clamp(1f - Miss(ball) / WideMiss, -wildCost, 1f) : 0f;

        /// <summary>How far off the middle of the hub a shot is heading, in metres.</summary>
        public float Miss(Cargo ball)
        {
            Vector3 way = robot.Field.Hub.transform.position - ball.Body.position, heading = ball.Body.linearVelocity;
            way.y = heading.y = 0f;
            return (heading.normalized * way.magnitude - way).magnitude;
        }

        bool Look()
        {
            loaded = false;
            target = null;
            foreach (Cargo c in robot.Held) loaded |= c.Alliance == robot.Alliance;
            Vector3 here = robot.Body.position, to = robot.Field.Hub.transform.position;
            if (!loaded)
            {
                float nearest = float.MaxValue;
                foreach (Cargo c in robot.Field.Cargo)
                {
                    if (c.State != CargoState.Free || c.Alliance != robot.Alliance) continue;
                    Vector3 p = c.Body.position;
                    float d = (p.x - here.x) * (p.x - here.x) + (p.z - here.z) * (p.z - here.z);
                    if (d >= nearest) continue;
                    nearest = d;
                    target = c;
                    to = p;
                }
                if (!target) return false;
            }
            Vector3 way = to - here;
            way.y = 0f;
            distance = loaded ? Mathf.Max(CloseEnough, way.magnitude) : way.magnitude;
            angle = Vector3.Angle(robot.Body.rotation * Vector3.forward, way);
            return true;
        }
    }
}
