using System.Linq;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using FrcRl.Show;
using F = FrcRl.FieldSpec;

namespace FrcRl.EditorTools
{
    /// <summary>
    /// Builds the field, cargo, robots and scene from the numbers in FieldSpec and RobotSpec.
    /// Everything in Assets/Generated is overwritten on each run; Assets/Config is not.
    /// </summary>
    [NoAutoStaticsCleanup] // assets are reassigned on every build
    public static partial class SceneBuilder
    {
        public const string Generated = "Assets/Generated";
        public const string ScenePath = Generated + "/Match.unity", PlayScenePath = Generated + "/Play.unity";
        public const string TrainingScenePath = Generated + "/Training.unity";
        const string SpecPath = "Assets/Config/RobotSpec.asset";

        static MeshStore meshes;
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
            foreach (string f in new[] { "Materials", "Prefabs", "People" }) AssetDatabase.CreateFolder(Generated, f);

            AssetDatabase.CreateAsset(meshes = ScriptableObject.CreateInstance<MeshStore>(), Generated + "/Meshes.asset");

            ProjectSetup();
            Look.UseHighEndGraphics();
            Look.ImportTextures();
            Look.MakeMaterials();
            People.Prepare();
            ShowBuilder.MakeAssets();
            MakeSurfaces();
            RobotSpec spec = AssetDatabase.LoadAssetAtPath<RobotSpec>(SpecPath);
            if (spec == null) AssetDatabase.CreateAsset(spec = ScriptableObject.CreateInstance<RobotSpec>(), SpecPath);

            GameObject field = BuildField(BuildCargo(Alliance.Blue), BuildCargo(Alliance.Red));
            GameObject blueRobot = BuildRobot(Alliance.Blue, spec), redRobot = BuildRobot(Alliance.Red, spec);
            BuildTrainingScene(field, blueRobot, redRobot);
            GameObject arena = SavePrefab(ArenaBuilder.Build());
            People.CleanUp();
            BuildPlayScene(PlayScenePath, field, blueRobot, redRobot, arena);
            BuildScene(ScenePath, field, blueRobot, redRobot, arena);
            BuildCrescendo(arena);
            EditorBuildSettings.scenes = System.Array.ConvertAll(new[] { PlayScenePath, ScenePath, CrescendoPlayScenePath, CrescendoScenePath }, path => new EditorBuildSettingsScene(path, true));
            AssetDatabase.SaveAssets();
            Debug.Log("SceneBuilder: done");
        }

        /// <summary>Stores a generated mesh in one shared file.</summary>
        internal static Mesh Keep(Mesh mesh)
        {
            if (string.IsNullOrEmpty(mesh.name)) mesh.name = "Mesh";
            AssetDatabase.AddObjectToAsset(mesh, meshes);
            return mesh;
        }

        static void ProjectSetup()
        {
            Time.fixedDeltaTime = 0.02f;
            Physics.bounceThreshold = 0.5f;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.runInBackground = true;
        }

        // ---- Physics surfaces ----

        static void MakeSurfaces()
        {
            // Bounciness is multiplied on contact, so ball x carpet gives the manual's drop-test rebound.
            carpetPhysics = Surface("Carpet surface", 0.8f, 0.905f);
            wallPhysics = Surface("Wall surface", 0.3f, 0.55f);
            bumperPhysics = Surface("Bumper surface", 0.4f, 0.35f);
            cargoPhysics = Surface("Cargo surface", 0.8f, 0.93f);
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

        static Mesh ball;

        static GameObject BuildCargo(Alliance alliance)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"Cargo {alliance}";
            go.transform.localScale = Vector3.one * F.CargoRadius * 2f;
            Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(go.GetComponent<MeshFilter>());
            var look = new GameObject("Look");
            look.transform.SetParent(go.transform, false);
            look.AddComponent<MeshFilter>().sharedMesh = ball ? ball : ball = Keep(Shapes.Ball(40, 24));
            look.AddComponent<MeshRenderer>().sharedMaterial = alliance == Alliance.Blue ? Look.BlueCargo : Look.RedCargo;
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
            p.Box(Look.Carpet, new Vector3(0f, -0.05f, 0f), new Vector3(21f, 0.1f, 10.8f), null, 0f);
            p.BoxCollider("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(24f, 1f, 14f), carpetPhysics);
            Vector3 centreLine = F.Direction(113.7f) * (F.HalfWidth / Mathf.Sin(66.3f * Mathf.Deg2Rad));
            Tape(p, Look.WhiteTape, -centreLine, centreLine);
            // The guardrail stops where the terminal cuts the corner: -X end on the near side, +X end on the far side.
            BuildSideWalls(p, -TerminalX, F.HalfLength, -F.HalfLength, TerminalX);
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                p.Frame = Matrix4x4.Rotate(Quaternion.Euler(0f, side == Alliance.Blue ? 0f : 180f, 0f));
                BuildAllianceEnd(p, side, side == Alliance.Blue ? Look.Blue : Look.Red, side == Alliance.Blue ? Look.BlueTape : Look.RedTape);
                BuildEndWalls(root.transform, p.Frame, side);
            }
            p.Frame = Matrix4x4.identity;
            p.Build(root.transform);

            BuildHub(root.transform);
            PlaceCargo(root.transform, blueCargo, Alliance.Blue);
            PlaceCargo(root.transform, redCargo, Alliance.Red);
            return SavePrefab(root);
        }

