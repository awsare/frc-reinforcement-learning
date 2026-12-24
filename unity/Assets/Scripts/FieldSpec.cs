using UnityEngine;

namespace FrcRl
{
    public enum Alliance { Blue, Red }
    public enum Goal { Upper, Lower }

    /// <summary>
    /// Field numbers from the 2022 game manual, in metres. The field is centred on the origin:
    /// +X runs toward the red alliance wall, +Z away from the scoring table, +Y up.
    /// </summary>
    public static class FieldSpec
    {
        public const float HalfLength = 8.23f;
        public const float HalfWidth = 4.115f;

        public const float CargoRadius = 0.1207f;   // 9.5 in diameter
        public const float CargoMass = 0.27f;
        public const int CargoPerAlliance = 11;
        public const float CargoRingRadius = 3.885f; // 25 ft 6 in diameter staging circle

        public const float UpperRimHeight = 2.64f;
        public const float UpperRimRadius = 0.61f;
        public const float LowerRimHeight = 1.04f;
        public const float LowerRimRadius = 0.765f;

        public const float FenderDistance = 0.86f;
        public const float FenderWidth = 1.17f;
        public const float FenderHeight = 0.57f;
        /// <summary>Turns the hub so its fenders face the four tarmacs.</summary>
        public const float HubYaw = 21f;

        public static int Points(Goal goal) => goal == Goal.Upper ? 2 : 1;

        /// <summary>Unit vector on the floor for an angle measured counter-clockwise from +X, seen from above.</summary>
        public static Vector3 Direction(float degrees)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }
    }
}
