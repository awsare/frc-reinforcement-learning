using UnityEngine;

namespace FrcRl
{
    /// <summary>Marks a launch pad's collider. Opponents may not touch a robot whose bumpers are on its own pad.</summary>
    public class LaunchPad : MonoBehaviour
    {
        public Alliance alliance;
    }
}
