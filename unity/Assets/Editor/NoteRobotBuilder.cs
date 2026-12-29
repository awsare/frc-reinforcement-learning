using System.Linq;
using FrcRl.Show;
using UnityEngine;

namespace FrcRl.EditorTools
{
    /// <summary>
    /// The visible robot for Crescendo: the same base, bumpers and intake as the other one, with a flat shooter that tilts
    /// and an arm that swings up to put a note in the amp. It is low enough to drive under the stage. No colliders.
    /// </summary>
    static class NoteRobotBuilder
    {
        const float SideX = 0.262f, PlateX = 0.205f, ArmX = 0.236f;
        static readonly Vector3 Tilt = new Vector3(0f, 0.34f, -0.06f), Hinge = new Vector3(0f, 0.25f, 0.30f);
        const float Muzzle = 0.36f, Tail = 0.24f, ArmLength = 0.68f;

        public static void AddLook(GameObject root, Alliance alliance, RobotSpec spec, Transform intakePivot, Transform slot)
        {
            bool isBlue = alliance == Alliance.Blue;
            Material cloth = isBlue ? Look.BlueCloth : Look.RedCloth, paint = isBlue ? Look.Blue : Look.Red, glow = isBlue ? Look.BlueGlow : Look.RedGlow;
            float f = spec.frameSize / 2f, o = spec.HalfWidthWithBumpers;

            var chassis = new GameObject("Chassis").transform;
            chassis.SetParent(root.transform, false);
            var p = new PartBuilder($"Note robot {alliance}");
            RobotBuilder.Base(p, f, spec.wheelOffset);
            RobotBuilder.Bumpers(p, cloth, f, o, spec.bumperThickness);
            Frame(p, paint);
            Electronics(p);
            p.Build(chassis);

            // The shooter tilts about the pivot. Z runs along the way a note leaves.
            Transform barrel = Child(chassis, "Shooter", Tilt);
            var s = new PartBuilder($"Shooter {alliance}");
            Barrel(s, paint);
            s.Build(barrel);
            Transform fly = RobotBuilder.Roller($"Flywheel {alliance}", barrel, new Vector3(0f, 0.052f, Muzzle - 0.05f), PlateX - 0.012f, 0.012f, 0.036f, 6, Look.Orange);
            var rollers = new[]
            {
                RobotBuilder.Roller($"Shooter roller {alliance}", barrel, new Vector3(0f, -0.052f, Muzzle - 0.05f), PlateX - 0.012f, 0.012f, 0.036f, 6, Look.Orange),
                RobotBuilder.Roller($"Feed roller {alliance}", barrel, new Vector3(0f, -0.045f, -0.06f), PlateX - 0.012f, 0.010f, 0.028f, 5, Look.Green),
                RobotBuilder.Roller($"Feed roller two {alliance}", barrel, new Vector3(0f, 0.045f, -0.18f), PlateX - 0.012f, 0.010f, 0.028f, 5, Look.Green),
            };

            // The amp arm lies back along the sides. Z runs along it, and the note sits in the hand at its end.
            Transform arm = Child(chassis, "Amp arm", Hinge);
            var a = new PartBuilder($"Amp arm {alliance}");
            foreach (float e in new[] { -1f, 1f })
            {
                a.Box(Look.Aluminum, new Vector3(e * ArmX, 0f, ArmLength * 0.5f), new Vector3(0.016f, 0.036f, ArmLength), null, 0.004f);
                a.Show(paint, Shapes.Cylinder(0.034f, 0.022f, 24), new Vector3(e * ArmX, 0f, 0f), Quaternion.Euler(0f, 0f, 90f));
                a.Box(Look.Black, new Vector3(e * (ArmX - 0.02f), 0f, ArmLength), new Vector3(0.03f, 0.05f, 0.09f), null, 0.006f);
            }
            a.Rod(Look.Powder, new Vector3(-ArmX, -0.036f, ArmLength), new Vector3(ArmX, -0.036f, ArmLength), 0.013f, 16);
            a.Rod(Look.Orange, new Vector3(-ArmX + 0.03f, 0.036f, ArmLength), new Vector3(ArmX - 0.03f, 0.036f, ArmLength), 0.017f, 16);
            a.Build(arm);

            var strip = new PartBuilder($"Note robot lights {alliance}");
            foreach (float e in new[] { -1f, 1f })
            {
                strip.Box(glow, new Vector3(e * (SideX + 0.0145f), 0.372f, -0.03f), new Vector3(0.004f, 0.014f, 0.56f), null, 0f);
                foreach (float z in new[] { -0.30f, 0.24f }) strip.Box(glow, new Vector3(e * (SideX + 0.0145f), 0.26f, z), new Vector3(0.004f, 0.21f, 0.014f), null, 0f);
            }
            strip.Box(glow, new Vector3(0f, 0.372f, -0.3145f), new Vector3(2f * SideX, 0.014f, 0.004f), null, 0f);
            var edge = new PartBuilder($"Shooter lights {alliance}");
            foreach (float e in new[] { -1f, 1f }) edge.Box(glow, new Vector3(e * (PlateX + 0.006f), 0.062f, 0.06f), new Vector3(0.004f, 0.010f, 0.52f), null, 0f);
            Renderer[] lights = strip.Build(chassis, "Lights", false).GetComponentsInChildren<Renderer>().Concat(edge.Build(barrel, "Lights", false).GetComponentsInChildren<Renderer>()).ToArray();

            Transform intake = RobotBuilder.Intake(chassis, spec, intakePivot, paint, out Transform front, out Transform second);
            root.AddComponent<RobotLook>().Configure(root.GetComponent<Robot>(), chassis, RobotBuilder.Wheels(root, spec), new[] { front, second }, rollers, fly, intakePivot, intake, lights, RobotBuilder.Numbers(chassis, o));
            root.AddComponent<RobotSound>();
            root.AddComponent<ClimberArms>().Configure(root.GetComponent<Climber>(), RobotBuilder.Arms(root.transform, alliance, paint), 0.36f, 0.53f);

            // A note rests in the shooter until the arm takes it.
            slot.SetParent(chassis, false);
            root.AddComponent<NoteHandling>().Configure(root.GetComponent<Robot>(), barrel, arm, slot, ArmLength);
        }

