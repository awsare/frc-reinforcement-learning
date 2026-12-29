using UnityEngine;

namespace FrcRl.Online
{
    /// <summary>Robot commands as they travel. Both ends use the squeezed version, so both move the robot the same way.</summary>
    public static class Commands
    {
        const float MaxSpeed = 8f, MaxTurn = 10f;

        public static void Write(Packet p, RobotCommand c)
        {
            p.Small(c.velocity.x, MaxSpeed);
            p.Small(c.velocity.y, MaxSpeed);
            p.Small(c.yawRate, MaxTurn);
            p.Byte((c.intake ? 1 : 0) | (int)c.shooter << 1 | (int)c.climb << 3 | (c.press ? 32 : 0));
        }

        public static RobotCommand Read(Packet p)
        {
            var c = new RobotCommand { velocity = new Vector2(p.Small(MaxSpeed), p.Small(MaxSpeed)), yawRate = p.Small(MaxTurn) };
            int buttons = p.Byte();
            c.intake = (buttons & 1) != 0;
            c.shooter = (ShooterAction)(buttons >> 1 & 3);
            c.press = (buttons & 32) != 0;
            int climb = buttons >> 3 & 3;
            if (climb > (int)ClimbCommand.Up) throw new BadPacketException("no such climb");
            c.climb = (ClimbCommand)climb;
            return c;
        }

        static readonly Packet scratch = new Packet();

        /// <summary>A command after a trip over the network.</summary>
        public static RobotCommand Squeeze(RobotCommand c)
        {
            scratch.Start(Kind.Commands);
            Write(scratch, c);
            scratch.Load(new System.ArraySegment<byte>(scratch.Bytes, 0, scratch.Length));
            scratch.Byte();
            return Read(scratch);
        }
    }
}
