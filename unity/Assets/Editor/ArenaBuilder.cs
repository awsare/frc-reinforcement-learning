using System.Collections.Generic;
using System.Linq;
using FrcRl.Show;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using F = FrcRl.FieldSpec;

namespace FrcRl.EditorTools
{
    /// <summary>
    /// The stadium around the field: stands, audience, stage lights and screens. Nothing here has a
    /// collider, so it cannot affect a match.
    /// </summary>
    static class ArenaBuilder
    {
        const float RigHeight = 10f, RigX = 10.6f, RigZ = 5.9f;
        const float Pitch = 0.60f, SideFront = 9.4f, EndFront = 14.2f, SideWidth = 38f, EndWidth = 16.8f;

        public static GameObject Build()
        {
            var root = new GameObject("Arena");
            var p = new PartBuilder("Arena");
            BuildFloor(p);
            BuildBoards(root.transform);
            var crowd = new Seating();
            var audience = new GameObject("Audience").transform;
            audience.SetParent(root.transform, false);
            // The two long sides share one set of people, turned around.
            Stand sideLow = new Stand(SideWidth, 9, 0.8f, 0.32f, 0.5f, 11), sideHigh = new Stand(SideWidth, 10, 0.75f, 0.52f, 4.9f, 12);
            Stand endLow = new Stand(EndWidth, 8, 0.8f, 0.32f, 0.5f, 13), endHigh = new Stand(EndWidth, 9, 0.75f, 0.52f, 4.9f, 14);
            Section(p, crowd, "Side", 0f, SideFront, sideLow, sideHigh, 0);
            Section(p, crowd, "Side", 180f, SideFront, sideLow, sideHigh, 0);
            Section(p, crowd, "Blue end", -90f, EndFront, endLow, endHigh, 1);
            Section(p, crowd, "Red end", 90f, EndFront, endLow, endHigh, 2);
            Crowd.Look[] looks = People.Audience(out Material clothes);
            crowd.Fill(audience.gameObject.AddComponent<Crowd>(), looks, clothes);

            BuildCorners(p);
            BuildRoof(p);
            BuildCrew(p, root.transform);
            p.Build(root.transform, "Building", false);
            BuildScreens(root.transform);
            BuildLights(root.transform);
            BuildAir(root.transform);
            return root;
        }

        // ---- Floor and LED boards ----

        static void BuildFloor(PartBuilder p)
        {
            p.Box(Look.Floor, new Vector3(0f, -0.27f, 0f), new Vector3(64f, 0.5f, 60f), null, 0f);
            // Cable ramps and an aluminum edge where the carpet ends.
            foreach (float s in new[] { -1f, 1f })
            {
                p.Box(Look.Aluminum, new Vector3(0f, -0.008f, s * 5.42f), new Vector3(21.1f, 0.02f, 0.05f));
                p.Box(Look.Aluminum, new Vector3(s * 10.53f, -0.008f, 0f), new Vector3(0.05f, 0.02f, 10.8f));
            }
        }

        static void BuildBoards(Transform root)
        {
            var boards = new GameObject("LED boards").transform;
            boards.SetParent(root, false);
            var frame = new PartBuilder("LED boards");
            void Board(string name, Material face, Vector3 at, float yaw, float length, float height)
            {
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                frame.Box(Look.Black, at - turn * Vector3.forward * 0.09f, new Vector3(length + 0.1f, height + 0.1f, 0.16f), turn);
                var go = new GameObject(name);
                go.transform.SetParent(boards, false);
                go.transform.SetLocalPositionAndRotation(at, turn);
                go.AddComponent<MeshFilter>().sharedMesh = SceneBuilder.Keep(Shapes.Card(length, height, new Rect(0f, 0f, length / (height * 32f), 1f)));
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = face;
                r.shadowCastingMode = ShadowCastingMode.Off;
                go.AddComponent<ScrollingBoard>();
            }
            // Around the floor, facing the field. Cards face +Z.
            foreach (float s in new[] { -1f, 1f })
            {
                float yaw = s < 0f ? 0f : 180f;
                Board("Blue board", Look.BlueRibbon, new Vector3(-5.6f, 0.47f, s * 7.9f), yaw, 10.6f, 0.75f);
                Board("Red board", Look.RedRibbon, new Vector3(5.6f, 0.47f, s * 7.9f), yaw, 10.6f, 0.75f);
                // Along the front of the upper deck.
                Board("Fascia board", Look.Ribbon, new Vector3(0f, 4.15f, s * 16.55f), yaw, SideWidth, 0.8f);
            }
            Board("Blue end board", Look.BlueRibbon, new Vector3(-12.6f, 0.47f, 0f), 90f, 12f, 0.75f);
            Board("Red end board", Look.RedRibbon, new Vector3(12.6f, 0.47f, 0f), -90f, 12f, 0.75f);
            Board("Blue fascia board", Look.BlueRibbon, new Vector3(-20.55f, 4.15f, 0f), 90f, EndWidth, 0.8f);
            Board("Red fascia board", Look.RedRibbon, new Vector3(20.55f, 4.15f, 0f), -90f, EndWidth, 0.8f);
            frame.Build(boards, "Cabinets", false);
        }

