using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>People beside the field who disappear while they would cover it: close to the camera, or on the edge it looks in from.</summary>
    public class StepAside : MonoBehaviour
    {
        [SerializeField] GameObject[] people;
        [SerializeField] Vector3[] spots;

        public void Configure(GameObject[] all, Vector3[] where)
        {
            people = all;
            spots = where;
        }

        void LateUpdate()
        {
            Camera view = Camera.main;
            if (view == null) return;
            Vector3 eye = view.transform.position;
            Robot robot = view.TryGetComponent(out PlayCamera play) ? play.Target : null;
            Vector2 from = new Vector2(eye.x, eye.z), to = robot ? new Vector2(robot.transform.position.x, robot.transform.position.z) - from : Vector2.zero;
            for (int i = 0; i < people.Length; i++)
            {
                Vector2 at = new Vector2(spots[i].x, spots[i].z) - from;
                // The nearest point on the line from the camera to the robot.
                float along = to.sqrMagnitude > 0.01f ? Mathf.Clamp01(Vector2.Dot(at, to) / to.sqrMagnitude) : 0f;
                bool sameEnd = Mathf.Abs(eye.x) > FieldSpec.HalfLength - 0.5f && spots[i].x * Mathf.Sign(eye.x) > FieldSpec.HalfLength;
                bool sameSide = Mathf.Abs(eye.z) > FieldSpec.HalfWidth && spots[i].z * Mathf.Sign(eye.z) > FieldSpec.HalfWidth && Mathf.Abs(at.x) < 3.5f;
                bool close = robot && eye.y < 6.2f && (sameEnd || sameSide || (at - to * along).magnitude < 1.1f && along < 0.95f) || at.magnitude < 2.7f && eye.y < 3.4f;
                if (people[i].activeSelf == close) people[i].SetActive(!close);
            }
        }
    }
}
