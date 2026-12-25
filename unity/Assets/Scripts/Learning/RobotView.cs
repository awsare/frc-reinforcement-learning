using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Turns the field into the numbers a policy sees. Directions are in the robot's own frame (sideways,
    /// forward) and its place on the field is measured from its own alliance's end, so one policy can play
    /// any robot on either side. Values are scaled to roughly -1 to 1.
    /// </summary>
    public static class RobotView
    {
        public const int SelfSize = 45, OtherSize = 14, CargoSize = 9;
        public const int MaxOthers = 5, MaxCargo = 2 * FieldSpec.CargoPerAlliance;

        const float FarAway = 8f, Fast = 5f, PinLimit = 5f, BigLead = 50f;

        /// <summary>The robot itself and the state of the match.</summary>
        public static void Self(Robot robot, float[] into)
        {
            int n = 0;
            void Put(float value) => into[n++] = value;
            void Flag(bool value) => into[n++] = value ? 1f : 0f;

            Field field = robot.Field;
            Match match = field.Match;
            Alliance us = robot.Alliance, them = Opponent(us);
            Quaternion toOwn = ToOwnFrame(robot);
            Vector3 here = Place(robot);
            Vector3 forward = robot.Body.rotation * Vector3.forward;
            float end = us == Alliance.Blue ? 1f : -1f; // red sees the field turned half way round

            Put(end * here.x / FieldSpec.HalfLength);
            Put(end * here.z / FieldSpec.HalfWidth);
            Put(end * forward.x);
            Put(end * forward.z);
            Vector3 velocity = toOwn * robot.Body.linearVelocity;
            Put(velocity.x / Fast);
            Put(velocity.z / Fast);
            Put(robot.Body.angularVelocity.y / robot.Spec.maxYawRate);
            Bearing(toOwn * -here, into, ref n); // the hub is at the centre

            for (int i = 0; i < 2; i++) // next to be shot first
            {
                Flag(i < robot.Held.Count && robot.Held[i].Alliance == us);
                Flag(i < robot.Held.Count && robot.Held[i].Alliance != us);
            }
            Flag(robot.ShooterReady);

            float pinning = 0f, pinned = 0f;
            foreach (Robot r in field.Robots)
            {
                if (r.Alliance == us) continue;
                pinning = Mathf.Max(pinning, PinCount(field, robot, r));
                pinned = Mathf.Max(pinned, PinCount(field, r, robot));
            }
            Put(pinning);
            Put(pinned);
            Flag(robot.OnOwnLaunchPad);

            Climber climber = robot.Climber;
            for (int i = 0; i < 4; i++) Flag((int)climber.State == i);
            for (int i = 0; i < 5; i++) Flag((int)climber.Rung == i);
            Put(climber.State == ClimbState.Climbing ? climber.Progress : 0f);
            Flag(climber.Awarded);
            Flag(field.HangarFor(us).Contains(here));
            Flag(field.HangarFor(them).Contains(here));

            Put(match.TimeLeft / match.Length);
            Flag(match.IsEndgame);
            Put(Mathf.Clamp((match.Total(us) - match.Total(them)) / BigLead, -2f, 2f));
            int ours = 0, theirs = 0;
            foreach (Cargo c in field.Cargo)
            {
                if (c.State != CargoState.InHub) continue;
                if (c.Alliance == us) ours++;
                else theirs++;
            }
            Put(ours / (float)FieldSpec.CargoPerAlliance);
            Put(theirs / (float)FieldSpec.CargoPerAlliance);
            for (int lane = 0; lane < Hangar.LaneCount; lane++)
                for (Rung rung = Rung.Low; rung <= Rung.Traversal; rung++)
                    Flag(field.HangarFor(us).IsFree(lane, rung, robot));
        }

        /// <summary>Another robot, as seen by this one.</summary>
        public static void Other(Robot robot, Robot other, float[] into)
        {
            int n = 0;
            Quaternion toOwn = ToOwnFrame(robot);
            Bearing(toOwn * (Place(other) - Place(robot)), into, ref n);
            Vector3 forward = toOwn * (other.Body.rotation * Vector3.forward);
            Vector3 velocity = toOwn * other.Body.linearVelocity;
            into[n++] = forward.x;
            into[n++] = forward.z;
            into[n++] = velocity.x / Fast;
            into[n++] = velocity.z / Fast;
            into[n++] = other.Alliance == robot.Alliance ? 1f : 0f;
            int ours = 0;
            foreach (Cargo c in other.Held) if (c.Alliance == robot.Alliance) ours++;
            into[n++] = ours * 0.5f;
            into[n++] = (other.Held.Count - ours) * 0.5f;
            into[n++] = other.Climber.OffFloor ? 1f : 0f;
            into[n++] = other.OnOwnLaunchPad ? 1f : 0f;
            into[n++] = robot.Field.HangarFor(other.Alliance).Contains(Place(other)) ? 1f : 0f;
        }

        /// <summary>A loose ball, as seen by this robot.</summary>
        public static void Ball(Robot robot, Cargo ball, float[] into)
        {
            int n = 0;
            Quaternion toOwn = ToOwnFrame(robot);
            Vector3 there = robot.Field.transform.InverseTransformPoint(ball.Body.position);
            Bearing(toOwn * (there - Place(robot)), into, ref n);
            Vector3 velocity = toOwn * ball.Body.linearVelocity;
            into[n++] = there.y / 3f;
            into[n++] = velocity.x / Fast;
            into[n++] = velocity.y / Fast;
            into[n++] = velocity.z / Fast;
            into[n++] = ball.Alliance == robot.Alliance ? 1f : 0f;
        }

        /// <summary>Direction, distance, and a nearness value that stays sensitive close up, where intaking happens.</summary>
        static void Bearing(Vector3 offset, float[] into, ref int n)
        {
            float distance = new Vector2(offset.x, offset.z).magnitude;
            float scale = distance > 0.001f ? 1f / distance : 0f;
            into[n++] = offset.x * scale;
            into[n++] = offset.z * scale;
            into[n++] = distance / FarAway;
            into[n++] = 1f / (1f + distance);
        }

        /// <summary>0 when not pinning, rising to 1 when the next foul is called.</summary>
        static float PinCount(Field field, Robot pinner, Robot pinned)
        {
            float left = field.Referee.TimeToPinCall(pinner, pinned);
            return float.IsInfinity(left) ? 0f : Mathf.Clamp01(1f - left / PinLimit);
        }

        static Vector3 Place(Robot r) => r.Field.transform.InverseTransformPoint(r.Body.position);

        static Quaternion ToOwnFrame(Robot r) => Quaternion.Euler(0f, -r.Body.rotation.eulerAngles.y, 0f);

        static Alliance Opponent(Alliance a) => a == Alliance.Blue ? Alliance.Red : Alliance.Blue;
    }
}