        // ---- Stands ----

        /// <summary>Collects every seat in the arena, then decides who sits where.</summary>
        class Seating
        {
            readonly List<Vector4> spots = new List<Vector4>();
            readonly List<int> sides = new List<int>();
            readonly List<float> sizes = new List<float>();

            public void Add(Vector3 at, float yaw, int side, float size)
            {
                spots.Add(new Vector4(at.x, at.y, at.z, yaw));
                sides.Add(side);
                sizes.Add(size);
            }

            public void Fill(Crowd crowd, Crowd.Look[] looks, Material clothes)
            {
                var r = new System.Random(17);
                var by = Enumerable.Range(0, 3).Select(s => Enumerable.Range(0, looks.Length).Where(i => looks[i].side == s).ToArray()).ToArray();
                int last = -1;
                var who = sides.Select(side =>
                {
                    int[] from = by[r.NextDouble() < 0.62 ? side : 0];
                    int pick;
                    do pick = from[r.Next(from.Length)]; while (pick == last); // no twins side by side
                    return last = pick;
                }).ToArray();
                crowd.Configure(looks, clothes, spots.ToArray(), who, sides.ToArray(), sizes.ToArray());
                Debug.Log($"ArenaBuilder: {spots.Count} people in the stands");
            }
        }

        /// <summary>One bank of seats.</summary>
        class Stand
        {
            public readonly float width, run, rise, floor;
            public readonly int rows;
            readonly int seed;

            public Stand(float width, int rows, float run, float rise, float floor, int seed)
            {
                this.width = width; this.rows = rows; this.run = run; this.rise = rise; this.floor = floor; this.seed = seed;
            }

            /// <summary>Fills most seats. Side 0 is shared by fans of both alliances.</summary>
            public void Seat(Seating seating, Matrix4x4 place, float yaw, int side)
            {
                var r = new System.Random(seed + (int)yaw);
                int seats = Mathf.FloorToInt(width / Pitch);
                for (int row = 0; row < rows; row++)
                    for (int seat = 0; seat < seats; seat++)
                    {
                        float x = (seat - (seats - 1) * 0.5f) * Pitch;
                        if (Aisle(x) || r.NextDouble() < 0.05) continue;
                        // Fans sit nearer their own end.
                        Vector3 at = place.MultiplyPoint3x4(new Vector3(x + 0.05f * (float)(r.NextDouble() - 0.5), floor + row * rise, row * run + 0.19f));
                        int fan = side != 0 ? side : r.NextDouble() < 0.5 - at.x * 0.02 ? 1 : 2;
                        seating.Add(at, yaw + 180f + 20f * (float)(r.NextDouble() - 0.5), fan, 0.94f + 0.10f * (float)r.NextDouble());
                    }
            }

            public bool Aisle(float x) => Mathf.Abs(Mathf.Repeat(x + 3.6f, 7.2f) - 3.6f) > 3.1f;
        }

        static void Section(PartBuilder p, Seating crowd, string name, float yaw, float front, Stand low, Stand high, int side)
        {
            // Local frame: X along the seats, Z away from the field.
            Matrix4x4 place = Matrix4x4.Rotate(Quaternion.Euler(0f, yaw, 0f)) * Matrix4x4.Translate(new Vector3(0f, 0f, front));
            p.Frame = place;
            float back = low.rows * low.run;
            Steps(p, low, 0f);
            Vector3 deck = new Vector3(0f, 0f, back - 0.25f);
            p.Frame = place * Matrix4x4.Translate(deck);
            Steps(p, high, 3.6f);
            p.Box(Look.Black, new Vector3(0f, 4.15f, 0.12f), new Vector3(high.width + 0.3f, 1.3f, 0.2f));
            p.Rod(Look.Aluminum, new Vector3(-high.width / 2f, 5.15f, 0.05f), new Vector3(high.width / 2f, 5.15f, 0.05f), 0.025f, 8);
            p.Box(Look.Clear, new Vector3(0f, 4.95f, 0.05f), new Vector3(high.width, 0.36f, 0.012f));
            p.Frame = Matrix4x4.identity;

            low.Seat(crowd, place, yaw, side);
            high.Seat(crowd, place * Matrix4x4.Translate(deck), yaw, side);
        }

