using System.Linq;
using FrcRl.Show;
using UnityEditor;
using UnityEngine;
using C = FrcRl.CrescendoSpec;
using F = FrcRl.FieldSpec;

namespace FrcRl.EditorTools
{
    /// <summary>The field, notes and scenes of Crescendo, from the numbers in CrescendoSpec.</summary>
    public static partial class SceneBuilder
    {
        public const string CrescendoScenePath = Generated + "/Crescendo Match.unity", CrescendoPlayScenePath = Generated + "/Crescendo Play.unity";
        const string CrescendoSpecPath = "Assets/Config/CrescendoRobotSpec.asset";

        static PhysicsMaterial notePhysics;

        static void BuildCrescendo(GameObject arena)
        {
            notePhysics = Surface("Note surface", 0.7f, 0.45f);
            var spec = AssetDatabase.LoadAssetAtPath<RobotSpec>(CrescendoSpecPath);
            if (spec == null) AssetDatabase.CreateAsset(spec = NoteRobotSpec(), CrescendoSpecPath);
            GameObject field = BuildCrescendoField(BuildNote());
            GameObject blue = BuildRobot(Alliance.Blue, spec, Game.Crescendo), red = BuildRobot(Alliance.Red, spec, Game.Crescendo);
            BuildPlayScene(CrescendoPlayScenePath, field, blue, red, arena);
            BuildScene(CrescendoScenePath, field, blue, red, arena);
        }

        /// <summary>It drives like the other robot, but it is lower, carries one note, and shoots flat and fast.</summary>
        static RobotSpec NoteRobotSpec()
        {
            var s = ScriptableObject.CreateInstance<RobotSpec>();
            s.headroom = 0.70f;
            s.capacity = 1;
            s.intakeReach = 0.28f;
            s.intakeDepth = 0.35f; // it still takes a note that is already under its front
            s.muzzleHeight = 0.62f;
            s.muzzleForward = 0.20f;
            s.maxLaunchSpeed = 15f;
            s.launchSpeed = 13f;
            s.yawError = 1.2f;
            s.speedError = 0.02f;
            s.pitchError = 0.8f;
            return s;
        }

        // ---- Notes ----

        static GameObject BuildNote()
        {
            var go = new GameObject("Note");
            const float tube = C.NoteThickness * 0.5f;
            Mesh ring = Shapes.Donut((C.NoteRadius + C.NoteHoleRadius) * 0.5f, tube, 40, 14), disc = Shapes.Lathe(16, 0f,
                new Vector2(0f, -tube), new Vector2(C.NoteRadius - 0.012f, -tube), new Vector2(C.NoteRadius, 0f), new Vector2(C.NoteRadius - 0.012f, tube), new Vector2(0f, tube));
            ring.name = "Note";
            disc.name = "Note collider";
            var look = new GameObject("Look");
            look.transform.SetParent(go.transform, false);
            look.AddComponent<MeshFilter>().sharedMesh = Keep(ring);
            look.AddComponent<MeshRenderer>().sharedMaterial = Look.Foam;
            var shape = go.AddComponent<MeshCollider>();
            shape.convex = true;
            shape.sharedMesh = Keep(disc);
            shape.sharedMaterial = notePhysics;
            var body = go.AddComponent<Rigidbody>();
            body.mass = C.NoteMass;
            body.linearDamping = 0f;
            body.angularDamping = 0.05f;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var note = go.AddComponent<Note>();
            Mesh around = Keep(Shapes.Tube(C.NoteRadius + 0.075f, C.NoteRadius + 0.02f, 0.012f, 40));
            Renderer Ring(string name, Material glow)
            {
                var ringObject = new GameObject(name);
                ringObject.transform.SetParent(go.transform, false);
                ringObject.transform.localPosition = new Vector3(0f, 0.008f - tube, 0f); // just above the carpet
                ringObject.AddComponent<MeshFilter>().sharedMesh = around;
                var r = ringObject.AddComponent<MeshRenderer>();
                r.sharedMaterial = glow;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.enabled = false;
                return r;
            }
            go.AddComponent<NoteRing>().Configure(note, Ring("Kept for blue", Look.BlueGlow), Ring("Kept for red", Look.RedGlow));
            return SavePrefab(go);
        }

