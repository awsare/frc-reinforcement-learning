using System.Collections.Generic;
using FrcRl.Show;
using UnityEngine;
using UnityEngine.Rendering;

namespace FrcRl.EditorTools
{
    /// <summary>The visible robot: a 2022-style swerve bot with a ball path up the middle and a hooded shooter. No colliders.</summary>
    static class RobotBuilder
    {
        const float SideX = 0.215f; // the two tall frames either side of the ball path

        public static void AddLook(GameObject root, Alliance alliance, RobotSpec spec, Transform intakePivot)
        {
            bool isBlue = alliance == Alliance.Blue;
            Material cloth = isBlue ? Look.BlueCloth : Look.RedCloth, paint = isBlue ? Look.Blue : Look.Red;
            float f = spec.frameSize / 2f, o = spec.HalfWidthWithBumpers, t = spec.bumperThickness;

            var chassis = new GameObject("Chassis").transform;
            chassis.SetParent(root.transform, false);
            var p = new PartBuilder($"Robot {alliance}");
            Base(p, f, spec.wheelOffset);
            Bumpers(p, cloth, f, o, t);
            Frame(p, paint);
            Electronics(p, f);
            Shooter(p, paint);
            p.Build(chassis);

            // Lights up the tall frames and under the shooter, one renderer so they change together.
            var strip = new PartBuilder($"Robot lights {alliance}");
            Material glow = isBlue ? Look.BlueGlow : Look.RedGlow;
            foreach (float s in new[] { -1f, 1f })
            {
                strip.Box(glow, new Vector3(s * (SideX + 0.0145f), 0.44f, 0.235f), new Vector3(0.004f, 0.50f, 0.012f), null, 0f);
                strip.Box(glow, new Vector3(s * (SideX + 0.0145f), 0.44f, -0.285f), new Vector3(0.004f, 0.50f, 0.012f), null, 0f);
                strip.Box(glow, new Vector3(s * SideX, 0.44f, -0.2995f), new Vector3(0.012f, 0.50f, 0.004f), null, 0f);
                strip.Box(glow, new Vector3(s * (SideX + 0.0145f), 0.725f, -0.02f), new Vector3(0.004f, 0.012f, 0.50f), null, 0f);
            }
            var lights = strip.Build(chassis, "Lights", false).GetComponentsInChildren<Renderer>();

            Renderer[] numbers = Numbers(chassis, o);
            Transform[] modules = Wheels(root, spec);

            // Moving copy of the intake.
            Transform intake = Intake(chassis, spec, intakePivot, paint, out Transform front, out Transform second);

            var belts = new[]
            {
                Roller($"Belt low {alliance}", chassis, new Vector3(0f, 0.20f, 0.17f), SideX - 0.02f, 0.016f, 0.026f, 5, Look.Green),
                Roller($"Belt mid {alliance}", chassis, new Vector3(0f, 0.45f, -0.125f), SideX - 0.02f, 0.016f, 0.026f, 5, Look.Green),
                Roller($"Belt high {alliance}", chassis, new Vector3(0f, 0.69f, -0.13f), SideX - 0.02f, 0.016f, 0.026f, 5, Look.Green),
            };
            Transform fly = Roller($"Flywheel {alliance}", chassis, FlywheelAt, 0.125f, 0.016f, 0.051f, 4, Look.Orange);

            root.AddComponent<RobotLook>().Configure(root.GetComponent<Robot>(), chassis, modules, new[] { front, second }, belts, fly, intakePivot, intake, lights, numbers);
            root.AddComponent<RobotSound>();
            root.AddComponent<ClimberArms>().Configure(root.GetComponent<Climber>(), Arms(root.transform, alliance, paint));
        }

        /// <summary>A number plate on each side of the bumpers.</summary>
        internal static Renderer[] Numbers(Transform chassis, float o)
        {
            var numbers = new List<Renderer>();
            Mesh card = SceneBuilder.Keep(Shapes.Card(0.31f, 0.116f));
            for (int i = 0; i < 4; i++)
            {
                Quaternion turn = Quaternion.Euler(0f, 90f * i, 0f);
                var go = new GameObject("Number");
                go.transform.SetParent(chassis, false);
                go.transform.SetLocalPositionAndRotation(turn * new Vector3(0f, 0.145f, o + 0.0015f), turn);
                go.AddComponent<MeshFilter>().sharedMesh = card;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = Look.Numbers[0];
                r.shadowCastingMode = ShadowCastingMode.Off;
                numbers.Add(r);
            }
            return numbers.ToArray();
        }