        static Transform Child(Transform parent, string name, Vector3 at)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            return t;
        }

        static void Frame(PartBuilder p, Material paint)
        {
            const float w = 0.0254f, bottom = 0.13f, top = 0.352f;
            foreach (float s in new[] { -1f, 1f })
            {
                float x = s * SideX;
                foreach (float z in new[] { -0.30f, 0.24f }) p.Box(Look.Punched, new Vector3(x, (bottom + top) / 2f, z), new Vector3(w, top - bottom, w));
                p.Box(Look.Punched, new Vector3(x, top, -0.03f), new Vector3(w, w, 0.565f));
                p.Beam(Look.Punched, new Vector3(x, bottom + 0.01f, -0.28f), new Vector3(x, top - 0.02f, -0.07f), 0.02f, w);
                p.Beam(Look.Punched, new Vector3(x, bottom + 0.01f, 0.16f), new Vector3(x, top - 0.02f, -0.05f), 0.02f, w);
                // Bearing plates for the shooter and the arm.
                p.Show(paint, Shapes.Plate(new[] { new Vector2(-0.07f, -0.07f), new Vector2(0.07f, -0.07f), new Vector2(0.045f, 0.035f), new Vector2(0f, 0.055f), new Vector2(-0.045f, 0.035f) }, 0.006f), new Vector3(x - s * 0.016f, Tilt.y, Tilt.z), Quaternion.Euler(0f, 90f, 0f));
                p.Show(Look.Black, Shapes.Cylinder(0.021f, 0.05f, 16), new Vector3(x - s * 0.03f, Tilt.y, Tilt.z), Quaternion.Euler(0f, 0f, 90f));
                p.Show(paint, Shapes.Plate(new[] { new Vector2(-0.06f, -0.10f), new Vector2(0.04f, -0.10f), new Vector2(0.03f, 0.03f), new Vector2(-0.03f, 0.03f) }, 0.006f), new Vector3(x - s * 0.006f, Hinge.y, Hinge.z), Quaternion.Euler(0f, 90f, 0f));
                // The bases of the climber arms, and their winches.
                p.Box(Look.Aluminum, new Vector3(s * 0.27f, 0.24f, 0f), new Vector3(0.042f, 0.26f, 0.042f), null, 0.005f);
                p.Rod(Look.Black, new Vector3(s * 0.31f, 0.17f, -0.03f), new Vector3(s * 0.31f, 0.17f, -0.12f), 0.026f, 20);
            }
            foreach (float z in new[] { -0.30f, 0.24f }) p.Box(Look.Punched, new Vector3(0f, z < 0f ? top : bottom + 0.02f, z), new Vector3(2f * SideX - w, w, w));
            // The slide that leads a note from the intake up to the shooter.
            p.Beam(Look.Smoked, new Vector3(0f, 0.125f, 0.34f), new Vector3(0f, 0.27f, 0.02f), 0.42f, 0.005f, 0f);
        }