        static void PlaceNotes(Transform field, GameObject prefab)
        {
            var spots = Enumerable.Range(-2, 5).Select(i => new Vector3(0f, 0f, i * C.CentreNoteSpacing)).ToList();
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                for (int i = -1; i <= 1; i++) spots.Add(C.Point(side, C.NotesFromWall, 0f, C.SpeakerZ + i * C.NoteSpacing));
                Vector3 outward = C.SourceOut(side), along = Vector3.Cross(Vector3.up, outward);
                foreach (float s in new[] { -0.4f, 0.4f }) spots.Add(C.Source(side) + outward * 0.8f + along * s);
            }
            Transform parent = new GameObject("Notes").transform;
            parent.SetParent(field, false);
            for (int i = 0; i < spots.Count; i++)
            {
                var note = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                note.name = $"note {i + 1}";
                note.transform.localPosition = spots[i] + Vector3.up * (C.NoteThickness * 0.5f + 0.001f);
            }
        }

        // ---- Field ----

        /// <summary>
        /// Red's end is a mirror of blue's. A mirror is half a turn with left and right swapped, so everything is drawn in
        /// a turned frame, and L swaps the sides.
        /// </summary>
        static Matrix4x4 Turned(Alliance side) => Matrix4x4.Rotate(Quaternion.Euler(0f, side == Alliance.Blue ? 0f : 180f, 0f));

        static Vector3 L(Alliance side, float fromWall, float height, float z) => new Vector3(fromWall - F.HalfLength, height, C.Out(side) * z);

        static GameObject BuildCrescendoField(GameObject note)
        {
            var root = new GameObject("Crescendo field");
            root.AddComponent<Match>();
            root.AddComponent<Field>().Configure(Game.Crescendo);

            var p = new PartBuilder("Crescendo field");
            p.Box(Look.Carpet, new Vector3(0f, -0.05f, 0f), new Vector3(21f, 0.1f, 10.8f), null, 0f);
            p.BoxCollider("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(24f, 1f, 14f), carpetPhysics);
            Tape(p, Look.WhiteTape, new Vector3(0f, 0f, -F.HalfWidth), new Vector3(0f, 0f, F.HalfWidth));
            BuildSideWalls(p, -C.SourceX, C.SourceX, -F.HalfLength, F.HalfLength);

            var goals = new GameObject("Goals");
            goals.transform.SetParent(root.transform, false);
            goals.AddComponent<CrescendoGoals>();
            var lights = goals.AddComponent<SpeakerLights>();
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                BuildLines(p, side);
                BuildAmp(p, side);
                BuildSpeakerWall(root.transform, side);
                BuildSource(root.transform, side);
                BuildStage(root.transform, side);
                BuildSpeakerLights(goals.transform, side, lights);
            }
            p.Frame = Matrix4x4.identity;
            p.Build(root.transform);
            PlaceNotes(root.transform, note);
            return SavePrefab(root);
        }

        static void BuildLines(PartBuilder p, Alliance side)
        {
            Material tape = side == Alliance.Blue ? Look.BlueTape : Look.RedTape;
            p.Frame = Matrix4x4.identity;
            void Line(Vector3 a, Vector3 b) => Tape(p, tape, a, b);
            Line(C.Point(side, C.WingLine, 0f, -F.HalfWidth), C.Point(side, C.WingLine, 0f, F.HalfWidth));
            // The floor in front of the amp.
            float edge = F.HalfWidth - C.AmpZoneDepth;
            Line(C.Point(side, 0f, 0f, edge), C.Point(side, C.AmpZoneLength, 0f, edge));
            Line(C.Point(side, C.AmpZoneLength, 0f, edge), C.Point(side, C.AmpZoneLength, 0f, F.HalfWidth));
            // The floor in front of the source.
            Vector3 middle = C.Source(side), outward = C.SourceOut(side), along = Vector3.Cross(Vector3.up, outward) * SourceWidth * 0.5f;
            Line(middle + outward * 0.45f - along, middle + outward * 0.45f + along);
            // Around the stage, just outside its feet.
            Vector3 stage = C.Point(side, C.StageFromWall, 0f, 0f);
            var corners = new Vector3[6];
            for (int i = 0; i < 3; i++)
            {
                Vector3 leg = F.Direction(180f + 120f * i), across = Vector3.Cross(Vector3.up, leg) * 0.26f;
                leg.x *= C.Out(side);
                across.x *= C.Out(side);
                corners[2 * i] = stage + leg * 1.90f + across;
                corners[2 * i + 1] = stage + leg * 1.90f - across;
            }
            for (int i = 0; i < 6; i++) Line(corners[i], corners[(i + 1) % 6]);
        }