        static void Steps(PartBuilder p, Stand s, float underside)
        {
            for (int i = 0; i < s.rows; i++)
            {
                float y = s.floor + i * s.rise, z = i * s.run;
                float down = Mathf.Max(underside, y - 0.9f);
                p.Box(Look.Seat, new Vector3(0f, (y + down) / 2f, z + s.run / 2f), new Vector3(s.width, y - down, s.run), null, 0.01f);
                for (float x = -s.width / 2f + 0.4f; x < s.width / 2f - 0.3f; x += Pitch)
                {
                    if (!s.Aisle(x)) p.Box(Look.Steel, new Vector3(x, y + 0.42f, z + 0.60f), new Vector3(0.50f, 0.05f, 0.36f), null, 0f);
                    else if (s.Aisle(x - Pitch) == false) p.Box(Look.AmberGlow, new Vector3(x + 0.1f, y - 0.03f, z - 0.004f), new Vector3(0.5f, 0.012f, 0.01f), null, 0f);
                }
            }
            if (underside > 0f) return;
            p.Box(Look.Seat, new Vector3(0f, s.floor + 0.2f, -0.10f), new Vector3(s.width, 1.4f, 0.08f));
            p.Rod(Look.Aluminum, new Vector3(-s.width / 2f, s.floor + 0.95f, -0.05f), new Vector3(s.width / 2f, s.floor + 0.95f, -0.05f), 0.025f, 8);
        }

        /// <summary>Tall drapes close the gaps between the stands.</summary>
        static void BuildCorners(PartBuilder p)
        {
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    Vector3 a = new Vector3(sx * 14.6f, 0f, sz * 19f), b = new Vector3(sx * 22f, 0f, sz * 9f), along = (b - a).normalized;
                    Vector3 inward = Vector3.Cross(along, Vector3.up);
                    if (Vector3.Dot(inward, a) > 0f) inward = -inward;
                    const int folds = 46;
                    for (int i = 0; i < folds; i++)
                    {
                        Vector3 at = Vector3.Lerp(a, b, (i + 0.5f) / folds) + inward * (i % 2 == 0 ? 0f : 0.12f);
                        p.Rod(Look.Drape, at + Vector3.up * 0.02f, at + Vector3.up * 11f, 0.17f, 8);
                    }
                    Vector3 middle = (a + b) * 0.5f + inward * 0.5f;
                    p.Show(Look.Banners[sx < 0f ? 0 : sz < 0f ? 1 : 2], Shapes.Card(2.9f, 5.8f), middle + Vector3.up * 5.6f, Quaternion.LookRotation(inward));
                    p.Rod(Look.Aluminum, middle + along * 1.6f + Vector3.up * 8.55f, middle - along * 1.6f + Vector3.up * 8.55f, 0.03f, 8);
                }
        }

        // ---- Roof and rig ----

        static void BuildRoof(PartBuilder p)
        {
            p.Box(Look.Drape, new Vector3(0f, 17.2f, 0f), new Vector3(64f, 0.3f, 60f), null, 0f);
            foreach (float s in new[] { -1f, 1f })
            {
                p.Box(Look.Drape, new Vector3(0f, 8.5f, s * 26.5f), new Vector3(64f, 17.5f, 0.3f), null, 0f);
                p.Box(Look.Drape, new Vector3(s * 30f, 8.5f, 0f), new Vector3(0.3f, 17.5f, 60f), null, 0f);
                p.Truss(Look.Truss, new Vector3(-RigX, RigHeight, s * RigZ), new Vector3(RigX, RigHeight, s * RigZ), 0.45f);
                p.Truss(Look.Truss, new Vector3(s * RigX, RigHeight, -RigZ - 0.22f), new Vector3(s * RigX, RigHeight, RigZ + 0.22f), 0.45f);
                p.Truss(Look.Truss, new Vector3(-17f, 12.2f, s * 11.5f), new Vector3(17f, 12.2f, s * 11.5f), 0.45f);
                foreach (float x in new[] { -RigX, 0f, RigX })
                {
                    p.Rod(Look.Powder, new Vector3(x, RigHeight + 0.2f, s * RigZ), new Vector3(x, 17.1f, s * RigZ), 0.02f, 6);
                    p.Box(Look.Powder, new Vector3(x, RigHeight + 0.75f, s * RigZ), new Vector3(0.22f, 0.45f, 0.22f)); // hoist
                    p.Rod(Look.Powder, new Vector3(x * 1.5f, 12.4f, s * 11.5f), new Vector3(x * 1.5f, 17.1f, s * 11.5f), 0.02f, 6);
                }
                // Speakers hang in curved stacks at the corners.
                foreach (float x in new[] { -12.6f, 12.6f })
                    for (int i = 0; i < 8; i++)
                    {
                        float lean = 2f + i * i * 0.55f, y = 11.2f - i * 0.36f, outBy = 0.0045f * i * i;
                        Quaternion turn = Quaternion.Euler(0f, Mathf.Atan2(x, s * 7.4f) * Mathf.Rad2Deg, 0f) * Quaternion.Euler(lean, 0f, 0f);
                        Vector3 at = new Vector3(x, y, s * 7.4f) - turn * Vector3.forward * outBy * 4f;
                        p.Box(Look.Black, at, new Vector3(1.1f, 0.34f, 0.55f), turn, 0.02f);
                        p.Box(Look.Powder, at + turn * new Vector3(0f, 0f, 0.28f), new Vector3(1.0f, 0.28f, 0.02f), turn);
                    }
            }
            for (int i = -4; i <= 4; i++) p.Truss(Look.Truss, new Vector3(i * 6.5f, 16.2f, -26f), new Vector3(i * 6.5f, 16.2f, 26f), 0.8f, 0.04f);
        }

