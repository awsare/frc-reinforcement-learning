using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>People beside the field who disappear while they would block the camera.</summary>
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
            for (int i = 0; i < people.Length; i++)
            {
                bool close = eye.y < 3.4f && new Vector2(spots[i].x - eye.x, spots[i].z - eye.z).sqrMagnitude < 2.2f * 2.2f;
                if (people[i].activeSelf == close) people[i].SetActive(!close);
            }
        }
    }
}
