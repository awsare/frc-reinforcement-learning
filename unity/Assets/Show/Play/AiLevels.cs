using System;
using Unity.InferenceEngine;
using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>The difficulty settings: saved training generations from early to late.</summary>
    public class AiLevels : ScriptableObject
    {
        [Serializable]
        public struct Level
        {
            public string name, about;
            [Tooltip("Plays 3v3. Empty for the scripted robots")] public ModelAsset team;
            [Tooltip("Plays 1v1. Empty to use the same as 3v3")] public ModelAsset duel;
            [Tooltip("Always takes the action it rates best. Otherwise it picks with some chance, as in training, which plays weaker")] public bool sure;
            [Tooltip("Partners share out the loose balls, so they do not all go for the same one")] public bool share;

            public ModelAsset Model(bool forDuel) => forDuel && duel ? duel : team;
        }

        [SerializeField] Level[] levels = { new Level { name = "Scripted", about = "Follows hand-written rules instead of training. Steady, but predictable." } };

        [Tooltip("Trained to play defense. Takes one robot's place when that is switched on")] [SerializeField] ModelAsset defender;

        public ModelAsset Defender => defender;
        public int Count => levels.Length;
        public Level this[int i] => levels[Mathf.Clamp(i, 0, levels.Length - 1)];
        public void Fill(Level[] all, ModelAsset defense = null)
        {
            levels = all;
            defender = defense;
        }
    }
}