        // ---- People working the event ----

        static void BuildCrew(PartBuilder p, Transform root)
        {
            var r = new System.Random(21);
            Transform crew = new GameObject("Crew").transform;
            crew.SetParent(root, false);
            // Each person can get out of the camera's way.
            var standing = new List<GameObject>();
            var spots = new List<Vector3>();
            void Person(Vector3 at, float yaw, Pose pose, string name, string shirt)
            {
                GameObject one = People.Add(crew, name, shirt, pose, at + Vector3.down * 0.01f, yaw + 16f * (float)(r.NextDouble() - 0.5), 0.97f + 0.06f * (float)r.NextDouble(), (float)r.NextDouble());
                if (pose == Pose.Sitting) return;
                standing.Add(one);
                spots.Add(at);
            }

            foreach (float s in new[] { -1f, 1f })
            {
                int next = s < 0f ? 0 : 3;
                void Team(Vector3 at, float yaw, Pose pose)
                {
                    string name = People.Team[next++ % People.Team.Length], shirt = s < 0f ? "blue" : "red";
                    bool own = s < 0f ? name == "Male_Adult_17" : name == "Male_Adult_10"; // their own jacket is already the right color
                    Person(at, yaw, pose, name, own ? "own" : shirt);
                }
                float station = (F.HalfWidth - 0.85f + 2f) / 3f;
                for (int i = 0; i < 3; i++)
                {
                    float z = -2f + station * (i + 0.5f);
                    Team(new Vector3(s * 8.92f, 0f, -s * z - 0.30f), s * -90f, Pose.Driving);
                    Team(new Vector3(s * 8.97f, 0f, -s * z + 0.38f), s * -90f, i == 1 ? Pose.Standing : Pose.Driving);
                    Team(new Vector3(s * 9.80f, 0f, -s * z + 0.05f), s * -90f, Pose.Standing);
                }
                Team(new Vector3(s * 8.3f, 0f, s * 3.9f), s * -138f, Pose.Standing);
                // Referees and field crew along the guardrail.
                foreach (float x in new[] { -5.1f, 2.9f, 5.4f })
                    Person(new Vector3(x * s, 0f, s * 4.95f), s > 0f ? 180f : 0f, Pose.Standing,
                        x == 2.9f ? (s > 0f ? "Male_Adult_20" : "Female_Adult_01") : (x > 0f) == (s > 0f) ? "Male_Adult_16" : "Female_Adult_08", x == 2.9f ? "yellow" : "stripes");
            }
            root.gameObject.AddComponent<StepAside>().Configure(standing.ToArray(), spots.ToArray());
            // Scoring table.
            const float table = 6.6f;
            p.Box(Look.Drape, new Vector3(0f, 0.36f, table), new Vector3(4.6f, 0.74f, 0.7f), null, 0.01f);
            p.Box(Look.Black, new Vector3(0f, 0.745f, table), new Vector3(4.7f, 0.03f, 0.76f));
            for (int i = 0; i < 4; i++)
            {
                float x = -1.65f + i * 1.1f;
                p.Box(Look.Black, new Vector3(x, 1.0f, table - 0.12f), new Vector3(0.56f, 0.33f, 0.03f), Quaternion.Euler(8f, 0f, 0f));
                p.Box(Look.WhiteGlow, new Vector3(x, 1.0f, table - 0.101f), new Vector3(0.53f, 0.30f, 0.004f), Quaternion.Euler(8f, 0f, 0f));
                p.Box(Look.Steel, new Vector3(x, 0.42f, table + 0.86f), new Vector3(0.46f, 0.05f, 0.42f), null, 0.01f);
                p.Rod(Look.Powder, new Vector3(x, 0f, table + 0.86f), new Vector3(x, 0.42f, table + 0.86f), 0.03f, 8);
                Person(new Vector3(x, 0f, table + 0.42f), 180f, Pose.Sitting, new[] { "Male_Adult_09", "Female_Adult_13", "Male_Adult_20", "Female_Adult_08" }[i], "own");
            }
        }