        const float WallHeight = 8f; // invisible above the real walls, so cargo cannot leave the field

        /// <summary>The guardrails, with the ends of the one on the near side (-Z) and then of the one on the far side.</summary>
        static void BuildSideWalls(PartBuilder p, float nearFrom, float nearTo, float farFrom, float farTo)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                float z = s * (F.HalfWidth + 0.03f);
                p.BoxCollider("Guardrail", new Vector3(0f, WallHeight / 2f, s * (F.HalfWidth + 0.5f)), new Vector3(18f, WallHeight, 1f), wallPhysics);
                float from = s < 0f ? nearFrom : farFrom, to = s < 0f ? nearTo : farTo;
                float outside = z + s * 0.03f;
                p.Box(Look.Clear, new Vector3((from + to) / 2f, 0.26f, z), new Vector3(to - from, 0.48f, 0.01f));
                p.Box(Look.Aluminum, new Vector3((from + to) / 2f, 0.022f, outside), new Vector3(to - from, 0.044f, 0.05f));
                p.Box(Look.Aluminum, new Vector3((from + to) / 2f, 0.505f, outside), new Vector3(to - from, 0.035f, 0.05f), null, 0.006f);
                int posts = 12;
                for (int i = 0; i <= posts; i++)
                {
                    float x = Mathf.Lerp(from + 0.02f, to - 0.02f, i / (float)posts);
                    p.Box(Look.Aluminum, new Vector3(x, 0.26f, outside), new Vector3(0.035f, 0.47f, 0.035f));
                    p.Beam(Look.Aluminum, new Vector3(x, 0.44f, outside + s * 0.02f), new Vector3(x, 0.02f, outside + s * 0.34f), 0.025f, 0.025f);
                    p.Box(Look.Aluminum, new Vector3(x, 0.006f, outside + s * 0.2f), new Vector3(0.06f, 0.012f, 0.42f));
                    p.Box(Look.Black, new Vector3(x, 0.505f, outside), new Vector3(0.05f, 0.045f, 0.06f), null, 0.008f);
                }
                // Light strip under the top rail, in the color of the nearest alliance.
                p.Box(Look.BlueGlow, new Vector3((from + 0f) / 2f, 0.480f, outside + s * 0.028f), new Vector3(-from, 0.012f, 0.006f), null, 0f);
                p.Box(Look.RedGlow, new Vector3((to + 0f) / 2f, 0.480f, outside + s * 0.028f), new Vector3(to, 0.012f, 0.006f), null, 0f);
            }
        }

        // The terminal face cuts the corner between these two points (blue end).
        const float TerminalX = 6.33f, TerminalZ = 2.0f;

        static CutawayWall Fading(GameObject visuals)
        {
            var wall = visuals.AddComponent<CutawayWall>();
            Renderer[] parts = visuals.GetComponentsInChildren<Renderer>();
            wall.FadeWith(parts, System.Array.ConvertAll(parts, r => Look.SeeThrough(r.sharedMaterial)));
            return wall;
        }

        /// <summary>Alliance wall and terminal, as separate objects so the follow camera can see through either one.</summary>
        static void BuildEndWalls(Transform root, Matrix4x4 frame, Alliance side)
        {
            var wall = new PartBuilder($"{side} alliance wall") { Frame = frame };
            BuildAllianceWall(wall, side);
            Fading(wall.Build(root, $"{side} alliance wall")).Configure(
                frame.MultiplyPoint3x4(new Vector3(-F.HalfLength, 0f, 0f)), frame.MultiplyVector(Vector3.right));

            var terminal = new PartBuilder($"{side} terminal") { Frame = frame };
            BuildTerminal(terminal, side);
            Vector3 along = new Vector3(F.HalfLength - TerminalX, 0f, TerminalZ - F.HalfWidth).normalized;
            Fading(terminal.Build(root, $"{side} terminal")).Configure(
                frame.MultiplyPoint3x4(new Vector3(-TerminalX, 0f, -F.HalfWidth)), frame.MultiplyVector(Vector3.Cross(along, Vector3.up)));
        }

        /// <summary>Hangar and tarmacs, drawn for blue. Red is the same turned 180 degrees.</summary>
        static void BuildAllianceEnd(PartBuilder p, Alliance side, Material color, Material tape)
        {
            BuildHangar(p, side, color, tape);

            // Cargo line, where three opposing cargo wait against the wall.
            float x = -F.HalfLength;
            Tape(p, Look.BlackTape, new Vector3(x + 0.30f, 0f, -TerminalZ + 0.05f), new Vector3(x + 0.30f, 0f, -TerminalZ + 0.96f));

            foreach (float angle in new[] { 159f, 249f }) BuildTarmac(p, tape, angle);
        }

        /// <summary>Three driver stations, then the hangar wall in the hangar corner.</summary>
        static void BuildAllianceWall(PartBuilder p, Alliance side)
        {
            float x = -F.HalfLength;
            p.BoxCollider("Alliance wall", new Vector3(x - 0.5f, WallHeight / 2f, 0f), new Vector3(1f, WallHeight, 10f), wallPhysics);
            float station = (F.HalfWidth - 0.85f + TerminalZ) / 3f;
            for (int i = 0; i < 3; i++) BuildStation(p, side, i, -TerminalZ + station * (i + 0.5f), station);
            p.Box(Look.Clear, new Vector3(x - 0.03f, 0.985f, F.HalfWidth - 0.425f), new Vector3(0.012f, 1.97f, 0.82f));
            p.Box(Look.Aluminum, new Vector3(x - 0.035f, 1.99f, F.HalfWidth - 0.425f), new Vector3(0.045f, 0.045f, 0.84f), null, 0.005f);
        }

        /// <summary>One driver station in blue's wall, a stretch of it that is "station" metres wide around Z.</summary>
        static void BuildStation(PartBuilder p, Alliance side, int number, float z, float station)
        {
            float x = -F.HalfLength, w = station - 0.03f;
            Material color = side == Alliance.Blue ? Look.Blue : Look.Red, glow = side == Alliance.Blue ? Look.BlueGlow : Look.RedGlow;
            p.Box(Look.Plate, new Vector3(x - 0.03f, 0.465f, z), new Vector3(0.05f, 0.93f, w));
            p.Box(color, new Vector3(x - 0.03f, 0.95f, z), new Vector3(0.07f, 0.05f, w), null, 0.008f);
            p.Box(Look.Clear, new Vector3(x - 0.03f, 1.50f, z), new Vector3(0.012f, 1.05f, w));
            foreach (float s in new[] { -1f, 1f }) p.Box(Look.Aluminum, new Vector3(x - 0.035f, 1.0f, z + s * w / 2f), new Vector3(0.045f, 2.0f, 0.045f), null, 0.005f);
            p.Box(Look.Aluminum, new Vector3(x - 0.035f, 2.04f, z), new Vector3(0.05f, 0.05f, station), null, 0.005f);
            p.Box(glow, new Vector3(x - 0.004f, 2.04f, z), new Vector3(0.006f, 0.018f, w), null, 0f);
            // Shelf with two laptops, the team sign and the stack light, all outside the field.
            p.Box(Look.Aluminum, new Vector3(x - 0.23f, 0.94f, z), new Vector3(0.36f, 0.02f, w), null, 0.004f);
            foreach (float s in new[] { -0.33f, 0.33f })
            {
                Quaternion lid = Quaternion.Euler(0f, 0f, 14f);
                p.Box(Look.Black, new Vector3(x - 0.24f, 0.96f, z + s), new Vector3(0.24f, 0.018f, 0.34f), null, 0.004f);
                p.Box(Look.Black, new Vector3(x - 0.10f, 1.07f, z + s), new Vector3(0.012f, 0.23f, 0.34f), lid, 0.004f);
                p.Box(Look.WhiteGlow, new Vector3(x - 0.108f, 1.07f, z + s), new Vector3(0.004f, 0.205f, 0.31f), lid, 0f);
            }
            p.Box(Look.Black, new Vector3(x - 0.05f, 2.20f, z), new Vector3(0.10f, 0.24f, 0.72f), null, 0.01f);
            foreach (float s in new[] { -1f, 1f }) // seen from the field and from behind
                p.Show(Look.Numbers[(side == Alliance.Blue ? 0 : 3) + number], Shapes.Card(0.60f, 0.225f), new Vector3(x - 0.05f + s * 0.0515f, 2.20f, z), Quaternion.Euler(0f, s * 90f, 0f));
            p.Rod(Look.Black, new Vector3(x - 0.05f, 2.06f, z + w * 0.42f), new Vector3(x - 0.05f, 2.24f, z + w * 0.42f), 0.03f);
            p.Rod(glow, new Vector3(x - 0.05f, 2.24f, z + w * 0.42f), new Vector3(x - 0.05f, 2.32f, z + w * 0.42f), 0.032f);
            p.Rod(Look.AmberGlow, new Vector3(x - 0.05f, 2.325f, z + w * 0.42f), new Vector3(x - 0.05f, 2.37f, z + w * 0.42f), 0.032f);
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

        static void BuildTerminal(PartBuilder p, Alliance side)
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
            p.Show(Look.White, Shapes.Faceted(ramp), Vector3.zero);
            p.MeshCollider("Terminal ramp", ramp, wallPhysics);

            p.Box(Look.Plate, new Vector3(0f, 0.55f, -0.03f), new Vector3(width, 0.30f, 0.05f));
            p.Box(Look.Plate, new Vector3(0f, 0.035f, -0.03f), new Vector3(width, 0.07f, 0.05f));
            for (int i = 0; i < 5; i++) p.Box(Look.Black, new Vector3((i - 2) * 0.49f, 0.24f, -0.04f), new Vector3(0.44f, 0.34f, 0.03f));
            for (int i = 0; i <= 5; i++) p.Box(Look.Aluminum, new Vector3((i - 2.5f) * 0.49f, 0.35f, -0.03f), new Vector3(0.05f, 0.7f, 0.06f));
            p.Box(Look.Clear, new Vector3(0f, 0.89f, -0.03f), new Vector3(2.47f, 0.39f, 0.02f));
            p.Beam(Look.Clear, new Vector3(0f, 1.09f, 0f), new Vector3(0f, 1.27f, -1.1f), 2.47f, 0.02f);
            p.Rod(Look.Aluminum, new Vector3(-1.235f, 1.57f, -0.4f), new Vector3(1.235f, 1.57f, -0.4f), 0.022f);
            foreach (float s in new[] { -1.235f, 1.235f })
            {
                p.Rod(Look.Aluminum, new Vector3(s, 0f, -0.03f), new Vector3(s, 1.09f, -0.03f), 0.022f);
                p.Rod(Look.Aluminum, new Vector3(s, 0f, -0.4f), new Vector3(s, 1.57f, -0.4f), 0.022f);
            }
            Material glow = side == Alliance.Blue ? Look.BlueGlow : Look.RedGlow, paint = side == Alliance.Blue ? Look.Blue : Look.Red;
            p.Box(paint, new Vector3(0f, 0.715f, -0.028f), new Vector3(width, 0.035f, 0.065f), null, 0.006f);
            p.Box(glow, new Vector3(0f, 1.60f, -0.4f), new Vector3(2.4f, 0.02f, 0.02f), null, 0f);
            p.Frame = outer;
        }

        static void BuildHangar(PartBuilder p, Alliance side, Material color, Material tape)
        {
            const float size = F.TrussSize, half = size / 2f, depth = F.HangarDepth, width = F.HangarWidth, top = F.TrussTop;
            float wall = -F.HalfLength, rail = F.HalfWidth;

            Tape(p, tape, new Vector3(wall, 0f, rail - 2.925f), new Vector3(wall + 3.245f, 0f, rail - 2.925f));
            Tape(p, tape, new Vector3(wall + 3.245f, 0f, rail - 2.925f), new Vector3(wall + 3.245f, 0f, rail));
            p.Box(Look.Plate, new Vector3(wall + depth / 2f, 0.003f, rail - width / 2f), new Vector3(depth, 0.006f, width - 2f * size));

            foreach (float z in new[] { rail - half, rail - width + half })
            {
                foreach (float x in new[] { wall + half, wall + depth - half })
                {
                    p.Truss(Look.Truss, new Vector3(x, 0f, z), new Vector3(x, top - size, z), size);
                    p.BoxCollider("Hangar leg", new Vector3(x, (top - size) / 2f, z), new Vector3(size, top - size, size), wallPhysics);
                    p.Box(Look.Steel, new Vector3(x, 0.004f, z), new Vector3(size + 0.3f, 0.008f, size + 0.3f));
                }
                p.Truss(Look.Truss, new Vector3(wall, top - half, z), new Vector3(wall + depth, top - half, z), size);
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
                foreach (float z in new[] { near + 0.17f, far - 0.17f }) p.Rod(Look.Black, new Vector3(x, height, z - 0.03f), new Vector3(x, height, z + 0.03f), 0.032f);
                p.RodCollider("Rung", new Vector3(x, height, near), new Vector3(x, height, far), 0.021f, wallPhysics);
                foreach (float z in new[] { near, far })
                {
                    if (height > top) p.Beam(Look.Steel, new Vector3(x, top, z), new Vector3(x, height + 0.03f, z), 0.12f, 0.03f);
                    if (fromWall > depth) p.Beam(Look.Steel, new Vector3(x - 0.36f, height, z), new Vector3(x + 0.03f, height, z), 0.10f, 0.08f);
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
                p.Box(Look.White, face * new Vector3(0f, h / 2f, d - 0.01f), new Vector3(w, h, 0.02f), face);
                p.Box(Look.Black, face * new Vector3(-w / 2f + 0.17f, h - 0.07f, d - 0.005f), new Vector3(0.34f, 0.14f, 0.02f), face);
                p.Box(Look.Yellow, face * new Vector3(0f, 0.02f, d - 0.004f), new Vector3(w, 0.035f, 0.02f), face);
                p.Box(Look.Steel, face * new Vector3(0f, h + 0.012f, d - 0.03f), new Vector3(w + 0.02f, 0.025f, 0.07f), face, 0.006f);
                foreach (float s in new[] { -1f, 1f }) p.Box(Look.Steel, face * new Vector3(s * w / 2f, h / 2f, d - 0.02f), new Vector3(0.04f, h, 0.05f), face, 0.006f);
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
            p.Show(Look.Steel, Shapes.Faceted(skirt), Vector3.zero);
            p.MeshCollider("Skirt", skirt, wallPhysics);

            p.Cone(Look.Clear, 0.52f, 0.72f, F.LowerRimRadius, F.LowerRimHeight);
            p.Ring(Look.Aluminum, F.LowerRimRadius + 0.02f, F.LowerRimHeight, 0.022f);
            p.FunnelCollider("Lower funnel", 0.52f, 0.72f, F.LowerRimRadius, F.LowerRimHeight, wallPhysics);

            p.Cone(Look.Clear, 0.33f, 2.10f, F.UpperRimRadius, F.UpperRimHeight);
            p.Ring(Look.Aluminum, F.UpperRimRadius + 0.015f, F.UpperRimHeight, 0.018f);
            p.Ring(Look.Powder, 0.33f, 2.10f, 0.02f);
            p.FunnelCollider("Upper funnel", 0.33f, 2.10f, F.UpperRimRadius, F.UpperRimHeight, wallPhysics);
            for (int i = 0; i < 16; i++) // retroreflective vision tape
            {
                Vector3 outward = F.Direction((i + 0.5f) * 22.5f);
                p.Box(Look.GreenGlow, outward * 0.655f + Vector3.up * 2.605f, new Vector3(0.127f, 0.05f, 0.006f), Quaternion.LookRotation(outward));
            }
            p.Box(Look.Powder, new Vector3(0f, 2.0f, 0f), new Vector3(0.5f, 0.2f, 0.5f), Quaternion.Euler(0f, 45f, 0f));
            p.BoxCollider("Upper centre", new Vector3(0f, 2.0f, 0f), new Vector3(0.5f, 0.2f, 0.5f), wallPhysics, Quaternion.Euler(0f, 45f, 0f));
            // Ribs hold the clear funnels, with light rings that flash when a ball scores.
            for (int i = 0; i < 16; i++)
            {
                Vector3 outward = F.Direction((i + 0.5f) * 22.5f);
                p.Beam(Look.Steel, outward * 0.345f + Vector3.up * 2.10f, outward * (F.UpperRimRadius + 0.012f) + Vector3.up * F.UpperRimHeight, 0.012f, 0.03f);
                if (i % 2 == 0) p.Beam(Look.Steel, outward * 0.535f + Vector3.up * 0.72f, outward * (F.LowerRimRadius + 0.012f) + Vector3.up * F.LowerRimHeight, 0.012f, 0.03f);
            }
            p.Build(hub.transform);
            var glow = new PartBuilder("Hub lights");
            glow.Ring(Look.Goal, F.UpperRimRadius + 0.034f, F.UpperRimHeight - 0.03f, 0.007f);
            glow.Ring(Look.Goal, 0.355f, 2.12f, 0.006f);
            glow.Build(hub.transform, "Upper lights", false);
            glow = new PartBuilder("Hub lights low");
            glow.Ring(Look.Goal, F.LowerRimRadius + 0.043f, F.LowerRimHeight - 0.03f, 0.007f);
            glow.Build(hub.transform, "Lower lights", false);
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
            p.Show(Look.Clear, Shapes.Faceted(roof), Vector3.zero);

            p.Box(Look.Black, corner * new Vector3(0f, h / 2f, 1.03f), new Vector3(2f * half, h, 0.02f), corner);
            foreach (float s in new[] { -half, half })
            {
                p.Box(Look.Clear, corner * new Vector3(s, h / 2f, 1.19f), new Vector3(0.012f, h, 0.34f), corner);
                p.Beam(Look.Steel, corner * new Vector3(s, 0f, reach - 0.02f), corner * new Vector3(s, h, reach - 0.02f), 0.04f, 0.04f);
                p.Beam(Look.Steel, corner * new Vector3(s, h, 1.0f), corner * new Vector3(s, h, reach), 0.04f, 0.04f);
                p.Beam(Look.Steel, corner * new Vector3(s, 0.02f, 1.0f), corner * new Vector3(s, 0.02f, reach), 0.04f, 0.04f);
            }
            p.Beam(Look.Steel, corner * new Vector3(-half, h, reach - 0.02f), corner * new Vector3(half, h, reach - 0.02f), 0.04f, 0.04f);
        }

        static void BuildUpperExit(PartBuilder p, Quaternion corner)
        {
            Vector3 inner = new Vector3(0f, 1.98f, 0.2f), outer = new Vector3(0f, 1.68f, 1.72f);
            Vector3 middle = (inner + outer) / 2f, tip = Vector3.Lerp(inner, outer, 0.92f);
            Quaternion tilt = corner * Quaternion.LookRotation(outer - inner);
            float length = Vector3.Distance(inner, outer);
            p.Box(Look.Steel, corner * middle, new Vector3(0.34f, 0.04f, length), tilt);
            p.Box(Look.Steel, corner * tip, new Vector3(0.62f, 0.04f, length * 0.16f), tilt);
            foreach (float s in new[] { -0.17f, 0.17f })
            {
                Vector3 guide = corner * (Vector3.Lerp(inner, outer, 0.42f) + new Vector3(s, 0.09f, 0f)), guideSize = new Vector3(0.01f, 0.16f, length * 0.6f);
                p.Box(Look.Clear, guide, guideSize, tilt);
                p.BoxCollider("Upper exit guide", guide, guideSize, wallPhysics, tilt);
            }
            p.BoxCollider("Upper exit", corner * middle, new Vector3(0.34f, 0.04f, length), wallPhysics, tilt);
            p.BoxCollider("Upper exit tip", corner * tip, new Vector3(0.62f, 0.04f, length * 0.16f), wallPhysics, tilt);

            const float legBottom = 0.55f, legTop = 1.83f;
            Vector3 leg = new Vector3(0f, (legBottom + legTop) / 2f, 0.88f);
            p.Box(Look.Steel, corner * leg, new Vector3(0.10f, legTop - legBottom, 0.10f), corner);
            p.Box(Look.Black, corner * new Vector3(0f, 1.34f, 0.88f), new Vector3(0.105f, 0.05f, 0.105f), corner);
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

        /// <summary>A robot for either game. The one for notes is lower, and it only follows a script.</summary>
        static GameObject BuildRobot(Alliance alliance, RobotSpec spec, Game game = Game.RapidReact)
        {
            bool notes = game == Game.Crescendo;
            var root = new GameObject(notes ? $"Note robot {alliance}" : $"Robot {alliance}");
            var body = root.AddComponent<Rigidbody>();
            body.mass = spec.mass;
            body.useGravity = false; // held at floor height; the drive code accounts for weight on the wheels
            body.linearDamping = 0f;
            body.angularDamping = 0f;
            body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            body.sleepThreshold = 0f; // a sleeping robot would stop reporting contacts to the referee

            float f = spec.frameSize / 2f, o = spec.HalfWidthWithBumpers, t = spec.bumperThickness;
            var p = new PartBuilder(root.name);

            // Bumpers start just above the terminal ramp because the robot cannot drive up it.
            p.BoxCollider("Bumpers", new Vector3(0f, 0.145f, 0f), new Vector3(2f * o, 0.13f, 2f * o), bumperPhysics);
            Vector3[] Square(float half, float y) => new[] { new Vector3(-half, y, -half), new Vector3(half, y, -half), new Vector3(half, y, half), new Vector3(-half, y, half) };
            // The pointed top stops cargo from riding on the robot.
            p.MeshCollider("Body", notes ? PartBuilder.Loft(Square(f, 0.08f), Square(f, 0.36f), Square(0.03f, 0.46f)) : PartBuilder.Loft(Square(f, 0.08f), Square(f, 0.72f), Square(0.03f, 0.94f)), bumperPhysics);

            p.Build(root.transform); // colliders only

            // Hinged at the front, folded up unless it is running.
            var arm = new GameObject("Intake").transform;
            arm.SetParent(root.transform, false);
            arm.localPosition = new Vector3(0f, 0.26f, f - 0.04f);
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
            if (notes)
            {
                root.AddComponent<CrescendoDriver>();
                NoteRobotBuilder.AddLook(root, alliance, spec, arm, slots[0]);
            }
            else
            {
                root.AddComponent<ScriptedDriver>();
                AddAgent(root, alliance);
                RobotBuilder.AddLook(root, alliance, spec, arm);
            }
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

        static void BuildScene(string path, GameObject fieldPrefab, GameObject blueRobot, GameObject redRobot, GameObject arenaPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            GameObject field = PlaceField(fieldPrefab, blueRobot, redRobot, out Robot driven);
            GameObject arena = PlaceArena(arenaPrefab, field.GetComponent<Field>().Game);
            ShowBuilder.Build(arena, field.GetComponent<Field>());

            Camera cam = MakeCamera();
            cam.fieldOfView = ViewCamera.FieldView;
            cam.transform.SetPositionAndRotation(ViewCamera.AngledPosition, ViewCamera.AngledRotation);
            var controls = new GameObject("Controls");
            var keyboard = controls.AddComponent<KeyboardDriver>();
            keyboard.Configure(driven, field.GetComponent<Field>());
            cam.gameObject.AddComponent<ViewCamera>().Configure(keyboard, field.GetComponentsInChildren<CutawayWall>());
            var generations = controls.AddComponent<GenerationPicker>();
            generations.Configure(field.GetComponent<Field>(), keyboard);
            controls.AddComponent<Hud>().Configure(field.GetComponent<Field>(), keyboard, generations);

            EditorSceneManager.SaveScene(scene, path);
        }

        static Camera MakeCamera()
        {
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.gameObject.AddComponent<AudioListener>();
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 90f;
            var lens = cam.gameObject.AddComponent<HDAdditionalCameraData>();
            lens.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
            lens.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.Medium;
            lens.allowDynamicResolution = true;
            return cam;
        }

        /// <summary>The game: a menu, then matches you drive in yourself.</summary>
        static void BuildPlayScene(string path, GameObject fieldPrefab, GameObject blueRobot, GameObject redRobot, GameObject arenaPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            Field field = PlaceField(fieldPrefab, blueRobot, redRobot, out _).GetComponent<Field>();
            GameObject arena = PlaceArena(arenaPrefab, field.Game);
            ShowDirector show = ShowBuilder.Build(arena, field);

            Camera cam = MakeCamera();
            var view = cam.gameObject.AddComponent<PlayCamera>();
            Showroom stage = ArenaBuilder.BuildShowroom(field);
            view.Configure(field.GetComponentsInChildren<CutawayWall>(), stage);

            var game = new GameObject("Game");
            game.AddComponent<UIDocument>().panelSettings = ShowBuilder.OverlayPanel;
            var ai = game.AddComponent<AiDriver>();
            ai.Configure(field);
            var driver = game.AddComponent<PlayerDriver>();
            game.AddComponent<PlayGame>().Configure(field, view, ai, driver, show, show.GetComponentInChildren<Announcer>(), Levels(), arena.GetComponentInChildren<UnityEngine.Rendering.Volume>(), stage);
            EditorSceneManager.SaveScene(scene, path);
        }

        /// <summary>Difficulty settings. Created once with only the scripted robots, so edits to them are kept.</summary>
        public static AiLevels Levels()
        {
            const string path = "Assets/Config/AiLevels.asset";
            var levels = AssetDatabase.LoadAssetAtPath<AiLevels>(path);
            if (levels == null) AssetDatabase.CreateAsset(levels = ScriptableObject.CreateInstance<AiLevels>(), path);
            return levels;
        }

        static Unity.InferenceEngine.ModelAsset Trained(string level)
        {
            AiLevels levels = Levels();
            for (int i = 0; i < levels.Count; i++) if (levels[i].name == level) return levels[i].team;
            return null;
        }

        /// <summary>No camera or controls, just a field to copy. Training runs without a window.</summary>
        static void BuildTrainingScene(GameObject fieldPrefab, GameObject blueRobot, GameObject redRobot)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject field = PlaceField(fieldPrefab, blueRobot, redRobot, out _);
            field.name = "Field to copy";
            RemoveVisuals(field);
            field.SetActive(false);
            new GameObject("Training").AddComponent<TrainingArena>().Configure(field, Trained("Einstein"), Trained("Championship"));
            EditorSceneManager.SaveScene(scene, TrainingScenePath);
        }

        /// <summary>Training never draws anything, so its robots and field carry no graphics at all.</summary>
        static void RemoveVisuals(GameObject field)
        {
            PrefabUtility.UnpackPrefabInstance(field, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (RobotSound sound in field.GetComponentsInChildren<RobotSound>(true)) Object.DestroyImmediate(sound);
            foreach (RobotLook look in field.GetComponentsInChildren<RobotLook>(true)) Object.DestroyImmediate(look);
            foreach (ClimberArms arms in field.GetComponentsInChildren<ClimberArms>(true)) Object.DestroyImmediate(arms);
            foreach (CutawayWall wall in field.GetComponentsInChildren<CutawayWall>(true)) Object.DestroyImmediate(wall);
            foreach (Renderer r in field.GetComponentsInChildren<Renderer>(true))
            {
                GameObject part = r.gameObject;
                Object.DestroyImmediate(r);
                Object.DestroyImmediate(part.GetComponent<MeshFilter>());
            }
            // Then the empty objects that held them, deepest first.
            foreach (Transform t in field.GetComponentsInChildren<Transform>(true).Reverse().ToArray())
                if (t != field.transform && t.childCount == 0 && t.GetComponents<Component>().Length == 1 && !t.name.StartsWith("Slot") && t.name != "Intake") Object.DestroyImmediate(t.gameObject);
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
            int number = (name[0] == 'b' ? 0 : 3) + name[name.Length - 1] - '1';
            go.GetComponent<RobotLook>().SetNumber(Look.Numbers[number]);
            go.GetComponent<RobotLook>().SetName(ShowBuilder.Names[number], (9991 + number).ToString());
            Vector3 outward = F.Direction(angle);
            if (field.GetComponent<Field>().Game == Game.Crescendo)
                go.transform.SetLocalPositionAndRotation(CrescendoStart(number), Quaternion.LookRotation(Vector3.right * (number < 3 ? 1f : -1f)));
            else go.transform.SetLocalPositionAndRotation(outward * 1.95f, Quaternion.LookRotation(outward));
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