        static void Electronics(PartBuilder p)
        {
            // Battery low at the back.
            p.Box(Look.Black, new Vector3(0f, 0.17f, -0.215f), new Vector3(0.182f, 0.165f, 0.078f), null, 0.006f);
            p.Box(Look.Steel, new Vector3(0f, 0.257f, -0.215f), new Vector3(0.184f, 0.012f, 0.08f), null, 0.003f);
            p.Box(Look.Orange, new Vector3(0f, 0.17f, -0.2555f), new Vector3(0.13f, 0.06f, 0.002f), null, 0f);
            // Controller and power board beside the shooter, and two cameras that look back over the bumper.
            p.Box(Look.Steel, new Vector3(-0.155f, 0.12f, -0.02f), new Vector3(0.09f, 0.032f, 0.145f), null, 0.004f);
            p.Box(Look.GreenGlow, new Vector3(-0.175f, 0.137f, 0.025f), new Vector3(0.004f, 0.002f, 0.012f), null, 0f);
            p.Box(Look.Black, new Vector3(0.155f, 0.115f, -0.02f), new Vector3(0.10f, 0.022f, 0.19f), null, 0.004f);
            for (int i = 0; i < 8; i++) p.Box(i % 2 == 0 ? Look.Yellow : Look.Red, new Vector3(0.14f, 0.130f, -0.097f + 0.022f * i), new Vector3(0.022f, 0.010f, 0.010f), null, 0.001f);
            foreach (float s in new[] { -1f, 1f })
            {
                Quaternion up = Quaternion.Euler(-20f, 180f + s * 20f, 0f);
                Vector3 at = new Vector3(s * 0.20f, 0.30f, -0.325f);
                p.Box(Look.Black, at, new Vector3(0.09f, 0.05f, 0.03f), up, 0.006f);
                p.Show(Look.GreenGlow, Shapes.Tube(0.016f, 0.011f, 0.004f, 20), at + up * new Vector3(0f, 0f, 0.016f), up * Quaternion.Euler(90f, 0f, 0f));
            }
        }

        static void Barrel(PartBuilder p, Material paint)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                void Plate(params Vector2[] outline) => p.Show(paint, Shapes.Plate(outline, 0.006f), new Vector3(s * PlateX, 0f, 0f), Quaternion.Euler(0f, -90f, 0f));
                // A thin plate with openings: rails above and below, and ribs between them.
                Plate(new Vector2(-Tail, 0.045f), new Vector2(Muzzle, 0.045f), new Vector2(Muzzle - 0.01f, 0.075f), new Vector2(-Tail + 0.03f, 0.075f));
                Plate(new Vector2(-Tail, -0.045f), new Vector2(Muzzle, -0.045f), new Vector2(Muzzle - 0.01f, -0.075f), new Vector2(-Tail + 0.03f, -0.075f));
                foreach (float z in new[] { -Tail + 0.02f, -0.10f, 0.02f, 0.14f, 0.24f }) Plate(new Vector2(z - 0.016f, -0.05f), new Vector2(z + 0.016f, -0.05f), new Vector2(z + 0.016f, 0.05f), new Vector2(z - 0.016f, 0.05f));
                Plate(new Vector2(Muzzle - 0.10f, -0.05f), new Vector2(Muzzle - 0.01f, -0.05f), new Vector2(Muzzle - 0.01f, 0.05f), new Vector2(Muzzle - 0.10f, 0.05f));
                foreach (float y in new[] { -0.052f, 0.052f }) p.Rod(Look.Black, new Vector3(s * (PlateX + 0.004f), y, Muzzle - 0.05f), new Vector3(s * (PlateX + 0.028f), y, Muzzle - 0.05f), 0.021f, 20);
            }
            foreach (float z in new[] { -Tail + 0.02f, 0.10f }) p.Rod(Look.Aluminum, new Vector3(-PlateX, 0.062f, z), new Vector3(PlateX, 0.062f, z), 0.008f, 10);
            p.Box(Look.Smoked, new Vector3(0f, -0.075f, 0.02f), new Vector3(2f * PlateX - 0.01f, 0.004f, 0.46f), null, 0f);
        }
    }
}
