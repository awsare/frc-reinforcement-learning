using System.Linq;

namespace FrcRl.Online
{
    /// <summary>Which robot on the field belongs to which spot in the lobby.</summary>
    public static class MatchCast
    {
        /// <summary>Finds the robot for each spot and takes the ones this match does not need off the field. Null is no robot.</summary>
        public static Robot[] Prepare(Field field, Setup setup)
        {
            var all = new Robot[Session.Spots];
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                Robot[] team = field.Robots.Where(r => r.Alliance == side).ToArray();
                for (int i = 0; i < team.Length && i < Session.PerSide; i++) all[(int)side * Session.PerSide + i] = team[i];
            }
            for (int i = 0; i < all.Length; i++)
            {
                if (i % Session.PerSide < setup.Robots(Session.SideOf(i)) || all[i] == null) continue;
                field.RemoveRobot(all[i]);
                all[i] = null;
            }
            return all;
        }
    }
}
