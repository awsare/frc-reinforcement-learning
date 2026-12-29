using UnityEngine;

namespace FrcRl
{
    /// <summary>The games that can be played: the ones from 2022 and 2024.</summary>
    public enum Game { RapidReact, Crescendo }
    public enum Alliance { Blue, Red }
    /// <summary>In Crescendo the upper goal is the speaker and the lower one the amp.</summary>
    public enum Goal { Upper, Lower }
    /// <summary>Chain is the only one in Crescendo. The others are the bars of the hangar.</summary>
    public enum Rung { None, Low, Mid, High, Traversal, Chain }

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

        // Hangar sizes are measured from the alliance wall (depth) and the guardrail (width).
        public const float HangarDepth = 3.07f;
        public const float HangarWidth = 2.75f;
        public const float HangarZoneDepth = 3.27f;
        public const float HangarZoneWidth = 2.95f;
        public const float TrussSize = 0.305f;
        public const float TrussTop = 1.88f;

        // Indexed by Rung.
        static readonly float[] rungFromWall = { 0f, 3.28f, 2.21f, 1.60f, 0.99f };
        static readonly float[] rungHeight = { 0f, 1.22f, 1.51f, 1.90f, 2.29f };
        static readonly int[] rungPoints = { 0, 4, 6, 10, 15, 3 };
        public static float RungFromWall(Rung rung) => rungFromWall[(int)rung];
        public static float RungHeight(Rung rung) => rungHeight[(int)rung];
        public static int Points(Rung rung) => rungPoints[(int)rung];

        public const int FoulPoints = 4;
        public const int TechFoulPoints = 8;

        public static int Points(Goal goal) => goal == Goal.Upper ? 2 : 1;

        /// <summary>Unit vector on the floor for an angle measured counter-clockwise from +X, seen from above.</summary>
        public static Vector3 Direction(float degrees)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
        }
    }
}
