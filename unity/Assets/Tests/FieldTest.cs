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
    /// <summary>Loads the real Milestone 1 scene, so tests cover what you see in the editor.</summary>
    public abstract class FieldTest
    {
        protected Field field;
        protected Robot blue, red;

        protected virtual bool KeepKeyboard => false;

        [UnitySetUp]
        public IEnumerator LoadField()
        {
            // Run physics as fast as the computer allows, at the normal step size.
            Time.captureDeltaTime = KeepKeyboard ? Time.fixedDeltaTime : 0.3f;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Generated/Milestone1.unity", new LoadSceneParameters(LoadSceneMode.Single));
            field = UnityEngine.Object.FindAnyObjectByType<Field>();
            blue = field.Robots.First(r => r.Alliance == Alliance.Blue);
            red = field.Robots.First(r => r.Alliance == Alliance.Red);
            if (!KeepKeyboard) UnityEngine.Object.Destroy(UnityEngine.Object.FindAnyObjectByType<KeyboardDriver>().gameObject);
            yield return null;
        }

        [TearDown]
        public void RestoreClock() => Time.captureDeltaTime = 0f;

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
            foreach (Cargo c in field.Cargo) c.HoldInHub(field.Hub.transform.position);
        }

        protected static Quaternion Facing(Vector3 direction) => Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.z));

        protected static RobotCommand Go(float x, float z, float yaw = 0f) => new RobotCommand { velocity = new Vector2(x, z), yawRate = yaw };
    }
}
