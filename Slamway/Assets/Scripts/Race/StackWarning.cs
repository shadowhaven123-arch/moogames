using UnityEngine;

namespace Slamway
{
    /// <summary>Amber beacons and a works siren beside the road, while the chimney can be brought down.</summary>
    public class StackWarning : MonoBehaviour
    {
        [SerializeField] AudioSource[] sirens = new AudioSource[0];
        [Tooltip("Lit lenses, shown over the dark ones on the post.")]
        [SerializeField] Renderer[] beacons = new Renderer[0];
        [SerializeField] Light[] glows = new Light[0];
        [SerializeField] float loudness = .6f, flashesPerSecond = 2.4f;

        float volume;
        bool shown;

        public bool On { get; set; }

        void Awake() => Show(false);

        void Show(bool on)
        {
            shown = on;
            foreach (Renderer r in beacons) r.enabled = on;
            foreach (Light l in glows) l.enabled = on;
        }

        void Update()
        {
            volume = Mathf.MoveTowards(volume, On ? loudness : 0f, Time.deltaTime * 1.2f);
            foreach (AudioSource siren in sirens)
            {
                siren.volume = volume;
                if (siren.isPlaying != volume > 0f) { if (volume > 0f) siren.Play(); else siren.Stop(); }
            }
            bool show = On && Mathf.Repeat(Time.time * flashesPerSecond, 1f) < .55f;
            if (show != shown) Show(show);
        }
    }
}
