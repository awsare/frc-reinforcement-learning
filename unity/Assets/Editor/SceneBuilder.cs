using System.Linq;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using F = FrcRl.FieldSpec;

namespace FrcRl.EditorTools
{
    /// <summary>
    /// Builds the field, cargo, robots and scene from the numbers in FieldSpec and RobotSpec.
    /// Everything in Assets/Generated is overwritten on each run; Assets/Config is not.
    /// </summary>
    [NoAutoStaticsCleanup] // assets are reassigned on every build
    public static class SceneBuilder
    {
        public const string Generated = "Assets/Generated";
        public const string ScenePath = Generated + "/Match.unity";
        public const string TrainingScenePath = Generated + "/Training.unity";
        const string SpecPath = "Assets/Config/RobotSpec.asset";

        static Material carpet, darkMetal, metal, truss, clear, white, blue, red, blueTape, redTape, black, yellow, orange, green;
        static PhysicsMaterial carpetPhysics, wallPhysics, bumperPhysics, cargoPhysics;

        [MenuItem("FRC/Rebuild Match Scene")]
        static void Rebuild()
        {
            if (EditorUtility.DisplayDialog("Rebuild scene?", $"This replaces everything in {Generated}, including changes you made to the scene.", "Rebuild", "Cancel"))
                BuildAll();
        }

        public static void BuildAll()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Generated);
            AssetDatabase.CreateFolder("Assets", "Generated");
            foreach (string f in new[] { "Meshes", "Materials", "Prefabs" }) AssetDatabase.CreateFolder(Generated, f);

            ProjectSetup();
            MakeMaterials();
            RobotSpec spec = AssetDatabase.LoadAssetAtPath<RobotSpec>(SpecPath);
            if (spec == null) AssetDatabase.CreateAsset(spec = ScriptableObject.CreateInstance<RobotSpec>(), SpecPath);

