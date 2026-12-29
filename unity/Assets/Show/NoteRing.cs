using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>A glowing ring around a note that only one alliance may pick up, in that alliance's color.</summary>
    public class NoteRing : MonoBehaviour
    {
        [SerializeField] Cargo note;
        [SerializeField] Renderer blue, red;

        public void Configure(Cargo of, Renderer blueRing, Renderer redRing) => (note, blue, red) = (of, blueRing, redRing);

        void LateUpdate()
        {
            blue.enabled = note.KeptFor == Alliance.Blue;
            red.enabled = note.KeptFor == Alliance.Red;
        }
    }
}
