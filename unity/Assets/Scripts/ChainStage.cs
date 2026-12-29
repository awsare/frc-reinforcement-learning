using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// One alliance's stage in Crescendo. Three chains hang between its legs, and each has room for one robot. Robots are
    /// low enough to drive under all of it.
    /// </summary>
    public class ChainStage : ClimbSite
    {
        public const int LaneCount = 3;
        const float ApproachSpeed = 2.5f;

        readonly Robot[] taken = new Robot[LaneCount];
        readonly Field field;

        public ChainStage(Field field, Alliance alliance) : base(alliance) => this.field = field;

        public override int Lanes => LaneCount;
        public override float HookHeight => 0.57f;
        public override Vector3 Middle => CrescendoSpec.Point(Alliance, CrescendoSpec.StageFromWall, 0f, 0f);

        /// <summary>From the middle of the stage out through a chain. The first one faces the middle of the field.</summary>
        public Vector3 Way(int lane)
        {
            Vector3 d = FieldSpec.Direction(lane == 0 ? 0f : lane == 1 ? 120f : -120f);
            d.x *= CrescendoSpec.Out(Alliance);
            return d;
        }

        public override Rung First(ClimbCommand command) => Rung.Chain;

        public override bool Contains(Vector3 fieldPosition, float margin = 0f)
        {
            Vector3 p = fieldPosition - Middle;
            return new Vector2(p.x, p.z).magnitude <= CrescendoSpec.StageRadius + margin;
        }

        public override float ToLane(Vector3 fieldPosition, int lane)
        {
            Vector3 way = Middle + Way(lane) * CrescendoSpec.ChainRadius - fieldPosition;
            return new Vector2(way.x, way.z).magnitude;
        }

        public override bool IsFree(int lane, Rung rung, Robot robot) => taken[lane] == null || taken[lane] == robot;
        public override void Claim(int lane, Rung rung, Robot robot) => taken[lane] = robot;
        public override void Release(int lane, Rung rung) => taken[lane] = null;
        public override void Clear() => System.Array.Clear(taken, 0, LaneCount);

        public override Vector3 Grip(int lane, Rung rung) =>
            Middle + Way(lane) * CrescendoSpec.ChainRadius + Vector3.up * CrescendoSpec.ChainGrip;

        public override float Facing(int lane, float yaw)
        {
            float outward = Quaternion.LookRotation(Way(lane)).eulerAngles.y;
            return Mathf.Abs(Mathf.DeltaAngle(yaw, outward)) < 90f ? outward : outward + 180f;
        }

        public override bool Steer(Vector3 fieldPosition, float yaw, float speed, int lane, Rung rung, ref RobotCommand command)
        {
            fieldPosition.y = 0f;
            Vector3 under = Middle + Way(lane) * CrescendoSpec.ChainRadius;
            Vector3 way = under - fieldPosition;
            float turn = Mathf.DeltaAngle(yaw, Facing(lane, yaw));
            if (way.magnitude < 0.04f && Mathf.Abs(turn) < 3f && speed < 0.25f) return false;
            // There are the legs to steer around, and robots at the other chains.
            if (way.magnitude > 0.5f) way = field.MapAroundClimbers(taken[lane]).Next(fieldPosition, under) - fieldPosition;
            command.velocity = Vector2.ClampMagnitude(new Vector2(way.x, way.z) * 5f, ApproachSpeed);
            command.yawRate = Mathf.Clamp(turn * Mathf.Deg2Rad * 8f, -4f, 4f);
            command.intake = false;
            command.shooter = ShooterAction.Hold;
            return true;
        }
    }
}