        // ---- Speaker and driver stations ----

        const float SpeakerHalf = C.OpeningWidth * 0.5f;

        static void BuildSpeakerWall(Transform root, Alliance side)
        {
            float s = C.Out(side), z = C.SpeakerZ;
            Material color = side == Alliance.Blue ? Look.Blue : Look.Red;
            Vector3 P(float fromWall, float height, float at) => L(side, fromWall, height, at);
            var p = new PartBuilder($"{side} speaker wall") { Frame = Turned(side) };

            // The wall is solid except behind the opening, where a note may fly on for a moment.
            const float deep = 0.6f;
            float low = z - SpeakerHalf, high = z + SpeakerHalf;
            p.BoxCollider("Alliance wall", P(-0.5f, WallHeight / 2f, (low - 5f) / 2f), new Vector3(1f, WallHeight, low + 5f), wallPhysics);
            p.BoxCollider("Alliance wall", P(-0.5f, WallHeight / 2f, (high + 5f) / 2f), new Vector3(1f, WallHeight, 5f - high), wallPhysics);
            p.BoxCollider("Alliance wall", P(-0.5f, C.OpeningLow / 2f - 0.01f, z), new Vector3(1f, C.OpeningLow - 0.02f, 2f * SpeakerHalf), wallPhysics);
            p.BoxCollider("Speaker back", P(-0.5f - deep, WallHeight / 2f, z), new Vector3(1f, WallHeight, 2f * SpeakerHalf), wallPhysics);
            p.BoxCollider("Speaker hood", P(C.HoodReach + 0.02f, (C.OpeningHigh + WallHeight) / 2f, z), new Vector3(0.04f, WallHeight - C.OpeningHigh, 2f * SpeakerHalf + 0.08f), wallPhysics);
            foreach (float at in new[] { low - 0.02f, high + 0.02f })
                p.BoxCollider("Speaker side", P(C.HoodReach / 2f, (C.OpeningLow + WallHeight) / 2f + 0.06f, at), new Vector3(C.HoodReach, WallHeight - C.OpeningLow - 0.12f, 0.04f), wallPhysics);

            // Two driver stations between the source and the speaker, one next to the amp.
            float left = low - C.SourceZ, right = F.HalfWidth - high;
            BuildStation(p, side, 0, s * (C.SourceZ + left * 0.25f), left / 2f);
            BuildStation(p, side, 1, s * (C.SourceZ + left * 0.75f), left / 2f);
            BuildStation(p, side, 2, s * (high + right / 2f), right);

            // Between them the wall is closed, with two tags for cameras to aim by.
            float w = 2f * SpeakerHalf;
            p.Box(color, P(-0.03f, 0.49f, z), new Vector3(0.05f, 0.98f, w));
            p.Box(Look.Black, P(-0.03f, 1.47f, z), new Vector3(0.05f, 0.98f, w));
            p.Box(Look.Aluminum, P(-0.03f, 0.985f, z), new Vector3(0.06f, 0.04f, w), null, 0.005f);
            foreach (float at in new[] { 0f, 0.42f }) BuildTag(p, P(-0.002f, 1.45f, z + at), Quaternion.Euler(0f, 90f, 0f));

            // The box above, open below. What looks like the opening is a dark sheet where the note gets counted.
            Vector2[] outline =
            {
                new Vector2(0f, C.OpeningLow), new Vector2(C.HoodReach + 0.03f, C.OpeningHigh), new Vector2(C.HoodReach + 0.03f, 2.27f), new Vector2(0.10f, 2.68f),
                new Vector2(-0.52f, 2.68f), new Vector2(-0.74f, 2.36f), new Vector2(-0.74f, C.OpeningLow),
            };
            Mesh Box(float from, float to, float grow) => Shapes.Faceted(PartBuilder.Loft(
                outline.Select(o => P(o.x, o.y + (o.y > 2.2f ? grow : 0f), from)).ToArray(), outline.Select(o => P(o.x, o.y + (o.y > 2.2f ? grow : 0f), to)).ToArray()));
            p.Show(Look.White, Box(low - 0.03f, high + 0.03f, 0f), Vector3.zero);
            foreach (float at in new[] { low - 0.045f, high + 0.045f }) p.Show(color, Box(at - 0.015f, at + 0.015f, 0.02f), Vector3.zero);
            float slope = Mathf.Atan2(C.OpeningHigh - C.OpeningLow, C.HoodReach) * Mathf.Rad2Deg;
            p.Box(Look.Dark, P(C.HoodReach / 2f, (C.OpeningLow + C.OpeningHigh) / 2f - 0.004f, z), new Vector3(C.HoodReach / Mathf.Cos(slope * Mathf.Deg2Rad), 0.008f, w - 0.04f), Quaternion.Euler(0f, 0f, slope), 0f);
            p.Box(Look.Aluminum, P(C.HoodReach + 0.02f, C.OpeningHigh + 0.012f, z), new Vector3(0.05f, 0.03f, w + 0.1f), null, 0.005f);
            // Painted wings on both sides.
            foreach (float way in new[] { -1f, 1f })
            {
                float at = z + way * (SpeakerHalf + 0.06f);
                Vector3[] Wing(float x) => new[] { P(x, 2.08f, at), P(x, 2.60f, at), P(x, 2.08f, at + way * 0.95f) };
                p.Show(color, Shapes.Faceted(PartBuilder.Loft(Wing(-0.10f), Wing(-0.07f))), Vector3.zero);
            }

            BuildSubwoofer(p, side, color);
            Fading(p.Build(root, $"{side} speaker wall")).Configure(Turned(side).MultiplyPoint3x4(new Vector3(-F.HalfLength, 0f, 0f)), Turned(side).MultiplyVector(Vector3.right));
        }