        /// <summary>Swerve wheels stay on the floor, so they do not lean with the chassis.</summary>
        internal static Transform[] Wheels(GameObject root, RobotSpec spec)
        {
            var modules = new Transform[4];
            Alliance alliance = root.GetComponent<Robot>().Alliance;
            var wheel = new PartBuilder($"Wheel {alliance}");
            Quaternion sideways = Quaternion.Euler(0f, 0f, 90f);
            wheel.Show(Look.Tread, Shapes.Tube(0.05f, 0.036f, 0.038f, 28), Vector3.zero, sideways);
            wheel.Show(Look.Powder, Shapes.Cylinder(0.037f, 0.030f, 24), Vector3.zero, sideways);
            for (int i = 0; i < 5; i++) wheel.Rod(Look.Aluminum, Quaternion.Euler(72f * i, 0f, 0f) * new Vector3(-0.017f, 0.022f, 0f), Quaternion.Euler(72f * i, 0f, 0f) * new Vector3(0.017f, 0.022f, 0f), 0.006f, 8);
            var wheelModel = new GameObject("Wheel");
            wheel.Build(wheelModel.transform, "Look");
            var fork = new PartBuilder($"Fork {alliance}");
            foreach (float s in new[] { -1f, 1f }) fork.Box(Look.Aluminum, new Vector3(s * 0.027f, 0.035f, 0f), new Vector3(0.008f, 0.085f, 0.05f));
            var forkModel = new GameObject("Fork");
            fork.Build(forkModel.transform, "Look");
            for (int i = 0; i < 4; i++)
            {
                modules[i] = new GameObject($"Swerve {i + 1}").transform;
                modules[i].SetParent(root.transform, false);
                modules[i].localPosition = new Vector3(i % 2 == 0 ? spec.wheelOffset : -spec.wheelOffset, 0.05f, i < 2 ? spec.wheelOffset : -spec.wheelOffset);
                Copy(wheelModel, modules[i]);
                Copy(forkModel, modules[i]);
            }
            Object.DestroyImmediate(wheelModel);
            Object.DestroyImmediate(forkModel);
            return modules;
        }

        /// <summary>Two arms with rollers between them that swing down over the front bumper.</summary>
        internal static Transform Intake(Transform chassis, RobotSpec spec, Transform intakePivot, Material paint, out Transform front, out Transform second)
        {
            Alliance alliance = chassis.GetComponentInParent<Robot>().Alliance;
            float o = spec.HalfWidthWithBumpers;
            Quaternion sideways = Quaternion.Euler(0f, 0f, 90f);
            var intake = new GameObject("Intake look").transform;
            intake.SetParent(chassis, false);
            intake.SetLocalPositionAndRotation(intakePivot.localPosition, intakePivot.localRotation);
            float reach = o + spec.intakeReach - intakePivot.localPosition.z - 0.06f, half = spec.intakeWidth / 2f;
            var arm = new PartBuilder($"Intake {alliance}");
            foreach (float s in new[] { -1f, 1f })
            {
                arm.Show(paint, Shapes.Plate(new[] { new Vector2(-0.03f, -0.03f), new Vector2(reach * 0.5f, -0.035f), new Vector2(reach + 0.025f, -0.025f), new Vector2(reach + 0.03f, 0.02f), new Vector2(reach * 0.55f, 0.04f), new Vector2(-0.03f, 0.03f) }, 0.007f),
                    new Vector3(s * half, 0f, 0f), Quaternion.Euler(0f, -90f, 0f));
                arm.Show(Look.Black, Shapes.Cylinder(0.028f, 0.012f, 20), new Vector3(s * (half - 0.012f), 0f, reach * 0.45f), sideways);
                arm.Show(Look.Black, Shapes.Cylinder(0.028f, 0.012f, 20), new Vector3(s * (half - 0.012f), 0f, reach), sideways);
            }
            arm.Box(Look.Punched, new Vector3(0f, 0.028f, reach * 0.72f), new Vector3(2f * half, 0.0254f, 0.0254f));
            arm.Rod(Look.Powder, new Vector3(half, 0f, 0.03f), new Vector3(half + 0.001f, 0f, 0.03f), 0.02f);
            arm.Rod(Look.Powder, new Vector3(half * 0.55f, 0.055f, reach * 0.3f), new Vector3(half * 0.95f, 0.055f, reach * 0.3f), 0.022f);
            arm.Build(intake);
            front = Roller($"Intake roller {alliance}", intake, new Vector3(0f, 0f, reach), half - 0.022f, 0.021f, 0.036f, 9, Look.Orange);
            second = Roller($"Intake roller two {alliance}", intake, new Vector3(0f, 0f, reach * 0.45f), half - 0.022f, 0.018f, 0.030f, 7, Look.Green);
            return intake;
        }

