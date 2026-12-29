using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FrcRl.Tests
{
    /// <summary>Loads the real match scene, so tests cover what you see in the editor.</summary>
    public abstract class FieldTest
    {
        protected Field field;
        protected Robot blue, red;

        protected virtual bool KeepKeyboard => false;
        /// <summary>Most tests use one robot per alliance, moved only by the test.</summary>
        protected virtual bool KeepScripts => false;
        protected virtual string Scene => "Match";

        [UnitySetUp]
        public IEnumerator LoadField()
        {
            // Run physics as fast as the computer allows, at the normal step size.
            Time.captureDeltaTime = KeepKeyboard ? Time.fixedDeltaTime : 0.3f;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode($"Assets/Generated/{Scene}.unity", new LoadSceneParameters(LoadSceneMode.Single));
            field = UnityEngine.Object.FindAnyObjectByType<Field>();
            blue = field.Robots.First(r => r.Alliance == Alliance.Blue);
            red = field.Robots.First(r => r.Alliance == Alliance.Red);
            var keyboard = UnityEngine.Object.FindAnyObjectByType<KeyboardDriver>();
            if (!KeepScripts)
            {
                foreach (Robot r in field.Robots.ToArray())
                {
                    r.Driver.enabled = false;
                    if (r != blue && r != red) field.RemoveRobot(r);
                }
                field.RandomStart = false;
            }
            if (KeepKeyboard) keyboard.SetManual(true);
            else UnityEngine.Object.Destroy(keyboard.gameObject);
            yield return null;
            field.ResetField();
        }

        [TearDown]
        public void RestoreClock() => Time.captureDeltaTime = 0f;

        readonly int[] stepsOutside = new int[22];
        protected float deepest;

        /// <summary>Fails if anything has left the field or a robot is not where a robot can be.</summary>
        protected void CheckBounds()
        {
            for (int i = 0; i < field.Cargo.Count; i++)
            {
                Cargo c = field.Cargo[i];
                Vector3 p = c.Body.position;
                float outside = Mathf.Max(Mathf.Abs(p.x) - FieldSpec.HalfLength, Mathf.Abs(p.z) - FieldSpec.HalfWidth, -p.y, p.y - 8f);
                bool isOut = c.State == CargoState.Free && !(outside <= 0f); // written this way so NaN counts as out
                stepsOutside[i] = isOut ? stepsOutside[i] + 1 : 0;
                deepest = Mathf.Max(deepest, isOut ? outside : 0f);
                // A hard hit can press the centre just past a surface, but it must come straight back. A note that flies into
                // a speaker is a little farther out when it is counted, one step later.
                if (stepsOutside[i] > 3 || (isOut && !(outside < (c is Note ? 0.4f : 0.2f)))) Assert.Fail($"{c.name} left the field at {p}");
            }
            foreach (Robot r in field.Robots)
            {
                Vector3 p = r.Body.position;
                if (Mathf.Abs(p.x) > FieldSpec.HalfLength || Mathf.Abs(p.z) > FieldSpec.HalfWidth || field.Hub && new Vector2(p.x, p.z).magnitude < 1.2f)
                    Assert.Fail($"{r.name} is somewhere impossible: {p}");
                if (r.Climber.OffFloor) continue;
                if (Mathf.Abs(p.y) > 0.01f || Vector3.Angle(r.Body.rotation * Vector3.up, Vector3.up) > 0.5f)
                    Assert.Fail($"{r.name} is not level on the floor: {p}, {r.Body.rotation.eulerAngles}");
            }
        }

        protected string Perched() => string.Join("; ", field.Cargo
            .Where(c => c.State == CargoState.Free && c.Body.position.y > 0.22f)
            .Select(c => $"{c.name} at {c.Body.position.ToString("0.00")} moving {c.Body.linearVelocity.magnitude:0.00}, touching {Touching(c)}"));

        /// <summary>What is holding a ball up, with the state of any robot involved.</summary>
        static string Touching(Cargo c) => string.Join(" and ", Physics.OverlapSphere(c.Body.position, FieldSpec.CargoRadius + 0.02f)
            .Where(o => o.attachedRigidbody != c.Body)
            .Select(o => o.GetComponentInParent<Robot>() is Robot r && r
                ? $"{o.name} of {r.name} ({r.Climber.State}, {r.Climber.Rung} to {r.Climber.Goal}, {r.Climber.Progress:0.00}) at {r.Body.position.ToString("0.00")}"
                : o.name));

        protected static IEnumerator Steps(int count, Action each = null)
        {
            for (int i = 0; i < count; i++)
            {
                yield return new WaitForFixedUpdate();
                each?.Invoke();
            }
        }

        protected static IEnumerator Seconds(float seconds, Action each = null) => Steps(Mathf.RoundToInt(seconds / Time.fixedDeltaTime), each);

        protected void ClearCargo()
        {
            field.Hub.Clear();
            foreach (Cargo c in field.Cargo) c.HoldInHub(field.Hub.transform.position);
        }

        protected Robot AddRobot(Alliance alliance, Vector3 position, Vector3 facing)
        {
            Robot source = alliance == Alliance.Blue ? blue : red;
            Robot copy = UnityEngine.Object.Instantiate(source, position, Facing(facing), field.transform);
            copy.name = $"{alliance} robot {field.Robots.Count}";
            field.AddRobot(copy);
            return copy;
        }

        /// <summary>A spot in an alliance's hangar, from its wall and the guardrail.</summary>
        protected Vector3 InHangar(Alliance alliance, float fromWall, float fromRail) => field.HangarFor(alliance).Point(fromWall, fromRail);

        protected static Quaternion Facing(Vector3 direction) => Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.z));

        protected static RobotCommand Go(float x, float z, float yaw = 0f) => new RobotCommand { velocity = new Vector2(x, z), yawRate = yaw };
    }
}
