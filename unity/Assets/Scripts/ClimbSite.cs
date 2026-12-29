using UnityEngine;

namespace FrcRl
{
    /// <summary>Where one alliance's robots climb. Keeps track of which places are taken and knows the way to each.</summary>
    public abstract class ClimbSite
    {
        public Alliance Alliance { get; }

        protected ClimbSite(Alliance alliance) => Alliance = alliance;

        /// <summary>How many robots can climb side by side.</summary>
        public abstract int Lanes { get; }
        /// <summary>Height of the hooks above the robot's underside while it hangs.</summary>
        public abstract float HookHeight { get; }
        /// <summary>Middle of the place on the floor, on the field.</summary>
        public abstract Vector3 Middle { get; }

        /// <summary>The rung a robot on the floor goes to first.</summary>
        public abstract Rung First(ClimbCommand command);
        /// <summary>True if a robot at this place on the field may climb here.</summary>
        public abstract bool Contains(Vector3 fieldPosition, float margin = 0f);
        /// <summary>How far a robot is from a lane, to pick the nearest.</summary>
        public abstract float ToLane(Vector3 fieldPosition, int lane);

        public abstract bool IsFree(int lane, Rung rung, Robot robot);
        public abstract void Claim(int lane, Rung rung, Robot robot);
        public abstract void Release(int lane, Rung rung);
        public abstract void Clear();

        /// <summary>The middle of a robot's grip on a rung, on the field.</summary>
        public abstract Vector3 Grip(int lane, Rung rung);
        /// <summary>The way a robot faces while hanging, whichever is closer to how it stands now. In degrees.</summary>
        public abstract float Facing(int lane, float yaw);
        /// <summary>Drives a robot into place under its rung. Returns false once it is there.</summary>
        public abstract bool Steer(Vector3 fieldPosition, float yaw, float speed, int lane, Rung rung, ref RobotCommand command);
    }
}
