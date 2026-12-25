using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>Slides the words along the LED boards.</summary>
    public class ScrollingBoard : MonoBehaviour
    {
        [SerializeField] float metresPerSecond = 0.8f;
        [SerializeField] float metresPerRepeat = 28.8f;
        Material material;

        void Start() => material = GetComponent<Renderer>().material;

        void Update() => material.SetTextureOffset("_EmissiveColorMap", new Vector2(Mathf.Repeat(Time.time * metresPerSecond / metresPerRepeat, 1f), 0f));

        void OnDestroy() => Destroy(material);
    }
}
