using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// One alliance's hangar. Rungs are wide enough for two robots side by side, so there are two lanes.
    /// Mid, high and traversal rungs are closer together than a robot is long, so within a lane a robot
    /// on one of them blocks the rungs next to it. Climbing order therefore matters.
    /// </summary>
    public class Hangar : ClimbSite
    {
        public const int LaneCount = 2;
        static readonly float[] laneFromRail = { 0.80f, 1.95f };

        readonly Robot[,] spots = new Robot[LaneCount, 5];
        readonly float sign;

        public Hangar(Alliance alliance) : base(alliance) => sign = alliance == Alliance.Blue ? 1f : -1f;

        public override int Lanes => LaneCount;
        public override float HookHeight => Climber.HookHeight;
        public override Vector3 Middle => Point(FieldSpec.HangarDepth * 0.5f, FieldSpec.HangarWidth * 0.5f);
        public override Rung First(ClimbCommand command) => command == ClimbCommand.Low ? Rung.Low : Rung.Mid;
        public override float ToLane(Vector3 fieldPosition, int lane) => Mathf.Abs(Measure(fieldPosition).y - LaneFromRail(lane));
        public override Vector3 Grip(int lane, Rung rung) => Point(FieldSpec.RungFromWall(rung), LaneFromRail(lane), FieldSpec.RungHeight(rung));
        public override float Facing(int lane, float yaw) => Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 90f ? 90f : 270f;

        /// <summary>Drives under the rung, square to it.</summary>
        public override bool Steer(Vector3 fieldPosition, float yaw, float speed, int lane, Rung rung, ref RobotCommand command)
        {
            const float AlignSpeed = 2.5f;
            Vector2 here = Measure(fieldPosition);
            Vector2 goal = new Vector2(FieldSpec.RungFromWall(rung), LaneFromRail(lane));
            float yawError = Mathf.DeltaAngle(yaw, Facing(lane, yaw));

            Vector2 error = goal - here;
            if (error.magnitude < 0.04f && Mathf.Abs(yawError) < 3f && speed < 0.25f) return false;

            // Keep clear of the truss legs on the way: turn square before passing between the front legs,
            // and get into the lane before going out to the low rung.
            const float insideFrontLegs = 2.25f;
            if (here.x > insideFrontLegs + 0.1f && Mathf.Abs(yawError) > 8f)
                error = new Vector2(0f, FieldSpec.HangarWidth * 0.5f - here.y);
            else if (rung != Rung.Low && here.x > 2.75f && Mathf.Abs(error.y) > 0.08f)
                error.x = 0f; // get in lane before driving in, to clear a partner already hanging
            else if (rung == Rung.Low && here.x < insideFrontLegs + 0.1f && Mathf.Abs(error.y) > 0.06f)
                error.x = Mathf.Min(0f, insideFrontLegs - here.x);

            Vector3 step = Point(here.x + error.x, here.y + error.y) - Point(here.x, here.y);
            command.velocity = Vector2.ClampMagnitude(new Vector2(step.x, step.z) * 5f, AlignSpeed);
            command.yawRate = Mathf.Clamp(yawError * Mathf.Deg2Rad * 8f, -4f, 4f);
            command.intake = false;
            command.shooter = ShooterAction.Hold;
            return true;
        }

        public static float LaneFromRail(int lane) => laneFromRail[lane];

        /// <summary>Field position from distances to this alliance's wall and the hangar-side guardrail.</summary>
        public Vector3 Point(float fromWall, float fromRail, float height = 0f) =>
            new Vector3(sign * (fromWall - FieldSpec.HalfLength), height, sign * (FieldSpec.HalfWidth - fromRail));

        /// <summary>The reverse: x is distance from the alliance wall, y is distance from the guardrail.</summary>
        public Vector2 Measure(Vector3 fieldPosition) =>
            new Vector2(sign * fieldPosition.x + FieldSpec.HalfLength, FieldSpec.HalfWidth - sign * fieldPosition.z);

        public override bool Contains(Vector3 fieldPosition, float margin = 0f)
        {
            Vector2 p = Measure(fieldPosition);
            return p.x <= FieldSpec.HangarZoneDepth + margin && p.y <= FieldSpec.HangarZoneWidth + margin;
        }

        /// <summary>True if any part of a square robot's bumpers is over the hangar zone.</summary>
        public bool Overlaps(Vector3 centre, Quaternion rotation, float halfWidth)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = new Vector3((i & 1) == 0 ? halfWidth : -halfWidth, 0f, (i & 2) == 0 ? halfWidth : -halfWidth);
                if (Contains(centre + rotation * corner)) return true;
            }
            Vector3 zoneCorner = Quaternion.Inverse(rotation) * (Point(FieldSpec.HangarZoneDepth, FieldSpec.HangarZoneWidth) - centre);
            return Mathf.Abs(zoneCorner.x) < halfWidth && Mathf.Abs(zoneCorner.z) < halfWidth;
        }

        public override bool IsFree(int lane, Rung rung, Robot robot)
        {
            for (int r = (int)rung - 1; r <= (int)rung + 1; r++)
            {
                if (r != (int)rung && (rung == Rung.Low || r <= (int)Rung.Low || r > (int)Rung.Traversal)) continue;
                if (spots[lane, r] != null && spots[lane, r] != robot) return false;
            }
            return true;
        }

        public override void Claim(int lane, Rung rung, Robot robot) => spots[lane, (int)rung] = robot;

        public override void Release(int lane, Rung rung) => spots[lane, (int)rung] = null;

        public override void Clear() => System.Array.Clear(spots, 0, spots.Length);
    }
}
