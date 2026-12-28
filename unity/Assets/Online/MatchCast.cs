using System.Linq;

namespace FrcRl.Online
{
    /// <summary>Which robot on the field belongs to which spot in the lobby.</summary>
    public static class MatchCast
    {
        /// <summary>Finds the robot for each spot and takes the ones a 1v1 does not need off the field. Null is no robot.</summary>
        public static Robot[] Prepare(Field field, bool duel)
        {
            var all = new Robot[Session.Spots];
            foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
            {
                Robot[] team = field.Robots.Where(r => r.Alliance == side).ToArray();
                for (int i = 0; i < team.Length && i < 3; i++) all[(int)side * 3 + i] = team[i];
            }
            for (int i = 0; i < all.Length; i++)
            {
                if (!duel || i % 3 == 0 || all[i] == null) continue;
                field.RemoveRobot(all[i]);
                all[i] = null;
            }
            return all;
        }
    }
}
