using System.Collections.Generic;

namespace FrcRl
{
    /// <summary>How the robots of a match did one by one, best first.</summary>
    public static class Leaderboard
    {
        public struct Line
        {
            /// <summary>1 for the best. Robots with the same score share a place.</summary>
            public int place;
            public Robot robot;
            public int cargo, hang;
            /// <summary>Points given to the opponents. Only shown, they do not change the place.</summary>
            public int fouls;
            public int Total => cargo + hang;
        }

        public static List<Line> Of(Field field)
        {
            var lines = new List<Line>();
            foreach (Robot r in field.Robots) lines.Add(new Line { robot = r, cargo = r.CargoPoints, hang = r.Climber.Points, fouls = r.FoulsGiven });
            lines.Sort((a, b) => a.Total != b.Total ? b.Total.CompareTo(a.Total) : a.robot.Index.CompareTo(b.robot.Index));
            for (int i = 0; i < lines.Count; i++)
            {
                Line line = lines[i];
                line.place = i > 0 && lines[i - 1].Total == line.Total ? lines[i - 1].place : i + 1;
                lines[i] = line;
            }
            return lines;
        }
    }
}