        /// <summary>A vision tag. The pattern is only for looks.</summary>
        static void BuildTag(PartBuilder p, Vector3 at, Quaternion facing)
        {
            p.Box(Look.White, at, new Vector3(0.24f, 0.24f, 0.006f), facing, 0f);
            p.Box(Look.Black, at + facing * new Vector3(0f, 0f, 0.0035f), new Vector3(0.165f, 0.165f, 0.004f), facing, 0f);
            foreach (var (x, y) in new[] { (-1.5f, 1.5f), (0.5f, 1.5f), (-0.5f, 0.5f), (1.5f, 0.5f), (-1.5f, -0.5f), (0.5f, -0.5f), (1.5f, -1.5f), (-0.5f, -1.5f) })
                p.Box(Look.White, at + facing * new Vector3(x * 0.027f, y * 0.027f, 0.006f), new Vector3(0.027f, 0.027f, 0.003f), facing, 0f);
        }

        const float SubwooferSide = 0.21f, SubwooferWide = 1.02f, SubwooferFront = 0.42f, SubwooferTop = 0.13f;

        /// <summary>Middle and direction of the white front of the subwoofer, partway up.</summary>
        static (Vector3 at, Vector3 out_, Vector3 up) SubwooferFace(Alliance side, float share)
        {
            Vector3 low = L(side, C.SubwooferReach, SubwooferSide, C.SpeakerZ), high = L(side, 0.06f, C.SubwooferHeight, C.SpeakerZ);
            Vector3 up = (high - low).normalized;
            return (Vector3.Lerp(low, high, share), Vector3.Cross(up, Vector3.forward).normalized, up);
        }

        static void BuildSubwoofer(PartBuilder p, Alliance side, Material color)
        {
            Vector3[] Around(float height, float reach, float wall, float front, float back = 0f) => new[]
            {
                L(side, back, height, C.SpeakerZ - wall), L(side, reach, height, C.SpeakerZ - front), L(side, reach, height, C.SpeakerZ + front), L(side, back, height, C.SpeakerZ + wall),
            };
            Vector3[] foot = Around(0f, C.SubwooferReach, SubwooferWide, SubwooferFront), edge = Around(SubwooferSide, C.SubwooferReach, SubwooferWide, SubwooferFront);
            Vector3[] top = Around(C.SubwooferHeight, 0.06f, SubwooferTop, SubwooferTop);
            Mesh sides = PartBuilder.Loft(foot, edge), slopes = PartBuilder.Loft(edge, top);
            p.MeshCollider("Subwoofer", PartBuilder.Loft(foot, edge, top), wallPhysics);
            p.Show(Look.Black, Shapes.Faceted(sides), Vector3.zero);
            p.Show(color, Shapes.Faceted(slopes), Vector3.zero);
            // The white front lies on the slope, with a dial on it.
            var (_, out_, _) = SubwooferFace(side, 0f);
            Vector3[] Lift(Vector3[] loop) => loop.Select(v => v + out_ * 0.008f).ToArray();
            p.Show(Look.White, Shapes.Faceted(PartBuilder.Loft(
                Lift(new[] { edge[1], edge[2], top[2], top[1] }), new[] { edge[1], edge[2], top[2], top[1] })), Vector3.zero);
            var (at, face, _) = SubwooferFace(side, DialAt);
            Quaternion turn = Quaternion.FromToRotation(Vector3.up, face);
            p.Show(Look.Black, Shapes.Cylinder(0.115f, 0.05f, 40), at + face * 0.03f, turn);
            p.Show(Look.Aluminum, Shapes.Cylinder(0.085f, 0.05f, 40), at + face * 0.045f, turn);
        }

