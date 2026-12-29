using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>
    /// Moves the shooter and the amp arm of a Crescendo robot, and the note between them. The shooter tilts to the angle of
    /// the shot it would take now. The arm comes up when a robot with a note gets close to its amp and faces it.
    /// Only for looks: Robot decides how a note really leaves.
    /// </summary>
    public class NoteHandling : MonoBehaviour
    {
        [SerializeField] Robot robot;
        [SerializeField] Transform shooter, arm, slot;
        [SerializeField] float armLength;

        const float Lowest = 14f, Highest = 58f;            // degrees up from the floor
        const float ArmBack = 166f, ArmUp = 76f;            // degrees from straight ahead
        const float FacingAmp = 50f;                       // away from the amp's wall, and the note stays in the shooter

        float tilt = Lowest, raised;

        public void Configure(Robot owner, Transform barrel, Transform ampArm, Transform noteSlot, float length)
        {
            robot = owner; shooter = barrel; arm = ampArm; slot = noteSlot; armLength = length;
            Move();
        }

        /// <summary>True while the note belongs in the amp arm.</summary>
        bool AtAmp() => robot.Field.Speakers.IsAtAmp(robot) && Vector3.Angle(transform.forward, robot.Field.transform.forward) < FacingAmp;

        void Update()
        {
            if (robot.Field == null) return;
            bool loaded = robot.Held.Count > 0 && !robot.Climber.OffFloor, amp = loaded && AtAmp();
            float goal = Lowest;
            if (loaded && !amp)
            {
                float time = robot.Field.Goals.Flight(transform.position + Vector3.up * robot.Spec.muzzleHeight, Goal.Upper, robot.Alliance, robot.Spec, out float distance, out float up);
                goal = Mathf.Clamp(Mathf.Atan2(up, distance / time) * Mathf.Rad2Deg, Lowest, Highest);
            }
            tilt = Mathf.Lerp(tilt, goal, 1f - Mathf.Exp(-12f * Time.deltaTime));
            raised = Mathf.MoveTowards(raised, amp ? 1f : 0f, Time.deltaTime * 4.5f);
            Move();
        }

        void Move()
        {
            shooter.localRotation = Quaternion.Euler(-tilt, 0f, 0f);
            float swing = Mathf.SmoothStep(0f, 1f, raised);
            arm.localRotation = Quaternion.Euler(-Mathf.Lerp(ArmBack, ArmUp, swing), 0f, 0f);
            // The hand passes the shooter on its way up and takes the note along.
            Quaternion inHand = arm.localRotation * Quaternion.Euler(-60f, 0f, 0f);
            slot.localPosition = Vector3.Lerp(shooter.localPosition + shooter.localRotation * new Vector3(0f, 0f, 0.06f), arm.localPosition + arm.localRotation * new Vector3(0f, 0f, armLength), swing);
            slot.localRotation = Quaternion.Slerp(shooter.localRotation, inHand, swing);
        }
    }
}
