using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Everything on the field that cargo can be scored in. It decides what counts and where robots have to aim, and gives
    /// scored cargo back to the field later.
    /// </summary>
    public abstract class Goals : MonoBehaviour
    {
        /// <summary>True if a loose ball went into a goal in the last step. Also says which goal, and which alliance gets the points.</summary>
        public abstract bool CheckScored(Cargo ball, out Goal goal, out Alliance side);

        /// <summary>Counts a goal and returns the points it is worth.</summary>
        public abstract int Tally(Goal goal, Alliance side);

        /// <summary>Takes a scored ball out of play until it is given back.</summary>
        public abstract void Take(Cargo ball, Goal goal, Field field);

        public abstract void Step(float dt, Field field);

        /// <summary>For a copy of a match: only what moves on by itself between two pieces of news.</summary>
        public virtual void StepCopy(float dt) { }

        public abstract void Clear();

        /// <summary>The middle of a goal, in the world.</summary>
        public abstract Vector3 Target(Goal goal, Alliance side);

        /// <summary>The point robots turn toward to shoot at a goal.</summary>
        public virtual Vector3 AimPoint(Goal goal, Alliance side) => Target(goal, side);

        /// <summary>
        /// Seconds in the air for a shot from a point to a goal, with the distance over the floor and the launch speed
        /// upward it takes.
        /// </summary>
        public abstract float Flight(Vector3 from, Goal goal, Alliance side, RobotSpec spec, out float distance, out float up);
    }
}
