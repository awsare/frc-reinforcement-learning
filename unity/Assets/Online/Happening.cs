using UnityEngine;

namespace FrcRl.Online
{
    /// <summary>
    /// Something that happened in a moment, such as a shot or a foul. Snapshots only show the result, so the lights,
    /// sounds, effects and announcer on other computers hear about it this way.
    /// </summary>
    public struct Happening
    {
        public enum What : byte { PickedUp, Shot, Ejected, Scored, Foul, Hit }

        const float Room = 12f;
        const int Nobody = 255;

        public int tick;
        public What what;
        /// <summary>For a goal, "robot" is the alliance it counted for and "other" the goal. For a foul, "robot" is the alliance that gets the points.</summary>
        public int robot, other, ball, points;
        public Vector3 at;
        public float strength;
        public string words;

        public void Write(Packet p)
        {
            p.Int(tick);
            p.Byte((int)what);
            switch (what)
            {
                case What.Scored: p.Byte(ball); p.Byte(points << 2 | robot << 1 | other); break;
                case What.Foul: p.Byte(robot); p.Byte(points); p.Text(words); break;
                case What.Hit: p.Byte(robot); p.Byte(other < 0 ? Nobody : other); p.Vector(at, Room); p.Tiny(strength, 1f); break;
                default: p.Byte(robot); p.Byte(ball); break;
            }
        }

        public static Happening Read(Packet p)
        {
            var h = new Happening { tick = p.Int(), what = (What)p.Below(6), other = -1 };
            switch (h.what)
            {
                case What.Scored:
                    h.ball = p.Byte();
                    h.points = p.Byte();
                    (h.points, h.robot, h.other) = (h.points >> 2, h.points >> 1 & 1, h.points & 1);
                    break;
                case What.Foul: h.robot = p.Below(2); h.points = p.Byte(); h.words = p.Text(); break;
                case What.Hit:
                    h.robot = p.Byte();
                    h.other = p.Byte();
                    if (h.other == Nobody) h.other = -1;
                    h.at = p.Vector(Room);
                    h.strength = p.Tiny(1f);
                    break;
                default: h.robot = p.Byte(); h.ball = p.Byte(); break;
            }
            return h;
        }
    }
}
