using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// One alliance's hangar. Rungs are wide enough for two robots side by side, so there are two lanes.
    /// Mid, high and traversal rungs are closer together than a robot is long, so within a lane a robot
    /// on one of them blocks the rungs next to it. Climbing order therefore matters.
    /// </summary>
    public class Hangar
    {
        public const int LaneCount = 2;
        static readonly float[] laneFromRail = { 0.80f, 1.95f };

        readonly Robot[,] spots = new Robot[LaneCount, 5];
        readonly float sign;

        public Alliance Alliance { get; }

        public Hangar(Alliance alliance)
        {
            Alliance = alliance;
            sign = alliance == Alliance.Blue ? 1f : -1f;
        }

        public static float LaneFromRail(int lane) => laneFromRail[lane];

        /// <summary>Field position from distances to this alliance's wall and the hangar-side guardrail.</summary>
        public Vector3 Point(float fromWall, float fromRail, float height = 0f) =>
            new Vector3(sign * (fromWall - FieldSpec.HalfLength), height, sign * (FieldSpec.HalfWidth - fromRail));

        /// <summary>The reverse: x is distance from the alliance wall, y is distance from the guardrail.</summary>
        public Vector2 Measure(Vector3 fieldPosition) =>
            new Vector2(sign * fieldPosition.x + FieldSpec.HalfLength, FieldSpec.HalfWidth - sign * fieldPosition.z);

        public bool Contains(Vector3 fieldPosition, float margin = 0f)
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

        public bool IsFree(int lane, Rung rung, Robot robot)
        {
            for (int r = (int)rung - 1; r <= (int)rung + 1; r++)
            {
                if (r != (int)rung && (rung == Rung.Low || r <= (int)Rung.Low || r > (int)Rung.Traversal)) continue;
                if (spots[lane, r] != null && spots[lane, r] != robot) return false;
            }
            return true;
        }

        public void Claim(int lane, Rung rung, Robot robot) => spots[lane, (int)rung] = robot;

        public void Release(int lane, Rung rung) => spots[lane, (int)rung] = null;

        public void Clear() => System.Array.Clear(spots, 0, spots.Length);
    }
}