        // ---- Screens ----

        public static readonly Vector2 SideScreen = new Vector2(8.96f, 3.36f), EndScreen = new Vector2(10.24f, 3.84f);

        static void BuildScreens(Transform root)
        {
            var holder = new GameObject("Big screens").transform;
            holder.SetParent(root, false);
            var frame = new PartBuilder("Big screens");
            void Hang(string name, Vector3 at, Vector2 size)
            {
                Vector3 toField = new Vector3(-at.x, 0f, -at.z).normalized;
                Quaternion turn = Quaternion.LookRotation(toField) * Quaternion.Euler(7f, 0f, 0f);
                frame.Box(Look.Black, at - turn * Vector3.forward * 0.17f, new Vector3(size.x + 0.24f, size.y + 0.24f, 0.3f), turn, 0.02f);
                Material trim = at.x < -1f ? Look.BlueGlow : at.x > 1f ? Look.RedGlow : Look.WhiteGlow;
                foreach (float s in new[] { -1f, 1f }) frame.Box(trim, at + turn * new Vector3(0f, s * (size.y / 2f + 0.09f), -0.01f), new Vector3(size.x + 0.2f, 0.03f, 0.03f), turn, 0f);
                foreach (float s in new[] { -0.38f, 0.38f })
                {
                    Vector3 hook = at + turn * new Vector3(s * size.x, size.y / 2f + 0.1f, -0.17f);
                    frame.Rod(Look.Powder, hook, new Vector3(hook.x, 17f, hook.z), 0.025f, 6);
                }
                var go = new GameObject(name);
                go.transform.SetParent(holder, false);
                go.transform.SetLocalPositionAndRotation(at, turn);
                go.AddComponent<MeshFilter>().sharedMesh = SceneBuilder.Keep(Shapes.Card(size.x, size.y));
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = Look.Screen;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            foreach (float s in new[] { -1f, 1f })
            {
                Hang("Side screen", new Vector3(0f, 6.9f, s * 15.2f), SideScreen);
                Hang("End screen", new Vector3(s * 19f, 7.2f, 0f), EndScreen);
            }
            frame.Build(holder, "Cabinets", false);
        }

        // ---- Lights ----

        static void BuildLights(Transform root)
        {
            var holder = new GameObject("Lights").transform;
            holder.SetParent(root, false);
            var fixtures = new PartBuilder("Light fixtures");

            Light Spot(string name, Vector3 from, Vector3 to, float cone, float inner, float candela, Color color, bool shadows, float haze, float range)
            {
                var go = new GameObject(name);
                go.transform.SetParent(holder, false);
                go.transform.SetLocalPositionAndRotation(from, Quaternion.LookRotation(to - from));
                HDAdditionalLightData hd = go.AddHDLight(LightType.Spot);
                Light l = go.GetComponent<Light>();
                l.spotAngle = cone;
                l.innerSpotAngle = cone * inner;
                l.lightUnit = LightUnit.Candela;
                l.intensity = candela;
                l.color = color;
                l.range = range;
                hd.EnableShadows(shadows);
                hd.affectsVolumetric = haze > 0f;
                hd.volumetricDimmer = haze;
                hd.shapeRadius = 0.15f;
                hd.SetShadowResolutionOverride(true);
                hd.SetShadowResolution(1024);
                return l;
            }

            // Four main lights from the corners model the robots; two from the sides fill in.
            Color warm = new Color(1f, 0.955f, 0.89f), cool = new Color(0.86f, 0.93f, 1f);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sz in new[] { -1f, 1f })
                {
                    Vector3 from = new Vector3(sx * 7.6f, RigHeight - 0.35f, sz * RigZ), to = new Vector3(sx * 2.4f, 0f, -sz * 0.6f);
                    Spot("Main light", from, to, 84f, 0.45f, 330000f, sx * sz > 0f ? warm : cool, true, 0.10f, 24f);
                    Fixture(fixtures, from, to);
                }
            foreach (float sz in new[] { -1f, 1f })
            {
                Vector3 from = new Vector3(0f, RigHeight - 0.35f, sz * RigZ), to = new Vector3(0f, 0f, -sz * 1.5f);
                Spot("Fill light", from, to, 100f, 0.3f, 170000f, warm, false, 0f, 24f);
                Fixture(fixtures, from, to);
            }
            // House lights keep the audience bright, with a hint of color toward each alliance's end.
            Color blueSide = new Color(0.72f, 0.84f, 1f), redSide = new Color(1f, 0.80f, 0.76f), middle = new Color(1f, 0.97f, 0.93f);
            foreach (float sz in new[] { -1f, 1f })
                foreach (float x in new[] { -13f, 0f, 13f })
                    Spot("Audience light", new Vector3(x, 14.5f, sz * 7.5f), new Vector3(x * 1.1f, 3.5f, sz * 18f), 112f, 0.25f, 720000f, x < 0f ? blueSide : x > 0f ? redSide : middle, false, 0f, 30f);
            foreach (float s in new[] { -1f, 1f })
                Spot("Audience light", new Vector3(s * 11.5f, 14.5f, 0f), new Vector3(s * 22f, 3.5f, 0f), 112f, 0.25f, 720000f, s < 0f ? blueSide : redSide, false, 0f, 30f);

            // Moving lights around the rig.
            var beams = new List<LightShow.Beam>();
            var spots = new List<Vector3>();
            foreach (float sz in new[] { -1f, 1f }) foreach (float x in new[] { -9.2f, -5.4f, -2.2f, 2.2f, 5.4f, 9.2f }) spots.Add(new Vector3(x, RigHeight - 0.24f, sz * RigZ));
            foreach (float sx in new[] { -1f, 1f }) foreach (float z in new[] { -2.6f, 2.6f }) spots.Add(new Vector3(sx * RigX, RigHeight - 0.24f, z));
            var basePart = new PartBuilder("Moving light");
            basePart.Box(Look.Black, new Vector3(0f, -0.06f, 0f), new Vector3(0.30f, 0.12f, 0.30f), null, 0.02f);
            foreach (float s in new[] { -1f, 1f }) basePart.Box(Look.Black, new Vector3(s * 0.17f, -0.27f, 0f), new Vector3(0.045f, 0.36f, 0.14f), null, 0.01f);
            var headPart = new PartBuilder("Moving light head");
            headPart.Show(Look.Black, Shapes.Cylinder(0.125f, 0.40f, 20), Vector3.zero, Quaternion.Euler(90f, 0f, 0f));
            headPart.Show(Look.Powder, Shapes.Tube(0.14f, 0.10f, 0.05f, 24), new Vector3(0f, 0f, 0.20f), Quaternion.Euler(90f, 0f, 0f));
            GameObject yokeModel = new GameObject("Yoke"), headModel = new GameObject("Head");
            basePart.Build(yokeModel.transform, "Look", false);
            headPart.Build(headModel.transform, "Look", false);
            Mesh lensMesh = SceneBuilder.Keep(Shapes.Cylinder(0.10f, 0.012f, 20));
            foreach (Vector3 at in spots)
            {
                Transform yoke = Object.Instantiate(yokeModel, holder).transform;
                yoke.name = "Moving light";
                yoke.localPosition = at;
                Transform head = Object.Instantiate(headModel, yoke).transform;
                head.name = "Head";
                head.localPosition = new Vector3(0f, -0.36f, 0f);
                var lens = new GameObject("Lens");
                lens.transform.SetParent(head, false);
                lens.transform.SetLocalPositionAndRotation(new Vector3(0f, 0f, 0.215f), Quaternion.Euler(90f, 0f, 0f));
                lens.AddComponent<MeshFilter>().sharedMesh = lensMesh;
                var r = lens.AddComponent<MeshRenderer>();
                r.sharedMaterial = Look.Lens;
                r.shadowCastingMode = ShadowCastingMode.Off;
                Light l = Spot("Beam", Vector3.zero, Vector3.forward, 11f, 0.6f, 60000f, Color.white, false, 16f, 30f);
                l.GetComponent<HDAdditionalLightData>().lightDimmer = 0.22f;
                l.transform.SetParent(head, false);
                l.transform.SetLocalPositionAndRotation(new Vector3(0f, 0f, 0.22f), Quaternion.identity);
                beams.Add(new LightShow.Beam { yoke = yoke, head = head, light = l, lens = r });
            }
            Object.DestroyImmediate(yokeModel);
            Object.DestroyImmediate(headModel);
            holder.gameObject.AddComponent<LightShow>().Configure(beams.ToArray(), 260000f);
            fixtures.Build(holder, "Fixtures", false);
        }