            GameObject field = BuildField(BuildCargo(Alliance.Blue), BuildCargo(Alliance.Red));
            GameObject blueRobot = BuildRobot(Alliance.Blue, spec), redRobot = BuildRobot(Alliance.Red, spec);
            BuildTrainingScene(field, blueRobot, redRobot);
            BuildScene(field, blueRobot, redRobot);
            AssetDatabase.SaveAssets();
            Debug.Log("SceneBuilder: done");
        }

        static void ProjectSetup()
        {
            Time.fixedDeltaTime = 0.02f;
            Physics.bounceThreshold = 0.5f;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;
        }

        // ---- Materials ----

        static void MakeMaterials()
        {
            carpet = Paint("Carpet", new Color(0.17f, 0.17f, 0.18f), 0.02f);
            darkMetal = Paint("Dark metal", new Color(0.22f, 0.24f, 0.28f), 0.3f);
            metal = Paint("Metal", new Color(0.42f, 0.46f, 0.54f), 0.35f);
            truss = Paint("Truss", new Color(0.70f, 0.72f, 0.76f), 0.4f);
            clear = Paint("Clear plastic", new Color(0.75f, 0.85f, 0.95f, 0.22f), 0.6f);
            white = Paint("White", new Color(0.90f, 0.90f, 0.90f), 0.2f);
            blue = Paint("Blue", new Color(0.05f, 0.20f, 0.80f), 0.2f);
            red = Paint("Red", new Color(0.80f, 0.06f, 0.06f), 0.2f);
            blueTape = Paint("Blue tape", new Color(0.05f, 0.15f, 0.75f), 0f);
            redTape = Paint("Red tape", new Color(0.70f, 0.05f, 0.05f), 0f);
            black = Paint("Black", new Color(0.03f, 0.03f, 0.03f), 0.1f);
            yellow = Paint("Yellow", new Color(0.90f, 0.75f, 0.05f), 0.1f);
            orange = Paint("Orange", new Color(0.95f, 0.40f, 0.05f), 0.2f);
            green = Paint("Green", new Color(0.35f, 0.65f, 0.20f), 0.2f);

            // Bounciness is multiplied on contact, so ball x carpet gives the manual's drop-test rebound.
            carpetPhysics = Surface("Carpet surface", 0.8f, 0.905f);
            wallPhysics = Surface("Wall surface", 0.3f, 0.55f);
            bumperPhysics = Surface("Bumper surface", 0.4f, 0.35f);
            cargoPhysics = Surface("Cargo surface", 0.8f, 0.93f);
        }

        static Material Paint(string name, Color color, float smoothness)
        {
            var m = new Material(Shader.Find("Standard")) { name = name, color = color };
            m.SetFloat("_Glossiness", smoothness);
            if (color.a < 1f)
            {
                m.SetFloat("_Mode", 3f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.One);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            AssetDatabase.CreateAsset(m, $"{Generated}/Materials/{name}.mat");
            return m;
        }

        static PhysicsMaterial Surface(string name, float friction, float bounce)
        {
            var m = new PhysicsMaterial(name)
            {
                staticFriction = friction, dynamicFriction = friction, bounciness = bounce,
                frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Multiply,
            };
            AssetDatabase.CreateAsset(m, $"{Generated}/Materials/{name}.physicMaterial");
            return m;
        }

        // ---- Cargo ----

        static GameObject BuildCargo(Alliance alliance)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"Cargo {alliance}";
            go.transform.localScale = Vector3.one * F.CargoRadius * 2f;
            go.GetComponent<Renderer>().sharedMaterial = alliance == Alliance.Blue ? blue : red;
            go.GetComponent<SphereCollider>().sharedMaterial = cargoPhysics;
            var body = go.AddComponent<Rigidbody>();
            body.mass = F.CargoMass;
            body.linearDamping = 0f;
            body.angularDamping = 0.05f;
            body.maxAngularVelocity = 100f;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            go.AddComponent<Cargo>().SetAlliance(alliance);
            return SavePrefab(go);
        }

        // ---- Field ----

        static GameObject BuildField(GameObject blueCargo, GameObject redCargo)
        {
            var root = new GameObject("Field");
            root.AddComponent<Match>();
            root.AddComponent<Field>();

            var p = new PartBuilder("Field");
            p.Box(carpet, new Vector3(0f, -0.05f, 0f), new Vector3(24f, 0.1f, 11f));
            p.BoxCollider("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(24f, 1f, 14f), carpetPhysics);
            Vector3 centreLine = F.Direction(113.7f) * (F.HalfWidth / Mathf.Sin(66.3f * Mathf.Deg2Rad));
            Tape(p, white, -centreLine, centreLine);
            BuildSideWalls(p);
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                p.Frame = Matrix4x4.Rotate(Quaternion.Euler(0f, side == Alliance.Blue ? 0f : 180f, 0f));
                BuildAllianceEnd(p, side, side == Alliance.Blue ? blue : red, side == Alliance.Blue ? blueTape : redTape);
                BuildEndWalls(root.transform, p.Frame, side, side == Alliance.Blue ? blue : red);
            }
            p.Frame = Matrix4x4.identity;
            p.Build(root.transform);

            BuildHub(root.transform);
            PlaceCargo(root.transform, blueCargo, Alliance.Blue);
            PlaceCargo(root.transform, redCargo, Alliance.Red);
            return SavePrefab(root);
        }

        const float WallHeight = 8f; // invisible above the real walls, so cargo cannot leave the field

        static void BuildSideWalls(PartBuilder p)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                float z = s * (F.HalfWidth + 0.03f);
                p.BoxCollider("Guardrail", new Vector3(0f, WallHeight / 2f, s * (F.HalfWidth + 0.5f)), new Vector3(18f, WallHeight, 1f), wallPhysics);
                // The guardrail stops where the terminal cuts the corner: -X end on the near side, +X end on the far side.
                float from = s < 0f ? -TerminalX : -F.HalfLength, to = s < 0f ? F.HalfLength : TerminalX;
                p.Box(clear, new Vector3((from + to) / 2f, 0.26f, z), new Vector3(to - from, 0.48f, 0.01f));
                foreach (float y in new[] { 0.03f, 0.5f })
                    p.Rod(truss, new Vector3(from, y, z), new Vector3(to, y, z), 0.022f);
                int posts = 10;
                for (int i = 0; i <= posts; i++)
                {
                    float x = Mathf.Lerp(from, to, i / (float)posts);
                    p.Rod(truss, new Vector3(x, 0f, z), new Vector3(x, 0.5f, z), 0.022f);
                }
            }
        }

        // The terminal face cuts the corner between these two points (blue end).
        const float TerminalX = 6.33f, TerminalZ = 2.0f;

        /// <summary>Alliance wall and terminal, as separate objects so the follow camera can hide either one.</summary>
        static void BuildEndWalls(Transform root, Matrix4x4 frame, Alliance side, Material color)
        {
            var wall = new PartBuilder($"{side} alliance wall") { Frame = frame };
            BuildAllianceWall(wall, color);
            wall.Build(root, $"{side} alliance wall").AddComponent<CutawayWall>().Configure(
                frame.MultiplyPoint3x4(new Vector3(-F.HalfLength, 0f, 0f)), frame.MultiplyVector(Vector3.right));

            var terminal = new PartBuilder($"{side} terminal") { Frame = frame };
            BuildTerminal(terminal);
            Vector3 along = new Vector3(F.HalfLength - TerminalX, 0f, TerminalZ - F.HalfWidth).normalized;
            terminal.Build(root, $"{side} terminal").AddComponent<CutawayWall>().Configure(
                frame.MultiplyPoint3x4(new Vector3(-TerminalX, 0f, -F.HalfWidth)), frame.MultiplyVector(Vector3.Cross(along, Vector3.up)));
        }

        /// <summary>Hangar and tarmacs, drawn for blue. Red is the same turned 180 degrees.</summary>
        static void BuildAllianceEnd(PartBuilder p, Alliance side, Material color, Material tape)
        {
            BuildHangar(p, side, color, tape);

            // Cargo line, where three opposing cargo wait against the wall.
            float x = -F.HalfLength;
            Tape(p, black, new Vector3(x + 0.30f, 0f, -TerminalZ + 0.05f), new Vector3(x + 0.30f, 0f, -TerminalZ + 0.96f));

            foreach (float angle in new[] { 159f, 249f }) BuildTarmac(p, tape, angle);
        }

        /// <summary>Three driver stations, then the hangar wall in the hangar corner.</summary>
        static void BuildAllianceWall(PartBuilder p, Material color)
        {
            float x = -F.HalfLength;
            p.BoxCollider("Alliance wall", new Vector3(x - 0.5f, WallHeight / 2f, 0f), new Vector3(1f, WallHeight, 10f), wallPhysics);
            float station = (F.HalfWidth - 0.85f + TerminalZ) / 3f;
            for (int i = 0; i < 3; i++)
            {
                float z = -TerminalZ + station * (i + 0.5f);
                p.Box(truss, new Vector3(x - 0.03f, 0.465f, z), new Vector3(0.05f, 0.93f, station - 0.03f));
                p.Box(color, new Vector3(x - 0.03f, 0.95f, z), new Vector3(0.06f, 0.05f, station - 0.03f));
                p.Box(clear, new Vector3(x - 0.03f, 1.50f, z), new Vector3(0.02f, 1.05f, station - 0.03f));
            }
            p.Box(clear, new Vector3(x - 0.03f, 0.985f, F.HalfWidth - 0.425f), new Vector3(0.02f, 1.97f, 0.82f));
        }

        static void BuildTarmac(PartBuilder p, Material tape, float angle)
        {
            Vector3 ahead = F.Direction(angle), side = F.Direction(angle - 90f);
            Vector3[] outline =
            {
                ahead * 0.88f + side * 0.60f, ahead * 2.19f + side * 1.92f, ahead * 2.99f,
                ahead * 2.19f - side * 1.92f, ahead * 0.88f - side * 0.60f,
            };
            for (int i = 0; i + 1 < outline.Length; i++) Tape(p, tape, outline[i], outline[i + 1]);
        }

        static void BuildTerminal(PartBuilder p)
        {
            Matrix4x4 outer = p.Frame;
            Vector3 a = new Vector3(-F.HalfLength, 0f, -TerminalZ), b = new Vector3(-TerminalX, 0f, -F.HalfWidth);
            float width = Vector3.Distance(a, b);
            // Local frame: X along the face, Z into the field.
            Vector3 along = (b - a).normalized;
            p.Frame = outer * Matrix4x4.TRS((a + b) / 2f, Quaternion.LookRotation(Vector3.Cross(along, Vector3.up)), Vector3.one);

            p.BoxCollider("Terminal", new Vector3(0f, WallHeight / 2f, -0.5f), new Vector3(width + 2f, WallHeight, 1f), wallPhysics);
            Mesh ramp = PartBuilder.Loft(
                new[] { new Vector3(-width / 2f, 0f, 0f), new Vector3(width / 2f, 0f, 0f), new Vector3(width / 2f, 0f, 0.25f), new Vector3(-width / 2f, 0f, 0.25f) },
                new[] { new Vector3(-width / 2f, 0.07f, 0f), new Vector3(width / 2f, 0.07f, 0f), new Vector3(width / 2f, 0.005f, 0.25f), new Vector3(-width / 2f, 0.005f, 0.25f) });
            p.Show(white, ramp, Matrix4x4.identity);
            p.MeshCollider("Terminal ramp", ramp, wallPhysics);

            p.Box(truss, new Vector3(0f, 0.55f, -0.03f), new Vector3(width, 0.30f, 0.05f));
            p.Box(truss, new Vector3(0f, 0.035f, -0.03f), new Vector3(width, 0.07f, 0.05f));
            for (int i = 0; i < 5; i++) p.Box(black, new Vector3((i - 2) * 0.49f, 0.24f, -0.04f), new Vector3(0.44f, 0.34f, 0.03f));
            for (int i = 0; i <= 5; i++) p.Box(truss, new Vector3((i - 2.5f) * 0.49f, 0.35f, -0.03f), new Vector3(0.05f, 0.7f, 0.06f));
            p.Box(clear, new Vector3(0f, 0.89f, -0.03f), new Vector3(2.47f, 0.39f, 0.02f));
            p.Beam(clear, new Vector3(0f, 1.09f, 0f), new Vector3(0f, 1.27f, -1.1f), 2.47f, 0.02f);
            p.Rod(truss, new Vector3(-1.235f, 1.57f, -0.4f), new Vector3(1.235f, 1.57f, -0.4f), 0.022f);
            foreach (float s in new[] { -1.235f, 1.235f })
            {
                p.Rod(truss, new Vector3(s, 0f, -0.03f), new Vector3(s, 1.09f, -0.03f), 0.022f);
                p.Rod(truss, new Vector3(s, 0f, -0.4f), new Vector3(s, 1.57f, -0.4f), 0.022f);
            }
            p.Frame = outer;
        }

        static void BuildHangar(PartBuilder p, Alliance side, Material color, Material tape)
        {
            const float size = F.TrussSize, half = size / 2f, depth = F.HangarDepth, width = F.HangarWidth, top = F.TrussTop;
            float wall = -F.HalfLength, rail = F.HalfWidth;

            Tape(p, tape, new Vector3(wall, 0f, rail - 2.925f), new Vector3(wall + 3.245f, 0f, rail - 2.925f));
            Tape(p, tape, new Vector3(wall + 3.245f, 0f, rail - 2.925f), new Vector3(wall + 3.245f, 0f, rail));
            p.Box(darkMetal, new Vector3(wall + depth / 2f, 0.003f, rail - width / 2f), new Vector3(depth, 0.006f, width - 2f * size));

            foreach (float z in new[] { rail - half, rail - width + half })
            {
                foreach (float x in new[] { wall + half, wall + depth - half })
                {
                    p.Truss(truss, new Vector3(x, 0f, z), new Vector3(x, top - size, z), size);
                    p.BoxCollider("Hangar leg", new Vector3(x, (top - size) / 2f, z), new Vector3(size, top - size, size), wallPhysics);
                    p.Box(black, new Vector3(x, 0.004f, z), new Vector3(size + 0.3f, 0.008f, size + 0.3f));
                }
                p.Truss(truss, new Vector3(wall, top - half, z), new Vector3(wall + depth, top - half, z), size);
                p.MeshCollider("Hangar beam", BeamWithSlopedTop(wall, wall + depth, z, half, top, z > rail - 1f), wallPhysics);

                // Launch pad on the leg nearest the hub.
                Vector3 pad = new Vector3(wall + depth + 0.005f, 0.23f, z), padSize = new Vector3(0.012f, 0.44f, 0.254f);
                p.Box(color, pad, padSize);
                p.BoxCollider("Launch pad", pad, padSize, wallPhysics, null, go => go.AddComponent<LaunchPad>().alliance = side);
            }

            foreach (Rung rung in new[] { Rung.Low, Rung.Mid, Rung.High, Rung.Traversal })
            {
                float fromWall = F.RungFromWall(rung), height = F.RungHeight(rung);
                float x = wall + fromWall, near = rail - width + half, far = rail - half;
                p.Rod(color, new Vector3(x, height, near), new Vector3(x, height, far), 0.021f);
                p.RodCollider("Rung", new Vector3(x, height, near), new Vector3(x, height, far), 0.021f, wallPhysics);
                foreach (float z in new[] { near, far })
                {
                    if (height > top) p.Beam(metal, new Vector3(x, top, z), new Vector3(x, height + 0.03f, z), 0.12f, 0.03f);
                    if (fromWall > depth) p.Beam(metal, new Vector3(x - 0.36f, height, z), new Vector3(x + 0.03f, height, z), 0.10f, 0.08f);
                }
            }
        }

        /// <summary>The sloped top is not on the real truss. It stops cargo from coming to rest up there.</summary>
        static Mesh BeamWithSlopedTop(float x0, float x1, float z, float half, float top, bool againstRail)
        {
            float ridge = againstRail ? half : 0f;
            Vector3[] Section(float x) => new[]
            {
                new Vector3(x, top - 2f * half, z - half), new Vector3(x, top, z - half),
                new Vector3(x, top + (againstRail ? 0.15f : 0.08f), z + ridge),
                new Vector3(x, top, z + half), new Vector3(x, top - 2f * half, z + half),
            };
            return PartBuilder.Loft(Section(x0), Section(x1));
        }

        static void Tape(PartBuilder p, Material material, Vector3 a, Vector3 b)
        {
            Vector3 lift = Vector3.up * 0.004f;
            p.Beam(material, a + lift, b + lift, 0.05f, 0.006f);
        }

        // ---- Hub ----

        static void BuildHub(Transform field)
        {
            var hub = new GameObject("Hub");
            hub.transform.SetParent(field, false);
            hub.transform.localRotation = Quaternion.Euler(0f, F.HubYaw, 0f);
            hub.AddComponent<Hub>();

            var p = new PartBuilder("Hub");
            float d = F.FenderDistance, w = F.FenderWidth, h = F.FenderHeight;

            // Base: two crossed boxes for the fenders, two for the lower exits on the diagonals.
            p.BoxCollider("Fenders", new Vector3(0f, h / 2f, 0f), new Vector3(2f * d, h, w), wallPhysics);
            p.BoxCollider("Fenders", new Vector3(0f, h / 2f, 0f), new Vector3(w, h, 2f * d), wallPhysics);
            for (int i = 0; i < 4; i++)
            {
                Quaternion face = Quaternion.Euler(0f, 90f * i, 0f), corner = Quaternion.Euler(0f, 90f * i + 45f, 0f);
                p.Box(white, face * new Vector3(0f, h / 2f, d - 0.01f), new Vector3(w, h, 0.02f), face);
                p.Box(blue, face * new Vector3(-w / 2f + 0.17f, h - 0.07f, d - 0.005f), new Vector3(0.34f, 0.14f, 0.02f), face);
                p.Box(green, face * new Vector3(w / 2f - 0.17f, 0.07f, d - 0.005f), new Vector3(0.34f, 0.14f, 0.02f), face);
                BuildLowerExit(p, corner);
                BuildUpperExit(p, corner);
            }

            Vector3[] Octagon(float scale, float y) => new[]
            {
                new Vector3(w / 2f, 0f, d), new Vector3(d, 0f, w / 2f), new Vector3(d, 0f, -w / 2f), new Vector3(w / 2f, 0f, -d),
                new Vector3(-w / 2f, 0f, -d), new Vector3(-d, 0f, -w / 2f), new Vector3(-d, 0f, w / 2f), new Vector3(-w / 2f, 0f, d),
            }.Select(v => v * scale + Vector3.up * y).ToArray();
            // Low enough inside the goal that a ball counts as scored before it touches bottom.
            Mesh skirt = PartBuilder.Loft(Octagon(1f, h - 0.01f), Octagon(0.8f, 0.70f));
            p.Show(metal, skirt, Matrix4x4.identity);
            p.MeshCollider("Skirt", skirt, wallPhysics);

            p.Cone(clear, 0.52f, 0.72f, F.LowerRimRadius, F.LowerRimHeight);
            p.Ring(metal, F.LowerRimRadius + 0.02f, F.LowerRimHeight, 0.022f);
            p.FunnelCollider("Lower funnel", 0.52f, 0.72f, F.LowerRimRadius, F.LowerRimHeight, wallPhysics);

            p.Cone(clear, 0.33f, 2.10f, F.UpperRimRadius, F.UpperRimHeight);
            p.Ring(metal, F.UpperRimRadius + 0.015f, F.UpperRimHeight, 0.018f);
            p.Ring(darkMetal, 0.33f, 2.10f, 0.02f);
            p.FunnelCollider("Upper funnel", 0.33f, 2.10f, F.UpperRimRadius, F.UpperRimHeight, wallPhysics);
            for (int i = 0; i < 16; i++) // retroreflective vision tape
            {
                Vector3 outward = F.Direction((i + 0.5f) * 22.5f);
                p.Box(green, outward * 0.655f + Vector3.up * 2.605f, new Vector3(0.127f, 0.05f, 0.006f), Quaternion.LookRotation(outward));
            }
            p.Box(darkMetal, new Vector3(0f, 2.0f, 0f), new Vector3(0.5f, 0.2f, 0.5f), Quaternion.Euler(0f, 45f, 0f));
            p.BoxCollider("Upper centre", new Vector3(0f, 2.0f, 0f), new Vector3(0.5f, 0.2f, 0.5f), wallPhysics, Quaternion.Euler(0f, 45f, 0f));
            p.Build(hub.transform);
        }

        /// <summary>Solid, so cargo cannot roll in where robots cannot reach it. The hub releases cargo at the mouth.</summary>
        static void BuildLowerExit(PartBuilder p, Quaternion corner)
        {
            const float half = 0.195f, reach = 1.36f;
            float h = F.FenderHeight;
            p.BoxCollider("Lower exit", corner * new Vector3(0f, h / 2f, reach / 2f), new Vector3(2f * half, h, reach), wallPhysics, corner);
            // Real exits have flat roofs. A slope lets stray cargo roll off.
            Mesh roof = PartBuilder.Loft(
                new[] { new Vector3(-half, h, 0.6f), new Vector3(half, h, 0.6f), new Vector3(half, h, reach), new Vector3(-half, h, reach) }.Select(v => corner * v).ToArray(),
                new[] { new Vector3(-half, h + 0.26f, 0.6f), new Vector3(half, h + 0.26f, 0.6f), new Vector3(half, h + 0.01f, reach), new Vector3(-half, h + 0.01f, reach) }.Select(v => corner * v).ToArray());
            p.MeshCollider("Lower exit roof", roof, wallPhysics);
            p.Show(clear, roof, Matrix4x4.identity);

            p.Box(black, corner * new Vector3(0f, h / 2f, 1.03f), new Vector3(2f * half, h, 0.02f), corner);
            foreach (float s in new[] { -half, half })
            {
                p.Box(clear, corner * new Vector3(s, h / 2f, 1.19f), new Vector3(0.012f, h, 0.34f), corner);
                p.Beam(metal, corner * new Vector3(s, 0f, reach - 0.02f), corner * new Vector3(s, h, reach - 0.02f), 0.04f, 0.04f);
                p.Beam(metal, corner * new Vector3(s, h, 1.0f), corner * new Vector3(s, h, reach), 0.04f, 0.04f);
                p.Beam(metal, corner * new Vector3(s, 0.02f, 1.0f), corner * new Vector3(s, 0.02f, reach), 0.04f, 0.04f);
            }
            p.Beam(metal, corner * new Vector3(-half, h, reach - 0.02f), corner * new Vector3(half, h, reach - 0.02f), 0.04f, 0.04f);
        }

        static void BuildUpperExit(PartBuilder p, Quaternion corner)
        {
            Vector3 inner = new Vector3(0f, 1.98f, 0.2f), outer = new Vector3(0f, 1.68f, 1.72f);
            Vector3 middle = (inner + outer) / 2f, tip = Vector3.Lerp(inner, outer, 0.92f);
            Quaternion tilt = corner * Quaternion.LookRotation(outer - inner);
            float length = Vector3.Distance(inner, outer);
            p.Box(metal, corner * middle, new Vector3(0.34f, 0.04f, length), tilt);
            p.Box(metal, corner * tip, new Vector3(0.62f, 0.04f, length * 0.16f), tilt);
            foreach (float s in new[] { -0.17f, 0.17f })
            {
                Vector3 guide = corner * (Vector3.Lerp(inner, outer, 0.42f) + new Vector3(s, 0.09f, 0f)), guideSize = new Vector3(0.01f, 0.16f, length * 0.6f);
                p.Box(clear, guide, guideSize, tilt);
                p.BoxCollider("Upper exit guide", guide, guideSize, wallPhysics, tilt);
            }
            p.BoxCollider("Upper exit", corner * middle, new Vector3(0.34f, 0.04f, length), wallPhysics, tilt);
            p.BoxCollider("Upper exit tip", corner * tip, new Vector3(0.62f, 0.04f, length * 0.16f), wallPhysics, tilt);

            const float legBottom = 0.55f, legTop = 1.83f;
            Vector3 leg = new Vector3(0f, (legBottom + legTop) / 2f, 0.88f);
            p.Box(metal, corner * leg, new Vector3(0.10f, legTop - legBottom, 0.10f), corner);
            p.Box(black, corner * new Vector3(0f, 1.34f, 0.88f), new Vector3(0.105f, 0.05f, 0.105f), corner);
            p.BoxCollider("Hub leg", corner * leg, new Vector3(0.10f, legTop - legBottom, 0.10f), wallPhysics, corner);
        }

        // ---- Cargo layout ----

        static void PlaceCargo(Transform field, GameObject prefab, Alliance alliance)
        {
            // Angles read from manual figure 6-2. Red is blue turned 180 degrees.
            float[] ring = { 12.9f, 102.9f, 147.7f, 215.6f, 260.4f, 305.2f };
            var spots = ring.Select(a => F.Direction(a) * F.CargoRingRadius).ToList();

            // In front of the terminal nearest its own wall. The manual puts a second ball inside the
            // terminal for the human player; with no human players it starts alongside.
            Vector3 corner = new Vector3(-(F.HalfLength + TerminalX) / 2f, 0f, -(TerminalZ + F.HalfWidth) / 2f);
            Vector3 along = new Vector3(F.HalfLength - TerminalX, 0f, TerminalZ - F.HalfWidth).normalized;
            Vector3 intoField = Vector3.Cross(along, Vector3.up);
            spots.Add(corner + intoField * 0.40f);
            spots.Add(corner + intoField * 0.40f + along * 0.5f);

            // Between the opponent's wall and its cargo line.
            for (int i = 0; i < 3; i++) spots.Add(new Vector3(F.HalfLength - 0.14f, 0f, TerminalZ - 0.25f - 0.3f * i));

            Quaternion turn = Quaternion.Euler(0f, alliance == Alliance.Blue ? 0f : 180f, 0f);
            Transform parent = new GameObject($"Cargo {alliance}").transform;
            parent.SetParent(field, false);
            for (int i = 0; i < spots.Count; i++)
            {
                var ball = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                ball.name = $"{alliance} {i + 1}";
                ball.transform.localPosition = turn * spots[i] + Vector3.up * (F.CargoRadius + 0.001f);
            }
        }

        // ---- Robot ----

        static GameObject BuildRobot(Alliance alliance, RobotSpec spec)
        {
            var root = new GameObject($"Robot {alliance}");
            var body = root.AddComponent<Rigidbody>();
            body.mass = spec.mass;
            body.useGravity = false; // held at floor height; the drive code accounts for weight on the wheels
            body.linearDamping = 0f;
            body.angularDamping = 0f;
            body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            body.sleepThreshold = 0f; // a sleeping robot would stop reporting contacts to the referee

            Material side = alliance == Alliance.Blue ? blue : red;
            float f = spec.frameSize / 2f, o = spec.HalfWidthWithBumpers, t = spec.bumperThickness;
            var p = new PartBuilder($"Robot {alliance}");

            // Bumpers start just above the terminal ramp because the robot cannot drive up it.
            p.BoxCollider("Bumpers", new Vector3(0f, 0.145f, 0f), new Vector3(2f * o, 0.13f, 2f * o), bumperPhysics);
            Vector3[] Square(float half, float y) => new[] { new Vector3(-half, y, -half), new Vector3(half, y, -half), new Vector3(half, y, half), new Vector3(-half, y, half) };
            // The pointed top stops cargo from riding on the robot.
            p.MeshCollider("Body", PartBuilder.Loft(Square(f, 0.08f), Square(f, 0.72f), Square(0.03f, 0.94f)), bumperPhysics);

            foreach (float s in new[] { -1f, 1f })
            {
                p.Box(side, new Vector3(0f, 0.145f, s * (f + t / 2f)), new Vector3(2f * o, 0.13f, t));
                p.Box(side, new Vector3(s * (f + t / 2f), 0.145f, 0f), new Vector3(t, 0.13f, 2f * f));
                p.Box(clear, new Vector3(s * 0.21f, 0.48f, -0.02f), new Vector3(0.012f, 0.52f, 0.62f));
                p.Box(white, new Vector3(s * (o + 0.002f), 0.145f, 0f), new Vector3(0.004f, 0.08f, 0.22f)); // number panel
                foreach (float z in new[] { -1f, 1f })
                {
                    p.Rod(black, new Vector3(s * 0.27f, 0.05f, z * 0.3f), new Vector3(s * 0.33f, 0.05f, z * 0.3f), 0.05f);
                    p.Box(darkMetal, new Vector3(s * 0.3f, 0.17f, z * 0.3f), new Vector3(0.13f, 0.12f, 0.13f));
                    p.Beam(metal, new Vector3(s * 0.23f, 0.2f, z * 0.3f), new Vector3(s * 0.23f, 0.72f, z * 0.3f), 0.035f, 0.035f);
                }
                p.Beam(metal, new Vector3(s * 0.23f, 0.73f, -0.32f), new Vector3(s * 0.23f, 0.73f, 0.32f), 0.035f, 0.035f);
                p.Box(metal, new Vector3(s * 0.15f, 0.86f, -0.04f), new Vector3(0.012f, 0.24f, 0.30f)); // shooter side plates
            }
            p.Box(darkMetal, new Vector3(0f, 0.12f, 0f), new Vector3(2f * f, 0.05f, 2f * f));
            foreach (float z in new[] { -0.17f, 0.09f }) // shooter mount
                p.Beam(metal, new Vector3(-0.23f, 0.745f, z), new Vector3(0.23f, 0.745f, z), 0.035f, 0.035f);
            p.Box(darkMetal, new Vector3(0f, 0.24f, -0.27f), new Vector3(0.36f, 0.14f, 0.15f));
            p.Rod(orange, new Vector3(-0.15f, 0.84f, 0.03f), new Vector3(0.15f, 0.84f, 0.03f), 0.05f);
            p.Box(metal, new Vector3(0f, 0.93f, -0.17f), new Vector3(0.30f, 0.16f, 0.012f), Quaternion.Euler(25f, 0f, 0f));
            p.Build(root.transform);

            // Intake: hinged at the front, folded up unless it is running.
            var arm = new GameObject("Intake").transform;
            arm.SetParent(root.transform, false);
            arm.localPosition = new Vector3(0f, 0.26f, f - 0.04f);
            var a = new PartBuilder($"Intake {alliance}");
            float reach = o + spec.intakeReach - arm.localPosition.z - 0.06f, halfWidth = spec.intakeWidth / 2f;
            foreach (float s in new[] { -halfWidth, halfWidth }) a.Box(metal, new Vector3(s, 0f, reach / 2f), new Vector3(0.015f, 0.05f, reach));
            a.Rod(orange, new Vector3(-halfWidth, 0f, reach), new Vector3(halfWidth, 0f, reach), 0.035f);
            a.Rod(orange, new Vector3(-halfWidth, 0f, reach * 0.45f), new Vector3(halfWidth, 0f, reach * 0.45f), 0.025f);
            a.Build(arm);
            arm.localRotation = Quaternion.Euler(-75f, 0f, 0f);

            // Next to shoot sits on top.
            var slots = new Transform[spec.capacity];
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = new GameObject($"Slot {i + 1}").transform;
                slots[i].SetParent(root.transform, false);
                slots[i].localPosition = new Vector3(0f, 0.60f - 0.26f * i, 0.06f * i);
            }
            var climber = root.AddComponent<Climber>();
            root.AddComponent<Robot>().Configure(alliance, spec, slots, arm);
            root.AddComponent<ScriptedDriver>();
            AddAgent(root, alliance);
            var arms = new Transform[4];
            for (int i = 0; i < arms.Length; i++)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(part.GetComponent<BoxCollider>());
                part.name = $"Climber arm {i + 1}";
                part.GetComponent<Renderer>().sharedMaterial = truss;
                part.transform.SetParent(root.transform, false);
                arms[i] = part.transform;
            }
            root.AddComponent<ClimberArms>().Configure(climber, arms);
            return SavePrefab(root);
        }

        /// <summary>Everything a policy needs to drive the robot, switched off until training or a trained model uses it.</summary>
        static void AddAgent(GameObject robot, Alliance alliance)
        {
            var behavior = robot.AddComponent<BehaviorParameters>();
            behavior.BehaviorName = RobotAgent.Behavior;
            behavior.TeamId = (int)alliance;
            behavior.BrainParameters.VectorObservationSize = RobotView.SelfSize;
            behavior.BrainParameters.ActionSpec = RobotAgent.Actions;
            BufferSensorComponent List(string name, int size, int most)
            {
                var sensor = robot.AddComponent<BufferSensorComponent>();
                sensor.SensorName = name;
                sensor.ObservableSize = size;
                sensor.MaxNumObservables = most;
                return sensor;
            }
            var agent = robot.AddComponent<RobotAgent>();
            agent.Configure(List("Robots", RobotView.OtherSize, RobotView.MaxOthers), List("Cargo", RobotView.CargoSize, RobotView.MaxCargo));
            agent.enabled = false;
        }

        // ---- Scenes ----

        static void BuildScene(GameObject fieldPrefab, GameObject blueRobot, GameObject redRobot)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.52f, 0.54f, 0.58f);
            RenderSettings.skybox = null;

            var light = new GameObject("Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.6f;
            light.transform.rotation = Quaternion.Euler(58f, -28f, 0f);

            GameObject field = PlaceField(fieldPrefab, blueRobot, redRobot, out Robot driven);

            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.09f, 0.10f, 0.12f);
            cam.fieldOfView = ViewCamera.FieldView;
            cam.transform.SetPositionAndRotation(ViewCamera.AngledPosition, ViewCamera.AngledRotation);
            var controls = new GameObject("Controls");
            var keyboard = controls.AddComponent<KeyboardDriver>();
            keyboard.Configure(driven, field.GetComponent<Field>());
            cam.gameObject.AddComponent<ViewCamera>().Configure(keyboard, field.GetComponentsInChildren<CutawayWall>());
            var generations = controls.AddComponent<GenerationPicker>();
            generations.Configure(field.GetComponent<Field>(), keyboard);
            controls.AddComponent<Hud>().Configure(field.GetComponent<Field>(), keyboard, generations);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        /// <summary>No camera or controls, just a field to copy. Training runs without a window.</summary>
        static void BuildTrainingScene(GameObject fieldPrefab, GameObject blueRobot, GameObject redRobot)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject field = PlaceField(fieldPrefab, blueRobot, redRobot, out _);
            field.name = "Field to copy";
            field.SetActive(false);
            new GameObject("Training").AddComponent<TrainingArena>().Configure(field);
            EditorSceneManager.SaveScene(scene, TrainingScenePath);
        }

        static GameObject PlaceField(GameObject fieldPrefab, GameObject blueRobot, GameObject redRobot, out Robot first)
        {
            var field = (GameObject)PrefabUtility.InstantiatePrefab(fieldPrefab);
            field.GetComponent<Field>().RandomStart = true;
            first = PlaceRobot(field.transform, blueRobot, "blue 1", 249f, BotRole.Scorer);
            PlaceRobot(field.transform, blueRobot, "blue 2", 159f, BotRole.Scorer);
            PlaceRobot(field.transform, blueRobot, "blue 3", 204f, BotRole.Scorer);
            PlaceRobot(field.transform, redRobot, "red 1", 339f, BotRole.Scorer);
            PlaceRobot(field.transform, redRobot, "red 2", 69f, BotRole.Scorer);
            PlaceRobot(field.transform, redRobot, "red 3", 24f, BotRole.Defender);
            return field;
        }

        static Robot PlaceRobot(Transform field, GameObject prefab, string name, float angle, BotRole role)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, field);
            go.name = name;
            go.GetComponent<ScriptedDriver>().Role = role;
            Vector3 outward = F.Direction(angle);
            go.transform.SetLocalPositionAndRotation(outward * 1.95f, Quaternion.LookRotation(outward));
            return go.GetComponent<Robot>();
        }

        static GameObject SavePrefab(GameObject go)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{Generated}/Prefabs/{go.name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }
    }
}
