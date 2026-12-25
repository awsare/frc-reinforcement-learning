using System.Collections.Generic;
using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Shares one alliance's loose cargo out among its robots, so that partners do not all go for the same ball.
    /// Every robot on the floor claims the nearest balls it has room for, shortest distance first.
    /// </summary>
    public class CargoClaims
    {
        const float DefenderWaits = 3f; // a defender counts as this many metres farther away, so scorers get most of the cargo
        const float KeepClaim = 0.8f; // a robot's own claims count as this much closer, so they do not flip back and forth

        readonly Field field;
        readonly Alliance alliance;
        readonly List<(float distance, Robot robot, Cargo ball)> options = new List<(float, Robot, Cargo)>();
        readonly Dictionary<Robot, int> room = new Dictionary<Robot, int>();
        Dictionary<Cargo, Robot> claims = new Dictionary<Cargo, Robot>(), before = new Dictionary<Cargo, Robot>();
        float updated = -1f;

        public CargoClaims(Field field, Alliance alliance)
        {
            this.field = field;
            this.alliance = alliance;
        }

        /// <summary>The robot a ball is meant for. Null if anybody may take it.</summary>
        public Robot Owner(Cargo ball)
        {
            if (updated != Time.fixedTime) Update();
            return claims.TryGetValue(ball, out Robot robot) ? robot : null;
        }

        public void Clear()
        {
            claims.Clear();
            updated = -1f;
        }

        void Update()
        {
            updated = Time.fixedTime;
            (claims, before) = (before, claims);
            claims.Clear();
            options.Clear();
            room.Clear();
            foreach (Robot r in field.Robots)
            {
                if (r.Alliance != alliance || r.Climber.OffFloor || r.Held.Count >= r.Spec.capacity) continue;
                room[r] = r.Spec.capacity - r.Held.Count;
                foreach (Cargo c in field.Cargo)
                {
                    if (c.Alliance != alliance || c.State != CargoState.Free) continue;
                    Vector3 way = c.Body.position - r.Body.position;
                    float distance = new Vector2(way.x, way.z).magnitude + (r.Defends ? DefenderWaits : 0f);
                    options.Add((before.TryGetValue(c, out Robot owner) && owner == r ? distance * KeepClaim : distance, r, c));
                }
            }
            options.Sort((a, b) => a.distance.CompareTo(b.distance));
            foreach ((_, Robot r, Cargo c) in options)
            {
                if (room[r] == 0 || claims.ContainsKey(c)) continue;
                claims[c] = r;
                room[r]--;
            }
        }
    }
}
