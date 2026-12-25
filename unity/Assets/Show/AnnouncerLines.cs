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
            public AudioClip clip;
            [Tooltip("Seconds into the clip where each word of a countdown starts")] public float[] beats;
        }

        [SerializeField] Line[] lines = Array.Empty<Line>();

        Dictionary<string, List<int>> byKey;
        readonly Dictionary<string, Queue<int>> bags = new Dictionary<string, Queue<int>>();

        public int Count => lines.Length;
        public IReadOnlyList<Line> All => lines;
        public void Fill(Line[] all) => lines = all;

        public bool Has(string key)
        {
            Index();
            return byKey.ContainsKey(key);
        }

        /// <summary>A line for this key. Every line gets a turn before any repeats.</summary>
        public Line Pick(string key)
        {
            Index();
            if (!bags.TryGetValue(key, out Queue<int> bag)) bags[key] = bag = new Queue<int>();
            if (bag.Count == 0)
            {
                var order = new List<int>(byKey[key]);
                while (order.Count > 0)
                {
                    int i = UnityEngine.Random.Range(0, order.Count);
                    bag.Enqueue(order[i]);
                    order.RemoveAt(i);
                }
            }
            return lines[bag.Dequeue()];
        }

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
            bags.Clear();
        }
    }
}
