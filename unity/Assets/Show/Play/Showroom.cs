using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>Your robot turning on a lit stage beside the field, shown behind the menus.</summary>
    public class Showroom : MonoBehaviour
    {
        [SerializeField] GameObject blue, red;
        [Tooltip("Stage, robots and lights, hidden during matches")] [SerializeField] GameObject parts;
        [SerializeField] Transform table;
        [Tooltip("Takes the alliance color")] [SerializeField] Light rim;
        [SerializeField] Vector3 eye, middle;

        const float FieldView = 38f, RobotAcross = 0.70f; // where the robot sits on the screen, from the left

        public bool Open { get; private set; }

        public void Configure(GameObject blueRobot, GameObject redRobot, Transform turntable, GameObject everything, Light back, Vector3 from, Vector3 to)
        {
            blue = blueRobot; red = redRobot; table = turntable; parts = everything; rim = back; eye = from; middle = to;
        }

        public void SetOpen(bool on)
        {
            Open = on;
            parts.SetActive(on);
            Update();
        }

        void Update()
        {
            if (!Open) return;
            bool isBlue = PlayOptions.Side == Alliance.Blue;
            blue.SetActive(isBlue);
            red.SetActive(!isBlue);
            rim.color = isBlue ? new Color(0.25f, 0.5f, 1f) : new Color(1f, 0.25f, 0.22f);
            table.Rotate(0f, 20f * Time.unscaledDeltaTime, 0f);
        }

        public void View(float aspect, out Vector3 position, out Quaternion rotation, out float field)
        {
            float t = Time.unscaledTime * 0.35f;
            position = eye + new Vector3(0f, Mathf.Sin(t * 0.7f) * 0.05f, Mathf.Sin(t) * 0.10f);
            float aside = Mathf.Atan((RobotAcross - 0.5f) * 2f * Mathf.Tan(FieldView * 0.5f * Mathf.Deg2Rad) * aspect) * Mathf.Rad2Deg;
            rotation = Quaternion.AngleAxis(-aside, Vector3.up) * Quaternion.LookRotation(middle - position);
            field = FieldView;
        }
    }
}