        static readonly Vector3 FlywheelAt = new Vector3(0f, 0.80f, 0.08f);

        static void Copy(GameObject model, Transform parent)
        {
            GameObject go = Object.Instantiate(model, parent);
            go.name = model.name;
            go.transform.localPosition = Vector3.zero;
        }

        /// <summary>Shaft with compliant wheels along it, spinning about X.</summary>
        internal static Transform Roller(string name, Transform parent, Vector3 at, float half, float shaft, float radius, int wheels, Material rubber)
        {
            var p = new PartBuilder(name);
            Quaternion sideways = Quaternion.Euler(0f, 0f, 90f);
            p.Show(Look.Aluminum, Shapes.Cylinder(shaft * 0.55f, half * 2f, 12), Vector3.zero, sideways);
            for (int i = 0; i < wheels; i++)
            {
                float x = wheels == 1 ? 0f : Mathf.Lerp(-half + 0.02f, half - 0.02f, i / (wheels - 1f));
                p.Show(rubber, Shapes.Tube(radius, radius * 0.72f, 0.026f, 24), new Vector3(x, 0f, 0f), sideways);
                p.Show(Look.Black, Shapes.Cylinder(radius * 0.30f, 0.03f, 12), new Vector3(x, 0f, 0f), sideways);
                for (int k = 0; k < 5; k++) // spokes make the spin visible
                {
                    Vector3 d = Quaternion.Euler(72f * k, 0f, 0f) * Vector3.up;
                    p.Beam(rubber, new Vector3(x, 0f, 0f) + d * radius * 0.25f, new Vector3(x, 0f, 0f) + d * radius * 0.78f, 0.018f, 0.006f, 0f);
                }
            }
            var go = new GameObject(name.Substring(0, name.LastIndexOf(' ')));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            p.Build(go.transform, "Look");
            return go.transform;
        }

        internal static void Base(PartBuilder p, float f, float wheel)
        {
            const float w = 0.0254f, h = 0.0508f, y = 0.108f;
            float edge = f - w / 2f;
            foreach (float s in new[] { -1f, 1f })
            {
                p.Box(Look.Punched, new Vector3(0f, y, s * edge), new Vector3(2f * f, h, w));
                p.Box(Look.Punched, new Vector3(s * edge, y, 0f), new Vector3(w, h, 2f * (f - w)));
                p.Box(Look.Punched, new Vector3(s * SideX, y, 0f), new Vector3(w, h, 2f * (f - w)));
                foreach (float z in new[] { -1f, 1f })
                {
                    Vector3 at = new Vector3(s * wheel, 0f, z * wheel);
                    p.Box(Look.Powder, at + Vector3.up * 0.138f, new Vector3(0.150f, 0.010f, 0.150f), null, 0.004f);
                    p.Show(Look.Aluminum, Shapes.Tube(0.062f, 0.050f, 0.012f, 32), at + Vector3.up * 0.126f);
                    foreach (var (dx, dz, tall) in new[] { (0.030f, 0.028f, 0.105f), (-0.030f, 0.028f, 0.075f) })
                    {
                        Vector3 m = at + new Vector3(dx * s, 0.144f, dz * z);
                        p.Rod(Look.Black, m, m + Vector3.up * tall, 0.029f, 20);
                        p.Rod(Look.Aluminum, m + Vector3.up * tall * 0.86f, m + Vector3.up * tall * 0.94f, 0.0296f, 20);
                    }
                    p.Rod(Look.Black, at + new Vector3(0f, 0.144f, -0.040f * z), at + new Vector3(0f, 0.172f, -0.040f * z), 0.019f, 16);
                    p.Rod(Look.GreenGlow, at + new Vector3(0f, 0.172f, -0.040f * z), at + new Vector3(0f, 0.1735f, -0.040f * z), 0.004f, 8);
                }
            }
            p.Box(Look.Black, new Vector3(0f, 0.081f, 0f), new Vector3(2f * f - 0.01f, 0.005f, 2f * f - 0.01f), null, 0f);
        }