        static void Fixture(PartBuilder p, Vector3 from, Vector3 to)
        {
            Quaternion aim = Quaternion.LookRotation(to - from);
            Vector3 back = from - aim * Vector3.forward * 0.12f;
            p.Box(Look.Black, back - aim * Vector3.forward * 0.16f, new Vector3(0.52f, 0.40f, 0.30f), aim, 0.02f);
            p.Box(Look.Lens, back + aim * Vector3.forward * 0.0f, new Vector3(0.44f, 0.32f, 0.01f), aim, 0f);
            foreach (float s in new[] { -1f, 1f })
            {
                p.Box(Look.Black, back + aim * new Vector3(s * 0.30f, 0f, 0.08f), new Vector3(0.01f, 0.36f, 0.22f), aim * Quaternion.Euler(0f, s * 25f, 0f), 0f);
                p.Box(Look.Black, back + aim * new Vector3(0f, s * 0.24f, 0.08f), new Vector3(0.44f, 0.01f, 0.22f), aim * Quaternion.Euler(s * -25f, 0f, 0f), 0f);
            }
        }

        // ---- The stage behind the menu ----

        /// <summary>A small turntable beside the field with a copy of each alliance's first robot. Only looks, no physics.</summary>
        public static Showroom BuildShowroom(Field field)
        {
            // In the aisle, seen along the length of the field.
            var showroom = new GameObject("Showroom");
            Vector3 at = new Vector3(0f, 0f, -6.45f);
            showroom.transform.position = at;
            Transform root = new GameObject("Parts").transform;
            root.SetParent(showroom.transform, false);
            var fixedPart = new PartBuilder("Stage");
            fixedPart.Show(Look.Black, Shapes.Cylinder(0.80f, 0.16f, 64), new Vector3(0f, 0.08f, 0f), Quaternion.identity);
            fixedPart.Show(Look.WhiteGlow, Shapes.Tube(0.815f, 0.79f, 0.02f, 64), new Vector3(0f, 0.13f, 0f), Quaternion.identity);
            fixedPart.Build(root, "Stage", true);
            var table = new GameObject("Turntable").transform;
            table.SetParent(root, false);
            table.localPosition = new Vector3(0f, 0.17f, 0f);
            table.localRotation = Quaternion.Euler(0f, 30f, 0f);
            var top = new PartBuilder("Turntable");
            top.Show(Look.Plate, Shapes.Cylinder(0.76f, 0.02f, 64), Vector3.zero, Quaternion.identity);
            top.Build(table, "Top", false);
            GameObject Copy(Alliance side)
            {
                Robot from = field.GetComponentsInChildren<Robot>().First(r => r.Alliance == side);
                GameObject copy = CopyLook(from.transform, table);
                copy.name = $"{side} robot";
                copy.transform.SetLocalPositionAndRotation(new Vector3(0f, 0.012f, 0f), Quaternion.identity);
                copy.SetActive(side == Alliance.Blue);
                return copy;
            }
            GameObject blue = Copy(Alliance.Blue), red = Copy(Alliance.Red);
            Vector3 eye = at + new Vector3(-2.72f, 1.22f, 0.30f), middle = at + new Vector3(0f, 0.74f, 0f);
            Light Lamp(string name, Vector3 from, float cone, float candela, Color color, bool shadows)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(middle - from));
                HDAdditionalLightData hd = go.AddHDLight(LightType.Spot);
                Light l = go.GetComponent<Light>();
                l.spotAngle = cone;
                l.innerSpotAngle = cone * 0.5f;
                l.lightUnit = LightUnit.Candela;
                l.intensity = candela;
                l.color = color;
                l.range = 9f;
                hd.EnableShadows(shadows);
                hd.affectsVolumetric = false;
                hd.shapeRadius = 0.2f;
                hd.SetShadowResolutionOverride(true);
                hd.SetShadowResolution(1024);
                return l;
            }
            Lamp("Key light", at + new Vector3(-2.6f, 3.4f, -2.2f), 50f, 110000f, new Color(1f, 0.96f, 0.90f), true);
            Lamp("Soft light", at + new Vector3(-2.4f, 1.8f, 2.2f), 55f, 30000f, new Color(0.85f, 0.92f, 1f), false);
            Light rim = Lamp("Rim light", at + new Vector3(1.1f, 2.9f, 1.5f), 80f, 45000f, new Color(0.25f, 0.5f, 1f), false);
            var show = showroom.AddComponent<Showroom>();
            show.Configure(blue, red, table, root.gameObject, rim, eye, middle);
            root.gameObject.SetActive(false);
            return show;
        }

        /// <summary>Copies only the visible parts of an object.</summary>
        static GameObject CopyLook(Transform from, Transform parent)
        {
            var go = new GameObject(from.name);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(from.localPosition, from.localRotation);
            go.transform.localScale = from.localScale;
            if (from.TryGetComponent(out MeshRenderer r) && r.enabled && from.TryGetComponent(out MeshFilter f))
            {
                go.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                var copy = go.AddComponent<MeshRenderer>();
                copy.sharedMaterials = r.sharedMaterials;
                copy.shadowCastingMode = r.shadowCastingMode;
            }
            foreach (Transform child in from) if (child.gameObject.activeSelf && child.GetComponentInChildren<MeshRenderer>() != null) CopyLook(child, go.transform);
            return go;
        }

        // ---- Haze, exposure and camera effects ----

        static void BuildAir(Transform root)
        {
            const string path = "Assets/Config/Graphics/Arena look.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null || !profile.Has<DepthOfField>()) profile = MakeProfile(path);
            var volume = new GameObject("Look").AddComponent<Volume>();
            volume.transform.SetParent(root, false);
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            var probe = new GameObject("Reflections").AddComponent<HDAdditionalReflectionData>();
            probe.transform.SetParent(root, false);
            probe.transform.localPosition = new Vector3(0f, 3.4f, 0f);
            probe.mode = ProbeSettings.Mode.Realtime;
            probe.realtimeMode = ProbeSettings.RealtimeMode.OnEnable;
            probe.influenceVolume.shape = InfluenceShape.Box;
            probe.influenceVolume.boxSize = new Vector3(58f, 34f, 52f);
            probe.influenceVolume.boxBlendDistancePositive = probe.influenceVolume.boxBlendDistanceNegative = Vector3.one * 0.5f;
        }

        static VolumeProfile MakeProfile(string path)
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            T Add<T>() where T : VolumeComponent
            {
                T c = profile.Add<T>();
                c.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(c, profile);
                return c;
            }
            var world = Add<VisualEnvironment>();
            world.skyType.Override((int)SkyType.HDRI);
            world.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            var sky = Add<HDRISky>();
            sky.hdriSky.Override(AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/Art/Sky/circus_arena_2k.hdr"));
            sky.skyIntensityMode.Override(SkyIntensityMode.Lux);
            sky.desiredLuxValue.Override(520f);
            var exposure = Add<Exposure>();
            exposure.mode.Override(ExposureMode.Fixed);
            exposure.fixedExposure.Override(9.2f);
            var fog = Add<Fog>();
            fog.enabled.Override(true);
            fog.colorMode.Override(FogColorMode.ConstantColor);
            fog.color.Override(new Color(0.03f, 0.04f, 0.06f));
            fog.meanFreePath.Override(230f);
            fog.baseHeight.Override(12f);
            fog.maximumHeight.Override(40f);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(new Color(0.86f, 0.90f, 1f));
            fog.globalLightProbeDimmer.Override(0.1f);
            fog.depthExtent.Override(42f);
            fog.anisotropy.Override(0.35f);
            fog.denoisingMode.Override(FogDenoisingMode.Gaussian);
            var tone = Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.Neutral);
            var bloom = Add<Bloom>();
            bloom.intensity.Override(0.12f);
            bloom.scatter.Override(0.62f);
            bloom.threshold.Override(0f);
            var ao = Add<ScreenSpaceAmbientOcclusion>();
            ao.intensity.Override(1.3f);
            ao.radius.Override(0.9f);
            ao.directLightingStrength.Override(0.25f);
            var mirror = Add<ScreenSpaceReflection>();
            mirror.enabled.Override(true);
            var bounce = Add<GlobalIllumination>();
            bounce.enable.Override(false);
            var contact = Add<ContactShadows>();
            contact.enable.Override(false);
            var blur = Add<MotionBlur>();
            blur.intensity.Override(0.35f);
            blur.maximumVelocity.Override(120f);
            var focus = Add<DepthOfField>(); // the menu turns this on
            focus.focusMode.Override(DepthOfFieldMode.Off);
            focus.nearFocusStart.Override(0f);
            focus.nearFocusEnd.Override(0.1f);
            focus.farFocusStart.Override(3.6f);
            focus.farFocusEnd.Override(8.5f);
            var color = Add<ColorAdjustments>();
            color.contrast.Override(16f);
            color.saturation.Override(17f);
            var edge = Add<Vignette>();
            edge.intensity.Override(0.12f);
            edge.smoothness.Override(0.5f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }
    }
}
