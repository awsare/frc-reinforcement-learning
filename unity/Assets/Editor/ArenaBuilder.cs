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
        const float SideFront = 9.4f, EndFront = 14.2f, SideWidth = 38f, EndWidth = 16.8f;

        public static GameObject Build()
        {
            var root = new GameObject("Arena");
            var p = new PartBuilder("Arena");
            BuildFloor(p);
            BuildBoards(root.transform);
            var crowd = new List<Crowd.Group>();
            var audience = new GameObject("Audience").transform;
            audience.SetParent(root.transform, false);
            // The two long sides share one set of people, turned around.
            Stand sideLow = new Stand(SideWidth, 9, 0.8f, 0.32f, 0.5f, 11), sideHigh = new Stand(SideWidth, 10, 0.75f, 0.52f, 4.9f, 12);
            Stand endLow = new Stand(EndWidth, 8, 0.8f, 0.32f, 0.5f, 13), endHigh = new Stand(EndWidth, 9, 0.75f, 0.52f, 4.9f, 14);
            Section(p, audience, crowd, "Side", 0f, SideFront, sideLow, sideHigh, 0);
            Section(p, audience, crowd, "Side", 180f, SideFront, sideLow, sideHigh, 0);
            Section(p, audience, crowd, "Blue end", -90f, EndFront, endLow, endHigh, 1);
            Section(p, audience, crowd, "Red end", 90f, EndFront, endLow, endHigh, 2);
            audience.gameObject.AddComponent<Crowd>().Configure(crowd.ToArray());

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

        /// <summary>One bank of seats and its audience, in two poses.</summary>
        class Stand
        {
            public const int Groups = 5;
            public readonly float width, run, rise, floor;
            public readonly int rows;
            readonly int seed;
            readonly Dictionary<int, (Mesh, Mesh)[]> people = new Dictionary<int, (Mesh, Mesh)[]>();

            public Stand(float width, int rows, float run, float rise, float floor, int seed)
            {
                this.width = width; this.rows = rows; this.run = run; this.rise = rise; this.floor = floor; this.seed = seed;
            }

            public (Mesh sitting, Mesh cheering)[] People(int side)
            {
                if (people.TryGetValue(side, out var made)) return made;
                var r = new System.Random(seed);
                var sit = Enumerable.Range(0, Groups).Select(_ => new List<CombineInstance>()).ToArray();
                var cheer = Enumerable.Range(0, Groups).Select(_ => new List<CombineInstance>()).ToArray();
                // A cast of people to draw from keeps this quick.
                const int cast = 48;
                var bodies = Enumerable.Range(0, cast).Select(i =>
                {
                    int fan = side != 0 ? side : r.Next(1, 3);
                    int shirt = r.NextDouble() < (side == 0 ? 0.45 : 0.72) ? (fan == 1 ? Figures.BlueShirt : Figures.RedShirt) : r.Next(16);
                    var look = Figures.Clothes.Random(r, shirt);
                    return (Figures.Make(Pose.Sitting, look, 4), Figures.Make(Pose.Cheering, look, 4));
                }).ToArray();
                int seats = Mathf.FloorToInt(width / 0.56f);
                for (int row = 0; row < rows; row++)
                    for (int seat = 0; seat < seats; seat++)
                    {
                        float x = (seat - (seats - 1) * 0.5f) * 0.56f;
                        if (Aisle(x) || r.NextDouble() < 0.06) continue;
                        var body = bodies[r.Next(cast)];
                        int group = r.Next(Groups);
                        float size = 0.92f + 0.16f * (float)r.NextDouble();
                        Vector3 at = new Vector3(x + 0.08f * (float)(r.NextDouble() - 0.5), floor + row * rise, row * run + 0.30f);
                        Quaternion turn = Quaternion.Euler(0f, 180f + 24f * (float)(r.NextDouble() - 0.5), 0f);
                        sit[group].Add(new CombineInstance { mesh = body.Item1, transform = Matrix4x4.TRS(at, turn, Vector3.one * size) });
                        cheer[group].Add(new CombineInstance { mesh = body.Item2, transform = Matrix4x4.TRS(at, turn, Vector3.one * size) });
                    }
                return people[side] = Enumerable.Range(0, Groups).Select(g => (Merge(sit[g]), Merge(cheer[g]))).ToArray();
            }

            public bool Aisle(float x) => Mathf.Abs(Mathf.Repeat(x + 3.6f, 7.2f) - 3.6f) > 3.1f;

            static Mesh Merge(List<CombineInstance> parts)
            {
                Mesh m = Figures.Pack(PartBuilder.Combine(parts));
                m.RecalculateBounds();
                m.bounds = new Bounds(m.bounds.center, m.bounds.size + Vector3.one);
                MeshUtility.Optimize(m);
                return SceneBuilder.Keep(m);
            }
        }

        static void Section(PartBuilder p, Transform audience, List<Crowd.Group> crowd, string name, float yaw, float front, Stand low, Stand high, int side)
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

            foreach (var (stand, offset) in new[] { (low, Vector3.zero), (high, deck) })
            {
                var section = new GameObject($"{name} {(stand == low ? "lower" : "upper")}").transform;
                section.SetParent(audience, false);
                section.SetLocalPositionAndRotation(place.MultiplyPoint3x4(offset), Quaternion.Euler(0f, yaw, 0f));
                foreach (var (sitting, cheering) in stand.People(side))
                {
                    var go = new GameObject("People");
                    go.transform.SetParent(section, false);
                    var filter = go.AddComponent<MeshFilter>();
                    filter.sharedMesh = sitting;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = Look.People;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    int fans = side != 0 ? side : crowd.Count % 3;
                    crowd.Add(new Crowd.Group { body = go.transform, filter = filter, sitting = sitting, cheering = cheering, side = fans });
                }
            }
        }

        static void Steps(PartBuilder p, Stand s, float underside)
        {
            for (int i = 0; i < s.rows; i++)
            {
                float y = s.floor + i * s.rise, z = i * s.run;
                float down = Mathf.Max(underside, y - 0.9f);
                p.Box(Look.Seat, new Vector3(0f, (y + down) / 2f, z + s.run / 2f), new Vector3(s.width, y - down, s.run), null, 0.01f);
                for (float x = -s.width / 2f + 0.4f; x < s.width / 2f - 0.3f; x += 0.56f)
                {
                    if (!s.Aisle(x)) p.Box(Look.Steel, new Vector3(x, y + 0.40f, z + 0.42f), new Vector3(0.46f, 0.04f, 0.34f), null, 0f);
                    else if (s.Aisle(x - 0.56f) == false) p.Box(Look.AmberGlow, new Vector3(x + 0.1f, y - 0.03f, z - 0.004f), new Vector3(0.5f, 0.012f, 0.01f), null, 0f);
                }
            }
            if (underside > 0f) return;
            p.Box(Look.Seat, new Vector3(0f, s.floor + 0.2f, -0.05f), new Vector3(s.width, 1.4f, 0.08f));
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
            void Person(Vector3 at, float yaw, Pose pose, int shirt) =>
                p.Show(Look.People, Figures.Make(pose, Figures.Clothes.Random(r, shirt), 12, 0.96f + 0.08f * (float)r.NextDouble()), at + Vector3.down * 0.015f, Quaternion.Euler(0f, yaw, 0f));

            // People close to the field are separate objects, so each can get out of the camera's way.
            var standing = new List<GameObject>();
            var spots = new List<Vector3>();
            void Bystander(Vector3 at, float yaw, Pose pose, int shirt)
            {
                var one = new PartBuilder("Crew");
                one.Show(Look.People, Figures.Make(pose, Figures.Clothes.Random(r, shirt), 12, 0.96f + 0.08f * (float)r.NextDouble()), at + Vector3.down * 0.015f, Quaternion.Euler(0f, yaw, 0f));
                standing.Add(one.Build(root, $"Crew {standing.Count + 1}", false));
                spots.Add(at);
            }

            foreach (float s in new[] { -1f, 1f })
            {
                int shirt = s < 0f ? Figures.BlueShirt : Figures.RedShirt;
                float station = (F.HalfWidth - 0.85f + 2f) / 3f;
                for (int i = 0; i < 3; i++)
                {
                    float z = -2f + station * (i + 0.5f);
                    Bystander(new Vector3(s * 8.86f, 0f, -s * z - 0.2f), s * -90f, Pose.Driving, shirt);
                    Bystander(new Vector3(s * 8.92f, 0f, -s * z + 0.33f), s * -90f, i == 1 ? Pose.Standing : Pose.Driving, shirt);
                    Bystander(new Vector3(s * 9.75f, 0f, -s * z + 0.05f), s * -90f, Pose.Standing, shirt);
                }
                Bystander(new Vector3(s * 8.3f, 0f, s * 3.9f), s * -138f, Pose.Standing, shirt);
                // Referees and field crew along the guardrail.
                foreach (float x in new[] { -5.1f, 1.2f, 5.4f })
                    Bystander(new Vector3(x * s, 0f, s * 4.95f), s > 0f ? 180f : 0f, Pose.Standing, x == 1.2f ? Figures.YellowShirt : Figures.WhiteShirt);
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
                Person(new Vector3(x, 0f, table + 0.62f), 180f, Pose.Sitting, Figures.BlackShirt);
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
                    Spot("Main light", from, to, 84f, 0.45f, 270000f, sx * sz > 0f ? warm : cool, true, 0.10f, 24f);
                    Fixture(fixtures, from, to);
                }
            foreach (float sz in new[] { -1f, 1f })
            {
                Vector3 from = new Vector3(0f, RigHeight - 0.35f, sz * RigZ), to = new Vector3(0f, 0f, -sz * 1.5f);
                Spot("Fill light", from, to, 100f, 0.3f, 120000f, warm, false, 0f, 24f);
                Fixture(fixtures, from, to);
            }
            // Dim color on the audience.
            foreach (float sz in new[] { -1f, 1f })
                foreach (float x in new[] { -11f, 0f, 11f })
                    Spot("Audience light", new Vector3(x, 12f, sz * 11.3f), new Vector3(x * 1.15f, 3f, sz * 20f), 105f, 0.2f, 110000f,
                        x < 0f ? new Color(0.35f, 0.50f, 1f) : x > 0f ? new Color(1f, 0.38f, 0.36f) : new Color(0.70f, 0.66f, 1f), false, 0f, 20f);
            foreach (float s in new[] { -1f, 1f })
                Spot("Audience light", new Vector3(s * 14.5f, 12f, 0f), new Vector3(s * 23f, 3f, 0f), 110f, 0.2f, 130000f, s < 0f ? new Color(0.30f, 0.45f, 1f) : new Color(1f, 0.32f, 0.30f), false, 0f, 20f);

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

        // ---- Haze, exposure and camera effects ----

        static void BuildAir(Transform root)
        {
            const string path = "Assets/Config/Graphics/Arena look.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null) profile = MakeProfile(path);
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
            sky.desiredLuxValue.Override(140f);
            var exposure = Add<Exposure>();
            exposure.mode.Override(ExposureMode.Fixed);
            exposure.fixedExposure.Override(9.2f);
            var fog = Add<Fog>();
            fog.enabled.Override(true);
            fog.colorMode.Override(FogColorMode.ConstantColor);
            fog.color.Override(new Color(0.004f, 0.005f, 0.008f));
            fog.meanFreePath.Override(70f);
            fog.baseHeight.Override(12f);
            fog.maximumHeight.Override(40f);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(new Color(0.86f, 0.90f, 1f));
            fog.globalLightProbeDimmer.Override(0.1f);
            fog.depthExtent.Override(42f);
            fog.anisotropy.Override(0.35f);
            fog.denoisingMode.Override(FogDenoisingMode.Gaussian);
            var tone = Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.ACES);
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
            var color = Add<ColorAdjustments>();
            color.contrast.Override(8f);
            color.saturation.Override(10f);
            var edge = Add<Vignette>();
            edge.intensity.Override(0.22f);
            edge.smoothness.Override(0.5f);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }
    }
}
