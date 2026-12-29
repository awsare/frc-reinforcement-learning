using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Field numbers from the 2024 game manual, in metres. The carpet has the same size as in FieldSpec, but red's end is
    /// blue's in a mirror. "From the wall" is the distance from an alliance's own wall, and +Z is the side with the amps.
    /// </summary>
    public static class CrescendoSpec
    {
        public const float NoteRadius = 0.18f;      // 14 in across
        public const float NoteHoleRadius = 0.127f; // 10 in
        public const float NoteThickness = 0.05f;
        public const float NoteMass = 0.235f;

        public const float SpeakerZ = 1.45f;
        /// <summary>The opening slopes from the top of the wall up to the lip of the hood.</summary>
        public const float OpeningWidth = 1.05f, OpeningLow = 1.98f, OpeningHigh = 2.11f, HoodReach = 0.46f;
        public const float SubwooferReach = 0.92f, SubwooferHeight = 0.94f;

        public const float AmpFromWall = 1.84f;
        public const float AmpWidth = 0.61f, AmpLow = 0.66f, AmpHigh = 1.12f;
        public const float AmpZoneLength = 3.30f, AmpZoneDepth = 0.45f;

        /// <summary>An alliance's source cuts the corner of the other end, opposite the amps, between these two points.</summary>
        public const float SourceX = 6.36f, SourceZ = -3.02f;
        public const float ChuteWidth = 1.91f, ChuteHeight = 0.93f;

        public const float StageFromWall = 4.87f;
        public const float StageLegRadius = 1.63f;
        /// <summary>Room to drive under the middle of the stage.</summary>
        public const float StageClearance = 0.72f, StageTop = 2.0f;
        /// <summary>Each chain hangs between two legs, this far from the middle of the stage.</summary>
        public const float ChainRadius = 0.85f, ChainEnds = 1.22f, ChainLow = 0.78f;
        /// <summary>Height of the chain where the two hooks of a robot hold it.</summary>
        public const float ChainGrip = 0.80f;
        /// <summary>From the middle of the stage to the wide faces of the box that hangs there.</summary>
        public const float StageCore = 0.43f;
        public const float StageRadius = 2.0f;
        public const float WingLine = 5.85f;

        public const float NotesFromWall = 2.90f, NoteSpacing = 1.45f, CentreNoteSpacing = 1.68f;
        /// <summary>11 on the floor as in the real game, and two that start in each source.</summary>
        public const int Notes = 15;

        public const int AmpPoints = 1, SpeakerPoints = 2, LoudPoints = 5;
        public const int NotesToAmplify = 2, LoudNotes = 4;
        public const float LoudTime = 10f;

        /// <summary>Which way is out from an alliance's wall: +1 for blue, -1 for red.</summary>
        public static float Out(Alliance side) => side == Alliance.Blue ? 1f : -1f;

        /// <summary>Field position from the distance to an alliance's wall.</summary>
        public static Vector3 Point(Alliance side, float fromWall, float height, float z) =>
            new Vector3(Out(side) * (fromWall - FieldSpec.HalfLength), height, z);

        public static float FromWall(Alliance side, float x) => FieldSpec.HalfLength + Out(side) * x;

        /// <summary>Middle of the face of an alliance's source, on the floor.</summary>
        public static Vector3 Source(Alliance side) =>
            new Vector3(Out(side) * (FieldSpec.HalfLength + SourceX) * 0.5f, 0f, (SourceZ - FieldSpec.HalfWidth) * 0.5f);

        /// <summary>The way out of an alliance's source, into the field.</summary>
        public static Vector3 SourceOut(Alliance side)
        {
            float along = FieldSpec.HalfLength - SourceX, across = SourceZ + FieldSpec.HalfWidth;
            return new Vector3(-Out(side) * across, 0f, along).normalized;
        }
    }
}