        const float DialAt = 0.33f, DialRadius = 0.175f;

        /// <summary>
        /// Lights that change during a match: a strip on the hood, ten marks around the dial that count down while the
        /// speaker is loud, and two lamps on the amp for the notes in it.
        /// </summary>
        static void BuildSpeakerLights(Transform parent, Alliance side, SpeakerLights lights)
        {
            Renderer[] Make(string name, System.Action<PartBuilder> draw)
            {
                var p = new PartBuilder($"{side} {name}") { Frame = Turned(side) };
                draw(p);
                return p.Build(parent, $"{side} {name}", false).GetComponentsInChildren<Renderer>();
            }
            Renderer[] hood = Make("speaker strip", p =>
            {
                p.Box(Look.Lamp, L(side, C.HoodReach + 0.034f, C.OpeningHigh + 0.085f, C.SpeakerZ), new Vector3(0.008f, 0.045f, 2f * SpeakerHalf), null, 0f);
                foreach (float s in new[] { -1f, 1f })
                    p.Box(Look.Lamp, L(side, C.HoodReach + 0.034f, C.OpeningHigh + 0.05f, C.SpeakerZ + s * (SpeakerHalf + 0.045f)), new Vector3(0.008f, 0.10f, 0.02f), null, 0f);
            });
            var (at, face, up) = SubwooferFace(side, DialAt);
            var marks = new Renderer[10];
            for (int i = 0; i < marks.Length; i++)
            {
                // From the lower left around the top to the lower right, as on a volume knob.
                Quaternion turn = Quaternion.AngleAxis(Mathf.Lerp(-135f, 135f, i / 9f), face);
                Vector3 way = turn * up;
                marks[i] = Make($"dial mark {i + 1}", p => p.Box(Look.Lamp, at + face * 0.012f + way * DialRadius, new Vector3(0.028f, 0.012f, 0.055f), Quaternion.LookRotation(way, face), 0f))[0];
            }
            var amp = new Renderer[2];
            for (int i = 0; i < 2; i++)
            {
                float x = C.AmpFromWall + (i == 0 ? -0.15f : 0.15f);
                amp[i] = Make($"amp lamp {i + 1}", p => p.Rod(Look.Lamp, L(side, x, 1.245f, F.HalfWidth + 0.03f), L(side, x, 1.335f, F.HalfWidth + 0.03f), 0.045f))[0];
            }
            lights.Set(side, hood, marks, amp);
        }

        // ---- Amp ----

