using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>Keeps someone near the field shifting their weight, out of step with everyone else.</summary>
    public class Idler : MonoBehaviour
    {
        [SerializeField] Animation player;
        [Tooltip("Where in the loop to begin, from 0 to 1")]
        [SerializeField] float start;

        public void Configure(Animation target, float at)
        {
            player = target;
            start = at;
        }

        void OnEnable()
        {
            player.Play();
            AnimationState s = player[player.clip.name];
            s.normalizedTime = start;
            s.speed = 0.85f + 0.3f * start;
        }
    }
}
