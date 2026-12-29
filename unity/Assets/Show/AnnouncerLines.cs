using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>All recorded lines. A key such as "score.Comet" says when a line fits.</summary>
    public class AnnouncerLines : ScriptableObject
    {
        [Serializable]
        public struct Line
        {
            public string key, text;
            [Tooltip("Lines with the same wording for different robots share this")] public string like;
            public AudioClip clip;
            [Tooltip("Seconds into the clip where each word of a countdown starts")] public float[] beats;
        }

        [SerializeField] Line[] lines = Array.Empty<Line>();

        Dictionary<string, List<int>> byKey;
        readonly Dictionary<string, int> used = new Dictionary<string, int>();
        int picks;

        public int Count => lines.Length;
        public IReadOnlyList<Line> All => lines;
        public void Fill(Line[] all) => lines = all;

        public bool Has(string key)
        {
            Index();
            return byKey.ContainsKey(key);
        }

        /// <summary>
        /// A line for this key. Chosen from the wordings heard longest ago, for any robot, so the same sentence does not come
        /// back with only the name changed. Some can be ruled out, unless that leaves none.
        /// </summary>
        public Line Pick(string key, Func<Line, bool> fits = null)
        {
            Index();
            var order = new List<int>(byKey[key]);
            if (fits != null && order.Exists(i => fits(lines[i]))) order.RemoveAll(i => !fits(lines[i]));
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            int LastUsed(int i) => used.TryGetValue(Wording(i), out int at) ? at : 0;
            int best = order[0];
            foreach (int i in order) if (LastUsed(i) < LastUsed(best)) best = i;
            used[Wording(best)] = ++picks;
            return lines[best];
        }

        string Wording(int i) => string.IsNullOrEmpty(lines[i].like) ? lines[i].text : lines[i].like;

        void Index()
        {
            if (byKey != null) return;
            byKey = new Dictionary<string, List<int>>();
            for (int i = 0; i < lines.Length; i++)
            {
                if (!byKey.TryGetValue(lines[i].key, out List<int> list)) byKey[lines[i].key] = list = new List<int>();
                list.Add(i);
            }
        }

        void OnEnable()
        {
            byKey = null;
            used.Clear();
        }
    }
}
