using System.Collections.Generic;
using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Path finding for scripted robots around the hub, the hangars and everything else that stands on the field. The field is split into
    /// small squares, and a square is free if a robot centred on it clears everything at any heading.
    /// Positions are relative to the field. Moving robots and cargo are not included.
    /// </summary>
    public class NavGrid
    {
        const float Cell = 0.2f;
        const int Straight = 20, Diagonal = 28; // step costs in cm
        const ushort Unreached = ushort.MaxValue;

        readonly int columns, rows;
        readonly bool[] free;
        readonly Dictionary<int, ushort[]> distances = new Dictionary<int, ushort[]>(); // by goal square, filled when first needed

        /// <param name="keepOut">Optional hangar to stay clear of, for when touching a robot there is a foul.</param>
        public NavGrid(Field field, Hangar keepOut = null)
        {
            columns = Mathf.CeilToInt(2f * FieldSpec.HalfLength / Cell);
            rows = Mathf.CeilToInt(2f * FieldSpec.HalfWidth / Cell);
            free = new bool[columns * rows];
            float half = field.Robots.Count > 0 ? field.Robots[0].Spec.HalfWidthWithBumpers : 0.463f;
            float headroom = field.Robots.Count > 0 ? field.Robots[0].Spec.headroom : 0.97f;
            Physics.SyncTransforms();
            var hits = new Collider[64];
            for (int i = 0; i < free.Length; i++)
                // Far enough out not to touch a robot whose bumpers just reach into the zone.
                free[i] = (keepOut == null || !keepOut.Contains(Centre(i), 3.5f * half)) && Clears(field.transform.TransformPoint(Centre(i)), half, headroom, hits);

            DropPockets();
        }

        /// <summary>The same grid with some more squares taken.</summary>
        public NavGrid(NavGrid like, System.Func<Vector3, bool> taken)
        {
            (columns, rows) = (like.columns, like.rows);
            free = (bool[])like.free.Clone();
            for (int i = 0; i < free.Length; i++) free[i] &= !taken(Centre(i));
            DropPockets();
        }

        /// <summary>Leaves out pockets no robot can drive into, such as the inside of the hub.</summary>
        void DropPockets()
        {
            ushort[] reach = DistancesTo(NearestFree(new Vector3(0f, 0f, -3f)));
            for (int i = 0; i < free.Length; i++) free[i] &= reach[i] != Unreached;
            distances.Clear();
        }

        static bool Clears(Vector3 centre, float half, float headroom, Collider[] hits)
        {
            const float ground = 0.03f; // just off the carpet
            for (int angle = 0; angle < 90; angle += 30)
            {
                int count = Physics.OverlapBoxNonAlloc(centre + Vector3.up * (headroom + ground) * 0.5f, new Vector3(half, (headroom - ground) * 0.5f, half), hits, Quaternion.Euler(0f, angle, 0f));
                for (int i = 0; i < count; i++) if (hits[i].attachedRigidbody == null) return false;
            }
            return true;
        }

        public bool IsFree(Vector3 p) => free[Index(p)];

        /// <summary>Driving distance between two points, m.</summary>
        public float Distance(Vector3 from, Vector3 to) =>
            Mathf.Max(DistancesTo(NearestFree(to))[NearestFree(from)] * 0.01f, new Vector2(to.x - from.x, to.z - from.z).magnitude);

        /// <summary>The farthest point along the path that can be driven to in a straight line.</summary>
        public Vector3 Next(Vector3 from, Vector3 to)
        {
            if (IsClear(from, to)) return to;
            int cell = NearestFree(from), goal = NearestFree(to);
            if (cell == goal) return to;
            ushort[] distance = DistancesTo(goal);
            Vector3 best = Centre(cell);
            for (int i = 0; i < 60 && cell != goal; i++)
            {
                cell = Downhill(cell, distance);
                if (!IsClear(from, Centre(cell))) break;
                best = Centre(cell);
            }
            return best;
        }

        /// <summary>True if the straight line stays on free squares. A start against a wall is allowed.</summary>
        public bool IsClear(Vector3 from, Vector3 to)
        {
            float length = Vector3.Distance(from, to);
            int steps = Mathf.CeilToInt(length / (Cell * 0.5f));
            bool leaving = !IsFree(from);
            for (int i = 1; i <= steps; i++)
            {
                if (IsFree(Vector3.Lerp(from, to, (float)i / steps))) leaving = false;
                else if (!leaving || i * Cell * 0.5f > 0.5f) return false;
            }
            return true;
        }

        int Index(Vector3 p) =>
            Mathf.Clamp((int)((p.x + FieldSpec.HalfLength) / Cell), 0, columns - 1) +
            Mathf.Clamp((int)((p.z + FieldSpec.HalfWidth) / Cell), 0, rows - 1) * columns;

        Vector3 Centre(int i) =>
            new Vector3((i % columns + 0.5f) * Cell - FieldSpec.HalfLength, 0f, (i / columns + 0.5f) * Cell - FieldSpec.HalfWidth);

        int NearestFree(Vector3 p)
        {
            int at = Index(p);
            if (free[at]) return at;
            int cx = at % columns, cz = at / columns, best = at;
            float nearest = float.MaxValue;
            for (int ring = 1; ring < columns; ring++)
            {
                for (int z = cz - ring; z <= cz + ring; z++)
                    for (int x = cx - ring; x <= cx + ring; x++)
                    {
                        if (x < 0 || z < 0 || x >= columns || z >= rows) continue;
                        if (Mathf.Max(Mathf.Abs(x - cx), Mathf.Abs(z - cz)) != ring || !free[x + z * columns]) continue;
                        float d = (Centre(x + z * columns) - p).sqrMagnitude;
                        if (d < nearest) { nearest = d; best = x + z * columns; }
                    }
                if (nearest < ring * ring * Cell * Cell) break;
            }
            return best;
        }

        int Downhill(int cell, ushort[] distance)
        {
            int best = cell;
            foreach (var (next, _) in Neighbours(cell)) if (distance[next] < distance[best]) best = next;
            return best;
        }

        readonly List<(int, int)> neighbours = new List<(int, int)>(8);

        List<(int cell, int cost)> Neighbours(int cell)
        {
            neighbours.Clear();
            int x = cell % columns, z = cell / columns;
            bool Open(int dx, int dz) => x + dx >= 0 && x + dx < columns && z + dz >= 0 && z + dz < rows && free[cell + dx + dz * columns];
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if ((dx == 0 && dz == 0) || !Open(dx, dz)) continue;
                    if (dx != 0 && dz != 0 && !(Open(dx, 0) && Open(0, dz))) continue; // no cutting corners
                    neighbours.Add((cell + dx + dz * columns, dx != 0 && dz != 0 ? Diagonal : Straight));
                }
            return neighbours;
        }

        ushort[] DistancesTo(int goal)
        {
            if (distances.TryGetValue(goal, out ushort[] result)) return result;
            result = new ushort[free.Length];
            System.Array.Fill(result, Unreached);
            result[goal] = 0;

            // Dijkstra's algorithm with one bucket per distance, reused in a ring because steps are short.
            var buckets = new List<int>[Diagonal + 1];
            for (int i = 0; i < buckets.Length; i++) buckets[i] = new List<int>();
            buckets[0].Add(goal);
            for (int d = 0, idle = 0; idle <= buckets.Length; d++)
            {
                List<int> bucket = buckets[d % buckets.Length];
                idle = bucket.Count > 0 ? 0 : idle + 1;
                foreach (int cell in bucket)
                {
                    if (result[cell] != d) continue;
                    foreach (var (next, cost) in Neighbours(cell))
                    {
                        if (d + cost >= result[next]) continue;
                        result[next] = (ushort)(d + cost);
                        buckets[(d + cost) % buckets.Length].Add(next);
                    }
                }
                bucket.Clear();
            }
            return distances[goal] = result;
        }
    }
}