        static void BuildAmp(PartBuilder p, Alliance side)
        {
            p.Frame = Turned(side);
            float s = C.Out(side), wall = F.HalfWidth, half = C.AmpWidth * 0.5f, height = C.AmpHigh - C.AmpLow, middle = (C.AmpHigh + C.AmpLow) * 0.5f;
            Material color = side == Alliance.Blue ? Look.Blue : Look.Red;
            Vector3 P(float x, float y, float z) => L(side, C.AmpFromWall + x, y, z);
            const float deep = 0.16f;
            p.Box(Look.Dark, P(0f, middle, wall + deep), new Vector3(2f * half, height, 0.012f), null, 0f);
            foreach (float e in new[] { -1f, 1f })
            {
                p.Box(Look.Aluminum, P(e * (half + 0.02f), 0.70f, wall + 0.02f), new Vector3(0.04f, 1.08f, 0.04f), null, 0.004f);
                p.Box(Look.White, P(e * half, middle, wall + deep / 2f), new Vector3(0.012f, height, deep));
                p.Beam(Look.Aluminum, P(e * (half + 0.02f), 1.0f, wall + 0.05f), P(e * (half + 0.02f), 0.02f, wall + 0.55f), 0.03f, 0.03f);
            }
            p.Box(Look.White, P(0f, C.AmpLow, wall + deep / 2f), new Vector3(2f * half, 0.012f, deep));
            p.Box(Look.White, P(0f, C.AmpHigh, wall + deep / 2f), new Vector3(2f * half, 0.012f, deep));
            p.Box(color, P(0f, 0.585f, wall + 0.012f), new Vector3(2f * half + 0.08f, 0.15f, 0.018f));
            p.Box(color, P(0f, 1.18f, wall + 0.012f), new Vector3(2f * half + 0.08f, 0.12f, 0.018f));
            BuildTag(p, P(0f, 1.50f, wall + 0.012f), Quaternion.Euler(0f, 90f + 90f * s, 0f));
            foreach (float e in new[] { -1f, 1f }) p.Rod(Look.Aluminum, P(e * 0.08f, 1.24f, wall + 0.02f), P(e * 0.08f, 1.40f, wall + 0.02f), 0.01f, 8);
        }

        // ---- Source ----

        static readonly float SourceWidth = new Vector2(F.HalfLength - C.SourceX, F.HalfWidth + C.SourceZ).magnitude;

        static void BuildSource(Transform root, Alliance side)
        {
            Vector3 face = C.Source(side), outward = C.SourceOut(side);
            // Local frame: X along the face, Z into the field.
            var p = new PartBuilder($"{side} source") { Frame = Matrix4x4.TRS(face, Quaternion.LookRotation(outward), Vector3.one) };
            Material color = side == Alliance.Blue ? Look.Blue : Look.Red, glow = side == Alliance.Blue ? Look.BlueGlow : Look.RedGlow;
            float w = SourceWidth, chute = C.ChuteWidth;
            const float mouth = 0.27f;
            p.BoxCollider("Source", new Vector3(0f, WallHeight / 2f, -0.5f), new Vector3(w + 2f, WallHeight, 1f), wallPhysics);

            p.Box(Look.Plate, new Vector3(0f, 0.20f, -0.03f), new Vector3(w, 0.40f, 0.05f));
            p.Box(Look.Clear, new Vector3(0f, 0.64f, -0.03f), new Vector3(w, 0.48f, 0.014f));
            p.Box(color, new Vector3(0f, C.ChuteHeight - 0.03f, -0.025f), new Vector3(w, 0.06f, 0.06f), null, 0.006f);
            p.Box(Look.Dark, new Vector3(0f, C.ChuteHeight + mouth / 2f, -0.055f), new Vector3(chute, mouth, 0.01f), null, 0f);
            p.Box(color, new Vector3(0f, C.ChuteHeight + mouth + 0.03f, -0.025f), new Vector3(w, 0.06f, 0.06f), null, 0.006f);
            p.Box(Look.Clear, new Vector3(0f, 1.60f, -0.03f), new Vector3(w, 0.62f, 0.014f));
            p.Box(Look.Aluminum, new Vector3(0f, 1.94f, -0.03f), new Vector3(w, 0.05f, 0.05f), null, 0.005f);
            p.Box(glow, new Vector3(0f, C.ChuteHeight + mouth + 0.03f, 0.008f), new Vector3(chute, 0.018f, 0.006f), null, 0f);
            foreach (float e in new[] { -1f, 0f, 1f }) p.Box(Look.Aluminum, new Vector3(e * (w / 2f - 0.025f), 0.97f, -0.05f), new Vector3(0.05f, 1.94f, 0.05f), null, 0.005f);
            foreach (float e in new[] { -0.5f, 0.5f }) BuildTag(p, new Vector3(e * w * 0.5f, 1.46f, -0.015f), Quaternion.identity);
            // The slide behind the wall, with the next notes on it.
            Vector3 low = new Vector3(0f, C.ChuteHeight, -0.07f), high = new Vector3(0f, 1.34f, -0.42f);
            p.Beam(Look.Smoked, low, high, chute, 0.012f);
            foreach (float e in new[] { -1f, 1f })
            {
                p.Beam(Look.Aluminum, low + Vector3.right * e * chute / 2f, high + Vector3.right * e * chute / 2f, 0.03f, 0.12f);
                p.Rod(Look.Aluminum, new Vector3(e * chute / 2f, 0f, -0.42f), new Vector3(e * chute / 2f, 1.36f, -0.42f), 0.02f);
            }
            Mesh ring = Shapes.Donut((C.NoteRadius + C.NoteHoleRadius) * 0.5f, C.NoteThickness * 0.5f, 28, 10);
            Quaternion lying = Quaternion.LookRotation(high - low);
            for (int i = 0; i < 4; i++) p.Show(Look.Foam, ring, Vector3.Lerp(low, high, 0.62f) + new Vector3((i - 1.5f) * 0.44f, 0.02f, 0f), lying);

            Fading(p.Build(root, $"{side} source")).Configure(face, outward);
        }