        /// <summary>Padded cloth over plywood, with a seam at each corner and the number plates left clear.</summary>
        internal static void Bumpers(PartBuilder p, Material cloth, float f, float o, float t)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                p.Box(cloth, new Vector3(0f, 0.145f, s * (f + t / 2f)), new Vector3(2f * o, 0.13f, t), null, 0.022f);
                p.Box(cloth, new Vector3(s * (f + t / 2f), 0.145f, 0f), new Vector3(t, 0.13f, 2f * f + 0.03f), null, 0.022f);
                p.Box(Look.Black, new Vector3(0f, 0.145f, s * (f + 0.004f)), new Vector3(2f * f, 0.122f, 0.012f));
                p.Box(Look.Black, new Vector3(s * (f + 0.004f), 0.145f, 0f), new Vector3(0.012f, 0.122f, 2f * f));
            }
        }

        static void Frame(PartBuilder p, Material paint)
        {
            const float w = 0.0254f, bottom = 0.13f, top = 0.735f;
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * SideX;
                foreach (float z in new[] { -0.285f, 0.235f })
                    p.Box(Look.Punched, new Vector3(x, (bottom + top) / 2f, z), new Vector3(w, top - bottom, w));
                p.Box(Look.Punched, new Vector3(x, top, -0.025f), new Vector3(w, w, 0.545f));
                p.Beam(Look.Punched, new Vector3(x, bottom + 0.02f, -0.27f), new Vector3(x, top - 0.02f, 0.05f), 0.02f, w);
                p.Box(Look.Clear, new Vector3(s * (SideX - 0.018f), 0.45f, -0.025f), new Vector3(0.005f, 0.56f, 0.50f), null, 0.001f);
                foreach (float z in new[] { -0.285f, 0.235f }) // gussets
                    p.Show(paint, Shapes.Plate(new[] { new Vector2(-0.05f, 0f), new Vector2(0.05f, 0f), new Vector2(0.016f, -0.085f), new Vector2(-0.016f, -0.085f) }, 0.004f), new Vector3(x + s * 0.015f, top + 0.012f, z), Quaternion.Euler(0f, 90f, 0f));
                // Guide plates hold the balls in the middle.
                foreach (float y in new[] { 0.24f, 0.34f, 0.46f, 0.60f })
                    p.Rod(Look.White, new Vector3(s * 0.135f, y, -0.12f), new Vector3(s * 0.135f, y, 0.16f), 0.006f, 8);
                // Climber masts.
                p.Box(Look.Aluminum, new Vector3(s * 0.27f, 0.42f, 0f), new Vector3(0.046f, 0.62f, 0.046f), null, 0.005f);
                p.Box(paint, new Vector3(s * 0.27f, 0.735f, 0f), new Vector3(0.056f, 0.03f, 0.056f), null, 0.006f);
                p.Rod(Look.Black, new Vector3(s * 0.27f, 0.20f, -0.06f), new Vector3(s * 0.27f, 0.20f, -0.12f), 0.024f, 20);
            }
            foreach (float z in new[] { -0.285f, 0.235f }) p.Box(Look.Punched, new Vector3(0f, top, z), new Vector3(2f * SideX - w, w, w));
            p.Box(Look.Punched, new Vector3(0f, 0.30f, -0.285f), new Vector3(2f * SideX - w, w, w));
            p.Box(Look.Smoked, new Vector3(0f, 0.53f, -0.303f), new Vector3(2f * SideX - 0.05f, 0.36f, 0.005f), null, 0.001f);
        }

        static void Electronics(PartBuilder p, float f)
        {
            // Battery low at the back.
            p.Box(Look.Black, new Vector3(0f, 0.17f, -0.215f), new Vector3(0.182f, 0.165f, 0.078f), null, 0.006f);
            p.Box(Look.Steel, new Vector3(0f, 0.257f, -0.215f), new Vector3(0.184f, 0.012f, 0.08f), null, 0.003f);
            p.Box(Look.Orange, new Vector3(0f, 0.17f, -0.2555f), new Vector3(0.13f, 0.06f, 0.002f), null, 0f);
            foreach (float s in new[] { -1f, 1f })
            {
                p.Box(s < 0f ? Look.Red : Look.Black, new Vector3(s * 0.065f, 0.27f, -0.215f), new Vector3(0.022f, 0.02f, 0.03f));
                p.Rod(s < 0f ? Look.Red : Look.Black, new Vector3(s * 0.065f, 0.275f, -0.215f), new Vector3(s * 0.16f, 0.245f, -0.12f), 0.006f, 8);
            }
            // Controller, power board and radio on the left and right decks.
            p.Box(Look.Steel, new Vector3(-0.30f, 0.17f, 0.02f), new Vector3(0.09f, 0.032f, 0.145f), null, 0.004f);
            p.Box(Look.Black, new Vector3(-0.30f, 0.188f, 0.02f), new Vector3(0.06f, 0.006f, 0.10f));
            p.Box(Look.GreenGlow, new Vector3(-0.32f, 0.192f, 0.065f), new Vector3(0.004f, 0.002f, 0.012f), null, 0f);
            p.Box(Look.AmberGlow, new Vector3(-0.31f, 0.192f, 0.065f), new Vector3(0.004f, 0.002f, 0.012f), null, 0f);
            p.Box(Look.Black, new Vector3(0.30f, 0.165f, 0.0f), new Vector3(0.10f, 0.022f, 0.19f), null, 0.004f);
            for (int i = 0; i < 8; i++)
            {
                p.Box(i % 2 == 0 ? Look.Yellow : Look.Red, new Vector3(0.285f, 0.180f, -0.077f + 0.022f * i), new Vector3(0.022f, 0.010f, 0.010f), null, 0.001f);
                p.Box(Look.GreenGlow, new Vector3(0.325f, 0.177f, -0.077f + 0.022f * i), new Vector3(0.003f, 0.002f, 0.003f), null, 0f);
            }
            p.Box(Look.Board, new Vector3(-0.30f, 0.152f, -0.13f), new Vector3(0.08f, 0.004f, 0.10f), null, 0f);
            p.Box(Look.White, new Vector3(0.247f, 0.40f, -0.12f), new Vector3(0.022f, 0.13f, 0.10f), null, 0.006f);
            p.Box(Look.GreenGlow, new Vector3(0.2595f, 0.44f, -0.10f), new Vector3(0.002f, 0.004f, 0.012f), null, 0f);
            foreach (float s in new[] { -1f, 1f })
                for (int i = 0; i < 3; i++) // wires to the wheels
                    p.Rod(i == 0 ? Look.Red : i == 1 ? Look.Black : Look.Yellow, new Vector3(s * 0.29f + i * 0.007f, 0.15f, 0.10f), new Vector3(s * 0.31f + i * 0.007f, 0.165f, 0.215f), 0.003f, 6);
        }

        static void Shooter(PartBuilder p, Material paint)
        {
            Vector3 c = FlywheelAt;
            foreach (float s in new[] { -1f, 1f })
            {
                // Side plate: a band that carries the hood, tied to the flywheel bearing by spokes.
                void Plate(params Vector2[] outline) => p.Show(paint, Shapes.Plate(outline, 0.006f), new Vector3(s * 0.150f, c.y, c.z), Quaternion.Euler(0f, -90f, 0f));
                Vector2 On(float a, float r) => new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)) * r;
                for (int a = 104; a < 190; a += 9) Plate(On(a, 0.250f), On(a + 9.3f, 0.250f), On(a + 9.3f, 0.292f), On(a, 0.292f));
                foreach (int a in new[] { 112, 146, 180 }) Plate(On(a - 26f, 0.036f), On(a + 26f, 0.036f), On(a + 4f, 0.255f), On(a - 4f, 0.255f));
                Plate(new Vector2(-0.27f, -0.062f), new Vector2(0.075f, -0.062f), new Vector2(0.060f, -0.026f), new Vector2(-0.262f, -0.020f));
                Plate(new Vector2(-0.040f, -0.050f), new Vector2(0.050f, -0.050f), new Vector2(0.040f, 0.030f), new Vector2(0f, 0.046f), new Vector2(-0.036f, 0.030f));
                p.Show(Look.Black, Shapes.Cylinder(0.019f, 0.02f, 16), new Vector3(s * 0.158f, c.y, c.z), Quaternion.Euler(0f, 0f, 90f));
            }
            p.Rod(Look.Black, new Vector3(0.156f, c.y - 0.005f, c.z - 0.11f), new Vector3(0.225f, c.y - 0.005f, c.z - 0.11f), 0.030f, 20);
            // Curved clear hood.
            Vector3 Hood(float a, float r) => c + new Vector3(0f, Mathf.Sin(a * Mathf.Deg2Rad) * r, Mathf.Cos(a * Mathf.Deg2Rad) * r);
            for (int a = 106; a < 182; a += 8) p.Beam(Look.Smoked, Hood(a, 0.275f), Hood(a + 8.4f, 0.275f), 0.292f, 0.005f, 0f);
            foreach (int a in new[] { 106, 144, 182 }) p.Rod(Look.Aluminum, Hood(a, 0.283f) + Vector3.left * 0.15f, Hood(a, 0.283f) + Vector3.right * 0.15f, 0.007f, 10);
            // Camera with its green ring light, looking up at the hub.
            Quaternion up = Quaternion.Euler(-28f, 0f, 0f);
            p.Box(Look.Black, new Vector3(0f, 0.765f, 0.245f), new Vector3(0.10f, 0.05f, 0.03f), up, 0.006f);
            p.Show(Look.GreenGlow, Shapes.Tube(0.017f, 0.012f, 0.004f, 20), new Vector3(-0.022f, 0.774f, 0.2605f), up * Quaternion.Euler(90f, 0f, 0f));
            p.Show(Look.GreenGlow, Shapes.Tube(0.017f, 0.012f, 0.004f, 20), new Vector3(0.022f, 0.774f, 0.2605f), up * Quaternion.Euler(90f, 0f, 0f));
        }

        /// <summary>Telescoping climber tubes: a stage that stretches and a hook on the end.</summary>
        internal static Transform[] Arms(Transform root, Alliance alliance, Material paint)
        {
            var tube = new PartBuilder($"Climber tube {alliance}");
            tube.Box(Look.Aluminum, new Vector3(0f, 0.5f, 0f), new Vector3(0.030f, 1f, 0.030f), null, 0.004f);
            var hook = new PartBuilder($"Climber hook {alliance}");
            hook.Box(paint, new Vector3(0f, -0.015f, 0f), new Vector3(0.036f, 0.05f, 0.036f), null, 0.004f);
            hook.Box(paint, new Vector3(0f, 0.032f, 0.008f), new Vector3(0.012f, 0.014f, 0.085f), null, 0.003f);
            hook.Box(paint, new Vector3(0f, 0.012f, 0.045f), new Vector3(0.012f, 0.05f, 0.013f), null, 0.003f);
            GameObject tubeModel = new GameObject("Tube"), hookModel = new GameObject("Hook");
            tube.Build(tubeModel.transform, "Look");
            hook.Build(hookModel.transform, "Look");
            var arms = new Transform[4];
            for (int i = 0; i < arms.Length; i++)
            {
                arms[i] = new GameObject($"Climber arm {i + 1}").transform;
                arms[i].SetParent(root, false);
                Copy(tubeModel, arms[i]);
                Copy(hookModel, arms[i]);
            }
            Object.DestroyImmediate(tubeModel);
            Object.DestroyImmediate(hookModel);
            return arms;
        }
    }
}
