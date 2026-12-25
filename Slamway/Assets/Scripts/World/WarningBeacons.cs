using UnityEngine;

namespace Slamway
{
    /// <summary>Flashes every amber lamp on the roadworks and zone boards together, through the one material they share.</summary>
    public class WarningBeacons : MonoBehaviour
    {
        static readonly int Glow = Shader.PropertyToID("_EmissionColor");

        [SerializeField] Material beacon;
        [SerializeField, ColorUsage(false, true)] Color day = new Color(3.2f, 1.1f, 0.05f), night = new Color(7f, 2.3f, 0.08f);
        [Tooltip("Seconds for one flash, and how much of it is lit.")]
        [SerializeField] float period = 0.9f, share = 0.45f;

        bool lit;

        void OnEnable() => Show(true);
        // The material is a shared asset, so leave it as it was.
        void OnDisable() => Show(true);

        void Update()
        {
            bool now = Mathf.Repeat(Time.time, period) < period * share;
            if (now != lit) Show(now);
        }

        void Show(bool on)
        {
            lit = on;
            if (beacon) beacon.SetColor(Glow, (TimeOfDay.IsNight ? night : day) * (on ? 1f : 0.06f));
        }
    }
}