        // ---- Stage ----

        static void BuildStage(Transform root, Alliance side)
        {
            const float top = C.StageTop, size = 0.30f, half = size / 2f, legRadius = C.StageLegRadius, hang = C.StageClearance + 0.03f;
            Material color = side == Alliance.Blue ? Look.Blue : Look.Red, glow = side == Alliance.Blue ? Look.BlueGlow : Look.RedGlow;
            Vector3 middle = C.Point(side, C.StageFromWall, 0f, 0f);
            // X points to the middle of the field. The two sides look alike, so red's is blue's turned around.
            Matrix4x4 frame = Matrix4x4.TRS(middle, Turned(side).rotation, Vector3.one);
            var p = new PartBuilder($"{side} stage");
            for (int i = 0; i < 3; i++)
            {
                // X runs out along one arm to its leg.
                p.Frame = frame * Matrix4x4.Rotate(Quaternion.Euler(0f, 180f + 120f * i, 0f));
                p.Truss(Look.Truss, new Vector3(legRadius, 0.02f, 0f), new Vector3(legRadius, top - size, 0f), size);
                p.Truss(Look.Truss, new Vector3(0.45f, top - half, 0f), new Vector3(legRadius + half, top - half, 0f), size);
                p.Box(Look.Steel, new Vector3(legRadius, 0.006f, 0f), new Vector3(size + 0.16f, 0.012f, size + 0.16f));
                p.Beam(Look.Aluminum, new Vector3(0.58f, hang + 0.03f, 0f), new Vector3(legRadius - half, hang + 0.03f, 0f), 0.05f, 0.05f);
                foreach (float e in new[] { -1f, 1f }) p.Box(Look.Steel, new Vector3(legRadius - 0.10f, C.ChainEnds, e * (half + 0.01f)), new Vector3(0.12f, 0.12f, 0.02f));
                if (i == 0) p.Box(color, new Vector3(legRadius + half + 0.012f, 0.30f, 0f), new Vector3(0.02f, 0.45f, 0.25f), null, 0.004f);
                p.Box(glow, new Vector3((legRadius + 0.6f) / 2f, top + 0.012f, 0f), new Vector3(legRadius - 0.7f, 0.012f, 0.02f), null, 0f);

                p.BoxCollider("Stage leg", new Vector3(legRadius, top / 2f, 0f), new Vector3(size, top, size), wallPhysics);
                Vector3[] Section(float x) => new[]
                {
                    new Vector3(x, top - size, -half), new Vector3(x, top, -half), new Vector3(x, top + 0.09f, 0f), new Vector3(x, top, half), new Vector3(x, top - size, half),
                };
                p.MeshCollider("Stage arm", PartBuilder.Loft(Section(0.3f), Section(legRadius + half)), wallPhysics);
            }

            // The box in the middle has three wide faces, one toward each chain, and three narrow ones toward the legs.
            p.Frame = frame;
            const float narrow = 0.62f;
            float corner = (narrow - 0.5f * C.StageCore) / 0.8660254f;
            Vector3[] Around(float height, float scale) => Enumerable.Range(0, 6).Select(i =>
                Quaternion.Euler(0f, -120f * (i / 2), 0f) * new Vector3(C.StageCore, 0f, i % 2 == 0 ? -corner : corner) * scale + Vector3.up * height).ToArray();
            Vector3[] low = Around(hang, 1f), high = Around(top, 1f);
            for (int i = 0; i < 6; i++)
            {
                int next = (i + 1) % 6;
                p.Beam(Look.Aluminum, low[i], high[i], 0.035f, 0.035f);
                p.Beam(Look.Aluminum, low[i], low[next], 0.04f, 0.04f);
                p.Beam(Look.Aluminum, high[i], high[next], 0.04f, 0.04f);
                Vector3 centre = (low[i] + high[next]) / 2f, along = low[next] - low[i], facing = Vector3.Cross(along, Vector3.up).normalized;
                if (Vector3.Dot(facing, centre - Vector3.up * centre.y) < 0f) facing = -facing;
                Quaternion turn = Quaternion.LookRotation(facing);
                float w = along.magnitude;
                p.Box(Look.Smoked, centre, new Vector3(w - 0.03f, top - hang - 0.03f, 0.008f), turn, 0f);
                if (i % 2 != 0) continue;
                // A wide face, with the closed trap and a tag above it.
                p.Box(Look.White, centre + facing * 0.012f + Vector3.up * (1.12f - centre.y), new Vector3(w * 0.62f, 0.42f, 0.016f), turn);
                p.Box(Look.Dark, centre + facing * 0.022f + Vector3.up * (1.10f - centre.y), new Vector3(w * 0.50f, 0.26f, 0.006f), turn, 0f);
                BuildTag(p, centre + facing * 0.014f + Vector3.up * (1.50f - centre.y), turn);
                p.Box(glow, centre + facing * 0.024f + Vector3.up * (hang - centre.y), new Vector3(w, 0.014f, 0.006f), turn, 0f);
                p.Rod(Look.Aluminum, centre + Vector3.up * (top - centre.y), centre + Vector3.up * (top + 0.48f - centre.y), 0.017f, 12);
                p.Rod(Look.Black, centre + Vector3.up * (top + 0.44f - centre.y), centre + Vector3.up * (top + 0.56f - centre.y), 0.028f, 16);
            }
            p.MeshCollider("Stage box", PartBuilder.Loft(Around(C.StageClearance, 1f), Around(top, 1f), Around(top + 0.45f, 0.08f)), wallPhysics);
            Fading(p.Build(root, $"{side} stage")).Configure(middle, legRadius + 0.2f);

            // The chains move when a robot hangs from them.
            var piece = new PartBuilder($"{side} chain piece");
            for (int i = 0; i < 4; i++)
                piece.Show(Look.Aluminum, Shapes.Donut(0.013f, 0.0042f, 12, 6), Matrix4x4.TRS(new Vector3(0f, 0f, (i - 1.5f) * ChainLook.PieceLength / 4f), Quaternion.Euler(0f, 0f, i % 2 * 90f), new Vector3(1f, 1f, 1.55f)));
            GameObject model = piece.Build(root, "Piece");
            for (int lane = 0; lane < ChainStage.LaneCount; lane++)
            {
                var chain = new GameObject($"{side} chain {lane + 1}");
                chain.transform.SetParent(root, false);
                var parts = new Transform[ChainLook.Pieces];
                for (int i = 0; i < parts.Length; i++)
                {
                    parts[i] = Object.Instantiate(model.transform.GetChild(0).gameObject, chain.transform).transform;
                    parts[i].name = "Piece";
                }
                chain.AddComponent<ChainLook>().Configure(side, lane, parts);
            }
            Object.DestroyImmediate(model);
        }

        // ---- Scenes ----

        /// <summary>Where the robots stand before a match is set up: in a row in front of their own wall.</summary>
        static Vector3 CrescendoStart(int number) => C.Point(number < 3 ? Alliance.Blue : Alliance.Red, 1.2f, 0f, new[] { -2.0f, -0.4f, 3.1f }[number % 3]);

        /// <summary>The arena, with the signs for the game that is played in it.</summary>
        static GameObject PlaceArena(GameObject prefab, Game game)
        {
            var arena = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            if (game != Game.Crescendo) return arena;
            foreach (Renderer r in arena.GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterial == Look.Ribbon) r.sharedMaterial = Look.CrescendoRibbon;
                else if (r.sharedMaterial == Look.BlueRibbon) r.sharedMaterial = Look.CrescendoBlueRibbon;
                else if (r.sharedMaterial == Look.RedRibbon) r.sharedMaterial = Look.CrescendoRedRibbon;
                else if (r.sharedMaterial == Look.Banners[0]) r.sharedMaterial = Look.CrescendoBanner;
            }
            return arena;
        }
    }
}
